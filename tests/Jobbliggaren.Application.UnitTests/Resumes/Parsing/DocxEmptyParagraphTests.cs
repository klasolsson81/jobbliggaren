using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #1805, closed into #2465: why an empty paragraph that Word writes as <c>&lt;w:p/&gt;</c> gives no blank line.
/// The segmenter takes a blank line as the edge of an entry, and Word also puts one below a header. The other
/// spelling, a paragraph with formatting and no text, does give the blank line: its rows show what these CVs would
/// read as if both did.
/// </summary>
public class DocxEmptyParagraphTests
{
    private const string Bare = "<w:p/>";
    private const string Formatted = "<w:p><w:pPr/></w:p>";

    private const string NativeList = "a native list, which carries no mark in the text";
    private const string DateBelow = "the period below an empty paragraph";
    private const string InlineSkills = "a skills line inside a job";

    private static readonly (string?, string?, string?)[] Jobs =
        [("Testledare", "Exempel AB", "2020 - 2023"), ("Testare", "Prov AB", "2017 - 2020")];

    [Theory]
    [InlineData(NativeList)]
    [InlineData(DateBelow)]
    [InlineData(InlineSkills)]
    public void ExtractAndSegment_ABareEmptyParagraph_ReadsBothJobsAndNothingElse(string shape) =>
        Read(Body(shape, Bare)).ShouldBe(Jobs);

    // The reader knows the list items, so the blank line above them is no longer read as a new job (#2465).
    [Fact]
    public void ExtractAndSegment_AFormattedEmptyParagraphAboveANativeList_ReadsBothJobsAndNothingElse() =>
        Read(Body(NativeList, Formatted)).ShouldBe(Jobs);

    // Known limit, #2465. A change that makes a row here read right makes #1805 worth opening again.
    [Theory]
    [InlineData(DateBelow)]
    [InlineData(InlineSkills)]
    public void ExtractAndSegment_AFormattedEmptyParagraph_InventsOrLosesAJob(string shape)
    {
        (string?, string?, string?)[] expected = shape switch
        {
            DateBelow =>
            [
                ("Testledare", "Exempel AB", null), ("Testare", "Prov AB", "2020 - 2023"), (null, null, "2017 - 2020"),
            ],
            _ => [("Testledare", "Exempel AB", "2020 - 2023")],
        };

        Read(Body(shape, Formatted)).ShouldBe(expected);
    }

    private static string Body(string shape, string empty) => shape switch
    {
        NativeList =>
            Lines("Arbetslivserfarenhet", "Testledare, Exempel AB", "2020 - 2023") + empty
            + ListItem("Testade betalflöden") + ListItem("Byggde testmiljö") + empty
            + Lines("Testare, Prov AB", "2017 - 2020") + empty
            + ListItem("Skrev testfall") + ListItem("Rapporterade fel"),
        DateBelow =>
            Lines("Arbetslivserfarenhet", "Testledare, Exempel AB") + empty
            + Lines("2020 - 2023", "Testare, Prov AB") + empty + Lines("2017 - 2020"),
        _ =>
            Lines("Arbetslivserfarenhet", "Testledare, Exempel AB", "2020 - 2023", "Ledde testarbetet.") + empty
            + Lines("Kompetenser: C#, SQL") + empty
            + Lines("Testare, Prov AB", "2017 - 2020", "Skrev testfall."),
    };

    private static string Lines(params string[] lines) =>
        string.Concat(lines.Select(line => $"<w:p><w:r><w:t>{line}</w:t></w:r></w:p>"));

    private static string ListItem(string text) =>
        "<w:p><w:pPr><w:pStyle w:val=\"ListParagraph\"/><w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr></w:pPr>"
        + $"<w:r><w:t>{text}</w:t></w:r></w:p>";

    private static (string?, string?, string?)[] Read(string body)
    {
        var bytes = DocxStoryFixture.Build(Lines("Anna Andersson") + body);
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(bytes, CvFileKind.Docx, CancellationToken.None);

        return [.. new HeadingDrivenResumeSegmenter(CvParsingLexiconLoader.Load(), CvParsingLexiconFixture.Places())
            .Segment(extraction.RawText, extraction.Provenance).Content.Experience.Select(e => (e.Title, e.Organization, e.Period))];
    }
}
