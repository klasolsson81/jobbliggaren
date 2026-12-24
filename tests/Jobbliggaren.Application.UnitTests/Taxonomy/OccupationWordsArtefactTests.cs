using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2365, #2213 (ADR 0180 Amendment 2026-12-24): the committed <c>occupation-words.v30.json</c>, read as raw
/// JSON beside the snapshot and the frozen map. <c>tools/occupation-words/generate.mjs</c> writes it.
/// </summary>
public sealed class OccupationWordsArtefactTests
{
    private const string ArtefactResourceName = "Jobbliggaren.Infrastructure.Taxonomy.occupation-words.v30.json";

    private const string SnapshotResourceName = "Jobbliggaren.Infrastructure.Taxonomy.taxonomy-snapshot.json";

    // SHA-256 over wordsVersion, taxonomyVersion and then each word as "word<tab>ids joined by a comma<tab>the
    // refusal's reason or nothing", joined by a line feed, in the file's order. Two lines of the counts-only
    // replay lie on either side of an occupation boundary when their commits carry different values here
    // (ADR 0197).
    private const string RecordedWords = "8BCCE1E098DD7C052EACD273ED504847A701C75DE372362F57E32EA8CAFDD586";

    private static readonly string[] Reasons =
        ["not-a-title", "other-trade", "role-without-trade", "several-trades", "special-category"];

    private static readonly Lazy<IReadOnlyList<Entry>> Entries = new(ReadEntries);

    private static readonly Lazy<IReadOnlyDictionary<string, string>> GroupByName =
        new(() => OccupationGroupMappingLoader.Load());

    // The lapse trigger: a snapshot refresh fails here until the words have been fetched and the refusals read
    // again for the new version.
    [Fact]
    public void TheWords_AreThoseOfTheSnapshotsTaxonomyVersion()
    {
        using var artefact = JsonDocument.Parse(Infrastructure(ArtefactResourceName));
        using var snapshot = JsonDocument.Parse(Infrastructure(SnapshotResourceName));

        artefact.RootElement.GetProperty("wordsVersion").GetString().ShouldBe("1");
        artefact.RootElement.GetProperty("taxonomyVersion").GetString().ShouldBe("30");
        snapshot.RootElement.GetProperty("taxonomyVersion").GetString().ShouldBe("30");
    }

    [Fact]
    public void TheWords_AreTheRecordedOnes()
    {
        using var artefact = JsonDocument.Parse(Infrastructure(ArtefactResourceName));
        string[] values =
        [
            artefact.RootElement.GetProperty("wordsVersion").GetString()!,
            artefact.RootElement.GetProperty("taxonomyVersion").GetString()!,
            .. Entries.Value.Select(e => $"{e.Word}\t{string.Join(',', e.NameIds)}\t{e.Refused}"),
        ];

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values))))
            .ShouldBe(RecordedWords);
    }

    [Fact]
    public void AnEntry_HoldsTheKeysOfTheDigestAndNoOther()
    {
        using var artefact = JsonDocument.Parse(Infrastructure(ArtefactResourceName));

        artefact.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(
            ["wordsVersion", "taxonomyVersion", "source", "licence", "fetchedAt", "words"], ignoreOrder: true);
        artefact.RootElement.GetProperty("words").EnumerateArray()
            .SelectMany(e => e.EnumerateObject().Select(p => p.Name)).Distinct()
            .ShouldBe(["word", "conceptIds", "refused"], ignoreOrder: true);
    }

    [Fact]
    public void EveryWord_IsFiledUnderNamesTheFrozenMapResolvesToAGroupOfTheSnapshot()
    {
        var groups = SnapshotGroupIds();

        Entries.Value.Where(e => e.NameIds.Count == 0
                || e.NameIds.Any(id => !GroupByName.Value.TryGetValue(id, out var group) || !groups.Contains(group)))
            .Select(e => e.Word).ShouldBeEmpty();
    }

    // The index lets a name answer for itself, and a word with a name's spelling would be dead or shadow it.
    [Fact]
    public async Task NoWord_HasTheSpellingOfAnotherWord_OrOfAMappedName()
    {
        var names = (await SnapshotOccupations.Index.GetAsync(TestContext.Current.CancellationToken)).Names
            .Select(n => OccupationWords.KeyOf(n.NameLabel)).ToHashSet(StringComparer.Ordinal);

        Entries.Value.GroupBy(e => OccupationWords.KeyOf(e.Word), StringComparer.Ordinal)
            .Where(g => g.Count() > 1).Select(g => g.Key).ShouldBeEmpty();
        Entries.Value.Where(e => names.Contains(OccupationWords.KeyOf(e.Word))).Select(e => e.Word).ShouldBeEmpty();
    }

    // A word that reaches several groups grounds no proposal as it is, so a refusal of one would say nothing.
    [Fact]
    public void ARefusal_HasAKnownReason_AndRefusesAWordOfOneGroup()
    {
        var refused = Entries.Value.Where(e => e.Refused is not null).ToList();

        refused.Select(e => e.Refused!).Distinct().ShouldBe(Reasons, ignoreOrder: true);
        refused.Where(e => GroupsOf(e).Count != 1).Select(e => e.Word).ShouldBeEmpty();
    }

    // The import stores the word it matched on in plain text, so a word that names a church as the workplace is
    // refused also where its group is a musician's or a gardener's. ProposableOccupations stops the offices.
    [Fact]
    public void AWordThatNamesAChurchAsTheWorkplace_IsRefused_OrIsAReligiousOffice()
    {
        string[] church = ["kyrk", "griftegård", "stifts", "församl", "kantor", "organist"];
        var words = Entries.Value
            .Where(e => GroupsOf(e).Count == 1 && church.Any(part => e.Word.Contains(part, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        words.Select(e => e.Word).ShouldContain("Kyrkogårdsvaktmästare");
        words.Where(e => e.Refused is null && !GroupsOf(e).All(ReligiousOccupationGroups.ConceptIds.Contains))
            .Select(e => e.Word).ShouldBeEmpty();
    }

    // Found by the security review of #2365: each title alone suggests ethnic origin, belief or union membership.
    [Theory]
    [InlineData("Renskötare")]
    [InlineData("Halalslaktare")]
    [InlineData("Studieorganisatör")]
    public void AWordThatSuggestsTheHoldersOriginBeliefOrUnion_IsRefused(string word) =>
        Entries.Value.Single(e => e.Word == word).Refused.ShouldBe("special-category");

    // The taxonomy names two trades itself: "Musiklärare" is a job title under Grundskollärare and one of the
    // alternatives of the name "Musikpedagog/Musiklärare" in another group.
    [Fact]
    public async Task AWordThatIsAnAlternativeOfAnotherGroupsName_IsRefused()
    {
        var names = (await SnapshotOccupations.Index.GetAsync(TestContext.Current.CancellationToken)).Names;
        var groupsByAlternative = names
            .SelectMany(n => n.NameLabel.Split('/').Select(a => (Key: OccupationWords.KeyOf(a), n.GroupConceptId)))
            .ToLookup(a => a.Key, a => a.GroupConceptId, StringComparer.Ordinal);

        var filedUnderTwo = Entries.Value
            .Where(e => GroupsOf(e) is [var only]
                && groupsByAlternative[OccupationWords.KeyOf(e.Word)].Any(group => group != only))
            .ToList();

        filedUnderTwo.Select(e => e.Word).ShouldContain("Musiklärare");
        filedUnderTwo.Where(e => e.Refused is null).Select(e => e.Word).ShouldBeEmpty();
    }

    [Fact]
    public void TheCommittedArtefact_LoadsThroughTheRealLoader_WordForWord() =>
        OccupationWordsLoader.Load().All.Select(w => (w.Word, string.Join(',', w.OccupationNameIds), w.Refused))
            .ShouldBe(Entries.Value.Select(e => (e.Word, string.Join(',', e.NameIds), e.Refused is not null)));

    private static List<string> GroupsOf(Entry entry) =>
        [.. entry.NameIds.Select(id => GroupByName.Value[id]).Distinct(StringComparer.Ordinal)];

    private static HashSet<string> SnapshotGroupIds()
    {
        using var snapshot = JsonDocument.Parse(Infrastructure(SnapshotResourceName));
        return snapshot.RootElement.GetProperty("occupationFields").EnumerateArray()
            .SelectMany(f => f.GetProperty("occupationGroups").EnumerateArray())
            .Select(g => g.GetProperty("conceptId").GetString()!)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static List<Entry> ReadEntries()
    {
        using var artefact = JsonDocument.Parse(Infrastructure(ArtefactResourceName));
        return [.. artefact.RootElement.GetProperty("words").EnumerateArray().Select(e => new Entry(
            e.GetProperty("word").GetString()!,
            [.. e.GetProperty("conceptIds").EnumerateArray().Select(id => id.GetString()!)],
            e.TryGetProperty("refused", out var refused) ? refused.GetString() : null))];
    }

    private static Stream Infrastructure(string resourceName) =>
        typeof(OccupationWordsLoader).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource {resourceName} is missing.");

    private sealed record Entry(string Word, IReadOnlyList<string> NameIds, string? Refused);
}
