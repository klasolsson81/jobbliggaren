using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using static Jobbliggaren.Infrastructure.Resumes.Parsing.PdfPageLines;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2365: where a PDF page admits exactly one reading its lines are read top to bottom, and every
/// other page keeps the content stream's order. Every line here is built by
/// <see cref="PdfPageLines.Align"/> from letters, as production builds it.
/// </summary>
public class PdfReadingOrderTests
{
    // One line of the page, in the order the content stream holds it.
    private sealed record Line(string Text, double X, double Baseline, double Size = 11);

    private const double GlyphWidth = 5;

    private static IEnumerable<GlyphBox> Letters(Line line) =>
        line.Text.Select((c, i) => new GlyphBox(
            c.ToString(), line.X + (i * GlyphWidth), line.X + ((i + 1) * GlyphWidth), line.Baseline, line.Size));

    private static string TextOf(params Line[] stream) => string.Join('\n', stream.Select(l => l.Text));

    private static IReadOnlyList<PhysicalLine> Measure(params Line[] stream) =>
        Align(1, TextOf(stream), [.. stream.SelectMany(Letters)]).ShouldNotBeNull();

    [Fact]
    public void TopToBottom_PutsHeadingsEmittedAfterTheBody_AboveTheLinesTheyHead()
    {
        var lines = Measure(
            new("first body line", 72, 680),
            new("second body line", 72, 666),
            new("third body line", 72, 640),
            new("fourth body line", 72, 626),
            new("HEADING ONE", 72, 694, Size: 12),
            new("HEADING TWO", 72, 654, Size: 12));

        PdfReadingOrder.TopToBottom(lines).ShouldBe([4, 0, 1, 5, 2, 3]);
    }

    [Fact]
    public void TopToBottom_IsNull_WhenTheStreamAlreadyRunsTopToBottom()
    {
        var lines = Measure(
            new("HEADING ONE", 72, 694, Size: 12),
            new("first body line", 72, 680),
            new("second body line", 72, 666));

        PdfReadingOrder.TopToBottom(lines).ShouldBeNull();
    }

    [Fact]
    public void TopToBottom_IsNull_WhenTwoColumnsShareTheirBaselines()
    {
        var lines = Measure(
            new("side one", 40, 700), new("side two", 40, 686), new("side three", 40, 672),
            new("main line one", 200, 700), new("main line two", 200, 686), new("main line three", 200, 672));

        PdfReadingOrder.TopToBottom(lines).ShouldBeNull();
    }

    [Fact]
    public void TopToBottom_IsNull_WhenStaggeredColumnsShareNoBand_ButStandApart()
    {
        // 40 pt leading and a 20 pt stagger: no two lines are within 0.9 x 11 pt of each other, so
        // only the horizontal test tells the two columns from one.
        Line[] sidebar = [new("side one", 40, 700), new("side two", 40, 660), new("side three", 40, 620)];
        Line[] main = [new("main line one", 200, 680), new("main line two", 200, 640), new("main line three", 200, 600)];

        PdfReadingOrder.TopToBottom(Measure([.. sidebar, .. main])).ShouldBeNull();

        // The same baselines in one column are read top to bottom.
        var oneColumn = main.Select(l => l with { X = 40 });
        PdfReadingOrder.TopToBottom(Measure([.. sidebar, .. oneColumn])).ShouldBe([0, 3, 1, 4, 2, 5]);
    }

    [Fact]
    public void TopToBottom_IsNull_WhenALineIsPrintedOverAnother()
    {
        var lines = Measure(
            new("first body line", 72, 700),
            new("second body line", 72, 650),
            new("printed over the first", 72, 695));

        PdfReadingOrder.TopToBottom(lines).ShouldBeNull();
    }

    [Fact]
    public void TopToBottom_IsNull_WhenTwoLargeLinesShareABandAcrossASmallLineThatSharesNone()
    {
        // 48 pt lines 30 pt apart share a band (30 <= 43.2). The 8 pt line between them is 15 pt
        // from each, apart from both (15 > 7.2): a test of neighbours alone would pass this page.
        var lines = Measure(
            new("LOWER LARGE", 72, 670, Size: 48),
            new("small between", 72, 685, Size: 8),
            new("UPPER LARGE", 72, 700, Size: 48));

        PdfReadingOrder.TopToBottom(lines).ShouldBeNull();
    }

    [Theory]
    [InlineData(691.0, false)] // 9.0 pt apart at 10 pt: GetText's test is "more than 0.9 x size".
    [InlineData(690.5, true)]
    public void TopToBottom_ReadsTwoLinesAsApart_OnlyPastNineTenthsOfTheSmallerSize(double baseline, bool reads)
    {
        var lines = Measure(
            new("upper line", 72, 700, Size: 10),
            new("lowest line", 72, 650, Size: 10),
            new("near the upper", 72, baseline, Size: 10));

        var order = PdfReadingOrder.TopToBottom(lines);

        if (reads)
            order.ShouldBe([0, 2, 1]);
        else
            order.ShouldBeNull();
    }

    [Fact]
    public void TopToBottom_IsNull_WhenALinesOwnBaselinesReachIntoTheNextLinesBand()
    {
        // The letters of "drifting" step down 5 pt each, within one GetText line, to 690.
        GlyphBox[] drifting =
        [
            new("a", 72, 77, 700, 11), new("b", 77, 82, 695, 11), new("c", 82, 87, 690, 11),
        ];
        Line lowest = new("lowest line", 72, 650);
        Line below = new("below it", 72, 682);

        var lines = Align(1, "abc\nlowest line\nbelow it", [.. drifting, .. Letters(lowest), .. Letters(below)])
            .ShouldNotBeNull();
        lines[0].Band.ShouldBe(new BaselineBand(Top: 700, Bottom: 690, Size: 11));

        PdfReadingOrder.TopToBottom(lines).ShouldBeNull();

        // Set on one baseline, the same three lines are read top to bottom.
        PdfReadingOrder.TopToBottom(Measure(new("abc", 72, 700), lowest, below)).ShouldBe([0, 2, 1]);
    }

    [Fact]
    public void TopToBottom_IsNull_WhenABaselineIsNotFinite()
    {
        GlyphBox[] letters =
        [
            new("a", 72, 77, double.NaN, 11), new("b", 77, 82, 700, 11),
            new("c", 72, 77, 720, 11),
        ];

        var lines = Align(1, "ab\nc", letters).ShouldNotBeNull();

        PdfReadingOrder.TopToBottom(lines).ShouldBeNull();
        PdfReadingOrder.TopToBottom(Measure(new("ab", 72, 700), new("c", 72, 720))).ShouldBe([1, 0]);
    }

    [Fact]
    public void TopToBottom_IsNull_ForFewerThanTwoLines()
    {
        PdfReadingOrder.TopToBottom([]).ShouldBeNull();
        PdfReadingOrder.TopToBottom(Measure(new Line("the only line", 72, 700))).ShouldBeNull();
    }

    [Fact]
    public void TopToBottom_IsNull_ForALineBuiltWithoutItsLetters()
    {
        PhysicalLine[] lines = [new(1, [new Word(72, 120)]), new(1, [new Word(72, 120)])];

        PdfReadingOrder.TopToBottom(lines).ShouldBeNull();
    }

    [Theory]
    [InlineData(1000.0, true)]  // 1000 pt lines 1000 pt apart share no band (1000 > 900).
    [InlineData(800.0, false)]  // 800 pt apart they do, across the 0 pt line between them.
    public void TopToBottom_AnswersEveryPair_WhenSizesAlternateBetweenZeroAndAThousand(double step, bool reads)
    {
        // Top to bottom: a 1000 pt line, a 0 pt line half a step below it, the next 1000 pt line...
        // A 0 pt line is apart from every line not on its own baseline.
        const int pairs = 500;
        var topDown = new List<Line>();
        for (var i = 0; i < pairs; i++)
        {
            var baseline = 1_000_000 - (i * step);
            topDown.Add(new Line("LARGE", 72, baseline, Size: 1000));
            topDown.Add(new Line("zero", 72, baseline - (step / 2), Size: 0));
        }

        Line[] bottomUp = [.. Enumerable.Reverse(topDown)];

        var order = PdfReadingOrder.TopToBottom(Measure(bottomUp));

        if (reads)
            order.ShouldBe([.. Enumerable.Range(0, bottomUp.Length).Reverse()]);
        else
            order.ShouldBeNull();
    }

    [Fact]
    public void Read_MovesTheTextLinesAndTheMeasuredLines_ByTheSameOrder()
    {
        Line[] stream =
        [
            new("first body line", 72, 680),
            new("second body line", 72, 666),
            new("HEADING ONE", 72, 694, Size: 12),
        ];
        var lines = Measure(stream);

        var reading = PdfReadingOrder.Read(TextOf(stream), lines, upright: true);

        reading.Reordered.ShouldBeTrue();
        reading.Text.ShouldBe("HEADING ONE\nfirst body line\nsecond body line");
        reading.Lines.ShouldBe([lines[2], lines[0], lines[1]]);
    }

    [Fact]
    public void Read_KeepsACarriageReturnOutOfAReorderedPage()
    {
        Line[] stream = [new("body line", 72, 680), new("HEADING", 72, 694, Size: 12)];

        var reading = PdfReadingOrder.Read("body line\r\nHEADING", Measure(stream), upright: true);

        reading.Text.ShouldBe("HEADING\nbody line");
    }

    [Fact]
    public void Read_ReturnsThePageAsItIs_WhenItIsNotMeasured_NotUpright_OrAlreadyInOrder()
    {
        Line[] stream = [new("body line", 72, 680), new("HEADING", 72, 694, Size: 12)];
        var text = "body line\r\nHEADING";
        var lines = Measure(stream);

        // PdfPageLines.Read gives null for a page whose letters do not align with its text.
        var unmeasured = PdfReadingOrder.Read(text, lines: null, upright: true);
        unmeasured.Text.ShouldBeSameAs(text);
        unmeasured.Lines.ShouldBeNull();
        unmeasured.Reordered.ShouldBeFalse();

        var rotated = PdfReadingOrder.Read(text, lines, upright: false);
        rotated.Text.ShouldBeSameAs(text);
        rotated.Lines.ShouldBeSameAs(lines);
        rotated.Reordered.ShouldBeFalse();

        Line[] inOrder = [new("HEADING", 72, 694, Size: 12), new("body line", 72, 680)];
        var kept = PdfReadingOrder.Read("HEADING\r\nbody line", Measure(inOrder), upright: true);
        kept.Text.ShouldBe("HEADING\r\nbody line");
        kept.Reordered.ShouldBeFalse();
    }

    [Fact]
    public void Read_ReturnsThePageAsItIs_WhenTheLinesAreNotThisTextsLines()
    {
        Line[] stream = [new("body line", 72, 680), new("HEADING", 72, 694, Size: 12)];

        var reading = PdfReadingOrder.Read("one line only", Measure(stream), upright: true);

        reading.Text.ShouldBe("one line only");
        reading.Reordered.ShouldBeFalse();
    }
}
