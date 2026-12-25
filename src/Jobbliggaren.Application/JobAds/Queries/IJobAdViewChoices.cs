using Jobbliggaren.Application.Matching.Grading;

namespace Jobbliggaren.Application.JobAds.Queries;

/// <summary>
/// #2565 — the per-user view choices of <c>/jobb</c>: what the user asks to see beside the search itself. The list and
/// the facet counts carry the same ones, validated by <see cref="JobAdViewChoicesValidator"/> and answered by
/// <see cref="JobAdView"/>, so a count is taken over the ads the list shows. Runtime context: never part of a stored
/// search's identity.
/// </summary>
public interface IJobAdViewChoices
{
    IReadOnlyList<MatchGrade>? MatchGrades { get; }

    bool IncludeRelated { get; }

    bool OnlyMatched { get; }

    bool SavedOnly { get; }

    bool AppliedOnly { get; }

    bool HideApplied { get; }
}
