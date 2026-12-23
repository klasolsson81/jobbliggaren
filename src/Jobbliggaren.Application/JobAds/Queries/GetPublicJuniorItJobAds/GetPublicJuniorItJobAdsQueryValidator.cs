using FluentValidation;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// The shape of a request, never its values: whether a chosen value is one the list offers is the handler's
/// (<see cref="PublicJuniorItJobAdsPage.NoSuchValue"/>). No message echoes what was sent.
/// </summary>
public sealed class GetPublicJuniorItJobAdsQueryValidator : AbstractValidator<GetPublicJuniorItJobAdsQuery>
{
    public GetPublicJuniorItJobAdsQueryValidator()
    {
        RuleFor(q => q.Page)
            .InclusiveBetween(1, PublicJuniorItJobAdLimits.MaxPage)
            .WithMessage("Sidan finns inte i listan över juniora IT-jobb.");

        RuleFor(q => q.SortBy)
            .Must(s => PublicJuniorItJobAdLimits.Orders.Contains(s))
            .WithMessage("Listan kan sorteras på publiceringsdatum eller sista ansökningsdag.");

        RuleFor(q => q.Filter).NotNull().SetValidator(new PublicJobAdFilterValidator());
    }
}
