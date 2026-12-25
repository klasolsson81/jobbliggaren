using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Rendering;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Rendering;

/// <summary>
/// #2420: a saved CV rendered with the product's own export and imported again. The export writes
/// "role · employer", which the import does not split at the middle dot, so an employer holding a comma
/// ("Acme AB, Torslanda") is split there. Whatever the split gives, the role stays in the title.
/// </summary>
[Xunit.Collection("QuestPdfRendering")]
public class CvExportImportRoundTripTests
{
    [Theory]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB, Torslanda")]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB, Göteborg")]
    [InlineData(nameof(CvTemplate.Klar), "Exempels kommun, Socialförvaltningen")]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB")]
    [InlineData(nameof(CvTemplate.MorkPanel), "Acme AB, Torslanda")]
    public async Task ImportingOurOwnExport_NeverReplacesTheTitleWithTheTextAfterAComma(string template, string employer)
    {
        var ct = TestContext.Current.CancellationToken;
        var content = new ResumeContent(
            new PersonalInfo("Anna Andersson", "anna@example.com", null, null),
            experiences:
            [
                new Experience(employer, "Systemutvecklare", null, null, "Byggde integrationer.", "2020 – 2023"),
                new Experience(employer, "Testare", null, null, "Testade betalflöden.", "2016 – 2020"),
            ],
            educations: [new Education(employer, "Ekonomikurs", null, null, "2015 – 2016")]);

        var rendered = await new CvRenderer().RenderAsync(
            content, ResumeLanguage.Sv,
            CvTemplateOptions.Default with { Template = CvTemplate.FromName(template) }, RenderProfile.Visual, ct);
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(rendered.PdfBytes, CvFileKind.Pdf, ct);
        var imported = CvParsingLexiconFixture.Segmenter().Segment(extraction.RawText).Content;

        imported.Experience.ShouldNotBeEmpty();
        imported.Experience[0].Title.ShouldNotBeNull().ShouldStartWith("Systemutvecklare");
        imported.Education.ShouldHaveSingleItem().Degree.ShouldNotBeNull().ShouldStartWith("Ekonomikurs");
    }
}
