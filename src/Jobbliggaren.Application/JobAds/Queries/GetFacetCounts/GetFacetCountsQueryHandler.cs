using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.GetFacetCounts;

/// <summary>
/// Tunn adapter (ADR 0062-mönstret, spegelbild av <c>ListJobAdsQueryHandler</c>):
/// null → tom lista, delegera till den port vyvalen kräver.
/// <para>
/// <b>Residual-konsistens (E2c-architect §2 — korrekthetskrav, inte stilval):</b>
/// facett-counts svarar på "vad får jag om jag väljer X givet mitt nuvarande
/// sök". Samma live-input ⇒ samma WHERE som list-vägen: the raw Q goes to the port, which parses
/// it for every consumer (#2143) — annars räknar facetten mot en annan WHERE än listan för samma
/// användar-input ("Solna (12)" men listan visar 14). SPOT (Hunt/Thomas).
/// </para>
/// <para>
/// <b>#2565 — the view choices:</b> <see cref="JobAdView"/> decides what they come to, for the list and for these counts.
/// When they narrow the ads the counts come from the per-user port; otherwise the anonymous one answers, so match and
/// status data never reach it (ADR 0076 Decision 5).
/// </para>
/// </summary>
public sealed class GetFacetCountsQueryHandler(
    IJobAdSearchQuery search,
    IPerUserJobAdSearchQuery perUserSearch,
    IMatchProfileBuilder profileBuilder,
    IAppDbContext db,
    ICurrentUser currentUser)
    : IQueryHandler<GetFacetCountsQuery, IReadOnlyDictionary<string, int>>
{
    public async ValueTask<IReadOnlyDictionary<string, int>> Handle(
        GetFacetCountsQuery query, CancellationToken cancellationToken)
    {
        var view = await JobAdView.ResolveAsync(
            query, orderByMatch: false, profileBuilder, db, currentUser, cancellationToken);
        if (view is null)
            return new Dictionary<string, int>(StringComparer.Ordinal);

        var filter = new JobAdFilterCriteria(
            OccupationGroup: query.OccupationGroup ?? [],
            OccupationName: query.OccupationName ?? [],
            Municipality: query.Municipality ?? [],
            Region: query.Region ?? [],
            EmploymentType: query.EmploymentType ?? [],
            WorktimeExtent: query.WorktimeExtent ?? [],
            // #2073 — passed on as it is, like the list does. EmployerAxisGate governs what is stored, not what
            // is searched: dropping a sole trader's value here would count every employer again.
            Employer: query.Employer ?? [],
            // #551 PR-B D5/D7 — remote-filterkontexten (aktivt Distans-val) trådas in
            // så en facett-count för en annan dimension räknar mot samma WHERE som listan.
            Remote: query.Remote,
            JuniorIt: query.JuniorIt,
            Q: query.Q);

        return view.NarrowsTheAds
            ? await perUserSearch.FacetCountsPerUserAsync(
                filter, query.Dimension, view.Profile, view.Grades, view.Status, view.SeekerId, cancellationToken)
            : await search.FacetCountsAsync(filter, query.Dimension, cancellationToken);
    }
}
