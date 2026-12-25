using System.Reflection;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using static Jobbliggaren.Infrastructure.Resumes.Parsing.PdfPageLines;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2353 D4: the mirror of PdfPig 0.1.16's GetText line breaks, and its alignment.</summary>
public class PdfPageLinesTests
{
    private static GlyphBox Glyph(char c, double x, double baseline) =>
        new(c.ToString(), x, x + 5, baseline, 11);

    private static IEnumerable<GlyphBox> Word(string word, double x, double baseline) =>
        word.Select((c, i) => Glyph(c, x + i * 5, baseline));

    [Fact]
    public void TheMirrorIsWrittenAgainstPdfPig0116()
    {
        // The line-break test is copied from ContentOrderTextExtractor at tag v0.1.16. A package bump
        // must re-read it before this test is changed, or the join silently stops measuring.
        var version = typeof(UglyToad.PdfPig.PdfDocument).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

        version.ShouldMatch(@"^0\.1\.16(\+|$)");
    }

    [Fact]
    public void Align_GroupsLettersOnTwoBaselines_IntoTheTwoLinesOfTheText()
    {
        GlyphBox[] letters =
        [
            .. Word("led", 72, 700), Glyph(' ', 87, 700), .. Word("the", 92, 700),
            .. Word("team", 72, 686),
        ];

        var lines = Align(1, "led the\r\nteam", letters).ShouldNotBeNull();

        lines.Count.ShouldBe(2);
        lines[0].Words.Count.ShouldBe(2);
        lines[0].Left.ShouldBe(72);
        lines[0].Right.ShouldBe(107);
        lines[0].SpaceWidth.ShouldBe(5);
        lines[1].FirstWordWidth.ShouldBe(20);
        lines[1].SpaceWidth.ShouldBeNull();
    }

    [Fact]
    public void Align_GivesNoSpaceWidth_WhenALinesSmallestGapIsNotPositive()
    {
        GlyphBox[] letters = [.. Word("led", 72, 700), .. Word("the", 92, 700), .. Word("team", 106, 700)];

        Align(1, "led the team", letters).ShouldNotBeNull()[0].SpaceWidth.ShouldBeNull();
    }

    [Theory]
    [InlineData(690.9, "ab\ncd", 2)]
    [InlineData(691.1, "ab cd", 1)]
    public void Align_BreaksALineOnlyPastNineTenthsOfTheSmallerRoundedSize(double baseline, string text, int expected)
    {
        GlyphBox[] letters =
        [
            new("a", 72, 77, 700, 11), new("b", 77, 82, 700, 11),
            new("c", 92, 97, baseline, 10.4), new("d", 97, 102, baseline, 10.4),
        ];

        Align(1, text, letters).ShouldNotBeNull().Count.ShouldBe(expected);
    }

    [Fact]
    public void Align_NeverStartsALineAtASpace_AndComparesWithTheLastLetterThatIsNotOne()
    {
        GlyphBox[] letters = [Glyph('a', 72, 700), new(" ", 77, 82, 680, 11), Glyph('b', 82, 700)];

        Align(1, "a b", letters).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void Align_GivesALineTheBandOfItsLetters_TheirHighestAndLowestBaselineAndLargestRoundedSize()
    {
        GlyphBox[] letters =
        [
            new("a", 72, 77, 700, 10.4), new("b", 77, 82, 696, 11.6), new("c", 82, 87, 698, 9),
            new("d", 72, 77, 650, 11),
        ];

        var lines = Align(1, "abc\nd", letters).ShouldNotBeNull();

        lines[0].Band.ShouldBe(new BaselineBand(Top: 700, Bottom: 696, Size: 12));
        lines[1].Band.ShouldBe(new BaselineBand(Top: 650, Bottom: 650, Size: 11));
    }

    [Fact]
    public void Align_LeavesASpaceOutOfALinesBand()
    {
        // GetText never breaks a line at a space, whatever its baseline; it is not the line's own.
        GlyphBox[] letters = [Glyph('a', 72, 700), new(" ", 77, 82, 680, 30), Glyph('b', 82, 700)];

        Align(1, "a b", letters).ShouldNotBeNull()[0].Band
            .ShouldBe(new BaselineBand(Top: 700, Bottom: 700, Size: 11));
    }

    private static IReadOnlyList<PhysicalLine> OneLine() =>
        Align(1, "led the", [.. Word("led", 87, 700), Glyph(' ', 102, 700), .. Word("the", 107, 700)]).ShouldNotBeNull();

    // At 11 pt, with the text at x 87 on baseline 700.
    [Theory]
    [InlineData(75.7, 701.5, 78.7, 704.5, true)]    // Chrome's marker: 0.27 S, 8.25 pt from the text
    [InlineData(61.5, 700, 67.5, 706, true)]        // a larger dot, 19.5 pt from the text
    [InlineData(58, 700, 64, 706, false)]           // more than two type sizes away
    [InlineData(75.7, 708.2, 78.7, 711.2, false)]   // centred beside this line and the one above it
    [InlineData(75.7, 715, 78.7, 718, false)]       // on the line above
    [InlineData(75.7, 690, 78.7, 693, false)]       // on the line below
    [InlineData(76, 698, 78, 710, false)]           // an accent bar
    [InlineData(70, 699, 85, 700, false)]           // a rule
    [InlineData(70, 695, 84, 709, false)]           // an icon larger than the text
    [InlineData(90, 701.5, 93, 704.5, false)]       // behind the text
    [InlineData(double.NaN, 701.5, 78.7, 704.5, false)]
    [InlineData(double.NegativeInfinity, 701.5, 78.7, 704.5, false)]
    public void WithDrawnMarkers_ReadsAShapeAsAMarker_OnlyWhereOneStands(
        double left, double bottom, double right, double top, bool isMarker) =>
        WithDrawnMarkers(OneLine(), [new ShapeBox(left, bottom, right, top)])[0].HasDrawnMarker.ShouldBe(isMarker);

    [Fact]
    public void AFailureWhileReadingShapes_LeavesTheMeasuredLinesAsTheyWere()
    {
        static IEnumerable<ShapeBox> Broken()
        {
            yield return new ShapeBox(75.7, 701.5, 78.7, 704.5);
            throw new InvalidOperationException("a path PdfPig cannot measure");
        }

        var lines = OneLine();

        OrUnchanged(lines, l => WithDrawnMarkers(l, Broken())).ShouldBeSameAs(lines);
    }

    [Fact]
    public void APageWithMoreShapesThanACvDraws_IsReadWithoutDrawnMarkers()
    {
        var shapes = Enumerable.Repeat(new ShapeBox(75.7, 701.5, 78.7, 704.5), 1_000_001);

        WithDrawnMarkers(OneLine(), shapes)[0].HasDrawnMarker.ShouldBeFalse();
    }

    [Fact]
    public void OverlapsInX_HoldsOnlyWhenTheTwoExtentsIntersect()
    {
        var lines = Align(1, "ab\ncd\nef", [.. Word("ab", 72, 700), .. Word("cd", 80, 686), .. Word("ef", 82, 672)])
            .ShouldNotBeNull();

        lines[0].OverlapsInX(lines[1]).ShouldBeTrue();  // 72-82 and 80-90
        lines[0].OverlapsInX(lines[2]).ShouldBeFalse(); // 72-82 and 82-92 only touch
    }

    [Fact]
    public void Align_IsNull_WhenTheLettersHoldMoreThanTheLinesCharacters() =>
        Align(1, "ab", [.. Word("abc", 72, 700)]).ShouldBeNull();

    [Fact]
    public void Align_IsNull_WhenTheTextHasAnotherLineCountThanTheLetters() =>
        Align(1, "led the team", [.. Word("led", 72, 700), .. Word("team", 72, 686)]).ShouldBeNull();

    [Fact]
    public void Align_IsNull_WhenALinesCharactersDifferFromItsLetters() =>
        Align(1, "led\nteem", [.. Word("led", 72, 700), .. Word("team", 72, 686)]).ShouldBeNull();
}
