using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Shouldly;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using QuestDocument = QuestPDF.Fluent.Document;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2365, from PDF bytes (QuestPDF): a page whose content stream holds its lines in another order
/// than the page shows them is read top to bottom where it admits one reading, and is returned as
/// it was before wherever it does not. Each test asserts its own premise against the stream's order
/// or the geometry. "Before" is <see cref="StreamOrder"/>: <c>GetText</c> per page, joined by
/// <see cref="PdfLineJoiner"/> over the stream's own lines.
/// </summary>
[Xunit.Collection("QuestPdfRendering")]
public class PdfReadingOrderFromPdfBytesTests
{
    private const float SlotPoints = 15f;

    private const string LowerCaseParagraph =
        "Reliable and detail oriented tester who cut the time from a reported defect to a verified fix by "
        + "introducing a shared triage routine with the developers and the support team in both of the offices";

    private static readonly HashSet<string> Headings = ["PROFIL", "ARBETSLIVSERFARENHET", "KOMPETENSER"];

    private static readonly string[] Cv =
    [
        "Anna Andersson",
        "PROFIL",
        "Systemutvecklare med erfarenhet av betalflöden och integrationer.",
        "ARBETSLIVSERFARENHET",
        "Systemutvecklare - Exempelbolaget AB",
        "2021 - 2026",
        "Byggde tjänster för betalflöden och ansvarade för driften.",
        "KOMPETENSER",
        "C#",
        "PostgreSQL",
        "TypeScript",
    ];

    private readonly PdfPigOpenXmlCvTextExtractor _extractor = new();

    public PdfReadingOrderFromPdfBytesTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    // ── authoring ───────────────────────────────────────────────────────────────────────────

    private static byte[] Document(params Action<PageDescriptor>[] pages) =>
        QuestDocument.Create(container =>
        {
            foreach (var build in pages)
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(40);
                    page.DefaultTextStyle(t => t.FontSize(10));
                    build(page);
                });
            }
        }).GeneratePdf();

    // Every line in a slot of its own, emitted top to bottom.
    private static void InPlace(ColumnDescriptor col, IEnumerable<string> lines)
    {
        foreach (var line in lines)
            col.Item().Height(SlotPoints).Text(line);
    }

    // The same slots, with the body lines emitted first and the headings in a later layer.
    private static Action<PageDescriptor> HeadingsLast(IReadOnlyList<string> lines, Action<LayersDescriptor>? more = null) =>
        page => page.Content().Layers(layers =>
        {
            layers.PrimaryLayer().Column(col =>
            {
                foreach (var line in lines)
                {
                    var slot = col.Item().Height(SlotPoints);
                    if (!Headings.Contains(line))
                        slot.Text(line);
                }
            });

            layers.Layer().Column(col =>
            {
                foreach (var line in lines)
                {
                    var slot = col.Item().Height(SlotPoints);
                    if (Headings.Contains(line))
                        slot.Text(line);
                }
            });

            more?.Invoke(layers);
        });

    // ── reading ─────────────────────────────────────────────────────────────────────────────

    private CvExtractionResult Extract(byte[] pdf) =>
        _extractor.Extract(pdf, CvFileKind.Pdf, TestContext.Current.CancellationToken);

    // The extraction before #2365: every page in the content stream's order, its wraps joined over
    // the stream's own lines when every page is measured.
    private static (string Text, CvTextProvenance Provenance) StreamOrder(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        var builder = new StringBuilder();
        var lines = new List<PdfPageLines.PhysicalLine>();
        var measured = true;
        foreach (var page in document.GetPages())
        {
            var text = ContentOrderTextExtractor.GetText(page);
            if (text.Length == 0)
                continue;

            builder.Append(text).Append('\n');
            if (PdfPageLines.Read(page, text) is { } pageLines)
                lines.AddRange(pageLines);
            else
                measured = false;
        }

        var unjoined = Normalised(builder.ToString());
        return measured && PdfLineJoiner.Join(unjoined, lines) is { } joined
            ? (joined.Text, joined.Provenance)
            : (unjoined, CvTextProvenance.None);
    }

    // GetText per page, pages joined by a line end, normalised: no wrap joined.
    private static string Unjoined(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        var builder = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            var text = ContentOrderTextExtractor.GetText(page);
            if (text.Length > 0)
                builder.Append(text).Append('\n');
        }

        return Normalised(builder.ToString());
    }

    private static string Normalised(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();

    private static List<PdfPageLines.PhysicalLine> Geometry(byte[] pdf, int pageNumber = 1)
    {
        using var document = PdfDocument.Open(pdf);
        var page = document.GetPage(pageNumber);
        return [.. PdfPageLines.Read(page, ContentOrderTextExtractor.GetText(page)).ShouldNotBeNull()];
    }

    private static bool RunsTopToBottom(List<PdfPageLines.PhysicalLine> lines) =>
        Enumerable.Range(1, lines.Count - 1).All(i => lines[i].Band!.Value.Top < lines[i - 1].Band!.Value.Top);

    private static void ShouldBeAsBefore(CvExtractionResult result, byte[] pdf)
    {
        var (text, provenance) = StreamOrder(pdf);
        result.RawText.ShouldBe(text);
        result.RevisionText.ShouldBeEmpty();
        result.Provenance.LineCount.ShouldBe(provenance.LineCount);
        for (var i = 0; i < provenance.LineCount; i++)
            result.Provenance[i].ShouldBe(provenance[i]);
    }

    private static int PersonnummerCount(CvExtractionResult result) =>
        PersonnummerScanner.Scan(PersonnummerTextNormalizer.Normalize(
            result.ScanText, PersonnummerGapProfile.ExtractedDocumentText)).Count;

    // ── the rule ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void HeadingsEmittedAfterTheBody_AreReadAboveTheLinesTheyHead()
    {
        var pdf = Document(HeadingsLast(Cv));
        var stream = StreamOrder(pdf).Text.Split('\n');
        Array.IndexOf(stream, "KOMPETENSER").ShouldBeGreaterThan(Array.IndexOf(stream, "PostgreSQL"));

        var result = Extract(pdf);

        result.RawText.ShouldBe(string.Join('\n', Cv));
        result.RevisionText.ShouldBeEmpty();
        result.Provenance.LineCount.ShouldBe(Cv.Length);

        var content = new HeadingDrivenResumeSegmenter(CvParsingLexiconLoader.Load(), CvParsingLexiconFixture.Places())
            .Segment(result.RawText, result.Provenance).Content;
        content.Skills.ShouldBe(["C#", "PostgreSQL", "TypeScript"]);
        content.Experience.Count.ShouldBe(1);
        content.Profile.ShouldBe("Systemutvecklare med erfarenhet av betalflöden och integrationer.");
    }

    [Fact]
    public void APageEmittedInPlace_IsReturnedAsItWasBefore()
    {
        var pdf = Document(page => page.Content().Column(col => InPlace(col, Cv)));
        RunsTopToBottom(Geometry(pdf)).ShouldBeTrue();

        var result = Extract(pdf);

        ShouldBeAsBefore(result, pdf);
        result.RawText.ShouldBe(string.Join('\n', Cv));
    }

    [Fact]
    public void TwoColumnsThatShareTheirBaselines_KeepTheStreamsOrder()
    {
        string[] sidebar = ["Anna Andersson", "KOMPETENSER", "C#", "PostgreSQL"];
        string[] main = ["PROFIL", "Systemutvecklare med erfarenhet av betalflöden.", "ARBETSLIVSERFARENHET", "Systemutvecklare - Exempelbolaget AB"];
        var pdf = Document(page => page.Content().Row(row =>
        {
            row.ConstantItem(150).Column(col => InPlace(col, sidebar));
            row.RelativeItem().Column(col => InPlace(col, main));
        }));
        RunsTopToBottom(Geometry(pdf)).ShouldBeFalse();

        var result = Extract(pdf);

        ShouldBeAsBefore(result, pdf);
        result.RawText.ShouldBe(string.Join('\n', [.. sidebar, .. main]));
    }

    [Fact]
    public void StaggeredColumnsThatShareNoBand_KeepTheStreamsOrder()
    {
        string[] sidebar = ["Anna Andersson", "KOMPETENSER", "C#"];
        string[] main = ["PROFIL", "Systemutvecklare med erfarenhet av betalflöden.", "ARBETSLIVSERFARENHET"];
        var pdf = Document(page => page.Content().Row(row =>
        {
            row.ConstantItem(150).PaddingTop(20).Column(col =>
            {
                foreach (var line in sidebar)
                    col.Item().Height(40).Text(line);
            });
            row.RelativeItem().Column(col =>
            {
                foreach (var line in main)
                    col.Item().Height(40).Text(line);
            });
        }));

        // The premise: the stream does not run top to bottom, and no two lines are within GetText's
        // line-break distance of each other. Only standing apart keeps these columns unread.
        var geometry = Geometry(pdf);
        RunsTopToBottom(geometry).ShouldBeFalse();
        var tops = geometry.Select(l => l.Band!.Value.Top).OrderDescending().ToList();
        Enumerable.Range(1, tops.Count - 1).ShouldAllBe(i => tops[i - 1] - tops[i] > 10 * 0.9);

        var result = Extract(pdf);

        ShouldBeAsBefore(result, pdf);
        result.RawText.ShouldBe(string.Join('\n', [.. sidebar, .. main]));
    }

    [Fact]
    public void ALinePrintedOverAnother_KeepsTheStreamsOrder()
    {
        // A third layer puts a line 4 pt below the third slot's line: two lines on one band.
        var pdf = Document(HeadingsLast(Cv, layers => layers.Layer().Column(col =>
        {
            col.Item().Height((SlotPoints * 2) + 4);
            col.Item().Text("UTKAST");
        })));
        RunsTopToBottom(Geometry(pdf)).ShouldBeFalse();

        ShouldBeAsBefore(Extract(pdf), pdf);
    }

    [Fact]
    public void ARotatedRun_KeepsTheStreamsOrder()
    {
        var pdf = Document(HeadingsLast(Cv, layers => layers.Layer().Column(col =>
        {
            col.Item().Height(SlotPoints * 14);
            col.Item().Width(80).Height(80).RotateLayoutCounterclockwise().Text("roterad");
        })));
        using (var document = PdfDocument.Open(pdf))
            PdfReadingOrder.IsUpright(document.GetPage(1)).ShouldBeFalse();

        ShouldBeAsBefore(Extract(pdf), pdf);
    }

    [Fact]
    public void OnlyThePageThatAdmitsOneReading_IsReadTopToBottom_AndThePagesKeepTheirOrder()
    {
        string[] second = ["Sida två börjar här", "och har en andra rad"];
        var pdf = Document(HeadingsLast(Cv), page => page.Content().Column(col => InPlace(col, second)));
        RunsTopToBottom(Geometry(pdf, pageNumber: 1)).ShouldBeFalse();
        RunsTopToBottom(Geometry(pdf, pageNumber: 2)).ShouldBeTrue();

        var result = Extract(pdf);

        result.RawText.ShouldBe(string.Join('\n', [.. Cv, .. second]));
        result.RevisionText.ShouldBeEmpty();

        var reversed = Extract(Document(page => page.Content().Column(col => InPlace(col, second)), HeadingsLast(Cv)));
        reversed.RawText.ShouldBe(string.Join('\n', [.. second, .. Cv]));
    }

    [Fact]
    public void AWrappedLineOnAPageReadTopToBottom_IsJoinedAcrossItsWrap()
    {
        var pdf = Document(page => page.Content().Layers(layers =>
        {
            layers.PrimaryLayer().Column(col =>
            {
                col.Item().Height(20);
                col.Item().Text(LowerCaseParagraph);
            });
            layers.Layer().Column(col => col.Item().Height(20).Text("PROFIL"));
        }));
        var stream = StreamOrder(pdf).Text;
        stream.ShouldBe(LowerCaseParagraph + "\nPROFIL");
        Geometry(pdf).Count.ShouldBeGreaterThan(2);

        var result = Extract(pdf);

        result.RawText.ShouldBe("PROFIL\n" + LowerCaseParagraph);
        result.Provenance[1].Joined.ShouldBeTrue();
        result.RevisionText.ShouldBeEmpty();
    }

    [Fact]
    public void ADocumentPastTheCharacterCap_EndsInTheStreamsOrder_AtTheCap()
    {
        // One page read top to bottom, then 31 one-page columns of about 36 000 characters each:
        // the cap of 1 000 000 falls inside the document, well before the page cap of 50.
        var filler = string.Join(' ', Enumerable.Repeat("abcdefghi", 24));
        var fillerPage = Enumerable.Repeat(filler, 150).ToList();
        Action<PageDescriptor> tiny = page =>
        {
            page.DefaultTextStyle(t => t.FontSize(4));
            page.Content().Column(col =>
            {
                foreach (var line in fillerPage)
                    col.Item().Text(line);
            });
        };
        var pdf = Document([HeadingsLast(Cv), .. Enumerable.Repeat(tiny, 31)]);
        using (var document = PdfDocument.Open(pdf))
            document.NumberOfPages.ShouldBe(32);

        var before = Unjoined(pdf);
        before.Length.ShouldBeGreaterThan(1_000_000);

        var result = Extract(pdf);

        // The first page is read top to bottom. Every later page, and the page the cap cuts, stands
        // as GetText gave it, unjoined: a document cut at the cap is not measured whole.
        result.RawText.ShouldStartWith(string.Join('\n', Cv) + "\n" + filler);
        result.RawText.Length.ShouldBeLessThanOrEqualTo(1_000_000);
        result.RawText.Length.ShouldBeGreaterThan(990_000);
        result.RawText[Cv.Sum(l => l.Length + 1)..].ShouldBe(before[Cv.Sum(l => l.Length + 1)..result.RawText.Length]);
        result.Provenance.LineCount.ShouldBe(0);
    }

    // ── the personnummer scan ───────────────────────────────────────────────────────────────

    [Fact]
    public void APageReadTopToBottom_GivesTheScanTheSameNumbers_AsThePageEmittedInPlace()
    {
        // 811218-9876 is Skatteverket's published example number.
        string[] lines = [.. Cv, "Personnummer 811218-9876"];

        var moved = Extract(Document(HeadingsLast(lines)));
        var inPlace = Extract(Document(page => page.Content().Column(col => InPlace(col, lines))));

        moved.RawText.ShouldBe(inPlace.RawText);
        moved.RevisionText.ShouldBeEmpty();
        PersonnummerCount(moved).ShouldBe(1);
        PersonnummerCount(inPlace).ShouldBe(1);
    }

    [Fact]
    public void ALineOnlyTheStreamsOrderJoins_StaysInWhatTheScanReads()
    {
        // In the stream the continuation follows the long line, and the joiner reads the pair as a
        // wrap. On the page a heading stands between them, so the text reads them as two lines.
        const string longLine = "Byggde och förvaltade tjänster för betalflöden åt tre kunder under fem år";
        const string continuation = "och ansvarade för driften";
        var pdf = Document(page => page.Content().Layers(layers =>
        {
            layers.PrimaryLayer().Column(col =>
            {
                col.Item().Height(SlotPoints).Text(longLine);
                col.Item().Height(SlotPoints);
                col.Item().Height(SlotPoints).Text(continuation);
            });
            layers.Layer().Column(col =>
            {
                col.Item().Height(SlotPoints);
                col.Item().Height(SlotPoints).Text("KOMPETENSER");
            });
        }));
        var before = StreamOrder(pdf).Text;
        before.ShouldBe($"{longLine} {continuation}\nKOMPETENSER");

        var result = Extract(pdf);

        result.RawText.ShouldBe($"{longLine}\nKOMPETENSER\n{continuation}");
        result.RevisionText.ShouldBe($"{longLine} {continuation}");
        before.Split('\n').ShouldBeSubsetOf(result.ScanText.Split('\n'));
    }
}
