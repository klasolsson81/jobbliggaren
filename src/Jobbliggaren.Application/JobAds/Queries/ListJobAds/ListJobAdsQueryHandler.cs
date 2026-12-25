using Jobbliggaren.Application.Common;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.ListJobAds;

/// <summary>
/// Adapter (ADR 0062): mappar <see cref="ListJobAdsQuery"/> till
/// <see cref="JobAdSearchCriteria"/> och delegerar till <see cref="IJobAdSearchQuery"/>.
/// Hela sök-kompositionen (filter, FTS, sort, paginering) bor i Infrastructure-
/// impl:en bakom porten — ADR 0039 Beslut 1 SPOT delas med
/// <c>RunSavedSearchQueryHandler</c>.
/// <para>
/// <b>ADR 0067 Fas D2 (Beslut 5c), #2143:</b> live-fritexten (<c>query.Q</c>) passes to the
/// port raw; the port parses it (<see cref="ISearchQueryParser"/>) for every consumer, the
/// replays of a stored search included, so list and replay compose the same text.
/// </para>
/// <para>
/// <b>F4-14 (ADR 0076 Decision 4/5/7):</b> "Sortera efter matchning"
/// (<c>query.SortByMatch</c>) grenar till den per-användar-match-sort-porten
/// <see cref="IPerUserJobAdSearchQuery"/>. Profilen byggs ur lagrade
/// preferenser (ingen CV-läsning). Decision 7 honest fallback: ingen angiven
/// yrkesgrupp (tom SSYK-gate) → faller tillbaka till den rena default-sorten
/// (<c>SortBy</c> == PublishedAtDesc för en match-begäran), aldrig en fejkad
/// ordning. <see cref="IJobAdSearchQuery"/> förblir match-ren — match-datan
/// rör aldrig den delade SPOT-porten (Decision 5).
/// </para>
/// </summary>
public sealed class ListJobAdsQueryHandler(
    IJobAdSearchQuery search,
    IPerUserJobAdSearchQuery perUserSearch,
    IMatchProfileBuilder profileBuilder,
    IAppDbContext db,
    ICurrentUser currentUser,
    RecentSearchCaptureGate captureGate)
    : IQueryHandler<ListJobAdsQuery, JobAdListPage>
{
    // #2199 PR 2b — the page and, beside it, whether the capture gate admits this search into recent
    // searches. Answered on every request: the /jobb hero reads it from the live preview before the user
    // asks to save, and the capture command reads the same gate, so the two agree.
    public async ValueTask<JobAdListPage> Handle(
        ListJobAdsQuery query, CancellationToken cancellationToken) =>
        new(await PageAsync(query, cancellationToken), captureGate.Admit(query) is not null);

    private async ValueTask<PagedResult<JobAdDto>> PageAsync(
        ListJobAdsQuery query, CancellationToken cancellationToken)
    {
        // null → tom lista: "inget filter" (ADR 0042 Beslut B).
        // Samma filter används av båda grenarna (samma träff-mängd, SPOT).
        var filter = new JobAdFilterCriteria(
            OccupationGroup: query.OccupationGroup ?? [],
            OccupationName: query.OccupationName ?? [],
            Municipality: query.Municipality ?? [],
            Region: query.Region ?? [],
            EmploymentType: query.EmploymentType ?? [],
            WorktimeExtent: query.WorktimeExtent ?? [],
            // #311 D6 (ADR 0087) — arbetsgivar-facet (org.nr). Live-sök-dimension
            // (null → [], samma normalisering som dimensionerna ovan).
            Employer: query.Employer ?? [],
            // #551 PR-B D5 — den boolska distans-facetten (?remote=on) unionas med
            // kommun/län i ApplyFilter. Persistensen deferrad (se ListJobAdsQuery.Remote).
            Remote: query.Remote,
            // #2261 — the junior IT list as a /jobb filter (ADR 0186 D2).
            JuniorIt: query.JuniorIt,
            Q: query.Q);

        // #383/#2565 — the view choices are resolved in one place, shared with the facet counts.
        var view = await JobAdView.ResolveAsync(
            query, query.SortByMatch, profileBuilder, db, currentUser, cancellationToken);
        if (view is null)
            return new PagedResult<JobAdDto>([], 0, query.Page, query.PageSize);

        // A profile = a grade filter, "Visa bara matchade" or the match order is on and can be computed. The grade
        // filter composes with any sort (ADR 0079 STEG 5), and an active status narrows the same set.
        if (view.Profile is { } profile)
        {
            return await perUserSearch.SearchPerUserAsync(
                filter,
                profile,
                grades: view.Grades,
                sort: query.SortBy,
                orderByMatchRank: query.SortByMatch,
                view.Status,
                view.SeekerId,
                query.Page,
                query.PageSize,
                cancellationToken);
        }

        // #383 — "visa mina sparade/ansökta" works without a stated occupation.
        if (view.Status.IsActive)
        {
            return await perUserSearch.SearchByStatusAsync(
                filter, view.SeekerId, view.Status, query.SortBy, query.Page, query.PageSize,
                cancellationToken);
        }

        return await search.SearchAsync(
            new JobAdSearchCriteria(
                filter, query.SortBy, query.Page, query.PageSize),
            cancellationToken);
    }
}
