namespace Jobbliggaren.Application.JobAds.Abstractions;

/// <summary>
/// ADR 0087 D6/D7 (#311 PR-2b C2) — the employer-disambiguation read-model projection. A SEPARATE
/// read concern from <see cref="IJobAdSearchQuery"/> (D6: the disambiguation list must NOT be folded
/// into the filter/facet port). Given a company-name term, returns the DISTINCT legal entities in the
/// ad corpus that match — one row per org.nr (the canonical follow key; the "Volvo×20" trap is why
/// org.nr is canonical, ADR 0087) with the employer name + ad count.
/// <para>
/// Lives in Infrastructure because the projection uses PostgreSQL <c>ILIKE</c> + <c>GROUP BY</c> over
/// the STORED <c>organization_number</c> shadow column — provider (Npgsql) LINQ that the architecture
/// test forbids in Application (parity <see cref="IJobAdSearchQuery"/>, ADR 0062). The shadow-column
/// name is an Infrastructure secret; it never leaks to Application.
/// </para>
/// <para>
/// <b>Returns RAW org.nr</b> (<see cref="EmployerAdGroup.OrganizationNumber"/>) — the personnummer
/// guard (ADR 0087 D8(c)) is applied in the Application handler, at the surfacing boundary, before
/// the value becomes a wire DTO (mirrors <c>ListCompanyWatchesQueryHandler</c>). Infrastructure does
/// no masking; the handler owns it.
/// </para>
/// </summary>
public interface IEmployerDisambiguationQuery
{
    /// <summary>
    /// Distinct employers whose name contains <paramref name="nameQuery"/> (case-insensitive),
    /// grouped by org.nr, ordered by ad count desc, capped at <paramref name="limit"/>. Ads with a
    /// NULL org.nr are excluded (partial-index predicate). JobAd has no soft-delete axis (#821).
    /// </summary>
    ValueTask<IReadOnlyList<EmployerAdGroup>> SearchAsync(
        string nameQuery, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// #1546 — the same projection scoped to the <c>/jobb</c> typeahead: distinct employers with at
    /// least one <b>open</b> ad whose name contains <paramref name="nameTerm"/>, grouped by org.nr,
    /// ordered by open-ad count desc, capped at <paramref name="limit"/>.
    /// <para>
    /// <b>Why this is not <see cref="SearchAsync"/> with a flag.</b> That method is deliberately
    /// status-agnostic — following an employer is a bet on its FUTURE ads, so the follow picker offers
    /// an employer whose current ads are all archived (Klas, 2026-07-17; classified <c>AnyStatus</c> in
    /// <c>JobAdLifecycleReadRegistry</c>). A suggestion is the opposite bet: selecting one navigates to
    /// <c>?employer=</c>, which <c>JobAdSearchComposition</c> filters to open ads (Active, last application
    /// day not passed, #2279), so an employer with none would be a chip with no target — the same dead end
    /// that kept occupation-name out of the suggest union. The two reads carry contradictory lifecycle decisions, and the registry
    /// classifies per METHOD, so they must be two methods.
    /// </para>
    /// <para>
    /// <b>The caller over-fetches.</b> The personnummer exclusion (ADR 0087 D8(c)) happens in the
    /// handler, after this cap, so the handler asks for more rows than it will show. Capping here after
    /// a filter it cannot see would shrink the list silently.
    /// </para>
    /// </summary>
    ValueTask<IReadOnlyList<EmployerAdGroup>> SuggestActiveEmployersAsync(
        string nameTerm, int limit, CancellationToken cancellationToken);
}

/// <summary>
/// ADR 0087 D6 (#311 PR-2b C2) — one disambiguation group: a distinct legal entity in the ad corpus.
/// An Application-INTERNAL projection intermediate carrying the RAW org.nr — deliberately NOT a
/// <c>*Dto</c> (it never crosses the wire; the handler masks it into
/// <c>EmployerDisambiguationDto</c> at the surfacing boundary per ADR 0087 D8(c)). The
/// <c>OrganizationNumberSurfacingGuardTests</c> partition scans <c>*Dto</c> types only — this raw
/// intermediate is intentionally outside that scope, mirroring how <c>ListCompanyWatchesQueryHandler</c>
/// holds a raw <c>OrganizationNumber</c> transiently before masking.
/// </summary>
public sealed record EmployerAdGroup(string OrganizationNumber, string CompanyName, int AdCount)
{
    /// <summary>
    /// REDACTED (#883). This raw intermediate holds an un-masked <see cref="OrganizationNumber"/> (a
    /// possible sole-prop personnummer, ADR 0087 D8(c); CLAUDE.md §5); the compiler-generated
    /// <c>ToString()</c> would print it for a plain <c>{X}</c> MEL placeholder. Overriding makes the
    /// leak structurally impossible (<c>OrgNrRecordLoggingGuardTests</c>). Keeps
    /// <see cref="CompanyName"/> + <see cref="AdCount"/> for debugging.
    /// </summary>
    public override string ToString() => $"EmployerAdGroup({CompanyName}, AdCount={AdCount}, org.nr redacted)";
}
