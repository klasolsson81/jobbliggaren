using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Grading;
using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.GetFacetCounts;

/// <summary>
/// ADR 0067 Beslut 4 (Fas E2c) — per-option facet-counts för en dimension
/// givet aktuellt filterval. Returnerar rå concept-id → count (label-resolution
/// är FE-/taxonomi-ansvar, ADR 0043). INGEN Total-medlem — en total ur det
/// facett-exkluderade kriteriet vore semantiskt fel (SUM ≠ list-totalCount);
/// "Visa N annonser"-talet ägs av <c>PagedResult.TotalCount</c> (SPOT,
/// E2c-architect §1).
/// <para>
/// #2565 — a count is the number of ads the list shows this user if the option is picked, so the query carries the list's
/// view choices too (<see cref="IJobAdViewChoices"/>). A sort narrows nothing and has no place here.
/// </para>
/// </summary>
public sealed record GetFacetCountsQuery(
    FacetDimension Dimension,
    IReadOnlyList<string>? OccupationGroup = null,
    IReadOnlyList<string>? Municipality = null,
    IReadOnlyList<string>? Region = null,
    // ADR 0067 Beslut 6 (Fas B2) — Klass 2-filterkontext måste kunna anges så
    // facett-counten för en annan dimension reflekterar aktiva employment/
    // worktime-filter (annars räknar facetten mot en annan WHERE än listan).
    IReadOnlyList<string>? EmploymentType = null,
    IReadOnlyList<string>? WorktimeExtent = null,
    // #551 PR-B D5/D7 — remote-filterkontexten måste kunna anges så en facett-count
    // för en ANNAN dimension reflekterar ett aktivt Distans-val (annars räknar facetten
    // mot en annan WHERE än listan; residual-konsistens, E2c-architect §2). Ort-facetterna
    // exkluderar remote via ExcludeDimension (D7); icke-ort-facetterna behåller det.
    bool Remote = false,
    string? Q = null,
    // #2199 — the occupation-name picks, part of the Yrke filter context like OccupationGroup.
    IReadOnlyList<string>? OccupationName = null,
    bool JuniorIt = false,
    // #2073 — the active employer filter as context, so a count for another dimension counts the list's WHERE.
    // Employer itself is never a FacetDimension: its keys would be organisation numbers (ADR 0087 D6).
    IReadOnlyList<string>? Employer = null,
    IReadOnlyList<MatchGrade>? MatchGrades = null,
    bool IncludeRelated = false,
    bool SavedOnly = false,
    bool AppliedOnly = false,
    bool HideApplied = false,
    bool OnlyMatched = false) : IQuery<IReadOnlyDictionary<string, int>>, IJobAdViewChoices;
