using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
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
/// The stored side of the replay's skills comparison (#2365, ADR 0197): the cohort statement reads a
/// stored row as offering skills only if it holds a concept the import would still propose (K3 (A)), so
/// that a transition measures the reading of the CV and not the filter.
///
/// <para>A stored row that holds a never-proposed concept is one today's import does not write. The
/// actor that wrote such rows is the import before PR #2392, which is retired; the pins that today's
/// writer stores none are named on <see cref="CvImportReplayLab.ProposalsOfTheImportBeforeTheFilterAsync"/>.
/// A test of such a row rebuilds that import's output from its live parts, asserts that it is what the
/// test says it is, and writes it over the row.</para>
///
/// <para>Every value in every file is invented.</para>
/// </summary>
[Collection(CvImportReplayFixtureGroup.Name)]
[Trait("Category", "SmokeTest")]
public sealed class CvImportReplayStoredSkillsTests(WorkerTestFixture fixture) : IAsyncDisposable
{
    private readonly CvImportReplayLab _lab = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _lab.DisposeAsync();

    [Fact]
    public async Task AStoredRowHoldingOnlyNeverProposedConcepts_ReadsAsOfferingNoSkill()
    {
        await _lab.ResetAsync(Ct);
        await using var replay = _lab.BuildReplay();
        var neverProposed = replay.GetRequiredService<INeverProposedSkillConcepts>();
        var owner = await _lab.SeedOwnerAsync(Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithOnlyANeverProposedSkill, Ct);
        (await _lab.StoredSkillConceptIdsAsync(parsed, Ct)).ShouldBeEmpty();

        var before = await _lab.ProposalsOfTheImportBeforeTheFilterAsync(
            CvImportReplayLab.CvWithOnlyANeverProposedSkill, Ct);
        before.ConceptIds.ShouldNotBeEmpty();
        before.ConceptIds.ShouldAllBe(id => neverProposed.Contains(id));
        await _lab.StoreSkillProposalsAsync(parsed, before.Json, Ct);

        (await CohortItemOfAsync(replay, parsed)).StoredSkillsOffered.ShouldBeFalse();
    }

    [Fact]
    public async Task AStoredRowHoldingANeverProposedConceptAndAnother_ReadsAsOfferingSkills()
    {
        await _lab.ResetAsync(Ct);
        await using var replay = _lab.BuildReplay();
        var neverProposed = replay.GetRequiredService<INeverProposedSkillConcepts>();
        var owner = await _lab.SeedOwnerAsync(Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithASkillAndANeverProposedSkill, Ct);
        var storedToday = await _lab.StoredSkillConceptIdsAsync(parsed, Ct);
        storedToday.ShouldNotBeEmpty();
        storedToday.ShouldAllBe(id => !neverProposed.Contains(id));

        var before = await _lab.ProposalsOfTheImportBeforeTheFilterAsync(
            CvImportReplayLab.CvWithASkillAndANeverProposedSkill, Ct);
        before.ConceptIds.ShouldContain(id => neverProposed.Contains(id));
        before.ConceptIds.ShouldContain(id => !neverProposed.Contains(id));
        await _lab.StoreSkillProposalsAsync(parsed, before.Json, Ct);

        (await CohortItemOfAsync(replay, parsed)).StoredSkillsOffered.ShouldBeTrue();
    }

    // The stored list is ordered by concept id, and in the row above the never-proposed concept comes
    // first. Here it comes last, so a predicate that judged one end of the list would read this row wrong.
    [Fact]
    public async Task AStoredRowWhoseNeverProposedConceptSortsAfterAnother_ReadsAsOfferingSkills()
    {
        await _lab.ResetAsync(Ct);
        await using var replay = _lab.BuildReplay();
        var neverProposed = replay.GetRequiredService<INeverProposedSkillConcepts>();
        var owner = await _lab.SeedOwnerAsync(Ct);
        var parsed = await _lab.ImportAsync(
            owner, CvImportReplayLab.CvWithASkillAndALaterSortingNeverProposedSkill, Ct);

        var before = await _lab.ProposalsOfTheImportBeforeTheFilterAsync(
            CvImportReplayLab.CvWithASkillAndALaterSortingNeverProposedSkill, Ct);
        neverProposed.Contains(before.ConceptIds[0]).ShouldBeFalse();
        neverProposed.Contains(before.ConceptIds[^1]).ShouldBeTrue();
        await _lab.StoreSkillProposalsAsync(parsed, before.Json, Ct);

        (await CohortItemOfAsync(replay, parsed)).StoredSkillsOffered.ShouldBeTrue();
    }

    // The promoted arm of ParsedResumeRetentionJob deletes a promoted parse row after thirty days and
    // keeps the original (CvImportReplayIntegrationTests runs the same sweep). With no parse row there is
    // no stored list, and the statement reads the file as offering nothing.
    [Fact]
    public async Task AFileWhoseParseRowTheRetentionSweepRemoved_ReadsAsOfferingNothing()
    {
        await _lab.ResetAsync(Ct);
        await using var replay = _lab.BuildReplay();
        var owner = await _lab.SeedOwnerAsync(Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        var file = await _lab.FileOfAsync(parsed, Ct);
        await _lab.ExecuteAsync(
            "UPDATE parsed_resumes SET status = 'Promoted', deleted_at = {1} WHERE id = {0}",
            Ct, parsed.Value, CvImportReplayLab.BeforeCutoff);
        await _lab.RunRetentionSweepAsync(CvImportReplayLab.BeforeCutoff.AddDays(31), Ct);
        (await _lab.CountAsync("parsed_resumes", Ct)).ShouldBe(0);

        var snapshot = await replay.GetRequiredService<ICvImportReplayCohort>().ReadAsync(Ct);

        var item = snapshot.WorkItems.Single(i => i.FileId == file);
        item.HasParseRow.ShouldBeFalse();
        item.StoredSkillsOffered.ShouldBeFalse();
        item.StoredOccupationsOffered.ShouldBeFalse();
    }

    // Rows as today's import writes them, read as they were read before the filter reached the statement.
    [Fact]
    public async Task AStoredRowWithoutANeverProposedConcept_ReadsAsItsListIsEmptyOrNot()
    {
        await _lab.ResetAsync(Ct);
        await using var replay = _lab.BuildReplay();
        var owner = await _lab.SeedOwnerAsync(Ct);
        var withSkills = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        var withoutSkills = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithOnlyANeverProposedSkill, Ct);
        (await _lab.StoredSkillConceptIdsAsync(withSkills, Ct)).ShouldNotBeEmpty();
        (await _lab.StoredSkillConceptIdsAsync(withoutSkills, Ct)).ShouldBeEmpty();

        (await CohortItemOfAsync(replay, withSkills)).StoredSkillsOffered.ShouldBeTrue();
        (await CohortItemOfAsync(replay, withoutSkills)).StoredSkillsOffered.ShouldBeFalse();
    }

    // DECLARED UNREACHABLE. The column is NOT NULL with the default '[]', and its one writer serialises a
    // list of proposals, each with its concept id as a string. Every value below is written by hand, and
    // this asserts only that the read side degrades safely: the statement does not fail, and the row
    // reads as offering no skill.
    [Fact]
    public async Task AStoredValueThatIsNoArray_OrAnElementThatNamesNoConcept_ReadsAsOfferingNoSkill()
    {
        string[] unreachable =
        [
            "{}", "null", "\"x\"", "7",
            "[1, \"43Qr_j5v_RHo\", null]", "[{\"label\": \"x\"}]", "[{\"conceptId\": 1}]", "[{\"conceptId\": null}]",
        ];
        await _lab.ResetAsync(Ct);
        await using var replay = _lab.BuildReplay();
        var owner = await _lab.SeedOwnerAsync(Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);

        foreach (var value in unreachable)
        {
            await _lab.StoreSkillProposalsAsync(parsed, value, Ct);

            (await CohortItemOfAsync(replay, parsed)).StoredSkillsOffered.ShouldBeFalse(value);
        }
    }

    // Klas's rule reads nonEmptyToEmpty above zero as a regression of the release under measure. A file
    // the import before PR #2392 gave only never-proposed concepts, and that today's chain gives none,
    // is no such regression.
    [Fact]
    public async Task Run_AFileWhoseOnlyStoredProposalIsNeverProposed_AndThatGetsNoneNow_IsNoNonEmptyToEmpty()
    {
        await _lab.ResetAsync(Ct);
        var owner = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < CvImportReplayPolicy.Floor; i++)
            await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithOnlyANeverProposedSkill, Ct);
        await using var replay = _lab.BuildReplay();
        var neverProposed = replay.GetRequiredService<INeverProposedSkillConcepts>();
        var before = await _lab.ProposalsOfTheImportBeforeTheFilterAsync(
            CvImportReplayLab.CvWithOnlyANeverProposedSkill, Ct);
        before.ConceptIds.ShouldNotBeEmpty();
        before.ConceptIds.ShouldAllBe(id => neverProposed.Contains(id));
        await _lab.StoreSkillProposalsAsync(parsed, before.Json, Ct);

        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals.ShouldNotBeNull().SkillTransitions.ShouldBe(
            new CvImportReplayTransitionCounts(NonEmptyToEmpty: 0, NoParseRow: 0));
        // The section was read, and its one skill resolves to a concept that is never proposed.
        record.Totals.SkillsSection.ShouldBe(new CvImportReplaySkillsSectionCounts(
            NoUsableText: 0, NotFound: 0, Degraded: 0, ReadUnresolved: 1, ReadResolved: 10));
    }

    // The regression itself, through a whole run. The stored row is the retired import's, with a concept
    // that is never proposed beside one that is. The actor on the other side is a later release that no
    // longer resolves one skill name: no release in src has that fault, so a resolver that drops the one
    // name stands in for it at the resolver's seam. The ten other files keep their other skills.
    [Fact]
    public async Task Run_AFileWhoseStoredProposalsMixANeverProposedConceptWithAnother_AndThatGetsNoneNow_IsNonEmptyToEmpty()
    {
        await _lab.ResetAsync(Ct);
        var owner = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < CvImportReplayPolicy.Floor; i++)
            await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithASkillAndANeverProposedSkill, Ct);
        var before = await _lab.ProposalsOfTheImportBeforeTheFilterAsync(
            CvImportReplayLab.CvWithASkillAndANeverProposedSkill, Ct);
        await _lab.StoreSkillProposalsAsync(parsed, before.Json, Ct);
        await using var replay = _lab.BuildReplay(services => services
            .Decorate<ISkillResolver>((inner, _) => new ResolverThatNoLongerResolves(inner, "C#")));
        var neverProposed = replay.GetRequiredService<INeverProposedSkillConcepts>();
        before.ConceptIds.ShouldContain(id => neverProposed.Contains(id));
        before.ConceptIds.ShouldContain(id => !neverProposed.Contains(id));

        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals.ShouldNotBeNull().SkillTransitions.ShouldBe(
            new CvImportReplayTransitionCounts(NonEmptyToEmpty: 1, NoParseRow: 0));
        record.Totals.SkillsSection.ShouldBe(new CvImportReplaySkillsSectionCounts(
            NoUsableText: 0, NotFound: 0, Degraded: 0, ReadUnresolved: 1, ReadResolved: 10));
    }

    // This asserts that two implementations of one rule agree: the statement's predicate in PostgreSQL
    // and the filter of the chain the replay composes. It says nothing about which rows exist. Each
    // probe is one stored proposal, serialised by the column's own converter, so a renamed JSON key or a
    // comparison that folds case or trims would fail here.
    [Fact]
    public async Task TheStatementsPredicate_AgreesWithTheChainsFilter_OnEveryConceptOfTheTaxonomy()
    {
        await using var replay = _lab.BuildReplay();
        var neverProposed = replay.GetRequiredService<INeverProposedSkillConcepts>();
        var concepts = JobAdSkillTaxonomyLoader.Load().Select(c => c.ConceptId).Distinct(StringComparer.Ordinal).ToList();
        var members = concepts.Where(neverProposed.Contains).ToList();
        members.ShouldNotBeEmpty();
        members.Count.ShouldBeLessThan(concepts.Count);
        string[] probes =
        [
            .. concepts
                .Concat(members.SelectMany(member => new[] { FlipCase(member), " " + member, member + " " }))
                .Distinct(StringComparer.Ordinal),
        ];
        string[] stored = [.. probes.Select(id => _lab.SerialiseAsTheColumnDoes("_skillProposals", new List<ProposedSkill> { new(id, "Påhittad etikett") }))];

        var offered = await OfferedAsync(probes, stored, NeverProposedSkillConceptsLoader.LoadConceptIds());

        offered.Count.ShouldBe(probes.Length);
        probes.Where(id => offered[id] == neverProposed.Contains(id)).ShouldBeEmpty();
    }

    // DECLARED UNREACHABLE. The loader refuses an artefact without concept ids and an id that is null,
    // so the statement is never handed a null. This asserts only how it degrades if it were: a stored
    // concept that may be proposed still reads as offered, so no run could report every file as having
    // stored nothing.
    [Fact]
    public async Task TheStatementsPredicate_HandedANull_StillReadsAConceptThatMayBeProposedAsOffered()
    {
        await using var replay = _lab.BuildReplay();
        var neverProposed = replay.GetRequiredService<INeverProposedSkillConcepts>();
        var concepts = JobAdSkillTaxonomyLoader.Load().Select(c => c.ConceptId).ToList();
        var member = concepts.First(neverProposed.Contains);
        var other = concepts.First(id => !neverProposed.Contains(id));
        string[] probes = [member, other];
        string[] stored = [.. probes.Select(id => _lab.SerialiseAsTheColumnDoes("_skillProposals", new List<ProposedSkill> { new(id, "Påhittad etikett") }))];

        var withANullAmongThem = await OfferedAsync(probes, stored, new string?[] { member, null });
        var withNoArray = await OfferedAsync(probes, stored, DBNull.Value);

        withANullAmongThem[other].ShouldBeTrue();
        withANullAmongThem[member].ShouldBeFalse();
        withNoArray[other].ShouldBeTrue();
    }

    // What the statement hands the process, column by column: ids and a content type for an eligible
    // file, and three yes/no values. Under sequential access an eighth column would never be read by the
    // reader and would still cross into the process, so the row description is what is measured. The
    // types rule out a count where a yes/no is meant (security-auditor's P2, 2026-12-14).
    [Fact]
    public async Task TheCohortStatement_ReturnsExactlySevenColumns()
    {
        await _lab.ResetAsync(Ct);

        var columns = await _lab.CohortColumnsAsync(Ct);

        columns.ShouldBe(
        [
            ("exclusion", typeof(int)),
            ("file_id", typeof(Guid)),
            ("owner_id", typeof(Guid)),
            ("content_type", typeof(string)),
            ("has_parse_row", typeof(bool)),
            ("stored_skills_offered", typeof(bool)),
            ("stored_occupations_offered", typeof(bool)),
        ]);
    }

    private Task<Dictionary<string, bool>> OfferedAsync(string[] probes, string[] stored, object neverProposed) =>
        _lab.OfferedAsync(
            "skill_proposals", CvImportReplaySql.StoredSkillsOffered, CvImportReplaySql.NeverProposedSkillsParameter,
            probes, stored, neverProposed, Ct);

    private async Task<CvImportReplayWorkItem> CohortItemOfAsync(ServiceProvider replay, ParsedResumeId parsed)
    {
        var file = await _lab.FileOfAsync(parsed, Ct);
        var snapshot = await replay.GetRequiredService<ICvImportReplayCohort>().ReadAsync(Ct);

        return snapshot.WorkItems.Single(item => item.FileId == file);
    }

    // The real resolver, handed every skill name but one.
    private sealed class ResolverThatNoLongerResolves(ISkillResolver inner, string name) : ISkillResolver
    {
        public IReadOnlyList<ResolvedSkill> ResolveDetailed(
            IEnumerable<string> freeTextSkills, CancellationToken cancellationToken) =>
            inner.ResolveDetailed(
                freeTextSkills.Where(skill => !string.Equals(skill, name, StringComparison.Ordinal)), cancellationToken);

        public IReadOnlyList<ResolvedSkill> ResolveReserve(
            IEnumerable<string> lines, CancellationToken cancellationToken) =>
            inner.ResolveReserve(lines, cancellationToken);

        public IReadOnlyList<ResolvedSkill> Search(string query, CancellationToken cancellationToken) =>
            inner.Search(query, cancellationToken);

        public IReadOnlyList<ResolvedSkill> ResolveLabels(
            IEnumerable<string> conceptIds, CancellationToken cancellationToken) =>
            inner.ResolveLabels(conceptIds, cancellationToken);

        public IReadOnlyList<ResolvedSkillGroup> GroupConceptIds(
            IEnumerable<string> conceptIds, CancellationToken cancellationToken) =>
            inner.GroupConceptIds(conceptIds, cancellationToken);
    }

    private static string FlipCase(string id) =>
        string.Concat(id.Select(c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)));
}
