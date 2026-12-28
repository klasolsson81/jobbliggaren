using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Common.IO;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Deterministic CV text extraction for <see cref="ICvFileReader"/> (F4-8, NO AI/LLM). It runs
/// only inside the reader process, <see cref="PdfReaderProcess"/> (#2538); never call it from a host.
/// No SDK type crosses the Application port. Fail-soft: a corrupt/encrypted/oversized/scanned
/// file never throws — it returns a fallback status so the handler routes to manual
/// entry (OQ5). Bounded work keeps extraction within the ADR 0045 memory budget and
/// mitigates zip/decompression bombs: the reader process around both paths; on the PDF path a page cap and an
/// output-char cap that refuse the file; on the DOCX path an output-char cap, a pre-decompression
/// declared-size guard and per-node truncation (#268
/// SEC-1) PLUS a hard byte-cap on the actually-decompressed main part read through a
/// hardened <see cref="XmlReader"/> (#272 SEC-1 — closes the "lying" zip bomb that
/// declares a small uncompressed size but inflates a large single node).
/// <para>
/// <b>Cancellation (#272 SEC-2):</b> the synchronous extraction honours a
/// <see cref="CancellationToken"/> cooperatively (checked per PDF page / per DOCX read)
/// so a pathological input is interruptible; an <see cref="OperationCanceledException"/>
/// propagates (it is NOT swallowed into the fail-soft <c>Empty</c> path).
/// </para>
/// </summary>
internal static class PdfPigOpenXmlCvTextExtractor
{
    // Defence-in-depth bounds (the validator already caps the input at 10 MiB).
    private const int MaxPages = 50;
    private const int MaxOutputChars = 1_000_000;

    // #268 SEC-1 (DOCX decompression/zip bomb): DOCX is a ZIP/OPC container and the
    // validator caps only the COMPRESSED input at 10 MiB. DEFLATE permits ~1000:1, so a
    // small .docx can declare/expand to multi-GB. Reject before decompression when the
    // package's total DECLARED uncompressed size exceeds this ceiling (catches the honest
    // bomb; cheap, no inflation) — generous for a real CV (KB–low-MB), far below RAM.
    private const long MaxUncompressedBytes = 64L * 1024 * 1024;

    // #272 SEC-1: a HARD cap on the bytes actually decompressed from the main document
    // part, enforced DURING inflation (the declared-size guard above can be lied about).
    // 16 MiB is an order of magnitude above a real CV's document.xml (text + markup
    // overhead) yet far below RAM exhaustion on the low-RAM VPS (ADR 0045). Hitting it
    // means a crafted bomb → fail-soft Empty.
    private const long MaxDecompressedMainPartBytes = 16L * 1024 * 1024;

    // The WordprocessingML main namespace — w:t (text) and w:p (paragraph) live here.
    private const string WordprocessingMainNamespace =
        "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private const string VmlNamespace = "urn:schemas-microsoft-com:vml";

    private const string MathNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/math";

    // #272 SEC-1 (XXE / billion-laughs / external-entity): the hand-rolled XmlReader that
    // replaces OpenXmlReader MUST be hardened — a DOCX is attacker-controlled. The shared
    // settings prohibit DTDs and resolve nothing; this extractor adds its own document char
    // ceiling.
    private static XmlReaderSettings HardenedXmlSettings() =>
        HardenedXmlReaderSettings.Create(MaxOutputChars * 4L);

    public static CvExtractionResult Extract(
        ReadOnlyMemory<byte> file, CvFileKind kind, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (file.IsEmpty)
            return new CvExtractionResult(string.Empty, CvExtractionStatus.Empty, string.Empty, string.Empty);

        return kind switch
        {
            CvFileKind.Pdf => ExtractPdf(file, cancellationToken),
            CvFileKind.Docx => ExtractDocx(file, cancellationToken),
            _ => new CvExtractionResult(string.Empty, CvExtractionStatus.Empty, string.Empty, string.Empty),
        };
    }

    private static CvExtractionResult ExtractPdf(ReadOnlyMemory<byte> file, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        // By itself, so that its document is closed before the earlier ones are read.
        var (read, numbers, parts) = ExtractLastVersion(file, cancellationToken);
        if (read.Status != CvExtractionStatus.Extracted || read.Unread.Any)
            return read;

        var earlier = PdfEarlierVersions.Read(file, parts, started, cancellationToken);
        return read with
        {
            NumbersBesideText = string.Join('\n', new[] { numbers, earlier.Numbers }.Where(part => part.Length > 0)),
            Unread = read.Unread with { HasOtherPart = earlier.HasUnreadPart },
        };
    }

    // Numbers are those it holds beside its text, as the result has them.
    private static (CvExtractionResult Read, string Numbers, IReadOnlyList<PdfUnreadPages.PageParts> Parts) ExtractLastVersion(
        ReadOnlyMemory<byte> file, CancellationToken cancellationToken)
    {
        try
        {
            using var document = PdfDocument.Open(file.ToArray());

            // The pages in the content stream's order, which is what the char budget is charged on.
            var stream = new StringBuilder();
            var pages = new List<StreamPage>();

            // #2538: a CV over a bound is refused whole. Reading the first part of it would show the user
            // half a CV as if it were all of it.
            if (document.NumberOfPages > MaxPages)
                return (TooManyPages(), string.Empty, []);

            // #2353 D4: the physical lines of every appended page, in the order of its text. Wraps
            // are joined only when every appended page was measured whole.
            var streamLines = new List<PdfPageLines.PhysicalLine>();
            var measuredWhole = true;
            // #2556: what each page shows, to tell the pages that show something without giving text.
            var parts = new List<PdfUnreadPages.PageParts>();
            var beside = new PdfTextBesidePages(document, file, cancellationToken);
            var annotated = new List<PdfTextBesidePages.AnnotatedPage>();

            foreach (var page in document.GetPages())
            {
                // #272 SEC-2: cancellable BETWEEN pages. PdfPig's GetText is not itself cancellable; what
                // one page may cost is bounded by the process it runs in (PdfReaderLimits).
                cancellationToken.ThrowIfCancellationRequested();

                // Content-order extraction reconstructs reading order with spacing
                // (raw page.Text concatenates glyphs without reliable spaces).
                var pageText = ContentOrderTextExtractor.GetText(page);
                parts.Add(PdfUnreadPages.Measure(page, pageText, document.Structure.TokenScanner));
                beside.ReadMarkedContent(page);
                annotated.Add(new PdfTextBesidePages.AnnotatedPage(page.Dictionary, page.Width, page.Height));
                if (!string.IsNullOrEmpty(pageText))
                {
                    if (pageText.Length >= MaxOutputChars - stream.Length)
                        return (TooDemanding(), string.Empty, []);

                    var lines = TryMeasure(page, pageText);
                    stream.Append(pageText).Append('\n');
                    pages.Add(new StreamPage(
                        pageText, lines, Upright: lines is not null && PdfReadingOrder.IsUpright(page)));
                    measuredWhole = measuredWhole && lines is not null;
                    if (lines is not null)
                        streamLines.AddRange(lines);
                }
            }

            // After the pages: looking up an object the file does not hold changes how the library finds the others.
            for (var i = 0; i < annotated.Count; i++)
                parts[i] = parts[i].With(beside.ReadAnnotations(annotated[i]));
            beside.ReadDocument();
            var unreadPages = PdfUnreadPages.Of(parts);

            var text = Normalize(stream.ToString());

            if (text.Length == 0)
            {
                // Pages existed but yielded no text layer ⇒ almost certainly scanned.
                return (new CvExtractionResult(
                    string.Empty,
                    document.NumberOfPages > 0
                        ? CvExtractionStatus.NoTextLayer
                        : CvExtractionStatus.Empty,
                    AuxiliaryText: string.Empty,
                    RevisionText: beside.ShownNumbers)
                {
                    NumbersBesideText = beside.Numbers,
                }, beside.Numbers, parts);
            }

            var joined = measuredWhole ? TryJoinWraps(text, streamLines) : null;
            var inStreamOrder = new CvExtractionResult(
                joined?.Text ?? text, CvExtractionStatus.Extracted, string.Empty, beside.ShownNumbers)
            {
                Provenance = joined?.Provenance ?? CvTextProvenance.None,
            };

            var read = ReadInPageOrder(pages, measuredWhole, inStreamOrder, beside.ShownNumbers) ?? inStreamOrder;

            // A stamp or a page number on a scan is not the CV's text. It is still scanned for a personnummer.
            return (PdfUnreadPages.AreAllThatShowSomething(parts)
                ? read with
                {
                    RawText = string.Empty,
                    Status = CvExtractionStatus.NoTextLayer,
                    AuxiliaryText = read.RawText,
                    NumbersBesideText = beside.Numbers,
                    Provenance = CvTextProvenance.None,
                }
                : read with
                {
                    NumbersBesideText = beside.Numbers,
                    Unread = new UnreadParts(unreadPages, beside.HasOtherPart),
                }, beside.Numbers, parts);
        }
        catch (OperationCanceledException)
        {
            // #272 SEC-2: a cancellation must propagate, NOT be swallowed into the
            // fail-soft Empty path below (that would silently mask a timeout).
            throw;
        }
        catch (Exception)
        {
            // Encrypted/corrupt/malformed PDF — never surface the library exception or
            // any file content; route to manual fallback (OQ5).
            return (new CvExtractionResult(string.Empty, CvExtractionStatus.Empty, string.Empty, string.Empty), string.Empty, []);
        }
    }

    private static CvExtractionResult TooManyPages() =>
        new(string.Empty, CvExtractionStatus.TooManyPages, string.Empty, string.Empty);

    private static CvExtractionResult TooDemanding() =>
        new(string.Empty, CvExtractionStatus.TooDemanding, string.Empty, string.Empty);

    /// <summary>
    /// One page of <c>GetText</c> in the content stream's order, with its measured lines (null when
    /// the page was not measured).
    /// </summary>
    internal readonly record struct StreamPage(
        string Text, IReadOnlyList<PdfPageLines.PhysicalLine>? Lines, bool Upright);

    /// <summary>
    /// #2365: the same pages, each read top to bottom where it admits one reading
    /// (<see cref="PdfReadingOrder"/>), with the lines only <paramref name="inStreamOrder"/> holds
    /// as <c>RevisionText</c>, and after them <paramref name="shownNumbers"/>. Null when no page moves and when anything
    /// in the pass fails.
    /// </summary>
    internal static CvExtractionResult? ReadInPageOrder(
        IReadOnlyList<StreamPage> pages, bool measuredWhole, CvExtractionResult inStreamOrder, string shownNumbers = "")
    {
        try
        {
            var builder = new StringBuilder();
            var lines = new List<PdfPageLines.PhysicalLine>();
            var reordered = false;

            foreach (var page in pages)
            {
                var reading = PdfReadingOrder.Read(page.Text, page.Lines, page.Upright);
                builder.Append(reading.Text).Append('\n');
                reordered = reordered || reading.Reordered;
                if (reading.Lines is not null)
                    lines.AddRange(reading.Lines);
            }

            if (!reordered)
                return null;

            var text = Normalize(builder.ToString());
            var joined = measuredWhole ? TryJoinWraps(text, lines) : null;
            var rawText = joined?.Text ?? text;

            var missing = LinesMissingFrom(rawText, inStreamOrder.RawText);
            return new CvExtractionResult(
                rawText, CvExtractionStatus.Extracted, string.Empty,
                shownNumbers.Length == 0 || missing.Length == 0 ? missing + shownNumbers : missing + "\n" + shownNumbers)
            {
                Provenance = joined?.Provenance ?? CvTextProvenance.None,
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // #2353 D4: the geometry is read beside the text. A page it cannot measure (or a failure inside
    // the pass) is null: that page keeps the stream's order and the document stays unjoined.
    internal static IReadOnlyList<PdfPageLines.PhysicalLine>? TryMeasure(UglyToad.PdfPig.Content.Page page, string pageText)
    {
        try
        {
            return PdfPageLines.Read(page, pageText);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // The lines of `other` that `text` does not hold, each as often as it is missing, in their order.
    // Two lines that differ only in the whitespace around them are one line here: the document's
    // first and last line are trimmed, and which line that is depends on the order.
    private static string LinesMissingFrom(string text, string other)
    {
        var held = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n'))
        {
            var key = line.Trim();
            held[key] = held.GetValueOrDefault(key) + 1;
        }

        var missing = new StringBuilder();
        foreach (var line in other.Split('\n'))
        {
            var key = line.Trim();
            if (held.TryGetValue(key, out var count) && count > 0)
            {
                held[key] = count - 1;
                continue;
            }

            if (missing.Length > 0)
                missing.Append('\n');

            missing.Append(line);
        }

        return missing.ToString();
    }

    internal static PdfLineJoiner.Joined? TryJoinWraps(string text, List<PdfPageLines.PhysicalLine> lines)
    {
        try
        {
            return PdfLineJoiner.Join(text, lines);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // #1810: one budget for the bytes of every part this extractor streams, so the number of parts cannot
    // multiply MaxDecompressedMainPartBytes. The main part is read first and may use all of it.
    private const long MaxDecompressedDocumentBytes = MaxDecompressedMainPartBytes;

    // #1810: ten sections with six header and footer variants each, plus footnotes, endnotes and comments, is 63.
    private const int MaxOtherStories = 64;

    // #1810: a bound on the relationship elements read to list the other stories, whatever their type, so a main
    // part related to many parts costs a fixed amount to list.
    private const int MaxRelationshipsScanned = 1024;

    private const string PackageRelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly Uri PackageRoot = new("/", UriKind.Relative);

    private static readonly HashSet<string> MainPartRelationshipTypes = new(StringComparer.Ordinal)
    {
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument",
    };

    // #1810: the transitional relationship types of Word's stories outside the main one.
    private static readonly HashSet<string> OtherStoryRelationshipTypes = new(StringComparer.Ordinal)
    {
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/header",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/footnotes",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/endnotes",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/comments",
    };

    private const string StylesRelationshipType =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles";

    // #2465: the parts that hold the text of a drawing: SmartArt as data and as drawn, a chart, and what is drawn on a chart.
    private static readonly HashSet<string> DrawingRelationshipTypes = new(StringComparer.Ordinal)
    {
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/diagramData",
        "http://schemas.microsoft.com/office/2007/relationships/diagramDrawing",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart",
        "http://schemas.microsoft.com/office/2014/relationships/chartEx",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/chartUserShapes",
    };

    private static CvExtractionResult ExtractDocx(ReadOnlyMemory<byte> file, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = file.ToArray();

            // #268 SEC-1: pre-flight zip-bomb guard — reject before decompression if the OPC
            // package's total DECLARED uncompressed size blows past the ceiling. Catches the
            // honest bomb without inflating a single byte (defence-in-depth; the declared size
            // can be lied about, so it is NOT the authoritative bound — the byte-cap below is).
            if (DeclaredUncompressedBytesExceed(bytes, MaxUncompressedBytes))
                return new CvExtractionResult(string.Empty, CvExtractionStatus.Empty, string.Empty, string.Empty);

            // #272 SEC-1: stream the main part's bytes directly via ZipArchive in READ mode —
            // entry.Open() returns a true inflate-on-read DeflateStream (NOT pre-buffered;
            // Update mode would buffer, dotnet/runtime #1544). Wrapping it in a hard
            // byte-counting cap makes the decompressed size bounded DURING inflation, closing
            // the "lying" bomb (small declared size, large actual inflation) regardless of the
            // declared-size guard above.
            using var zipStream = new MemoryStream(bytes, writable: false);
            using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read);
            var package = new Package(archive);
            if (MainPart(package) is not (var mainPartUri, var entry))
                return new CvExtractionResult(string.Empty, CvExtractionStatus.Empty, string.Empty, string.Empty);

            var budget = new ByteBudget(MaxDecompressedDocumentBytes);
            var mainStory = new StringBuilder();
            var mainRevision = new RevisionRooms();
            var aside = new AsideText();
            var unread = new DocxUnreadContent(countsPictures: true);
            package.PartsRead.Add(entry);
            var listItems = new DocxListItems();
            using (var partStream = entry.Open())
            using (var cappedStream = new ByteCappedReadStream(partStream, budget, MaxDecompressedMainPartBytes))
            using (var reader = XmlReader.Create(cappedStream, HardenedXmlSettings()))
            {
                new StoryReader(mainStory, mainRevision, aside, listItems) { Unread = unread }.Read(reader, cancellationToken);
            }

            package.HoldNoDocument[entry] = unread.HoldNoDocument;
            var (stories, drawings, styles) = RelatedParts(package, mainPartUri, entry, budget, cancellationToken);
            var otherRevision = new RevisionRooms();
            var otherStories = ReadOtherStories(package, stories, budget, otherRevision, aside, cancellationToken);
            foreach (var story in stories)
                drawings.AddRange(RelatedParts(package, story.Uri, entry, budget, cancellationToken).Drawings);

            ReadDrawings(package, drawings, entry, budget, aside, cancellationToken);
            aside.AddTo(otherStories);

            // The styles are read last, so they take nothing of the budget from what the personnummer scan reads.
            var listStyles = listItems.NamesAStyle && styles is not null
                ? ReadListStyles(styles, budget, cancellationToken)
                : DocxListStyles.None;
            // A budget of its own: what the CV's text left over does not decide whether the rest is read.
            var beside = DocxTextBesideStories.Of(
                archive, package.PartsRead, package.WithoutDocument, HardenedXmlSettings(), new ByteBudget(MaxUncompressedBytes),
                cancellationToken);
            return Finalize(mainStory, otherStories, mainRevision, otherRevision, listItems, listStyles, beside) with
            {
                Unread = new UnreadParts([], package.HasUnreadPart || unread.Any || beside.HasUnreadPart),
            };
        }
        catch (TextTooLongException)
        {
            // Text past the limit is text the personnummer scan never sees, so the file is refused and not cut.
            return TooDemanding();
        }
        catch (OperationCanceledException)
        {
            // #272 SEC-2: cancellation propagates, never swallowed into Empty.
            throw;
        }
        catch (Exception)
        {
            // Not a valid OPC package / corrupt DOCX / XML-bomb (DTD rejected) / byte-cap
            // exceeded — fail soft. Never logs the exception or any file content (CLAUDE.md §5).
            return new CvExtractionResult(string.Empty, CvExtractionStatus.Empty, string.Empty, string.Empty);
        }
    }

    // The main part is not guaranteed to be "word/document.xml": the package's own relationships name it. They are
    // read as every other part is, and never through the OpenXml SDK (#2538), which writes a copy of the file, in
    // clear text, to the temp directory to open it.
    private static (Uri Uri, ZipArchiveEntry Entry)? MainPart(Package package)
    {
        if (package.Archive.GetEntry("_rels/.rels") is not { } relationships)
            return null;

        using var partStream = relationships.Open();
        using var cappedStream = new ByteCappedReadStream(partStream, new ByteBudget(MaxDecompressedDocumentBytes));
        using var reader = XmlReader.Create(cappedStream, HardenedXmlSettings());
        for (var scanned = 0; scanned < MaxRelationshipsScanned && reader.Read();)
        {
            if (!IsRelationship(reader))
                continue;

            scanned++;
            if (!MainPartRelationshipTypes.Contains(reader.GetAttribute("Type") ?? string.Empty)
                || reader.GetAttribute("TargetMode") == "External"
                || reader.GetAttribute("Target") is not { Length: > 0 } target)
                continue;

            var uri = System.IO.Packaging.PackUriHelper.ResolvePartUri(PackageRoot, new Uri(target, UriKind.RelativeOrAbsolute));
            return package.Part(uri) is { } entry ? (uri, entry) : null;
        }

        return null;
    }

    // Part names compare without case. The names are indexed once, so a file with many relationships to parts it does
    // not hold costs no scan of the archive for each.
    private sealed class Package(ZipArchive archive)
    {
        private readonly ILookup<string, ZipArchiveEntry> _byName =
            archive.Entries.ToLookup(entry => entry.FullName, StringComparer.OrdinalIgnoreCase);

        public ZipArchive Archive => archive;

        // #2556: a part outside the main text was not read, or not to its end: the reader rejected it, or it stands past a limit.
        public bool HasUnreadPart { get; set; }

        // The main text and the other stories. Of a drawing only the labels are read.
        public HashSet<ZipArchiveEntry> PartsRead { get; } = [];

        // For each story the relationships to a pasted picture or a formula, and the parts they lead to (#2556).
        public Dictionary<ZipArchiveEntry, IReadOnlySet<string>> HoldNoDocument { get; } = [];

        public HashSet<ZipArchiveEntry> WithoutDocument { get; } = [];

        public ZipArchiveEntry? Part(Uri partUri)
        {
            var name = EntryName(partUri);
            return archive.GetEntry(name) ?? _byName[name].FirstOrDefault();
        }
    }

    private static bool IsRelationship(XmlReader reader) =>
        reader.NodeType == XmlNodeType.Element && reader.LocalName == "Relationship"
        && reader.NamespaceURI == PackageRelationshipsNamespace;

    // #1810: Word's stories outside the main one, in the order the main part's relationships list them. The
    // relationship part is read as a story is, after the main story and under the same budget, and never through the
    // SDK, whose first access to a part collection loads every part the main part relates to. A listing that fails
    // adds no part and keeps the main text. One that is damaged fails the file (#2538):
    // the package cannot be trusted, and a header the personnummer scan never saw must not pass for one without a personnummer.
    // #2465: the drawings whose text stands in parts of their own are listed the same way, for each story.
    private static (List<StoryPart> Stories, List<StoryPart> Drawings, StoryPart? Styles) RelatedParts(
        Package package, Uri partUri, ZipArchiveEntry mainEntry, ByteBudget budget, CancellationToken cancellationToken)
    {
        var stories = new List<StoryPart>();
        var drawings = new List<StoryPart>();
        StoryPart? styles = null;
        var holdNoDocument = package.Part(partUri) is { } source ? package.HoldNoDocument.GetValueOrDefault(source) : null;
        var relationships = package.Part(System.IO.Packaging.PackUriHelper.GetRelationshipPartUri(partUri));
        if (relationships is null)
            return (stories, drawings, styles);

        try
        {
            using var partStream = relationships.Open();
            using var cappedStream = new ByteCappedReadStream(partStream, budget);
            using var reader = XmlReader.Create(cappedStream, HardenedXmlSettings());
            var scanned = 0;
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsRelationship(reader))
                    continue;

                if (++scanned > MaxRelationshipsScanned)
                {
                    package.HasUnreadPart = true;
                    break;
                }

                var type = reader.GetAttribute("Type") ?? string.Empty;
                package.HasUnreadPart |= stories.Count >= MaxOtherStories && OtherStoryRelationshipTypes.Contains(type);
                if (holdNoDocument?.Contains(reader.GetAttribute("Id") ?? string.Empty) == true
                    && Target(package, partUri, reader) is { } withoutDocument)
                    package.WithoutDocument.Add(withoutDocument.Entry);

                if (DrawingRelationshipTypes.Contains(type))
                {
                    if (Target(package, partUri, reader) is { } drawing)
                        drawings.Add(drawing);
                }
                else if (type == StylesRelationshipType)
                {
                    styles ??= Target(package, partUri, reader);
                }
                else if (stories.Count < MaxOtherStories && OtherStoryRelationshipTypes.Contains(type)
                    && Target(package, partUri, reader) is { } story && story.Entry != mainEntry
                    && !stories.Any(listed => listed.Entry == story.Entry))
                {
                    stories.Add(story);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (!budget.IsExceeded && !(ex is XmlException && IsReadable(relationships)))
                throw;

            package.HasUnreadPart = true;
            stories.Clear();
            drawings.Clear();
            styles = null;
        }

        return (stories, drawings, styles);
    }

    // Tells a damaged part from one that the hardened settings refuse for a DTD or its length. Nothing of a DTD is
    // processed. A part past the byte cap is not called damaged.
    private static bool IsReadable(ZipArchiveEntry part)
    {
        var settings = HardenedXmlReaderSettings.Create(maxCharactersInDocument: null);
        settings.DtdProcessing = DtdProcessing.Ignore;
        var budget = new ByteBudget(MaxDecompressedDocumentBytes);
        try
        {
            using var partStream = part.Open();
            using var cappedStream = new ByteCappedReadStream(partStream, budget);
            using var reader = XmlReader.Create(cappedStream, settings);
            while (reader.Read())
            {
            }

            return true;
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException or IOException)
        {
            return budget.IsExceeded;
        }
    }

    private sealed record StoryPart(Uri Uri, ZipArchiveEntry Entry);

    // The part a relationship targets: null for a target that cannot be resolved or that the package does not hold,
    // which skips only its own relationship.
    private static StoryPart? Target(Package package, Uri sourcePartUri, XmlReader relationship)
    {
        if (relationship.GetAttribute("TargetMode") == "External"
            || relationship.GetAttribute("Target") is not { Length: > 0 } target)
            return null;

        try
        {
            var partUri = System.IO.Packaging.PackUriHelper.ResolvePartUri(
                sourcePartUri, new Uri(target, UriKind.RelativeOrAbsolute));
            return package.Part(partUri) is { } entry ? new StoryPart(partUri, entry) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            return null;
        }
    }

    // #1810: the other stories are read for the personnummer scan alone, under what is left of the byte budget. A story
    // the reader rejects adds nothing and costs the main text nothing.
    private static StringBuilder ReadOtherStories(
        Package package, IReadOnlyList<StoryPart> stories, ByteBudget budget, RevisionRooms revision, AsideText aside,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        foreach (var story in stories)
        {
            // A story that stopped inside a text leaves a line open.
            aside.EndLine();
            var start = builder.Length;
            var revisionStart = revision.Mark();
            try
            {
                StartOwnLine(builder);
                package.PartsRead.Add(story.Entry);
                using var partStream = story.Entry.Open();
                using var cappedStream = new ByteCappedReadStream(partStream, budget);
                using var reader = XmlReader.Create(cappedStream, HardenedXmlSettings());
                var unread = new DocxUnreadContent(countsPictures: false);
                new StoryReader(builder, revision, aside) { Unread = unread }.Read(reader, cancellationToken);
                package.HasUnreadPart |= unread.Any;
                package.HoldNoDocument[story.Entry] = unread.HoldNoDocument;
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or TextTooLongException))
            {
                package.HasUnreadPart = true;
                builder.Length = start;
                revision.RollBack(revisionStart);
            }
        }

        return builder;
    }

    // #2465: a part the reader rejects adds nothing past where it stopped, and costs the main text nothing.
    private static void ReadDrawings(
        Package package, IEnumerable<StoryPart> drawings, ZipArchiveEntry mainEntry, ByteBudget budget, AsideText aside,
        CancellationToken cancellationToken)
    {
        var listed = new Queue<StoryPart>(drawings);
        var read = new HashSet<ZipArchiveEntry>();
        while (listed.TryDequeue(out var drawing))
        {
            if (!read.Add(drawing.Entry))
                continue;

            foreach (var related in RelatedParts(package, drawing.Uri, mainEntry, budget, cancellationToken).Drawings)
                listed.Enqueue(related);

            aside.EndLine();
            try
            {
                using var partStream = drawing.Entry.Open();
                using var cappedStream = new ByteCappedReadStream(partStream, budget);
                using var reader = XmlReader.Create(cappedStream, HardenedXmlSettings());
                while (reader.Read())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    aside.Read(reader);
                }
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or TextTooLongException))
            {
                package.HasUnreadPart = true;
            }

        }
    }

    // #2465: a styles part the reader rejects says nothing about any paragraph, and costs the text nothing.
    private static DocxListStyles ReadListStyles(StoryPart styles, ByteBudget budget, CancellationToken cancellationToken)
    {
        try
        {
            using var partStream = styles.Entry.Open();
            using var cappedStream = new ByteCappedReadStream(partStream, budget);
            using var reader = XmlReader.Create(cappedStream, HardenedXmlSettings());
            return DocxListStyles.Read(reader, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return DocxListStyles.None;
        }
    }

    private static CvExtractionResult Finalize(
        StringBuilder mainStory, StringBuilder otherStories, RevisionRooms mainRevision, RevisionRooms otherRevision,
        DocxListItems listItems, DocxListStyles listStyles, DocxTextBesideStories beside)
    {
        var story = mainStory.ToString();
        var text = Normalize(story);
        var stories = Normalize(otherStories.ToString());
        var reread = mainRevision.Reread();
        return new CvExtractionResult(
            text,
            text.Length == 0 ? CvExtractionStatus.Empty : CvExtractionStatus.Extracted,
            stories,
            JoinLines([reread, mainRevision.TakenAway(), otherRevision.Reread(), otherRevision.TakenAway()]))
        {
            RereadLength = reread.Length,
            Provenance = listItems.Provenance(story, text, listStyles),
            NumbersBesideText = beside.Numbers,
        };
    }

    private static string JoinLines(IEnumerable<string> texts) => string.Join('\n', texts.Where(text => text.Length > 0));

    private static void StartOwnLine(StringBuilder builder)
    {
        if (builder.Length > 0 && builder[^1] != '\n')
            builder.Append('\n');
    }

    private static string EntryName(Uri partUri) =>
        Uri.UnescapeDataString(partUri.OriginalString).TrimStart('/');

    // One space between neighbours, never a second one and never at the start of a line.
    private static void AppendSeparator(StringBuilder builder)
    {
        if (builder.Length > 0 && !char.IsWhiteSpace(builder[^1]))
            builder.Append(' ');
    }

    // A VML shape floats when its CSS declares position: absolute. The declaration is parsed, because Word also
    // writes mso-position-horizontal: absolute, which floats nothing.
    private static bool IsAbsolutelyPositioned(string? style)
    {
        var rest = style.AsSpan();
        while (!rest.IsEmpty)
        {
            var end = rest.IndexOf(';');
            var declaration = end < 0 ? rest : rest[..end];
            rest = end < 0 ? [] : rest[(end + 1)..];

            var colon = declaration.IndexOf(':');
            if (colon >= 0
                && declaration[..colon].Trim().Equals("position", StringComparison.OrdinalIgnoreCase)
                && declaration[(colon + 1)..].Trim().Equals("absolute", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    // #268 SEC-1: sum the OPC package's DECLARED uncompressed entry sizes (read from the
    // ZIP central directory — no decompression) and report whether the total exceeds the
    // ceiling. Defence-in-depth: a genuine bomb declares a multi-GB size, rejected before
    // WordprocessingDocument inflates anything. Reading the central directory is bounded by
    // the 10 MiB compressed input cap.
    private static bool DeclaredUncompressedBytesExceed(byte[] bytes, long ceiling)
    {
        using var zipStream = new MemoryStream(bytes, writable: false);
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read);

        long total = 0;
        foreach (var entry in archive.Entries)
        {
            total += entry.Length;
            if (total > ceiling)
                return true;
        }

        return false;
    }

    // Deterministic newline normalization (CRLF/CR → LF) and trimming. Preserves åäö
    // (UTF-8 strings from both libraries are already Unicode); no culture-dependent ops.
    internal static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
    }

    // #1803: four readings of a story. R is RawText or AuxiliaryText: R never joins neighbours that the runs as
    // written keep apart. H reads every run as written, leaves deleted text out, and ends a line at every paragraph
    // end and break. A accepts every change. O rejects every insertion and keeps every deletion. A tracked change is
    // a container or a mark; none of its attributes is read.
    // #2465: R, A and O are read as the page shows them. R reads one branch of mc:AlternateContent and the
    // non-breaking hyphen, in all three run content outside a paragraph ends its line, and in A and O a text box that
    // a change removes or adds leaves no line. All four are also read
    // running on, without any of that. A line only a running-on reading holds goes to the scan, so nothing the page's
    // reading leaves out or splits is lost to it.
    private enum Emission { Nothing, Text, Separator, LineEnd, OwnLine }

    private enum StoryEvent { Text, DeletedText, Hyphen, ParagraphEnd, Break, Separator, TextBoxStart, LooseLineEnd }

    private enum Frame
    {
        Other, Paragraph, ParagraphProperties, MarkProperties, RunProperties, RowProperties, CellProperties,
        MathControlProperties, Row, Cell, RemovingContainer, AddingContainer, Text, DeletedText, TabStops,
        TextBox, AlternateContent, AlternateBranch, ListProperties,
    }

    // What a revision mark says about the paragraph, row or cell that carries it.
    private readonly record struct Marks(bool Removed, bool Added);

    private readonly record struct Emissions(Emission R, Emission H, Emission A, Emission O)
    {
        // Where every reading ends a line, a group ends. The readings of a group are compared as a whole.
        public bool EndsGroup => EndsLine(R) && EndsLine(H) && EndsLine(A) && EndsLine(O);

        private static bool EndsLine(Emission emission) => emission is Emission.LineEnd or Emission.OwnLine;
    }

    // Where a reading stands: the length of its text and what it owes.
    private readonly record struct Position(int Length, bool SeparatorPending, bool HasLooseLine);

    // More text than MaxOutputChars in one of the texts the scan reads.
    private sealed class TextTooLongException : Exception;

    // One reading's text, and what it owes the next thing it writes.
    private sealed class Reading(StringBuilder text, bool holdsSeparators = false)
    {
        private bool _separatorPending;

        // Holds text from outside a paragraph that no line end has followed.
        public bool HasLooseLine { get; private set; }

        // Text did not fit under the limit.
        public bool IsCut { get; private set; }

        public Position Position => new(text.Length, _separatorPending, HasLooseLine);

        public void Return(Position position)
        {
            text.Length = position.Length;
            _separatorPending = position.SeparatorPending;
            HasLooseLine = position.HasLooseLine;
        }

        public void Clear()
        {
            Return(default);
            IsCut = false;
        }

        public string From(int start) => text.ToString(start, text.Length - start);

        public void Write(StoryEvent storyEvent, Emission emission, string value, bool loose, int limit)
        {
            // A line end that accepting removes separates only what is written on both sides of it.
            if (holdsSeparators && emission == Emission.Separator
                && storyEvent is StoryEvent.ParagraphEnd or StoryEvent.Break or StoryEvent.TextBoxStart)
            {
                _separatorPending = true;
                return;
            }

            if (emission is Emission.LineEnd or Emission.OwnLine)
            {
                _separatorPending = false;
                HasLooseLine = false;
            }
            else if (_separatorPending && emission == Emission.Separator)
            {
                return;
            }
            else if (emission == Emission.Text)
            {
                HasLooseLine |= loose;
                if (_separatorPending)
                {
                    _separatorPending = false;
                    Append(Emission.Separator, string.Empty, limit);
                }
            }

            Append(emission, value, limit);
        }

        // #268 SEC-1: nothing is appended past the limit, so a single oversized node is truncated, never appended whole.
        private void Append(Emission emission, string value, int limit)
        {
            IsCut |= emission == Emission.Text && value.Length > limit - text.Length;
            if (text.Length >= limit)
                return;

            switch (emission)
            {
                case Emission.Text:
                    text.Append(value.AsSpan(0, Math.Min(value.Length, limit - text.Length)));
                    break;
                case Emission.Separator:
                    AppendSeparator(text);
                    break;
                case Emission.LineEnd:
                    text.Append('\n');
                    break;
                case Emission.OwnLine:
                    StartOwnLine(text);
                    break;
            }
        }
    }

    // An open mc:AlternateContent. R reads its first branch that holds text; a later one is skipped, and a branch
    // without text gives way to the next one that writes anything.
    private sealed class AlternateBlock
    {
        public required Position Start { get; init; }

        public Position? OuterReturn { get; set; }

        public bool HadBranch { get; set; }

        public bool HoldsText { get; set; }

        public bool SkipsBranch { get; set; }
    }

    // #2465: what a story or a drawing shows outside its runs, read for the personnummer scan alone: DrawingML text,
    // chart labels, equations, old WordArt, alternative text and the choices of an old drop-down. A line is added once, because Word draws SmartArt twice.
    private sealed class AsideText
    {
        private const string DrawingMainNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";
        private const string ChartExNamespace = "http://schemas.microsoft.com/office/drawing/2014/chartex";

        private readonly HashSet<string> _held = new(StringComparer.Ordinal);
        private readonly StringBuilder _text = new();
        private readonly StringBuilder _line = new();
        private bool _insideText;

        public void Read(XmlReader reader)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    ReadAttributes(reader);
                    if (EndsLine(reader))
                        EndLine();

                    if (IsText(reader))
                        _insideText = !reader.IsEmptyElement;
                    break;

                case XmlNodeType.EndElement:
                    if (IsText(reader))
                        _insideText = false;

                    if (EndsLine(reader))
                        EndLine();
                    break;

                case XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace when _insideText:
                    if (reader.Value.Length > MaxOutputChars - _line.Length)
                        throw new TextTooLongException();

                    _line.Append(reader.Value);
                    break;
            }
        }

        public void EndLine()
        {
            _insideText = false;
            if (_line.Length == 0)
                return;

            Add(_line.ToString());
            _line.Clear();
        }

        public void AddTo(StringBuilder stories)
        {
            EndLine();
            if (_text.Length == 0)
                return;

            StartOwnLine(stories);
            if (_text.Length > MaxOutputChars - stories.Length)
                throw new TextTooLongException();

            stories.Append(_text);
        }

        private static bool IsText(XmlReader reader) =>
            reader.LocalName == "t" && reader.NamespaceURI is DrawingMainNamespace or MathNamespace || IsChartLabel(reader);

        private static bool EndsLine(XmlReader reader) => reader.NamespaceURI switch
        {
            DrawingMainNamespace => reader.LocalName is "p" or "br",
            WordprocessingMainNamespace => reader.LocalName == "p",
            MathNamespace => reader.LocalName == "oMath",
            _ => IsChartLabel(reader),
        };

        private static bool IsChartLabel(XmlReader reader) => reader.NamespaceURI switch
        {
            ChartNamespace => reader.LocalName == "v",
            ChartExNamespace => reader.LocalName is "v" or "pt",
            _ => false,
        };

        private void ReadAttributes(XmlReader reader)
        {
            if (reader.LocalName is "docPr" or "cNvPr")
            {
                Add(reader.GetAttribute("descr"));
                Add(reader.GetAttribute("title"));
            }
            else if (reader.NamespaceURI == WordprocessingMainNamespace
                && reader.LocalName is "tblCaption" or "tblDescription" or "listEntry")
            {
                Add(reader.GetAttribute("val", WordprocessingMainNamespace));
            }
            else if (reader.NamespaceURI == VmlNamespace)
            {
                Add(reader.GetAttribute(reader.LocalName == "textpath" ? "string" : "alt"));
            }
        }

        private void Add(string? text)
        {
            if (string.IsNullOrWhiteSpace(text) || !_held.Add(text.Trim()))
                return;

            StartOwnLine(_text);
            if (text.Length > MaxOutputChars - _text.Length)
                throw new TextTooLongException();

            _text.Append(text);
        }
    }

    // #1810: one node loop reads every story. #1803: it writes R as it goes and buffers the other readings for the
    // group. A group whose readings can differ adds to RevisionText every line of theirs that no earlier one holds.
    private sealed class StoryReader(
        StringBuilder accepted, RevisionRooms revision, AsideText aside, DocxListItems? listItems = null)
    {
        private const string MarkupCompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        private const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";

        private readonly Reading _shownR = new(accepted, holdsSeparators: true);
        private readonly Reading _shownA = new(new StringBuilder());
        private readonly Reading _shownO = new(new StringBuilder());

        private readonly Reading _runOnR = new(new StringBuilder(), holdsSeparators: true);
        private readonly Reading _runOnH = new(new StringBuilder());
        private readonly Reading _runOnA = new(new StringBuilder());
        private readonly Reading _runOnO = new(new StringBuilder());

        // Every open element, so that a close undoes what its open did and a child knows its parent.
        private readonly List<Frame> _frames = [];
        private readonly List<Marks> _paragraphs = [];
        private readonly List<DocxParagraph?> _paragraphProperties = [];
        private readonly List<Marks> _rows = [];
        private readonly List<Marks> _cells = [];
        private readonly List<AlternateBlock> _alternates = [];
        // True for an open paragraph, false for an open text box. Run content belongs to the innermost.
        private readonly List<bool> _paragraphOrTextBox = [];

        private int _removingContainers;
        private int _addingContainers;
        private int _movedFromRanges;
        private int _removedRows;
        private int _addedRows;
        private int _removedCells;
        private int _addedCells;
        private int _markedParagraphs;
        private int _tabStops;
        private int _skippedBranches;
        // Where R goes back to when the branch being read writes something, after branches without text.
        private Position? _return;
        // The depth of the shape a w:pict or w:object holds; its style says whether it floats.
        private int _vmlShapeDepth = -1;

        private int _groupStart;
        private bool _groupChanged;

        private bool _insideText;
        private bool _insideDeletedText;
        private StoryEvent? _textKind;

        public required DocxUnreadContent Unread { get; init; }

        public void Read(XmlReader reader, CancellationToken cancellationToken)
        {
            StartGroup();
            while (reader.Read())
            {
                // #272 SEC-2: cancellable per node.
                cancellationToken.ThrowIfCancellationRequested();
                aside.Read(reader);
                Unread.Read(reader);

                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        Open(reader);
                        break;

                    case XmlNodeType.EndElement:
                        Close();
                        break;

                    case XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace
                        when _textKind is { } textKind:
                        Apply(textKind, default, reader.Value);
                        break;
                }

                if (_shownR.IsCut)
                    throw new TextTooLongException();
            }

            Unread.End();
            EndGroup();
        }

        private void Open(XmlReader reader)
        {
            var parent = _frames.Count > 0 ? _frames[^1] : Frame.Other;
            var frame = Frame.Other;
            if (reader.NamespaceURI == WordprocessingMainNamespace)
            {
                switch (reader.LocalName)
                {
                    case "p":
                        EndLooseLine();
                        frame = Frame.Paragraph;
                        break;
                    case "pPr":
                        frame = Frame.ParagraphProperties;
                        break;
                    // The properties under a w:pPrChange are the ones the paragraph had before.
                    case "pStyle" when IsOwnProperties(parent):
                        _paragraphProperties[^1] = Properties with { Style = DocxParagraph.StyleId(reader, "val") };
                        break;
                    case "outlineLvl" when IsOwnProperties(parent):
                        _paragraphProperties[^1] = Properties with { OutlineLevel = DocxParagraph.Number(reader) };
                        break;
                    case "numPr" when IsOwnProperties(parent):
                        frame = Frame.ListProperties;
                        break;
                    case "numId" when parent == Frame.ListProperties:
                        _paragraphProperties[^1] = Properties with { NumberingId = DocxParagraph.Number(reader) };
                        break;
                    case "rPr":
                        frame = parent == Frame.ParagraphProperties ? Frame.MarkProperties : Frame.RunProperties;
                        break;
                    case "trPr":
                        frame = Frame.RowProperties;
                        break;
                    case "tcPr":
                        frame = Frame.CellProperties;
                        break;
                    case "tr":
                        frame = Frame.Row;
                        break;
                    case "tc":
                        EndLooseLine();
                        frame = Frame.Cell;
                        break;
                    case "t":
                        frame = Frame.Text;
                        _insideText = !reader.IsEmptyElement;
                        _textKind = _insideText ? StoryEvent.Text : _insideDeletedText ? StoryEvent.DeletedText : null;
                        break;
                    case "delText":
                        frame = Frame.DeletedText;
                        _insideDeletedText = !reader.IsEmptyElement;
                        _textKind = _insideDeletedText ? StoryEvent.DeletedText : _insideText ? StoryEvent.Text : null;
                        _groupChanged = true;
                        break;
                    // <w:tabs> defines tab stops under the run tab's local name.
                    case "tabs":
                        frame = Frame.TabStops;
                        break;
                    case "del" or "moveFrom" or "ins" or "moveTo":
                        frame = Revision(reader.LocalName is "del" or "moveFrom", parent);
                        break;
                    case "cellDel" or "cellIns" when parent == Frame.CellProperties:
                        Mark(_cells, reader.LocalName == "cellDel", ref _removedCells, ref _addedCells);
                        break;
                    case "moveFromRangeStart":
                        _movedFromRanges++;
                        _groupChanged = true;
                        break;
                    case "moveFromRangeEnd" when _movedFromRanges > 0:
                        _movedFromRanges--;
                        break;
                    case "br" or "cr":
                        Apply(StoryEvent.Break);
                        break;
                    case "tab" or "ptab" or "sym" when _tabStops == 0:
                        Apply(StoryEvent.Separator);
                        break;
                    // ISO/IEC 29500-1 17.3.3.18: the element is U+002D. A w:softHyphen shows only where a line wraps.
                    case "noBreakHyphen":
                        Apply(StoryEvent.Hyphen, text: "-");
                        break;
                    case "txbxContent":
                        frame = Frame.TextBox;
                        Apply(StoryEvent.TextBoxStart);
                        break;
                    case "pict" or "object":
                        _vmlShapeDepth = reader.Depth + 1;
                        break;
                }
            }
            else if (reader.NamespaceURI == DrawingNamespace && reader.LocalName == "inline")
            {
                Apply(StoryEvent.Separator);
            }
            else if (reader.NamespaceURI == VmlNamespace && reader.Depth == _vmlShapeDepth && reader.LocalName != "shapetype")
            {
                if (!IsAbsolutelyPositioned(reader.GetAttribute("style")))
                    Apply(StoryEvent.Separator);
            }
            else if (reader.NamespaceURI == MathNamespace && reader.LocalName == "ctrlPr")
            {
                frame = Frame.MathControlProperties;
            }
            else if (reader.NamespaceURI == MarkupCompatibilityNamespace)
            {
                if (reader.LocalName == "AlternateContent")
                    frame = Frame.AlternateContent;
                else if (reader.LocalName is "Choice" or "Fallback" && parent == Frame.AlternateContent)
                    frame = Frame.AlternateBranch;
            }

            // A self-closing element has no end element, so it opens nothing that a close would undo.
            if (reader.IsEmptyElement)
                return;

            _frames.Add(frame);
            switch (frame)
            {
                case Frame.Paragraph:
                    _paragraphs.Add(default);
                    _paragraphProperties.Add(null);
                    _paragraphOrTextBox.Add(true);
                    break;
                case Frame.TextBox:
                    _paragraphOrTextBox.Add(false);
                    break;
                case Frame.AlternateContent:
                    _alternates.Add(new AlternateBlock { Start = _return ?? _shownR.Position });
                    break;
                case Frame.AlternateBranch:
                    OpenBranch(_alternates[^1]);
                    break;
                case Frame.Row:
                    _rows.Add(default);
                    break;
                case Frame.Cell:
                    _cells.Add(default);
                    break;
                case Frame.RemovingContainer:
                    _removingContainers++;
                    _groupChanged = true;
                    break;
                case Frame.AddingContainer:
                    _addingContainers++;
                    _groupChanged = true;
                    break;
                case Frame.TabStops:
                    _tabStops++;
                    break;
            }
        }

        private DocxParagraph Properties => _paragraphProperties[^1] ?? DocxParagraph.Plain;

        private bool IsOwnProperties(Frame parent) =>
            parent == Frame.ParagraphProperties && _frames.Count > 1 && _frames[^2] == Frame.Paragraph;

        private void OpenBranch(AlternateBlock block)
        {
            block.SkipsBranch = block.HoldsText;
            if (block.SkipsBranch)
            {
                _skippedBranches++;
                return;
            }

            block.OuterReturn = _return;
            if (block.HadBranch)
                _return ??= block.Start;
            block.HadBranch = true;
        }

        private void CloseBranch(AlternateBlock block)
        {
            if (block.SkipsBranch)
                _skippedBranches--;
            else if (_return is not null)
                _return = block.OuterReturn;
        }

        private void CloseAlternateContent()
        {
            var holdsText = _alternates[^1].HoldsText;
            _alternates.RemoveAt(_alternates.Count - 1);
            if (holdsText && _alternates.Count > 0)
                _alternates[^1].HoldsText = true;
        }

        // R may be about to go back to where a branch without text started.
        private bool ShownRHasLooseLine => (_return ?? _shownR.Position).HasLooseLine;

        private void EndLooseLine()
        {
            if (ShownRHasLooseLine || _shownA.HasLooseLine || _shownO.HasLooseLine)
                Apply(StoryEvent.LooseLineEnd);
        }

        // Under properties a revision element marks what the properties belong to; anywhere else it holds content.
        private Frame Revision(bool removes, Frame parent)
        {
            switch (parent)
            {
                case Frame.MarkProperties when _paragraphs.Count > 0:
                    var mark = _paragraphs[^1];
                    if (!mark.Removed && !mark.Added)
                        _markedParagraphs++;
                    _paragraphs[^1] = removes ? mark with { Removed = true } : mark with { Added = true };
                    _groupChanged = true;
                    return Frame.Other;
                case Frame.RowProperties:
                    Mark(_rows, removes, ref _removedRows, ref _addedRows);
                    return Frame.Other;
                case Frame.MarkProperties or Frame.RunProperties or Frame.CellProperties or Frame.MathControlProperties:
                    return Frame.Other;
                default:
                    return removes ? Frame.RemovingContainer : Frame.AddingContainer;
            }
        }

        private void Mark(List<Marks> open, bool removes, ref int removed, ref int added)
        {
            if (open.Count == 0)
                return;

            var marks = open[^1];
            if (removes && !marks.Removed)
            {
                removed++;
                open[^1] = marks with { Removed = true };
            }
            else if (!removes && !marks.Added)
            {
                added++;
                open[^1] = marks with { Added = true };
            }

            _groupChanged = true;
        }

        private void Close()
        {
            var frame = _frames[^1];
            _frames.RemoveAt(_frames.Count - 1);
            switch (frame)
            {
                case Frame.Paragraph:
                    var mark = _paragraphs[^1];
                    _paragraphs.RemoveAt(_paragraphs.Count - 1);
                    _paragraphProperties.RemoveAt(_paragraphProperties.Count - 1);
                    _paragraphOrTextBox.RemoveAt(_paragraphOrTextBox.Count - 1);
                    if (mark.Removed || mark.Added)
                        _markedParagraphs--;
                    Apply(StoryEvent.ParagraphEnd, mark);
                    break;
                case Frame.Row:
                    Unmark(_rows, ref _removedRows, ref _addedRows);
                    break;
                case Frame.TextBox:
                    EndLooseLine();
                    _paragraphOrTextBox.RemoveAt(_paragraphOrTextBox.Count - 1);
                    break;
                case Frame.AlternateBranch:
                    CloseBranch(_alternates[^1]);
                    break;
                case Frame.AlternateContent:
                    CloseAlternateContent();
                    break;
                case Frame.Cell:
                    EndLooseLine();
                    Unmark(_cells, ref _removedCells, ref _addedCells);
                    break;
                case Frame.RemovingContainer:
                    _removingContainers--;
                    break;
                case Frame.AddingContainer:
                    _addingContainers--;
                    break;
                case Frame.TabStops:
                    _tabStops--;
                    break;
                case Frame.Text:
                    _insideText = false;
                    _textKind = _insideDeletedText ? StoryEvent.DeletedText : null;
                    break;
                case Frame.DeletedText:
                    _insideDeletedText = false;
                    _textKind = _insideText ? StoryEvent.Text : null;
                    break;
            }
        }

        private static void Unmark(List<Marks> open, ref int removed, ref int added)
        {
            var marks = open[^1];
            open.RemoveAt(open.Count - 1);
            if (marks.Removed)
                removed--;
            if (marks.Added)
                added--;
        }

        private void Apply(StoryEvent storyEvent, Marks mark = default, string text = "")
        {
            if (_alternates.Count > 0 && !string.IsNullOrWhiteSpace(text))
                _alternates[^1].HoldsText = true;

            var runOn = EmissionsFor(storyEvent, mark);
            var shown = Shown(storyEvent, runOn);
            _groupChanged |= shown != runOn;

            if (_return is { } start && shown.R != Emission.Nothing)
            {
                _return = null;
                _shownR.Return(start);
                _groupChanged = true;
            }

            var loose = _paragraphOrTextBox.Count == 0 || !_paragraphOrTextBox[^1];
            // The branches of a block are compared with each other, so no group ends inside one.
            if (_alternates.Count == 0 && shown.EndsGroup && runOn.EndsGroup)
            {
                EndGroup();
                _shownR.Write(storyEvent, shown.R, text, loose, MaxOutputChars);
                StartGroup();
                return;
            }

            if (shown.R == Emission.Text)
                listItems?.Write(_shownR.Position.Length, loose ? null : _paragraphProperties[^1]);

            _shownR.Write(storyEvent, shown.R, text, loose, MaxOutputChars);
            _shownA.Write(storyEvent, shown.A, text, loose, revision.Shown.Space);
            _shownO.Write(storyEvent, shown.O, text, loose, revision.Rejected.Space);
            _runOnR.Write(storyEvent, runOn.R, text, loose, revision.Shown.Space);
            _runOnH.Write(storyEvent, runOn.H, text, loose, revision.Written.Space);
            _runOnA.Write(storyEvent, runOn.A, text, loose, revision.Accepted.Space);
            _runOnO.Write(storyEvent, runOn.O, text, loose, revision.Rejected.Space);
        }

        private bool InsideRemoved =>
            _removingContainers > 0 || _movedFromRanges > 0 || _removedRows > 0 || _removedCells > 0;

        // A deletion inside an insertion is kept by the rejected reading.
        private bool InsideAdded => !InsideRemoved && (_addingContainers > 0 || _addedRows > 0 || _addedCells > 0);

        // What R, A and O write where the page shows something else than the readings that run on. H always runs on.
        private Emissions Shown(StoryEvent storyEvent, Emissions runOn)
        {
            var shown = storyEvent switch
            {
                StoryEvent.Hyphen when _removingContainers == 0 => runOn with { R = Emission.Text },
                StoryEvent.LooseLineEnd => new(EndOf(ShownRHasLooseLine), Emission.Nothing,
                    EndOf(_shownA.HasLooseLine), EndOf(_shownO.HasLooseLine)),
                // #1821: a text box that a change removes or adds takes its lines with it.
                StoryEvent.TextBoxStart or StoryEvent.ParagraphEnd => runOn with
                {
                    A = InsideRemoved ? Emission.Nothing : runOn.A,
                    O = InsideAdded ? Emission.Nothing : runOn.O,
                },
                _ => runOn,
            };

            return _skippedBranches > 0 ? shown with { R = Emission.Nothing } : shown;

            static Emission EndOf(bool looseLine) => looseLine ? Emission.OwnLine : Emission.Nothing;
        }

        private Emissions EmissionsFor(StoryEvent storyEvent, Marks mark)
        {
            // R accepts only the run-level containers; A and O also read deleted rows, cells and moved ranges.
            var runRemoved = _removingContainers > 0;
            var removed = InsideRemoved;
            var added = InsideAdded;

            return storyEvent switch
            {
                StoryEvent.Text => new(
                    runRemoved ? Emission.Separator : Emission.Text,
                    Emission.Text,
                    removed ? Emission.Nothing : Emission.Text,
                    added ? Emission.Nothing : Emission.Text),
                StoryEvent.DeletedText => new(Emission.Nothing, Emission.Nothing, Emission.Nothing, Emission.Text),
                StoryEvent.ParagraphEnd => new(
                    mark.Removed || runRemoved ? Emission.Separator : Emission.LineEnd,
                    Emission.LineEnd,
                    mark.Removed ? Emission.Nothing : Emission.LineEnd,
                    mark.Added ? Emission.Nothing : Emission.LineEnd),
                StoryEvent.Break => new(
                    runRemoved ? Emission.Separator : Emission.LineEnd,
                    Emission.LineEnd,
                    removed ? Emission.Nothing : Emission.LineEnd,
                    added ? Emission.Nothing : Emission.LineEnd),
                StoryEvent.Separator => new(
                    Emission.Separator,
                    Emission.Separator,
                    removed ? Emission.Nothing : Emission.Separator,
                    added ? Emission.Nothing : Emission.Separator),
                StoryEvent.TextBoxStart => new(
                    runRemoved ? Emission.Separator : Emission.OwnLine,
                    Emission.OwnLine,
                    Emission.OwnLine,
                    Emission.OwnLine),
                StoryEvent.Hyphen or StoryEvent.LooseLineEnd => default,
                _ => throw new ArgumentOutOfRangeException(nameof(storyEvent), storyEvent, null),
            };
        }

        private Reading[] Buffered => [_shownA, _shownO, _runOnR, _runOnH, _runOnA, _runOnO];

        private void StartGroup()
        {
            _groupStart = accepted.Length;
            foreach (var reading in Buffered)
                reading.Clear();

            // A group that starts inside an open change carries it.
            _groupChanged = _removingContainers > 0 || _addingContainers > 0 || _movedFromRanges > 0
                || _removedRows > 0 || _addedRows > 0 || _removedCells > 0 || _addedCells > 0 || _markedParagraphs > 0;
        }

        private void EndGroup()
        {
            if (!_groupChanged)
                return;

            if (Buffered.Any(reading => reading.IsCut))
                throw new TextTooLongException();

            var held = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in _shownR.From(_groupStart).Split('\n'))
                held.Add(line.Trim());

            AddMissing(_runOnH, revision.Written);
            AddMissing(_runOnA, revision.Accepted);
            AddMissing(_runOnR, revision.Shown);
            AddMissing(_shownA, revision.Shown);
            // Last, so what stands here is what only a tracked change took away (#2556).
            AddMissing(_runOnO, revision.Rejected);
            AddMissing(_shownO, revision.Rejected);

            // The scan never reads across a line end, and the whitespace around a line changes no match.
            void AddMissing(Reading reading, Room room)
            {
                foreach (var line in reading.From(0).Split('\n'))
                    if (held.Add(line.Trim()))
                        room.Add(line);
            }
        }
    }

    // One of RevisionText's rooms, MaxOutputChars long, alone or together with another.
    private sealed class Room
    {
        private readonly StringBuilder _text = new();

        public Room? SharesWith { get; set; }

        public int Space => MaxOutputChars - _text.Length - (SharesWith?.Length ?? 0);

        public int Length
        {
            get => _text.Length;
            set => _text.Length = value;
        }

        // Adds the line on a line of its own, so no candidate spans two readings.
        public void Add(string line)
        {
            StartOwnLine(_text);
            if (line.Length > Space)
                throw new TextTooLongException();

            _text.Append(line);
        }

        public override string ToString() => Normalize(_text.ToString());
    }

    // #1803: RevisionText's rooms for one kind of story. H has a room of its own, so A and O can never crowd out what
    // H reaches, and the scan keeps everything it read before tracked changes were read. A and O share one length, and
    // stand apart so that what a tracked change took away can be told from the rest (#2556). #2465: the page's readings
    // share a room with the R that runs on, so they take nothing from what the others reach.
    private sealed class RevisionRooms
    {
        public RevisionRooms()
        {
            Accepted.SharesWith = Rejected;
            Rejected.SharesWith = Accepted;
        }

        public Room Written { get; } = new();

        public Room Accepted { get; } = new();

        public Room Shown { get; } = new();

        public Room Rejected { get; } = new();

        public (int Written, int Accepted, int Shown, int Rejected) Mark() =>
            (Written.Length, Accepted.Length, Shown.Length, Rejected.Length);

        public void RollBack((int Written, int Accepted, int Shown, int Rejected) mark)
        {
            Written.Length = mark.Written;
            Accepted.Length = mark.Accepted;
            Shown.Length = mark.Shown;
            Rejected.Length = mark.Rejected;
        }

        /// <summary>The story's own text read again.</summary>
        public string Reread() => Joined(Written, Accepted, Shown);

        /// <summary>What a tracked change took away.</summary>
        public string TakenAway() => Rejected.ToString();

        private static string Joined(params Room[] rooms) => JoinLines(rooms.Select(room => room.ToString()));
    }
}
