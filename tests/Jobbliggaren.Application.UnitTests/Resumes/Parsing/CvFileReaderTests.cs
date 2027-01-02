using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.StubCvReader;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2538: what reading one CV file may cost, and that the reader process returns what the extractor and the
// layout analyser return in this one.
[Collection("CvReaderProcess")]
public sealed class CvFileReaderTests : IDisposable
{
    // For every test that is not about time, so that a machine slow to start a process does not fail it. It covers the
    // start only: once started, a reader ends itself after the production deadline and five seconds, whatever the
    // host was given.
    private static readonly TimeSpan TimeForASlowStart = PdfReaderLimits.Deadline * 10;

    private readonly CvFileReader _reader = new(NullLogger<CvFileReader>.Instance, TimeForASlowStart);

    static CvFileReaderTests() => QuestPDF.Settings.License = LicenseType.Community;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _reader.Dispose();

    [Fact]
    public async Task ReadAsync_ARealPdf_GivesTheSameReadingAsInThisProcess()
    {
        var pdf = Cv(pages: 2);

        var reading = await _reader.ReadAsync(pdf, CvFileKind.Pdf, Ct);

        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(pdf, CvFileKind.Pdf, Ct);
        extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
        extraction.RawText.ShouldContain("Göteborg");
        ShouldBeTheSame(reading.Extraction, extraction);
        ShouldBeTheSame(reading.Segmentation, CvParsingLexiconFixture.Segmenter().Segment(extraction.RawText, extraction.Provenance));
        ShouldBeTheSame(reading.Layout, PdfPigCvLayoutAnalyzer.Analyze(pdf, CvFileKind.Pdf, Ct));
    }

    [Fact]
    public async Task ReadAsync_ARealDocx_GivesTheSameReadingAsInThisProcess()
    {
        var docx = Word(package =>
        {
            Part(package, "word/document.xml", Body(
                "<w:p><w:r><w:t>Anna Andersson, Göteborg</w:t></w:r></w:p>"
                + "<w:p><w:r><w:t>Erfarenhet </w:t></w:r><w:ins w:id=\"1\"><w:r><w:t>och mer</w:t></w:r></w:ins></w:p>"));
            Part(package, "word/_rels/document.xml.rels", $"""
                <Relationships xmlns="{Relationships}"><Relationship Id="h" Type="{OfficeRelationships}/header" Target="header1.xml"/></Relationships>
                """);
            Part(package, "word/header1.xml", $"<w:hdr xmlns:w=\"{Wordprocessing}\"><w:p><w:r><w:t>Sidhuvud</w:t></w:r></w:p></w:hdr>");
        });

        var reading = await _reader.ReadAsync(docx, CvFileKind.Docx, Ct);

        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(docx, CvFileKind.Docx, Ct);
        extraction.RawText.ShouldContain("Göteborg");
        extraction.AuxiliaryText.ShouldBe("Sidhuvud");
        extraction.RevisionText.ShouldNotBeEmpty();
        ShouldBeTheSame(reading.Extraction, extraction);
        ShouldBeTheSame(reading.Segmentation, CvParsingLexiconFixture.Segmenter().Segment(extraction.RawText, extraction.Provenance));
        reading.Layout.ShouldBe(CvLayoutMetrics.NotApplicable(docx.Length));
    }

    // The segmenter reads which lines are items of a Word list. It gets that in the reader process, and nobody after it does.
    [Fact]
    public async Task ReadAsync_AWordList_IsSegmentedWithItsLinesProvenance_WhichStaysInTheReader()
    {
        static string Item(string text) =>
            $"<w:p><w:pPr><w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr></w:pPr><w:r><w:t>{text}</w:t></w:r></w:p>";
        var docx = Word(package => Part(package, "word/document.xml", Body(
            Paragraph("Erfarenhet") + Paragraph("Testledare, Exempel AB") + Paragraph("2020 - 2023") + Paragraph(" ")
            + Item("Testade betalflöden") + Item("Byggde testmiljö") + Paragraph("Testare, Prov AB") + Paragraph("2017 - 2020")
            + Paragraph(" ") + Item("Skrev testfall") + Item("Ledde ett team"))));

        var reading = await _reader.ReadAsync(docx, CvFileKind.Docx, Ct);

        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(docx, CvFileKind.Docx, Ct);
        var segmenter = CvParsingLexiconFixture.Segmenter();
        ShouldBeTheSame(reading.Segmentation, segmenter.Segment(extraction.RawText, extraction.Provenance));
        JsonSerializer.Serialize(reading.Segmentation).ShouldNotBe(
            JsonSerializer.Serialize(segmenter.Segment(extraction.RawText, CvTextProvenance.None)));
        reading.Extraction.Provenance.ShouldBeSameAs(CvTextProvenance.None);
    }

    // The header is what the personnummer scan would miss.
    [Theory]
    [InlineData("word/document.xml")]
    [InlineData("/word/document.xml")]
    [InlineData("Word/Document.xml")]
    public async Task ReadAsync_ADocx_FindsItsPartsHoweverThePackageWritesTheirNames(string mainPart)
    {
        var docx = Word(
            package =>
            {
                Part(package, "word/document.xml", Body("<w:p><w:r><w:t>Anna</w:t></w:r></w:p>"));
                Part(package, "word/_rels/document.xml.rels", $"""
                    <Relationships xmlns="{Relationships}"><Relationship Id="h" Type="{OfficeRelationships}/header" Target="Header1.xml"/></Relationships>
                    """);
                Part(package, "word/header1.xml", $"<w:hdr xmlns:w=\"{Wordprocessing}\"><w:p><w:r><w:t>Sidhuvud</w:t></w:r></w:p></w:hdr>");
            },
            mainPart: mainPart);

        var extraction = (await _reader.ReadAsync(docx, CvFileKind.Docx, Ct)).Extraction;

        extraction.RawText.ShouldBe("Anna");
        extraction.AuxiliaryText.ShouldBe("Sidhuvud");
    }

    [Fact]
    public async Task ReadAsync_ADocxAtTheDeadline_IsRefusedWhole()
    {
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance, TimeSpan.Zero);
        var docx = Word(package => Part(package, "word/document.xml", Body("<w:p><w:r><w:t>Anna</w:t></w:r></w:p>")));

        ShouldBeRefused(
            await reader.ReadAsync(docx, CvFileKind.Docx, Ct),
            CvExtractionStatus.TimedOut, CvLayoutMetrics.NotApplicable(docx.Length));
    }

    [Fact]
    public async Task ReadAsync_AFileThatIsNoDocx_IsEmptyAndNotRefused()
    {
        var reading = await _reader.ReadAsync("PK no more"u8.ToArray(), CvFileKind.Docx, Ct);

        reading.Extraction.Status.ShouldBe(CvExtractionStatus.Empty);
        reading.Layout.GeometryStatus.ShouldBe(LayoutGeometryStatus.NotApplicable);
    }

    [Fact]
    public async Task ReadAsync_AFileThatIsNoPdf_IsEmptyAndNotRefused()
    {
        var reading = await _reader.ReadAsync("%PDF-1.7 no more"u8.ToArray(), CvFileKind.Pdf, Ct);

        reading.Extraction.Status.ShouldBe(CvExtractionStatus.Empty);
        reading.Layout.GeometryStatus.ShouldBe(LayoutGeometryStatus.Failed);
    }

    [Theory]
    [InlineData(PdfReaderLimitsUnderTest.Letters)]
    [InlineData(PdfReaderLimitsUnderTest.Unpacked)]
    public async Task ReadAsync_APdfOverTheHeapLimit_IsRefusedWhole(PdfReaderLimitsUnderTest what)
    {
        var pdf = what == PdfReaderLimitsUnderTest.Letters
            ? OnePage(OverTheHeapLimit())
            : OnePage(new string(' ', 400_000_000));

        var reading = await _reader.ReadAsync(pdf, CvFileKind.Pdf, Ct);

        ShouldBeRefused(reading, CvExtractionStatus.ReaderStopped, CvLayoutMetrics.Failed(pdf.Length));
    }

    // Small as a file and as text; its letters are not.
    private static string OverTheHeapLimit() =>
        $"BT /F1 10 Tf ({string.Concat(Enumerable.Repeat("abcd efg ", 100_000))}) Tj ET";

    [Fact]
    public async Task ReadAsync_AtTheDeadline_EndsTheReaderAndRefusesTheFile()
    {
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance, TimeSpan.Zero);
        var pdf = Cv(pages: 1);

        ShouldBeRefused(
            await reader.ReadAsync(pdf, CvFileKind.Pdf, Ct),
            CvExtractionStatus.TimedOut, CvLayoutMetrics.Failed(pdf.Length));
    }

    // #2556: a quote that never closes, before a long text, in several parts. Its end is looked for once
    // and not for every folder, so the file is read in the time production gives.
    [Fact]
    public async Task ReadAsync_LongFieldCodesWithAnOpenQuote_AreReadInTheTimeProductionGives()
    {
        const string Number = "7000000001";
        var code = string.Concat(Enumerable.Repeat("/WebArchiveCopyPasteTempFiles/", 120_000));
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance);

        var reading = await reader.ReadAsync(
            Word(package =>
            {
                Part(package, "word/document.xml", Body("<w:p><w:r><w:t>Anna Andersson</w:t></w:r></w:p>"));
                for (var i = 1; i <= 6; i++)
                {
                    Part(package, $"customXml/item{i}.xml",
                        $"<w:instrText xmlns:w=\"{Wordprocessing}\">INCLUDEPICTURE \"{code} {Number}</w:instrText>");
                }
            }),
            CvFileKind.Docx, Ct);

        reading.Extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
        reading.Extraction.NumbersBesideText.ShouldBe(Number);
        reading.Extraction.Unread.Any.ShouldBeFalse();
    }

    // #2556: a segmenter that never answers, on one line of text, so that the segmenter is reached long before the
    // deadline. What the segmenter does with a text is no part of what the reader has read by then, so the file is
    // refused and not kept without its sections.
    [Fact]
    public async Task ReadAsync_WhenTheSegmenterNeverAnswers_IsRefusedAtTheDeadline()
    {
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance, TimeSpan.FromSeconds(5), StubReader);
        var docx = Word(package => Part(package, "word/document.xml", Body(Paragraph("Anna Andersson"))));
        var clock = Stopwatch.StartNew();

        var reading = await reader.ReadAsync(docx, CvFileKind.Docx, Ct);

        // No upper limit: on a busy machine the reader waits for its turn. Without the host's deadline the reader would
        // end itself, and the file would be ReaderStopped.
        clock.Elapsed.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(5));
        ShouldBeRefused(reading, CvExtractionStatus.TimedOut, CvLayoutMetrics.NotApplicable(docx.Length));
    }

    [Fact]
    public async Task ReadAsync_OfTheLargestText_IsReadAndSegmented()
    {
        var reading = await _reader.ReadAsync(OfTheLargestText(), CvFileKind.Docx, Ct);

        reading.Extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
        reading.Extraction.RawText.Length.ShouldBeInRange(990_000, 1_000_000);
        reading.Segmentation.ShouldNotBeNull().Content.Experience.ShouldNotBeEmpty();
    }

    // The most text and the most lines a saved CV may hold, in the time and memory production gives.
    [Theory]
    [InlineData(CvFileKind.Pdf)]
    [InlineData(CvFileKind.Docx)]
    public async Task ReadAsync_TheLargestCvThatCanBeSaved_IsReadInTheTimeProductionGives(CvFileKind kind)
    {
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance);

        var reading = await reader.ReadAsync(OfTheLargestCv(kind), kind, Ct);

        reading.Extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
        var size = CvSize.Of(reading.Extraction.RawText);
        size.Validate().IsSuccess.ShouldBeTrue();
        size.Characters.ShouldBeGreaterThan(190_000);
        size.Lines.ShouldBeGreaterThan(9_800);
        reading.Segmentation.ShouldNotBeNull().Content.Experience.ShouldNotBeEmpty();
    }

    // #2556: as many earlier versions as are read, of a CV with a photo and much that is drawn, in the time and memory
    // production gives. The number stands in the first one only.
    [Fact]
    public async Task ReadAsync_APdfSavedManyTimes_IsReadInTheTimeProductionGives()
    {
        const string Number = "7000000001";
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance);

        var reading = await reader.ReadAsync(SavedManyTimes(Number), CvFileKind.Pdf, Ct);

        reading.Extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
        reading.Extraction.Unread.Any.ShouldBeFalse();
        reading.Extraction.NumbersBesideText.ShouldBe(Number);
        reading.Segmentation.ShouldNotBeNull().Content.Experience.ShouldNotBeEmpty();
    }

    private static byte[] SavedManyTimes(string number)
    {
        const int PhotoSide = 1_000, Shapes = 11_000;
        var job = "(Kock, Exempelbolaget AB) Tj T* (2019 - 2024) Tj T* (Lagade mat) Tj T* ";
        var cv = $"BT /F1 11 Tf 14 TL 40 780 Td (Anna Andersson) Tj T* (Arbetslivserfarenhet) Tj T* {string.Concat(Enumerable.Repeat(job, 16))}ET\n";
        var shapes = string.Concat(Enumerable.Range(0, Shapes).Select(i => $"{i % 500} {i / 500} m {i % 500 + 3} {i / 500 + 3} l S\n"));
        var photo = new byte[PhotoSide * PhotoSide * 3];
        new Random(1).NextBytes(photo);

        using var pdf = new MemoryStream();
        pdf.Write(OnePage(cv.Replace("Anna Andersson", number, StringComparison.Ordinal)));
        Save(pdf,
            (6, $"/Type/XObject/Subtype/Image/Width {PhotoSide}/Height {PhotoSide}/ColorSpace/DeviceRGB/BitsPerComponent 8", photo),
            (3, "/Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<</F1 5 0 R>>/XObject<</I 6 0 R>>>>/Contents 4 0 R", null));
        // The one without the photo and the one with it are the first two, and the last one is not an earlier version.
        for (var version = 2; version <= PdfEarlierVersions.MaxVersions; version++)
            Save(pdf, (4, "", Encoding.ASCII.GetBytes($"{cv}q 100 0 0 100 450 700 cm /I Do Q\n{shapes}")));
        return pdf.ToArray();
    }

    // #2556: the last version is read first, and an earlier one that takes too long or too much memory is given up. The
    // library cannot be stopped inside a page, and says nothing of the memory that ran out there.
    [Theory]
    [InlineData("memory")]
    [InlineData("time")]
    public async Task ReadAsync_APdfWithAnEarlierVersionOverALimitOfTheReader_IsReadAndNotKept(string limit)
    {
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance);
        using var pdf = new MemoryStream();
        pdf.Write(OnePage(limit == "memory" ? OverTheHeapLimit() : "/A Do"));
        // Each draws the next one a thousand times.
        string Times(string next) => string.Concat(Enumerable.Repeat($"/{next} Do\n", 1_000));
        const string Form = "/Type/XObject/Subtype/Form/BBox[0 0 595 842]/Resources<</XObject<</B 7 0 R/C 8 0 R/D 9 0 R>>>>";
        Save(pdf,
            (3, "/Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<</F1 5 0 R>>/XObject<</A 6 0 R>>>>/Contents 4 0 R", null),
            (6, Form, Encoding.ASCII.GetBytes(Times("B"))), (7, Form, Encoding.ASCII.GetBytes(Times("C"))),
            (8, Form, Encoding.ASCII.GetBytes(Times("D"))), (9, Form, Encoding.ASCII.GetBytes("q Q")));
        Save(pdf, (4, "", Encoding.ASCII.GetBytes("BT /F1 11 Tf 40 780 Td (Anna Andersson) Tj ET")));

        var reading = await reader.ReadAsync(pdf.ToArray(), CvFileKind.Pdf, Ct);

        reading.Extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
        reading.Extraction.RawText.ShouldBe("Anna Andersson");
        reading.Extraction.Unread.HasOtherPart.ShouldBeTrue();
        reading.Segmentation.ShouldNotBeNull();
    }

    // What a program adds to a file when it saves a change: the objects that changed, a table of them, and an end mark.
    private static void Save(MemoryStream pdf, params (int Number, string Entries, byte[]? Stream)[] changed)
    {
        void Text(string text) => pdf.Write(Encoding.ASCII.GetBytes(text));
        var end = Encoding.ASCII.GetString(pdf.GetBuffer(), (int)pdf.Length - 30, 30);
        var previous = end[(end.IndexOf('\n', end.IndexOf("startxref", StringComparison.Ordinal)) + 1)..].Split('\n')[0];
        var table = new StringBuilder("\nxref\n");
        foreach (var (number, entries, stream) in changed)
        {
            Text("\n");
            table.Append(CultureInfo.InvariantCulture, $"{number} 1\n{pdf.Position:D10} 00000 n \n");
            Text($"{number} 0 obj\n<<{entries}{(stream is null ? "" : $"/Length {stream.Length}")}>>\n");
            if (stream is not null)
            {
                Text("stream\n");
                pdf.Write(stream);
                Text("\nendstream\n");
            }

            Text("endobj");
        }

        var place = pdf.Position + 1;
        Text($"{table}trailer<</Size 10/Root 1 0 R/Prev {previous}>>\nstartxref\n{place}\n%%EOF");
    }

    private static byte[] OfTheLargestCv(CvFileKind kind)
    {
        const int Pages = 50;
        string[] job = ["Kock, Exempelbolaget AB", "2019 - 2024", "Lagade mat och bakade", "Planerade alla menyer"];
        string[] page = ["Arbetslivserfarenhet", .. Enumerable.Repeat(job, 49).SelectMany(lines => lines)];
        return kind == CvFileKind.Pdf
            ? OnePage($"BT /F1 3 Tf 4 TL 40 820 Td {string.Concat(page.Select(line => $"({line}) Tj T* "))}ET", Pages)
            : Word(package => Part(package, "word/document.xml", Body(
                string.Concat(Enumerable.Repeat(string.Concat(page.Select(Paragraph)), Pages)))));
    }

    // A bug in the segmenter says nothing about the file, and its exception may quote the CV.
    [Fact]
    public async Task ReadAsync_WhenTheSegmenterThrows_IsAFaultThatQuotesNothing()
    {
        var log = new CapturingLogger<CvFileReader>();
        using var reader = new CvFileReader(log, TimeForASlowStart, StubReader);

        var fault = await Should.ThrowAsync<InvalidOperationException>(async () => await reader.ReadAsync(
            Word(package => Part(package, "word/document.xml", Body(Paragraph(StubCvReaderProgram.Throws + " Anna Andersson")))),
            CvFileKind.Docx, Ct));

        fault.ToString().ShouldNotContain("Anna");
        fault.Message.ShouldContain("segmented");
        log.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReadAsync_WhenTheSegmenterHidesThatTheMemoryRanOut_IsRefused()
    {
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance, TimeForASlowStart, StubReader);
        var docx = Word(package => Part(package, "word/document.xml", Body(Paragraph(StubCvReaderProgram.RunsOutOfMemory))));

        ShouldBeRefused(
            await reader.ReadAsync(docx, CvFileKind.Docx, Ct),
            CvExtractionStatus.ReaderStopped, CvLayoutMetrics.NotApplicable(docx.Length));
    }

    private static string StubReader => Path.Combine(AppContext.BaseDirectory, "Jobbliggaren.StubCvReader.dll");

    private static string Paragraph(string text) => $"<w:p><w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r></w:p>";

    // An ordinary CV's lines, repeated to just under the longest text the reader gives.
    private static byte[] OfTheLargestText()
    {
        string[] job = ["Systemutvecklare, Exempelbolaget AB", "2019 - 2024", "Ansvarade för drift och förvaltning av system.", " "];
        var entry = string.Concat(job.Select(Paragraph));
        var jobs = 995_000 / job.Sum(line => line.Length + 1);
        return Word(package => Part(package, "word/document.xml", Body(
            Paragraph("Anna Andersson") + Paragraph("Erfarenhet") + string.Concat(Enumerable.Repeat(entry, jobs)))));
    }

    [Fact]
    public async Task ReadAsync_WhenTheReaderCannotStart_IsAFaultAndNotARefusedFile()
    {
        var missing = Path.Combine(AppContext.BaseDirectory, "no-such-reader.dll");
        using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance, TimeForASlowStart, missing);

        await Should.ThrowAsync<InvalidOperationException>(
            async () => await reader.ReadAsync(Cv(pages: 1), CvFileKind.Pdf, Ct));
    }

    // The kernel does this when the container is out of memory, and it says nothing about the file (#2554).
    [Fact]
    public async Task ReadAsync_WhenTheReaderIsKilledFromOutside_IsAFaultAndNotARefusedFile()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The exit code and /proc are Linux's.");
        var folder = Path.Combine(Path.GetTempPath(), $"jbl-reader-{Guid.NewGuid():N}");
        Directory.CreateSymbolicLink(folder, AppContext.BaseDirectory);
        try
        {
            // A path of its own, so the test finds its own reader among those of other tests.
            var path = Path.Combine(folder, CvFileReader.ReaderAssembly);
            using var reader = new CvFileReader(NullLogger<CvFileReader>.Instance, TimeForASlowStart, path);
            var reading = reader.ReadAsync(Cv(pages: 50), CvFileKind.Pdf, Ct).AsTask();

            using var process = Process.GetProcesses().Single(candidate => CommandLineOf(candidate).Contains(path, StringComparison.Ordinal));
            // It raises its score just before it says that it has started.
            while (File.ReadAllText($"/proc/{process.Id}/oom_score_adj").Trim() != "1000")
                await Task.Delay(5, Ct);
            await Task.Delay(50, Ct);
            process.Kill();

            (await Should.ThrowAsync<InvalidOperationException>(() => reading)).Message.ShouldContain("from outside");
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    private static string CommandLineOf(Process process)
    {
        try
        {
            return File.ReadAllText($"/proc/{process.Id}/cmdline");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    // The reader needs the container's memory, so what earlier files left behind goes first (#2554).
    [Fact]
    public async Task ReadAsync_ALargeFile_ReturnsWhatEarlierFilesLeftBehindBeforeTheReaderStarts()
    {
        var earlier = LeftBehind();
        var large = new byte[PdfReaderLimits.BytesBeforeMemoryIsReturned];
        "%PDF-1.7 no more"u8.CopyTo(large);

        await _reader.ReadAsync(large, CvFileKind.Pdf, Ct);

        earlier.IsAlive.ShouldBeFalse();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference LeftBehind() => new(new byte[8 * 1024 * 1024]);

    [Theory]
    [InlineData("reader.dll")]
    [InlineData("reader.runtimeconfig.json")]
    [InlineData("reader.deps.json")]
    [InlineData("Some.Library.dll")]
    [InlineData("dotnet")]
    public void EnsureReaderIsDeployed_WithoutAFileTheReaderNeeds_StopsTheHost(string missing)
    {
        var folder = Directory.CreateTempSubdirectory("jbl-reader-");
        try
        {
            foreach (var name in new[] { "reader.dll", "reader.runtimeconfig.json", "Some.Library.dll", "dotnet" })
                File.WriteAllText(Path.Combine(folder.FullName, name), string.Empty);
            File.WriteAllText(Path.Combine(folder.FullName, "reader.deps.json"), """
                {"targets":{"net":{"reader/1.0":{},"Some.Library/2.0":{"runtime":{"lib/net8.0/Some.Library.dll":{}}}}}}
                """);

            void Check() => CvFileReader.EnsureReaderIsDeployed(
                Path.Combine(folder.FullName, "reader.dll"), Path.Combine(folder.FullName, "dotnet"));

            Check();
            File.Delete(Path.Combine(folder.FullName, missing));
            Should.Throw<InvalidOperationException>(Check).Message.ShouldContain(missing);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_WhenTheCallerGivesUp_IsCancelledAndNotRefused()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var started = Stopwatch.GetTimestamp();

        // The call returns with the reader process running.
        var reading = _reader.ReadAsync(Cv(pages: 40), CvFileKind.Pdf, caller.Token).AsTask();
        await caller.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(async () => await reading);

        Stopwatch.GetElapsedTime(started).ShouldBeLessThan(PdfReaderLimits.Deadline);
        // The slot is free again.
        (await _reader.ReadAsync(Cv(pages: 1), CvFileKind.Pdf, Ct))
            .Extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
    }

    [Theory]
    [InlineData(50, CvExtractionStatus.Extracted)]
    [InlineData(51, CvExtractionStatus.TooManyPages)]
    public async Task ReadAsync_APdfOverFiftyPages_IsRefusedAndNotReadInPart(int pages, CvExtractionStatus expected)
    {
        var reading = await _reader.ReadAsync(Cv(pages), CvFileKind.Pdf, Ct);

        reading.Extraction.Status.ShouldBe(expected);
        if (expected == CvExtractionStatus.TooManyPages)
            reading.Extraction.RawText.ShouldBeEmpty();
        else
            reading.Extraction.RawText.ShouldContain($"Sida {pages}.");
    }

    // Both files are over the page limit, which is known before a page is loaded. What loading one would lead to
    // must not take the reason's place (#2584).
    [Fact]
    public async Task ReadAsync_APdfOverFiftyPagesWithAPageThatCannotBeLoaded_IsRefusedForItsPages()
    {
        // The page names a font it does not have.
        var pdf = OnePage("BT /F9 10 Tf (Testa Testsson) Tj ET", pages: 51);
        PdfPigCvLayoutAnalyzer.Analyze(pdf, CvFileKind.Pdf, Ct).ShouldBe(CvLayoutMetrics.Failed(pdf.Length));

        ShouldBeRefused(
            await _reader.ReadAsync(pdf, CvFileKind.Pdf, Ct),
            CvExtractionStatus.TooManyPages, CvLayoutMetrics.Failed(pdf.Length));
    }

    [Fact]
    public async Task ReadAsync_APdfOverFiftyPagesAndOverTheHeapLimit_IsRefusedForItsPages()
    {
        var pdf = OnePage(OverTheHeapLimit(), pages: 51);

        ShouldBeRefused(
            await _reader.ReadAsync(pdf, CvFileKind.Pdf, Ct),
            CvExtractionStatus.TooManyPages, CvLayoutMetrics.Failed(pdf.Length));
    }

    [Fact]
    public async Task ReadAsync_ADocxOverTheTextLimit_IsRefusedForItsText()
    {
        var text = new string('a', 1_000_001);
        var docx = Word(package => Part(package, "word/document.xml", Body($"<w:p><w:r><w:t>{text}</w:t></w:r></w:p>")));

        ShouldBeRefused(
            await _reader.ReadAsync(docx, CvFileKind.Docx, Ct),
            CvExtractionStatus.TooDemanding, CvLayoutMetrics.NotApplicable(docx.Length));
    }

    [Fact]
    public async Task ReadAsync_AShortPdfOverTheTextLimit_IsRefusedForItsText()
    {
        var line = string.Concat(Enumerable.Repeat("abcd efg ", 3_000));
        var pdf = OnePage($"BT /F1 10 Tf ({line}) Tj ET", pages: 40);

        ShouldBeRefused(
            await _reader.ReadAsync(pdf, CvFileKind.Pdf, Ct),
            CvExtractionStatus.TooDemanding, CvLayoutMetrics.Failed(pdf.Length));
    }

    // #2584: what the log may hold about a file the reader answered for. Production keeps Information.
    [Theory]
    [InlineData(1, CvExtractionStatus.Extracted)]
    [InlineData(51, CvExtractionStatus.TooManyPages)]
    public async Task ReadAsync_AnAnswerFromTheReader_LogsKindSizeTimeAndStatusAndNothingElse(
        int pages, CvExtractionStatus status)
    {
        var log = new CapturingLogger<CvFileReader>();
        using var reader = new CvFileReader(log, TimeForASlowStart);
        var pdf = Cv(pages);

        await reader.ReadAsync(pdf, CvFileKind.Pdf, Ct);

        var (level, eventId, message) = log.Records.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Information);
        eventId.ShouldBe(25840);
        message.ShouldMatch(
            $@"^A CV file was read\. Kind: Pdf, bytes: {pdf.Length}, elapsed ms: \d+, status: {status}, exit code: -?\d+$");
    }

    [Fact]
    public async Task ReadAsync_AtTheDeadline_LogsARefusalAndNoRead()
    {
        var log = new CapturingLogger<CvFileReader>();
        using var reader = new CvFileReader(log, TimeSpan.Zero);

        await reader.ReadAsync(Cv(pages: 1), CvFileKind.Pdf, Ct);

        var (level, eventId, message) = log.Records.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Warning);
        eventId.ShouldBe(25380);
        message.ShouldContain("deadline reached: True");
    }

    [Fact]
    public void Answer_CarriesEveryPartUnchanged_ALoneSurrogateIncluded()
    {
        const string RawText = "Å\uD800\nrad två\nrad tre";
        var reading = new CvFileReading(
            new CvExtractionResult(RawText, CvExtractionStatus.Extracted, "sidhuvud", "ändrat")
            {
                RereadLength = 3,
                NumbersBesideText = "7000000001",
                Unread = new UnreadParts([2, 7], HasOtherPart: true),
            },
            CvLayoutMetrics.Analyzed(1234, 2, null, [new CvFontRun("ABCDEF+Lato", 11, 5_000_000_000)]),
            Sections());

        using var answer = new MemoryStream();
        PdfReaderAnswer.Write(answer, reading);
        var read = PdfReaderAnswer.TryRead(answer.ToArray()).ShouldNotBeNull();

        ShouldBeTheSame(read.Extraction, reading.Extraction);
        ShouldBeTheSame(read.Layout, reading.Layout);
        ShouldBeTheSame(read.Segmentation, reading.Segmentation);
    }

    [Fact]
    public void Answer_ThatIsCutShortOrClaimsMoreThanItHolds_IsNoReading()
    {
        using var answer = new MemoryStream();
        PdfReaderAnswer.Write(answer, new CvFileReading(
            new CvExtractionResult("text", CvExtractionStatus.Extracted, string.Empty, string.Empty),
            CvLayoutMetrics.Failed(1),
            Sections()));
        var bytes = answer.ToArray();

        for (var length = 0; length < bytes.Length; length++)
            PdfReaderAnswer.TryRead(bytes.AsMemory(0, length)).ShouldBeNull();

        PdfReaderAnswer.TryRead((byte[])[.. bytes, 0]).ShouldBeNull();
        // The length of the first text.
        BitConverter.GetBytes(int.MaxValue).CopyTo(bytes, sizeof(int));
        PdfReaderAnswer.TryRead(bytes).ShouldBeNull();
    }

    [Fact]
    public void Answer_WithAnUnreadPageNoPdfHas_IsNoReading()
    {
        using var answer = new MemoryStream();
        PdfReaderAnswer.Write(answer, new CvFileReading(
            new CvExtractionResult("text", CvExtractionStatus.Extracted, string.Empty, string.Empty)
            {
                Unread = new UnreadParts([0], HasOtherPart: false),
            },
            CvLayoutMetrics.Failed(1),
            Sections()));

        PdfReaderAnswer.TryRead(answer.ToArray()).ShouldBeNull();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public void Answer_WhoseRereadTextIsNotAPartOfTheFurtherReadings_IsNoReading(int length)
    {
        using var answer = new MemoryStream();
        PdfReaderAnswer.Write(answer, new CvFileReading(
            new CvExtractionResult("text", CvExtractionStatus.Extracted, string.Empty, "ändrat") { RereadLength = length },
            CvLayoutMetrics.Failed(1),
            Sections()));

        PdfReaderAnswer.TryRead(answer.ToArray()).ShouldBeNull();
    }

    private static void ShouldBeRefused(CvFileReading reading, CvExtractionStatus reason, CvLayoutMetrics layout)
    {
        reading.Extraction.Status.ShouldBe(reason);
        reading.Extraction.RawText.ShouldBeEmpty();
        reading.Layout.ShouldBe(layout);
        reading.Segmentation.ShouldBeNull();
    }

    // #2556: a reader taken over by a file must not be able to fill this process's memory with what it answers.
    [Theory]
    [InlineData(1, 7_000_000, true)]
    [InlineData(1, 9_000_000, false)]
    [InlineData(3_500_000, 1_000, true)]
    [InlineData(5_000_000, 1_000, false)]
    public void Answer_WithMoreThanAReadingOrItsSectionsMayTake_IsNoReading(int text, int sections, bool isAReading)
    {
        using var answer = new MemoryStream();
        PdfReaderAnswer.Write(answer, new CvFileReading(
            new CvExtractionResult(new string('a', text), CvExtractionStatus.Extracted, string.Empty, string.Empty),
            CvLayoutMetrics.Failed(1),
            new ResumeSegmentationResult(
                new ParsedResumeContent(new ParsedContact(null, null, null, null)) { Profile = new string('a', sections) },
                ResumeLanguage.Sv,
                ParseConfidence.FromSections([]))));

        (PdfReaderAnswer.TryRead(answer.ToArray()) is not null).ShouldBe(isAReading);
    }

    // #2556: sections the types do not allow would fail far from here, as a server error.
    [Theory]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null}}""", true)]
    [InlineData("{}", false)]
    [InlineData("null", false)]
    [InlineData("[]", false)]
    [InlineData("""{"contact":null}""", false)]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"skills":[null]}""", false)]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"experience":["C#",null]}""", false)]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"experience":[{"title":"Kock","organization":null,"period":null,"rawText":null}]}""", false)]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"experience":[{"title":"Kock","organization":null,"period":null,"rawText":"Kock","routedEntriesBefore":0}]}""", true)]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"experience":[{"title":"Kock","organization":null,"period":null,"rawText":"Kock","routedEntriesBefore":-1}]}""", false)]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"education":[{"institution":null,"degree":"Kock","period":null,"rawText":"Kock","routedEntriesBefore":-1}]}""", false)]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"experience":[{"title":"Kock","organization":null,"period":null}]}""", false)]
    [InlineData("""{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"profile":"cut""", false)]
    public void Answer_WithSectionsThatAreNotWhole_IsNoReading(string content, bool isAReading) =>
        (PdfReaderAnswer.TryRead(AnswerWith("{\"contact\"", Encoding.UTF8.GetBytes(content))) is not null).ShouldBe(isAReading);

    [Theory]
    [InlineData("""{"overall":"Degraded","sections":[],"fallback":"None"}""", true)]
    [InlineData("""{"overall":"Certain","sections":[],"fallback":"None"}""", false)]
    [InlineData("""{"overall":1,"sections":[],"fallback":"None"}""", false)]
    public void Answer_WithAConfidenceNoReaderGives_IsNoReading(string confidence, bool isAReading) =>
        (PdfReaderAnswer.TryRead(AnswerWith("{\"overall\"", Encoding.UTF8.GetBytes(confidence))) is not null).ShouldBe(isAReading);

    [Theory]
    [InlineData("Anna", true)]
    [InlineData("Ann\u00ff", false)]
    public void Answer_WithBytesThatAreNoText_IsNoReading(string name, bool isAReading) =>
        (PdfReaderAnswer.TryRead(AnswerWith("{\"contact\"", Encoding.Latin1.GetBytes(
            """{"contact":{"fullName":"NAME","email":null,"phone":null,"location":null}}""".Replace("NAME", name, StringComparison.Ordinal)))) is not null).ShouldBe(isAReading);

    [Theory]
    [InlineData(60, true)]
    [InlineData(70, false)]
    public void Answer_NestedDeeperThanSectionsAre_IsNoReading(int depth, bool isAReading) =>
        (PdfReaderAnswer.TryRead(AnswerWith("{\"contact\"", Encoding.UTF8.GetBytes(
            """{"contact":{"fullName":null,"email":null,"phone":null,"location":null},"other":DEEP}"""
                .Replace("DEEP", new string('[', depth) + new string(']', depth), StringComparison.Ordinal))))
            is not null).ShouldBe(isAReading);

    // The answer with one of its two JSON parts, the one that begins like this, replaced.
    private static byte[] AnswerWith(string part, byte[] other)
    {
        using var answer = new MemoryStream();
        PdfReaderAnswer.Write(answer, new CvFileReading(
            new CvExtractionResult("text", CvExtractionStatus.Extracted, string.Empty, string.Empty),
            CvLayoutMetrics.Failed(1),
            Sections()));
        var bytes = answer.ToArray();
        var start = bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(part));
        var length = BitConverter.ToInt32(bytes, start - sizeof(int));
        return
            [.. bytes[..(start - sizeof(int))], .. BitConverter.GetBytes(other.Length), .. other, .. bytes[(start + length)..]];
    }

    private static ResumeSegmentationResult Sections() => new(
        new ParsedResumeContent(
            new ParsedContact("Åsa \"Anna\" Öberg", "anna@example.com", "070-1234567", null),
            experience: [new ParsedExperience("Kock", "Exempelbolaget & Co", "2020–2024", "Kock\n• Lagade <mat>\u00a0\u2028")]),
        ResumeLanguage.En,
        ParseConfidence.FromSections([new SectionConfidence(ParsedSectionKind.Contact, SectionConfidenceLevel.Confident, ["e-post"])]));

    private static void ShouldBeTheSame(ResumeSegmentationResult? actual, ResumeSegmentationResult? expected) =>
        JsonSerializer.Serialize(actual.ShouldNotBeNull()).ShouldBe(JsonSerializer.Serialize(expected.ShouldNotBeNull()));

    private static void ShouldBeTheSame(CvExtractionResult actual, CvExtractionResult expected)
    {
        actual.Status.ShouldBe(expected.Status);
        string.Equals(actual.RawText, expected.RawText, StringComparison.Ordinal).ShouldBeTrue();
        actual.AuxiliaryText.ShouldBe(expected.AuxiliaryText);
        actual.RevisionText.ShouldBe(expected.RevisionText);
        actual.RereadLength.ShouldBe(expected.RereadLength);
        actual.NumbersBesideText.ShouldBe(expected.NumbersBesideText);
        actual.Unread.Pages.ShouldBe(expected.Unread.Pages);
        actual.Unread.HasOtherPart.ShouldBe(expected.Unread.HasOtherPart);
    }

    private static void ShouldBeTheSame(CvLayoutMetrics actual, CvLayoutMetrics expected)
    {
        (actual with { FontRuns = null }).ShouldBe(expected with { FontRuns = null });
        actual.FontRuns.ShouldBe(expected.FontRuns);
    }

    private static byte[] Cv(int pages) => Document.Create(document =>
    {
        for (var number = 1; number <= pages; number++)
        {
            var page = number;
            document.Page(p =>
            {
                p.Margin(40);
                p.Content().Column(column =>
                {
                    column.Item().Text($"Sida {page}. Anna Andersson, Göteborg").FontSize(16);
                    column.Item().Text("Erfarenhet").Bold();
                    column.Item().Text(string.Join(' ', Enumerable.Repeat("Ansvarade för drift och förvaltning av system.", 12)));
                });
            });
        }
    }).GeneratePdf();

    private const string Wordprocessing = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // A Word package without its parts, which the caller adds.
    private static byte[] Word(
        Action<ZipArchive> parts, string mainPart = "word/document.xml")
    {
        using var docx = new MemoryStream();
        using (var package = new ZipArchive(docx, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part(package, "[Content_Types].xml", $"""
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>
                """);
            Part(package, "_rels/.rels", $"""
                <Relationships xmlns="{Relationships}"><Relationship Id="r" Type="{OfficeRelationships}/officeDocument" Target="{mainPart}"/></Relationships>
                """);
            parts(package);
        }

        return docx.ToArray();
    }

    private static void Part(ZipArchive package, string name, string content)
    {
        using var writer = new StreamWriter(package.CreateEntry(name).Open());
        writer.Write(content);
    }

    private static string Body(string content) =>
        $"<w:document xmlns:w=\"{Wordprocessing}\"><w:body>{content}</w:body></w:document>";

    // A PDF whose pages all show this one content stream, packed.
    private static byte[] OnePage(string content, int pages = 1)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        using (var writer = new StreamWriter(zlib, Encoding.ASCII))
            writer.Write(content);

        using var pdf = new MemoryStream();
        var offsets = new List<long>();
        void Text(string text) => pdf.Write(Encoding.ASCII.GetBytes(text));
        void Start()
        {
            offsets.Add(pdf.Position);
            Text($"{offsets.Count} 0 obj\n");
        }

        Text("%PDF-1.7\n");
        Start();
        Text("<</Type/Catalog/Pages 2 0 R>>\nendobj\n");
        Start();
        Text($"<</Type/Pages/Kids[{string.Concat(Enumerable.Repeat("3 0 R ", pages))}]/Count {pages}>>\nendobj\n");
        Start();
        Text("<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<</F1 5 0 R>>>>/Contents 4 0 R>>\nendobj\n");
        Start();
        Text($"<</Filter/FlateDecode/Length {packed.Length}>>\nstream\n");
        packed.WriteTo(pdf);
        Text("\nendstream\nendobj\n");
        Start();
        Text("<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>\nendobj\n");
        var table = pdf.Position;
        Text($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            Text($"{offset:D10} 00000 n \n");
        Text($"trailer<</Size {offsets.Count + 1}/Root 1 0 R>>\nstartxref\n{table}\n%%EOF");
        return pdf.ToArray();
    }

    public enum PdfReaderLimitsUnderTest
    {
        Letters,
        Unpacked,
    }
}
