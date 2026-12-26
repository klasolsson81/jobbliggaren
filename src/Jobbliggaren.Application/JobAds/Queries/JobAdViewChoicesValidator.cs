using FluentValidation;
using Jobbliggaren.Application.Matching.Grading;

namespace Jobbliggaren.Application.JobAds.Queries;

/// <summary>
/// The rules for <see cref="IJobAdViewChoices"/>, shared by the list and the facet counts through <c>Include</c>.
/// Internal, so assembly scanning does not register it on its own.
/// </summary>
internal sealed class JobAdViewChoicesValidator : AbstractValidator<IJobAdViewChoices>
{
    public JobAdViewChoicesValidator()
    {
        // ADR 0079 STEG 5 + #300 PR-4 (ADR 0084 §F4) — grad-filtret är Fast-bandet
        // (Grund/Relaterat/Bra/Stark). Cap = bandets storlek, inte en literal (defense-in-depth-
        // tak — Related infogad mellan Basic och Good, ADR 0084 §F2). Related ÄR Fast-beräkningsbar
        // (en kategorisk exact-vs-related-split på shadow-kolumnen, GradeRankExpression rank 2),
        // till skillnad från Topp som AVVISAS wire-side: listfiltret kan inte beräkna must-have-
        // täckning i SQL (G3-OPT-A), så en Topp-grad skulle tyst matcha noll → en label-lie. Detta
        // är den strukturella ärlighets-grinden (CTO-bind 2026-06-23). Tom/null = inget grad-filter.
        RuleFor(q => q.MatchGrades!)
            .Must(g => g.Count <= MatchGradeBands.Filterable.Count)
            .When(q => q.MatchGrades is not null)
            .WithMessage(
                $"Max {MatchGradeBands.Filterable.Count} matchningsgrader "
                + "(Grund/Relaterat/Bra/Stark) per filter.");

        RuleForEach(q => q.MatchGrades)
            .Must(MatchGradeBands.Filterable.Contains)
            .When(q => q.MatchGrades is not null)
            .WithMessage(
                "Endast Grund/Relaterat/Bra/Stark kan filtreras — Topp kräver CV-styrkt "
                + "kravtäckning och kan inte beräknas i listfiltret.");

        // #383 (CTO-bind cto-7f3a9c2e1b4d8a6f) — status-facetterna är ömsesidigt
        // uteslutande där de motsäger varandra: "visa endast ansökta" OCH "dölj ansökta"
        // samtidigt är självmotsägande (tom mängd by construction) → rent 400 wire-side i
        // stället för en tyst tom sida. SavedOnly är fritt kombinerbart med båda ("sparade
        // jag inte sökt ännu" = savedOnly + hideApplied är giltigt). Validerar på hela
        // queryn (de två bool:arna läses tillsammans).
        RuleFor(q => q)
            .Must(q => !(q.AppliedOnly && q.HideApplied))
            .WithMessage(
                "Det går inte att både visa endast ansökta och dölja ansökta annonser samtidigt.");
    }
}
