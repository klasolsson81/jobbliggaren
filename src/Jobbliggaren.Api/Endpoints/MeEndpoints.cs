using Jobbliggaren.Api.Observability;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.Auth.Commands.DeleteAccount;
using Jobbliggaren.Application.Auth.Queries.GetCurrentUser;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobSeekers.Commands.SetDigestCadence;
using Jobbliggaren.Application.JobSeekers.Commands.SetJuniorQuickLink;
using Jobbliggaren.Application.JobSeekers.Commands.SetMatchSummaryMail;
using Jobbliggaren.Application.JobSeekers.Commands.SetPeriodicReportMail;
using Jobbliggaren.Application.JobSeekers.Commands.SetTopMatchMail;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateCriterionAdMailConsent;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateFollowedCompanyNotificationConsent;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateGoodMatchReportMail;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMatchPreferences;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMyProfile;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationConsent;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationMailConsent;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateTopMatchReportMail;
using Jobbliggaren.Application.JobSeekers.Queries.GetMyProfile;
using Mediator;

namespace Jobbliggaren.Api.Endpoints;

public static class MeEndpoints
{
    public static void MapMeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/me").WithTags("Me");

        group.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetCurrentUserQuery(), ct);
            return result is null ? Results.Unauthorized() : Results.Ok(result);
        }).RequireAuthorization();

        group.MapGet("/profile", async (IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetMyProfileQuery(), ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.MeListReadPolicy);

        group.MapPatch("/profile", async (
            UpdateMyProfileCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.Ok()
                : result.Error.ToProblemResult();
        }).RequireAuthorization();

        // ADR 0147 (#1918) — the per-part write: a present part replaces that part, an absent part
        // is left as stored.
        group.MapPatch("/match-preferences", async (
            UpdateMatchPreferencesCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.MeWritePolicy);

        // ADR 0080 Vag 4 PR-6 — background-match notification consent (the opt-in toggle on Matchning,
        // /mina-sidor, since #2402). PUT = idempotent set of {enabled}; the aggregate owns the GDPR consent stamping
        // (first opt-in immutable Art. 7(1); opt-out records the Art. 7(3) withdrawal). The digest
        // cadence is not part of this contract (PUT /digest-cadence). The current state is READ via
        // GET /profile (the JobSeekerProfileDto projection) — no dedicated read endpoint.
        // ConsentWritePolicy: the consent writes share one bucket that no other write uses (#2413).
        group.MapPut("/background-match-notification-consent", async (
            UpdateNotificationConsentCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.ConsentWritePolicy);

        // ADR 0087 D2 — the digest cadence the two notification consents share and neither owns:
        // PUT = idempotent set of {cadence}, carrying no consent value. READ via GET /profile.
        // MeWritePolicy (user-owned mutation).
        group.MapPut("/digest-cadence", async (
            SetDigestCadenceCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.MeWritePolicy);

        // ADR 0087 D3/D5 (#311 PR-2b) — company-follow notification consent (the SEPARATE opt-in
        // toggle gating company-follow digests; a distinct GDPR Art. 6/7 processing purpose from
        // background-match notifications, ADR 0087 D5). PUT = idempotent set of {enabled}; the
        // aggregate owns the GDPR consent stamping (every new opt-in stamped, Art. 7(1); opt-out
        // records the Art. 7(3) withdrawal). A grant is a 409 while e-mail or the report is off (#1665).
        // The current state is READ via GET /profile (the flag
        // rides the JobSeekerProfileDto projection) — no dedicated read endpoint. The digest cadence
        // is SHARED with background-match (ADR 0087 D2) and set via /digest-cadence, so it is NOT
        // part of this contract. Without this endpoint the shipped follow-notification rail (PR-4)
        // is unreachable. ConsentWritePolicy (parity /background-match-notification-consent).
        group.MapPut("/followed-company-notification-consent", async (
            UpdateFollowedCompanyNotificationConsentCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.ConsentWritePolicy);

        // #2413 — the e-mail consent: whether any notification mail may be sent. PUT = idempotent set of
        // {enabled, textVersion?}; the aggregate owns the stamping. A new grant under the text version that names Top
        // and Good matches in the report turns those on too, and a withdrawal takes the consents to mail about followed
        // companies and Branschbevakningar with it (#1665). READ via GET /profile. ConsentWritePolicy.
        group.MapPut("/notification-mail-consent", async (
            UpdateNotificationMailConsentCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.ConsentWritePolicy);

        // #1665 — the consent to get new ads from the user's Branschbevakningar by e-mail. PUT = idempotent set of
        // {enabled}; the aggregate stamps every new grant anew and writes this consent's own keys only. A grant is a 409
        // while e-mail or the report is off. READ via GET /profile. ConsentWritePolicy.
        group.MapPut("/criterion-ad-mail-consent", async (
            UpdateCriterionAdMailConsentCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.ConsentWritePolicy);

        // #1665 — whether the report lists the user's new Good matches. PUT = idempotent set of {enabled}; the aggregate
        // stamps every new "on" anew and writes this choice's own keys only. READ via GET /profile. ConsentWritePolicy.
        group.MapPut("/good-match-report-mail", async (
            UpdateGoodMatchReportMailCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.ConsentWritePolicy);

        // #1665 — whether the report lists the user's Top matches, in the same way. It is not the Toppmatch mail's own
        // switch (PUT /top-match-mail). READ via GET /profile. ConsentWritePolicy.
        group.MapPut("/top-match-report-mail", async (
            UpdateTopMatchReportMailCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.ConsentWritePolicy);

        // ADR 0164 (#2107) — the mail-type pauses: the Toppmatch mail and, below, the Strong matches in the report. One
        // control, one write, each an idempotent set of {enabled} that writes no consent. READ via GET /profile.
        // MeWritePolicy (user-owned mutation).
        group.MapPut("/top-match-mail", async (
            SetTopMatchMailCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.MeWritePolicy);

        // ADR 0164 (#1665) — the whole report: an idempotent set of {enabled}. "Off" withdraws the consents to mail about
        // followed companies and Branschbevakningar, which work only through the report. READ via GET /profile.
        // ConsentWritePolicy: it is a withdrawal, so browsing must never spend its tokens.
        group.MapPut("/periodic-report-mail", async (
            SetPeriodicReportMailCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.ConsentWritePolicy);

        group.MapPut("/match-summary-mail", async (
            SetMatchSummaryMailCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.MeWritePolicy);

        // ADR 0188 (#2265) — shows or hides the junior quick link in the /jobb hero: an idempotent set of {enabled}.
        // Turning it on over the cap of quick links is a 409. READ via GET /profile. The route carries its own
        // RequireAuthorization: this group authorizes per route, and MeWritePolicy gives an anonymous caller no limiter.
        group.MapPut("/junior-quick-link", async (
            SetJuniorQuickLinkCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.MeWritePolicy);

        // Profile cascade, external-login erasure and audit share the protected transaction.
        // Hard-delete + Identity-DELETE + audit-anonymisering sker av
        // HardDeleteAccountsJob efter 30-dagars restore-fönster (ADR 0024 D5+D6).
        //
        // POST /me/delete (inte DELETE): operationen BÄR en credential (re-auth-granten från
        // /auth/reauth/verify, #1739) för server-side re-auth (C5, epik #481) — DELETE-body har
        // odefinierad semantik (RFC 9110 §9.3.5) och kan strippas av proxies. ReauthenticationBehavior
        // löser in granten FÖRE handlern körs (en kapad long-lived session kan inte radera utan koden
        // som mejlats till kontots egen adress); vid fel → byte-identisk 401. Granten når aldrig
        // handlern och loggas aldrig.
        group.MapPost("/delete", async (
            DeleteAccountRequest body,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new DeleteAccountCommand(body.ReauthGrant), ct);
            if (result.IsFailure)
                return result.Error.ToProblemResult();

            return Results.NoContent();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.AccountDeletionPolicy);
    }

    /// <summary>
    /// POST /me/delete body — the re-auth grant from /auth/reauth/verify (C5, epik #481; #1739). A pure
    /// transport DTO; the grant is redeemed in ReauthenticationBehavior before the handler. Validated by
    /// DeleteAccountCommandValidator (NotEmpty) so an empty grant is 400.
    /// </summary>
    public sealed record DeleteAccountRequest(string? ReauthGrant);
}
