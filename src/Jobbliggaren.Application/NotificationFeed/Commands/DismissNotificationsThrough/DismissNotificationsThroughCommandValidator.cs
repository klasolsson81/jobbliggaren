using FluentValidation;

namespace Jobbliggaren.Application.NotificationFeed.Commands.DismissNotificationsThrough;

public sealed class DismissNotificationsThroughCommandValidator
    : AbstractValidator<DismissNotificationsThroughCommand>
{
    public DismissNotificationsThroughCommandValidator()
    {
        RuleFor(c => c.Kind).IsInEnum();
    }
}
