using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2365: what a CV's title proposes through the taxonomy's words, over the real snapshot. A proposal is a
/// preselected chip, so a word grounds one only for the title it is, for one group, and when the data does
/// not refuse it. The titles are ordinary ones, never a user's.
/// </summary>
public sealed class OccupationWordsProposalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Lastbilschaufför", "Lastbilsförare m.fl.")]
    [InlineData("Sjuksköterska", "Grundutbildade sjuksköterskor")]
    [InlineData("Lokalvårdare", "Städare")]
    [InlineData("Webbutvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("Software Engineer", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("Servitör", "Hovmästare och servitörer")]
    [InlineData("Fartygsingenjör", "Maskinbefäl")]
    // The same word however its spaces, hyphens and case are written, a name's own included.
    [InlineData("webb-utvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("LOKAL VÅRDARE", "Städare")]
    [InlineData("Frontendutvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    // The forms people write a title in.
    [InlineData("Lastbilschaufför, vikarie", "Lastbilsförare m.fl.")]
    [InlineData("Sjuksköterska (natt)", "Grundutbildade sjuksköterskor")]
    [InlineData("Junior webbutvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("Lastbilschaufför - Exempel Åkeri AB", "Lastbilsförare m.fl.")]
    public async Task ATitleThatIsAWord_ProposesItsOneGroup(string title, string group)
    {
        var proposal = (await ProposedAsync(title)).ShouldHaveSingleItem();

        proposal.OccupationGroupLabel.ShouldBe(group);
        proposal.MatchKind.ShouldBe(OccupationMatchKind.ExactOccupationName);
    }

    [Fact]
    public async Task ATitleOfSeveralTitles_ProposesTheGroupOfEach()
    {
        (await ProposedAsync("lastbilschaufför/lokalvårdare")).Select(c => (c.OccupationGroupLabel, c.MatchedOn))
            .ShouldBe([("Lastbilsförare m.fl.", "Lastbilschaufför"), ("Städare", "Lokalvårdare")]);
    }

    // The proposal cites the taxonomy's spelling, never the CV's.
    [Fact]
    public async Task TheCitedText_IsTheTaxonomysWord_NotTheTitle()
    {
        (await ProposedAsync("SENIOR webb-utvecklare, Exempelbolaget")).ShouldHaveSingleItem()
            .MatchedOn.ShouldBe("Webbutvecklare");
    }

    // Each is a word of the taxonomy that reaches several groups. Spread out as chips, all but one are wrong.
    [Theory]
    [InlineData("Chaufför")]
    [InlineData("Säljare")]
    [InlineData("Jurist")]
    [InlineData("Projektledare")]
    [InlineData("Butiksmedarbetare")]
    [InlineData("Chaufför, vikarie")]
    public async Task AWordOfSeveralGroups_ProposesNothing(string title)
    {
        var word = (await WordsAsync())[OccupationWords.KeyOf(title.Split(',')[0])];
        word.Groups.Count.ShouldBeGreaterThan(1);

        (await ProposedAsync(title)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Montör")]
    [InlineData("Accountant")]
    [InlineData("Teamleader")]
    [InlineData("Junior Accountant")]
    public async Task ARefusedWord_ProposesNothing(string title)
    {
        var word = (await WordsAsync())[OccupationWords.KeyOf(title.Replace("Junior ", "", StringComparison.Ordinal))];
        word.Refused.ShouldBeTrue();
        word.Groups.Count.ShouldBe(1);

        (await ProposedAsync(title)).ShouldBeEmpty();
    }

    // "Arbetsledare, industri" is refused as it stands, so its head is not read in its place.
    [Fact]
    public async Task ARefusedTitle_IsNotReadFurther() =>
        (await ProposedAsync("Arbetsledare, industri")).ShouldBeEmpty();

    [Theory]
    [InlineData("Teamledare")]
    [InlineData("Teamledare, vikarie")]
    [InlineData("Senior teamledare")]
    public async Task ARoleNameWithoutATrade_ProposesNothing(string title) =>
        (await ProposedAsync(title)).ShouldBeEmpty();

    // Without the word, "koordinator" reached a film producer. The word answers for the whole title.
    [Theory]
    [InlineData("HR-koordinator", "Personal- och HR-specialister")]
    [InlineData("Junior HR-koordinator", "Personal- och HR-specialister")]
    [InlineData("AWS-arkitekt", "Systemanalytiker och IT-arkitekter m.fl.")]
    public async Task AWholeTitleAWordAnswers_IsNotAlsoReadByItsStems(string title, string group)
    {
        (await ProposedAsync(title)).ShouldHaveSingleItem().OccupationGroupLabel.ShouldBe(group);

        var withoutWords = SnapshotOccupations.NewDeriver(SnapshotOccupations.NewIndex(new OccupationWords([])));
        (await withoutWords.DeriveAsync(title, Ct)).Candidates.ShouldContain(
            c => c.OccupationGroupLabel != group, "the stems must reach another group, or the row proves nothing");
    }

    [Fact]
    public async Task EveryWordThatMayBeProposed_ProposesExactlyItsOwnGroup()
    {
        var failures = new List<string>();
        // Every name of a never-proposed group is taken out before the words are read
        // (OccupationsThatTellAnAffiliationTests).
        var proposable = (await WordsAsync()).Values
            .Where(OccupationCodeDeriver.GroundsAProposal)
            .Where(w => !w.Names.Any(n => n.NameLabel == w.Word
                && ProposableOccupations.NeverProposedGroups.Contains(n.GroupConceptId)))
            .ToList();
        proposable.Count.ShouldBeGreaterThan(8_000);

        foreach (var word in proposable)
        {
            var candidates = (await SnapshotOccupations.Deriver.DeriveAsync(word.Word, Ct)).Candidates;
            // A name typed as it stands goes through the exact pass, which the stems then add to, as before.
            var expected = word.Groups[0].ConceptId;
            var isName = word.Names.Any(n => n.NameLabel == word.Word);
            if (!candidates.Any(c => c.OccupationGroupConceptId == expected) || (!isName && candidates.Count != 1))
                failures.Add(word.Word);
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public async Task EveryOtherWord_GroundsNoProposalOfItsOwn()
    {
        var failures = new List<string>();
        foreach (var word in (await WordsAsync()).Values.Where(w => !OccupationCodeDeriver.GroundsAProposal(w)))
        {
            var candidates = (await SnapshotOccupations.Deriver.DeriveAsync(word.Word, Ct)).Candidates;
            if (candidates.Any(c => c.MatchKind == OccupationMatchKind.ExactOccupationName))
                failures.Add(word.Word);
        }

        failures.ShouldBeEmpty();
    }

    // MaxGroupSpread was measured over the names. A word that entered the spread would move the gate.
    [Fact]
    public async Task TheSpreadTheStemmedPassReads_IsTheSameWithAndWithoutTheWords()
    {
        var with = await SnapshotOccupations.Deriver.GetGroupSpreadAsync(Ct);
        var without = await SnapshotOccupations.NewDeriver(SnapshotOccupations.NewIndex(new OccupationWords([])))
            .GetGroupSpreadAsync(Ct);

        with.Count.ShouldBeGreaterThan(1_000);
        with.OrderBy(s => s.Key, StringComparer.Ordinal).ShouldBe(without.OrderBy(s => s.Key, StringComparer.Ordinal));
    }

    // Klas, 2026-12-23: a CV never proposes a religious office. Every word that reaches one, as the title, in
    // the forms a title is written in, and beside another title.
    [Fact]
    public async Task NoWordFiledUnderAReligiousOffice_ProposesOne()
    {
        var offices = (await WordsAsync()).Values
            .Where(w => w.Groups.Any(g => ReligiousOccupationGroups.ConceptIds.Contains(g.ConceptId)))
            .ToList();
        offices.SelectMany(w => w.Groups).Select(g => g.ConceptId).Where(ReligiousOccupationGroups.ConceptIds.Contains)
            .Distinct().Count().ShouldBe(ReligiousOccupationGroups.ConceptIds.Count);
        offices.Select(w => w.Word).ShouldContain("Domprost");

        foreach (var word in offices)
        {
            string[] titles =
                [word.Word, word.Word.ToUpperInvariant(), $"{word.Word}, vikarie", $"Vikarierande {word.Word}", $"{word.Word}/Lokalvårdare"];
            foreach (var title in titles)
            {
                (await ProposedAsync(title)).Where(c => ReligiousOccupationGroups.ConceptIds.Contains(c.OccupationGroupConceptId))
                    .ShouldBeEmpty(title);
            }
        }
    }

    // What the import, the replay and the derivation from the latest role all keep of the candidates.
    private static async Task<IReadOnlyList<OccupationCandidate>> ProposedAsync(string title) =>
        [.. (await SnapshotOccupations.Deriver.DeriveAsync(title, Ct)).Candidates.Where(ProposableOccupations.MayPropose)];

    private static async Task<IReadOnlyDictionary<string, OccupationWordEntry>> WordsAsync() =>
        (await SnapshotOccupations.Index.GetAsync(Ct)).Words;
}
