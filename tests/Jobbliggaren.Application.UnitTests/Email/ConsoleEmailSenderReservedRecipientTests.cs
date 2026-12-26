using Jobbliggaren.Application.Auth.LoginChallenges;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Feedback;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Email;
using Jobbliggaren.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Email;

/// <summary>
/// #1208 — the dev-sink body invariant, pinned at its writer instead of asserted in prose.
///
/// <para>
/// <b>Why this file exists.</b> CLAUDE.md §11 accepted dev-Seq holding whole email bodies on two
/// conditions, and the second — "it holds no real-user PII" — was a property of what the sink
/// HOLDS. That can only be answered by reading the sink, which makes every answer true until the
/// next registration; a corpus reading taken on 2026-08-23 found zero real recipients and could
/// not have found tomorrow's. <see cref="ConsoleEmailSender"/> routes every send through one
/// private choke point, so the invariant is enforceable at the writer, where it holds for every
/// future write. This file is what turns that from a claim into a measurement: it runs on every
/// CI build, and a regression fails it rather than sitting in the sink unread.
/// </para>
///
/// <para>
/// <b>On the non-reserved addresses below.</b> A test that needs a NON-reserved recipient cannot
/// use RFC 2606/6761 by definition. The send-path cases use the controller's own
/// <c>jobbliggaren.se</c>. Nothing is ever sent, and the point of every case is a
/// classification, never a mailbox.
/// </para>
/// </summary>
public class ConsoleEmailSenderReservedRecipientTests
{
    // Planted in the content so the assertion can name what must NOT appear. Every template
    // renders its content into the plain-text body, so an ordinary string is a sufficient probe;
    // it does not have to look like a token to prove a token would have leaked.
    private const string BodyProbe = "PROBE-VALUE-THAT-MUST-NOT-REACH-THE-SINK";

    private const string ReservedRecipient = "user@example.com";
    private const string NonReservedRecipient = "probe@jobbliggaren.se";

    private sealed record SendCase(
        string MethodName,
        string Kind,
        Func<IEmailSender, string, Task> Invoke,
        bool CarriesProbe);

    private static readonly SendCase[] Cases =
    [
        new(nameof(IEmailSender.SendMatchNotificationEmailAsync), "match-notification",
            (s, to) => s.SendMatchNotificationEmailAsync(
                to,
                new MatchNotificationEmail(
                    Items: [new MatchNotificationItem(Guid.NewGuid(), BodyProbe, "Acme AB", "Toppmatch")]),
                CancellationToken.None),
            CarriesProbe: true),

        new(nameof(IEmailSender.SendPeriodicReportEmailAsync), "periodic-report",
            (s, to) => s.SendPeriodicReportEmailAsync(
                to,
                new PeriodicReportEmail(
                    new MatchReportContent(
                        MailedTop: null,
                        Strong: null,
                        Good: new MatchReportList(
                            [new PeriodicReportAdItem(BodyProbe, "Acme AB")], new PeriodicReportCount(1, 10))),
                    FollowedCompanies: null,
                    CriterionAds: null),
                CancellationToken.None),
            CarriesProbe: true),

        new(nameof(IEmailSender.SendEmailChangedNotificationAsync), "email-changed-notification",
            (s, to) => s.SendEmailChangedNotificationAsync(to, CancellationToken.None),
            CarriesProbe: false),

        new(nameof(IEmailSender.SendAccountEmailChangeRequestedNotificationAsync),
            "account-email-change-requested-notification",
            (s, to) => s.SendAccountEmailChangeRequestedNotificationAsync(
                to,
                new DateTimeOffset(2026, 10, 8, 12, 30, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 10, 9, 12, 30, 0, TimeSpan.Zero),
                CancellationToken.None),
            CarriesProbe: false),

        new(nameof(IEmailSender.SendFeedbackReceivedNotificationAsync), "feedback-received-notification",
            (s, to) => s.SendFeedbackReceivedNotificationAsync(
                to,
                new FeedbackReceivedNotificationEmail(
                    FeedbackPage.JobAd,
                    Rating: 4,
                    new DateTimeOffset(2026, 10, 8, 12, 30, 0, TimeSpan.Zero),
                    Guid.Parse("7d1c2a3b-0000-4000-8000-000000001979")),
                CancellationToken.None),
            CarriesProbe: false),

        new(nameof(IEmailSender.SendFeedbackReplyAsync), "feedback-reply",
            (s, to) => s.SendFeedbackReplyAsync(
                to,
                new FeedbackReplyEmail(
                    FeedbackPage.Jobs,
                    new DateTimeOffset(2026, 10, 8, 12, 30, 0, TimeSpan.Zero),
                    FeedbackReplyText.Create(BodyProbe).Value),
                CancellationToken.None),
            CarriesProbe: true),

        new(nameof(IEmailSender.SendLoginChallengeAsync), "login-challenge",
            (s, to) => s.SendLoginChallengeAsync(
                to,
                new LoginChallengeEmail.CodeAndLink(
                    LoginCode.FromRaw(BodyProbe), LoginLinkToken.FromRaw("link-token")),
                CancellationToken.None),
            CarriesProbe: true),
    ];

    public static TheoryData<string> AllKinds()
    {
        var data = new TheoryData<string>();
        foreach (var c in Cases)
            data.Add(c.Kind);
        return data;
    }

    private static (ConsoleEmailSender Sender, RecordingLogger<ConsoleEmailSender> Log) Create()
    {
        var log = new RecordingLogger<ConsoleEmailSender>();
        var options = Options.Create(new EmailOptions { BaseUrl = "https://jobbliggaren.se" });
        return (new ConsoleEmailSender(log, options), log);
    }

    private static SendCase CaseFor(string kind) => Cases.Single(c => c.Kind == kind);

    // ---------------------------------------------------------------------------------------
    // 1. The property, both arms. The suppressed arm asserts the ABSENCE of the body — not the
    //    presence of the warning. A guard that only checks the new line passes unchanged while
    //    the old one still fires beside it.
    // ---------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(AllKinds))]
    public async Task ReservedRecipient_LogsTheWholeBody_AtInformation(string kind)
    {
        var (sender, log) = Create();

        await CaseFor(kind).Invoke(sender, ReservedRecipient);

        log.Records.Count.ShouldBe(1);
        var (level, eventId, message, properties) = log.Latest;
        level.ShouldBe(LogLevel.Information);
        eventId.Id.ShouldBe(3001);
        message.ShouldContain(ReservedRecipient);
        properties.ShouldContain(p => p.Key == "Body");

        if (CaseFor(kind).CarriesProbe)
            message.ShouldContain(BodyProbe);
    }

    [Theory]
    [MemberData(nameof(AllKinds))]
    public async Task NonReservedRecipient_WithholdsBodyAndRecipient_AtWarning(string kind)
    {
        var (sender, log) = Create();

        await CaseFor(kind).Invoke(sender, NonReservedRecipient);

        log.Records.Count.ShouldBe(1);
        var (level, eventId, message, properties) = log.Latest;

        // The absence assertions are the test. They read BOTH the rendered message and the
        // structured properties, because [LoggerMessage] promotes every parameter to a property
        // whether or not the template renders it — a recipient added to the signature "for
        // debuggability" would be invisible to an assertion over the message alone, and Seq
        // persists exactly that.
        var emitted = message + " " + string.Join(" ", properties.Select(p => $"{p.Key}={p.Value}"));
        emitted.ShouldNotContain(NonReservedRecipient);
        emitted.ShouldNotContain(BodyProbe);

        // Kind only: no recipient, no subject, no body — not even masked. Parity with
        // NullEmailSender.LogSuppressedConsequential, whose doc states the invariant.
        properties.Select(p => p.Key)
            .Where(k => k != "{OriginalFormat}")
            .ShouldBe(["EmailKind"]);
        properties.ShouldContain(p => p.Key == "EmailKind" && (string?)p.Value == kind);

        level.ShouldBe(LogLevel.Warning);
        eventId.Id.ShouldBe(3008);
    }

    // #1737 — the table above has one case per IEmailSender METHOD, and SendLoginChallengeAsync's carries a
    // login code. The new-account variant rides the same method with a code that leads to an ACCOUNT, so the
    // gate is measured for it as well.
    [Fact]
    public async Task NewAccountCode_ToANonReservedRecipient_WithholdsTheCodeAndTheRecipient()
    {
        var (sender, log) = Create();

        await sender.SendLoginChallengeAsync(
            NonReservedRecipient, new LoginChallengeEmail.NewAccountCode(LoginCode.FromRaw(BodyProbe)),
            CancellationToken.None);

        var (level, eventId, message, properties) = log.Records.ShouldHaveSingleItem();
        var emitted = message + " " + string.Join(" ", properties.Select(p => $"{p.Key}={p.Value}"));
        emitted.ShouldNotContain(NonReservedRecipient);
        emitted.ShouldNotContain(BodyProbe);
        level.ShouldBe(LogLevel.Warning);
        eventId.Id.ShouldBe(3008);
    }

    [Fact]
    public async Task NewAccountCode_ToAReservedRecipient_LogsTheBodyWithItsCode()
    {
        var (sender, log) = Create();

        await sender.SendLoginChallengeAsync(
            ReservedRecipient, new LoginChallengeEmail.NewAccountCode(LoginCode.FromRaw(BodyProbe)),
            CancellationToken.None);

        var (level, eventId, message, _) = log.Records.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Information);
        eventId.Id.ShouldBe(3001);
        message.ShouldContain(BodyProbe);
    }

    // ---------------------------------------------------------------------------------------
    // 2. Growth of the surface. A new IEmailSender method added outside the gate must fail a
    //    test rather than pass silently: a guard that closes today's members does not close
    //    tomorrow's.
    // ---------------------------------------------------------------------------------------

    [Fact]
    public void EveryEmailSenderMethod_HasACaseInThisFile()
    {
        // !IsSpecialName drops the CanDeliver getter without depending on a Send* naming
        // convention a new method need not follow.
        var declared = typeof(IEmailSender).GetMethods()
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Cases.Select(c => c.MethodName)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ShouldBe(declared);
    }

    [Fact]
    public void EveryKind_IsDistinct()
        => Cases.Select(c => c.Kind).Distinct().Count().ShouldBe(Cases.Length);

    // ---------------------------------------------------------------------------------------
    // 3. Growth of the allow-list. Pinned as an exact set, so adding a live consumer-mail domain
    //    fails a named test instead of merely looking wrong in review. The authority is an RFC,
    //    which is why the expected values are written out here rather than read back from the
    //    production members.
    // ---------------------------------------------------------------------------------------

    [Fact]
    public void ReservedTopLevelDomains_AreExactlyRfc6761s()
        => ConsoleEmailSender.ReservedTopLevelDomains
            .OrderBy(d => d, StringComparer.Ordinal)
            .ShouldBe([".example", ".invalid", ".localhost", ".test"]);

    [Fact]
    public void ReservedSecondLevelDomains_AreExactlyRfc2606s()
        => ConsoleEmailSender.ReservedSecondLevelDomains
            .OrderBy(d => d, StringComparer.Ordinal)
            .ShouldBe(["example.com", "example.net", "example.org"]);

    // ---------------------------------------------------------------------------------------
    // The predicate itself, including the shapes that a bare suffix match would wave through.
    // ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("user@example.com")]
    [InlineData("USER@EXAMPLE.COM")]
    [InlineData("user@example.net")]
    [InlineData("user@example.org")]
    [InlineData("user@mail.example.com")]
    [InlineData("user@example.com.")]
    [InlineData("klas@jobbliggaren.test")]
    [InlineData("test-e2e-1@e2e.jobbliggaren.test")]
    [InlineData("user@host.example")]
    [InlineData("user@host.invalid")]
    [InlineData("user@host.localhost")]
    // A quoted local part may itself contain '@'; the domain is what follows the LAST one. With
    // IndexOf this reads the domain as `b"@example.com` and the row goes red.
    [InlineData("\"a@b\"@example.com")]
    public void IsReservedRecipient_IsTrue_ForRfcReservedDomains(string address)
        => ConsoleEmailSender.IsReservedRecipient(address).ShouldBeTrue();

    [Theory]
    // The live domain the gate exists for.
    [InlineData("probe@jobbliggaren.se")]
    // Label-boundary traps: each ENDS with a reserved name while belonging to another owner, so a
    // bare EndsWith would wave them through.
    [InlineData("probe@jobbliggaren-example.com")]
    [InlineData("probe@notexample.org")]
    // …and the mirror shape: a reserved name as a LEFT-hand label of a live domain.
    [InlineData("probe@example.com.jobbliggaren.se")]
    // A reserved name as a whole label in the MIDDLE, which is the only shape that separates
    // EndsWith from Contains. Without these two rows both `EndsWith` calls can be swapped for
    // `Contains` and the whole suite still passes, while `jobbliggaren.test.se` and
    // `sub.example.com.evil.se` — registrable names — would be handed the whole body.
    [InlineData("probe@jobbliggaren.test.se")]
    [InlineData("probe@sub.example.com.evil.se")]
    // Fail-closed on anything unparseable.
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-address")]
    [InlineData("trailing@")]
    [InlineData("user@.")]
    public void IsReservedRecipient_IsFalse_ForEverythingElse(string address)
        => ConsoleEmailSender.IsReservedRecipient(address).ShouldBeFalse();

    [Fact]
    public void IsReservedRecipient_IsFalse_ForNull()
        // The actor is not a production caller: IEmailSender declares `string toEmail`, so a
        // compliant one cannot pass null. Nullable reference types are compile-time only, so the
        // producers are an unannotated assembly, a reflection call, and a future overload — and the
        // assertion is only that the read side degrades safely, never what production does
        // (AGENTS.md §5 `Tests:`).
        => ConsoleEmailSender.IsReservedRecipient(null).ShouldBeFalse();
}
