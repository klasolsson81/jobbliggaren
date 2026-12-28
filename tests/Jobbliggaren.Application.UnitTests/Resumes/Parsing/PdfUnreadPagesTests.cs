using System.Collections;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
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
            [.. pdf.GetPages().Select(page =>
                PdfUnreadPages.Measure(page, ContentOrderTextExtractor.GetText(page), pdf.Structure.TokenScanner))]);
    }

    // Pages written as they stand: what a page shows below the given text, with the pictures it names. A picture
    // without a width is one the library cannot give.
    private const string BrokenPicture = "/Height 1/BitsPerComponent 8/ColorSpace/DeviceGray";
    private const string OnePixel = "/Width 1" + BrokenPicture;

    private static IReadOnlyList<int> UnreadInFile(string[] pictures, params (int Characters, string Shown)[] pages) =>
        UnreadInFile(pictures, stamp: null, pages);

    private static IReadOnlyList<int> UnreadInFile(
        string[] pictures, int? stamp, params (int Characters, string Shown)[] pages) =>
        Unread(File(pictures, stamp, pages), pages.Sum(page => page.Characters));

    private static IReadOnlyList<int> Unread(string file, int characters)
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            Encoding.Latin1.GetBytes(file), CvFileKind.Pdf, CancellationToken.None);
        read.Status.ShouldBe(CvExtractionStatus.Extracted);
        read.RawText.Count(character => !char.IsWhiteSpace(character)).ShouldBe(characters);
        return read.Unread.Pages;
    }

    // The picture numbered by the stamp lies over the last page as a note does.
    private static string File(string[] pictures, int? stamp, (int Characters, string Shown)[] pages)
    {
        var first = 4 + pages.Length * 2;
        var names = string.Concat(pictures.Select((_, index) => $"/P{index} {first + index} 0 R"));
        var objects = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            $"<</Type/Pages/Count {pages.Length}/Kids[{string.Join(' ', pages.Select((_, index) => $"{4 + index * 2} 0 R"))}]>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
        };
        foreach (var (characters, shown) in pages)
        {
            var lines = Enumerable.Range(0, characters).Chunk(50)
                .Select((line, index) => $"BT /F1 11 Tf 40 {780 - index * 14} Td ({new string('a', line.Length)}) Tj ET");
            var content = string.Join('\n', lines) + "\n" + shown;
            objects.Add("<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents " + (objects.Count + 2) + " 0 R"
                + $"/Resources<</Font<</F1 3 0 R>>/XObject<<{names}>>>>"
                + (stamp is null || objects.Count + 2 < first - 1 ? ">>" : "/Annots[<</Type/Annot/Subtype/Stamp/F 4"
                    + $"/Rect[0 0 595 842]/AP<</N {first + pictures.Length} 0 R>>>>]>>"));
            objects.Add($"<</Length {content.Length}>>\nstream\n{content}\nendstream");
        }

        objects.AddRange(pictures.Select((entries, index) =>
            $"<</Type/XObject/Subtype/Image/Length 4{entries}>>\nstream\n{index:D4}\nendstream"));
        if (stamp is not null)
            objects.Add("<</Type/XObject/Subtype/Form/BBox[0 0 595 842]/Length 35"
                + $"/Resources<</XObject<<{names}>>>>>>\nstream\n{$"q 595 0 0 842 0 0 cm /P{stamp} Do Q",-35}\nendstream");
        return "%PDF-1.7\n"
            + string.Concat(objects.Select((body, index) => $"{index + 1} 0 obj\n{body}\nendobj\n"))
            + $"trailer\n<</Size {objects.Count + 1}/Root 1 0 R>>\n%%EOF\n";
    }

    private static string Draw(int picture, int left, int bottom, int width, int height) =>
        $"q {width} 0 0 {height} {left} {bottom} cm /P{picture} Do Q\n";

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
        result.AuxiliaryText.ShouldContain("811218-9876");
        result.NumbersBesideText.ShouldBeEmpty();
        CvPersonnummerScan.Find(result, CvFileKind.Pdf).AnyOutsideText.ShouldBeFalse("it stands on the page");
        result.Unread.Any.ShouldBeFalse("a scan is told as a scan, as before");
    }

    // A certificate set at the width of the text covers about a third of the page.
    [Theory]
    [InlineData("")]
    [InlineData("Betyg")]
    public void ALandscapeCertificateAloneOnAPage_IsUnread(string heading) =>
        UnreadPages(Cv, page => page.PaddingHorizontal(57).PaddingTop(57).Column(column =>
        {
            column.Item().Text(heading);
            column.Item().Height(340).Image(Scan).FitUnproportionally();
        })).ShouldBe([2]);

    // Only the picture that also stands under a page with text is a part of the design.
    [Fact]
    public void AScanOnTheCvsOwnBackground_IsUnread() =>
        UnreadPages(Over(Scan, CvText), page => page.Layers(layers =>
        {
            layers.Layer().Image(Scan).FitUnproportionally();
            layers.PrimaryLayer().Extend().Padding(60).Image(OtherScan).FitUnproportionally();
        })).ShouldBe([2]);

    [Fact]
    public void ScansUnderTheCvsOwnBanner_AreUnread_AndTheBannerAloneIsNot()
    {
        UnreadPages(UnderBanner(Cv), UnderBanner(page => page.Text("Betyg"))).ShouldBeEmpty();
        UnreadPages(UnderBanner(Cv), UnderBanner(page => page.Column(column =>
        {
            for (var strip = 0; strip < 8; strip++)
                column.Item().Height(60).Image(OtherScan).FitUnproportionally();
        }))).ShouldBe([2]);

        static Action<IContainer> UnderBanner(Action<IContainer> content) => page => page.Column(column =>
        {
            column.Item().Height(200).Image(Scan).FitUnproportionally();
            column.Item().Element(content);
        });
    }

    [Fact]
    public void ThePatternOfAPageWithText_IsNoUnreadPage_AndOtherShapesAre()
    {
        Action<IContainer> patterned = page => page.Layers(layers =>
        {
            layers.Layer().Element(Shapes(240));
            layers.PrimaryLayer().Element(Cv);
        });

        UnreadPages(patterned, Shapes(240)).ShouldBeEmpty();
        UnreadPages(patterned, Shapes(900)).ShouldBe([2]);
    }

    [Theory]
    [InlineData(0.21, 0, 0, false)]
    [InlineData(0.23, 39, 0, true)]
    [InlineData(0.49, 40, 0, false)]
    [InlineData(0.51, 40, 0, true)]
    [InlineData(0.51, 199, 0, true)]
    [InlineData(1, 200, 0, false)]
    [InlineData(0, 0, 199, false)]
    [InlineData(0, 0, 200, true)]
    [InlineData(0, 1, 200, false)]
    public void TheLimits(double cover, int characters, int drawings, bool unread)
    {
        var cells = new BitArray(5040);
        for (var cell = 0; cell < cover * cells.Length; cell++)
            cells[cell] = true;

        PdfUnreadPages.Of([new PdfUnreadPages.PageParts(1, characters, [new PdfUnreadPages.PagePicture(null, cells)], drawings)])
            .Count.ShouldBe(unread ? 1 : 0);
    }

    // The text of the other pages is still read.
    [Theory]
    [InlineData(1, true)]
    [InlineData(199, true)]
    [InlineData(200, false)]
    public void APageWhosePicturesCannotBeMeasured_IsUnreadWithLittleText(int characters, bool unread) =>
        UnreadInFile([BrokenPicture], (300, ""), (characters, Draw(0, 500, 60, 50, 50)))
            .Count.ShouldBe(unread ? 1 : 0);

    // Both pages name every picture of the file, and only those they draw count.
    [Fact]
    public void ABrokenPictureOfTheDesign_IsNoUnreadPage_AndAnotherBesideItIs()
    {
        var logo = Draw(0, 500, 60, 50, 50);
        var other = Draw(1, 400, 60, 50, 50);

        UnreadInFile([BrokenPicture, OnePixel], (300, logo), (60, logo)).ShouldBeEmpty();
        UnreadInFile([BrokenPicture, OnePixel], (300, logo), (60, logo + other)).ShouldBe([2]);
        UnreadInFile([BrokenPicture, BrokenPicture], (300, logo), (60, other)).ShouldBe([2]);
    }

    // The logo of page 1 is excused on page 2 too, but not a scan that lies there as a stamp.
    [Fact]
    public void AScanInAStamp_BesideALogoThatCannotBeMeasured_IsUnread()
    {
        var logo = Draw(0, 500, 60, 50, 50);

        UnreadInFile([BrokenPicture, OnePixel], stamp: null, (300, logo), (60, logo)).ShouldBeEmpty();
        UnreadInFile([BrokenPicture, OnePixel], stamp: 1, (300, logo), (60, logo)).ShouldBe([2]);
    }

    // Real files write the resources in their own object, and some leave them to the page tree, where they are not
    // looked up. The picture cannot be measured and stands on both pages.
    [Theory]
    [InlineData("on the page", false)]
    [InlineData("in an object", false)]
    [InlineData("pictures in an object", false)]
    [InlineData("on the page tree", true)]
    public void ABrokenLogo_IsExcused_WhereTheResourcesOfThePageAreFound(string place, bool unread)
    {
        const string pictures = "<</P0 8 0 R>>";
        const string resources = "/Resources<</Font<</F1 3 0 R>>/XObject" + pictures + ">>";
        var logo = Draw(0, 500, 60, 50, 50);
        var file = File([BrokenPicture], stamp: null, [(300, logo), (60, logo)]);
        file.Split(resources).Length.ShouldBe(3, "both pages have their own resources");

        Unread(place switch
        {
            "in an object" => file.Replace(resources, "/Resources 9 0 R").Replace(
                "trailer", "9 0 obj\n" + resources["/Resources".Length..] + "\nendobj\ntrailer"),
            "pictures in an object" => file.Replace("/XObject" + pictures, "/XObject 9 0 R").Replace(
                "trailer", "9 0 obj\n" + pictures + "\nendobj\ntrailer"),
            "on the page tree" => file.Replace(resources, "").Replace("/Type/Pages", "/Type/Pages" + resources),
            _ => file,
        }, 360).ShouldBe(unread ? [2] : []);
    }

    // The logo stands on page 1 too. A picture in the page's own content has no reference to compare.
    [Fact]
    public void APictureInThePagesContent_BesideALogoThatCannotBeMeasured_IsUnread()
    {
        const string inline = "q 595 0 0 842 0 0 cm BI /W 1 /H 1 /BPC 8 /CS /G ID 0 EI Q\n";
        var logo = Draw(0, 500, 60, 50, 50);

        UnreadInFile([BrokenPicture], (300, logo), (60, logo + inline)).ShouldBe([2]);
    }

    // Page 1 has text enough. What else stands on it does not decide whether page 2 shows the same logo.
    [Fact]
    public void ALogoThatCannotBeMeasured_IsExcused_WhenThePageWithTextAlsoHoldsAnIcon()
    {
        const string icon = "q 10 0 0 10 40 40 cm BI /W 1 /H 1 /BPC 8 /CS /G ID 0 EI Q\n";
        var logo = Draw(0, 500, 60, 50, 50);

        UnreadInFile([BrokenPicture], (300, logo + icon), (60, logo)).ShouldBeEmpty();
    }

    // The same pages stand in the version before the last one too.
    [Fact]
    public void ALogoThatCannotBeMeasured_IsExcused_InAnEarlierVersionAsWell()
    {
        var logo = Draw(0, 500, 60, 50, 50);
        var file = File([BrokenPicture], stamp: null, [(300, logo), (60, logo)])
            + "9 0 obj\n(a)\nendobj\ntrailer\n<</Size 10/Root 1 0 R>>\n%%EOF\n";

        var read = PdfPigOpenXmlCvTextExtractor.Extract(Encoding.Latin1.GetBytes(file), CvFileKind.Pdf, CancellationToken.None);

        PdfEarlierVersions.Find(Encoding.Latin1.GetBytes(file)).Ends.Count.ShouldBe(1);
        read.Unread.Any.ShouldBeFalse();
    }

    [Fact]
    public void ALogoThatCannotBeMeasured_IsExcused_WhenThePageWithTextAlsoHoldsAStamp()
    {
        var logo = Draw(0, 500, 60, 50, 50);

        UnreadInFile([BrokenPicture, OnePixel], stamp: 1, (60, logo), (300, logo)).ShouldBeEmpty();
    }

    // A drawing without resources of its own shows what the page has under the name, so the same drawing on both pages
    // does not tell that they show the same.
    [Theory]
    [InlineData("", true)]
    [InlineData("/Resources<</XObject<</P0 8 0 R>>>>", false)]
    public void ADrawingBothPagesHave_IsNoExcuse_WhenItShowsWhatThePageHasUnderTheName(string resources, bool unread)
    {
        const string names = "/P0 8 0 R/P1 9 0 R>>";
        var file = File([BrokenPicture, BrokenPicture], stamp: null, [(300, "/F Do"), (60, "/F Do")]);
        var last = file.LastIndexOf(names, StringComparison.Ordinal);
        file = file[..last].Replace(names, "/P0 8 0 R/F 10 0 R>>")
            + "/P0 9 0 R/F 10 0 R>>" + file[(last + names.Length)..].Replace(
                "trailer",
                $"10 0 obj\n<</Type/XObject/Subtype/Form/BBox[0 0 595 842]{resources}/Length 25>>\nstream\nq 595 0 0 842 0 0 cm /P0 Do\nendstream\nendobj\ntrailer");

        Unread(file, 360).ShouldBe(unread ? [2] : []);
    }

    // Three pictures of 9 MB in a file of 9 MB: each begins inside the one before and ends where that one ends. Past
    // 20 MB no more are compared, so the third is not known from page 1.
    [Theory]
    [InlineData(3_000_000, false)]
    [InlineData(9_000_000, true)]
    public void PicturesOfMoreThan20Megabytes_AreNotAllCompared(int bytes, bool unread)
    {
        var background = Draw(0, 0, 0, 595, 842) + Draw(1, 0, 0, 595, 841) + Draw(2, 0, 0, 595, 840);
        var file = File([OnePixel, OnePixel, OnePixel], stamp: null, [(300, background), (60, background)]);
        var data = new string('0', bytes);
        for (var number = 10; number >= 8; number--)
            data = (number == 8 ? "" : "\n") + $"{number} 0 obj\n<</Type/XObject/Subtype/Image{OnePixel}/Length {data.Length}>>\nstream\n{data}";

        Unread(file[..file.IndexOf("8 0 obj", StringComparison.Ordinal)] + data + "\nendstream\nendobj\ntrailer\n<</Size 11/Root 1 0 R>>\n%%EOF\n", 360)
            .ShouldBe(unread ? [2] : []);
    }

    // 140 squares of the same picture, and the same page cut into as many different ones.
    [Fact]
    public void ABackgroundOfTiles_IsNoUnreadPage_AndScansInManyPiecesAre()
    {
        string Squares(Func<int, int> picture) => string.Concat(Enumerable.Range(0, 140).Select(index =>
            Draw(picture(index), index % 10 * 60, index / 10 * 61, 60, 61)));

        UnreadInFile([OnePixel], (300, Squares(_ => 0)), (120, Squares(_ => 0))).ShouldBeEmpty();
        UnreadInFile([.. Enumerable.Repeat(OnePixel, 140)], (300, ""), (120, Squares(index => index))).ShouldBe([2]);
    }

    // A frame that only cuts what is shown is no drawn shape.
    [Fact]
    public void ClipPaths_AreNoShapes()
    {
        string Frames(string paint) => string.Concat(Enumerable.Range(0, 240).Select(index =>
            $"q {index % 60 * 9} {index / 60 * 20} 5 5 re {paint} Q\n"));

        UnreadInFile([], (300, ""), (0, Frames("W n"))).ShouldBeEmpty();
        UnreadInFile([], (300, ""), (0, Frames("f"))).ShouldBe([2]);
        UnreadInFile([], (300, ""), (0, Frames("W f"))).ShouldBe([2]);
    }

    // 3.5 x 4.5 cm, 5 x 2 cm and 3 x 3 cm.
    [Theory]
    [InlineData(99, 128)]
    [InlineData(142, 57)]
    [InlineData(85, 85)]
    public void ALastPageWithOneLineAndASmallPicture_IsRead(int width, int height) =>
        UnreadInFile([OnePixel], (300, ""), (27, Draw(0, 40, 400, width, height))).ShouldBeEmpty();
}
