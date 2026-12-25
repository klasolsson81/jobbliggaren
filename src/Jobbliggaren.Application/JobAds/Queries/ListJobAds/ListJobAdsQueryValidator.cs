using FluentValidation;
using Jobbliggaren.Application.RecentJobSearches.Common;

namespace Jobbliggaren.Application.JobAds.Queries.ListJobAds;

public sealed class ListJobAdsQueryValidator : AbstractValidator<ListJobAdsQuery>
{
    public ListJobAdsQueryValidator()
    {
        RuleFor(q => q.Page).GreaterThanOrEqualTo(1);
        RuleFor(q => q.PageSize).InclusiveBetween(1, 100);
        // F4-14 — Sort är read-side-ytan (ListJobAdsSort: 5 rena + MatchDesc).
        // q.SortBy/q.SortByMatch är härledda och alltid giltiga.
        RuleFor(q => q.Sort).IsInEnum();

        // #2285 — the search axes and the q bound live in one validator, shared with the command that stores a
        // search, so the two cannot drift apart.
        Include(new RecentSearchCandidateValidator());

        // ADR 0042 Beslut D — relevans-sortering kräver söktext (fail-fast).
        // Match-sorten (MatchDesc) kräver INGEN söktext — den ordnar på profil-match,
        // inte ts_rank.
        //
        // #831 — SCOPE, exakt: den här regeln mäter RÅ q och fångar bara den TOMMA
        // söktexten. Den garanterar INTE en non-null residual, vilket är vad sorten
        // faktiskt behöver. `?q=a&sort=relevans` passerar alltså här, nollas i sökporten
        // och degraderar medvetet till PublishedAt desc i `ApplyRelevanceSort` — ett
        // nåbart tillstånd sedan q-minimum flyttade till parsern, pinnat av
        // `Validate_RelevanceSort_WithSubMinimumQ_Passes_ParserDecidesTheOrder`.
        //
        // Att i stället köra parsern här vore CTO:ns avvisade Cut E (validatorn skulle
        // få ett Application-beroende). Och att
        // 400:a vore att återinföra precis den vägran #831 tar bort. Degradering är
        // rätt beteende; meddelandet nedan är därför formulerat om så det inte längre
        // påstår mer än regeln kontrollerar.
        RuleFor(q => q.Q)
            .NotEmpty()
            .When(q => q.Sort == ListJobAdsSort.Relevance)
            .WithMessage("Relevans-sortering kräver att du anger en söktext.");

        // Shared with the facet counts, like the axes above (#2565).
        Include(new JobAdViewChoicesValidator());
    }
}
