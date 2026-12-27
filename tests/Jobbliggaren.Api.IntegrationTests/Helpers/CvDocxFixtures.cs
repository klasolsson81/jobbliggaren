using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Jobbliggaren.Api.IntegrationTests.Helpers;

/// <summary>
/// Real in-memory DOCX CV fixtures for tests that need the import to reach a specific
/// <c>AutoPromoteOutcome</c> against the REAL extractor and segmenter. The 8-byte PDF stub used
/// elsewhere has no text layer, so it can only ever produce a degraded parse — which is exactly
/// why the Promoted arm has been unreachable from integration tests until now.
/// </summary>
public static class CvDocxFixtures
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    /// <summary>
    /// A minimal, valid in-memory DOCX (OpenXml) — identical construction to
    /// <c>PdfPigOpenXmlCvTextExtractorTests.BuildDocx</c>, so the real extractor yields the
    /// paragraphs back as raw text. The two private copies this assembly used to carry were
    /// retired in favour of this one.
    /// </summary>
    public static byte[] BuildDocx(params string[] paragraphs) =>
        BuildDocx([.. paragraphs.Select(text => new Paragraph(new Run(new Text(text))))]);

    /// <summary>The same package from paragraphs the caller builds, for run content a string cannot
    /// carry.</summary>
    public static byte[] BuildDocx(params Paragraph[] paragraphs)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(
            stream, WordprocessingDocumentType.Document))
        {
            var mainPart = document.AddMainDocumentPart();
            mainPart.Document = new Document(new Body(paragraphs));
            mainPart.Document.Save();
        }

        return stream.ToArray();
    }

    /// <summary>The same file with a title among its properties, which no page shows.</summary>
    public static byte[] WithTitle(byte[] docx, string title)
    {
        using var stream = new MemoryStream();
        stream.Write(docx);
        using (var document = WordprocessingDocument.Open(stream, isEditable: true))
            document.PackageProperties.Title = title;

        return stream.ToArray();
    }

    /// <summary>A DOCX whose main text is empty and whose page header holds one line.</summary>
    public static byte[] BuildDocxWithOnlyAHeader(string headerText)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var mainPart = document.AddMainDocumentPart();
            var headerPart = mainPart.AddNewPart<HeaderPart>();
            headerPart.Header = new Header(new Paragraph(new Run(new Text(headerText))));
            mainPart.Document = new Document(new Body(
                new Paragraph(),
                new SectionProperties(new HeaderReference
                {
                    Type = HeaderFooterValues.Default,
                    Id = mainPart.GetIdOfPart(headerPart),
                })));
        }

        return stream.ToArray();
    }

    /// <summary>
    /// A Swedish developer CV carrying the headings the heading-driven segmenter keys on, so the
    /// parse is confident enough for auto-promote and the deterministic derivers have both an
    /// education and an experience source to work from. Deliberately carries NO personnummer —
    /// the personnummer gate would otherwise block the promote before buildability is asked.
    /// </summary>
    public static byte[] ConfidentSwedishDeveloperCv() => BuildDocx(
        "Anna Andersson",
        "anna.andersson@example.com",
        "070-123 45 67",
        "Stockholm",
        "Profil",
        "Fullstack-utvecklare med flera års erfarenhet av .NET och webb.",
        "Arbetslivserfarenhet",
        "Systemutvecklare, Acme AB, 2021-2024",
        "Byggde och förvaltade webbtjänster i C# och ASP.NET Core.",
        "Backend-utvecklare, Contoso AB, 2018-2021",
        "Utvecklade API:er och integrationer.",
        "Utbildning",
        "Systemutvecklare .NET, NBI Handelsakademin, 2016-2018",
        "Kompetenser",
        "C#, .NET, ASP.NET Core, PostgreSQL, Entity Framework Core, React, TypeScript");
}
