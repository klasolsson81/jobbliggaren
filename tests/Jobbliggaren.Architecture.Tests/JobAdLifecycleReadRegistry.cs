namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// What lifecycle decision a backend read (or write) of <c>JobAds</c> has made about the ad's
/// <c>Status</c> axis (#887, filed by <c>2026-07-14-864-status-gate-cto.md</c> §D5; ADR 0111 §3 is
/// the seed). Three kinds, mirroring the way the erasure precedent grew to as many dispositions as
/// honesty required rather than forcing reality into two buckets
/// (<c>ErasureCascadeRegistry.ErasureColumnDisposition</c>).
/// </summary>
public enum JobAdSiteKind
{
    /// <summary>
    /// The site restricts to <c>Status == JobAdStatus.Active</c> (directly, or through a helper /
    /// composition whose predicate is Active-only, e.g. <c>JobAdSearchComposition.ApplyFilter</c>).
    /// The safe, conforming baseline — it needs no written reason, because "we only surface live ads"
    /// is the default a jobseeker expects.
    /// </summary>
    ActiveOnly,

    /// <summary>
    /// The site deliberately admits non-Active rows — the detail path that still explains WHY an
    /// archived ad was a match (#805-3), a user's own application/saved record that must show its ad
    /// whatever the ad's lifecycle, the erasure read that must see every carrier of the PII. This is
    /// a load-bearing exception, so it carries a <b>written reason</b>: an unexplained AnyStatus is
    /// exactly the "a read path presents an ad the product may no longer present" defect #887 exists
    /// to surface.
    /// </summary>
    AnyStatus,

    /// <summary>
    /// The site MUTATES or INSERTS <c>JobAds</c> — a bulk <c>ExecuteUpdateAsync</c> writer, or a
    /// <c>.Add</c>. It carries a <b>written reason</b> naming its lifecycle gate (or its deliberate
    /// absence). The IL scan cannot tell a <c>.Where().ExecuteUpdate</c> write from a
    /// <c>.Where().ToList</c> read — both are one <c>get_JobAds</c> call — so a writer must be
    /// classified, never scoped out; scoping it out would dig a fail-open hole exactly where the
    /// lifecycle logic is most irreversible (the erased-tombstone resurrection hazard the two bulk
    /// archival writers guard — #842 / CTO 2026-07-16 B7/B8g).
    /// </summary>
    WritePath,
}

/// <summary>
/// One classified <c>get_JobAds</c> site: its kind, a human <paramref name="Note"/> locating it
/// (which query in the method, and what it does), and — for <see cref="JobAdSiteKind.AnyStatus"/>
/// and <see cref="JobAdSiteKind.WritePath"/> — a written <paramref name="Reason"/>.
/// </summary>
public sealed record JobAdSiteDecision(JobAdSiteKind Kind, string Note, string? Reason = null);

/// <summary>
/// A raw-SQL read of <c>job_ads</c> this IL scan is STRUCTURALLY blind to — its lifecycle predicate
/// lives in a SQL string and emits no <c>get_JobAds</c> instruction.
/// <see cref="JobAdLifecycleReadRegistryTests"/> reflects each one and requires the named method to
/// still exist, so a rename cannot silently drop a raw-SQL lifecycle read out of the disclosure.
/// </summary>
public sealed record RawSqlNonReach(string TypeFullName, string Method, string Why);

/// <summary>
/// The lifecycle read-path registry for <c>JobAds</c> (#887) — every backend <c>get_JobAds</c> site
/// in the production assemblies, classified, with a written reason where the kind demands one.
/// <c>JobAdLifecycleReadRegistryTests</c> pins it against an exhaustive Mono.Cecil IL scan of every
/// production assembly: a site with no decision, or a method whose declared decision count does not equal the
/// number of <c>get_JobAds</c> calls the scan finds in it, <b>breaks the build</b>, naming the method
/// and the number of decisions owed.
/// </summary>
/// <remarks>
/// <b>Why this type exists, and what it is NOT.</b> #864's D5 verdict is blunt: <i>"there is no
/// chokepoint. <c>JobAd</c> deliberately has no query filter (#821 retired the vacuous one; #805-3
/// needs archived ads visible)."</i> So the same defect — a read path presenting an ad the product
/// may no longer present — kept arriving from new directions and each was found by accident. A
/// source-string scan asserting <c>"MatchScorer contains a Status predicate"</c> is FORBIDDEN
/// (#864 D5/G4, #841): it is a grep wearing a prohibition's clothes, and a class named
/// <c>...StatusGateTests</c> reads as "archived ads can never carry a grade" — a sign saying "no
/// hole here" bolted over the holes it does not reach. This registry is the opposite: it does not
/// assert any site is Active-only; it forces every site to STATE what it decided, and it is
/// fail-closed because the Cecil scan enumerates the sites exhaustively. It generalises the column-granular
/// <c>ErasureCascadeRegistry</c> precedent from persisted columns to read/write SITES.
/// <para>
/// <b>"From the EF model" was infeasible and is reinterpreted (ADR 0113).</b> The precedent sweeps
/// <c>context.Model.GetEntityTypes()</c> → columns; the EF model has no representation of a LINQ call
/// site. The generalised enumerator therefore runs over compiled IL (Mono.Cecil), adapting the
/// shipping <c>ConnectionStringLeakageTests</c> harness. This is the one reinterpretation the CTO
/// ruling (<c>2026-07-17-887-lifecycle-registry-cto.md</c>, Q0) ratified.
/// </para>
/// <para>
/// <b>What this control does NOT reach — stated out loud, because a guard that overstates its reach
/// is the defect it exists to prevent (#841/#842 thesis, mirrored from <c>ErasureCascadeRegistry</c>'s
/// own stated non-reach):</b>
/// <list type="number">
/// <item><b>The frontend.</b> A grade cached and rendered client-side is invisible to a backend IL
/// scan (#864 D5; the #887 issue says so verbatim).</item>
/// <item><b>Raw-SQL reads — named in <see cref="KnownNonReaches"/>.</b> A read whose lifecycle
/// predicate lives in a raw SQL string emits no <c>get_JobAds</c> instruction, so the scan is
/// structurally blind to it.</item>
/// <item><b><c>.FromSql</c>-chained sites: the site IS enumerated (it calls <c>get_JobAds</c>) and
/// classified, but the lifecycle predicate inside the raw fragment is invisible</b> — the same
/// limitation the precedent already admits about port-SQL bodies.</item>
/// <item><b>Read/write is indistinguishable, and a 1-for-1 swap is not detected.</b> The count-pin
/// catches a NET-NEW read; it does not catch swapping one site for another within a method (count
/// unchanged), nor does it prove a site's declared decision matches its actual predicate.</item>
/// <item><b>The control pins SITES, not the TRUTH of each reason.</b> The written reason is prose a
/// reviewer reads.</item>
/// <item><b>A read reached only inside an expression tree.</b> <c>db.JobAds</c> inside an expression lambda
/// (a correlated <c>.Any()</c>, a <c>from j in db.JobAds</c> in a <c>SelectMany</c>) compiles to <c>ldtoken</c> and
/// <c>Expression.Property</c>, not a <c>get_JobAds</c> call, so the scan does not see it. Measured 2026-10-11 (#1666):
/// a throwaway <c>Expression&lt;Func&lt;IAppDbContext, bool&gt;&gt;</c> reading <c>db.JobAds.Any(...)</c> in Application
/// left the registry test green. Write a <c>JobAds</c> read at statement level.</item>
/// </list>
/// </para>
/// </remarks>
public static class JobAdLifecycleReadRegistry
{
    // Reusable decision factories keep the dictionary readable; the note/reason is what a reviewer
    // reads, so each is specific to its site.
    private static JobAdSiteDecision Active(string note) => new(JobAdSiteKind.ActiveOnly, note);
    private static JobAdSiteDecision Any(string note, string reason) =>
        new(JobAdSiteKind.AnyStatus, note, reason);
    private static JobAdSiteDecision Write(string note, string reason) =>
        new(JobAdSiteKind.WritePath, note, reason);

    private static IReadOnlyList<JobAdSiteDecision> One(JobAdSiteDecision d) => [d];

    /// <summary>
    /// The classified sites, keyed <c>Namespace.Type.Method</c> (the LOGICAL method — async state
    /// machines, iterators, lambdas and local functions are unwrapped back to the method that
    /// declared them by the scan). The value lists one <see cref="JobAdSiteDecision"/> per
    /// <c>get_JobAds</c> call the scan finds in that method; the test requires the list length to
    /// equal the observed count (SITE granularity, never METHOD granularity — the precedent's
    /// "COLUMN granularity, never DbSet" lesson, one level over).
    /// </summary>
    /// <remarks>
    /// <b>Only the list's LENGTH is machine-pinned.</b> The order/position of decisions within a
    /// method's list is human documentation — the machine never binds <c>decisions[i]</c> to IL
    /// site <c>i</c> (that binding would be reorder-fragile, the reason IL-ordinal keys were
    /// rejected). Which decision describes which query is what the Note prose is for.
    /// <para>
    /// <b>Same-name overloads in one type share one key</b> and their counts are SUMMED — the key
    /// carries no signature. Fail-closed regardless: a new overload's read still moves the summed
    /// count and breaks the build; its per-overload attribution is then documentation, like order.
    /// </para>
    /// </remarks>
    public static IReadOnlyDictionary<string, IReadOnlyList<JobAdSiteDecision>> Sites { get; } =
        new Dictionary<string, IReadOnlyList<JobAdSiteDecision>>(StringComparer.Ordinal)
        {
            // ════════════════════════════ ActiveOnly — the conforming reads ════════════════════════
            ["Jobbliggaren.Application.JobAds.Listing.ListedJobAdSnapshotSampler.SampleAsync"] =
                One(Active(".Where(JobAdPublication.IsListed(asOf)).OrderBy(Id).Select((Id, PublishedAt, six filter codes)) — the listed "
                    + "set behind the job sitemap and the public catalogue (ADR 0174, ADR 0176). IsListed gates on "
                    + "Active, the Platsbanken provenance and the deadline, the SQL form of JobAdPublication.Classify; the "
                    + "read projects the id, the publication date and the codes the catalogue filters on, and the snapshot "
                    + "keeps the ids and the codes (#2394).")),
            ["Jobbliggaren.Application.Insights.Publication.JobMarketPublicationSampler.CountAsync"] =
                One(Any(".Where(External.Source == Platsbanken).Where(PublishedAt in the week).GroupBy(län, group, Remote).Count() "
                    + "— the public job market figures (ADR 0212).",
                    "Counts imported ads by the week they were published, whatever became of them. Status-agnostic on "
                    + "purpose: a count that followed the status would change when an ad is erased and so tell that it "
                    + "was. It reads only fields Erase() and Archive() keep, and no id, text or employer; every count "
                    + "passes the privacy floor before it leaves the sampler.")),
            ["Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue.GetPublicJobAdCatalogueQueryHandler.Handle"] =
                One(Active(".Where(typedIds.Contains(j.Id)).Where(JobAdPublication.IsListed(now)) — one page of the "
                    + "public catalogue (ADR 0176). The ids are a slice of the listed-ad snapshot; the content is read "
                    + "and classified again now, so an ad that ended or was erased after the snapshot's read is absent. "
                    + "A narrow row: id, title, company name, kommun and län ids, publication date.")),
            ["Jobbliggaren.Application.JobAds.Queries.GetRelatedPublicJobAds.GetRelatedPublicJobAdsQueryHandler.Handle"] =
            [
                Active(".Where(j.Id == id).Where(JobAdPublication.IsListed(now)).Select(group, kommun, län, company, org.nr) — "
                    + "the related section's anchor (ADR 0182). The predicate is in the read, so a non-listed anchor reads no "
                    + "row and answers the same 404 whatever its state."),
                Active(".Where(JobAdPublication.IsListed(now)).Where(group == the anchor's, Id != the anchor, org.nr set and "
                    + "not the anchor's, company != the anchor's).OrderBy(CASE tier rank).ThenByDescending(PublishedAt)"
                    + ".ThenBy(Id).Take(CandidateWindow) — the related candidates, read and classified per request. A narrow "
                    + "row: id, title, company name, org.nr (the handler's own key), kommun and län ids, publication date."),
            ],
            ["Jobbliggaren.Application.CompanyWatches.Queries.NewFollowedCompanyAdSet.NewHits"] =
                One(Active("join JobAds where j.Status == Active — the single definition of the follow "
                    + "rail's new-ad set, shared by the /oversikt count and the destination it links to "
                    + "(#1576, #913 B4g witness). The count handler no longer holds this read; it "
                    + "composes this one.")),
            ["Jobbliggaren.Application.CompanyWatches.Queries.ListNewFollowedCompanyAds.ListNewFollowedCompanyAdsQueryHandler.Handle"] =
                One(Active("join JobAds for the ad columns of /foretag/bevakade/nya (#1576). NO Status "
                    + "predicate at this site: the lifecycle gate lives in NewFollowedCompanyAdSet"
                    + ".NewHits, which this query composes onto, so the decision is INHERITED and "
                    + "cannot diverge from the count that shares it. A surface that RENDERS the ads "
                    + "owes the decision more than one that counts them: an archived ad here would be "
                    + "a visible row the count did not count — #864 read from the other end.")),
            ["Jobbliggaren.Application.NotificationFeed.Sources.FollowedCompanyAdFeedSource.ReadBoundedAsync"] =
                One(Active("join JobAds for the ad columns of the notification bell's followed-company rows "
                    + "(#1666). NO Status predicate at this site: the gate is INHERITED from "
                    + "NewFollowedCompanyAdSet.NewHits, which the window composes onto — the same posture as "
                    + "ListNewFollowedCompanyAdsQueryHandler.Handle, so the bell cannot show an ad the count "
                    + "beside it did not count.")),
            ["Jobbliggaren.Application.NotificationFeed.Sources.FollowedCompanyAdFeedSource.ReadUnreadBeyondWindowAsync"] =
            [
                Active("join JobAds for the ad columns of the newest unread ads on the COMMON path (#2130): "
                    + "grouped by ad over NewFollowedCompanyAdSet.NewHits, then joined for the display columns. "
                    + "NO Status predicate at this site: the gate is INHERITED from NewHits, which the grouping "
                    + "composes onto exactly as the window does, so a row listed here is one the count beside it "
                    + "counted."),
                Active("join JobAds for the ad columns of the unread ads the window never reached, on the GRADE "
                    + "path (#2130, first built for #2130 PR 1). NO Status predicate at this site: the gate is "
                    + "INHERITED from NewFollowedCompanyAdSet.NewHits, which this read composes onto exactly as the "
                    + "window does, and only ads the counted hits already named are kept, so a row listed here is "
                    + "one the count beside it counted."),
            ],
            ["Jobbliggaren.Application.NotificationFeed.Sources.CompanyWatchCriterionAdFeedSource.ReadAsync"] =
            [
                Active("join JobAds for the ad columns of the notification bell's Branschbevakning rows (#1663 PR 3, "
                    + "ADR 0175 D8). NO Status predicate at this site: the gate is INHERITED from "
                    + "NewCriterionAdSet.NewHits, which the window composes onto, so the bell cannot show an ad the "
                    + "Översikt pill and the page of new ads beside it did not count."),
                Active("join JobAds for the ad columns of the newest unread Branschbevakning ads the window left out "
                    + "because read hits crowded them out (#1663 PR 3). NO Status predicate at this site: the gate is "
                    + "INHERITED from NewCriterionAdSet.NewHits, which the grouping composes onto exactly as the window "
                    + "does, so a row listed here is one the count beside it counted."),
            ],
            ["Jobbliggaren.Application.NotificationFeed.Sources.MatchFeedSource.ReadAsync"] =
            [
                Active("join JobAds for the ad columns of the notification bell's match rows (#1666). NO "
                    + "Status predicate at this site: the gate is INHERITED from NewMatchSet.Matches, which "
                    + "the list composes onto, so a row and the count beside it share one lifecycle decision."),
                Active("join JobAds for the ad columns of the newest unread matches the newest-first list left "
                    + "out because read rows crowded them out (#2130). NO Status predicate at this site: the gate "
                    + "is INHERITED from NewMatchSet.Matches, which this read composes onto exactly as the list "
                    + "does, and it names only rows the count beside it counted."),
            ],
            ["Jobbliggaren.Application.CompanyWatches.Queries.BrowseCriterionAds.BrowseCriterionAdsQueryHandler.LoadPageAsync"] =
                One(Active("load JobAds by id for the ad columns of a smart watch's ad list "
                    + "(/foretag/branschbevakningar/[id]/annonser, #1559). NO Status predicate at this "
                    + "site, and it is INHERITED rather than absent: the ids come from the browse "
                    + "port's join, whose SQL carries `j.status = @ad_status` and the last application day (#2279) as its whole ad-side "
                    + "exclusion, and the headline count on the same screen is produced by the SAME "
                    + "predicate in the same statement family. Re-stating Active here would create a "
                    + "second gate that could drift from the one that produced the ids — and an "
                    + "archived ad rendered under a count that excluded it is #864 read from the "
                    + "other end. Pinned end-to-end by CompanyWatchCriteriaEndpointsTests"
                    + ".Ad_browse_excludes_archived_ads_and_unmatched_employers. "
                    + "#1656 (b): the site moved from Handle to this shared loader, and it now serves "
                    + "BOTH arms. The filtered arm's ids inherit the SAME exclusion twice over — "
                    + "ListActiveAdIdsAsync carries the identical `AdsFromWhere`, and "
                    + "FilterToMatchingAsync re-applies Status == Active on top — so neither arm "
                    + "can hand this loader an archived ad.")),
            ["Jobbliggaren.Application.CompanyWatches.Queries.NewCriterionAdSet.NewHits"] =
                One(Active("ADR 0175 D7 - join j in db.JobAds where j.Status == Active: the one definition of a "
                    + "Branschbevakning's new hits, behind the Översikt count and the page of new ads, so neither can "
                    + "show an ad that left Active.")),
            ["Jobbliggaren.Application.CompanyWatches.Queries.ListNewCriterionAds.ListNewCriterionAdsQueryHandler.Handle"] =
                One(Active("ADR 0175 D7 - the projection join onto NewCriterionAdSet.NewHits, which already gates "
                    + "j.Status == Active; the page renders only ads that set admits.")),
            ["Jobbliggaren.Application.CompanyWatches.Queries.NewCriterionAdSet.HitsWhoseAdLeftActive"] =
                One(Active("ADR 0175 D10 - the Active ad ids whose COMPLEMENT the Branschbevakning scan purges from the "
                    + "hit table: positive polarity (j.Status == Active), so an Archived or Erased ad, any later "
                    + "status and a missing ad row are all purged; no job_ads row is written.")),
            ["Jobbliggaren.Application.CompanyWatches.Jobs.CompanyWatchScan.CompanyWatchScanJob.ScanUserAsync"] =
                One(Active(".Where(j.Status == Active && CreatedAt > since && watchedOrgNrs.Contains(orgNr)) — new-ad scan for followed companies.")),
            ["Jobbliggaren.Application.Companies.Queries.LookupCompany.LookupCompanyQueryHandler.Handle"] =
                One(Active(".CountAsync(orgNr == x && j.Status == Active) — the company's active-ad count (#864 C3 class).")),
            ["Jobbliggaren.Application.JobAds.Queries.SuggestJobAdTerms.SuggestJobAdTermsQueryHandler.Handle"] =
                One(Active(".Where(j.Status == Active).Where(title LIKE pattern) — the public title autosuggest (#913 B5-equivalent surface).")),
            ["Jobbliggaren.Infrastructure.JobAds.EmployerDisambiguationQuery.SuggestActiveEmployersQuery"] =
                One(Active(
                    ".Where(j.Status == Active && org.nr != null && Like(lower(Company.Name), pattern)).GroupBy(org.nr) "
                    + "— the /jobb typeahead's employer branch (#1546). Deliberately NOT the sibling SearchAsync below: "
                    + "selecting a suggestion navigates to ?employer=, which ApplyFilter scopes to Active, so an "
                    + "employer with only archived ads would be a chip with no target and an ad count the chip then "
                    + "contradicts.")),
            ["Jobbliggaren.Infrastructure.JobAds.JuniorItJobAdQuery.CountByMunicipalityAsync"] =
                One(Active("JobAdSearchComposition.ApplyListedFilter(JobAds, resolved, now).GroupBy(kommun id).Select(id, count) "
                    + "- the open junior IT list's total under the visitor's filter (ADR 0186, ADR 0187; #2297). "
                    + "ApplyListedFilter gates on JobAdPublication.IsListed(now), and the resolved criteria come from "
                    + "PublicJobAdFilter.ToJuniorItCriteria, so the junior membership is always in it. Only the kommun id and a "
                    + "count leave the query.")),
            ["Jobbliggaren.Infrastructure.JobAds.JuniorItJobAdQuery.ReadPageAsync"] =
                One(Active("JobAdSearchComposition.ApplyListedFilter(JobAds, resolved, now).ApplySort(PublishedAtDesc | "
                    + "ExpiresAtAsc).Skip().Take() - one page of the open junior IT list under the visitor's filter (ADR 0186, "
                    + "ADR 0187; #2297), read per request. A narrow row: id, title, company name, kommun and län ids, "
                    + "publication date, last publication day.")),
            ["Jobbliggaren.Infrastructure.JobAds.JuniorItJobAdQuery.CountOptionsAsync"] =
            [
                Active("ApplyListedFilter(JobAds, filter without its place axis, now).GroupBy(kommun id, län id, remote) - the "
                    + "list's kommun, län and distans options (#2297). Only the ids, the remote flag and a count leave the "
                    + "query."),
                Active("ApplyListedFilter(JobAds, filter without its occupation group, now).GroupBy(group id) - the list's "
                    + "occupation-group options (#2297). Only the id and a count leave the query."),
                Active("ApplyListedFilter(JobAds, filter without its employment type, now).GroupBy(employment-type id) - the "
                    + "list's employment-type options (#2297). Only the id and a count leave the query."),
                Active("ApplyListedFilter(JobAds, filter without its worktime extent, now).GroupBy(worktime-extent id) - the "
                    + "list's worktime-extent options (#2297). Only the id and a count leave the query."),
            ],
            ["Jobbliggaren.Infrastructure.JobAds.JuniorItJobAdQuery.MeetsFloorAsync"] =
                One(Active("PublicListFloor.Outcome(ApplyListedFilter(JobAds, the criteria of no axis, now)).Any() - whether "
                    + "the whole open junior IT list meets the floor for indexing (ADR 0166, the Amendment 2026-11-22), read "
                    + "per request over the unfiltered list whatever the visitor chose. The organisation number and the "
                    + "company name stay inside the statement; only a boolean leaves the query.")),
            ["Jobbliggaren.Application.JobAds.Jobs.ClassifyJuniorJobAds.ClassifyJuniorJobAdsJob.RunAsync"] =
                One(Active(".Where(JobAdPublication.IsListed(now)).Where(group in enabled fields).Where(no current assessment)"
                    + ".Select(narrow projection) — the junior classification sweep's selection (ADR 0187): only listed ads are "
                    + "classified, as a narrow projection (id, external id, post-scrub title and text, group, experience mark, "
                    + "input fingerprint); job_ads is never written.")),
            ["Jobbliggaren.Application.JobAds.Jobs.ClassifyJuniorJobAds.ClassifyJuniorJobAdsJob.PurgeErasedAsync"] =
                One(Any("db.JobAds.Where(j.Status == Erased), composed into the load of the assessments to remove — the "
                        + "sweep's purge of assessments left on erased ads (ADR 0187 D3).",
                    "Reads ERASED ads only, deliberately: it removes the assessment a sweep wrote while racing an Art. 17 "
                    + "erasure, so no verdict or text fingerprint outlives the next tick on a tombstone. Only the ad's id "
                    + "reaches the query; no ad value leaves it.")),
            ["Jobbliggaren.Application.Admin.JuniorJobAds.Queries.ListJuniorJobAds.ListJuniorJobAdsQueryHandler.Handle"] =
                One(Active(".Where(JobAdPublication.IsListed(now)).Where(group in enabled fields).Join(assessments) — the "
                    + "admin junior queue's three tabs (ADR 0187, security-auditor m2): a closed or erased ad never reaches "
                    + "it. A narrow row: id, title, company name, kommun id, dates, the verdict, its rule id and the decision.")),
            ["Jobbliggaren.Application.Admin.JuniorJobAds.Commands.DecideJuniorJobAd.DecideJuniorJobAdCommandHandler.Handle"] =
                One(Active(".Where(JobAdPublication.IsListed(now)).Where(group in enabled fields) inside the assessment load's "
                    + "EXISTS — only a listed ad in an enabled field can be decided (ADR 0187); the ad itself is not loaded.")),
            ["Jobbliggaren.Application.Matching.Queries.NewMatchSet.MatchesWhoseAdLeftActive"] =
                One(Active("ADR 0208 - the Active ad ids whose COMPLEMENT EndedAdMatchRetentionJob deletes from "
                    + "user_job_ad_matches: positive polarity (j.Status == Active), so an Archived or Erased ad and any "
                    + "later status are included; no job_ads row is written.")),
            ["Jobbliggaren.Application.Matching.Queries.NewMatchSet.Matches"] =
                One(Active("join JobAds where j.Status == Active — the single definition of the user's new "
                    + "matches, shared by the uncapped new-match count (#913 B3 witness), the notification "
                    + "bell's match source (#1666) and the ads that source holds, which the follow source leaves "
                    + "out (#2158). The count handler no longer holds this read; it composes this one.")),
            ["Jobbliggaren.Application.Matching.Queries.GetMyMatches.GetMyMatchesQueryHandler.Handle"] =
                One(Active("join JobAds where j.Status == Active — the /matchningar list (#864 PR-A gate).")),
            ["Jobbliggaren.Application.JobSeekers.Commands.UpdateMatchPreferences.UpdateMatchPreferencesCommandHandler.Handle"] =
                One(Any("join JobAds on the user's stored matches — the ones a removed religious occupation gave are deleted (#2512).",
                    reason: "an ended or erased ad keeps its occupation group, so its match still says what the choice said; nothing is presented")),
            ["Jobbliggaren.Application.PeriodicReport.MatchReportSection.Listable"] =
                One(Active("join JobAds where ad.Status == Active and its last day has not passed — the one filter behind both who has a match to report and the rows it claims and lists (#2118, ADR 0211). An ended ad's row is left for EndedAdMatchRetentionJob.")),
            ["Jobbliggaren.Application.PeriodicReport.MatchReportSection.ReadMatchesPageAsync"] =
                One(Active("join JobAds where ad.Status == Active — the rows the /matchningar list shows, by that list's own predicate, order and cap (ADR 0120, ADR 0211).")),
            ["Jobbliggaren.Application.PeriodicReport.MatchReportSection.MailedTop"] =
                One(Active("join JobAds where ad.Status == Active and its last day has not passed — the Top matches the Toppmatch mail has sent, listed again by the report (#1665, ADR 0211).")),
            ["Jobbliggaren.Application.PeriodicReport.MatchReportSection.ReadOthersAsync"] =
                One(Active("join JobAds where ad.Status == Active and its last day has not passed — the Good and Top matches the report counts and does not list (ADR 0211).")),
            ["Jobbliggaren.Application.PeriodicReport.CriterionReportSection.UsersWithRows"] =
                One(Active("join JobAds where ad.Status == Active and its last day has not passed — who has a Branschbevakning's ad to report (#1665, ADR 0211).")),
            ["Jobbliggaren.Application.PeriodicReport.CriterionReportSection.ReadAsync"] =
                One(Active("NewCriterionAdSet.NewHits, whose own join is Active-gated, joined to JobAds for the title and employer and for the last day (#1665, ADR 0211).")),
            ["Jobbliggaren.Application.PeriodicReport.FollowedCompanyReportSection.UsersWithRows"] =
                One(Active("join JobAds where j.Status == Active and its last day has not passed — who has a followed company's ad to report (ADR 0211).")),
            ["Jobbliggaren.Application.PeriodicReport.FollowedCompanyReportSection.ReadAsync"] =
                One(Active("NewFollowedCompanyAdSet.NewHits, whose own join is Active-gated, joined to JobAds for the title and employer and for the last day (ADR 0211).")),
            ["Jobbliggaren.Application.Matching.Jobs.BackgroundMatching.BackgroundMatchingJob.ReadCandidatesAsync"] =
                One(Active(".Where(j.Status == Active && CreatedAt > since) — the run's one candidate read, sliced per user in memory (#864 D1/B8, ADR 0161 D3).")),
            ["Jobbliggaren.Application.Matching.Jobs.BackgroundMatching.TopMatchMailDispatcher.DispatchAsync"] =
                One(Active("join JobAds where j.Status == Active — the Toppmatch mail's claim and display set in one query (ADR 0161 D5/D6, #864).")),
            ["Jobbliggaren.Application.Landing.Jobs.RefreshLandingStats.RefreshLandingStatsJob.RunAsync"] =
            [
                Active("activeCount: .Where(j.Status == Active).CountAsync — the public landing 'active ads' stat (#913 B6)."),
                Active("newToday: .Where(j.Status == Active && PublishedAt >= todayStart).CountAsync — the public 'new today' stat (#913 B6). The boundary is Swedish midnight via ISwedishCalendar, not UTC (ADR 0064 Amendment 2026-07-28)."),
            ],
            ["Jobbliggaren.Infrastructure.JobAds.JobAdSearchQuery.SearchAsync"] =
                One(Active("db.JobAds → JobAdSearchComposition.ApplyFilter, whose SPOT predicate is j.Status == Active (#913 B1 — the anonymous /jobb search).")),
            ["Jobbliggaren.Infrastructure.JobAds.JobAdSearchQuery.CountAsync"] =
                One(Active("db.JobAds → ApplyFilter (j.Status == Active SPOT); the /jobb total-count over the filtered Active set.")),
            ["Jobbliggaren.Infrastructure.JobAds.JobAdSearchQuery.FacetCountsAsync"] =
                One(Active("db.JobAds → ApplyFilter (j.Status == Active SPOT); per-option facet counts over the Active set.")),
            ["Jobbliggaren.Infrastructure.JobAds.JobAdSearchQuery.CountNewSinceAsync"] =
                One(Active("db.JobAds → ApplyFilter (j.Status == Active SPOT) + .Where(CreatedAt > since); #312 saved-search 'nya träffar' count — windowed over the Active set, so an archived ad can never be counted (#864-immune by construction).")),
            ["Jobbliggaren.Infrastructure.JobAds.PerUserJobAdSearchQuery.SearchPerUserAsync"] =
                One(Active("db.JobAds → ApplyFilter (j.Status == Active SPOT) then ApplyStatusFilter (per-user saved/applied); the base set is Active.")),
            ["Jobbliggaren.Infrastructure.JobAds.PerUserJobAdSearchQuery.CountPerUserAsync"] =
                One(Active("db.JobAds → ApplyFilter (j.Status == Active SPOT); the per-user list total-count over the Active set.")),
            ["Jobbliggaren.Infrastructure.JobAds.PerUserJobAdSearchQuery.FacetCountsPerUserAsync"] =
                One(Active("db.JobAds → ApplyFilter (j.Status == Active SPOT) then ApplyStatusFilter; per-option facet counts over the ads the user's view shows (#2565).")),
            ["Jobbliggaren.Infrastructure.JobAds.PerUserJobAdSearchQuery.SearchByStatusAsync"] =
                One(Active("db.JobAds → ApplyFilter (j.Status == Active SPOT) then ApplyStatusFilter; the base set is Active.")),
            ["Jobbliggaren.Infrastructure.JobAds.PerUserJobAdSearchQuery.CountPerUserByEmployerAsync"] =
                One(Active(".Where(orgNrs.Contains(orgNr) && j.Status == Active).GroupBy(orgNr) — per-employer active counts (#864 C1 class).")),
            ["Jobbliggaren.Infrastructure.JobAds.PerUserJobAdSearchQuery.FilterToMatchingAsync"] =
                One(Active(".FromSql(id = ANY(ids)).Where(j.Status == Active) — the claim/drain candidate set (#886 M1; only live ads drain).")),
            ["Jobbliggaren.Infrastructure.Matching.MatchScorer.ScoreBatchAsync"] =
                One(Active(".FromSql(id = ANY(ids)).Where(j.Status == Active) — the batch scorer (#864 PR-B B1).")),
            ["Jobbliggaren.Infrastructure.Matching.MatchScorer.ScoreFullBatchAsync"] =
                One(Active(".FromSql(id = ANY(ids)).Where(j.Status == Active) — the full batch scorer (#864 PR-B B2).")),
            ["Jobbliggaren.Infrastructure.JobAds.SnapshotMisses.JobAdSnapshotMissTracker.CountActiveJobAdsAsync"] =
                One(Active(".Where(j.Status == Active && External.Source == source).CountAsync — the parsed-total for retention thresholds.")),
            ["Jobbliggaren.Infrastructure.JobAds.SnapshotMisses.JobAdSnapshotMissTracker.CountArchiveCandidatesAsync"] =
                One(Active(".Where(j.Status == Active && External... && EXISTS miss >= threshold) — mirrors the archival writer's select for count parity.")),

            // ════════════════════════════ AnyStatus — deliberately admits non-Active ════════════════
            ["Jobbliggaren.Application.JobAds.Queries.GetJobAd.GetJobAdQueryHandler.Handle"] =
                One(Any(
                    ".Where(j.Id == id).Select(... j.Status.Value ...) — the ad detail page.",
                    "THE detail page. #805-3: an archived ad is deliberately shown here with its grade and an "
                    + "explanation of why it matched, so it must NOT gate on Active. It projects Status.Value so "
                    + "the surface can label the lifecycle; an Erased ad is turned into a 410 by this same "
                    + "handler AFTER the read (the read itself stays status-agnostic).")),
            ["Jobbliggaren.Application.JobAds.Queries.GetPublicJobAd.GetPublicJobAdQueryHandler.Handle"] =
            [
                Any(
                    ".Where(j.Id == id).Select(j.Status, j.ExpiresAt, External?.Source) — the anonymous detail's publication facts.",
                    "The public detail (ADR 0160) must SEE every status to answer it truthfully: an Archived, "
                    + "past-deadline or Erased ad gets the shared neutral 410 and a never-imported one the unknown-id "
                    + "404. Gating the read on Active would turn all of those into a 404 that says we never held the "
                    + "ad. Publication itself is decided after the read by JobAdPublication.Classify."),
                Any(
                    ".Where(j.Id == id).Select(... content ...) — the anonymous detail's content, read only for a Listed ad.",
                    "Read only after the facts classified the ad Listed, and classified again from this row, since "
                    + "the two reads share no transaction: an ad archived or erased in between gets the same 410 as "
                    + "if it had been so at the first read. Gating this read on Active would still miss the deadline "
                    + "and the provenance, which only JobAdPublication.Classify decides."),
            ],
            ["Jobbliggaren.Application.SavedJobAds.Queries.ListSavedJobAds.ListSavedJobAdsQueryHandler.Handle"] =
                One(Any(
                    ".GroupJoin(db.JobAds).SelectMany(DefaultIfEmpty()) — LEFT join enriching saved (bookmarked) ads.",
                    "A bookmarked ad is the user's own record; its lifecycle must not filter her list. A missing or "
                    + "Erased ad projects as null and reuses the 'Annonsen är borttagen' orphan row (#842). Gating on "
                    + "Active would silently drop bookmarks of archived ads she still wants to see.")),
            ["Jobbliggaren.Application.SavedJobAds.Commands.SaveJobAd.SaveJobAdCommandHandler.Handle"] =
                One(Any(
                    ".AnyAsync(j.Id == id && j.Status != Erased) — existence check before bookmarking.",
                    "A user may bookmark an ad that is Active OR Archived, but not an Erased tombstone: 'Status != "
                    + "Erased' denies only the erased row, by design, and admitting Archived is deliberate (she can "
                    + "save an ad that has since been archived). This is a save action on a real ad, not a surfacing.")),
            ["Jobbliggaren.Application.Applications.Queries.GetPipeline.GetPipelineQueryHandler.Handle"] =
                One(Any(
                    ".GroupJoin(db.JobAds).SelectMany(DefaultIfEmpty()) — LEFT join enriching the pipeline applications.",
                    "An application references an ad that may since have been archived or erased; the pipeline is the "
                    + "user's own record and must show it regardless of the ad's lifecycle (no ad row → JobAdGuid null, "
                    + "handled downstream). #805-3 class — gating on Active would erase the user's own applications. "
                    + "An Erased tombstone keeps its row but the projection swaps summary identity to the applicant's "
                    + "own AdSnapshot — empty identity without one (#892 CTO R1/R5); the join stays status-agnostic.")),
            ["Jobbliggaren.Application.Applications.Queries.GetEmployerApplicationHistory.GetEmployerApplicationHistoryQueryHandler.Handle"] =
                One(Any(
                    ".GroupJoin(db.JobAds).SelectMany(DefaultIfEmpty()) — LEFT join deriving employer/org.nr on applications.",
                    "Enriches the user's application history with the ad's employer; the ad may be archived/erased and "
                    + "the history must still list the application (org.nr is null when the ad has aged out — #824). "
                    + "Gating on Active would drop the user's own record. An Erased ad's org.nr is nulled by Erase(), "
                    + "so it joins the SAME dropped residue: the snapshot carries no org.nr, this is functionally "
                    + "unfixable and documented, never name-guessed (#892 CTO R4; #824 owns the residue bucket).")),
            ["Jobbliggaren.Application.Applications.Queries.GetEmployerApplicationCountBatch.GetEmployerApplicationCountBatchQueryHandler.Handle"] =
                One(Any(
                    ".GroupJoin(db.JobAds).SelectMany(DefaultIfEmpty()) — LEFT join deriving org.nr per application.",
                    "'Have I applied to this employer?' counts over the user's own applications; the referenced ad may "
                    + "be archived. A NULL org.nr (aged-out ad, #824) drops out, never gated on Active — gating would "
                    + "undercount her real applications. Erased ads join the same NULL-org.nr residue (Erase() nulls "
                    + "the column; the snapshot holds no org.nr) — an undercount is safe, a name-guessed overcount is "
                    + "not, so the drop is documented rather than 'fixed' (#892 CTO R4, identical class to History).")),
            ["Jobbliggaren.Application.Applications.Queries.GetApplications.GetApplicationsQueryHandler.Handle"] =
                One(Any(
                    ".GroupJoin(db.JobAds).SelectMany(DefaultIfEmpty()) — LEFT join enriching the applications list.",
                    "The applications list is the user's own record; an archived/erased referenced ad must still "
                    + "appear (j == null → JobAdGuid null, deliberate). #805-3 class — gating on Active would drop "
                    + "applications whose ad has since been archived. An Erased tombstone keeps its row but the "
                    + "projection swaps summary identity to the applicant's own AdSnapshot — empty identity without "
                    + "one, the '[raderad]' sentinel never crosses the boundary (#892 CTO R1/R5).")),
            ["Jobbliggaren.Application.Applications.Queries.GetActivityReport.GetActivityReportQueryHandler.Handle"] =
                One(Any(
                    ".GroupJoin(db.JobAds).SelectMany(DefaultIfEmpty()) — LEFT join for the Arbetsförmedlingen activity report.",
                    "The activity report lists the user's applications for AF; a referenced ad's lifecycle must not "
                    + "filter it (an archived ad she applied to still counts as activity). No ad row → null, handled "
                    + "in the projection. An Erased ad's employer/title fall back to the applicant's AdSnapshot — the "
                    + "Art. 17(3)(e) retention ground finally READS the column it argued for (#892 CTO §14.3/R1); "
                    + "absent a snapshot the projection emits null, never the tombstone sentinel (R5).")),
            ["Jobbliggaren.Application.Applications.Queries.GetApplicationById.GetApplicationByIdQueryHandler.Handle"] =
                One(Any(
                    ".Where(j.Id == jobAdId).Select(JobAdSummaryDto(... j.Status.Value)) — the application's referenced ad.",
                    "The application detail shows the ad it references; the ad may be archived/erased and must still "
                    + "render (it projects Status.Value so the surface labels the lifecycle). #805-3 class. An Erased "
                    + "summary swaps identity to the aggregate's already-materialised AdSnapshot in plain C# after "
                    + "the query — empty identity without one (#892 CTO R1/R5); the by-id load stays status-agnostic.")),
            ["Jobbliggaren.Application.Applications.Commands.CreateApplicationFromJobAd.CreateApplicationFromJobAdCommandHandler.Handle"] =
                One(Any(
                    ".Where(j.Id == jobAdId).Select(JobAdSnapshotSource) — snapshot the ad's fields at apply time.",
                    "Snapshots the ad's fields into the application at apply time by id; the LOAD is status-agnostic "
                    + "(one projection, Status carried out) and an Archived ad still captures — a frozen legal record "
                    + "(ADR 0086). An ERASED tombstone refuses with 410 Gone BEFORE capture (#892 CTO R3): freezing "
                    + "''/'[raderad]' into a permanent snapshot was the write-path half of the #D3 defect.")),
            ["Jobbliggaren.Application.JobAds.Commands.ArchiveExternalJobAd.ArchiveExternalJobAdCommandHandler.Handle"] =
                One(Any(
                    ".Where(External.Source == source && External.ExternalId == externalId).FirstOrDefault() — load-for-mutate.",
                    "Loads the tracked aggregate by its ingest key to transition it to Archived; the load must be "
                    + "status-agnostic because the Archive() transition guard lives in the aggregate (which refuses an "
                    + "Erased ad — the gate belongs there, not in this lookup).")),
            ["Jobbliggaren.Application.JobAds.Jobs.Common.JobAdRefetchBackfillRunner.RunAsync"] =
                One(Any(
                    ".Where(nullColumnPredicate && External.Source == source).Select(ExternalId) — an id/external-id stream.",
                    "A generic backfill re-fetch runner selects ads missing a column (a null-column predicate) for "
                    + "re-import; status-agnostic — backfill operates on any ad missing the data, Active or Archived. "
                    + "Not a user-facing surface.")),
            ["Jobbliggaren.Application.JobAds.Jobs.BackfillJobAdExtractedTerms.BackfillJobAdExtractedTermsJob.RunAsync"] =
            [
                Any(".Where(ExtractedLexemes == null).Select(Id) — the id stream of never-extracted ads.",
                    "Selects ads never term-extracted (extracted_lexemes IS NULL) for backfill; status-agnostic — any "
                    + "ad missing extracted terms is re-extracted, Active or Archived. A housekeeping job, no surfacing."),
                Any("scopedDb.JobAds.FirstOrDefault(j.Id == id) — per-item load-for-mutate.",
                    "Loads each ad by id to re-extract and persist its terms; status-agnostic backfill load, one item "
                    + "at a time in its own scope. No lifecycle surfacing decision is made."),
            ],
            ["Jobbliggaren.Application.JobAds.Jobs.BackfillRecruiterContactScrub.BackfillRecruiterContactScrubJob.RunAsync"] =
            [
                Any(".Where(External != null && j.Status != Erased).Select(Id) — the id stream for the Art. 25 scrub.",
                    "Selects external ads for the recruiter-contact scrub backfill, excluding only the Erased tombstone "
                    + "(Status != Erased); admits Active AND Archived deliberately — an archived ad still holds recruiter "
                    + "contact text that must be scrubbed (#842 Tier A / #911)."),
                Any("scopedDb.JobAds.FirstOrDefault(j.Id == id) — per-item load-for-scrub.",
                    "Loads each ad by id to apply the contact scrub; status-agnostic within {Active, Archived} by the "
                    + "same #842 requirement — the scrub runs on any non-Erased ad, one item at a time in its own scope."),
            ],
            ["Jobbliggaren.Infrastructure.JobAds.RecruiterErasureMatchQuery.FindJobAdsAsync"] =
                One(Any(
                    "re-fetch .Where(typedIds.Contains(j.Id)) of the ids the raw match SQL returned.",
                    "Art. 17 erasure must load the matched ads regardless of lifecycle to erase recruiter PII from them; "
                    + "gating on Active would leave archived ads carrying her data unerased. The erased exclusion is "
                    + "applied by the raw match SQL upstream (see KnownNonReaches — the SQL predicate is scan-invisible).")),
            ["Jobbliggaren.Application.JobAds.Commands.EraseRecruiterAds.EraseRecruiterAdsCommandHandler.Handle"] =
            [
                Any("var jobAds = db.JobAds ... — the primary erasure read of matched ads.",
                    "Art. 17 erasure loads ads carrying the recruiter's PII regardless of status — an archived ad still "
                    + "holds her data and must be erased. Gating on Active would leave her data behind on archived ads."),
                Any("var stragglers = db.JobAds ... — a second-pass load of any remaining matched ads.",
                    "The straggler pass loads any remaining matched ads to complete the erasure in the same request; "
                    + "status-agnostic by the same Art. 17 requirement (every carrier of her data is reached)."),
            ],
            ["Jobbliggaren.Infrastructure.JobAds.JobAdEmployerReader.GetOrganizationNumbersByJobAdIdsAsync"] =
                One(Any(
                    ".FromSql(id = ANY(ids)).Select(org.nr) — resolve org.nr for a given set of ad ids.",
                    "Resolves org.nr for already-resolved ad ids the caller supplies; status-agnostic — the org.nr is "
                    + "read for whatever ids are passed, regardless of the ad's lifecycle. The FromSql fragment carries "
                    + "no status predicate (id membership only).")),
            ["Jobbliggaren.Infrastructure.JobAds.EmployerDisambiguationQuery.SearchAsync"] =
                One(Any(
                    ".Where(org.nr != null && ILike(Company.Name, pattern)).GroupBy(org.nr) — employer disambiguation.",
                    "Resolves an employer (org.nr) by a company-name search for company-following (#560); status-agnostic "
                    + "by design — an employer exists to be followed whether or not its current ads are Active, so an "
                    + "employer with only archived ads is still offered. Confirmed product decision (Klas, 2026-07-17): "
                    + "following an employer is a bet on its FUTURE ads, so the picker deliberately offers employers "
                    + "whose current ads are all archived.")),
            ["Jobbliggaren.Application.CompanyWatches.Queries.ListCompanyWatches.ListCompanyWatchesQueryHandler.Handle"] =
            [
                Any("pnrShapedAdOrgNrs: .Where(orgNr Length==10 && 3rd digit '0'/'1').Select(orgNr).Distinct() — the bounded pnr-shaped ad set used to resolve an enskild-firma watch HMAC token back to its plaintext org.nr (#544, ADR 0090 D5); only runs when the user holds ≥1 enskild follow.",
                    "Status-agnostic BY DESIGN — parity the name lookup below: a followed company keeps its name whether or not its ads are Active, so the token must resolve for an archived-only enskild firma too. The #447/#452 counts apply their own Active gate downstream."),
                Any("nameByOrgNr: .Where(orgNrs.Contains(orgNr)).Select(orgNr, Company.Name).Distinct() — org.nr → name lookup.",
                    "Builds an org.nr → company-name display lookup across the followed employers; status-agnostic — a "
                    + "company keeps its name whether or not its ads are Active, and the watch list must show the name even "
                    + "for a company that currently has only archived ads."),
                Active("activeAdCountByOrgNr: .Where(orgNrs.Contains(orgNr) && j.Status == Active).GroupBy(orgNr) — active-ad count per followed company."),
            ],
            ["Jobbliggaren.Infrastructure.Matching.MatchScorer.ScoreAsync"] =
                One(Any(
                    ".Where(j.Id == jobAdId && j.Status != Erased).Select(AdFacetRow) — single-ad facet read for the detail path.",
                    "Admits Active AND Archived and denies ONLY the tombstone (#885) — the same deny-list form, for the same "
                    + "requirement, as SaveJobAdCommandHandler. Not Active-gated (#864 D4 / PR-B B3): the detail page must "
                    + "still score and explain an archived ad (#805-3); its batch twin ScoreBatchAsync gates Active. The "
                    + "Erased exclusion MIRRORS GetJobAdQueryHandler's 410 — Erase() keeps the *_concept_id facets this "
                    + "method reads, so an ungated tombstone scores a real grade off live facets. THIS GATE IS BOUND TO "
                    + "THAT ONE: if the detail page's 410 rule changes, this changes with it.")),
            ["Jobbliggaren.Infrastructure.Matching.MatchScorer.ScoreFullAsync"] =
                One(Any(
                    ".Where(j.Id == jobAdId && j.Status != Erased).Select(AdFullRow) — single-ad full read for the detail path.",
                    "Same rule as ScoreAsync — the single family publishes ONE lifecycle contract: Active AND Archived are "
                    + "scored (#805-3, the detail page explains an archived match), the Erased tombstone is not (#885, "
                    + "mirroring GetJobAdQueryHandler's 410). Its batch twin ScoreFullBatchAsync gates Active. Bound to "
                    + "the detail page's 410 rule.")),
            ["Jobbliggaren.Application.Matching.Queries.GetJobAdMatchDetail.GetJobAdMatchDetailQueryHandler.Handle"] =
                One(Any(
                    ".Where(j.Id == id).Select(j.Status.Value) — the #885 lifecycle pre-check, before the scorer runs.",
                    "Reads the status ALONE to answer an erased ad with 410 Gone (the neutral body /job-ads/{id} emits for "
                    + "the same row) — Infrastructure cannot express Gone, so the response decision lives here (§2.1) while "
                    + "the scorer holds the port invariant. Deny-list (!= Erased): admits Active AND Archived deliberately, "
                    + "because the modal explains an archived match (#805-3). THIS GATE IS BOUND TO GetJobAdQueryHandler's "
                    + "410 rule — this site OWNS the response, so it is where the binding matters most: if that rule "
                    + "changes, this changes with it. A row absent here is NOT decided here — it falls through to the "
                    + "scorer's NotFoundException → 404, the pre-existing missing-ad mechanism.")),

            // ════════════════════════════ WritePath — mutates / inserts ═════════════════════════════
            ["Jobbliggaren.Application.JobAds.Jobs.ExpireJobAds.ExpireJobAdsJob.RunAsync"] =
                One(Write(
                    ".Where(j.Status == Active && ExpiresAt < now).ExecuteUpdateAsync(Status → Archived, Contacts → null).",
                    "Bulk archival writer (Hangfire cron). ALLOW-list (== Active), never != Archived: Erase() does not "
                    + "touch ExpiresAt, so a deny-list would re-stamp an expired Erased tombstone to Archived, bypass the "
                    + "aggregate Archive() guard, and un-key UpdateFromSource's re-import refusal (#842 / CTO 2026-07-16 "
                    + "B7). One of three archival writers that also clear job_ads.contacts (#911).")),
            ["Jobbliggaren.Application.JobAds.Jobs.PurgeRawPayloads.PurgeStaleRawPayloadsJob.RunAsync"] =
                One(Write(
                    ".Where(RawPayload != null && PublishedAt < cutoff).ExecuteUpdateAsync(RawPayload → null).",
                    "Retention writer nulling raw_payload past the horizon; deliberately status-AGNOSTIC (no Status "
                    + "predicate) — the raw payload is purged on every aged ad, Active or Archived. It mutates a "
                    + "non-lifecycle column, so it never reads or writes Status.")),
            ["Jobbliggaren.Infrastructure.JobAds.SnapshotMisses.JobAdSnapshotMissTracker.ArchiveJobAdsWithMissCountAtLeastAsync"] =
                One(Write(
                    ".Where(j.Status == Active && External... && EXISTS miss >= threshold).ExecuteUpdateAsync(Status → Archived, Contacts → null).",
                    "The PRIMARY bulk archival writer. ALLOW-list (== Active), never != Archived — the same erased-tombstone "
                    + "resurrection hazard as ExpireJobAdsJob (#842 / CTO 2026-07-16 B8g). Clears job_ads.contacts alongside "
                    + "the status flip (#911).")),
            ["Jobbliggaren.Application.JobAds.Commands.CreateJobAd.CreateJobAdCommandHandler.Handle"] =
                One(Write(
                    "db.JobAds.Add(jobAdResult.Value) — insert a manual ad.",
                    "Inserts a new (manual) JobAd via the aggregate, which starts Active by construction; no read and no "
                    + "query predicate — the lifecycle is set by the aggregate constructor, not by a Status filter.")),
            ["Jobbliggaren.Application.JobAds.Commands.UpsertExternalJobAd.UpsertExternalJobAdCommandHandler.Handle"] =
            [
                Write("db.JobAds.Add(newJobAd) — insert on upsert-miss.",
                    "Inserts a new external ad when no existing row matches its ingest key; the aggregate starts Active by "
                    + "construction. No Status predicate — the insert sets the lifecycle."),
                Any(".Where(External.Source == source && External.ExternalId == externalId).FirstOrDefault() — the upsert lookup.",
                    "Finds an existing external ad by its ingest key to update it; status-agnostic — an upsert must find and "
                    + "refresh an ad whatever its current status (re-activation logic lives in the aggregate's "
                    + "UpdateFromSource, which refuses an Erased ad). Not a user surface."),
            ],
        };

    /// <summary>
    /// The raw-SQL reads of <c>job_ads</c> this IL scan is STRUCTURALLY blind to — the lifecycle
    /// predicate lives in a SQL string and emits no <c>get_JobAds</c> instruction.
    /// <see cref="JobAdLifecycleReadRegistryTests"/> reflects each named method and requires it to
    /// still exist, so the non-reach is a pinned artifact (a rename breaks the build and forces a
    /// re-examination), not a hopeful comment. Reach honesty, R4 — mirrors
    /// <c>ErasureCascadeRegistry</c>'s stated port-SQL-body non-reach.
    /// </summary>
    public static IReadOnlyList<RawSqlNonReach> KnownNonReaches { get; } =
    [
        new("Jobbliggaren.Infrastructure.JobAds.SnapshotMisses.JobAdSnapshotMissTracker", "ApplyAsync",
            "The miss-count increment runs a raw NpgsqlCommand (WITH missing AS SELECT j.external_id FROM "
            + "job_ads j WHERE j.status = 'Active' ...) — the lifecycle gate is in the SQL string, not a "
            + "get_JobAds call, so the IL scan cannot see it."),
        new("Jobbliggaren.Infrastructure.JobAds.RecruiterErasureMatchQuery", "FindJobAdsAsync",
            "The Art. 17 match runs db.Database.SqlQuery('... FROM job_ads WHERE status <> {erased} ...'); the "
            + "erased exclusion is in the SQL string. (The subsequent re-fetch on the returned ids DOES call "
            + "get_JobAds and IS classified in Sites above.)"),
        new("Jobbliggaren.Infrastructure.CompanyRegister.CompanyWatchCriterionMemberStore", "SelectCandidatesAsync",
            "ADR 0216 (#2643) — the member set of a Branschbevakning takes a register company only if it has an Active "
            + "ad (AND EXISTS (SELECT 1 FROM job_ads j ... AND j.status = @ad_status)) in one raw NpgsqlCommand, so the "
            + "IL scan sees no get_JobAds site. Lifecycle decision, in words: ActiveOnly, by positive equality bound "
            + "from JobAdStatus.Active.Value, the same binding the reads over the set use."),
        new("Jobbliggaren.Infrastructure.CompanyRegister.OccupationDivisionProfileStore", "RebuildAsync",
            "#1682 — the occupation x SNI-division profile is ONE raw NpgsqlCommand (INSERT ... SELECT ... FROM "
            + "job_ads j LEFT JOIN company_register r ... WHERE j.status = ANY(@ad_statuses)), so the IL scan sees no "
            + "get_JobAds site. Lifecycle decision, in words: AnyStatus as a POSITIVE allow-list bound to "
            + "[Active, Archived] — every ad we have seen counts (Klas 2026-09-14), and the list is positive so "
            + "the Erased Art. 17 tombstone, and any status added later, is excluded by construction rather than "
            + "by a '<>' that would silently admit it (#864 D4). No org.nr reaches C# scope: the aggregate is "
            + "computed server-side and only counts come back."),
        // ADR 0175 D10 (#1663 PR 2) — the materialised ad reads, raw NpgsqlCommands built from ONE constant,
        // MaterialisedAdsFromWhere (... FROM job_ads j WHERE j.organization_number = ANY(...members...) AND
        // j.status = @ad_status), with @ad_status bound from JobAdStatus.Active.Value. Lifecycle decision for
        // all four, in words: ActiveOnly, by a positive equality, so Archived, Erased and any later status are
        // excluded by construction. Listed now because PR 2 adds the fourth; the first three were unlisted.
        new("Jobbliggaren.Infrastructure.CompanyRegister.CompanyWatchBrowseQuery", "BrowseAdIdsAsync",
            "The criterion's ad page: MaterialisedAdCountSql then MaterialisedAdIdsSql, both over "
            + "MaterialisedAdsFromWhere, so Active only (j.status = @ad_status), and the last application day not passed (#2279)."),
        new("Jobbliggaren.Infrastructure.CompanyRegister.CompanyWatchBrowseQuery", "CountActiveAdsAsync",
            "The criterion's ad magnitude: MaterialisedAdCountSql over MaterialisedAdsFromWhere, gated on the "
            + "materialisation row; Active only (j.status = @ad_status), and the last application day not passed (#2279)."),
        new("Jobbliggaren.Infrastructure.CompanyRegister.CompanyWatchBrowseQuery", "ListActiveAdIdsAsync",
            "The criterion's whole ad-id set for read-time grading: MaterialisedAdIdSetSql over "
            + "MaterialisedAdsFromWhere; Active only (j.status = @ad_status), and the last application day not passed (#2279)."),
        new("Jobbliggaren.Infrastructure.CompanyRegister.CompanyWatchBrowseQuery", "ScanNewActiveAdIdsAsync",
            "The nightly Branschbevakning scan's window: MaterialisedNewAdIdScanSql over "
            + "MaterialisedAdsFromWhere plus a created_at window; Active only through j.status = @ad_status, "
            + "and it returns ad ids, never an org.nr."),
    ];
}
