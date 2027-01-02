using System.Globalization;
using System.Xml;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// What a Word story shows that no reading reaches (#2556): another document placed in it
/// (<c>w:altChunk</c>), an embedded or linked object, and a picture large enough to be a scanned page.
/// It is fed every node of the story.
/// <para>A picture in the line of text counts when it covers at least <see cref="PictureShare"/> of the page, and one
/// that floats when it covers <see cref="FloatingPictureShare"/>: a design's sidebar or banner floats and covers a
/// third. In a group of shapes a picture counts by its own size, not the group's. Files Word wrote (2026-12-26): a
/// scanned A4 page set in the text covers 0.49 to 0.7 of the page, a landscape one 0.25 to 0.3, a banner over the
/// whole width 0.13, a portrait photo 0.03.</para>
/// <para>A picture under text is a background and does not count: one Word sets behind the text, one with text boxes
/// over it, and the fill of a shape that holds text. One in another story than the main one repeats on every page or
/// is a detail, and does not count either. Of a drawing written in two ways only the first is measured.</para>
/// </summary>
internal sealed class DocxUnreadContent(bool countsPictures)
{
    internal const double PictureShare = 0.22;
    internal const double FloatingPictureShare = 0.4;

    // As much text as makes a page with a picture count as read in a PDF.
    private const int TextOfABackground = PdfUnreadPages.FewCharacters;

    // A picture pasted from a paint or scanner program, and a formula. They hold no other document.
    private static readonly string[] NoDocument = ["PBrush", "Paint.Picture", "MSPhotoEd.3", "Equation.3"];

    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string WordDrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private const string DrawingMainNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string PictureNamespace = "http://schemas.openxmlformats.org/drawingml/2006/picture";
    private const string WordShapeNamespace = "http://schemas.microsoft.com/office/word/2010/wordprocessingShape";
    private const string WordGroupNamespace = "http://schemas.microsoft.com/office/word/2010/wordprocessingGroup";
    private const string WordCanvasNamespace = "http://schemas.microsoft.com/office/word/2010/wordprocessingCanvas";
    private const string LockedCanvasNamespace = "http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas";
    private const string CompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string VmlNamespace = "urn:schemas-microsoft-com:vml";
    private const string OfficeNamespace = "urn:schemas-microsoft-com:office:office";

    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const double EmusPerTwip = 635;

    private static readonly Section A4 = new(Width: 11906, Height: 16838);

    // The open drawings, the innermost last: a text box is a drawing that can hold another.
    private readonly Stack<Drawing> _drawings = new();

    // The open mc:AlternateContent blocks: a drawing written in one way for each kind of reader.
    private readonly Stack<Alternatives> _alternatives = new();

    // The depth of the way that is passed over, because an earlier one was measured.
    private int? _passedOver;

    // In a w:t. A drawing's position is written as text too.
    private bool _isInText;
    private Section _section = A4;
    private int? _sectionDepth;

    // Since the last section ended.
    private readonly List<Drawing> _shown = [];

    private readonly HashSet<string> _holdNoDocument = new(StringComparer.Ordinal);

    /// <summary>The relationships to the parts that hold a pasted picture or a formula in a format of its own.</summary>
    public IReadOnlySet<string> HoldNoDocument => _holdNoDocument;

    /// <summary>The story shows something that was not read.</summary>
    public bool Any { get; private set; }

    private sealed record Section(double Width, double Height)
    {
        public double Area => Width > 0 && Height > 0 ? Width * Height : A4.Width * A4.Height;
    }

    private sealed class Alternatives(int depth)
    {
        public int Depth => depth;

        public bool HoldsDrawing { get; set; }
    }

    private sealed class Drawing(int depth, bool floats, bool isBehindText, double order)
    {
        public int Depth => depth;

        public bool Floats => floats;

        public bool IsBehindText => isBehindText;

        // A floating drawing lies over those with a lower number.
        public double Order => order;

        // The shown size of the drawing, in square twips.
        public double Area { get; set; }

        // The characters in its text boxes.
        public int Text { get; set; }

        public List<Picture> Pictures { get; } = [];

        // The open groups, each with what one square unit inside it is worth outside the drawing's groups.
        public Stack<Group> Groups { get; } = new();

        // The open picture or shape in a group.
        public Shape? Shape { get; set; }
    }

    // TextBefore is what the drawing's text boxes held when the picture came. What comes after lies over it.
    private readonly record struct Picture(double Area, int TextBefore);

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

        public int? TextBeforePicture { get; set; }
    }

    public void Read(XmlReader reader)
    {
        if (_passedOver is { } passedOver)
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == passedOver)
                _passedOver = null;
            // The same object once more, which Word may keep in a part of its own.
            else if (reader.NodeType == XmlNodeType.Element && IsObject(reader))
                HoldsNoDocument(reader);
        }
        else if (reader.NodeType == XmlNodeType.Element)
        {
            _isInText = reader is { LocalName: "t", NamespaceURI: WordNamespace };
            Open(reader);
        }
        else if (reader.NodeType == XmlNodeType.EndElement)
        {
            _isInText = false;
            Close(reader);
        }
        else if (_isInText && reader.NodeType == XmlNodeType.Text && _drawings.TryPeek(out var drawing))
        {
            drawing.Text += reader.Value.Count(character => !char.IsWhiteSpace(character));
        }
    }

    /// <summary>The story has ended. A main story without a section of its own is measured as A4.</summary>
    public void End() => EndSection();

    private void Open(XmlReader reader)
    {
        switch (reader.NamespaceURI, reader.LocalName)
        {
            case (WordNamespace, "altChunk"):
                Any = true;
                break;

            // The picture that shows it is measured as any other.
            case (OfficeNamespace or WordNamespace, _) when IsObject(reader):
                if (!HoldsNoDocument(reader))
                    Any = true;
                break;

            case (CompatibilityNamespace, "AlternateContent") when !reader.IsEmptyElement:
                _alternatives.Push(new Alternatives(reader.Depth));
                break;

            case (CompatibilityNamespace, "Choice" or "Fallback") when !reader.IsEmptyElement
                && _alternatives.TryPeek(out var block) && block.HoldsDrawing && reader.Depth == block.Depth + 1:
                _passedOver = reader.Depth;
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

            case (WordDrawingNamespace, "inline" or "anchor") when !reader.IsEmptyElement:
                Push(new Drawing(
                    reader.Depth,
                    floats: reader.LocalName == "anchor",
                    isBehindText: reader.GetAttribute("behindDoc") is "1" or "true",
                    order: Number(reader.GetAttribute("relativeHeight")) ?? 0));
                break;

            case (WordDrawingNamespace, "extent") when _drawings.TryPeek(out var drawing) && reader.Depth == drawing.Depth + 1:
                drawing.Area = Emus(reader, "cx") * Emus(reader, "cy");
                break;

            // Before DrawingML a picture was a VML shape, and Word still writes one in a document in compatibility mode.
            case (VmlNamespace, not "imagedata") when !reader.IsEmptyElement && reader.GetAttribute("style") is { } style:
                Push(VmlShape(reader.Depth, style));
                break;

            case (WordGroupNamespace, "wgp" or "grpSp") or (WordCanvasNamespace, "wpc") or (LockedCanvasNamespace, "lockedCanvas")
                when !reader.IsEmptyElement && _drawings.TryPeek(out var grouped):
                grouped.Groups.Push(new Group(reader.Depth, grouped.Groups.TryPeek(out var outer) ? outer.Scale : 1));
                break;

            case (PictureNamespace, "pic") or (DrawingMainNamespace, "pic") or (WordShapeNamespace, "wsp")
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
                    holding.TextBeforePicture ??= holder.Text;
                else
                    holder.Pictures.Add(new Picture(holder.Area, holder.Text));
                break;
        }
    }

    // A Strict file may name the object in Word's own way, beside the older one or alone (#2465).
    private static bool IsObject(XmlReader reader) => (reader.NamespaceURI, reader.LocalName) is
        (OfficeNamespace, "OLEObject") or (WordNamespace, "objectEmbed" or "objectLink");

    private bool HoldsNoDocument(XmlReader reader)
    {
        if (!NoDocument.Contains(reader.GetAttribute("ProgID") ?? reader.GetAttribute("progId", WordNamespace)))
            return false;

        if (reader.GetAttribute("id", RelationshipsNamespace) is { } part)
            _holdNoDocument.Add(part);
        return true;
    }

    private void Push(Drawing drawing)
    {
        _drawings.Push(drawing);
        if (_alternatives.TryPeek(out var block))
            block.HoldsDrawing = true;
    }

    private void Close(XmlReader reader)
    {
        if (reader.Depth == _sectionDepth)
        {
            _sectionDepth = null;
            EndSection();
            return;
        }

        if (_alternatives.TryPeek(out var block) && reader.Depth == block.Depth)
        {
            _alternatives.Pop();
            if (block.HoldsDrawing && _alternatives.TryPeek(out var outer))
                outer.HoldsDrawing = true;
            return;
        }

        if (!_drawings.TryPeek(out var drawing))
            return;

        if (reader.Depth == drawing.Depth)
        {
            _drawings.Pop();
            if (_drawings.TryPeek(out var around))
                around.Text += drawing.Text;
            if (countsPictures && (drawing.Text > 0 || drawing.Pictures.Count > 0))
                _shown.Add(drawing);
        }
        else if (reader.Depth == drawing.Shape?.Depth)
        {
            if (drawing.Shape.TextBeforePicture is { } textBefore)
                drawing.Pictures.Add(new Picture(drawing.Shape.Area ?? drawing.Area, textBefore));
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
        var page = _section.Area;
        var lineLimit = PictureShare * page;
        var floatingLimit = FloatingPictureShare * page;

        // The floating picture that lies highest has the least text over it, so it answers for the others.
        Drawing? highest = null;
        foreach (var drawing in _shown.Where(drawing => !drawing.IsBehindText))
        {
            if (!drawing.Floats)
                Any |= TextOverLargePictures(drawing, lineLimit) < TextOfABackground;
            else if (TextOverLargePictures(drawing, floatingLimit) is not null && !(drawing.Order < highest?.Order))
                highest = drawing;
        }

        if (highest is not null)
        {
            Any |= TextOverLargePictures(highest, floatingLimit)
                + _shown.Where(drawing => drawing.Floats && drawing.Order > highest.Order).Sum(drawing => (long)drawing.Text)
                < TextOfABackground;
        }

        _shown.Clear();
        _section = A4;
    }

    // The characters over the picture with the fewest, and null without a picture that large.
    private static int? TextOverLargePictures(Drawing drawing, double limit) =>
        drawing.Pictures.Where(picture => picture.Area >= limit).Select(picture => (int?)(drawing.Text - picture.TextBefore)).Min();

    // A Strict file gives the unit: "595.30pt" (#2465).
    private static double Twips(XmlReader reader, string attribute, double otherwise) =>
        reader.GetAttribute(attribute, WordNamespace) is not { } size ? otherwise
            : Number(size) ?? (Length(size) is > 0 and var length ? length : otherwise);

    private static double Emus(XmlReader reader, string attribute) =>
        (Number(reader.GetAttribute(attribute)) ?? 0) / EmusPerTwip;

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : null;

    private static Drawing VmlShape(int depth, string style)
    {
        double width = 0, height = 0, order = 0;
        var floats = false;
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
                    order = Number(value) ?? 0;
                    break;
                case "position":
                    floats = value.Equals("absolute", StringComparison.OrdinalIgnoreCase);
                    break;
            }
        }

        return new Drawing(depth, floats, isBehindText: order < 0, order) { Area = width * height };
    }

    // In twips. A length in another unit gives 0, and so does one relative to something else.
    private static double Length(string value)
    {
        if (value.Length < 3 || Number(value[..^2]) is not { } number)
            return 0;

        return value[^2..].ToLowerInvariant() switch
        {
            "pt" => number * 20,
            "pc" or "pi" => number * 240,
            "in" => number * 1440,
            "cm" => number * 1440 / 2.54,
            "mm" => number * 144 / 2.54,
            _ => 0,
        };
    }
}
