using FluentValidation;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// The shape of a request, never its values: whether a chosen value is one the list offers is the handler's
/// (<see cref="PublicJuniorItJobAdsPage.NoSuchValue"/>). No message echoes what was sent.
/// </summary>
public sealed class GetPublicJuniorItJobAdsQueryValidator : AbstractValidator<GetPublicJuniorItJobAdsQuery>
{
    // The JobTech concept-id grammar every other concept-id validator holds. A repeated key binds as one comma-joined
    // value, which this refuses.
    private const string ConceptIdPattern = @"^[A-Za-z0-9_-]{1,32}\z";

    public GetPublicJuniorItJobAdsQueryValidator()
    {
        RuleFor(q => q.Page)
            .InclusiveBetween(1, PublicJuniorItJobAdLimits.MaxPage)
            .WithMessage("Sidan finns inte i listan över juniora IT-jobb.");

        RuleFor(q => q.SortBy)
            .Must(s => PublicJuniorItJobAdLimits.Orders.Contains(s))
            .WithMessage("Listan kan sorteras på publiceringsdatum eller sista ansökningsdag.");

        RuleFor(q => q.Filter).NotNull();

        When(q => q.Filter is not null, () =>
        {
            RuleFor(q => q.Filter.Municipality).Matches(ConceptIdPattern).WithMessage("Orten finns inte.");
            RuleFor(q => q.Filter.Region).Matches(ConceptIdPattern).WithMessage("Orten finns inte.");
            RuleFor(q => q.Filter.OccupationGroup).Matches(ConceptIdPattern).WithMessage("Yrkesgruppen finns inte.");
            RuleFor(q => q.Filter.EmploymentType).Matches(ConceptIdPattern).WithMessage("Anställningsformen finns inte.");
            RuleFor(q => q.Filter.WorktimeExtent).Matches(ConceptIdPattern).WithMessage("Omfattningen finns inte.");
        });
    }
}
