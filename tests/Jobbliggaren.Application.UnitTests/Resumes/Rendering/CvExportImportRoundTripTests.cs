using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Rendering;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Rendering;

/// <summary>
/// #2420, #2574: a saved CV rendered with the product's own export and imported again. The export writes
/// "role · employer". The import splits that line when its vocabularies know both names. Otherwise, as with
/// an employer that holds a comma ("Acme AB, Torslanda") or one no vocabulary knows, the role still stays in
/// the title, but the entry does not come back as it was.
/// </summary>
[Xunit.Collection("QuestPdfRendering")]
public class CvExportImportRoundTripTests
{
    [Theory]
    [InlineData(nameof(CvTemplate.Klar))]
    [InlineData(nameof(CvTemplate.MorkPanel))]
    public async Task ImportingOurOwnExport_GivesBackBothNames_WhenTheVocabulariesKnowThem(string template)
    {
        var imported = await ExportAndImportAsync(
            template,
            experiences:
            [
                new Experience("Acme AB", "Systemutvecklare", null, null, "Byggde integrationer.", "2020 – 2023"),
                new Experience("Exempels kommun", "Testledare", null, null, "Ledde testarbetet.", "2016 – 2020"),
            ],
            educations: [new Education("Exempeluniversitetet", "Kandidatexamen", null, null, "2013 – 2016")]);

        imported.Experience.Select(e => (e.Title, e.Organization, e.Period)).ShouldBe(
        [
            ("Systemutvecklare", "Acme AB", "2020 – 2023"),
            ("Testledare", "Exempels kommun", "2016 – 2020"),
        ]);
        imported.Education.Select(e => (e.Degree, e.Institution, e.Period)).ShouldBe(
            [("Kandidatexamen", "Exempeluniversitetet", "2013 – 2016")]);
    }

    [Theory]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB, Torslanda")]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB, Göteborg")]
    [InlineData(nameof(CvTemplate.Klar), "Exempels kommun, Socialförvaltningen")]
    [InlineData(nameof(CvTemplate.Klar), "Acme AB")]
    [InlineData(nameof(CvTemplate.MorkPanel), "Acme AB, Torslanda")]
    public async Task ImportingOurOwnExport_NeverReplacesTheTitleWithTheTextAfterAComma(string template, string employer)
    {
        var imported = await ExportAndImportAsync(
            template,
            experiences:
            [
                new Experience(employer, "Systemutvecklare", null, null, "Byggde integrationer.", "2020 – 2023"),
                new Experience(employer, "Testare", null, null, "Testade betalflöden.", "2016 – 2020"),
            ],
            educations: [new Education(employer, "Ekonomikurs", null, null, "2015 – 2016")]);

        imported.Experience.ShouldNotBeEmpty();
        imported.Experience[0].Title.ShouldNotBeNull().ShouldStartWith("Systemutvecklare");
        imported.Education.ShouldHaveSingleItem().Degree.ShouldNotBeNull().ShouldStartWith("Ekonomikurs");
    }

    private static async Task<ParsedResumeContent> ExportAndImportAsync(
        string template, IReadOnlyList<Experience> experiences, IReadOnlyList<Education> educations)
    {
        var ct = TestContext.Current.CancellationToken;
        var content = new ResumeContent(
            new PersonalInfo("Anna Andersson", "anna@example.com", null, null),
            experiences: experiences,
            educations: educations);

        var rendered = await new CvRenderer().RenderAsync(
            content, ResumeLanguage.Sv,
            CvTemplateOptions.Default with { Template = CvTemplate.FromName(template) }, RenderProfile.Visual, ct);
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(rendered.PdfBytes, CvFileKind.Pdf, ct);
        return CvParsingLexiconFixture.Segmenter().Segment(extraction.RawText, extraction.Provenance).Content;
    }
}
