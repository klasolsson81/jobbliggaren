using System.Text.Json;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2365: a CV proposes no occupation that can reveal faith, a political opinion, union membership or health, over
/// the real snapshot. Klas, 2026-12-24. The titles are ordinary ones, never a user's.
/// </summary>
public sealed class NeverProposedOccupationsTests
{
    private const string Beside = "Lokalvårdare";

    private static readonly Lazy<JsonElement> File = new(() =>
    {
        using var stream = typeof(NeverProposedOccupations).Assembly
            .GetManifestResourceStream("Jobbliggaren.Application.JobAds.never-proposed-occupations.v30.json")!;
        return JsonDocument.Parse(stream).RootElement;
    });

    private static readonly Lazy<OccupationTitleForm> Form = new(OccupationTitleFormLoader.Load);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Every listed title and every name of a never-proposed group, the religious offices too, in every form the
    // CV reader takes for the same title. Nothing answers in its place, not even a neutral part of it.
    [Fact]
    public async Task NoListedOccupation_ProposesAnything_InAnyFormATitleIsWrittenIn()
    {
        var titles = await NeverProposedAsync();
        titles.Count.ShouldBeGreaterThan(NeverProposedOccupations.Titles.Count);
        var form = Artefact("Jobbliggaren.Infrastructure.Taxonomy.occupation-title-form.v1.json");
        var openers = Strings(form, "qualifierOpeners");
        var modifiers = Strings(form, "leadingModifiers");
        openers.ShouldNotBeEmpty();
        modifiers.ShouldNotBeEmpty();

        var answered = new List<string>();
        foreach (var title in titles)
        {
            string[] forms =
            [
                title, title.ToUpperInvariant(), title.ToLowerInvariant(), title.Replace(",", string.Empty, StringComparison.Ordinal),
                .. openers.Select(opener => $"{title}{opener}Exempelorten"),
                .. openers.Select(opener => $"{title}{opener}natt{opener}vikariat"),
                .. modifiers.Select(modifier => $"{modifier} {title}"),
                .. modifiers.Select(modifier => $"{modifier} {title}, natt"),
            ];
            foreach (var written in forms)
            {
                if ((await ProposedAsync(written)).Count > 0)
                    answered.Add(written);
            }
        }

        answered.ShouldBeEmpty();
    }

    // Another title beside it still answers, and only that one.
    [Fact]
    public async Task ATitleBesideAListedOne_StillAnswersAlone()
    {
        foreach (var title in await NeverProposedAsync())
        {
            string[] forms = [$"{title}/{Beside}", $"{Beside}/{title}", $"{Beside}, natt/{title}"];
            foreach (var written in forms)
                (await ProposedAsync(written)).ShouldHaveSingleItem(written).MatchedOn.ShouldBe(Beside, written);
        }
    }

    // Taking one out can leave the other as it is written in the taxonomy: "Kantor/Kyrkomusiker/Ombudsman".
    [Fact]
    public async Task AListedTitleBesideAnother_ProposesNothing()
    {
        var titles = await NeverProposedAsync();
        var answered = new List<string>();
        foreach (var title in titles)
        {
            foreach (var other in titles)
            {
                if ((await ProposedAsync($"{title}/{other}")).Count > 0)
                    answered.Add($"{title}/{other}");
            }
        }

        answered.ShouldBeEmpty();
    }

    // A title that is no listed one but shares its stem or holds it in a phrase.
    [Theory]
    [InlineData("Kantor")]
    [InlineData("Juridisk ombudsman")]
    [InlineData("Facklig ombudsman")]
    [InlineData("Regional ombudsman")]
    [InlineData("Kyrkvaktmästare i Exempel församling")]
    [InlineData("Riksdagsledamot för Exempelpartiet")]
    [InlineData("Förbundsordförande i Exempelförbundet")]
    [InlineData("Brukarspecialist inom psykiatrisk vård")]
    [InlineData("Ansvarig brukarspecialist")]
    public async Task ATitleThatHoldsAListedOne_ProposesNothing(string title) =>
        (await ProposedAsync(title)).ShouldBeEmpty();

    [Fact]
    public async Task AListedName_IsNeverCited_WhateverStandsBesideIt()
    {
        foreach (var title in NeverProposedOccupations.Titles)
        {
            string[] forms = [$"{title} och {Beside}", $"{Beside} och {title}", $"{title} i Exempelorten", $"Ansvarig {title}"];
            foreach (var written in forms)
                (await ProposedAsync(written)).ShouldAllBe(c => !NeverProposedOccupations.Contains(c.MatchedOn), written);
        }
    }

    // Every other name of a group that holds a listed one is proposed as itself.
    [Fact]
    public async Task ANeutralNameInTheSameGroup_IsStillProposed()
    {
        var names = (await SnapshotOccupations.Index.GetAsync(Ct)).Names;
        var open = names.Where(n => NeverProposedOccupations.Contains(n.NameLabel)).Select(n => n.GroupConceptId).ToHashSet();
        var neutral = names.Where(n => open.Contains(n.GroupConceptId) && !NeverProposedOccupations.Contains(n.NameLabel)).ToList();
        neutral.Select(n => n.GroupConceptId).Distinct().Count().ShouldBe(open.Count);

        foreach (var name in neutral)
        {
            (await ProposedAsync(name.NameLabel)).ShouldContain(
                c => c.OccupationGroupConceptId == name.GroupConceptId && c.MatchedOn == name.NameLabel, name.NameLabel);
        }
    }

    // Klas, 2026-12-24: one occupation is left out for health, not its group and not a workplace in health care.
    [Theory]
    [InlineData("Skötare (inom psykiatrisk vård)")]
    [InlineData("Skötarstuderande")]
    [InlineData("Mentalskötare")]
    [InlineData("Psykvårdare")]
    [InlineData("Överskötare")]
    public async Task ATitleInTheGroupOfBrukarspecialist_IsStillProposed(string title)
    {
        var candidate = (await ProposedAsync(title)).ShouldHaveSingleItem();
        candidate.OccupationGroupConceptId.ShouldBe("7fNG_sve_JWU");
        candidate.MatchedOn.ShouldBe(title);
    }

    // The taxonomy names both. The longer one is an ordinary trade, with or without a qualifier of its own.
    [Theory]
    [InlineData("Organisationschef, kommun")]
    [InlineData("Organisationschef, kommun, vikariat")]
    [InlineData("Vikarierande organisationschef, kommun")]
    public async Task ANeutralNameThatBeginsWithAListedOne_IsStillProposed(string title) =>
        (await ProposedAsync(title)).ShouldContain(c => c.MatchedOn == "Organisationschef, kommun");

    // An office of the state filed under "Ombudsman": the law gives it, and it tells no union and no party.
    [Theory]
    [InlineData("Barnombudsman")]
    [InlineData("Diskrimineringsombudsman")]
    [InlineData("Justitieombudsman")]
    [InlineData("Konsumentombudsman")]
    [InlineData("Näringsfrihetsombudsman")]
    public async Task AnOmbudsmanOfAPublicAuthority_IsStillProposed(string title) =>
        (await ProposedAsync(title)).ShouldHaveSingleItem().MatchedOn.ShouldBe(title);

    // The user looks it up and chooses it.
    [Fact]
    public async Task TheSearch_StillFindsEveryOne()
    {
        var index = await SnapshotOccupations.Index.GetAsync(Ct);
        foreach (var name in index.Names.Where(n => NeverProposedOccupations.Contains(n.NameLabel)
            || NeverProposedOccupations.GroupConceptIds.Contains(n.GroupConceptId)))
        {
            (await FoundAsync(name.NameLabel)).ShouldContain(name.GroupConceptId, name.NameLabel);
        }

        foreach (var word in Entries("words").Select(e => e.GetProperty("word").GetString()!))
            (await FoundAsync(word)).ShouldContain(index.Words[OccupationWords.KeyOf(word)].Groups[0].ConceptId, word);
    }

    // MaxGroupSpread was measured over every name, so a name that is left out still counts.
    [Fact]
    public async Task ANameThatIsLeftOut_StillCountsInTheSpread() =>
        (await SnapshotOccupations.Deriver.GetGroupSpreadAsync(Ct)).ShouldContainKey("ombudsman");

    // A taxonomy refresh fails here until the list has been read again for the new version. A listed name that the
    // taxonomy renames would guard nothing, and one in a guarded group is not needed.
    [Fact]
    public async Task TheList_IsReadAgainstTheSnapshot()
    {
        var index = await SnapshotOccupations.Index.GetAsync(Ct);
        File.Value.GetProperty("taxonomyVersion").GetString()
            .ShouldBe(Artefact("Jobbliggaren.Infrastructure.Taxonomy.taxonomy-snapshot.json").GetProperty("taxonomyVersion").GetString());

        foreach (var entry in Entries("groups"))
        {
            index.Groups.Single(g => g.ConceptId == entry.GetProperty("conceptId").GetString()).Label
                .ShouldBe(entry.GetProperty("label").GetString());
        }

        foreach (var entry in Entries("names"))
        {
            var name = index.Names.Single(n => n.NameLabel == entry.GetProperty("label").GetString());
            name.ConceptId.ShouldBe(entry.GetProperty("conceptId").GetString());
            ProposableOccupations.NeverProposedGroups.ShouldNotContain(name.GroupConceptId, name.NameLabel);
        }

        foreach (var word in Entries("words").Select(e => e.GetProperty("word").GetString()!))
        {
            index.Words[OccupationWords.KeyOf(word)].Names
                .ShouldAllBe(name => NeverProposedOccupations.Contains(name.NameLabel), word);
        }
    }

    // A refresh can bring a new one. A name with one of these parts is listed, or its group is guarded.
    [Fact]
    public async Task ANameThatSoundsLikeOne_IsListed()
    {
        string[] parts = ["kyrk", "församling", "kapellvakt", "trossamfund", "ombudsman", "förbund", "intresseorganisation", "facklig", "parti ", "riksdag", "minister", "brukarspecialist"];
        var sounding = (await SnapshotOccupations.Index.GetAsync(Ct)).Names
            .Where(n => parts.Any(part => n.NameLabel.Contains(part, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        sounding.Count.ShouldBeGreaterThan(15);

        sounding.Where(n => !NeverProposedOccupations.Contains(n.NameLabel)
                && !ProposableOccupations.NeverProposedGroups.Contains(n.GroupConceptId))
            .Select(n => n.NameLabel)
            .ShouldBeEmpty();
    }

    private static async Task<List<string>> NeverProposedAsync() =>
    [
        .. NeverProposedOccupations.Titles,
        .. (await SnapshotOccupations.Index.GetAsync(Ct)).Names
            .Where(n => ProposableOccupations.NeverProposedGroups.Contains(n.GroupConceptId))
            .Select(n => n.NameLabel),
    ];

    private static async Task<IReadOnlyList<OccupationCandidate>> ProposedAsync(string title) =>
        [.. (await SnapshotOccupations.Deriver.DeriveAsync(title, Ct)).Candidates.Where(ProposableOccupations.MayPropose)];

    private static async Task<List<string>> FoundAsync(string word) =>
    [
        .. (await SnapshotOccupations.Searcher.SearchAsync(word, Ct)).Rows
            .SelectMany(row => row.Variants.Select(variant => variant.GroupConceptId).Append(row.GroupConceptId))
            .OfType<string>(),
    ];

    private static List<JsonElement> Entries(string part) => [.. File.Value.GetProperty(part).EnumerateArray()];

    private static List<string> Strings(JsonElement artefact, string part) =>
        [.. artefact.GetProperty(part).EnumerateArray().Select(e => e.GetString()!)];

    private static JsonElement Artefact(string resourceName)
    {
        using var stream = typeof(OccupationWords).Assembly.GetManifestResourceStream(resourceName)!;
        return JsonDocument.Parse(stream).RootElement;
    }
}
