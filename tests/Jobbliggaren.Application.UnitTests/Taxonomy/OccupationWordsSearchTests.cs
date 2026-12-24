using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2213 (ADR 0180 Amendment 2026-12-24): what the taxonomy's words add to the occupation search, over the
/// real snapshot. The user chooses here, so a word may show every group it is filed under.
/// </summary>
public sealed class OccupationWordsSearchTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("lastbilschaufför", "Lastbilsförare m.fl.")]
    [InlineData("Lokalvårdare", "Städare")]
    [InlineData("webbutvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("webb-utvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("software engineer", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("frontendutvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    public async Task AWord_FindsItsGroupFirst_AndTheRowNamesTheOccupationsItIsFiledUnder(string query, string group)
    {
        var row = (await SearchAsync(query)).Rows[0];

        row.Kind.ShouldBe(OccupationSearchRowKind.Group);
        row.GroupLabel.ShouldBe(group);
        row.MatchedNames.ShouldNotBeEmpty();
        row.ExactMatch.ShouldBeFalse();
    }

    [Fact]
    public async Task AWordOfSeveralGroups_ShowsEachOfThem() =>
        (await SearchAsync("chaufför")).Rows.Select(r => r.GroupLabel).ShouldBe(
            ["Lastbilsförare m.fl.", "Taxiförare m.fl.", "Övriga bil-, motorcykel- och cykelförare"]);

    // The row is there while the user types, and an answer the names give is never padded with words.
    [Fact]
    public async Task TheStartOfAWord_AnswersOnlyWhenNothingElseDoes()
    {
        (await SearchAsync("lastbilschauf")).Rows.ShouldHaveSingleItem().GroupLabel.ShouldBe("Lastbilsförare m.fl.");

        var withoutWords = await SearchWithoutWordsAsync("lastbil");
        withoutWords.TotalRows.ShouldBeGreaterThan(0);
        ShapeOf(await SearchAsync("lastbil")).ShouldBe(ShapeOf(withoutWords));
    }

    // "Montör" is filed under one group and is in use in many, so what the query itself hits goes first.
    [Fact]
    public async Task ARefusedWord_IsStillFound_AfterEveryRowTheQueryHit()
    {
        var before = await SearchWithoutWordsAsync("montör");
        var after = await SearchAsync("montör");

        after.TotalRows.ShouldBe(before.TotalRows + 1);
        after.Rows.Take(before.TotalRows).Select(r => r.GroupLabel ?? r.HeadWord)
            .ShouldBe(before.Rows.Select(r => r.GroupLabel ?? r.HeadWord));
        after.Rows[^1].GroupLabel.ShouldBe("Övriga servicearbetare");
    }

    // The frozen map holds 26 names of v30 that the snapshot does not. A word filed under one reaches the
    // group, and no row carries an id the picker has no label for.
    [Fact]
    public async Task AWordFiledUnderANameTheSnapshotLacks_AnswersWithTheGroupItself()
    {
        var row = (await SearchAsync("teknisk säljare")).Rows.ShouldHaveSingleItem();

        row.GroupLabel.ShouldBe("Företagssäljare");
        row.LabelHit.ShouldBeTrue();
        row.MatchedNames.ShouldBeEmpty();
    }

    [Fact]
    public async Task EveryWordTypedInFull_ReachesEveryGroupAndNameItIsFiledUnder()
    {
        var failures = new List<string>();
        var words = (await SnapshotOccupations.Index.GetAsync(Ct)).Words.Values;
        words.Length.ShouldBeGreaterThan(10_000);

        foreach (var word in words)
        {
            var rows = (await SearchAsync(word.Word)).Rows;
            var groups = GroupsOf(rows);
            var names = rows.SelectMany(r => r.MatchedNames.Select(m => m.OccupationNameConceptId)
                    .Concat(r.Variants.Select(v => v.OccupationNameConceptId)))
                .ToHashSet(StringComparer.Ordinal);
            if (!word.Groups.All(g => groups.Contains(g.ConceptId)) || !word.Names.All(n => names.Contains(n.ConceptId)))
                failures.Add(word.Word);
        }

        failures.ShouldBeEmpty();
    }

    // #2199: a search for a religious office is never kept as a recent search. The gate reads the ids the user
    // ticked, so every id a word brings must be one it knows, whichever part of the row was picked.
    [Fact]
    public async Task WhateverIsPickedUnderAReligiousWord_IsRefusedByTheRecentSearchGate()
    {
        var gate = new ReligiousOccupations(OccupationNameLineageLoader.Load(), TaxonomySnapshotLoader.Load());
        var words = (await SnapshotOccupations.Index.GetAsync(Ct)).Words.Values
            .Where(w => w.Groups.Any(g => ReligiousOccupationGroups.ConceptIds.Contains(g.ConceptId)))
            .ToList();
        words.Count.ShouldBeGreaterThan(20);

        foreach (var word in words)
        {
            var rows = (await SearchAsync(word.Word)).Rows;
            GroupsOf(rows).ShouldContain(g => ReligiousOccupationGroups.ConceptIds.Contains(g), word.Word);

            foreach (var row in rows.Where(r => r.GroupConceptId is not null && ReligiousOccupationGroups.ConceptIds.Contains(r.GroupConceptId)))
            {
                gate.AreSingledOutBy([row.GroupConceptId!], []).ShouldBeTrue(word.Word);
                foreach (var name in row.MatchedNames)
                    gate.AreSingledOutBy([], [name.OccupationNameConceptId]).ShouldBeTrue(name.NameLabel);
            }
            foreach (var variant in rows.SelectMany(r => r.Variants)
                         .Where(v => ReligiousOccupationGroups.ConceptIds.Contains(v.GroupConceptId)))
            {
                gate.AreSingledOutBy([variant.GroupConceptId], []).ShouldBeTrue(variant.NameLabel);
                gate.AreSingledOutBy([], [variant.OccupationNameConceptId]).ShouldBeTrue(variant.NameLabel);
            }
        }
    }

    private static HashSet<string> GroupsOf(IReadOnlyList<OccupationSearchRow> rows) =>
        rows.Where(r => r.GroupConceptId is not null).Select(r => r.GroupConceptId!)
            .Concat(rows.SelectMany(r => r.Variants).Select(v => v.GroupConceptId))
            .ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> ShapeOf(OccupationSearchResult result) =>
        result.Rows.Select(r =>
            $"{r.GroupLabel ?? r.HeadWord}: {string.Join(", ", r.MatchedNames.Select(m => m.NameLabel).Concat(r.Variants.Select(v => v.NameLabel)))}");

    private static ValueTask<OccupationSearchResult> SearchAsync(string query) =>
        SnapshotOccupations.Searcher.SearchAsync(query, Ct);

    private static ValueTask<OccupationSearchResult> SearchWithoutWordsAsync(string query) =>
        WithoutWords.SearchAsync(query, Ct);

    private static readonly OccupationSearcher WithoutWords =
        new(SnapshotOccupations.NewIndex(new OccupationWords([])));
}
