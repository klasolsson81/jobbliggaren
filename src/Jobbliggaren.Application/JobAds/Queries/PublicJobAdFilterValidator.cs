using FluentValidation;
using Jobbliggaren.Application.JobAds.Publication;

namespace Jobbliggaren.Application.JobAds.Queries;

/// <summary>
/// The shape of a public list's filter, never its values: whether a value is one the list offers is
/// <see cref="PublicJobAdVocabulary"/>'s. No message echoes what was sent. Internal, so assembly scanning registers it
/// for no request; each public list's own validator names it.
/// </summary>
internal sealed class PublicJobAdFilterValidator : AbstractValidator<PublicJobAdFilter>
{
    // The JobTech concept-id grammar every other concept-id validator holds. A repeated key binds as one comma-joined
    // value, which this refuses.
    private const string ConceptIdPattern = @"^[A-Za-z0-9_-]{1,32}\z";

    public PublicJobAdFilterValidator()
    {
        RuleFor(f => f.Municipality).Matches(ConceptIdPattern).WithMessage("Orten finns inte.");
        RuleFor(f => f.Region).Matches(ConceptIdPattern).WithMessage("Orten finns inte.");
        RuleFor(f => f.OccupationGroup).Matches(ConceptIdPattern).WithMessage("Yrkesgruppen finns inte.");
        RuleFor(f => f.EmploymentType).Matches(ConceptIdPattern).WithMessage("Anställningsformen finns inte.");
        RuleFor(f => f.WorktimeExtent).Matches(ConceptIdPattern).WithMessage("Omfattningen finns inte.");
    }
}
