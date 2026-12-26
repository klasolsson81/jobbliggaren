using Jobbliggaren.Application.Resumes.Abstractions;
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
/// #2556: which pages the reader got no text from, on real PDF bytes. Every text is invented, and the pictures
/// are drawn here. No scanner's or design tool's own file was read.
/// </summary>
public class PdfUnreadPagesTests
{
    static PdfUnreadPagesTests() => QuestPDF.Settings.License = LicenseType.Community;

    private static readonly string[] CvText =
    [
        "Anna Andersson", "anna.andersson@example.com", "Göteborg", "PROFIL",
        "Systemutvecklare med erfarenhet av betalflöden och integrationer.", "ARBETSLIVSERFARENHET",
        "Systemutvecklare - Exempelbolaget AB", "2021 - 2026",
        "Byggde tjänster för betalflöden och ansvarade för driften.", "Lagerarbetare - Provlagret AB",
        "2018 - 2021", "Plock, pack och inleverans i ett centrallager.",
    ];

    private static readonly byte[] Scan = Picture(Colors.Grey.Lighten3);
    private static readonly byte[] OtherScan = Picture(Colors.Grey.Lighten2);

    private static byte[] Picture(Color color) =>
        QuestDocument.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.PageColor(color);
                page.Content().Padding(40).Text("Betyg");
            }))
            .GenerateImages(new ImageGenerationSettings { RasterDpi = 36, ImageFormat = ImageFormat.Png })
            .Single();

    private static byte[] Pdf(params Action<IContainer>[] pages) =>
        QuestDocument.Create(document =>
        {
            foreach (var content in pages)
            {
                document.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Content().Element(content);
                });
            }
        }).GeneratePdf();

    private static CvExtractionResult Extract(params Action<IContainer>[] pages) =>
        PdfPigOpenXmlCvTextExtractor.Extract(Pdf(pages), CvFileKind.Pdf, CancellationToken.None);

    private static IReadOnlyList<int> UnreadPages(params Action<IContainer>[] pages)
    {
        using var pdf = PdfDocument.Open(Pdf(pages));
        pdf.NumberOfPages.ShouldBe(pages.Length, "each part of the fixture is one page");
        return PdfUnreadPages.Of(
            [.. pdf.GetPages().Select(page => PdfUnreadPages.Measure(page, ContentOrderTextExtractor.GetText(page)))]);
    }

    private static void Text(IContainer page, params string[] lines) =>
        page.Padding(40).Column(column =>
        {
            foreach (var line in lines)
                column.Item().Text(line).FontSize(11);
        });

    private static void Cv(IContainer page) => Text(page, CvText);

    private static Action<IContainer> Full(byte[] picture) => page => page.Image(picture).FitUnproportionally();

    private static Action<IContainer> Over(byte[] picture, params string[] lines) => page => page.Layers(layers =>
    {
        layers.Layer().Image(picture).FitUnproportionally();
        layers.PrimaryLayer().Extend().Element(text => Text(text, lines));
    });

    private static Action<IContainer> Shapes(int count) => page => page.Svg(
        "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 500 700'>"
        + string.Concat(Enumerable.Range(0, count).Select(index =>
            $"<path d='M{10 + index % 60 * 8} {20 + index / 60 * 14} q 3 -8 5 0 q -2 6 -5 0 z' fill='black'/>"))
        + "</svg>");

    [Fact]
    public void AScannedCertificateAfterATypedCv_IsUnread() => UnreadPages(Cv, Full(Scan)).ShouldBe([2]);

    [Fact]
    public void AScannedPage_IsUnread_WhenOnlyAStampOrAPageNumberIsText() =>
        UnreadPages(
                Over(Scan, "1"),
                Over(OtherScan, "Skannad med Exempelskannern 2026-12-01 kl 14:32", "Exempelvägen 1, Göteborg, sida 2 av 3"),
                Cv)
            .ShouldBe([1, 2]);

    [Fact]
    public void AScanUnderATypedHeading_IsUnread() =>
        UnreadPages(Cv, page => page.Padding(40).Column(column =>
        {
            column.Item().Text("Betyg");
            column.Item().Height(650).Image(Scan).FitUnproportionally();
        })).ShouldBe([2]);

    [Fact]
    public void AScanInStrips_IsUnread() =>
        UnreadPages(page => page.Column(column =>
        {
            for (var strip = 0; strip < 12; strip++)
                column.Item().Height(68).Image(Scan).FitUnproportionally();
        })).ShouldBe([1]);

    [Fact]
    public void TextTurnedIntoShapes_IsUnread() => UnreadPages(Cv, Shapes(900)).ShouldBe([2]);

    [Fact]
    public void ACvWithAPhotoAndABlankLastPage_IsRead() =>
        UnreadPages(
                page => page.Row(row =>
                {
                    row.RelativeItem().Element(Cv);
                    row.ConstantItem(110).PaddingTop(40).Height(130).Image(Scan).FitUnproportionally();
                }),
                page => page.Extend(),
                page => page.Padding(40).LineHorizontal(1))
            .ShouldBeEmpty();

    // A scan with a text layer and a CV on a picture background look the same.
    [Fact]
    public void TextOnAPicture_IsRead() => UnreadPages(Over(Scan, CvText)).ShouldBeEmpty();

    [Fact]
    public void TheSameBackgroundUnderALastLine_IsRead_AndAnotherPictureIsNot()
    {
        UnreadPages(Over(Scan, CvText), Over(Scan, "Referenser lämnas på begäran.")).ShouldBeEmpty();
        UnreadPages(Over(Scan, CvText), Over(OtherScan, "Referenser lämnas på begäran.")).ShouldBe([2]);
    }

    [Fact]
    public void Extract_AFileWithAnUnreadPage_KeepsTheTextItReadAndNamesThePage()
    {
        var whole = Extract(Cv);
        var partly = Extract(Cv, Full(Scan));

        whole.Unread.Any.ShouldBeFalse();
        partly.Status.ShouldBe(CvExtractionStatus.Extracted);
        partly.RawText.ShouldBe(whole.RawText);
        partly.Unread.Pages.ShouldBe([2]);
        partly.Unread.HasOtherPart.ShouldBeFalse();
    }

    // The stamp is not the CV's text, and it is still scanned for a personnummer.
    [Fact]
    public void Extract_AScanWithNothingButAStamp_IsAScan()
    {
        var result = Extract(Over(Scan, "Skannad 811218-9876"), page => page.Extend(), Full(OtherScan));

        result.Status.ShouldBe(CvExtractionStatus.NoTextLayer);
        result.RawText.ShouldBeEmpty();
        result.ScanText.ShouldContain("811218-9876");
        result.Unread.Any.ShouldBeFalse("a scan is told as a scan, as before");
    }

    [Theory]
    [InlineData(0.49, 0, 0, false)]
    [InlineData(0.5, 199, 0, true)]
    [InlineData(0.5, 200, 0, false)]
    [InlineData(0, 0, 199, false)]
    [InlineData(0, 0, 200, true)]
    [InlineData(0, 1, 200, false)]
    public void TheLimits(double cover, int characters, int drawings, bool unread) =>
        PdfUnreadPages.Of([new PdfUnreadPages.PageParts(1, characters, cover, null, drawings)]).Count.ShouldBe(unread ? 1 : 0);
}
