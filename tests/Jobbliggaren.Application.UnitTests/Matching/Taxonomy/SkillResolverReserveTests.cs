using System.Diagnostics;
using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Matching.Taxonomy;

// #2365, ADR 0210: what the reserve admits from a line that is no list of skills, over the embedded
// taxonomy. Every line is invented.
public class SkillResolverReserveTests
{
    private static readonly LocalTextAnalyzer Analyzer = new(new SnowballStemmer());

    private static readonly Lazy<SkillResolver> Resolver = new(() => new SkillResolver(new SkillTaxonomyIndex(Analyzer)));

    // "com" is a label, and the tokeniser splits an address into its parts.
    [Theory]
    [InlineData("anna.andersson@example.com")]
    [InlineData("E-post:anna@example.com")]
    [InlineData("exempel.com")]
    [InlineData("Se www.exempel.com.")]
    [InlineData("(exempel.com/anna)")]
    [InlineData("https://exempel.com/sql?java=1")]
    [InlineData("och/exempel.com")]
    [InlineData("anna@example .com")]
    public void AnAddress_GivesNothing(string line)
    {
        Resolver.Value.ResolveDetailed(["example com"], CancellationToken.None).ShouldNotBeEmpty();
        Labels(line).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Orderplockning åt exempel.com", new[] { "Orderplockning" })]
    [InlineData("anna@example.com, orderplockning", new[] { "Orderplockning" })]
    [InlineData("anna@example .com orderplockning", new[] { "Orderplockning" })]
    [InlineData("ASP.NET", new[] { "ASP.NET", "ASP.NET, programmeringsspråk" })]
    [InlineData("Node.js", new[] { "Node, exekveringsmiljö" })]
    public void WhatStandsBesideAnAddress_AndANameWrittenLikeOne_AreRead(string line, string[] expected) =>
        Labels(line).ShouldBe(expected);

    // "C#", "C++" and "C" share the lexeme "c".
    [Theory]
    [InlineData("C#", new[] { "C#", "C#, programmeringsspråk" })]
    [InlineData("- C#.", new[] { "C#", "C#, programmeringsspråk" })]
    [InlineData("C++", new[] { "C++", "C++, programmeringsspråk" })]
    [InlineData("C", new string[0])]
    [InlineData("B, C, CE", new string[0])]
    [InlineData("Utveckling i C#", new string[0])]
    [InlineData("Programmeringsspråk: C#", new string[0])]
    [InlineData("Modul 2", new string[0])]
    [InlineData("Körde truck på avdelning A", new string[0])]
    public void ALabelWithAOneCharacterLexeme_CountsOnlyAsWritten(string line, string[] expected) =>
        Labels(line).ShouldBe(expected);

    // In a running text a label of one lexeme counts only where it stands as written. By their stems these
    // words give Tårtor/Bakelser and baka, planera, boka, AV-teknik, Villkorad läkemedelsanvändning (ViLA),
    // MAN, RAD and Såg.
    [Theory]
    [InlineData("Dukade och bakade till caféet")]
    [InlineData("Planerade menyer efter säsong")]
    [InlineData("Bokade konferensrum")]
    [InlineData("Ansvarade för teknik och catering")]
    [InlineData("TEKNIKER")]
    [InlineData("Blöjbyten och vila")]
    [InlineData("Sålde bilar (Vi var tre)")]
    [InlineData("Man lärde sig en rad rutiner")]
    [InlineData("Såg till att godset kom i väg")]
    [InlineData("Jobbade natt. Såg till att godset kom i väg")]
    [InlineData("Ansvarade för detta: Såg till att godset kom i väg")]
    public void AnOrdinaryWordThatSharesAStemWithALabel_GivesNothing(string line) =>
        Labels(line).ShouldBeEmpty();

    [Theory]
    [InlineData("Ansvarade för egenkontroll enligt HACCP", new[] { "HACCP" })]
    [InlineData("Orderplockning i ett stort lager", new[] { "Orderplockning" })]
    [InlineData("Arbetade med orderplockning.", new[] { "Orderplockning" })]
    [InlineData("SQL i vardagen", new[] { "SQL", "SQL, frågespråk" })]
    [InlineData("Samarbetade med Java-utvecklare", new[] { "Java, programmeringsspråk" })]
    [InlineData("Vana vid (Java/PostgreSQL)", new[] { "Java, programmeringsspråk", "PostgreSQL", "PostgreSQL, databashanterare" })]
    [InlineData("Bakade bröd varje morgon", new[] { "baka bröd" })]
    public void ALabelThatStandsInTheText_AndALabelOfSeveralWords_AreRead(string line, string[] expected) =>
        Labels(line).Distinct().ShouldBe(expected);

    // #2368, ADR 0213: a surface of our own additions counts in a text where it stands as written, and nowhere else.
    [Theory]
    [InlineData("Utvecklade tjänster i .NET och Azure", new[] { ".NET", "Windows Azure, molnplattform" })]
    [InlineData("Arbetade i ett agile team med Excel.", new[] { "MS Excel" })]
    [InlineData("I excel at teamwork and react quickly", new string[0])]
    [InlineData("Byggde pipelines i Azure DevOps", new[] { "DevOps" })]
    [InlineData("Arbetade agilt i teamet", new[] { "Agila arbetsmetoder" })]
    [InlineData("Byggde tjänster i .NET och ASP.NET, se foretag.net", new[] { ".NET", "ASP.NET", "ASP.NET, programmeringsspråk" })]
    [InlineData("Se foretag.net", new string[0])]
    [InlineData("Skrev till anna@foretag .net om lagret", new string[0])]
    [InlineData("excel anna@exempel.se", new string[0])]
    [InlineData("Excel anna@exempel.se", new[] { "MS Excel" })]
    // A lone word between two commas is an item of its own, and it is still a word of the sentence.
    [InlineData("Able to plan, react, and excel under pressure", new string[0])]
    [InlineData("Flexible, agile, reliable", new string[0])]
    [InlineData("Byggde i React, Excel, Agile, kubernetes", new[] { "Agila arbetsmetoder", "Kubernetes", "MS Excel", "React" })]
    public void AnAddition_CountsWhereItStandsAsWritten(string line, string[] expected) =>
        Labels(line).ShouldBe(expected);

    // "ansvara för kassa" needs both of its lexemes from one item.
    [Theory]
    [InlineData("Ansvarade för kassa i butiken", new[] { "ansvara för kassa" })]
    [InlineData("Ansvarade för butiken, kassa", new string[0])]
    [InlineData("Ansvarade för butiken\nkassa", new string[0])]
    public void NothingIsMatchedAcrossTwoItems(string line, string[] expected) => Labels(line).ShouldBe(expected);

    [Fact]
    public void NothingIsMatchedAcrossTwoLines() =>
        Resolver.Value.ResolveReserve(["Ansvarade för butiken", "kassa"], CancellationToken.None).ShouldBeEmpty();

    [Fact]
    public void ACancelledRead_Stops() =>
        Should.Throw<OperationCanceledException>(
            () => Resolver.Value.ResolveReserve(["Orderplockning"], new CancellationToken(canceled: true)));

    // The cost is linear in the content: each item is analysed once, on its own, whatever stands beside it.
    [Fact]
    public void TwiceTheContent_IsTwiceTheTextAnalysed()
    {
        var counting = new CountingAnalyzer(Analyzer);
        var resolver = new SkillResolver(new SkillTaxonomyIndex(counting));
        resolver.ResolveReserve(["Orderplockning"], CancellationToken.None);

        int Analysed(int lines)
        {
            counting.Characters = 0;
            resolver.ResolveReserve(Text(lines), CancellationToken.None);
            return counting.Characters;
        }

        var once = Analysed(200);

        once.ShouldBeGreaterThan(0);
        Analysed(400).ShouldBe(2 * once);
        Analysed(800).ShouldBe(4 * once);
    }

    // The measurement in ADR 0210, run by hand (--explicit on): the wall time as the content doubles.
    [Fact(Explicit = true)]
    public void Measure_TheWallTimeAsTheContentDoubles()
    {
        var output = TestContext.Current.TestOutputHelper.ShouldNotBeNull();
        Resolver.Value.ResolveReserve(Text(2_000), CancellationToken.None);

        foreach (var lines in new[] { 1_250, 2_500, 5_000, 10_000 })
        {
            var line = string.Join(' ', Text(lines));
            foreach (var (shape, text) in new (string, List<string>)[]
            {
                ("many lines", Text(lines)),
                ("one line", [line]),
                ("one item", [new string([.. line.Where(c => char.IsLetter(c) || c == ' ')])]),
                ("one dotted word", [string.Concat(Enumerable.Repeat("a1.", line.Length / 3))]),
                ("two-letter items", [string.Concat(Enumerable.Repeat("ab,el,", line.Length / 6))]),
                ("two-letter words", [string.Concat(Enumerable.Repeat("ab el ", line.Length / 6))]),
                ("one word of labels", [string.Concat(Enumerable.Repeat("asp.net/", line.Length / 8))]),
            })
            {
                var runs = Enumerable.Range(0, 5).Select(_ =>
                {
                    var clock = Stopwatch.StartNew();
                    Resolver.Value.ResolveReserve(text, CancellationToken.None);
                    return clock.Elapsed.TotalMilliseconds;
                }).Order().ToList();
                output.WriteLine(FormattableString.Invariant(
                    $"{shape}: {text.Sum(line => line.Length + 1)} characters, median {runs[2]:F0} ms"));
            }
        }
    }

    private static List<string> Text(int lines) =>
        [.. Enumerable.Range(0, lines).Select(i => (i % 4) switch
        {
            0 => "Ansvarade för kassa och kundservice i butiken, inventering och skyltning vid säsongsbyten",
            1 => "Byggde tjänster i Java och Python mot PostgreSQL, med drift i Docker och övervakning",
            2 => "Undervisning i matematik och svenska som andraspråk, planering och dokumentation",
            _ => "Svetsning med TIG och MAG, underhåll av maskiner i lager samt kontakt anna@example.com",
        })];

    private static List<string> Labels(string line) =>
        [.. Resolver.Value.ResolveReserve([line], CancellationToken.None).Select(s => s.Label).Order(StringComparer.Ordinal)];

    private sealed class CountingAnalyzer(LocalTextAnalyzer inner) : ITextAnalyzer
    {
        public int Characters { get; set; }

        public IReadOnlyList<string> ToLexemes(string text, TextLanguage language)
        {
            Characters += text.Length;
            return inner.ToLexemes(text, language);
        }
    }
}
