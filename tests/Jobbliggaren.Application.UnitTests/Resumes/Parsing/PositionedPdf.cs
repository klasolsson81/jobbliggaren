using System.Globalization;
using System.Text;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// One A4 page of PDF bytes with every line, marked-content element and list marker at a stated place
/// (#2349). QuestPDF writes neither the identifiers nor the marker shapes the measured exporters do.
/// The font is Helvetica, whose widths Arial shares, so a line has the width Chrome gave it. The text is
/// written in WinAnsi.
/// </summary>
internal sealed class PositionedPdf
{
    private readonly StringBuilder _content = new();
    private readonly List<string> _objects = [];
    private readonly StringBuilder _annotations = new();
    private readonly StringBuilder _catalog = new();
    private string _trailer = string.Empty;
    private double _y = 780;

    /// <summary>Moves on to the next baseline and writes a line there.</summary>
    public PositionedPdf Line(double x, string text, int? element = null, double size = 11)
    {
        _y -= 14;
        return Beside(x, text, element, size);
    }

    /// <summary>More text on the current baseline: the other end of a row of fields.</summary>
    public PositionedPdf Beside(double x, string text, int? element = null, double size = 11)
    {
        if (element is { } id)
            _content.Append(CultureInfo.InvariantCulture, $"/Span <</MCID {id}>> BDC\n");

        _content.Append(CultureInfo.InvariantCulture, $"BT /F1 {size} Tf 1 0 0 1 {x} {_y} Tm ({Escaped(text)}) Tj ET\n");
        if (element is not null)
            _content.Append("EMC\n");

        return this;
    }

    /// <summary>
    /// One marked-content element around several lines, as Word and Chrome tag a wrapped paragraph.
    /// </summary>
    public PositionedPdf Element(int id, Action<PositionedPdf> lines)
    {
        _content.Append(CultureInfo.InvariantCulture, $"/Span <</MCID {id}>> BDC\n");
        lines(this);
        _content.Append("EMC\n");
        return this;
    }

    /// <summary>
    /// A filled square on the current line, as Chrome paints a list marker at 11 pt: 0.27 of the type
    /// size, 8.25 pt left of the text (measured 2026-12-25).
    /// </summary>
    public PositionedPdf Marker(double textX) => Shape(textX - 8.25 - 3, _y + 1.5, 3, 3);

    /// <summary>Content of its own on the page, written as it stands.</summary>
    public PositionedPdf Content(string operators)
    {
        _content.Append(operators).Append('\n');
        return this;
    }

    /// <summary>One more object in the file, and the reference to it. The first one is <c>6 0 R</c>.</summary>
    public string Object(string body)
    {
        _objects.Add(body);
        return $"{5 + _objects.Count} 0 R";
    }

    public string Stream(string content, string entries = "") =>
        Object($"<</Length {content.Length}{entries}>>\nstream\n{content}\nendstream");

    /// <summary>A field or a note on the page (#2556).</summary>
    public PositionedPdf Annotation(string entries, string rectangle = "40 600 240 620")
    {
        _annotations.Append(Object($"<</Type/Annot/Rect[{rectangle}]/F 4{entries}>>")).Append(' ');
        return this;
    }

    public PositionedPdf Catalog(string entries)
    {
        _catalog.Append(entries);
        return this;
    }

    public PositionedPdf Properties(string entries)
    {
        _trailer = "/Info " + Object($"<<{entries}>>");
        return this;
    }

    private PositionedPdf Shape(double x, double y, double width, double height)
    {
        _content.Append(CultureInfo.InvariantCulture, $"{x} {y} {width} {height} re f\n");
        return this;
    }

    public byte[] ToBytes()
    {
        var content = _content.ToString();
        string[] objects =
        [
            $"<</Type/Catalog/Pages 2 0 R{_catalog}>>",
            "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>/Annots[{_annotations}]>>",
            $"<</Length {content.Length}>>\nstream\n{content}endstream",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            .. _objects,
        ];

        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(file.Length);
            file.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = file.Length;
        file.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            file.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");

        file.Append(CultureInfo.InvariantCulture,
            $"trailer\n<</Size {objects.Length + 1}/Root 1 0 R{_trailer}>>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());
    }

    private static string Escaped(string text)
    {
        var escaped = new StringBuilder();
        foreach (var c in text)
        {
            var code = c switch { '“' => 0x93, '”' => 0x94, '•' => 0x95, '–' => 0x96, '—' => 0x97, _ => c };
            if (code > 0xFF)
                throw new ArgumentException($"U+{(int)c:X4} is not in the builder's part of WinAnsi.", nameof(text));

            escaped.Append(code is < 0x20 or > 0x7E or '(' or ')' or '\\'
                ? "\\" + Convert.ToString(code, 8).PadLeft(3, '0')
                : ((char)code).ToString());
        }

        return escaped.ToString();
    }
}
