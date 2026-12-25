using FluentValidation;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Jobbliggaren.Domain.SavedSearches;

namespace Jobbliggaren.Application.JobAds.Queries.GetFacetCounts;

/// <summary>
/// Speglar <c>ListJobAdsQueryValidator</c> exakt (defense-in-depth pre-handler-
/// yta; Domain <c>SearchCriteria</c> är sanningskälla för konstanterna).
/// <para>
/// <c>IsInEnum()</c> på Dimension är OBLIGATORISK — minimal-API:s enum-bindning
/// accepterar numeriska strängar utanför definierad mängd (<c>?dimension=7</c>
/// binder till <c>(FacetDimension)7</c>); utan regeln blir det 500 via
/// Infrastructure-switchens throw i stället för rent 400 (E2c-architect §1,
/// samma skäl som SortBy-regeln).
/// </para>
/// </summary>
public sealed class GetFacetCountsQueryValidator : AbstractValidator<GetFacetCountsQuery>
{
    // JobTech v2 concept-id-format (samma yta som ListJobAdsQueryValidator).
    private const string ConceptIdPattern = @"^[A-Za-z0-9_-]{1,32}\z";

    public GetFacetCountsQueryValidator()
    {
        RuleFor(q => q.Dimension).IsInEnum();

        RuleFor(q => q.OccupationGroup!)
            .Must(l => l.Count <= SearchCriteria.MaxConceptIds)
            .When(q => q.OccupationGroup is not null)
            .WithMessage($"Max {SearchCriteria.MaxConceptIds} yrkesgrupper per sökning.");

        RuleForEach(q => q.OccupationGroup)
            .Matches(ConceptIdPattern)
            .When(q => q.OccupationGroup is not null)
            .WithMessage("Yrkesgrupp måste vara en giltig JobTech concept-id (1-32 tecken, alfanumeriskt + _-).");

        RuleFor(q => q.OccupationName!)
            .Must(l => l.Count <= SearchCriteria.MaxConceptIds)
            .When(q => q.OccupationName is not null)
            .WithMessage($"Max {SearchCriteria.MaxConceptIds} yrkesbenämningar per sökning.");

        RuleForEach(q => q.OccupationName)
            .Matches(ConceptIdPattern)
            .When(q => q.OccupationName is not null)
            .WithMessage("Yrkesbenämning måste vara en giltig JobTech concept-id (1-32 tecken, alfanumeriskt + _-).");

        RuleFor(q => q.Municipality!)
            .Must(l => l.Count <= SearchCriteria.MaxConceptIds)
            .When(q => q.Municipality is not null)
            .WithMessage($"Max {SearchCriteria.MaxConceptIds} kommuner per sökning.");

        RuleForEach(q => q.Municipality)
            .Matches(ConceptIdPattern)
            .When(q => q.Municipality is not null)
            .WithMessage("Kommun måste vara en giltig JobTech concept-id (1-32 tecken, alfanumeriskt + _-).");

        RuleFor(q => q.Region!)
            .Must(l => l.Count <= SearchCriteria.MaxConceptIds)
            .When(q => q.Region is not null)
            .WithMessage($"Max {SearchCriteria.MaxConceptIds} regioner per sökning.");

        RuleForEach(q => q.Region)
            .Matches(ConceptIdPattern)
            .When(q => q.Region is not null)
            .WithMessage("Region måste vara en giltig JobTech location-concept-id (1-32 tecken, alfanumeriskt + _-).");

        // ADR 0067 Beslut 6 (Fas B2) — Klass 2 filterkontext, samma yta.
        RuleFor(q => q.EmploymentType!)
            .Must(l => l.Count <= SearchCriteria.MaxConceptIds)
            .When(q => q.EmploymentType is not null)
            .WithMessage($"Max {SearchCriteria.MaxConceptIds} anställningsformer per sökning.");

        RuleForEach(q => q.EmploymentType)
            .Matches(ConceptIdPattern)
            .When(q => q.EmploymentType is not null)
            .WithMessage("Anställningsform måste vara en giltig JobTech concept-id (1-32 tecken, alfanumeriskt + _-).");

        RuleFor(q => q.WorktimeExtent!)
            .Must(l => l.Count <= SearchCriteria.MaxConceptIds)
            .When(q => q.WorktimeExtent is not null)
            .WithMessage($"Max {SearchCriteria.MaxConceptIds} omfattningar per sökning.");

        RuleForEach(q => q.WorktimeExtent)
            .Matches(ConceptIdPattern)
            .When(q => q.WorktimeExtent is not null)
            .WithMessage("Omfattning måste vara en giltig JobTech concept-id (1-32 tecken, alfanumeriskt + _-).");

        // #2073 — the employer filter as context: the list's own rule, ten digits per value and the shared cap.
        RuleFor(q => q.Employer!)
            .Must(l => l.Count <= SearchCriteria.MaxConceptIds)
            .When(q => q.Employer is not null)
            .WithMessage($"Max {SearchCriteria.MaxConceptIds} arbetsgivare per sökning.");

        RuleForEach(q => q.Employer)
            .Matches(RecentSearchCandidateValidator.OrganizationNumberPattern)
            .When(q => q.Employer is not null)
            .WithMessage("Organisationsnummer måste vara 10 siffror.");

        // Samma Q-gräns som list-vägen (Domain-konstant, single source) —
        // residual-konsistensen kräver att även valideringen är symmetrisk. #831 flyttade
        // MINIMUM-halvan av den symmetrin till parsern på alla tre parser-backade vägarna
        // (list/facet/remote-count) samtidigt: sökporten kör parsern (#2143), som nollar en
        // residual under QMinLength, så ett 400 här hade varit
        // den andra av två regler för samma input. Symmetrin är alltså bevarad — vid ett
        // annat läge: MAX valideras, MIN nollas nedströms.
        RuleFor(q => q.Q)
            .MaximumLength(SearchCriteria.QMaxLength)
            .WithMessage($"Söktext får vara högst {SearchCriteria.QMaxLength} tecken.");

        // #2565 — the view choices, by the list's own rules.
        Include(new JobAdViewChoicesValidator());
    }
}
