using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;
using NSubstitute;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Parsing.DocxRevisionMarkup;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// CA2012: stubbing a ValueTask-returning port member is intercepted, never consumed.
#pragma warning disable CA2012

// Segmented says which of the chain's two branches a file took, so that a reader of the result (the
// replay's classifier) does not test the extraction a second time.
public class CvImportAnalysisTests
{
    private readonly ICvFileReader _reader = Substitute.For<ICvFileReader>();
    private readonly IResumeSegmenter _segmenter = Substitute.For<IResumeSegmenter>();
    private readonly IOccupationCodeDeriver _deriver = Substitute.For<IOccupationCodeDeriver>();

    [Fact]
    public async Task AnExtractionWithText_IsSegmented()
    {
        Extracts(new CvExtractionResult("Anna Andersson\nKompetenser\nC#", CvExtractionStatus.Extracted, string.Empty, string.Empty));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(new ResumeSegmentationResult(
            ParsedResumeContent.Empty, ResumeLanguage.Sv, ParseConfidence.FromSections([])));

        var result = await AnalyzeAsync();

        result.Segmented.ShouldBeTrue();
        _segmenter.Received(1).Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>());
    }

    [Theory]
    [InlineData(CvExtractionStatus.NoTextLayer)]
    [InlineData(CvExtractionStatus.Empty)]
    [InlineData(CvExtractionStatus.TooDemanding)]
    [InlineData(CvExtractionStatus.TimedOut)]
    [InlineData(CvExtractionStatus.ReaderStopped)]
    [InlineData(CvExtractionStatus.TooManyPages)]
    public async Task AnExtractionWithoutText_IsNotSegmented(CvExtractionStatus status)
    {
        Extracts(new CvExtractionResult(string.Empty, status, string.Empty, string.Empty));

        var result = await AnalyzeAsync();

        result.Segmented.ShouldBeFalse();
        _segmenter.DidNotReceiveWithAnyArgs().Segment(default!, default!);
    }

    // #2574: the deriver makes a key of every title and degree, and the key of text that cannot be normalized
    // throws. Without the dot such a line is no degree, so the import goes through, and it must with the dot.
    [Theory]
    [InlineData(0xD83C)]
    [InlineData(0xFFFE)]
    public async Task ADottedEducationWithTextThatCannotBeNormalized_IsImported(int unit)
    {
        Extracts(new CvExtractionResult(
            "Arbetslivserfarenhet\nTestledare, Exempel AB\n2020 – 2023\nLedde testarbetet.\n"
                + $"Utbildning\n2015 – 2018\n{(char)unit} Kandidatexamen · Exempeluniversitetet",
            CvExtractionStatus.Extracted, string.Empty, string.Empty));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>())
            .Returns(call => CvParsingLexiconFixture.Segmenter().Segment(call.ArgAt<string>(0), call.ArgAt<CvTextProvenance>(1)));
        _deriver.DeriveManyAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            foreach (var title in call.ArgAt<IReadOnlyList<string>>(0))
                OccupationWords.KeyOf(title);
            return new ValueTask<OccupationDerivationResult>(new OccupationDerivationResult(string.Empty, []));
        });

        var result = await AnalyzeAsync();

        result.Content.Education.ShouldHaveSingleItem().Institution.ShouldNotBeNull().ShouldContain(" · ");
        Should.Throw<ArgumentException>(() => OccupationWords.KeyOf(((char)unit).ToString()));
    }

    // #2365: the deriver still reads the office, which the bransch picker answers with. The chain drops it.
    [Fact]
    public async Task AReligiousOfficeTheDeriverReads_IsNoCandidateOfTheImport()
    {
        Extracts(new CvExtractionResult("Kyrkoherde", CvExtractionStatus.Extracted, string.Empty, string.Empty));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(new ResumeSegmentationResult(
            new ParsedResumeContent(
                ParsedContact.Empty,
                experience: [new ParsedExperience("Kyrkoherde", null, "2020–2024", "Kyrkoherde 2020–2024")]),
            ResumeLanguage.Sv, ParseConfidence.FromSections([])));
        var other = new OccupationCandidate(
            "shkw_ojo_UL2", "Fordonsmontörer", OccupationMatchKind.ExactOccupationName, "Fordonsmontör");
        _deriver.DeriveManyAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<OccupationDerivationResult>(new OccupationDerivationResult("Kyrkoherde",
            [
                new OccupationCandidate(
                    "x9mo_1VH_Rps", "Chefer och ledare inom trossamfund", OccupationMatchKind.ExactOccupationName, "Kyrkoherde"),
                other,
            ])));

        var result = await AnalyzeAsync();

        result.OccupationCandidates.ShouldBe([other]);
    }

    // #2465: the scan reads a line again where a tracked change or a non-breaking hyphen gives it more than one
    // reading. The user is told how many numbers were found, so the same number read again is not one more.
    private const string Hyphen = "<w:r><w:noBreakHyphen/></w:r>";

    private static readonly Dictionary<string, (string Body, int Count)> Counted = new(StringComparer.Ordinal)
    {
        ["a phone number with a non-breaking hyphen after it"] =
            (Para(Kept(Pnr + " 070"), Hyphen, Kept("123 45 67")), 1),
        ["its own non-breaking hyphen"] = (Para(Kept("811218"), Hyphen, Kept("9876")), 1),
        ["a tracked change on its line"] = (Para(Kept(Pnr + " "), Del(DelText("ett")), Ins(Kept("två"))), 1),
        ["deleted and still in the file"] = (Para(Kept("Anna "), Del(DelText(Pnr))), 1),
        ["split by an insertion"] = (Para(Kept("811218-"), Ins(Kept("x")), Kept("9876")), 1),
        ["twice on the page"] = (Para(Kept(Pnr)) + Para(Kept(Pnr + " 070"), Hyphen, Kept("123 45 67")), 2),
        ["two numbers, one of them deleted"] =
            (Para(Kept(Pnr + " "), Del(DelText("701063-2391"))), 2),
        ["with and without its century"] =
            (Para(Kept(Pnr + " "), Del(DelText("19" + Pnr))), 1),
        ["none"] = (Para(Kept("070"), Hyphen, Kept("123 45 67")), 0),
    };

    public static TheoryData<string> CountedForms() => [.. Counted.Keys];

    [Theory]
    [MemberData(nameof(CountedForms))]
    public async Task APersonnummerThatFurtherReadingsRepeat_IsCountedOnce(string form)
    {
        Extracts(PdfPigOpenXmlCvTextExtractor.Extract(
            DocxStoryFixture.Build(Counted[form].Body), CvFileKind.Docx, CancellationToken.None));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(new ResumeSegmentationResult(
            ParsedResumeContent.Empty, ResumeLanguage.Sv, ParseConfidence.FromSections([])));

        (await AnalyzeAsync()).BodyPersonnummerMatches.Count.ShouldBe(Counted[form].Count);
    }

    // #2556: where the numbers were found. One beside the text that the text holds too is no hit of its own.
    [Theory]
    [InlineData(CvFileKind.Pdf, "Anna", "", "", Pnr, 1, true)]
    [InlineData(CvFileKind.Pdf, "Anna " + Pnr, "", "", Pnr, 1, false)]
    [InlineData(CvFileKind.Pdf, "Anna 19" + Pnr, "", "", Pnr, 1, false)]
    [InlineData(CvFileKind.Pdf, "Anna " + Pnr, "", "", "701063-2391", 2, true)]
    [InlineData(CvFileKind.Pdf, "Anna", "", Pnr, "", 1, false)]
    [InlineData(CvFileKind.Pdf, "", Pnr, "", "", 1, false)]
    [InlineData(CvFileKind.Docx, "Anna", Pnr, "", "", 1, true)]
    [InlineData(CvFileKind.Docx, "Anna", "", Pnr, "", 1, true)]
    [InlineData(CvFileKind.Docx, "Anna " + Pnr, "", Pnr, Pnr, 1, false)]
    [InlineData(CvFileKind.Docx, "Anna " + Pnr, Pnr, "", "", 2, true)]
    [InlineData(CvFileKind.Docx, "Anna", Pnr, "", "701063-2391", 2, true)]
    [InlineData(CvFileKind.Docx, "", Pnr, "", "", 1, true)]
    [InlineData(CvFileKind.Docx, "Anna 811218-\n9876", "", "", Pnr, 1, true)]
    [InlineData(CvFileKind.Docx, "Anna " + Pnr + "  070 123 45 67", "", "", Pnr, 1, false)]
    [InlineData(CvFileKind.Pdf, "Anna", "", Pnr, Pnr, 1, false)]
    [InlineData(CvFileKind.Pdf, "", "", "", Pnr, 1, true)]
    [InlineData(CvFileKind.Docx, "Anna", "", "", "", 0, false)]
    public async Task APersonnummerBesideTheText_IsCountedOnce_AndSaidToStandThere(
        CvFileKind kind, string text, string auxiliary, string revision, string beside, int count, bool outside)
    {
        Extracts(new CvExtractionResult(text, CvExtractionStatus.Extracted, auxiliary, revision) { NumbersBesideText = beside });
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(new ResumeSegmentationResult(
            ParsedResumeContent.Empty, ResumeLanguage.Sv, ParseConfidence.FromSections([])));

        var result = await AnalyzeAsync(kind);

        result.BodyPersonnummerMatches.Count.ShouldBe(count);
        result.PersonnummerOutsideText.ShouldBe(outside);
    }

    private static readonly Dictionary<string, (string Body, (string, string)[] Parts, int Count, bool Outside)> Placed =
        new(StringComparer.Ordinal)
        {
            ["on the page"] = (Para(Kept(Pnr)), [], 1, false),
            ["in a tracked insertion"] = (Para(Ins(Kept(Pnr))), [], 1, false),
            ["in a text box"] = (Para(TextBoxRun(Para(Kept(Pnr)))), [], 1, false),
            ["in the header"] = (Para(Kept("Anna")), [DocxStoryFixture.Part("header", Para(Kept(Pnr)))], 1, true),
            ["in a comment"] = (Para(Kept("Anna")), [DocxStoryFixture.Part("comment", Para(Kept(Pnr)))], 1, true),
            ["on the page and in the header"] = (Para(Kept(Pnr)), [DocxStoryFixture.Part("header", Para(Kept(Pnr)))], 2, true),
            ["deleted from the page"] = (Para(Kept("Anna "), Del(DelText(Pnr))), [], 1, true),
            ["deleted from the page, with a line that also changed"] =
                (Para(Kept("Anna "), Del(DelText(Pnr)), Ins(Kept("Karin"))), [], 1, true),
            ["deleted from the header"] =
                (Para(Kept("Anna")), [DocxStoryFixture.Part("header", Para(Del(DelText(Pnr))))], 1, true),
            ["moved on the page"] = (Para(MovedFrom(Kept(Pnr))) + Para(MovedTo(Kept(Pnr))), [], 1, false),
            ["whole once a deletion is accepted"] = (Para(Kept("811218-"), Del(DelText("x")), Kept("9876")), [], 1, false),
            ["whole on the page as written, beside a deletion"] =
                (Para(Kept("811218"), Hyphen, Kept("9876 "), Del(DelText("ett"))), [], 1, false),
            ["only in the main text read again"] = (Para(
                "<mc:AlternateContent><mc:Choice Requires=\"wps\">" + Kept("Anna") + "</mc:Choice><mc:Fallback>" + Kept(Pnr) +
                "</mc:Fallback></mc:AlternateContent>"), [], 1, false),
            ["in old WordArt"] =
                (Para("<w:r><w:pict><v:shape><v:textpath string=\"" + Pnr + "\"/></v:shape></w:pict></w:r>"), [], 1, true),
        };

    public static TheoryData<string> Places() => [.. Placed.Keys];

    [Theory]
    [MemberData(nameof(Places))]
    public async Task APersonnummerInAWordFile_IsSaidToStandOutsideTheText_OnlyWhenItDoes(string place)
    {
        var (body, parts, count, outside) = Placed[place];
        Extracts(PdfPigOpenXmlCvTextExtractor.Extract(DocxStoryFixture.Build(body, parts), CvFileKind.Docx, CancellationToken.None));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(new ResumeSegmentationResult(
            ParsedResumeContent.Empty, ResumeLanguage.Sv, ParseConfidence.FromSections([])));

        var result = await AnalyzeAsync(CvFileKind.Docx);

        result.BodyPersonnummerMatches.Count.ShouldBe(count);
        result.PersonnummerOutsideText.ShouldBe(outside);
    }

    private void Extracts(CvExtractionResult extraction) =>
        _reader.ReadAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<CvFileKind>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<CvFileReading>(new CvFileReading(extraction, CvLayoutMetrics.NotApplicable(1))));

    private ValueTask<CvImportAnalysisResult> AnalyzeAsync(CvFileKind kind = CvFileKind.Pdf) =>
        new CvImportAnalysis(
                _reader, _segmenter, _deriver, Substitute.For<ISkillResolver>(),
                NeverProposedSkillConceptsLoader.Load(), CvParsingLexiconFixture.Port())
            .AnalyzeAsync(new byte[] { 1 }, kind, CancellationToken.None);
}
