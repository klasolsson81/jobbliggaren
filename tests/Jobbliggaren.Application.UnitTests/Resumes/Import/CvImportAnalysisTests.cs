using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// Segmented says which of the chain's two branches a file took, so that a reader of the result (the
// replay's classifier) does not test the extraction a second time.
public class CvImportAnalysisTests
{
    private readonly ICvTextExtractor _extractor = Substitute.For<ICvTextExtractor>();
    private readonly IResumeSegmenter _segmenter = Substitute.For<IResumeSegmenter>();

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
    public async Task AnExtractionWithoutText_IsNotSegmented(CvExtractionStatus status)
    {
        Extracts(new CvExtractionResult(string.Empty, status, string.Empty, string.Empty));

        var result = await AnalyzeAsync();

        result.Segmented.ShouldBeFalse();
        _segmenter.DidNotReceiveWithAnyArgs().Segment(default!, default!);
    }

    private void Extracts(CvExtractionResult extraction) =>
        _extractor.Extract(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<CvFileKind>(), Arg.Any<CancellationToken>())
            .Returns(extraction);

    private ValueTask<CvImportAnalysisResult> AnalyzeAsync() =>
        new CvImportAnalysis(
                _extractor, _segmenter, Substitute.For<IOccupationCodeDeriver>(), Substitute.For<ISkillResolver>(),
                NeverProposedSkillConceptsLoader.Load())
            .AnalyzeAsync(new byte[] { 1 }, CvFileKind.Pdf, CancellationToken.None);
}
