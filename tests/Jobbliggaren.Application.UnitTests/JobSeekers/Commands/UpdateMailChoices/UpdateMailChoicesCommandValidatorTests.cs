using Jobbliggaren.Application.JobSeekers.Commands.UpdateMailChoices;
using Jobbliggaren.Domain.JobSeekers;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.UpdateMailChoices;

public class UpdateMailChoicesCommandValidatorTests
{
    private readonly UpdateMailChoicesCommandValidator _validator = new();

    public static TheoryData<MailChoice> EveryMail() => [.. Enum.GetValues<MailChoice>()];

    private string[] ErrorsOn(UpdateMailChoicesCommand command) =>
        [.. _validator.Validate(command).Errors.Select(error => error.PropertyName)];

    [Theory]
    [MemberData(nameof(EveryMail))]
    public void Validate_OneMailOnOrOff_IsValid(MailChoice mail)
    {
        ErrorsOn(UpdateMailChoicesCommandHandlerTests.Command(mail, on: true)).ShouldBeEmpty();
        ErrorsOn(UpdateMailChoicesCommandHandlerTests.Command(mail, on: false)).ShouldBeEmpty();
    }

    [Fact]
    public void Validate_SeveralMailsAllOnOrAllOff_IsValid()
    {
        ErrorsOn(new(true, true, true, true, true, true)).ShouldBeEmpty();
        ErrorsOn(new(false, false, false, false, false, false)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Validate_NoMail_IsInvalid(bool grantsWatch) =>
        ErrorsOn(new(GrantsWatch: grantsWatch)).ShouldContain("mails");

    // A refused grant must never take a withdrawal with it (GDPR Art. 7(3)).
    [Fact]
    public void Validate_OneMailOnAndAnotherOff_IsInvalid() =>
        ErrorsOn(new(TopMatch: true, FollowedCompany: false)).ShouldBe(["mails"]);

    [Theory]
    [MemberData(nameof(EveryMail))]
    public void Validate_GrantsWatch_NeedsAMailAboutMatchesTurnedOn(MailChoice mail)
    {
        string[] refused = [nameof(UpdateMailChoicesCommand.GrantsWatch)];

        ErrorsOn(UpdateMailChoicesCommandHandlerTests.Command(mail, on: true, grantsWatch: true))
            .ShouldBe(MailChoices.OfMatches.Contains(mail) ? [] : refused);
        ErrorsOn(UpdateMailChoicesCommandHandlerTests.Command(mail, on: false, grantsWatch: true)).ShouldBe(refused);
    }

    [Fact]
    public void Validate_GrantsWatch_WithAMailAboutMatchesAmongOthers_IsValid() =>
        ErrorsOn(new(StrongMatchInReport: true, CriterionAds: true, GrantsWatch: true)).ShouldBeEmpty();
}
