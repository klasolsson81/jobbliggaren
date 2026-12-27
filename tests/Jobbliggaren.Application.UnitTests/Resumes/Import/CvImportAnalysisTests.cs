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
    private readonly ISkillResolver _skillResolver = Substitute.For<ISkillResolver>();

    public CvImportAnalysisTests() =>
        _deriver.DeriveManyAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(_ => new ValueTask<OccupationDerivationResult>(new OccupationDerivationResult("Kock", [])));

    [Fact]
    public async Task AnExtractionWithText_IsSegmented()
    {
        Extracts(new CvExtractionResult("Anna Andersson\nKompetenser\nC#", CvExtractionStatus.Extracted, string.Empty, string.Empty));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(new ResumeSegmentationResult(
            ParsedResumeContent.Empty, ResumeLanguage.Sv, ParseConfidence.FromSections([])));

        var result = await AnalyzeAsync();

        result.Segmented.ShouldBeTrue();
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

    // #2556: the sections come from the reader beside the text, so a number only they hold is found too. No real file
    // gives such an answer; a reader with a bug, or one a file has taken over, could.
    private const string Synthetic = "811218-9876";

    private static readonly Dictionary<string, ResumeSegmentationResult> HeldBySections = new(StringComparer.Ordinal)
    {
        ["the full name"] = Of(new ParsedResumeContent(new ParsedContact($"Anna {Synthetic}", null, null, null))),
        ["a link"] = Of(new ParsedResumeContent(new ParsedContact(null, null, null, null, ["example.com/811218%2D9876"]))),
        ["the profile"] = Of(new ParsedResumeContent(ParsedContact.Empty, profile: Synthetic)),
        ["the preamble"] = Of(new ParsedResumeContent(ParsedContact.Empty, preamble: Synthetic)),
        ["a job's raw text"] = Of(new ParsedResumeContent(
            ParsedContact.Empty, experience: [new ParsedExperience("Kock", null, null, $"Kock\n811218 9876")])),
        ["a job's heading"] = Of(new ParsedResumeContent(
            ParsedContact.Empty, experience: [new ParsedExperience("Kock", null, null, "Kock", SectionHeading: Synthetic)])),
        ["an education's description"] = Of(new ParsedResumeContent(
            ParsedContact.Empty, education: [new ParsedEducation("Skolan", null, null, "Skolan", Description: Synthetic)])),
        ["a skill"] = Of(new ParsedResumeContent(ParsedContact.Empty, skills: ["C#", Synthetic])),
        ["a line of a section of its own"] = Of(new ParsedResumeContent(
            ParsedContact.Empty, sections: [new ParsedSection("Övrigt", [new ParsedSectionEntry(null, ["B-körkort", Synthetic])])])),
        ["the evidence of a section"] = new ResumeSegmentationResult(
            ParsedResumeContent.Empty, ResumeLanguage.Sv, ParseConfidence.FromSections(
                [new SectionConfidence(ParsedSectionKind.Skills, SectionConfidenceLevel.Confident, [Synthetic])])),
        ["two fields, the same number"] = Of(new ParsedResumeContent(
            ParsedContact.Empty, profile: Synthetic, skills: ["19" + Synthetic])),
    };

    private static ResumeSegmentationResult Of(ParsedResumeContent content) =>
        new(content, ResumeLanguage.Sv, ParseConfidence.FromSections([]));

    public static TheoryData<string> PlacesInTheSections() => [.. HeldBySections.Keys];

    [Theory]
    [MemberData(nameof(PlacesInTheSections))]
    public async Task APersonnummerThatOnlyTheSectionsHold_IsFound(string place)
    {
        Extracts(new CvExtractionResult("Anna Andersson", CvExtractionStatus.Extracted, string.Empty, string.Empty));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(HeldBySections[place]);

        (await AnalyzeAsync()).BodyPersonnummerMatches.Count.ShouldBe(1);
    }

    [Fact]
    public async Task APersonnummerInTheTextAndItsSections_IsCountedAsTheTextHoldsIt()
    {
        Extracts(new CvExtractionResult(
            $"Anna {Synthetic}\n701063-2391", CvExtractionStatus.Extracted, string.Empty, string.Empty));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(HeldBySections["the profile"]);

        (await AnalyzeAsync()).BodyPersonnummerMatches.Count.ShouldBe(2);
    }

    // #2556: one character or one line more than a CV may hold, and nothing is derived from the text.
    [Theory]
    [InlineData(200_000, 1, false)]
    [InlineData(200_001, 1, true)]
    [InlineData(10_000, 10_000, false)]
    [InlineData(10_001, 10_001, true)]
    public async Task ATextLongerThanACvMayBe_IsRefusedBeforeAnythingIsDerivedFromIt(int characters, int lines, bool refused)
    {
        Extracts(new CvExtractionResult(
            new string('\n', lines - 1) + new string('a', characters - lines + 1),
            CvExtractionStatus.Extracted, string.Empty, string.Empty));
        _segmenter.Segment(Arg.Any<string>(), Arg.Any<CvTextProvenance>()).Returns(Of(new ParsedResumeContent(
            ParsedContact.Empty, experience: [new ParsedExperience("Kock", null, null, "Kock")], skills: ["C#"])));

        var result = await AnalyzeAsync();

        result.Refusal?.Code.ShouldBe("Resume.TooLong");
        (result.Refusal is not null).ShouldBe(refused);
        _deriver.ReceivedCalls().Any().ShouldBe(!refused);
        _skillResolver.ReceivedCalls().Any().ShouldBe(!refused);
    }

    private void Extracts(CvExtractionResult extraction) =>
        _reader.ReadAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<CvFileKind>(), Arg.Any<CancellationToken>())
            .Returns(_ => new ValueTask<CvFileReading>(new CvFileReading(
                extraction, CvLayoutMetrics.NotApplicable(1),
                CvFileReading.HoldsText(extraction) ? _segmenter.Segment(extraction.RawText, extraction.Provenance) : null)));

    private ValueTask<CvImportAnalysisResult> AnalyzeAsync() =>
        new CvImportAnalysis(
                _reader, _deriver, _skillResolver,
                NeverProposedSkillConceptsLoader.Load(), CvParsingLexiconFixture.Port())
            .AnalyzeAsync(new byte[] { 1 }, CvFileKind.Pdf, CancellationToken.None);
}
