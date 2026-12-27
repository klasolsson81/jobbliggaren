using System.Collections.Frozen;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Jobbliggaren.Infrastructure.Common.IO;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The text a Word file holds beside what is read as the CV (#2556): the document's properties, data its fields are
/// filled from, saved building blocks, the workbook behind a chart and any other XML part, and in the CV's own parts
/// what a reader of the page does not see, such as the code of a field or the name of a picture's file. It is for the
/// personnummer scan alone (<see cref="PersonnummerCandidates"/>).
/// <para>A part that cannot be read, or that holds a certificate, makes the file one that is not read in full.</para>
/// </summary>
internal sealed partial class DocxTextBesideStories
{
    // A workbook in the file is a package of its own. One inside that one is not read.
    private const int MaxDepth = 1;

    // As much as an uploaded file may hold.
    internal const int MaxPackageBytes = 10 * 1024 * 1024;

    // Those in the packages in the file counted too. A CV with thousands of pictures has a part for each.
    internal const int MaxParts = 20_000;

    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private const string StrictWordNamespace = "http://purl.oclc.org/ooxml/wordprocessingml/main";

    private const string InkNamespace = "http://www.w3.org/2003/InkML";

    private const string SignatureNamespace = "http://www.w3.org/2000/09/xmldsig#";

    private const string PropertiesNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";

    // Office's own. Their attributes are settings, measures and names of styles, but for those below.
    private static readonly string[] OfficeNamespaces =
    [
        "http://schemas.openxmlformats.org/", "http://purl.oclc.org/ooxml/", "http://schemas.microsoft.com/",
        "urn:schemas-microsoft-com:",
    ];

    // The path of a drawing and the types of a schema.
    private const string W3Namespaces = "http://www.w3.org/";

    // Attributes that hold text somebody wrote, on any of Office's elements.
    private static readonly FrozenSet<string> TextAttributes = FrozenSet.Create(
        StringComparer.Ordinal, "name", "displayName", "descr", "title", "displayText", "value", "v", "author",
        "tooltip", "string", "alt");

    // Elements whose value is such a text: a document variable, a list's own numbering, the label and the choices of a
    // content control, the default, the choices and the help of a form field, a smart tag, and what a table is about.
    private static readonly FrozenSet<string> TextInValue = FrozenSet.Create(
        StringComparer.Ordinal, "docVar", "lvlText", "alias", "tag", "listItem", "default", "statusText", "helpText", "attr",
        "listEntry", "tblCaption", "tblDescription");

    // Inside a paragraph a number may go on from one run of text into the next.
    private static readonly FrozenSet<string> EndsWordText = FrozenSet.Create(StringComparer.Ordinal, "p", "tab", "br", "cr", "tc");

    // They hold no text, so the file is read in full without them.
    private static readonly FrozenSet<string> FormattingParts = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase, "styles.xml", "stylesWithEffects.xml", "fontTable.xml", "webSettings.xml");

    // Pictures, fonts, sound and film.
    private static readonly FrozenSet<string> MediaExtensions = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase, ".jpg", ".jpeg", ".jfif", ".png", ".gif", ".bmp", ".tif", ".tiff", ".emf", ".wmf",
        ".wdp", ".webp", ".ico", ".heic", ".odttf", ".ttf", ".otf", ".fntdata", ".wav", ".mp3", ".m4a", ".mp4", ".mov", ".avi");

    private readonly PersonnummerCandidates _numbers = new();
    private readonly IReadOnlySet<ZipArchiveEntry> _alreadyRead;
    private readonly IReadOnlySet<ZipArchiveEntry> _holdNoDocument;
    private readonly XmlReaderSettings _settings;
    private readonly ByteBudget _budget;
    private readonly CancellationToken _cancellationToken;
    private int _parts;

    private DocxTextBesideStories(
        IReadOnlySet<ZipArchiveEntry> alreadyRead, IReadOnlySet<ZipArchiveEntry> holdNoDocument, XmlReaderSettings settings,
        ByteBudget budget, CancellationToken cancellationToken)
    {
        _alreadyRead = alreadyRead;
        _holdNoDocument = holdNoDocument;
        _settings = settings;
        _budget = budget;
        _cancellationToken = cancellationToken;
    }

    /// <summary>A part could not be read.</summary>
    public bool HasUnreadPart { get; private set; }

    /// <summary>The numbers that may be a personnummer, each on a line of its own.</summary>
    public string Numbers => _numbers.Text;

    /// <param name="archive">The Word file.</param>
    /// <param name="alreadyRead">The parts read as the CV's stories.</param>
    /// <param name="holdNoDocument">Pasted pictures and formulas in a format of their own, see <see cref="DocxUnreadContent"/>.</param>
    /// <param name="settings">Hardened: the file is not trusted.</param>
    /// <param name="budget">What all the parts together may unpack to.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    public static DocxTextBesideStories Of(
        ZipArchive archive, IReadOnlySet<ZipArchiveEntry> alreadyRead, IReadOnlySet<ZipArchiveEntry> holdNoDocument,
        XmlReaderSettings settings, ByteBudget budget, CancellationToken cancellationToken)
    {
        var beside = new DocxTextBesideStories(alreadyRead, holdNoDocument, settings, budget, cancellationToken);
        beside.Read(archive.Entries, depth: 0);
        beside.HasUnreadPart |= beside._numbers.IsFull;
        return beside;
    }

    private void Read(IEnumerable<ZipArchiveEntry> parts, int depth)
    {
        foreach (var part in parts)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (++_parts > MaxParts)
            {
                HasUnreadPart = true;
                return;
            }

            try
            {
                switch (KindOf(part))
                {
                    case Kind.Xml:
                        ReadXml(part, _alreadyRead.Contains(part));
                        break;
                    case Kind.Other:
                        ReadBytes(part);
                        break;
                    case Kind.Package when depth < MaxDepth:
                        using (var inner = new ZipArchive(Capped(part, MaxPackageBytes), ZipArchiveMode.Read))
                            Read(inner.Entries, depth + 1);
                        break;
                    case Kind.OldOffice when _holdNoDocument.Contains(part):
                        break;
                    case Kind.Package or Kind.OldOffice or Kind.Binary:
                        HasUnreadPart = true;
                        break;
                }
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                HasUnreadPart |= !IsWithoutText(part);
            }
        }
    }

    private enum Kind
    {
        Media,
        Other,
        Xml,
        Package,
        OldOffice,
        Binary,
    }

    // By the first bytes: a part may have any name. A picture or a font goes by its name: the first bytes of an embedded
    // font are scrambled and may be those of anything. A drawing in SVG is XML.
    private Kind KindOf(ZipArchiveEntry part)
    {
        if (part.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)
            || (part.FullName.StartsWith("word/media/", StringComparison.OrdinalIgnoreCase) && !IsSvg(part))
            || MediaExtensions.Contains(Path.GetExtension(part.Name)))
            return Kind.Media;

        Span<byte> first = stackalloc byte[4];
        using var stream = Capped(part);
        var read = stream.ReadAtLeast(first, first.Length, throwOnEndOfStream: false);
        return first[..read] switch
        {
            [] => Kind.Media,
            // A picture, whatever its name: JPEG, PNG, GIF, TIFF and EMF.
            [0xFF, 0xD8, ..] or [0x89, (byte)'P', ..] or [(byte)'G', (byte)'I', (byte)'F', (byte)'8']
                or [(byte)'I', (byte)'I', 0x2A, 0] or [(byte)'M', (byte)'M', 0, 0x2A] or [1, 0, 0, 0] => Kind.Media,
            [(byte)'<', ..] or [0xEF, 0xBB, ..] or [0xFE, 0xFF, ..] or [0xFF, 0xFE, ..] => Kind.Xml,
            [(byte)'P', (byte)'K', ..] => Kind.Package,
            // An older Office file, and what an embedded picture or formula lies in.
            [0xD0, 0xCF, ..] => Kind.OldOffice,
            // A PDF and a gzip are packed. Below, what a workbook in Excel's binary format consists of.
            [(byte)'%', (byte)'P', (byte)'D', (byte)'F'] or [0x1F, 0x8B, ..] => Kind.Binary,
            _ when part.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) => Kind.Xml,
            _ when part.FullName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) =>
                part.Name.StartsWith("printerSettings", StringComparison.OrdinalIgnoreCase) ? Kind.Media : Kind.Binary,
            _ => Kind.Other,
        };
    }

    // Formatting and drawings.
    private static bool IsWithoutText(ZipArchiveEntry part) =>
        FormattingParts.Contains(part.Name)
        || part.Name.StartsWith("theme", StringComparison.OrdinalIgnoreCase)
        || IsSvg(part);

    private static bool IsSvg(ZipArchiveEntry part) => part.Name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);

    private ByteCappedReadStream Capped(ZipArchiveEntry part, long limit = long.MaxValue) => new(part.Open(), _budget, limit);

    // A part of no known kind, such as a plain text. It is not kept in memory, whatever its length.
    private void ReadBytes(ZipArchiveEntry part)
    {
        using var stream = new BufferedStream(Capped(part), 65_536);
        var run = new StringBuilder();
        while (stream.ReadByte() is >= 0 and var value)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (value is (>= '0' and <= '9') or ' ' or '\t' or '-' or '+')
            {
                run.Append((char)value);
                if (run.Length <= PersonnummerCandidates.MaxKeptChars)
                    continue;

                // The number may go on past it.
                HasUnreadPart = true;
                Keep(run);
            }
            // Every other byte of a text in UTF-16.
            else if (value != 0 && run.Length > 0)
            {
                Keep(run);
            }
        }

        Keep(run);
    }

    // Of a part that is read as the CV only what that reading leaves out: attributes and the codes of fields.
    private void ReadXml(ZipArchiveEntry part, bool textIsRead)
    {
        using var stream = Capped(part);
        using var reader = XmlReader.Create(stream, _settings);
        var text = new StringBuilder();
        var code = new StringBuilder();
        var inCode = false;
        // How a piece of a text looks. It stands inside the piece and does not end the text.
        int? looks = null;
        var more = reader.Read();
        while (more)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when IsSkipped(reader):
                    reader.Skip();
                    more = !reader.EOF;
                    continue;
                case XmlNodeType.Element:
                    // It may name its holder by a personnummer, and is not read.
                    HasUnreadPart |= reader is { LocalName: "X509Certificate", NamespaceURI: SignatureNamespace };
                    inCode = reader.LocalName is "instrText" or "delInstrText" && !reader.IsEmptyElement;
                    if (reader.LocalName is "fldChar" or "p")
                        KeepCode(code);

                    KeepAttributes(reader);
                    if (looks is null && !IsWord(reader) && reader is { LocalName: "rPr", IsEmptyElement: false })
                        looks = reader.Depth;
                    else if (looks is null && EndsText(reader))
                        Keep(text);

                    break;
                case XmlNodeType.EndElement:
                    inCode = false;
                    if (looks == reader.Depth)
                        looks = null;
                    else if (looks is null && EndsText(reader))
                        Keep(text);

                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace:
                    if (inCode)
                        code.Append(reader.Value);
                    else if (!textIsRead)
                        text.Append(reader.Value);

                    break;
            }

            more = reader.Read();
        }

        Keep(text);
        KeepCode(code);
    }

    // Not kept: they often look like a personnummer. SharePoint puts its id in an element of that name, and in a property
    // with that name.
    private static bool IsSkipped(XmlReader reader) =>
        reader is { LocalName: "HLinks", NamespaceURI: PropertiesNamespace } or { NamespaceURI: InkNamespace }
        || IsSharePointId(reader.LocalName == "property" ? reader.GetAttribute("name") : reader.LocalName);

    private static bool IsSharePointId(string? name) => name is "_dlc_DocId" or "_dlc_DocIdUrl";

    private static bool IsWord(XmlReader reader) => reader.NamespaceURI is WordNamespace or StrictWordNamespace;

    private static bool EndsText(XmlReader reader) =>
        IsWord(reader)
            ? EndsWordText.Contains(reader.LocalName)
            // The runs of a text in a cell or a drawing.
            : !(reader.LocalName is "r" or "t" or "rPr" && IsOffice(reader));

    private static bool IsOffice(XmlReader reader) =>
        OfficeNamespaces.Any(name => reader.NamespaceURI.StartsWith(name, StringComparison.Ordinal));

    private void Keep(StringBuilder text)
    {
        // A part may hold a million short ones.
        if (text.Length >= PersonnummerCandidates.DigitsInPersonnummer)
            _numbers.Keep(text.ToString());

        text.Clear();
    }

    private void KeepCode(StringBuilder code)
    {
        _numbers.Keep(AddressOrMadeName().Replace(code.ToString(), " x "));
        code.Clear();
    }

    private void KeepAttributes(XmlReader reader)
    {
        if (reader.NamespaceURI.StartsWith(W3Namespaces, StringComparison.Ordinal))
            return;

        var element = reader.LocalName;
        var office = IsOffice(reader);
        var id = element is "docPr" or "cNvPr" ? reader.GetAttribute("id") : null;
        while (reader.MoveToNextAttribute())
        {
            // A namespace is an address or an id.
            if (reader.Prefix == "xmlns" || reader.Name == "xmlns")
                continue;

            // The program made this name, and may have put a long number in it. Nobody can type one that starts so.
            if (element == "bookmarkStart" && reader.Value.StartsWith('_'))
                continue;

            // So did it here: "Picture 1234567890" on the drawing with that id. Before it may stand what somebody wrote.
            if (id is { Length: > 0 } && reader.LocalName == "name" && reader.Value.EndsWith(" " + id, StringComparison.Ordinal))
            {
                _numbers.Keep(reader.Value[..^id.Length]);
                continue;
            }

            if (element == "fldSimple" && reader.LocalName == "instr")
                KeepCode(new StringBuilder(reader.Value));
            else if (!office || TextAttributes.Contains(reader.LocalName)
                || (reader.LocalName == "val" && TextInValue.Contains(element)))
                _numbers.Keep(reader.Value);
        }

        reader.MoveToElement();
    }

    // Not kept: they often look like a personnummer. An address, and a name made by Word for Mac for a pasted picture.
    // The name of a picture's own file is kept. The closing quote is looked for first, so that the time follows the
    // length of the text.
    [GeneratedRegex(
        """HYPERLINK\s+"[^"]*"|"(?=[^"]*")[^"]*/WebArchiveCopyPasteTempFiles/[^"]*"|"(?:(?!file:)[a-z]+://|mailto:|tel:)[^"]*"|\b_\w+|\btimestamp="\d+""" + "\"",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex AddressOrMadeName();
}
