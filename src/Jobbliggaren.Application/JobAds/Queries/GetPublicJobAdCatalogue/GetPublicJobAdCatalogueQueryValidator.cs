using FluentValidation;
using Jobbliggaren.Application.JobAds.Publication;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue;

public sealed class GetPublicJobAdCatalogueQueryValidator : AbstractValidator<GetPublicJobAdCatalogueQuery>
{
    public GetPublicJobAdCatalogueQueryValidator()
    {
        RuleFor(q => q.Page)
            .InclusiveBetween(1, PublicJobAdCatalogueLimits.MaxPage)
            .WithMessage("Sidan finns inte i listan över lediga jobb.");

        RuleFor(q => q.SortBy)
            .Must(s => PublicJobAdListOrders.All.Contains(s))
            .WithMessage(PublicJobAdListOrders.NotOffered);

        RuleFor(q => q.Filter).NotNull().SetValidator(new PublicJobAdFilterValidator());
    }
}
