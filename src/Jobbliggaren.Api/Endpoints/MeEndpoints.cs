using Jobbliggaren.Api.Observability;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.Auth.Commands.DeleteAccount;
using Jobbliggaren.Application.Auth.Queries.GetCurrentUser;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobSeekers.Commands.SetDigestCadence;
using Jobbliggaren.Application.JobSeekers.Commands.SetJuniorQuickLink;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMailChoices;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMatchPreferences;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMyProfile;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationConsent;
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
        // (every new opt-in stamped, Art. 7(1); opt-out records the Art. 7(3) withdrawal, and ends the mails about matches). The digest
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

        // ADR 0087 D2 — how often the report comes, which no consent owns:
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

        // ADR 0217 (#1665) — the notification mails, each a consent of its own: PATCH = an idempotent set of the mails it
        // names, all on or all off. A mail about matches turned on while the watch is off is a 409 unless the client showed
        // the text that covers the watch (grantsWatch). READ via GET /profile. ConsentWritePolicy.
        group.MapPatch("/mail-choices", async (
            UpdateMailChoicesCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.NoContent()
                : result.Error.ToProblemResult();
        }).RequireAuthorization()
          .RequireRateLimiting(RateLimitingExtensions.ConsentWritePolicy);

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
