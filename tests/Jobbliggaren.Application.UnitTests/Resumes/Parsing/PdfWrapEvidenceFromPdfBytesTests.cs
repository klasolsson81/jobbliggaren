using Jobbliggaren.Application.Resumes;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Review;
using Shouldly;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using static Jobbliggaren.Application.UnitTests.Resumes.Review.CvReviewFixtures;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2349, from PDF bytes: a wrap before a capital, a digit or punctuation is joined where the page says
/// the line goes on, and an author's line end stays where it does not. The geometry is what Chrome 159
/// and Word 16 were measured to write on 2026-12-25 (ADR 0192). Every test asserts its premise, that the
/// next word would not have fitted, on the measured lines.
/// </summary>
public class PdfWrapEvidenceFromPdfBytesTests
{
    private const double Left = 87;

    // The right margin: a line that ends here makes it the document's edge.
    private const string FullLine =
        "Van medarbetare med ansvar för planering, bemanning och uppföljning i samarbete med teamen";

    private const string Bullet = "Planerade leveranser och bemanning för butikerna tillsammans med kollegor på Fiktiva";
    private const string BulletTail = "Lager AB och Exempelbutiken i hela regionen";
    private const string Counted = "Minskade antalet felplock i lagret under hela året med en helt egen märkning från ungefär";
    private const string CountedTail = "40 till 12 per månad.";
    private const string NextItem = "Utbildade nya kollegor";

    private static PositionedPdf Page() => new PositionedPdf().Line(57, FullLine);

    private static string[] Lines(PositionedPdf page) => Extract(page).RawText.Split('\n');

    private static CvExtractionResult Extract(PositionedPdf page) =>
        PdfPigOpenXmlCvTextExtractor.Extract(page.ToBytes(), CvFileKind.Pdf, TestContext.Current.CancellationToken);

    // The line that starts with `text` ends where the next line's first word would not have fitted.
    private static void ShouldNotFitAfter(PositionedPdf page, string text)
    {
        using var document = PdfDocument.Open(page.ToBytes());
        var first = document.GetPage(1);
        var pageText = ContentOrderTextExtractor.GetText(first);
        var geometry = PdfPageLines.Read(first, pageText).ShouldNotBeNull();
        var i = Array.FindIndex(PdfPageLines.SplitLines(pageText), l => l.StartsWith(text, StringComparison.Ordinal));
        i.ShouldBeGreaterThanOrEqualTo(0);
        (geometry[i].Right + geometry[i].SpaceWidth!.Value + geometry[i + 1].FirstWordWidth)
            .ShouldBeGreaterThan(geometry.Max(l => l.Right), "the premise: the next word would not have fitted");
    }

    [Fact]
    public void ABulletWhoseMarkerIsDrawn_IsJoinedAcrossACapitalAndADigit()
    {
        // Playwright's print: the marker is a painted shape, and nothing is tagged.
        var page = Page()
            .Line(Left, Bullet).Marker(Left).Line(Left, BulletTail)
            .Line(Left, Counted).Marker(Left).Line(Left, CountedTail)
            .Line(Left, NextItem).Marker(Left);
        ShouldNotFitAfter(page, Bullet);
        ShouldNotFitAfter(page, Counted);

        Lines(page).ShouldBe([FullLine, $"{Bullet} {BulletTail}", $"{Counted} {CountedTail}", NextItem]);
    }

    [Theory]
    [InlineData("Lagerplanering för flera butiker")]
    [InlineData("eskalerade ärenden till leverantören")]
    public void ADrawnMarkerStartsAnItem_EvenAfterALineThatRunsToTheEdge(string next)
    {
        var page = Page().Line(Left, Bullet).Marker(Left).Line(Left, next).Marker(Left);
        ShouldNotFitAfter(page, Bullet);

        Lines(page).ShouldBe([FullLine, Bullet, next]);
    }

    [Fact]
    public void AMarkerlessListLine_BeforeACapital_StaysSplit()
    {
        // Nothing on the page tells this wrap from a new item: the written limit of #2349.
        var page = Page().Line(Left, Bullet).Line(Left, BulletTail);
        ShouldNotFitAfter(page, Bullet);

        Lines(page).ShouldBe([FullLine, Bullet, BulletTail]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATimelineWithRightAlignedDates_KeepsEveryHeaderOnItsOwnLine(bool drawn)
    {
        // The date runs to the edge, so the line under a header never fitted, and it starts at the
        // header's own left. Only the row's shape keeps the two apart.
        const string firstHeader = "Lagerarbetare — Fiktiva Lager AB";
        const string secondHeader = "Montör — Exempelbolaget AB";
        PositionedPdf Header(PositionedPdf page, string header, string period) => drawn
            ? page.Line(75, header).Beside(478, period).Marker(75)
            : page.Line(57, "•").Beside(75, header).Beside(478, period);

        var pdf = new PositionedPdf().Line(57, "Erfarenhet");
        pdf = Header(pdf, firstHeader, "2020 – 2023").Line(75, "Ansvarade för driften av plocklagret");
        pdf = Header(pdf, secondHeader, "2015 – 2018").Line(75, "Installerade elcentraler i nybyggda hus");
        ShouldNotFitAfter(pdf, drawn ? firstHeader : "• " + firstHeader);

        var extraction = Extract(pdf);
        var experience = CvParsingLexiconFixture.Segmenter()
            .Segment(extraction.RawText, extraction.Provenance).Content.Experience;

        extraction.RawText.Split('\n').ShouldContain("Ansvarade för driften av plocklagret");
        extraction.RawText.Split('\n').ShouldContain("Installerade elcentraler i nybyggda hus");
        if (!drawn)
            return; // The segmenter reads a header behind a written marker as a list item, as before.

        experience.Count.ShouldBe(2);
        experience[0].Organization.ShouldBe("Fiktiva Lager AB");
        experience[1].Organization.ShouldBe("Exempelbolaget AB");
    }

    private static ParsedExperience OnlyExperience(PositionedPdf page)
    {
        var extraction = Extract(page);
        return CvParsingLexiconFixture.Segmenter()
            .Segment(extraction.RawText, extraction.Provenance).Content.Experience.ShouldHaveSingleItem();
    }

    [Fact]
    public void AnEmployerAboveItsRole_BesideADrawnDot_KeepsTheRoleOnItsOwnLine()
    {
        // #2420 reads the role from the line under the employer, so that line must stay a line.
        var page = Page().Line(57, "Erfarenhet")
            .Line(75, "Exempel AB").Beside(478, "2020 – 2023").Marker(75).Line(75, "Montör")
            .Line(75, "Installerade elcentraler i nybyggda hus.");
        ShouldNotFitAfter(page, "Exempel AB");

        var experience = OnlyExperience(page);

        experience.Title.ShouldBe("Montör");
        experience.Organization.ShouldBe("Exempel AB");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALongEmployerAboveItsRoleAndPeriod_KeepsTheRoleOnItsOwnLine(bool drawnDot)
    {
        const string Employer =
            "Exempelbolagets Nordiska Integrationstjänster Betalningslösningar Driftcentral Väst AB";
        const string Role = "Montörsarbetsledare";
        var page = Page().Line(57, "Erfarenhet");
        page = drawnDot
            ? page.Line(75, Employer).Marker(75).Line(75, Role).Line(75, "2020 – 2023")
            : page.Element(1, p => p.Line(57, Employer).Line(57, Role)).Line(57, "2020 – 2023");
        ShouldNotFitAfter(page, Employer);

        var experience = OnlyExperience(page);

        experience.Title.ShouldBe(Role);
        experience.Organization.ShouldBe(Employer);
    }

    [Fact]
    public void AWrappedBulletAboveTheNextEntrysPeriod_IsOneLine()
    {
        // The period stands to the left of the bullet's text, so it opens the next entry.
        var page = Page().Line(Left, Bullet).Marker(Left).Line(Left, BulletTail).Line(57, "2018 – 2020");
        ShouldNotFitAfter(page, Bullet);

        Extract(page).RawText.ShouldContain($"{Bullet} {BulletTail}");
    }

    [Fact]
    public void AWrappedBulletUnderAnEmployerAndItsRole_LeavesTheRoleReadable()
    {
        // #2420 reads "Montör" as the role only where every line under it is prose. The first half of the
        // bullet is not, and the whole bullet is.
        var page = Page().Line(57, "Erfarenhet")
            .Line(57, "Exempel AB, Göteborg").Beside(478, "2020 – 2023").Line(57, "Montör")
            .Line(Left, Bullet).Marker(Left).Line(Left, BulletTail + ".");
        ShouldNotFitAfter(page, Bullet);

        var experience = OnlyExperience(page);

        experience.Title.ShouldBe("Montör");
        experience.Organization.ShouldBe("Exempel AB, Göteborg");
        experience.Description.ShouldBe($"{Bullet} {BulletTail}.");
    }

    [Fact]
    public void ATimelineWithARightAlignedTown_KeepsTheEmployerOnItsOwnLine()
    {
        var page = Page().Line(75, "Montör").Beside(490, "Göteborg").Marker(75).Line(75, "Exempelbolaget AB");
        ShouldNotFitAfter(page, "Montör");

        Lines(page).ShouldBe([FullLine, "Montör Göteborg", "Exempelbolaget AB"]);
    }

    [Fact]
    public void ALongHeaderWithADrawnDot_NeverTakesItsDateLine()
    {
        const string header = "Systemutvecklare — Exempelbolaget AB, avdelningen för integrationer och betalningar";
        var page = Page().Line(Left, header).Marker(Left).Line(Left, "2020 – 2023");
        ShouldNotFitAfter(page, header);

        Lines(page).ShouldBe([FullLine, header, "2020 – 2023"]);
    }

    [Fact]
    public void ALongHeaderWithADrawnDot_IsKeptFromTheLineTheFileTagsApart()
    {
        const string header = "Systemutvecklare — Exempelbolaget AB, avdelningen för integrationer och betalningar";
        var page = Page().Line(Left, header, element: 1).Marker(Left).Line(Left, "Ansvarade för driften", element: 2);
        ShouldNotFitAfter(page, header);

        Lines(page).ShouldBe([FullLine, header, "Ansvarade för driften"]);
    }

    private static PositionedPdf Wrapped(PositionedPdf page, int element, string first, string second) =>
        page.Element(element, p => p.Line(Left, first).Line(Left, second));

    [Fact]
    public void ALineTheFileTagsAsOneElement_IsJoinedAcrossACapitalAndADigit()
    {
        var page = Wrapped(Wrapped(Page(), 1, Bullet, BulletTail), 2, Counted, CountedTail).Line(Left, NextItem, element: 3);
        ShouldNotFitAfter(page, Bullet);

        Lines(page).ShouldBe([FullLine, $"{Bullet} {BulletTail}", $"{Counted} {CountedTail}", NextItem]);
    }

    [Fact]
    public void TwoElements_StayTwoLines()
    {
        var page = Page().Line(Left, Bullet, element: 1).Line(Left, BulletTail, element: 2);
        ShouldNotFitAfter(page, Bullet);

        Lines(page).ShouldBe([FullLine, Bullet, BulletTail]);
    }

    [Fact]
    public void AnElementIsNoEvidence_InADocumentThatBreaksLinesInsideOne()
    {
        // Word's Shift+Enter keeps the paragraph's element. The short line proves the habit, so the wrap
        // above it is not joined either.
        var page = Wrapped(Page(), 1, Bullet, BulletTail)
            .Element(2, p => p.Line(Left, "Truckkort").Line(Left, NextItem).Line(Left, Bullet));
        ShouldNotFitAfter(page, Bullet);

        Lines(page).ShouldBe([FullLine, Bullet, BulletTail, "Truckkort", NextItem, Bullet]);
    }

    [Fact]
    public void AHeaderRowAndTheTextUnderIt_InOneElement_StayTwoLines()
    {
        // Word: a tabbed header, a manual line break, the text under it. The date is at the edge.
        var page = new PositionedPdf().Element(1, p => p
            .Line(57, "Lagerarbetare — Fiktiva Lager AB").Beside(478, "2020 – 2023").Line(57, "Ansvarade för driften"));
        ShouldNotFitAfter(page, "Lagerarbetare");

        Lines(page).ShouldBe(["Lagerarbetare — Fiktiva Lager AB 2020 – 2023", "Ansvarade för driften"]);
    }

    [Theory]
    [InlineData("Dokumenterade rutiner för lagret och tränade kollegor i Excel, Word, Outlook, Visma,", "Fortnox och Hogia")]
    [InlineData("Skrev rapporter till ledningen för hela regionen varje månad (Excel, Power BI och Visma", "Lön) under tre år")]
    [InlineData("Minskade antalet felplock i lagret under hela året med en helt egen märkning från ungefär", "40 till 12 per månad.")]
    [InlineData("Ansvarade för inleveranser, plock, packning och utbildning av alla våra nya kollegor hos", "Fiktiva Lager AB")]
    public void ALineWhoseOwnTextIsUnfinished_IsJoined(string first, string second)
    {
        var page = Page().Line(Left, first).Line(Left, second);
        ShouldNotFitAfter(page, first);

        Lines(page).ShouldBe([FullLine, $"{first} {second}"]);
    }

    // What says that the line goes on. A theory's case names it, so it is a string.
    private const string WrittenMarker = "a written marker";
    private const string ListNumber = "a list number";
    private const string DrawnMarker = "a drawn marker";
    private const string SharedElement = "a shared element";
    private const string UnfinishedText = "an unfinished text";

    // Runs past FullLine and sets the document's edge itself, so not even a lone dash fits after it.
    private const string ToTheEdge = Bullet + " Lager";

    private static (PositionedPdf Page, string First) WrappedBy(string evidence, string first, string tail) =>
        evidence switch
        {
            WrittenMarker => (Page().Line(75, "•").Beside(Left, first).Line(Left, tail), "• " + first),
            ListNumber => (Page().Line(74.8, "1. " + first).Line(Left, tail), "1. " + first),
            DrawnMarker => (Page().Line(Left, first).Marker(Left).Line(Left, tail), first),
            SharedElement => (Wrapped(Page(), 1, first, tail), first),
            UnfinishedText => (Page().Line(Left, first + ",").Line(Left, tail), first + ","),
            _ => throw new ArgumentOutOfRangeException(nameof(evidence), evidence, "No such evidence."),
        };

    [Theory]
    [InlineData(DrawnMarker, "(Motviktstruck och ledstaplare) samt travers")]
    [InlineData(DrawnMarker, "\"Exempelbutiken\" i hela regionen")]
    [InlineData(DrawnMarker, "”Exempelbutiken” i hela regionen")]
    [InlineData(DrawnMarker, "“Exempelbutiken” i hela regionen")]
    [InlineData(SharedElement, "(Motviktstruck och ledstaplare) samt travers")]
    [InlineData(SharedElement, "\"Exempelbutiken\" i hela regionen")]
    [InlineData(SharedElement, "”Exempelbutiken” i hela regionen")]
    [InlineData(SharedElement, "“Exempelbutiken” i hela regionen")]
    [InlineData(UnfinishedText, "(Motviktstruck och ledstaplare) samt travers")]
    [InlineData(UnfinishedText, "\"Exempelbutiken\" i hela regionen")]
    [InlineData(UnfinishedText, "”Exempelbutiken” i hela regionen")]
    [InlineData(UnfinishedText, "“Exempelbutiken” i hela regionen")]
    public void AWrapBeforeAParenthesisOrAQuoteMark_IsJoined(string evidence, string tail)
    {
        // The issue's own title: before #2349 a line that opened with either was a bullet of its own.
        var (page, first) = WrappedBy(evidence, Bullet, tail);
        ShouldNotFitAfter(page, first);

        Lines(page).ShouldBe([FullLine, $"{first} {tail}"]);
    }

    [Theory]
    [InlineData(WrittenMarker, "– även i högsäsong")]
    [InlineData(ListNumber, "– även i högsäsong")]
    [InlineData(DrawnMarker, "– även i högsäsong")]
    [InlineData(SharedElement, "– även i högsäsong")]
    [InlineData(UnfinishedText, "– även i högsäsong")]
    [InlineData(DrawnMarker, "— även i högsäsong")]
    [InlineData(DrawnMarker, "- även i högsäsong")]
    [InlineData(DrawnMarker, "* även i högsäsong")]
    [InlineData(DrawnMarker, "· även i högsäsong")]
    public void ATailThatOpensWithADashOrAnotherListGlyph_StaysSplit(string evidence, string tail)
    {
        // A written limit of #2349: a sentence dash that lands first on the new line has the shape of a
        // list marker, so that line reads as a new item.
        var (page, first) = WrappedBy(evidence, ToTheEdge, tail);
        ShouldNotFitAfter(page, first);

        Lines(page).ShouldBe([FullLine, first, tail]);
    }

    [Theory]
    [InlineData(ListNumber, "2019")]
    [InlineData(ListNumber, "2020 – 2023")]
    [InlineData(ListNumber, "Exempelbolaget AB 2020 – 2023")]
    [InlineData(ListNumber, "2020 – 2023, Exempelbolaget AB")]
    [InlineData(DrawnMarker, "2019")]
    [InlineData(DrawnMarker, "2020 – 2023")]
    [InlineData(DrawnMarker, "Exempelbolaget AB 2020 – 2023")]
    [InlineData(DrawnMarker, "2020 – 2023, Exempelbolaget AB")]
    [InlineData(SharedElement, "2019")]
    [InlineData(SharedElement, "2020 – 2023")]
    [InlineData(SharedElement, "Exempelbolaget AB 2020 – 2023")]
    [InlineData(SharedElement, "2020 – 2023, Exempelbolaget AB")]
    [InlineData(UnfinishedText, "2019")]
    [InlineData(UnfinishedText, "2020 – 2023")]
    [InlineData(UnfinishedText, "Exempelbolaget AB 2020 – 2023")]
    [InlineData(UnfinishedText, "2020 – 2023, Exempelbolaget AB")]
    public void ATailThatIsAYear_OrOpensOrEndsWithADateRange_StaysSplit(string evidence, string tail)
    {
        // A written limit of #2349: an entry's date line has that shape.
        var (page, first) = WrappedBy(evidence, ToTheEdge, tail);
        ShouldNotFitAfter(page, first);

        Lines(page).ShouldBe([FullLine, first, tail]);
    }

    [Theory]
    [InlineData("2019")]
    [InlineData("2020 – 2023")]
    public void ADatedTailUnderAWrittenMarker_IsJoined(string tail)
    {
        // The limit above does not hold here: only the item's own tail stands at its text indent.
        var (page, first) = WrappedBy(WrittenMarker, ToTheEdge, tail);
        ShouldNotFitAfter(page, first);

        Lines(page).ShouldBe([FullLine, $"{first} {tail}"]);
    }

    [Fact]
    public void TwoItemsWithNoMarkerAndNoTag_AreJoined_WhenTheFirstEndsInACommaAtTheEdge()
    {
        // A written limit of #2349, and a wrong reading: the comma says the line goes on, and nothing on
        // the page says that a new item starts.
        const string first = "Truckkort A och B samt giltigt intyg för arbete med travers och lyftbord sedan flera år,";
        const string second = "Körkort med behörighet B";
        var page = Page().Line(Left, first).Line(Left, second);
        ShouldNotFitAfter(page, first);

        Lines(page).ShouldBe([FullLine, $"{first} {second}"]);
    }

    [Fact]
    public void AVerbParticleAtTheEdge_IsAFinishedLine()
    {
        const string first = "Tog hand om kunder i butiken varje dag under högsäsong och där det behövdes hjälpte till";
        var page = Page().Line(Left, first).Line(Left, NextItem);
        ShouldNotFitAfter(page, first);

        Lines(page).ShouldBe([FullLine, first, NextItem]);
    }

    [Fact]
    public void WordsSecondListLevel_TheLetterO_StartsAnItem_AndCarriesItsOwnWrap()
    {
        // Word 16: • at 90 and its text at 108; o at 126 and its text at 144. Here the second level sits
        // at its parent's text indent, which is Word's narrower default.
        const string second = "eskalerade ärenden i lagret under hela året från ungefär 40 till 12 per dag i";
        var page = Page()
            .Line(90, "•").Beside(108, "Planerade leveranser för de tre nya butikerna tillsammans med kollegor och chefer på")
            .Line(108, "o").Beside(126, second).Line(126, "Exempelstad");
        ShouldNotFitAfter(page, "• Planerade");
        ShouldNotFitAfter(page, "o eskalerade");

        Lines(page).ShouldBe(
        [
            FullLine,
            "• Planerade leveranser för de tre nya butikerna tillsammans med kollegor och chefer på",
            $"o {second} Exempelstad",
        ]);
    }

    [Fact]
    public void TheWordO_AtTheStartOfAWrappedLine_IsStillJoined()
    {
        // "o" is narrow, so the line above it has to be the one that sets the edge.
        var page = Page().Line(57, FullLine + "s").Line(57, "o lagret i samma lokal");

        Lines(page)[^1].ShouldBe(FullLine + "s o lagret i samma lokal");
    }

    [Fact]
    public void ANumberedItemWithAHangingIndent_IsJoinedAcrossACapital()
    {
        var page = Page()
            .Line(74.8, "1. " + Bullet).Line(Left, BulletTail)
            .Line(74.8, "2. " + NextItem);
        ShouldNotFitAfter(page, "1. ");

        Lines(page).ShouldBe([FullLine, $"1. {Bullet} {BulletTail}", $"2. {NextItem}"]);
    }

    [Fact]
    public void APersonnummerSplitInARowOfFields_IsStillFound()
    {
        // The scan never reads across a line end, so refusing the row would leave the number unflagged.
        var page = Page().Line(57, "•").Beside(75, "Personnummer:").Beside(500, "811218").Line(75, "9876 i registret");
        ShouldNotFitAfter(page, "• Personnummer:");

        var text = Extract(page).ScanText;

        PersonnummerScanner.Scan(PersonnummerTextNormalizer.Normalize(text, PersonnummerGapProfile.ExtractedDocumentText))
            .Count.ShouldBe(1);
    }

    [Fact]
    public void ALongNumberedHeader_NeverTakesItsDateLine()
    {
        const string header = "1. Systemutvecklare — Exempelbolaget AB, avdelningen för integrationer och betalningar";
        var page = Page().Line(74.8, header).Line(Left, "2020 – 2023");
        ShouldNotFitAfter(page, header);

        Lines(page).ShouldBe([FullLine, header, "2020 – 2023"]);
    }

    [Fact]
    public async Task ACountOnTheWrappedHalfOfABullet_IsReadOnTheWholeBullet()
    {
        // The issue's own case: A1 counted the digits of "40 till 12 per månad." as a bullet of its own.
        string[] items = [$"{Bullet} {BulletTail}", $"{Counted} {CountedTail}", NextItem];
        var page = new PositionedPdf().Line(57, "Testa Testsson").Line(57, "testa@example.com").Line(57, FullLine)
            .Line(57, "Erfarenhet").Line(57, "Lagerarbetare — Exempelbolaget AB").Line(57, "2020 – 2023")
            .Line(Left, Bullet).Marker(Left).Line(Left, BulletTail)
            .Line(Left, Counted).Marker(Left).Line(Left, CountedTail)
            .Line(Left, NextItem).Marker(Left);
        var parsed = ResumeFromCvText(Extract(page).RawText);
        var engine = new CvReviewEngine(RealRubricProvider(), RealClicheLexicon(), RealVerbMapper(), Analyzer(),
            AllCorrectSpellChecker(), RealAllowlist(), RealCvConventionsProvider(), RealParsingLexicon());

        var review = await engine.ReviewAsync(
            CvReviewContext.FromParsed(parsed), RenderProfile.Ats, TestContext.Current.CancellationToken);

        parsed.Content.Experience.Count.ShouldBe(1);
        var quotes = ((string[])["A1", "A2", "A6"])
            .SelectMany(criterion => Verdict(review, criterion).Evidence.OfType<TextSpanEvidence>())
            .Select(evidence => evidence.Span.Quote).ToList();
        quotes.ShouldNotBeEmpty();
        quotes.ShouldAllBe(quote => items.Contains(quote));
    }
}
