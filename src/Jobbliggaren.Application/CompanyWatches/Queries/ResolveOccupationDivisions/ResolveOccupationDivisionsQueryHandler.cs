using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Mediator;

namespace Jobbliggaren.Application.CompanyWatches.Queries.ResolveOccupationDivisions;

/// <summary>
/// Composes the two delivered ports and nothing else: the occupation search answers "which occupation
/// groups does this word reach", the profile query answers "where are those groups' employers". The
/// user chooses among the groups, so the search is used and not the CV deriver, whose spread gate
/// drops exactly the common words (<c>projektledare</c>, <c>chef</c>) typed here (#2209, ADR 0141).
/// No <c>job_ads</c> read here — both ports own their own reads — so nothing is owed to ADR 0113
/// from this handler.
/// </summary>
public sealed class ResolveOccupationDivisionsQueryHandler(
    IOccupationSearcher searcher,
    IOccupationDivisionProfileQuery profiles)
    : IQueryHandler<ResolveOccupationDivisionsQuery, OccupationDivisionsDto>
{
    public async ValueTask<OccupationDivisionsDto> Handle(
        ResolveOccupationDivisionsQuery query, CancellationToken cancellationToken)
    {
        var word = query.Word.Trim();
        var result = await searcher.SearchAsync(word, cancellationToken);
        var groups = DistinctGroups(result.Rows);
        if (groups.Count == 0)
            return new OccupationDivisionsDto(word, [], 0);

        var byId = await profiles.GetDivisionProfilesAsync(
            groups.Select(g => g.ConceptId).ToList(), cancellationToken);

        return new OccupationDivisionsDto(
            word,
            groups.Select(g => ToCandidate(g, byId[g.ConceptId])).ToList(),
            result.TotalRows - result.Rows.Count);
    }

    /// <summary>
    /// The groups the rows reach, each once, in the searcher's order. The profile exists per group, so a
    /// Word row's variants fold into their groups here, and every occupation-name that reached a group
    /// stays with it as its evidence. A group reached only through its own label has none.
    /// </summary>
    private static List<ReachedGroup> DistinctGroups(IReadOnlyList<OccupationSearchRow> rows)
    {
        var groups = new List<ReachedGroup>();
        var byId = new Dictionary<string, ReachedGroup>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            if (row.Kind == OccupationSearchRowKind.Group)
            {
                Reach(row.GroupConceptId!, row.GroupLabel!)
                    .MatchedNames.AddRange(row.MatchedNames.Select(n => n.NameLabel));
                continue;
            }

            foreach (var variant in row.Variants)
                Reach(variant.GroupConceptId, variant.GroupLabel).MatchedNames.Add(variant.NameLabel);
        }

        return groups;

        ReachedGroup Reach(string conceptId, string label)
        {
            if (!byId.TryGetValue(conceptId, out var group))
            {
                byId[conceptId] = group = new ReachedGroup(conceptId, label, []);
                groups.Add(group);
            }

            return group;
        }
    }

    private sealed record ReachedGroup(string ConceptId, string Label, List<string> MatchedNames);

    private static OccupationDivisionCandidateDto ToCandidate(
        ReachedGroup group, OccupationDivisionProfile profile)
    {
        var state = profile.State switch
        {
            OccupationDivisionProfileState.Profiled => OccupationDivisionCandidateDto.StateProfiled,
            OccupationDivisionProfileState.TooFewAds => OccupationDivisionCandidateDto.StateTooFewAds,
            OccupationDivisionProfileState.NotProfiled => OccupationDivisionCandidateDto.StateNotProfiled,
            _ => throw new InvalidOperationException($"Okänt profiltillstånd: {profile.State}."),
        };

        if (profile.State != OccupationDivisionProfileState.Profiled)
        {
            return new OccupationDivisionCandidateDto(
                group.ConceptId, group.Label, group.MatchedNames,
                state, profile.TotalAds, null, null, null, null, null, profile.ProfiledAt);
        }

        var total = profile.TotalAds!.Value;
        var divisions = profile.Divisions!
            .Select(d => new DivisionShareDto(d.DivisionCode, d.AdCount, SharePercent(d.AdCount, total)))
            .ToList();
        var withoutDivision = profile.WithoutDivisionAdCount!.Value;
        var belowThreshold = total - divisions.Sum(d => d.AdCount) - withoutDivision;

        return new OccupationDivisionCandidateDto(
            group.ConceptId, group.Label, group.MatchedNames,
            state, total, divisions,
            belowThreshold, SharePercent(belowThreshold, total),
            withoutDivision, SharePercent(withoutDivision, total),
            profile.ProfiledAt);
    }

    /// <summary>Whole percent, half away from zero — the one rounding every renderer inherits.</summary>
    private static int SharePercent(int part, int total) =>
        (int)Math.Round(part * 100.0 / total, MidpointRounding.AwayFromZero);
}
