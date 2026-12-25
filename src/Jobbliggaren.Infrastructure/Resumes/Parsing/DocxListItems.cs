using System.Globalization;
using System.Xml;
using Jobbliggaren.Application.Resumes.Abstractions;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>What a Word paragraph says about itself that decides whether it is a list item.</summary>
/// <param name="Style">The paragraph style it names.</param>
/// <param name="NumberingId">The list it names, 0 when it says that it is in none.</param>
/// <param name="OutlineLevel">0 to 8 for a heading, 9 for body text.</param>
internal sealed record DocxParagraph(string? Style, int? NumberingId, int? OutlineLevel)
{
    internal const string Namespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    internal static readonly DocxParagraph Plain = new(null, null, null);

    /// <summary>The value of a number element, or null when it holds none.</summary>
    internal static int? Number(XmlReader reader) =>
        int.TryParse(reader.GetAttribute("val", Namespace), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
}

/// <summary>
/// Which lines of a DOCX's main text are Word list items (#2465, ADR 0192 amendment). Word draws the bullet or
/// the number itself, so the text holds neither, and nothing here adds one: the evidence travels beside the line,
/// as a PDF's geometry does. A bulleted and a numbered list count alike, because which of them it is stands in a
/// part that is not read. An item with an outline level is a numbered heading and no list item.
/// </summary>
internal sealed class DocxListItems
{
    // From each offset in the story, the paragraph its text belongs to: null for one that names no list and no
    // style, and for text outside a paragraph.
    private readonly List<(int At, DocxParagraph? Paragraph)> _written = [];

    /// <summary>A paragraph with text names a style, so its style can put it in a list.</summary>
    public bool NamesAStyle => _written.Any(written => written.Paragraph?.Style is not null);

    /// <summary>Text of <paramref name="paragraph"/> is written to the story from <paramref name="at"/>. Text that
    /// stood there has been taken back.</summary>
    public void Write(int at, DocxParagraph? paragraph)
    {
        while (_written.Count > 0 && _written[^1].At >= at)
            _written.RemoveAt(_written.Count - 1);

        if (_written.Count == 0 ? paragraph is not null : _written[^1].Paragraph != paragraph)
            _written.Add((at, paragraph));
    }

    /// <summary>
    /// The provenance of <paramref name="rawText"/>, which is <paramref name="story"/> with its line ends made
    /// <c>'\n'</c> and trimmed. A line is a list item when the paragraph its first character belongs to is one.
    /// </summary>
    public CvTextProvenance Provenance(string story, string rawText, DocxListStyles styles)
    {
        if (!_written.Any(written => styles.IsListItem(written.Paragraph)))
            return CvTextProvenance.None;

        var lines = new CvLineProvenance[rawText.AsSpan().Count('\n') + 1];
        var start = story.Length - story.AsSpan().TrimStart().Length;
        var line = 0;
        var atLineStart = true;
        var next = 0;
        var paragraph = default(DocxParagraph);
        for (var i = start; i < story.Length && line < lines.Length; i++)
        {
            while (next < _written.Count && _written[next].At <= i)
                paragraph = _written[next++].Paragraph;

            var character = story[i];
            if (character == '\n' && i > 0 && story[i - 1] == '\r')
                continue;

            if (character is '\n' or '\r')
            {
                line++;
                atLineStart = true;
            }
            else if (atLineStart && !char.IsWhiteSpace(character))
            {
                lines[line] = CvLineProvenance.Unmeasured with { IsListItem = styles.IsListItem(paragraph) };
                atLineStart = false;
            }
        }

        return CvTextProvenance.For(rawText, lines);
    }
}

/// <summary>The paragraph styles of a DOCX, as far as they decide whether a paragraph is a list item.</summary>
internal sealed class DocxListStyles
{
    // Word lets a style build on ten others. A longer chain, or one that runs in a circle, puts nothing in a list.
    private const int MaxChain = 32;

    private readonly Dictionary<string, (string? BasedOn, int? NumberingId, int? OutlineLevel)> _styles =
        new(StringComparer.Ordinal);

    /// <summary>No style is known, so a paragraph is a list item only by what it says itself.</summary>
    public static DocxListStyles None { get; } = new();

    /// <summary>Reads the styles part. What the reader throws is the caller's to handle: half a part is no evidence.</summary>
    public static DocxListStyles Read(XmlReader reader, CancellationToken cancellationToken)
    {
        // w:styles / w:style / w:basedOn, w:pPr / w:outlineLvl, w:numPr / w:numId
        var styles = new DocxListStyles();
        string? id = null;
        var inProperties = false;
        var inNumbering = false;
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element || reader.Depth > 4)
                continue;

            var name = reader.NamespaceURI == DocxParagraph.Namespace ? reader.LocalName : string.Empty;
            switch (reader.Depth)
            {
                case 1:
                    id = name == "style" && reader.GetAttribute("type", DocxParagraph.Namespace) is "paragraph" or null
                        ? reader.GetAttribute("styleId", DocxParagraph.Namespace)
                        : null;
                    if (id is not null)
                        styles._styles[id] = default;
                    break;
                case 2:
                    inProperties = name == "pPr";
                    if (id is not null && name == "basedOn")
                        styles._styles[id] = styles._styles[id] with { BasedOn = reader.GetAttribute("val", DocxParagraph.Namespace) };
                    break;
                case 3:
                    inNumbering = inProperties && name == "numPr";
                    if (id is not null && inProperties && name == "outlineLvl")
                        styles._styles[id] = styles._styles[id] with { OutlineLevel = DocxParagraph.Number(reader) };
                    break;
                case 4 when id is not null && inNumbering && name == "numId":
                    styles._styles[id] = styles._styles[id] with { NumberingId = DocxParagraph.Number(reader) };
                    break;
            }
        }

        return styles;
    }

    /// <summary>What the paragraph says itself goes before what its style says, and a style before the one it builds on.</summary>
    public bool IsListItem(DocxParagraph? paragraph)
    {
        if (paragraph is null)
            return false;

        var (style, numberingId, outlineLevel) = paragraph;
        for (var link = 0; style is not null && _styles.TryGetValue(style, out var properties); link++)
        {
            if (link == MaxChain)
                return false;

            numberingId ??= properties.NumberingId;
            outlineLevel ??= properties.OutlineLevel;
            style = properties.BasedOn;
        }

        return numberingId > 0 && outlineLevel is null or 9;
    }
}
