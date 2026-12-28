using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QuestDocument = QuestPDF.Fluent.Document;

namespace Jobbliggaren.Api.IntegrationTests.Helpers;

/// <summary>
/// Real PDF bytes for tests that need an import to run the real extractor over a text layer. The
/// 8-byte PDF stub used elsewhere has none, and the DOCX fixtures cannot carry the one
/// thing a PDF has and a DOCX does not: a content stream whose order is the producer's choice.
/// Every value is invented.
/// </summary>
public static class CvPdfFixtures
{
    public const string ContentType = "application/pdf";

    // One slot per line, so the two renderings below place every line at the same position and
    // differ only in the order the lines enter the content stream.
    private const float SlotHeightPoints = 15f;

    static CvPdfFixtures() => QuestPDF.Settings.License = LicenseType.Community;

    /// <summary>The section headings of <see cref="DeveloperThenWarehouseCv"/>.</summary>
    public static IReadOnlySet<string> Headings { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "PROFIL", "ARBETSLIVSERFARENHET", "UTBILDNING", "KOMPETENSER", "SPRÅK",
    };

    /// <summary>
    /// A one-column Swedish CV: two jobs whose titles are occupation names, one education, seven
    /// skills the taxonomy carries, two languages.
    /// </summary>
    public static IReadOnlyList<string> DeveloperThenWarehouseCv { get; } =
    [
        "Anna Andersson",
        "anna.andersson@example.com",
        "070-123 45 67",
        "Göteborg",
        "PROFIL",
        "Systemutvecklare med erfarenhet av betalflöden och integrationer.",
        "ARBETSLIVSERFARENHET",
        "Systemutvecklare - Exempelbolaget AB",
        "2021 - 2026",
        "Byggde tjänster för betalflöden och ansvarade för driften.",
        "Lagerarbetare - Provlagret AB",
        "2018 - 2021",
        "Plock, pack och inleverans i ett centrallager.",
        "UTBILDNING",
        "Civilingenjör, datateknik - Exempelhögskolan",
        "2013 - 2018",
        "KOMPETENSER",
        "C#",
        "PostgreSQL",
        "TypeScript",
        "SQL",
        "Git",
        "Docker",
        "Scrum",
        "SPRÅK",
        "Svenska - modersmål",
        "Engelska - flytande",
    ];

    private const string SkillsHeading = "KOMPETENSER";

    private static readonly string[] SkillLines = ["C#", "PostgreSQL", "TypeScript", "SQL", "Git", "Docker", "Scrum"];

    /// <summary>
    /// <see cref="DeveloperThenWarehouseCv"/> with its skills heading written as
    /// <paramref name="heading"/> (#2365).
    /// </summary>
    public static IReadOnlyList<string> WithSkillsHeading(string heading) =>
        [.. DeveloperThenWarehouseCv.Select(line => line == SkillsHeading ? heading : line)];

    /// <summary>
    /// <see cref="DeveloperThenWarehouseCv"/> with its skills on the line of their heading, after a
    /// colon, directly below the education (#2365).
    /// </summary>
    public static IReadOnlyList<string> SkillsOnTheLineOfTheirHeading { get; } =
    [
        .. DeveloperThenWarehouseCv
            .Where(line => !SkillLines.Contains(line))
            .Select(line => line == SkillsHeading ? "Kompetenser: " + string.Join(", ", SkillLines) : line),
    ];

    /// <summary>
    /// <see cref="DeveloperThenWarehouseCv"/> without its skills section and with the education first, so
    /// that <paramref name="lastJobLines"/> stand last under the last job (#2365).
    /// </summary>
    public static IReadOnlyList<string> WithoutASkillsSection(params string[] lastJobLines) =>
    [
        "Anna Andersson",
        "anna.andersson@example.com",
        "070-123 45 67",
        "Göteborg",
        "PROFIL",
        "Systemutvecklare med erfarenhet av betalflöden och integrationer.",
        "UTBILDNING",
        "Civilingenjör, datateknik - Exempelhögskolan",
        "2013 - 2018",
        "ARBETSLIVSERFARENHET",
        "Lagerarbetare - Provlagret AB",
        "2018 - 2021",
        "Plock, pack och inleverans i ett centrallager.",
        "Systemutvecklare - Exempelbolaget AB",
        "2021 - 2026",
        "Byggde tjänster för betalflöden och ansvarade för driften.",
        .. lastJobLines,
        "SPRÅK",
        "Svenska - modersmål",
        "Engelska - flytande",
    ];

    /// <summary>
    /// A PDF the reader gets text from. Its profile is longer than a CV may hold (2,000 characters), so the import leaves
    /// it for review and does not save it as a CV. Generated once, so a test can compare what it uploaded with what comes back.
    /// </summary>
    public static byte[] ReadableButNoCompleteCv => LazyReadableButNoCompleteCv.Value;

    private static readonly Lazy<byte[]> LazyReadableButNoCompleteCv =
        new(() => HeadingsInPlace(
        [
            "Anna Andersson", "anna@example.com",
            "PROFIL", .. Enumerable.Repeat("Bygger tjänster för betalflöden och integrationer åt kunder i flera branscher.", 27),
            "ARBETSLIVSERFARENHET", "Backend-utvecklare - Exempelbolaget AB", "2020 - 2023",
            "UTBILDNING", "Civilingenjör - Exempelhögskolan", "2015 - 2020",
            "KOMPETENSER", "C#, PostgreSQL",
        ]));

    /// <summary>
    /// Every line in its slot, emitted top to bottom: the stream order is the page order.
    /// <paramref name="alsoHeading"/> is set in the headings' size as well.
    /// </summary>
    public static byte[] HeadingsInPlace(IReadOnlyList<string> lines, string? alsoHeading = null) =>
        Render(layers => layers.PrimaryLayer().Column(col =>
        {
            foreach (var line in lines)
                Slot(col, line, Headings.Contains(line) || line == alsoHeading);
        }));

    /// <summary>
    /// The same page to the eye, written with every body line first and the headings in a later
    /// layer, each at its own slot. The content stream then holds the page's body before its
    /// headings.
    /// </summary>
    public static byte[] HeadingsEmittedAfterBody(IReadOnlyList<string> lines) =>
        Render(layers =>
        {
            layers.PrimaryLayer().Column(col =>
            {
                foreach (var line in lines)
                {
                    if (Headings.Contains(line))
                        col.Item().Height(SlotHeightPoints);
                    else
                        Slot(col, line, isHeading: false);
                }
            });

            layers.Layer().Column(col =>
            {
                foreach (var line in lines)
                {
                    if (Headings.Contains(line))
                        Slot(col, line, isHeading: true);
                    else
                        col.Item().Height(SlotHeightPoints);
                }
            });
        });

    /// <summary><see cref="HeadingsInPlace"/> with <paramref name="title"/> as the document's title (#2556): text the
    /// file holds and its pages do not show.</summary>
    public static byte[] WithTitle(IReadOnlyList<string> lines, string title) =>
        Document(layers => layers.PrimaryLayer().Column(col =>
        {
            foreach (var line in lines)
                Slot(col, line, Headings.Contains(line));
        })).WithMetadata(new DocumentMetadata { Title = title }).GeneratePdf();

    /// <summary>One page that holds a picture and no text layer, as a scanner writes it.</summary>
    public static byte[] ScannedPage() =>
        Render(layers => layers.PrimaryLayer().Image(Placeholders.Image(400, 560)));

    /// <summary>
    /// <paramref name="lines"/> as <see cref="HeadingsInPlace"/> sets them, and a second page that is one picture:
    /// a typed CV with a scanned certificate last (#2556).
    /// </summary>
    public static byte[] WithAScannedLastPage(IReadOnlyList<string> lines) =>
        QuestDocument.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40f);
                page.DefaultTextStyle(t => t.FontSize(10));
                page.Content().Column(col =>
                {
                    foreach (var line in lines)
                        Slot(col, line, Headings.Contains(line));
                });
            });
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Content().Image(Placeholders.Image(400, 560)).FitUnproportionally();
            });
        }).GeneratePdf();

    private static void Slot(ColumnDescriptor col, string line, bool isHeading)
    {
        var text = col.Item().Height(SlotHeightPoints).Text(line);
        if (isHeading)
            text.FontSize(12);
    }

    private static byte[] Render(Action<LayersDescriptor> build) => Document(build).GeneratePdf();

    private static QuestDocument Document(Action<LayersDescriptor> build) =>
        QuestDocument.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(40f);
            page.DefaultTextStyle(t => t.FontSize(10));
            page.Content().Layers(build);
        }));
}
