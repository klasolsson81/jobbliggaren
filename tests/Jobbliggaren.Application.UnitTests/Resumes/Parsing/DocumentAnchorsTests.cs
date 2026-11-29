using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2345 (dotnet-architect 2026-11-29): EntryBoundaries.DocumentAnchors answers in constant time what
// FirstEntryStart and Split's walk answer on a materialised block. The differential reads every block
// of generated documents both ways, with and without a substituted first line. Every line is synthetic.
public class DocumentAnchorsTests
{
    private static readonly EntryVocabulary Vocabulary = EntryVocabulary.WithoutPlaces(CvParsingLexiconFixture.Load());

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
        for (var document = 0; document < 300; document++)
        {
            var lines = Enumerable.Range(0, random.Next(0, 13)).Select(_ => Pool[random.Next(Pool.Length)]).ToArray();
            var anchors = new EntryBoundaries.DocumentAnchors(lines, Vocabulary);

            for (var start = 0; start <= lines.Length; start++)
            {
                for (var end = start; end <= lines.Length; end++)
                {
                    Compare(anchors, lines, new EntryBoundaries.AnchorBlock(start, end, null));
                    if (start < end)
                        Compare(anchors, lines, new EntryBoundaries.AnchorBlock(start, end, Heads[random.Next(Heads.Length)]));
                    compared++;
                }
            }
        }

        compared.ShouldBeGreaterThan(5_000, "the generator produced too few blocks to compare");
    }

    [Fact]
    public void DocumentAnchors_OnABlockOutsideTheDocument_Throws()
    {
        var anchors = new EntryBoundaries.DocumentAnchors(["2020 – 2023"], Vocabulary);

        Should.Throw<ArgumentOutOfRangeException>(() => anchors.FirstEntryStart(new EntryBoundaries.AnchorBlock(0, 2, null)));
    }

    private static void Compare(EntryBoundaries.DocumentAnchors anchors, string[] lines, EntryBoundaries.AnchorBlock block)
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
        anchors.AnchorCountUpTo(block, 0).ShouldBe(0, label);
    }
}
