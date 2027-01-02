using FluentValidation;
using Jobbliggaren.Domain.JobSeekers;

namespace Jobbliggaren.Application.JobSeekers.Commands.UpdateMailChoices;

public sealed class UpdateMailChoicesCommandValidator : AbstractValidator<UpdateMailChoicesCommand>
{
    public UpdateMailChoicesCommandValidator()
    {
        RuleFor(command => command.Requested)
            .Must(mails => mails.Count > 0)
            .WithMessage("Minst ett mejl krävs.")
            .Must(mails => mails.Select(mail => mail.Value).Distinct().Count() <= 1)
            .WithMessage("Mejl slås på och av var för sig.")
            .OverridePropertyName("mails");

        RuleFor(command => command.GrantsWatch)
            .Must((command, grantsWatch) => !grantsWatch
                || command.Requested.Any(mail => mail.Value && MailChoices.OfMatches.Contains(mail.Key)))
            .WithMessage("Bevakningen kan bara slås på med ett mejl om matchningar.");
    }
}
