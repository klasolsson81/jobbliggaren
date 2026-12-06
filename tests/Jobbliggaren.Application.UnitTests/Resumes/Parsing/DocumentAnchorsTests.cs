using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2345 (dotnet-architect 2026-11-29): EntryBoundaries.DocumentAnchors answers in constant time what
// FirstEntryStart and Split's walk answer on a materialised block. The differential reads every block
// of generated documents both ways, with and without a substituted first line. Every line is synthetic.
public class DocumentAnchorsTests
{
    private static readonly CvParsingLexiconData Lexicon = CvParsingLexiconFixture.Load();
    private static readonly EntryVocabulary Vocabulary = EntryVocabulary.WithoutPlaces(Lexicon);

    // Lines of every shape the anchor reading tells apart: range rows and date-only lines, complete,
    // dated, one-field and lower-case headers, organisation and comma lines, prose, list items, a colon
    // line, an over-long line and blanks.
    private static readonly string[] Pool =
    [
        "", "", "",
        "2020 – 2023", "01/2019 - 12/2020", "2018", "2015 – nu",
        "Testledare — Kund Ett AB", "Testare — Exempelbolaget", "Utvecklare, Fiktiva Konsult AB",
        "Testledare — Kund Ett AB 2020 – 2023", "Testare — Exempel 2017 – 2020", "Konsult 2018 – 2019",
        "testare — kund två", "Testledare", "Kund Ett AB", "Exempel AB, Göteborg",
        "Ledde testarbetet.", "Skrev testfall för en påhittad tjänst", "- Automatiserade tester",
        "• Ansvarade för releaser 2019 - 2020", "Ansvar:", new string('x', 130),
    ];

    private static readonly string[] Heads =
        ["Testledare — Kund Ett AB 2020 – 2023", "Testledare — Kund Ett AB", "Testledare", "Ledde testarbetet.", "2020 – 2023", "2019"];

    [Fact]
    public void DocumentAnchors_OnEveryBlockOfGeneratedDocuments_MatchesTheMaterialisedReading()
    {
        var random = new Random(2345);
        var compared = 0;
        var withTwoAnchors = 0;
        for (var document = 0; document < 300; document++)
        {
            var lines = Enumerable.Range(0, random.Next(0, 13)).Select(_ => Pool[random.Next(Pool.Length)]).ToArray();
            var anchors = new EntryBoundaries.DocumentAnchors(lines, Lexicon);

            for (var start = 0; start <= lines.Length; start++)
            {
                for (var end = start; end <= lines.Length; end++)
                {
                    withTwoAnchors += Compare(anchors, lines, new EntryBoundaries.AnchorBlock(start, end, null));
                    if (start < end)
                        withTwoAnchors += Compare(anchors, lines, new EntryBoundaries.AnchorBlock(start, end, Heads[random.Next(Heads.Length)]));
                    compared++;
                }
            }
        }

        compared.ShouldBeGreaterThan(5_000, "the generator produced too few blocks to compare");
        withTwoAnchors.ShouldBeGreaterThan(300, "the generator produced too few blocks that reach the walk");
    }

    // Declared unreachable (AGENTS.md §5 Tests:): CvHeadingDetector builds every block inside the
    // document, so this asserts only that the guard refuses one outside it, and that its message carries
    // no CV text.
    [Fact]
    public void DocumentAnchors_OnABlockOutsideTheDocument_ThrowsWithNoTextOfTheBlock()
    {
        var anchors = new EntryBoundaries.DocumentAnchors(["2020 – 2023"], Lexicon);

        var thrown = Should.Throw<ArgumentOutOfRangeException>(
            () => anchors.FirstEntryStart(new EntryBoundaries.AnchorBlock(0, 2, "Testledare — Kund Ett AB")));

        thrown.Message.ShouldNotContain("Testledare");
        thrown.Message.ShouldNotContain("Kund Ett");
    }

    // #2345, round 1 (dotnet-architect's Kritiskt, security-auditor's Major 1): stacked candidates share
    // one window, and its long line is handed to the anchor reading a fixed number of times whatever
    // the number of candidates and whatever the line's length. A year-shaped filler defeats the regex's
    // vectorised start search, so it is the costly form.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Detect_StackedColonCandidatesOverALongLine_HandTheLongLineOverAFixedNumberOfTimes(bool yearFiller)
    {
        var (atK, longAtK) = HandOffs(StackedOverALongLine(500, 4_000, yearFiller));
        var (at2K, longAt2K) = HandOffs(StackedOverALongLine(1_000, 4_000, yearFiller));
        var (at2L, longAt2L) = HandOffs(StackedOverALongLine(500, 8_000, yearFiller));

        longAtK.ShouldBeGreaterThan(0);
        longAt2K.ShouldBe(longAtK);
        longAt2L.ShouldBe(longAtK);
        new[] { atK, at2K, at2L }.ShouldAllBe(most => most <= 16);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Detect_StackedInlineCandidatesOverALongLine_HandTheLongLineOverAFixedNumberOfTimes(bool yearFiller)
    {
        var (atK, longAtK) = HandOffs(InlineStackedOverALongLine(500, 4_000, yearFiller));
        var (at2K, longAt2K) = HandOffs(InlineStackedOverALongLine(1_000, 4_000, yearFiller));

        longAtK.ShouldBeGreaterThan(0);
        longAt2K.ShouldBe(longAtK);
        new[] { atK, at2K }.ShouldAllBe(most => most <= 16);
    }

    // #2365 (ADR 0195 D8): a list candidate asks for the first entry below it, so stacked ones share
    // the window as stacked colon candidates do.
    [Theory]
    [InlineData("Kompetenser: C#", false)]
    [InlineData("Kompetenser: C#", true)]
    [InlineData("K O M P E T E N S E R|2019", false)]
    [InlineData("K O M P E T E N S E R|2019", true)]
    public void Detect_StackedListCandidatesOverALongLine_HandTheLongLineOverAFixedNumberOfTimes(string candidate, bool yearFiller)
    {
        var (atK, longAtK) = HandOffs(ListStackedOverALongLine(candidate, 500, 4_000, yearFiller));
        var (at2K, longAt2K) = HandOffs(ListStackedOverALongLine(candidate, 1_000, 4_000, yearFiller));
        var (at2L, longAt2L) = HandOffs(ListStackedOverALongLine(candidate, 500, 8_000, yearFiller));

        longAtK.ShouldBeGreaterThan(0);
        longAt2K.ShouldBe(longAtK);
        longAt2L.ShouldBe(longAtK);
        new[] { atK, at2K, at2L }.ShouldAllBe(most => most <= 16);
    }

    // The most any line was handed over, and how often the long line (the last but three) was.
    private static (int Most, int LongLine) HandOffs(string[] lines)
    {
        CvHeadingDetector.Detect(lines, Lexicon, out var anchors);
        anchors.ShouldNotBeNull();

        var longLine = lines.Length - 4;
        return (Enumerable.Range(0, lines.Length).Max(anchors.HandOffs), anchors.HandOffs(longLine));
    }

    private static string Filler(int length, bool yearFiller) => yearFiller
        ? string.Concat(Enumerable.Repeat("2020 ", length / 5)) + "x"
        : new string('a', length);

    private static string[] StackedOverALongLine(int candidates, int length, bool yearFiller) =>
        ["Erfarenhet", .. Enumerable.Repeat("Projekt:", candidates), Filler(length, yearFiller),
            "Testare — Exempel AB", "2020 – 2023", "Ledde testarbetet."];

    // The dated job above the stack is what lets D8 read past its first row. A bar parts a candidate
    // from the line stacked with it.
    private static string[] ListStackedOverALongLine(string candidate, int candidates, int length, bool yearFiller) =>
        ["Erfarenhet", "Testledare — Kund Ett AB 2019 – 2020",
            .. Enumerable.Repeat(candidate.Split('|'), candidates).SelectMany(stacked => stacked),
            Filler(length, yearFiller), "Testare — Exempel AB", "2020 – 2023", "Ledde testarbetet."];

    private static string[] InlineStackedOverALongLine(int candidates, int length, bool yearFiller) =>
        ["Testa Testsson", .. Enumerable.Repeat("Erfarenhet: Testledare", candidates), Filler(length, yearFiller),
            "Testare — Exempel AB", "2020 – 2023", "Ledde testarbetet."];

    // Returns 1 when the block holds at least two anchors, so the caller can count the walk's reach.
    private static int Compare(EntryBoundaries.DocumentAnchors anchors, string[] lines, EntryBoundaries.AnchorBlock block)
    {
        List<CvLine> materialised =
        [
            .. lines.Skip(block.Start).Take(block.End - block.Start)
                .Select((text, i) => new CvLine(i == 0 && block.Head is { } head ? head : text, CvLineProvenance.Unmeasured)),
        ];
        var label = $"[{string.Join(" | ", lines)}] block {block}";

        var expectedStart = EntryBoundaries.FirstEntryStart(materialised, excludedName: null, Vocabulary);
        anchors.FirstEntryStart(block).ShouldBe(expectedStart is { } start ? block.Start + start : null, label);

        var expectedCount = EntryBoundaries.Split(materialised, excludedName: null, Vocabulary)?.Entries.Count ?? 0;
        anchors.AnchorCountUpTo(block, int.MaxValue).ShouldBe(expectedCount, label);
        anchors.AnchorCountUpTo(block, 2).ShouldBe(Math.Min(expectedCount, 2), label);

        // Declared unreachable (AGENTS.md §5 Tests:): the detector asks only for its two confirming
        // anchors. A limit of none degrades to no anchor read.
        anchors.AnchorCountUpTo(block, 0).ShouldBe(0, label);

        return expectedCount >= 2 ? 1 : 0;
    }
}
