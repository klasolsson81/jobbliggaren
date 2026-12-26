using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Parsing.DocxRevisionMarkup;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2465: which lines of a Word CV are list items. Word draws the bullet or the number itself, so the text holds
/// neither. What counts is that the paragraph names a list: the part that says how the list's marks look is not read, and
/// these files have none. The forms are the ones Word 16 writes (measured 2026-12-25): its bullet and number buttons set
/// <c>w:numPr</c> on the paragraph, its list styles hold it in the styles part.
/// </summary>
public class DocxListItemTests
{
    private const string InList = "<w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr>";
    private const string InNoList = "<w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"0\"/></w:numPr>";

    private static readonly string Styles =
        Style("Normal")
        + Style("Liststycke", basedOn: "Normal")
        + Style("Punktlista", InList, basedOn: "Normal")
        + Style("Egenpunkt", basedOn: "Punktlista")
        + Style("Utanpunkt", InNoList, basedOn: "Punktlista")
        + Style("Rubrik2", InList + "<w:outlineLvl w:val=\"1\"/>", basedOn: "Normal")
        + Style("Egenrubrik", basedOn: "Rubrik2")
        + Style("Brodtext", InList + "<w:outlineLvl w:val=\"9\"/>")
        + Style("Tidigare", "<w:pPrChange w:id=\"1\"><w:pPr>" + InList + "</w:pPr></w:pPrChange>")
        + Style("Runt", InList, basedOn: "Omkring") + Style("Omkring", basedOn: "Runt")
        + "<w:style w:type=\"character\" w:styleId=\"Tecken\"><w:pPr>" + InList + "</w:pPr></w:style>";

    public static TheoryData<string, string, bool> Paragraphs() => new()
    {
        { "a plain paragraph", "", false },
        { "the bullet or the number button", "<w:pStyle w:val=\"Liststycke\"/>" + InList, true },
        { "a list without a style", InList, true },
        { "a list style", "<w:pStyle w:val=\"Punktlista\"/>", true },
        { "a style built on a list style", "<w:pStyle w:val=\"Egenpunkt\"/>", true },
        { "the style of a list paragraph, and no list", "<w:pStyle w:val=\"Liststycke\"/>", false },
        { "a list style taken out of its list", "<w:pStyle w:val=\"Punktlista\"/>" + InNoList, false },
        { "a level alone, with a list style", "<w:pStyle w:val=\"Punktlista\"/><w:numPr><w:ilvl w:val=\"1\"/></w:numPr>", true },
        { "a level alone", "<w:numPr><w:ilvl w:val=\"1\"/></w:numPr>", false },
        { "a style that leaves the list of the one it builds on", "<w:pStyle w:val=\"Utanpunkt\"/>", false },
        { "a numbered heading style", "<w:pStyle w:val=\"Rubrik2\"/>", false },
        { "a style built on a numbered heading style", "<w:pStyle w:val=\"Egenrubrik\"/>", false },
        { "a list item with an outline level of its own", InList + "<w:outlineLvl w:val=\"0\"/>", false },
        { "a list item at the level of body text", "<w:pStyle w:val=\"Brodtext\"/>", true },
        { "the list it was in before a tracked change", "<w:pPrChange w:id=\"1\"><w:pPr>" + InList + "</w:pPr></w:pPrChange>", false },
        { "a style's list before a tracked change", "<w:pStyle w:val=\"Tidigare\"/>", false },
        { "a list that a tracked change adds", "<w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/><w:ins w:id=\"1\"/></w:numPr>", true },
        { "a style in a circle", "<w:pStyle w:val=\"Runt\"/>", false },
        { "a style the file does not hold", "<w:pStyle w:val=\"Okand\"/>", false },
        { "a character style's name", "<w:pStyle w:val=\"Tecken\"/>", false },
        { "a list that is no number", "<w:numPr><w:numId w:val=\"x\"/></w:numPr>", false },
    };

    [Theory]
    [MemberData(nameof(Paragraphs))]
    public void Extract_DocxParagraph_IsAListItemWhenItNamesAList(string form, string properties, bool isListItem)
    {
        form.ShouldNotBeEmpty();

        var result = Extract(Para(Kept("Anna")) + Paragraph(properties, Kept("Testade")) + Item(Kept("Ledde")));

        result.RawText.ShouldBe("Anna\nTestade\nLedde");
        ListLines(result).ShouldBe(isListItem ? ["Testade", "Ledde"] : ["Ledde"]);
        result.Provenance[1].ShouldBe(new CvLineProvenance(null, null, null, isListItem));
    }

    public static TheoryData<string, string, string[]> Lines() => new()
    {
        { "blank lines first and between", "<w:p></w:p>" + Para(Kept(" ")) + Item(Kept("a")) + "<w:p></w:p>" + Para(Kept("b")) + Item(Kept("c")) + "<w:p></w:p>", ["a", "c"] },
        { "a line break inside an item", Item(Kept("a"), "<w:r><w:br/></w:r>", Kept("b")) + Para(Kept("c")), ["a", "b"] },
        { "an item inside a text box of a plain paragraph", Para(Kept("a"), TextBoxRun(Item(Kept("b"))), Kept("c")), ["b"] },
        { "a plain text box inside an item", Item(Kept("a"), TextBoxRun(Para(Kept("b"))), Kept("c")), ["a", "c"] },
        { "text outside a paragraph after an item", Item(Kept("a")) + Ins(Kept("b")) + Item(Kept("c")), ["a", "c"] },
        { "a deleted item", Item(Del(DelText("a"))) + Para(Kept("b")) + Item(Kept("c")), ["c"] },
        { "an item joined to the paragraph above", MarkedPara(DeletedMark, Kept("a")) + Item(Kept("b")) + Item(Kept("c")), ["c"] },
        { "a branch that gives way", Alternate("<w:p><w:pPr>" + InList + "</w:pPr><w:r><w:t> </w:t></w:r></w:p>", Para(Kept("a"))) + Item(Kept("b")), ["b"] },
        { "a branch that is skipped", Alternate(Para(Kept("a")), Item(Kept("a"))) + Item(Kept("b")), ["b"] },
        { "a carriage return in the text", Para(Kept("a&#13;b")) + Item(Kept("c&#13;&#10;d")) + Para(Kept("e")), ["c", "d"] },
        { "items in a table", "<w:tbl><w:tr><w:tc>" + Item(Kept("a")) + "</w:tc><w:tc>" + Para(Kept("b")) + "</w:tc></w:tr></w:tbl>", ["a"] },
        { "an item that opens with a space", Item(Kept("  a")) + Para(Kept("b")), ["a"] },
    };

    [Theory]
    [MemberData(nameof(Lines))]
    public void Extract_DocxListItems_AreCarriedOnTheirOwnLines(string shape, string body, string[] listLines)
    {
        shape.ShouldNotBeEmpty();

        ListLines(Extract(body)).ShouldBe(listLines);
    }

    [Theory]
    [InlineData("a damaged part", "<w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:style w:styleId=\"Punktlista\"><w:pPr>" + InList + "</w:pPr></w:style><")]
    [InlineData("a document type", "<!DOCTYPE x [<!ENTITY a \"b\">]><w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>")]
    public void Extract_DocxStylesTheReaderRejects_LeaveWhatTheParagraphSays(string shape, string part)
    {
        shape.ShouldNotBeEmpty();

        var result = PdfPigOpenXmlCvTextExtractor.Extract(
            DocxStoryFixture.Build(Paragraph("<w:pStyle w:val=\"Punktlista\"/>", Kept("a")) + Item(Kept("b")), ("styles", part)),
            CvFileKind.Docx, CancellationToken.None);

        result.RawText.ShouldBe("a\nb");
        ListLines(result).ShouldBe(["b"]);
    }

    [Fact]
    public void Extract_DocxStylesPastTheByteBudget_LeaveTheTextAndTheHeader()
    {
        var styles = Style("Punktlista", InList) + "<!--" + new string(' ', 17 * 1024 * 1024) + "-->";

        var result = PdfPigOpenXmlCvTextExtractor.Extract(
            DocxStoryFixture.Build(Paragraph("<w:pStyle w:val=\"Punktlista\"/>", Kept("a")) + Item(Kept("b")),
                DocxStoryFixture.Part("styles", styles), DocxStoryFixture.Part("header", Para(Kept(Pnr)))),
            CvFileKind.Docx, CancellationToken.None);

        result.RawText.ShouldBe("a\nb");
        result.AuxiliaryText.ShouldBe(Pnr);
        ListLines(result).ShouldBe(["b"]);
    }

    // Word's longest style name is 253 characters. A longer one is read as no style, wherever it stands: a small file
    // can hold one of millions of characters, and reading it once per line held the reader for its whole time (#2465).
    [Theory]
    [InlineData(253, true)]
    [InlineData(254, false)]
    public void Extract_DocxStyleNameLongerThanWordAllows_IsNoStyle(int length, bool isListItem)
    {
        var name = new string('a', length);
        string[] expected = isListItem ? ["direct", "based on it"] : [];

        ListLines(PdfPigOpenXmlCvTextExtractor.Extract(
            DocxStoryFixture.Build(
                Paragraph("<w:pStyle w:val=\"" + name + "\"/>", Kept("direct"))
                + Paragraph("<w:pStyle w:val=\"Kort\"/>", Kept("based on it")) + Para(Kept("plain")),
                DocxStoryFixture.Part("styles", Style(name, InList) + Style("Kort", basedOn: name))),
            CvFileKind.Docx, CancellationToken.None)).ShouldBe(expected);
    }

    [Fact]
    public void Extract_DocxHeaderListItems_AreNotCarried() =>
        PdfPigOpenXmlCvTextExtractor.Extract(
                DocxStoryFixture.Build(Para(Kept("a")), DocxStoryFixture.Part("header", Item(Kept("b")))),
                CvFileKind.Docx, CancellationToken.None)
            .Provenance.ShouldBeSameAs(CvTextProvenance.None);

    // ---------------------------------------------------------------------------------------

    private static string Style(string id, string properties = "", string? basedOn = null) =>
        "<w:style w:type=\"paragraph\" w:styleId=\"" + id + "\">"
        + (basedOn is null ? "" : "<w:basedOn w:val=\"" + basedOn + "\"/>")
        + "<w:pPr>" + properties + "</w:pPr></w:style>";

    private static string Paragraph(string properties, params string[] content) =>
        "<w:p><w:pPr>" + properties + "</w:pPr>" + string.Concat(content) + "</w:p>";

    private static string Item(params string[] content) => Paragraph(InList, content);

    private static string Alternate(string choice, string fallback) =>
        "<mc:AlternateContent><mc:Choice Requires=\"wps\">" + choice + "</mc:Choice><mc:Fallback>" + fallback +
        "</mc:Fallback></mc:AlternateContent>";

    private static CvExtractionResult Extract(string body) =>
        PdfPigOpenXmlCvTextExtractor.Extract(
            DocxStoryFixture.Build(body, DocxStoryFixture.Part("styles", Styles)), CvFileKind.Docx, CancellationToken.None);

    private static string[] ListLines(CvExtractionResult result) =>
        [.. result.RawText.Split('\n').Where((_, line) => result.Provenance[line].IsListItem).Select(line => line.Trim())];
}
