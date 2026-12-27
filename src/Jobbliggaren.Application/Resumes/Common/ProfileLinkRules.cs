using FluentValidation;
using Jobbliggaren.Domain.Resumes;

namespace Jobbliggaren.Application.Resumes.Common;

/// <summary>
/// The number and the length of a CV's profile links (#2356), for every command that carries a CV's content.
/// The aggregate holds the same limits. They are checked here too because the personnummer guard reads every
/// link in the handler, before the aggregate is asked, and the sender chooses how many there are.
/// </summary>
internal static class ProfileLinkRules
{
    internal static IRuleBuilderOptions<T, IReadOnlyList<string>?> WithinTheLinkLimits<T>(
        this IRuleBuilderInitial<T, IReadOnlyList<string>?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(links => links is not { Count: > PersonalInfo.MaxLinks })
            .WithMessage($"Ett CV får ha max {PersonalInfo.MaxLinks} länkar.")
            .Must(links => links is null || links.All(link => link is not { Length: > PersonalInfo.MaxLinkLength }))
            .WithMessage($"En länk får vara max {PersonalInfo.MaxLinkLength} tecken.");
}
