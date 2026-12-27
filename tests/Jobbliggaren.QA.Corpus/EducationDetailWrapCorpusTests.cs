using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.QA.Corpus.Layout;
using Jobbliggaren.QA.Corpus.Layout.Generation;
using Shouldly;

namespace Jobbliggaren.QA.Corpus;

/// <summary>
/// #2358 meets #2349: an education's detail line that wraps on the page stays that education's
/// description, whether the page says the line goes on (one line) or does not (two).
/// </summary>
public sealed class EducationDetailWrapCorpusTests
{
    [Theory]
    [InlineData(
        "Examensarbete om schemaläggning av batchjobb i stora system, med mätningar av hur lång tid varje steg tog och varför.",
        1)]
    [InlineData(
        "Examensarbete om schemaläggning av batchjobb i stora system, med mätningar från Exempelkommun Göteborgs Hamn Angered Kortedala Bergsjön.",
        2)]
    public void WrappedDetailLine_StaysTheEducationsDescription(string detail, int lines)
    {
        var educations = CvModel.Swedish.Educations;
        var model = CvModel.Swedish with { Educations = [educations[0] with { Detail = detail }, .. educations.Skip(1)] };

        foreach (var pdf in new[] { QuestPdfCvRenderer.SingleColumn(model), QuestPdfCvRenderer.BulletedEducations(model) })
        {
            var read = Read(pdf).Education;

            read.Select(e => e.Institution).ShouldBe(educations.Select(e => e.Marker));
            read[0].Description.ShouldNotBeNull();
            read[0].Description!.Split('\n').Length.ShouldBe(lines);
            read[0].Description!.Replace('\n', ' ').ShouldBe(detail);
            read.Skip(1).ShouldAllBe(e => e.Description == null);
        }
    }

    // #2465: the period as a list item of its own, or as a plain line, below each education.
    [Theory]
    [InlineData("• ")]
    [InlineData("- ")]
    [InlineData("")]
    public void PeriodBelowItsListedEducation_IsThatEducations(string periodMark)
    {
        var educations = CvModel.Swedish.Educations;

        var content = Read(QuestPdfCvRenderer.BulletedEducationsOverTheirPeriods(CvModel.Swedish, periodMark));

        content.Education.Select(e => (e.Degree, e.Institution, e.Period, e.Description))
            .ShouldBe(educations.Select(e => ((string?)e.Degree, (string?)e.Marker, (string?)e.Period, (string?)null)));
        content.Sections.ShouldNotContain(s => s.Heading == CvModel.Swedish.Headings.Education);
    }

    // A known limit (ADR 0194, amendment of 2026-12-25), and the one shape where text can stand under the
    // wrong degree: the second item wraps after its separator, before a capital, back to the left edge, so
    // the page gives no evidence that the line goes on. Its text is kept, none of it is lost.
    [Fact]
    public void WrappedListItemWithoutEvidence_PutsItsFirstHalfUnderTheEducationAbove()
    {
        const string Long = " med inriktning mot Tillämpad Matematik Och Statistik Samt Datateknik";
        var educations = CvModel.Swedish.Educations;
        var model = CvModel.Swedish with { Educations = [.. educations.Select(e => e with { Degree = e.Degree + Long })] };

        var content = Read(QuestPdfCvRenderer.BulletedEducations(model));

        content.Education.Select(e => e.Institution).ShouldBe([educations[0].Marker, educations[2].Marker]);
        content.Education[0].Description.ShouldBe($"• {educations[1].Degree}{Long} -");
        content.Education[1].Description.ShouldBeNull();
        content.Sections.Single(s => s.Heading == model.Headings.Education).Entries
            .SelectMany(e => e.Lines).ShouldBe([$"{educations[1].Marker}, {educations[1].Period}"]);
    }

    private static ParsedResumeContent Read(byte[] pdf)
    {
        var extracted = PdfPigOpenXmlCvTextExtractor.Extract(
            pdf, CvFileKind.Pdf, TestContext.Current.CancellationToken);
        return new HeadingDrivenResumeSegmenter(CvParsingLexiconLoader.Load(), CvPlaceLexiconLoader.Load())
            .Segment(extracted.RawText, extracted.Provenance).Content;
    }
}
