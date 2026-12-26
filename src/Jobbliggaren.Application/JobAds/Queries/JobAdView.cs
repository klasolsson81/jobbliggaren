using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Grading;
using Jobbliggaren.Domain.JobSeekers;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.JobAds.Queries;

/// <summary>
/// #2565 — what a request's <see cref="IJobAdViewChoices"/> come to for this user. The list and the facet counts both ask
/// here, so a number beside a filter choice and the list that choice gives cannot be taken over different ads.
/// </summary>
/// <param name="Profile">The match profile, or <c>null</c> when nothing asks for matching or the user has stated no
/// occupation. Without an occupation no ad can get a grade, so the grade choices are inert (ADR 0076 Decision 7).</param>
/// <param name="Grades">The grades the ads are narrowed to. Empty = no grade filter, always so without a profile.</param>
/// <param name="Status">Sparade / ansökta / dölj ansökta.</param>
/// <param name="SeekerId">Whose saved and applied ads <paramref name="Status"/> reads; unset when it is inactive.</param>
internal sealed record JobAdView(
    FullCandidateMatchProfile? Profile,
    IReadOnlyList<MatchGrade> Grades,
    JobAdStatusFilter Status,
    JobSeekerId SeekerId)
{
    /// <summary>False = the ads are the same for every user, so the anonymous search port answers.</summary>
    public bool NarrowsTheAds => Grades.Count > 0 || Status.IsActive;

    /// <summary>
    /// Returns <c>null</c> when the view holds no ad at all: a status choice from someone without a job seeker (the web
    /// hides the control then; this is the backstop).
    /// </summary>
    /// <param name="orderByMatch">The caller wants the match order. It needs the profile and narrows nothing.</param>
    public static async ValueTask<JobAdView?> ResolveAsync(
        IJobAdViewChoices choices,
        bool orderByMatch,
        IMatchProfileBuilder profileBuilder,
        IAppDbContext db,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        // #383 — the seeker is looked up only when a status choice needs one; the profile builder finds the user itself.
        var status = new JobAdStatusFilter(choices.SavedOnly, choices.AppliedOnly, choices.HideApplied);
        JobSeekerId seekerId = default;
        if (status.IsActive)
        {
            seekerId = await ResolveSeekerIdAsync(db, currentUser, cancellationToken);
            if (seekerId == default)
                return null;
        }

        if (choices.MatchGrades is not { Count: > 0 } && !choices.OnlyMatched && !orderByMatch)
            return new JobAdView(null, [], status, seekerId);

        // #300 (ADR 0084 §A) — includeRelated widens the occupation gate to exact ∪ related, from ?relaterade=on.
        var profile = await profileBuilder.BuildFullForSortAsync(
            cancellationToken, includeRelated: choices.IncludeRelated);
        if (profile.Fast.SsykGroupConceptIds.Count == 0)
            return new JobAdView(null, [], status, seekerId);

        // #419 — "Visa bara matchade" without a chosen grade is the whole filterable band, every positive rank. A chosen
        // subset is already stricter and wins. Related is inert unless includeRelated widened the profile.
        IReadOnlyList<MatchGrade> grades =
            choices.MatchGrades is { Count: > 0 } subset ? subset
            : choices.OnlyMatched ? MatchGradeBands.Filterable
            : [];

        return new JobAdView(profile, grades, status, seekerId);
    }

    // default(JobSeekerId) = no seeker (parity GetJobAdStatusBatchQueryHandler).
    private static async ValueTask<JobSeekerId> ResolveSeekerIdAsync(
        IAppDbContext db, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return default;

        return await db.JobSeekers
            .AsNoTracking()
            .Where(js => js.UserId == currentUser.UserId.Value)
            .Select(js => js.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
