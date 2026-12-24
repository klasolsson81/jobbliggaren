using System.Collections.Frozen;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Common;

/// <summary>
/// Which occupations may be proposed from a CV. A religious office never is, and neither is an occupation that
/// can reveal faith, a political opinion or union membership (<see cref="OccupationsThatTellAnAffiliation"/>):
/// the guide preselects what it proposes, so the proposal would state it for the user (GDPR Art. 9).
/// Klas decided it on 2026-12-23 and 2026-12-24 (#2365). The user can still look the occupation up and choose it.
///
/// <para>Every path from a CV to a proposal asks here: the import, the derivation from the latest role, the
/// reads of proposals an earlier import stored, and the stored side of the replay. The occupation search and
/// the bransch picker answer what the user typed and do not. OccupationProposalBoundaryTests holds both
/// lists.</para>
/// </summary>
public static class ProposableOccupations
{
    /// <summary>The occupation groups that are never proposed. Bound as a parameter by the replay's cohort
    /// statement, and read by the deriver to take their titles out whole; everyone else asks <c>MayPropose</c>.</summary>
    public static IReadOnlySet<string> NeverProposedGroups { get; } =
        ReligiousOccupationGroups.ConceptIds
            .Union(OccupationsThatTellAnAffiliation.GroupConceptIds)
            .ToFrozenSet(StringComparer.Ordinal);

    /// <summary>What the deriver answers now. It cites no name that says no trade and none that tells an affiliation,
    /// so the group is all there is to ask about.</summary>
    public static bool MayPropose(OccupationCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        return !NeverProposedGroups.Contains(candidate.OccupationGroupConceptId);
    }

    /// <summary>A proposal an earlier import stored, which may rest on a rule that has changed since.</summary>
    public static bool MayPropose(ProposedOccupation stored)
    {
        ArgumentNullException.ThrowIfNull(stored);

        return !NeverProposedGroups.Contains(stored.ConceptId)
            && !RoleNamesWithoutATrade.Contains(stored.MatchedOn)
            && !OccupationsThatTellAnAffiliation.Contains(stored.MatchedOn);
    }
}
