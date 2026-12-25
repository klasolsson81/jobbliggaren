using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using static Jobbliggaren.Infrastructure.Resumes.Parsing.PdfPageLines;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2353 D4: the wrap rule on geometry alone. The PDF-bytes twins are in
/// <see cref="PdfWrapJoinFromPdfBytesTests"/>.
/// </summary>
public class PdfLineJoinerTests
{
    private const double Edge = 500;

    // A line of words starting at x, each word w wide with a gap of 3 between them.
    private static PhysicalLine Line(int page, double x, params double[] widths)
    {
        var words = new List<Word>();
        foreach (var width in widths)
        {
            words.Add(new Word(x, x + width));
            x += width + 3;
        }

        return new PhysicalLine(page, words) { Band = new BaselineBand(700, 700, 11) };
    }

    // Right = 72 + 400 + 3 + 5 = 480 with a gap of 3, so a first word wider than 17 does not fit.
    private static PhysicalLine Full(int page = 1) => Line(page, 72, 400, 5);

    [Fact]
    public void AWordThatDidNotFit_BeforeALowerCaseLine_IsAWrap() =>
        PdfLineJoiner.IsWrap(Full(), "the time from a reported defect to a", Line(1, 72, 40, 20), "verified fix", Edge)
            .ShouldBeTrue();

    [Fact]
    public void AWordThatWouldHaveFitted_IsTheAuthorsLineEnd() =>
        PdfLineJoiner.IsWrap(Full(), "the time from a reported defect to a", Line(1, 72, 10, 20), "and more", Edge)
            .ShouldBeFalse();

    [Theory]
    [InlineData("the time from a reported defect to a", "Verified fix")]
    [InlineData("the time from a reported defect to a", "9 to 3 days")]
    [InlineData("the time from a reported defect.", "verified fix")]
    [InlineData("the time from a reported defect:", "verified fix")]
    [InlineData("the time from a reported defect…", "verified fix")]
    [InlineData("the time from a reported defect!", "verified fix")]
    [InlineData("the time from a reported defect?", "verified fix")]
    [InlineData("the time from a reported defect;", "verified fix")]
    [InlineData("the time from a reported defect to a", "● verified fix")]
    [InlineData("the time from a reported defect to a", "- verified fix")]
    public void AWrapIsNotJoined_WhenTheTextSaysTheAuthorEndedTheLine(string previous, string next) =>
        PdfLineJoiner.IsWrap(Full(), previous, Line(1, 72, 40, 20), next, Edge).ShouldBeFalse();

    [Fact]
    public void LinesOnTwoPages_AreNeverJoined() =>
        PdfLineJoiner.IsWrap(Full(page: 1), "the time from a reported defect to a", Line(2, 72, 40, 20), "verified fix", Edge)
            .ShouldBeFalse();

    [Fact]
    public void LinesThatDoNotOverlap_AreNeverJoined() =>
        PdfLineJoiner.IsWrap(Line(1, 40, 100, 30), "a sidebar line", Line(1, 300, 230, 20), "verified fix", 200)
            .ShouldBeFalse();

    [Fact]
    public void AOneWordLine_HasNoSpaceToMeasure_AndIsNeverJoined() =>
        PdfLineJoiner.IsWrap(Line(1, 72, 420), "supercalifragilistic", Line(1, 72, 40, 20), "verified fix", Edge)
            .ShouldBeFalse();

    [Fact]
    public void Join_ReplacesOnlyTheJoinedSeam_AndRecordsTheFirstSegment()
    {
        const string text = "the time from a reported defect to a\nverified fix from nine to three days\nMentored two testers";
        var lines = new[] { Full(), Line(1, 72, 40, 20), Line(1, 72, 60, 20) };

        var joined = PdfLineJoiner.Join(text, lines).ShouldNotBeNull();

        joined.Text.ShouldBe(
            "the time from a reported defect to a verified fix from nine to three days\nMentored two testers");
        joined.Text.Length.ShouldBe(text.Length);
        joined.Provenance.LineCount.ShouldBe(2);
        joined.Provenance[0].Joined.ShouldBeTrue();
        joined.Provenance[0].FirstSegmentLength.ShouldBe("the time from a reported defect to a".Length);
        joined.Provenance[0].Left.ShouldBe(72);
        joined.Provenance[1].Joined.ShouldBeFalse();
        joined.Provenance[1].Measured.ShouldBeTrue();
    }

    [Fact]
    public void Join_RecordsTheFirstSegmentWithoutTheSpaceAroundIt()
    {
        var joined = PdfLineJoiner.Join(" the time from a reported defect to a \nverified fix",
            [Full(), Line(1, 72, 40, 20)]).ShouldNotBeNull();

        joined.Provenance[0].FirstSegmentLength.ShouldBe("the time from a reported defect to a".Length);
    }

    [Fact]
    public void Join_MeasuresTheEdgeOnTheWholeDocument_NotOnAShortPage()
    {
        // Page 2's widest line ends at 300, far left of the document's edge (480), so a lower-case line
        // after it fitted and is the author's own line (senior-cto-advisor 2026-11-27, point 1).
        const string text = "the time from a reported defect to a\nskills and tools\nand more";
        var lines = new[] { Full(page: 1), Line(2, 72, 200, 25), Line(2, 72, 30, 30) };

        var joined = PdfLineJoiner.Join(text, lines).ShouldNotBeNull();

        joined.Text.ShouldBe(text);
        joined.Provenance[1].Joined.ShouldBeFalse();
    }

    // "● Handled tickets for …" with the glyph at 90 and the item's text at 108, ending at 480.
    private static PhysicalLine ItemLine() =>
        new(1, [new Word(90, 96), new Word(108, 470), new Word(473, 480)]);

    [Theory]
    [InlineData("● Handled tickets for the school network with about", "1,200 users")]
    [InlineData("● Handled tickets for the school network with about", "Twelve hundred users")]
    [InlineData("● Handled tickets for the school network.", "and closed them")]
    public void AWrapAtAListItemsTextIndent_ContinuesTheItem_WhateverItOpensWith(string previous, string next)
    {
        var item = PdfLineJoiner.ItemOf(ItemLine(), previous).ShouldNotBeNull();

        PdfLineJoiner.IsWrap(ItemLine(), previous, Line(1, 108, 40, 20), next, Edge, item).ShouldBeTrue();
    }

    [Fact]
    public void ALineAtTheGlyphsIndent_IsNotAContinuationOfTheItem()
    {
        var item = PdfLineJoiner.ItemOf(ItemLine(), "● Handled tickets for the school network with about").ShouldNotBeNull();

        PdfLineJoiner.IsWrap(ItemLine(), "● Handled tickets for the school network with about", Line(1, 90, 40, 20),
            "Twelve hundred users", Edge, item).ShouldBeFalse();
    }

    // A nested item whose glyph sits at its parent's text indent starts an item of its own, even
    // though its left edge is where a continuation of the parent would start and the parent's line
    // ends so near the edge that not even the glyph would have fitted.
    [Fact]
    public void ANestedItemWhoseGlyphSitsAtTheParentsTextIndent_IsNotAContinuation()
    {
        var fullItem = new PhysicalLine(1, [new Word(90, 96), new Word(108, 470), new Word(473, 495)]);
        var item = PdfLineJoiner.ItemOf(fullItem, "● Handled tickets for the school network with about").ShouldNotBeNull();

        PdfLineJoiner.IsWrap(fullItem, "● Handled tickets for the school network with about", Line(1, 108, 6, 60),
            "◦ escalations to the vendor", Edge, item).ShouldBeFalse();
    }

    [Fact]
    public void ALineWithoutALeadGlyph_StartsNoItem() =>
        PdfLineJoiner.ItemOf(Full(), "the time from a reported defect to a").ShouldBeNull();

    [Fact]
    public void Join_ContinuesAListItemAcrossADigitLedWrap_AndStartsTheNextItemAfresh()
    {
        const string text = "● Handled tickets for the school network with about\n1,200 users\n● Mentored two testers";
        var continuation = new PhysicalLine(1, [new Word(108, 138), new Word(143, 173)]);
        var lines = new[] { ItemLine(), continuation, new PhysicalLine(1, [new Word(90, 96), new Word(108, 160)]) };

        var joined = PdfLineJoiner.Join(text, lines).ShouldNotBeNull();

        joined.Text.ShouldBe("● Handled tickets for the school network with about 1,200 users\n● Mentored two testers");
        joined.Provenance[0].Left.ShouldBe(90);
        joined.Provenance[0].SpaceWidth.ShouldBe(3);
    }

    [Theory]
    [InlineData("the time from a reported defect to the", "Verified fix", true)]
    [InlineData("the time from a reported defect,", "9 to 3 days", true)]
    [InlineData("the time from a reported defect (in", "Jira) fell", true)]
    [InlineData("the time (in Jira) from a reported defect", "Verified fix", false)]
    [InlineData("the time from a reported defect The", "Verified fix", false)]
    [InlineData("the time from a reported defect and", "2020 – 2023", false)]
    [InlineData("the time from a reported defect and", "Exempel AB 2020 – 2023", false)]
    [InlineData("the time from a reported defect and", "2020 – 2023, Exempel AB", false)]
    public void ALineUnfinishedInItsOwnText_GoesOn_ButNeverIntoAnEntrysDate(string previous, string next, bool joins) =>
        PdfLineJoiner.IsWrap(Full(), previous, Line(1, 72, 40, 20), next, Edge).ShouldBe(joins);

    [Fact]
    public void AnUnfinishedLine_GoesOnOnlyAtItsOwnLeft_AndInItsOwnSize()
    {
        const string previous = "the time from a reported defect to the";
        var next = Line(1, 72, 40, 20);

        PdfLineJoiner.IsWrap(Full(), previous, Line(1, 90, 40, 20), "Verified fix", Edge).ShouldBeFalse();
        PdfLineJoiner.IsWrap(Full(), previous, next with { Band = new BaselineBand(700, 700, 14) }, "Verified fix", Edge)
            .ShouldBeFalse();
    }

    [Theory]
    [InlineData("● Kassabiträde på Exempelbutiken AB 2015 – 2018")]
    [InlineData("● Kassabiträde på Exempelbutiken AB 2018")]
    public void AnItemLineThatEndsInADate_IsNotContinuedAtItsTextIndent(string previous)
    {
        var item = PdfLineJoiner.ItemOf(ItemLine(), previous).ShouldNotBeNull();

        PdfLineJoiner.IsWrap(ItemLine(), previous, Line(1, 108, 40, 20), "Hanterade kassan", Edge, item).ShouldBeFalse();
    }

    // The glyph's own gap is wider than the point size too, and it does not count.
    [Theory]
    [InlineData(470, true)]
    [InlineData(400, false)]
    public void AnItemLineWithAGapAsWideAsATab_IsNotContinuedAtItsTextIndent(double endOfFirstField, bool joins)
    {
        const string previous = "● Montör Göteborg";
        var line = new PhysicalLine(1, [new Word(90, 96), new Word(108, 300), new Word(303, endOfFirstField), new Word(473, 480)])
        {
            Band = new BaselineBand(700, 700, 11),
        };
        var item = PdfLineJoiner.ItemOf(line, previous).ShouldNotBeNull();

        PdfLineJoiner.IsWrap(line, previous, Line(1, 108, 40, 20), "Exempelbolaget AB", Edge, item).ShouldBe(joins);
    }

    [Fact]
    public void AJustifiedItemLine_IsContinuedAtItsTextIndent_HoweverWideItsGaps()
    {
        // Every gap is 17 pt at 11 pt type: the room a long next word left, shared by the whole line.
        const string previous = "● Ansvarade för inköp och";
        var line = new PhysicalLine(1, [new Word(90, 96), new Word(108, 200), new Word(217, 300), new Word(317, 400), new Word(417, 480)])
        {
            Band = new BaselineBand(700, 700, 11),
        };
        var item = PdfLineJoiner.ItemOf(line, previous).ShouldNotBeNull();

        PdfLineJoiner.IsWrap(line, previous, Line(1, 108, 140, 20), "Verksamhetsutvecklingsplaner", Edge, item).ShouldBeTrue();
    }

    [Theory]
    [InlineData(10, true)]  // three times the word space: Word's marker
    [InlineData(3, false)]  // the word space: the word "o"
    public void TheLetterO_IsAMarkerOnlyByTheGapAfterIt(double gap, bool isMarker)
    {
        var line = new PhysicalLine(1, [new Word(72, 78), new Word(78 + gap, 200), new Word(203, 240)]);

        (PdfLineJoiner.ItemOf(line, "o eskalerade ärenden") is not null).ShouldBe(isMarker);
        PdfLineJoiner.IsWrap(Line(1, 72, 400, 20), "the time from a reported defect", line, "o eskalerade ärenden", Edge)
            .ShouldBe(!isMarker);
    }

    [Fact]
    public void ALetterItemOfTwoWords_IsMeasuredWithTheSpaceOfTheLineAbove()
    {
        var line = new PhysicalLine(1, [new Word(72, 78), new Word(88, 200)]);

        PdfLineJoiner.IsWrap(Line(1, 72, 400, 20), "the time from a reported defect", line, "o truckkort", Edge)
            .ShouldBeFalse();
    }

    [Theory]
    [InlineData(200, true)]  // 72 + 200 leaves room for the next word before 480: an authored end
    [InlineData(400, false)] // the next word did not fit
    public void ALineEndInsideAnElement_IsAuthored_WhenTheNextWordWouldHaveFittedInTheElement(double width, bool authored)
    {
        PhysicalLine[] lines =
        [
            Line(1, 72, width, 5) with { FirstElement = 1, LastElement = 1 },
            Line(1, 72, 40, 20) with { FirstElement = 1, LastElement = 1 },
            Line(1, 72, 400, 5) with { FirstElement = authored ? 1 : 2, LastElement = 2 },
        ];

        PdfLineJoiner.BreaksLinesInsideAnElement(lines).ShouldBe(authored);
    }

    [Fact]
    public void ReplacingALineEndWithASpace_NeverHidesAPersonnummerCandidate()
    {
        // The scan reads the joined text. Synthetic numbers of every form the scanner reads, against
        // every kind of text a line can end or open with.
        string[] numbers = ["811218-9876", "8112189876", "19811218-9876", "198112189876", "811218+9876", "811218 9876"];
        string[] beside = ["", "nr ", "2020", "40 ", "1234", "070-123 45 67", "(", ",", "-", "2020 – 2023"];
        foreach (var number in numbers)
        {
            foreach (var other in beside)
            {
                string[] seams = [$"text {number}\n{other} text", $"text {other}\n{number} text", $"{number}\n{number}"];
                foreach (var seam in seams)
                    CandidateCount(seam.Replace('\n', ' ')).ShouldBeGreaterThanOrEqualTo(CandidateCount(seam), seam);
            }
        }

        CandidateCount("text 811218-9876\nnr text").ShouldBe(1, "the premise: the scan reads these");
    }

    [Fact]
    public void APersonnummerTheLayoutSplitInAListItem_IsFoundOnlyOnceTheWrapIsJoined()
    {
        const string text = "● Registered the case under the test number 811218\n9876 in the ticket system";

        var joined = PdfLineJoiner.Join(text, [ItemLine(), Line(1, 108, 30, 30)]).ShouldNotBeNull();

        CandidateCount(text).ShouldBe(0);
        CandidateCount(joined.Text).ShouldBe(1);
    }

    // Two refusals a list item at its text indent meets: a row of fields, and a marker drawn beside the next
    // line. A number that fails its checksum is no reason to join, and prose is not a list item.
    [Theory]
    [InlineData("● Personnummer: 811218", "9876 i registret", true, false, true)]
    [InlineData("● Personnummer: 811218-", "9876 i registret", true, false, true)]
    [InlineData("● Personnummer: 19811218", "9876 i registret", true, false, true)]
    [InlineData("● Personnummer: 811218", "9876 i registret", false, true, true)]
    [InlineData("● Personnummer: 811218", "9875 i registret", true, false, false)]
    [InlineData("Mitt personnummer är 811218", "9876 i registret", false, false, false)]
    public void APersonnummerSplitInsideAListItem_IsJoined_WhateverRefusesTheLine(
        string previous, string next, bool tab, bool drawn, bool joins)
    {
        var line = new PhysicalLine(1, [new Word(72, 78), new Word(90, tab ? 200 : 437), new Word(440, 480)])
        {
            Band = new BaselineBand(700, 700, 11),
        };

        PdfLineJoiner.IsWrap(line, previous, Line(1, 90, 60, 24) with { HasDrawnMarker = drawn }, next, Edge,
                PdfLineJoiner.ItemOf(line, previous))
            .ShouldBe(joins);
    }

    private static int CandidateCount(string text) =>
        PersonnummerScanner.Scan(PersonnummerTextNormalizer.Normalize(text, PersonnummerGapProfile.ExtractedDocumentText)).Count;

    [Fact]
    public void Join_IsNull_WhenTheLinesDoNotIndexTheText() =>
        PdfLineJoiner.Join("one\ntwo", [Full()]).ShouldBeNull();
}
