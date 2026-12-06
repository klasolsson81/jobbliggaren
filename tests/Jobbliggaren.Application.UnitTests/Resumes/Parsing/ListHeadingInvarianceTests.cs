using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2365 PR 2 (dotnet-architect V4, senior-cto-advisor 2026-12-06, "PR 2 — what must not change").
// The same line with an "x" for the last letter of its heading word is as dated and as much an
// entry header as the line it stands for, and holds no heading word. Every fixture is synthetic.
public class ListHeadingInvarianceTests
{
    private static readonly CvParsingLexiconData Lexicon = CvParsingLexiconFixture.Load();

    private const string JobOne = "Testledare — Kund Ett AB 2020 – 2023";
    private const string JobTwo = "Testare — Kund Två AB 2017 – 2020";
    private const string JobThree = "Utvecklare — Kund Tre AB 2014 – 2017";

    private static readonly Dictionary<string, string> WithoutItsHeadingWord = new(StringComparer.Ordinal)
    {
        ["Kompetenser: C#, SQL"] = "Kompetensx: C#, SQL",
        ["Språk: Svenska, Engelska"] = "Språx: Svenska, Engelska",
        ["Kompetenser: Testare — Kund Två AB 2017 – 2020"] = "Kompetensx: Testare — Kund Två AB 2017 – 2020",
        ["● KOMPETENSER"] = "● KOMPETENSX",
        ["3. Kompetenser"] = "3. Kompetensx",
        ["K O M P E T E N S E R"] = "K O M P E T E N S E X",
        ["Kompetenser (urval)"] = "Kompetensx (urval)",
        ["SPRÅK / LANGUAGES"] = "SPRÅX / LANGUAGEX",
    };

    private static readonly string[] OtherLines =
    [
        "", "", "",
        "Erfarenhet", "Utbildning", "Profil", "Kompetenser", "Projekt",
        "Uppdrag:", "Kurser:", "Kompetenser:",
        "Erfarenhet: 2019 – 2020", "Erfarenhet: " + JobOne, "Utbildning: se nedan",
        JobOne, JobOne, "Testare — Kund Två AB", "2017 – 2020", "Utvecklare — Kund Tre AB 2014 – 2017",
        "Skrev testfall.", "Byggde en testrigg", "- Testade en påhittad tjänst", "● Byggde en testrigg", "C#, SQL",
    ];

    private static HeadingReading Detect(string[] lines) => CvHeadingDetector.Detect(lines, Lexicon);

    private static (int Line, ParsedSectionKind? Kind, string? FreeId, string Matched) Key(DetectedHeading heading) =>
        (heading.Line, heading.Kind, heading.FreeId, heading.Matched);

    // The property, over generated documents: up to the first list candidate that is read as a heading,
    // every heading is the one the document has without its list candidates, and every label it has
    // without them ends where it ends with them. A candidate that is read as a label only adds a scope.
    [Fact]
    public void Detect_GeneratedDocuments_ReadEveryOtherLineAsWithoutTheirListCandidates()
    {
        var random = new Random(2365);
        string[] candidates = [.. WithoutItsHeadingWord.Keys];
        var asHeading = 0;
        var asLabel = 0;
        var asContent = 0;

        for (var document = 0; document < 30_000; document++)
        {
            var lines = new string[random.Next(3, 13)];
            lines[0] = random.Next(3) == 0 ? "Utbildning" : "Erfarenhet";
            for (var i = 1; i < lines.Length; i++)
            {
                lines[i] = random.Next(4) == 0
                    ? candidates[random.Next(candidates.Length)]
                    : OtherLines[random.Next(OtherLines.Length)];
            }

            var without = Neutralised(lines, out var neutralised);
            var reading = Detect(lines);
            var readingWithout = Detect(without);
            var text = string.Join(" | ", lines);

            var firstHeading = reading.Headings.Where(h => neutralised.Contains(h.Line)).Select(h => h.Line)
                .DefaultIfEmpty(lines.Length).First();

            reading.Headings.Where(h => h.Line < firstHeading).Select(Key)
                .ShouldBe(readingWithout.Headings.Where(h => h.Line < firstHeading).Select(Key), text);

            foreach (var label in readingWithout.Labels.Where(l => l.Line < firstHeading))
            {
                reading.Labels.ShouldContain(l => l.Line <= label.Line && l.EndLine == label.EndLine, text);
            }

            asHeading += firstHeading < lines.Length ? 1 : 0;
            asLabel += reading.Labels.Count(l => neutralised.Contains(l.Line));
            asContent += neutralised.Count(line => line < firstHeading && reading.Labels.All(l => l.Line != line));
        }

        asHeading.ShouldBeGreaterThan(2_000, "the generator produced too few list candidates read as a heading");
        asLabel.ShouldBeGreaterThan(1_000, "the generator produced too few list candidates read as a label");
        asContent.ShouldBeGreaterThan(5_000, "the generator produced too few list candidates kept as content");
    }

    // Each row of D8 that keeps the line, and each of row 3's guards: the document reads exactly as it
    // does with the line's heading word taken away, headings and labels alike.
    [Theory]
    // Row 1: no dated line above it in the section.
    [InlineData("Erfarenhet|Kompetenser: C#, SQL|" + JobOne)]
    [InlineData("Erfarenhet|● KOMPETENSER|C#|" + JobOne)]
    // Row 2: its own line is dated.
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser: Testare — Kund Två AB 2017 – 2020")]
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser: Testare — Kund Två AB 2017 – 2020|Utvecklare — Kund Tre AB 2014 – 2017")]
    // Row 3's guards: a sentence in the block, and the same kind above it in the section.
    [InlineData("Erfarenhet|" + JobOne + "|" + JobTwo + "|Kompetenser: C#, SQL|Ledde teamets testarbete.")]
    [InlineData("Erfarenhet|" + JobOne + "|" + JobTwo + "|K O M P E T E N S E R|C#|Trivs i team!")]
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser: C#|" + JobTwo + "|Kompetenser: C#, SQL")]
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser: C#|" + JobTwo + "|3. Kompetenser|SQL")]
    // The same kind above it, with a label of another field between the two.
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser: C#|" + JobTwo + "|Uppdrag:|Byggde en testrigg|" + JobThree + "|Kompetenser: C#, SQL")]
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser: C#|" + JobTwo + "|● SPRÅK|Svenska|" + JobThree + "|Kompetenser: C#, SQL")]
    [InlineData("Erfarenhet|" + JobOne + "|3. Kompetenser|C#|" + JobTwo + "|Projekt:|Ett urval av mina projekt.|" + JobThree + "|3. Kompetenser|SQL")]
    [InlineData("Erfarenhet|" + JobOne + "|3. Kompetenser|C#|" + JobTwo + "|Uppdrag:|Byggde en testrigg|" + JobThree + "|3. Kompetenser|SQL")]
    [InlineData("Erfarenhet|" + JobOne + "|Språk: Engelska|" + JobTwo + "|Uppdrag:|Byggde en testrigg|" + JobThree + "|Språk: Svenska, Engelska")]
    // The same kind above it as a whole-line heading written with a colon.
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser:|C#|" + JobTwo + "|Kompetenser: C#, SQL")]
    // Row 5: a dated line below it and no entry to read.
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser: C#, SQL|2019 – 2020")]
    [InlineData("Erfarenhet|" + JobOne + "|Kompetenser (urval)|C#|2019 – 2020")]
    public void Detect_ListCandidateThatD8KeepsAsContent_ReadsAsTheLineWithoutItsHeadingWord(string document)
    {
        var lines = document.Split('|');
        var last = Array.FindLastIndex(lines, WithoutItsHeadingWord.ContainsKey);
        string[] without = [.. lines.Select((line, i) => i == last ? WithoutItsHeadingWord[line] : line)];

        var reading = Detect(lines);
        var readingWithout = Detect(without);

        reading.Headings.Select(Key).ShouldBe(readingWithout.Headings.Select(Key));
        reading.Labels.ShouldBe(readingWithout.Labels);
    }

    // A decorated line is a list candidate wherever it stands; an inline one only with text directly
    // above it, because at a boundary it is the heading it was before #2365.
    private static string[] Neutralised(string[] lines, out HashSet<int> neutralised)
    {
        neutralised = [];
        var without = (string[])lines.Clone();
        for (var i = 0; i < lines.Length; i++)
        {
            if (!WithoutItsHeadingWord.TryGetValue(lines[i], out var neutral))
                continue;

            var inline = lines[i].Contains(':', StringComparison.Ordinal);
            if (inline && (i == 0 || lines[i - 1].Length == 0))
                continue;

            without[i] = neutral;
            neutralised.Add(i);
        }

        return without;
    }
}
