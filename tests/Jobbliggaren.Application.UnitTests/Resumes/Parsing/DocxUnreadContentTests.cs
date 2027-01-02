using System.Globalization;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: a Word file with a part the reader did not read says so, and one it read all of does not. The sizes are
/// those Word 16 wrote for the same pictures (2026-12-26). Every text is invented.
/// </summary>
public class DocxUnreadContentTests
{
    private const string Text = "<w:p><w:r><w:t>Anna Andersson</w:t></w:r></w:p>";
    private const string A4 = "<w:pgSz w:w=\"11906\" w:h=\"16838\"/>"
        + "<w:pgMar w:top=\"1417\" w:right=\"1417\" w:bottom=\"1417\" w:left=\"1417\" w:header=\"708\" w:footer=\"708\" w:gutter=\"0\"/>";
    private const string Blip = "<a:graphic><a:graphicData><pic:pic><pic:blipFill><a:blip r:embed=\"rId9\"/></pic:blipFill></pic:pic></a:graphicData></a:graphic>";

    private static UnreadParts Unread(string bodyXml, params (string Story, string PartXml)[] parts)
    {
        var result = DocxBothForms.Extract(
            DocxStoryFixture.Build(bodyXml, parts));
        result.Status.ShouldBe(CvExtractionStatus.Extracted);
        result.RawText.ShouldStartWith("Anna Andersson");
        result.Unread.Pages.ShouldBeEmpty("a Word file has no pages to count");
        return result.Unread;
    }

    private static string Centimetres(double length) => ((long)(length * 360_000)).ToString(CultureInfo.InvariantCulture);

    private static string Inline(double width, double height, string content = Blip) =>
        $"<w:p><w:r><w:drawing><wp:inline><wp:extent cx=\"{Centimetres(width)}\" cy=\"{Centimetres(height)}\"/>{content}</wp:inline></w:drawing></w:r></w:p>";

    private static string Floating(double width, double height, string behindText, int order = 1, string content = Blip) =>
        $"<w:p><w:r><w:drawing><wp:anchor behindDoc=\"{behindText}\" relativeHeight=\"{order}\"><wp:extent cx=\"{Centimetres(width)}\" cy=\"{Centimetres(height)}\"/>{content}</wp:anchor></w:drawing></w:r></w:p>";

    // As much text as a CV's column has, in a text box.
    private static readonly string TextBox = "<wps:txbx><w:txbxContent><w:p><w:r><w:t>"
        + string.Join(' ', Enumerable.Repeat("Byggde tjänster för betalflöden.", 10)) + "</w:t></w:r></w:p></w:txbxContent></wps:txbx>";

    private const string PictureFill = "<wps:spPr><a:blipFill><a:blip r:embed=\"rId9\"/></a:blipFill></wps:spPr>";

    private static string Canvas(double width, double height) =>
        Inline(16, 24, "<a:graphic><a:graphicData><wpc:wpc><pic:pic><pic:blipFill><a:blip r:embed=\"rId9\"/></pic:blipFill><pic:spPr><a:xfrm>"
            + $"<a:ext cx=\"{Centimetres(width)}\" cy=\"{Centimetres(height)}\"/></a:xfrm></pic:spPr></pic:pic></wpc:wpc></a:graphicData></a:graphic>");

    // A drawing pasted from a program with a canvas of its own.
    private static string LockedCanvas(double width, double height) =>
        Canvas(width, height)
            .Replace("<wpc:wpc>", "<lc:lockedCanvas xmlns:lc=\"http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas\">", StringComparison.Ordinal)
            .Replace("</wpc:wpc>", "</lc:lockedCanvas>", StringComparison.Ordinal);

    // The second way Word 16 writes an object in a Strict file.
    private static string StrictObject(string kind, string program) =>
        "<w:p><w:r><w:object><w:drawing><wp:inline><wp:extent cx=\"1260000\" cy=\"1620000\"/><a:graphic><a:graphicData><pic:pic><pic:blipFill>"
        + "<a:blip r:embed=\"rId8\"/></pic:blipFill></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing>"
        + $"<w:{kind} w:drawAspect=\"content\" r:id=\"rId9\" w:progId=\"{program}\"/></w:object></w:r></w:p>";

    // As Word 16 writes an object in a Strict file: in VML, and once more with the same relationship.
    private static string ObjectInTwoWays(string kind, string program) =>
        "<w:p><w:r><mc:AlternateContent><mc:Choice Requires=\"v\">" + Run(Object(program, 3.5, 4.5)) + "</mc:Choice><mc:Fallback>"
        + Run(StrictObject(kind, program)) + "</mc:Fallback></mc:AlternateContent></w:r></w:p>";

    private static string Object(string program, double width, double height) =>
        $"<w:p><w:r><w:object><v:shape style=\"width:{(int)(width * 28.35)}pt;height:{(int)(height * 28.35)}pt\"><v:imagedata r:id=\"rId8\"/></v:shape>"
        + $"<o:OLEObject Type=\"Embed\" ProgID=\"{program}\" r:id=\"rId9\"/></w:object></w:r></w:p>";

    // Two ways of writing one drawing: shapes, and a picture of them for a reader that knows no shapes.
    private static string InTwoWays(string drawing, string picture) =>
        "<w:p><w:r><mc:AlternateContent><mc:Choice Requires=\"wpg\">" + Run(drawing) + "</mc:Choice><mc:Fallback>" + Run(picture)
        + "</mc:Fallback></mc:AlternateContent></w:r></w:p>";

    private static string Run(string paragraph) =>
        paragraph[(paragraph.IndexOf("<w:r>", StringComparison.Ordinal) + 5)..paragraph.LastIndexOf("</w:r>", StringComparison.Ordinal)];

    // A template's group: a text box and a picture, sized in the group's own units.
    private static string Group(double pictureWidth, double pictureHeight, double unitsPerCentimetre = 1) =>
        Inline(16, 24, "<a:graphic><a:graphicData><wpg:wgp><wpg:grpSpPr><a:xfrm>"
            + $"<a:ext cx=\"{Centimetres(16)}\" cy=\"{Centimetres(24)}\"/>"
            + $"<a:chExt cx=\"{Centimetres(16 * unitsPerCentimetre)}\" cy=\"{Centimetres(24 * unitsPerCentimetre)}\"/></a:xfrm></wpg:grpSpPr>"
            + $"<wps:wsp><wps:spPr><a:xfrm><a:ext cx=\"{Centimetres(16 * unitsPerCentimetre)}\" cy=\"{Centimetres(24 * unitsPerCentimetre)}\"/></a:xfrm></wps:spPr>"
            + "<wps:txbx><w:txbxContent>" + Text + "</w:txbxContent></wps:txbx></wps:wsp>"
            + "<pic:pic><pic:blipFill><a:blip r:embed=\"rId9\"/></pic:blipFill><pic:spPr><a:xfrm>"
            + $"<a:ext cx=\"{Centimetres(pictureWidth * unitsPerCentimetre)}\" cy=\"{Centimetres(pictureHeight * unitsPerCentimetre)}\"/>"
            + "</a:xfrm></pic:spPr></pic:pic></wpg:wgp></a:graphicData></a:graphic>");

    // A group in the group, with units of its own, above the picture.
    private static string PictureBelowAnInnerGroup(double width, double height) =>
        Group(width, height).Replace("<pic:pic>", "<wpg:grpSp><wpg:grpSpPr><a:xfrm>"
            + $"<a:ext cx=\"{Centimetres(2)}\" cy=\"{Centimetres(2)}\"/><a:chExt cx=\"{Centimetres(20)}\" cy=\"{Centimetres(20)}\"/>"
            + "</a:xfrm></wpg:grpSpPr></wpg:grpSp><pic:pic>", StringComparison.Ordinal);

    // The photo is the fill of a small shape in the group.
    private static string PhotoInAShape() =>
        Group(1, 1).Replace("<pic:pic>", "<wps:wsp><wps:spPr><a:xfrm>"
            + $"<a:ext cx=\"{Centimetres(3.5)}\" cy=\"{Centimetres(4.5)}\"/></a:xfrm>"
            + "<a:blipFill><a:blip r:embed=\"rId9\"/></a:blipFill></wps:spPr></wps:wsp><pic:pic>", StringComparison.Ordinal);

    private static string Section(string properties) =>
        $"<w:p><w:pPr><w:sectPr>{properties}</w:sectPr></w:pPr></w:p>";

    public static TheoryData<string, string> UnreadBodies() => new()
    {
        { "a scan at the width of the text", Inline(16, 22.6) },
        { "a landscape certificate at the width of the text", Inline(16, 11.3) },
        { "a scan inside wide margins, floating", Floating(14.7, 20.7, "0") },
        { "a scan over the whole page, in front of the text", Floating(21, 29.7, "0") },
        { "a scan over a text box", Floating(16, 24, "0", 1, TextBox) + Floating(21, 29.7, "0", 2) },
        { "a scan under a text box with a heading", Floating(21, 29.7, "0", 1) + Floating(5, 1, "0", 2, "<wps:txbx><w:txbxContent>" + Text + "</w:txbxContent></wps:txbx>") },
        { "a scan under many small shapes", Floating(21, 29.7, "0", 1) + string.Concat(Enumerable.Repeat(Floating(1, 1, "0", 2, "<wp:positionH><wp:posOffset>123456789</wp:posOffset></wp:positionH>"), 40)) },
        { "a scan after a drawing in two ways", InTwoWays(Inline(16, 24, TextBox), Inline(16, 24)) + Inline(16, 22.6) },
        { "a scan that is a picture only in the first way", InTwoWays(Inline(16, 22.6), Inline(3, 4)) },
        { "a scan in a drawing canvas", Canvas(16, 22.6) },
        { "a scan pasted from a scanner program", Object("MSPhotoEd.3", 16, 22.6) },
        { "a scan in a section of its own", Section(A4) + Inline(16, 22.6) + Section(A4) },
        { "a scan as Word wrote it before DrawingML",
            "<w:p><w:r><w:pict><v:shape style=\"width:453.6pt;height:640pt\"><v:imagedata r:id=\"rId9\"/></v:shape></w:pict></w:r></w:p>" },
        { "a scan in a text box", Inline(16, 24, "<wps:txbx><w:txbxContent>" + Inline(15, 23) + "</w:txbxContent></wps:txbx>") },
        { "a scan in a group of shapes", Group(16, 22.6) },
        { "a scan in a group with units of its own", Group(16, 22.6, unitsPerCentimetre: 0.1) },
        { "a scan in a group, below a group with units of its own", PictureBelowAnInnerGroup(16, 22.6) },
        { "another document", "<w:altChunk r:id=\"rId9\"/>" },
        { "an embedded object",
            "<w:p><w:r><w:object><v:shape style=\"width:76pt;height:49pt\"><v:imagedata r:id=\"rId8\"/></v:shape>"
            + "<o:OLEObject Type=\"Embed\" ProgID=\"Package\" r:id=\"rId9\"/></w:object></w:r></w:p>" },
        { "an embedded object in a Strict file", StrictObject("objectEmbed", "Word.Document.12") },
        { "a linked object in a Strict file", StrictObject("objectLink", "Word.Document.12") },
        { "an embedded object in both ways of a Strict file", ObjectInTwoWays("objectEmbed", "Word.Document.12") },
        { "a linked object in both ways of a Strict file", ObjectInTwoWays("objectLink", "Word.Document.12") },
        { "an object of no named program in a Strict file", "<w:p><w:r><w:object><w:objectEmbed r:id=\"rId9\"/></w:object></w:r></w:p>" },
    };

    [Theory]
    [MemberData(nameof(UnreadBodies))]
    public void Extract_DocxWithSomethingNoReadingReaches_SaysSo(string what, string body) =>
        Unread(Text + body).HasOtherPart.ShouldBeTrue(what);

    public static TheoryData<string, string> ReadBodies() => new()
    {
        { "text only", "" },
        { "a portrait photo", Inline(3.5, 4.5) },
        { "a banner over the whole width", Inline(16, 5) },
        { "a sidebar beside the text", Floating(7, 29.7, "0") },
        { "a picture over the top of the page", Floating(21, 9.5, "0") },
        { "a background under text boxes", Floating(21, 29.7, "0", 1) + Floating(16, 24, "0", 2, TextBox) },
        { "a picture that fills a text box", Floating(16, 24, "0", 1, PictureFill + TextBox) },
        { "a drawing whose other way of writing is a picture of it", InTwoWays(Inline(16, 24, TextBox), Inline(16, 24)) },
        { "a drawing in two ways inside another", InTwoWays(Inline(16, 24, TextBox + InTwoWays(Inline(3, 4), Inline(3, 4))), Inline(16, 24)) },
        { "a photo in a drawing canvas", Canvas(3.5, 4.5) },
        { "a photo in a locked canvas", LockedCanvas(3.5, 4.5) },
        { "a photo pasted from a paint program", Object("PBrush", 3.5, 4.5) },
        { "a photo pasted from a paint program in a Strict file", StrictObject("objectEmbed", "PBrush") },
        { "a photo pasted from a paint program in both ways of a Strict file", ObjectInTwoWays("objectEmbed", "PBrush") },
        { "a page size of zero", Section("<w:pgSz w:w=\"0\" w:h=\"0\"/>") },
        { "a background behind the text", Floating(21, 29.7, "1") },
        { "a background behind the text, as Word wrote it before DrawingML",
            "<w:p><w:r><w:pict><v:shape style=\"position:absolute;width:595pt;height:842pt;z-index:-251658240\"><v:imagedata r:id=\"rId9\"/></v:shape></w:pict></w:r></w:p>" },
        { "a large text box without a picture", Inline(16, 24, "<wps:txbx><w:txbxContent>" + Text + "</w:txbxContent></wps:txbx>") },
        { "a photo in a large group of shapes", Group(3.5, 4.5) },
        { "a photo that fills a shape in a large group", PhotoInAShape() },
        { "a photo in a large group with units of its own", Group(3.5, 4.5, unitsPerCentimetre: 10) },
        { "a photo in a large text box", Inline(16, 24, "<wps:txbx><w:txbxContent>" + Inline(3.5, 4.5) + "</w:txbxContent></wps:txbx>") },
    };

    [Theory]
    [MemberData(nameof(ReadBodies))]
    public void Extract_DocxWithAnOrdinaryPicture_IsRead(string what, string body) =>
        Unread(Text + body).Any.ShouldBeFalse(what);

    // The same picture is a page in a small section and a third of a page in a large one. A tracked change keeps the
    // section it replaced, and that one does not count.
    [Theory]
    [InlineData("<w:pgSz w:w=\"8391\" w:h=\"11906\"/><w:pgMar w:top=\"720\" w:right=\"720\" w:bottom=\"720\" w:left=\"720\"/>", true)]
    [InlineData("<w:pgSz w:w=\"16838\" w:h=\"23811\"/><w:pgMar w:top=\"720\" w:right=\"720\" w:bottom=\"720\" w:left=\"720\"/>", false)]
    [InlineData("<w:pgSz w:w=\"16838\" w:h=\"23811\"/><w:sectPrChange><w:sectPr><w:pgSz w:w=\"8391\" w:h=\"11906\"/></w:sectPr></w:sectPrChange>", false)]
    public void Extract_DocxPicture_IsMeasuredAgainstItsOwnSection(string section, bool unread) =>
        Unread(Text + Inline(12, 16) + Section(section)).HasOtherPart.ShouldBe(unread);

    [Fact]
    public void Extract_DocxPictureInAHeader_IsRead_AndAnEmbeddedObjectThereIsNot()
    {
        Unread(Text, DocxStoryFixture.Part("header", Inline(21, 29.7))).Any.ShouldBeFalse();
        Unread(Text, DocxStoryFixture.Part("header", "<w:p><w:r><w:object><o:OLEObject r:id=\"rId9\"/></w:object></w:r></w:p>"))
            .HasOtherPart.ShouldBeTrue();
    }

    [Fact]
    public void Extract_DocxStories_AreUnreadWhenOneIsRejectedOrStandsPastTheLimit()
    {
        Unread(Text, [.. DocxStoryFixture.Stories().Select(story => DocxStoryFixture.Paragraph(story.Data, "Kontakt"))])
            .Any.ShouldBeFalse();

        Unread(Text, ("header", "<!DOCTYPE w:hdr [<!ENTITY x \"y\">]>" + DocxStoryFixture.Xml("header", Text)))
            .HasOtherPart.ShouldBeTrue();

        static (string, string)[] Headers(int count) =>
            [.. Enumerable.Range(1, count).Select(number => DocxStoryFixture.Paragraph("header", "Rubrik " + number))];
        Unread(Text, Headers(64)).Any.ShouldBeFalse();
        Unread(Text, Headers(65)).HasOtherPart.ShouldBeTrue();
    }
}
