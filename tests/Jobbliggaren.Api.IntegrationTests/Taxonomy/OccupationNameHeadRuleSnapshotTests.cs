using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Taxonomy;

/// <summary>
/// #2367: the premises of the head rule, read on every mapped occupation name of the committed snapshot
/// through <see cref="OccupationNameOracle"/>. Each test lists the names that break its premise, so a
/// snapshot refresh that brings a new name convention fails by name.
/// </summary>
public sealed class OccupationNameHeadRuleSnapshotTests
{
    private static readonly OccupationNameHeadRule Rule = OccupationNameHeadRuleLoader.Load();

    private static readonly LocalTextAnalyzer Analyzer = new(new SnowballStemmer());

    private static async Task<List<(string Name, IReadOnlyList<string> Heads)>> ReadEveryNameAsync()
    {
        var oracle = await OccupationNameOracle.LoadAsync();
        oracle.Names.ShouldNotBeEmpty();
        return [.. oracle.Names.Select(name => (name.NameLabel, Rule.HeadsOf(name.NameLabel)))];
    }

    [Fact]
    public async Task EveryMappedName_HasAHead()
    {
        var names = await ReadEveryNameAsync();

        names.Where(n => n.Heads.Count == 0).Select(n => n.Name).ShouldBeEmpty();
    }

    [Fact]
    public async Task EveryAlternative_HasAHead()
    {
        var names = await ReadEveryNameAsync();

        names
            .Where(n => n.Heads.Count != 1 + Enumerable.Range(0, n.Name.Length)
                .Count(i => n.Name[i] == '/' && (i + 1 == n.Name.Length || !char.IsLower(n.Name[i + 1]))))
            .Select(n => n.Name)
            .ShouldBeEmpty();
    }

    // A head with no lexeme admits nothing, so its alternative could never be reached by the stemmed pass.
    [Fact]
    public async Task EveryHead_HasALexeme()
    {
        var names = await ReadEveryNameAsync();

        names
            .Where(n => n.Heads.Any(head => Analyzer.ToLexemes(head, TextLanguage.Swedish).Count == 0))
            .Select(n => n.Name)
            .ShouldBeEmpty();
    }

    // An alternative opens with a capital or a digit. A head that opens with a lowercase letter is the
    // tail of a list ("camping/stugby") read as an occupation of its own.
    [Fact]
    public async Task EveryHead_OpensWithAnUppercaseLetterOrADigit()
    {
        var names = await ReadEveryNameAsync();

        names
            .Where(n => n.Heads.Any(head => !char.IsUpper(head[0]) && !char.IsDigit(head[0])))
            .Select(n => n.Name)
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task NoHead_HoldsAQualifier()
    {
        var names = await ReadEveryNameAsync();

        names
            .Where(n => n.Heads.Any(head =>
                head.Contains(',') || head.Contains('(') || head.Contains(": ", StringComparison.Ordinal)))
            .Select(n => n.Name)
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task ASlashLeftInAHead_IsFollowedByALowercaseLetter()
    {
        var names = await ReadEveryNameAsync();

        names
            .Where(n => n.Heads.Any(head => Enumerable.Range(0, head.Length)
                .Any(i => head[i] == '/' && (i + 1 == head.Length || !char.IsLower(head[i + 1])))))
            .Select(n => n.Name)
            .ShouldBeEmpty();
    }
}
