using System.Globalization;
using System.Xml;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// What a Word story shows that no reading reaches (#2556): another document placed in it
/// (<c>w:altChunk</c>), an embedded or linked object, and a picture large enough to be a scanned page.
/// It is fed every node of the story.
/// <para>A picture counts when its shown size is at least <see cref="PictureShare"/> of the page inside the
/// margins, by the size and margins its section states. In a group of shapes it counts by its own size, not the group's. Files Word wrote (2026-12-26): a scanned A4 page set in
/// the text gives 0.84 to 0.92, a banner over the whole width 0.21, a portrait photo 0.04. A picture behind the
/// text is a background, and one in a header or a footer repeats on every page: neither counts.</para>
/// </summary>
internal sealed class DocxUnreadContent(bool countsPictures)
{
    internal const double PictureShare = 0.5;

    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string WordDrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private const string DrawingMainNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string PictureNamespace = "http://schemas.openxmlformats.org/drawingml/2006/picture";
    private const string WordShapeNamespace = "http://schemas.microsoft.com/office/word/2010/wordprocessingShape";
    private const string WordGroupNamespace = "http://schemas.microsoft.com/office/word/2010/wordprocessingGroup";
    private const string VmlNamespace = "urn:schemas-microsoft-com:vml";
    private const string OfficeNamespace = "urn:schemas-microsoft-com:office:office";

    private const double EmusPerTwip = 635;

    private static readonly Section A4 = new(Width: 11906, Height: 16838, Left: 1417, Right: 1417, Top: 1417, Bottom: 1417);

    // The open drawings, the innermost last: a text box is a drawing that can hold another.
    private readonly Stack<Drawing> _drawings = new();
    private Section _section = A4;
    private int? _sectionDepth;

    // The largest picture since the last section ended, in square twips.
    private double _largest;

    /// <summary>The story shows something that was not read.</summary>
    public bool Any { get; private set; }

    private sealed record Section(double Width, double Height, double Left, double Right, double Top, double Bottom)
    {
        // A negative top or bottom margin only says that a header may not move the text.
        public double TextArea
        {
            get
            {
                var inside = Math.Max(0, Width - Left - Right) * Math.Max(0, Height - Math.Abs(Top) - Math.Abs(Bottom));
                return inside > 0 ? inside : Width * Height;
            }
        }
    }

    private sealed class Drawing(int depth, bool isBehindText)
    {
        public int Depth => depth;

        public bool IsBehindText => isBehindText;

        // The shown size of the drawing, in square twips.
        public double Area { get; set; }

        // The size of the largest picture in it.
        public double Picture { get; set; }

        // The open groups, each with what one square unit inside it is worth outside the drawing's groups.
        public Stack<Group> Groups { get; } = new();

        // The open picture or shape.
        public Shape? Shape { get; set; }
    }

    private sealed class Group(int depth, double scale)
    {
        public int Depth => depth;

        public double Scale { get; set; } = scale;

        public double Area { get; set; }
    }

    private sealed class Shape(int depth)
    {
        public int Depth => depth;

        public double? Area { get; set; }

        public bool HoldsPicture { get; set; }
    }

    public void Read(XmlReader reader)
    {
        if (reader.NodeType == XmlNodeType.Element)
            Open(reader);
        else if (reader.NodeType == XmlNodeType.EndElement)
            Close(reader);
    }

    /// <summary>The story has ended. A main story without a section of its own is measured as A4.</summary>
    public void End() => EndSection();

    private void Open(XmlReader reader)
    {
        switch (reader.NamespaceURI, reader.LocalName)
        {
            case (WordNamespace, "altChunk") or (OfficeNamespace, "OLEObject"):
                Any = true;
                break;

            // The section a tracked change replaced stands inside the one that holds.
            case (WordNamespace, "sectPr") when _sectionDepth is null:
                _section = A4;
                if (reader.IsEmptyElement)
                    EndSection();
                else
                    _sectionDepth = reader.Depth;
                break;

            case (WordNamespace, "pgSz") when reader.Depth == _sectionDepth + 1:
                _section = _section with
                {
                    Width = Twips(reader, "w", _section.Width),
                    Height = Twips(reader, "h", _section.Height),
                };
                break;

            case (WordNamespace, "pgMar") when reader.Depth == _sectionDepth + 1:
                _section = _section with
                {
                    Left = Twips(reader, "left", _section.Left),
                    Right = Twips(reader, "right", _section.Right),
                    Top = Twips(reader, "top", _section.Top),
                    Bottom = Twips(reader, "bottom", _section.Bottom),
                };
                break;

            case (WordDrawingNamespace, "inline" or "anchor") when !reader.IsEmptyElement:
                _drawings.Push(new Drawing(reader.Depth, reader.GetAttribute("behindDoc") is "1" or "true"));
                break;

            case (WordDrawingNamespace, "extent") when _drawings.TryPeek(out var drawing) && reader.Depth == drawing.Depth + 1:
                drawing.Area = Emus(reader, "cx") * Emus(reader, "cy");
                break;

            // Before DrawingML a picture was a VML shape, and Word still writes one in a document in compatibility mode.
            case (VmlNamespace, not "imagedata") when !reader.IsEmptyElement && reader.GetAttribute("style") is { } style:
                var (area, isBehindText) = VmlShape(style);
                _drawings.Push(new Drawing(reader.Depth, isBehindText) { Area = area });
                break;

            case (WordGroupNamespace, "wgp" or "grpSp") when !reader.IsEmptyElement && _drawings.TryPeek(out var grouped):
                grouped.Groups.Push(new Group(reader.Depth, grouped.Groups.TryPeek(out var outer) ? outer.Scale : 1));
                break;

            case (PictureNamespace, "pic") or (WordShapeNamespace, "wsp")
                when !reader.IsEmptyElement && _drawings.TryPeek(out var shaped) && shaped.Groups.Count > 0:
                shaped.Shape = new Shape(reader.Depth);
                break;

            // An extension has the same name and no size.
            case (DrawingMainNamespace, "ext") when reader.GetAttribute("cx") is not null
                && _drawings.TryPeek(out var sized) && sized.Groups.TryPeek(out var sizedGroup):
                var size = Emus(reader, "cx") * Emus(reader, "cy");
                if (sized.Shape is { } shape)
                    shape.Area ??= size * sizedGroup.Scale;
                else
                    sizedGroup.Area = size;
                break;

            case (DrawingMainNamespace, "chExt") when _drawings.TryPeek(out var scaled) && scaled.Groups.TryPeek(out var scaledGroup):
                var inside = Emus(reader, "cx") * Emus(reader, "cy");
                if (inside > 0 && scaledGroup.Area > 0)
                    scaledGroup.Scale *= scaledGroup.Area / inside;
                break;

            case (DrawingMainNamespace, "blip") or (VmlNamespace, "imagedata") when _drawings.TryPeek(out var holder):
                if (holder.Shape is { } holding)
                    holding.HoldsPicture = true;
                else
                    holder.Picture = holder.Area;
                break;
        }
    }

    private void Close(XmlReader reader)
    {
        if (reader.Depth == _sectionDepth)
        {
            _sectionDepth = null;
            EndSection();
            return;
        }

        if (!_drawings.TryPeek(out var drawing))
            return;

        if (reader.Depth == drawing.Depth)
        {
            _drawings.Pop();
            if (!drawing.IsBehindText)
                _largest = Math.Max(_largest, drawing.Picture);
        }
        else if (reader.Depth == drawing.Shape?.Depth)
        {
            if (drawing.Shape.HoldsPicture)
                drawing.Picture = Math.Max(drawing.Picture, drawing.Shape.Area ?? drawing.Area);
            drawing.Shape = null;
        }
        else if (drawing.Groups.TryPeek(out var group) && reader.Depth == group.Depth)
        {
            drawing.Groups.Pop();
        }
    }

    // A section's properties stand after its content, or in its last paragraph, ahead of that paragraph's own runs: a
    // picture there is measured against the next section, which nearly always has the same page.
    private void EndSection()
    {
        Any |= countsPictures && _largest >= PictureShare * _section.TextArea;
        _largest = 0;
        _section = A4;
    }

    private static double Twips(XmlReader reader, string attribute, double otherwise) =>
        Number(reader.GetAttribute(attribute, WordNamespace)) ?? otherwise;

    private static double Emus(XmlReader reader, string attribute) =>
        (Number(reader.GetAttribute(attribute)) ?? 0) / EmusPerTwip;

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : null;

    private static (double Area, bool IsBehindText) VmlShape(string style)
    {
        double width = 0, height = 0;
        var isBehindText = false;
        foreach (var declaration in style.Split(';'))
        {
            var colon = declaration.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
                continue;

            var value = declaration[(colon + 1)..].Trim();
            switch (declaration[..colon].Trim().ToLowerInvariant())
            {
                case "width":
                    width = Length(value);
                    break;
                case "height":
                    height = Length(value);
                    break;
                case "z-index":
                    isBehindText = value.StartsWith('-');
                    break;
            }
        }

        return (width * height, isBehindText);
    }

    // In twips. A length in another unit gives 0, and so does one relative to something else.
    private static double Length(string value)
    {
        if (value.Length < 3 || Number(value[..^2]) is not { } number)
            return 0;

        return value[^2..].ToLowerInvariant() switch
        {
            "pt" => number * 20,
            "in" => number * 1440,
            "cm" => number * 1440 / 2.54,
            "mm" => number * 144 / 2.54,
            _ => 0,
        };
    }
}
