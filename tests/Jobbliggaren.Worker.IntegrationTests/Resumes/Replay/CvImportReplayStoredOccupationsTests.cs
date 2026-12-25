using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Replay;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.Resumes.Replay;

/// <summary>
/// The stored side of the replay's occupation comparison (#2365, ADR 0197): the cohort statement reads a
/// stored row as offering an occupation only if it holds a group the import would still propose, so that a
/// transition measures the reading of the CV and not the rule.
///
/// <para>A stored row that holds a religious office is one the import before that rule wrote. A test of such
/// a row rebuilds it from the live deriver, which still reads the office, and writes it over the row
/// (<see cref="CvImportReplayLab.OccupationProposalsBeforeTheRuleAsync"/>). Every value in every file is
/// invented.</para>
/// </summary>
[Collection(CvImportReplayFixtureGroup.Name)]
[Trait("Category", "SmokeTest")]
public sealed class CvImportReplayStoredOccupationsTests(WorkerTestFixture fixture) : IAsyncDisposable
{
    private readonly CvImportReplayLab _lab = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _lab.DisposeAsync();

    [Theory]
    [InlineData(false, "Kyrkoherde")]
    [InlineData(false, "Riksdagsledamot")]
    [InlineData(true, "Kyrkoherde", "Lagerarbetare")]
    [InlineData(true, "Lagerarbetare", "Kyrkoherde")]
    [InlineData(true, "Lagerarbetare")]
    public async Task AStoredRow_OffersAnOccupation_OnlyIfOneOfItsGroupsMayBeProposed(bool offered, params string[] roles)
    {
        await _lab.ResetAsync(Ct);
        await using var replay = _lab.BuildReplay();
        var owner = await _lab.SeedOwnerAsync(Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithoutSkills, Ct);
        var before = await _lab.OccupationProposalsBeforeTheRuleAsync(roles, Ct);
        before.Any(ProposableOccupations.MayPropose).ShouldBe(offered);
        await _lab.StoreOccupationProposalsAsync(parsed, before, Ct);

        (await CohortItemOfAsync(replay, parsed)).StoredOccupationsOffered.ShouldBe(offered);
    }

    // Klas's rule reads nonEmptyToEmpty above zero as a regression of the release under measure. A file the
    // earlier import gave a religious office only, and that today's chain gives nothing, is no regression.
    [Fact]
    public async Task Run_AFileWhoseOnlyStoredOccupationIsAReligiousOffice_AndThatGetsNoneNow_IsNoNonEmptyToEmpty()
    {
        await _lab.ResetAsync(Ct);
        var owner = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < CvImportReplayPolicy.Floor; i++)
            await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithOnlyAReligiousOffice, Ct);
        await _lab.StoreOccupationProposalsAsync(
            parsed, await _lab.OccupationProposalsBeforeTheRuleAsync(["Kyrkoherde"], Ct), Ct);
        await using var replay = _lab.BuildReplay();

        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals.ShouldNotBeNull().OccupationTransitions.ShouldBe(
            new CvImportReplayTransitionCounts(NonEmptyToEmpty: 0, NoParseRow: 0));
        record.Totals.OccupationProposalsEmpty.ShouldBe(1);
    }

    // A file whose stored proposals offered an occupation, and that gets none now, is still the regression.
    [Fact]
    public async Task Run_AFileWhoseStoredProposalsMixAReligiousOfficeWithAnother_AndThatGetsNoneNow_IsNonEmptyToEmpty()
    {
        await _lab.ResetAsync(Ct);
        var owner = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < CvImportReplayPolicy.Floor; i++)
            await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithOnlyAReligiousOffice, Ct);
        await _lab.StoreOccupationProposalsAsync(
            parsed, await _lab.OccupationProposalsBeforeTheRuleAsync(["Kyrkoherde", "Lagerarbetare"], Ct), Ct);
        await using var replay = _lab.BuildReplay();

        var record = await _lab.RunAsync(replay, Ct);

        record.Totals.ShouldNotBeNull().OccupationTransitions.ShouldBe(
            new CvImportReplayTransitionCounts(NonEmptyToEmpty: 1, NoParseRow: 0));
    }

    // Two implementations of one rule agree: the statement's predicate in PostgreSQL and the rule the import
    // asks. Each probe is one stored proposal, serialised by the column's own converter, so a renamed JSON key
    // or a comparison that folds case or trims would fail here.
    [Fact]
    public async Task TheStatementsPredicate_AgreesWithTheRule_OnEveryGroupOfTheTaxonomy()
    {
        string[] groups =
        [
            .. TaxonomySnapshotLoader.Load().OccupationFields
                .SelectMany(field => field.OccupationGroups ?? [])
                .Select(group => group.ConceptId)
                .Distinct(StringComparer.Ordinal),
        ];
        string[] members = [.. groups.Where(ProposableOccupations.NeverProposedGroups.Contains)];
        members.Length.ShouldBe(6);
        string[] probes =
        [
            .. groups
                .Concat(members.SelectMany(member => new[] { member.ToLowerInvariant(), " " + member, member + " " }))
                .Distinct(StringComparer.Ordinal),
        ];
        string[] stored =
        [
            .. probes.Select(id => _lab.SerialiseAsTheColumnDoes(
                "_occupationProposals", new List<ProposedOccupation> { new(id, "Påhittad etikett", "Påhittat yrke") })),
        ];

        var offered = await _lab.OfferedAsync(
            "occupation_proposals", CvImportReplaySql.StoredOccupationsOffered,
            CvImportReplaySql.NeverProposedOccupationsParameter, probes, stored,
            ProposableOccupations.NeverProposedGroups.ToArray(), Ct);

        offered.Count.ShouldBe(probes.Length);
        probes.Where(id => offered[id] == ProposableOccupations.NeverProposedGroups.Contains(id)).ShouldBeEmpty();
    }

    private async Task<CvImportReplayWorkItem> CohortItemOfAsync(ServiceProvider replay, ParsedResumeId parsed)
    {
        var file = await _lab.FileOfAsync(parsed, Ct);
        var snapshot = await replay.GetRequiredService<ICvImportReplayCohort>().ReadAsync(Ct);

        return snapshot.WorkItems.Single(item => item.FileId == file);
    }
}
