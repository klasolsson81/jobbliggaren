using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;
using NSubstitute;
using Shouldly;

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
    public async Task AnExtractionWithoutText_IsNotSegmented(CvExtractionStatus status)
    {
        Extracts(new CvExtractionResult(string.Empty, status, string.Empty, string.Empty));

        var result = await AnalyzeAsync();

        result.Segmented.ShouldBeFalse();
        _segmenter.DidNotReceiveWithAnyArgs().Segment(default!, default!);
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

    private void Extracts(CvExtractionResult extraction) =>
        _reader.ReadAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<CvFileKind>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<CvFileReading>(new CvFileReading(extraction, CvLayoutMetrics.NotApplicable(1))));

    private ValueTask<CvImportAnalysisResult> AnalyzeAsync() =>
        new CvImportAnalysis(
                _reader, _segmenter, _deriver, Substitute.For<ISkillResolver>(),
                NeverProposedSkillConceptsLoader.Load(), CvParsingLexiconFixture.Port())
            .AnalyzeAsync(new byte[] { 1 }, CvFileKind.Pdf, CancellationToken.None);
}
