using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Rendering;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Rendering;

/// <summary>
/// #2420, #2574: a saved CV rendered with the product's own export and imported again. The export writes
/// "role · employer", and every job and every education comes back with both names where the user had them.
/// The narrow template wraps "Exempels kommun, Socialförvaltningen" over two lines, so that pair is not here.
/// </summary>
[Xunit.Collection("QuestPdfRendering")]
public class CvExportImportRoundTripTests
{
    [Theory]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB, Torslanda")]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB, Göteborg")]
    [InlineData(nameof(CvTemplate.Klar), "Exempels kommun, Socialförvaltningen")]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB")]
    [InlineData(nameof(CvTemplate.Klar), "Exempel Cars")]
    [InlineData(nameof(CvTemplate.MorkPanel), "Acme AB, Torslanda")]
    [InlineData(nameof(CvTemplate.MorkPanel), "Acme AB")]
    [InlineData(nameof(CvTemplate.MorkPanel), "Exempel Cars")]
    public async Task ImportingOurOwnExport_GivesEveryEntryItsOwnTwoNames(string template, string employer)
    {
        var ct = TestContext.Current.CancellationToken;
        var content = new ResumeContent(
            new PersonalInfo("Anna Andersson", "anna@example.com", null, null),
            experiences:
            [
                new Experience(employer, "Systemutvecklare", null, null, "Byggde integrationer.", "2020 – 2023"),
                new Experience(employer, "Testare", null, null, "Testade betalflöden.", "2016 – 2020"),
            ],
            educations:
            [
                new Education(employer, "Ekonomikurs", null, null, "2015 – 2016"),
                new Education("Exempelskolan", "Gymnasieexamen", null, null, "2012 – 2015"),
            ]);

        var rendered = await new CvRenderer().RenderAsync(
            content, ResumeLanguage.Sv,
            CvTemplateOptions.Default with { Template = CvTemplate.FromName(template) }, RenderProfile.Visual, ct);
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(rendered.PdfBytes, CvFileKind.Pdf, ct);
        var imported = CvParsingLexiconFixture.Segmenter().Segment(extraction.RawText).Content;

        imported.Experience.Select(e => (e.Title, e.Organization, e.Period)).ShouldBe(
        [
            ("Systemutvecklare", employer, "2020 – 2023"),
            ("Testare", employer, "2016 – 2020"),
        ]);
        imported.Education.Select(e => (e.Degree, e.Institution, e.Period)).ShouldBe(
        [
            ("Ekonomikurs", employer, "2015 – 2016"),
            ("Gymnasieexamen", "Exempelskolan", "2012 – 2015"),
        ]);
    }
}
