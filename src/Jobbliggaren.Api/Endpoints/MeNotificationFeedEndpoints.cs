using System.Text.Json.Serialization;
using Jobbliggaren.Api.Common;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeed;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedCriterionAds;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedFollowedAds;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedMatches;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedNonTopMatches;
using Jobbliggaren.Application.NotificationFeed;
using Jobbliggaren.Application.NotificationFeed.Commands.DismissNotification;
using Jobbliggaren.Application.NotificationFeed.Commands.DismissNotificationsThrough;
using Jobbliggaren.Application.NotificationFeed.Commands.MarkNotificationFeedBacklogRead;
using Jobbliggaren.Application.NotificationFeed.Commands.MarkNotificationFeedBacklogsRead;
using Jobbliggaren.Application.NotificationFeed.Commands.MarkNotificationRead;
using Jobbliggaren.Application.NotificationFeed.Commands.MarkNotificationsReadThrough;
using Jobbliggaren.Application.NotificationFeed.Queries.GetMyNotificationFeed;
using Jobbliggaren.Domain.Common;
using Mediator;

namespace Jobbliggaren.Api.Endpoints;

/// <summary>
/// The notification bell (#1666, #2130). Route prefix <c>/api/v1/me/notification-feed</c> ("my data" convention, and
/// "notification-feed" because "notification" already names the e-mail consents under <c>/api/v1/me</c>). The user
/// comes from the session only; no route, query or body carries one, so there is no IDOR surface.
/// <list type="bullet">
/// <item>One GET with no parameters: the feed and the user's switches. It writes nothing.</item>
/// <item>Four POST marks: one notification read, and everything read through a token (#2130), one notification
///   taken out of the bell with its X (#2151), and everything taken out through a token, "Rensa alla" (#2402). They set
///   the source rows' own bell flags (<c>read_in_notification_feed</c>; the two dismissals also
///   <c>dismissed_from_notification_feed</c>) and move no watermark. 204 for every request from a signed-in owner,
///   whether or not the row exists, is theirs, or is still listed.</item>
/// <item>Five PUT switches: the whole bell (#2402), whether a type reaches it (#2130; the third, Branschbevakning,
///   #1663), and whether Good and Strong matches do (#2402). Delivery choices, never consents; each carries only
///   <c>{enabled}</c>. Switching ON first marks what arrived while it was off as read, then clears the stamp.</item>
/// </list>
/// </summary>
public static class MeNotificationFeedEndpoints
{
    // The path segment of each source: a closed set, never a bare enum name or number from the wire. Anything else is a
    // 400 decided from the request alone, before any read.
    private static readonly Dictionary<string, NotificationFeedSourceKind> Sources =
        new Dictionary<string, NotificationFeedSourceKind>(StringComparer.Ordinal)
        {
            ["matches"] = NotificationFeedSourceKind.Match,
            ["followed-company-ads"] = NotificationFeedSourceKind.FollowedCompanyAd,
            ["company-watch-criterion-ads"] = NotificationFeedSourceKind.CompanyWatchCriterionAd,
        };

    public static void MapMeNotificationFeedEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/me/notification-feed")
            .WithTags("Me")
            .RequireAuthorization();

        // private, no-store: the payload is per user and carries stored match grades (parity
        // MeFollowedCompanyAdsEndpoints). 200 { items, sources, settings }.
        group.MapGet("/", async (HttpContext http, IMediator mediator, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(new GetMyNotificationFeedQuery(), ct);
            return Results.Ok(result);
        }).RequireRateLimiting(RateLimitingExtensions.NotificationFeedReadPolicy);

        // #2130 - one notification read. The ad id (non-PII, already in /jobb/{id}) is in the path; the owner is not.
        // 204 on Success, also when nothing changes (a missing or foreign row, or a match whose consent is withdrawn):
        // never a 404, which would reveal whether the user has the row. A non-GUID id never matches the route. The
        // segment names the row the user acted on and stays a closed set; the mark reaches the ad in every source (#2158).
        group.MapPost("/{source}/{jobAdId:guid}/read", async (
            string source, Guid jobAdId, IMediator mediator, CancellationToken ct) =>
        {
            if (!Sources.ContainsKey(source))
                return UnknownSource();

            var result = await mediator.Send(new MarkNotificationReadCommand(jobAdId), ct);
            return result.IsSuccess ? Results.NoContent() : result.Error.ToProblemResult();
        }).RequireRateLimiting(RateLimitingExtensions.NotificationFeedMarkPolicy);

        // #2151 - the X on one notification: takes that ad out of the bell, in every source (#2158), nothing else. A POST
        // and not a DELETE: no row is deleted (#2138 forbids it), a flag is set. Same 204 for every signed-in owner.
        group.MapPost("/{source}/{jobAdId:guid}/dismiss", async (
            string source, Guid jobAdId, IMediator mediator, CancellationToken ct) =>
        {
            if (!Sources.ContainsKey(source))
                return UnknownSource();

            var result = await mediator.Send(new DismissNotificationCommand(jobAdId), ct);
            return result.IsSuccess ? Results.NoContent() : result.Error.ToProblemResult();
        }).RequireRateLimiting(RateLimitingExtensions.NotificationFeedMarkPolicy);

        // #2130 - "Markera alla som lästa" for one source: everything new, unread and no newer than the token the feed
        // returned for it. A missing or malformed token is a 400 before any read.
        group.MapPost("/{source}/read", async (
            string source, MarkNotificationsReadThroughRequest request, IMediator mediator, CancellationToken ct) =>
        {
            if (!Sources.TryGetValue(source, out var kind))
                return UnknownSource();

            var result = await mediator.Send(new MarkNotificationsReadThroughCommand(kind, request.ThroughToken), ct);
            return result.IsSuccess ? Results.NoContent() : result.Error.ToProblemResult();
        }).RequireRateLimiting(RateLimitingExtensions.NotificationFeedMarkThroughPolicy);

        // #2402 - "Rensa alla" for one source: every row the bell could list for it, read or not, no newer than the token
        // the feed returned for it. The key is required and null is allowed: null is the token the feed returns when
        // nothing is new, and the source then bounds the clear by its own watermark. An unknown source, a missing key or
        // a malformed token is a 400 before any read; every other request from a signed-in owner is a 204, with no count.
        group.MapPost("/{source}/dismiss", async (
            string source, DismissNotificationsThroughRequest request, IMediator mediator, CancellationToken ct) =>
        {
            if (!Sources.TryGetValue(source, out var kind))
                return UnknownSource();

            var result = await mediator.Send(new DismissNotificationsThroughCommand(kind, request.ThroughToken), ct);
            return result.IsSuccess ? Results.NoContent() : result.Error.ToProblemResult();
        }).RequireRateLimiting(RateLimitingExtensions.NotificationFeedDismissThroughPolicy);

        // The bell's five switches share one bucket of their own (#2402), apart from me-write, so the settings view can
        // never starve the consents and the mail pauses. A switch-on is ONE request on it, backlog mark included.

        // #2402 - the whole bell. Switching it ON marks every source's backlog first.
        group.MapPut("/", (SetNotificationFeedCommand command, IMediator mediator, CancellationToken ct) =>
            SwitchAsync(
                command.Enabled,
                () => mediator.Send(new MarkNotificationFeedBacklogsReadCommand(), ct),
                () => mediator.Send(command, ct)))
            .RequireRateLimiting(RateLimitingExtensions.NotificationFeedSettingsPolicy);

        // #2130 - whether a type reaches the bell.
        group.MapPut("/matches", (
            SetNotificationFeedMatchesCommand command, IMediator mediator, CancellationToken ct) =>
            SwitchAsync(command.Enabled, BacklogOf(NotificationFeedSourceKind.Match, mediator, ct), () => mediator.Send(command, ct)))
            .RequireRateLimiting(RateLimitingExtensions.NotificationFeedSettingsPolicy);

        group.MapPut("/followed-company-ads", (
            SetNotificationFeedFollowedAdsCommand command, IMediator mediator, CancellationToken ct) =>
            SwitchAsync(command.Enabled, BacklogOf(NotificationFeedSourceKind.FollowedCompanyAd, mediator, ct), () => mediator.Send(command, ct)))
            .RequireRateLimiting(RateLimitingExtensions.NotificationFeedSettingsPolicy);

        // #1663 (ADR 0175 D8) - the third switch, Branschbevakning. It stops the bell only: the scan, the hits, Översikt's
        // count and the page of new ads go on.
        group.MapPut("/company-watch-criterion-ads", (
            SetNotificationFeedCriterionAdsCommand command, IMediator mediator, CancellationToken ct) =>
            SwitchAsync(command.Enabled, BacklogOf(NotificationFeedSourceKind.CompanyWatchCriterionAd, mediator, ct), () => mediator.Send(command, ct)))
            .RequireRateLimiting(RateLimitingExtensions.NotificationFeedSettingsPolicy);

        // #2402 - whether Good and Strong matches reach the bell; true means they do. Switching it ON marks the match
        // source's backlog first, which reads the floor's stamp among the others.
        group.MapPut("/non-top-matches", (
            SetNotificationFeedNonTopMatchesCommand command, IMediator mediator, CancellationToken ct) =>
            SwitchAsync(command.Enabled, BacklogOf(NotificationFeedSourceKind.Match, mediator, ct), () => mediator.Send(command, ct)))
            .RequireRateLimiting(RateLimitingExtensions.NotificationFeedSettingsPolicy);
    }

    private static Func<ValueTask<Result>> BacklogOf(
        NotificationFeedSourceKind kind, IMediator mediator, CancellationToken cancellationToken) =>
        () => mediator.Send(new MarkNotificationFeedBacklogReadCommand(kind), cancellationToken);

    /// <summary>
    /// A switch. Switching ON first marks what arrived while it was off as read, then the replay-marked command clears
    /// the stamp: the stamp is the key to the backlog, so it must still be there when the backlog is marked.
    /// The mark is composed HERE and not inside the settings command because the writer-replay guard (ADR 0146)
    /// forbids a bulk write in a replayed handler. A failure between the two leaves the type off with its backlog
    /// read, which is harmless; one after a producer committed a row in between leaves that row unread, which is a new
    /// notification, not a flood. Switching OFF is the stamp alone.
    /// </summary>
    private static async Task<IResult> SwitchAsync(
        bool enabled,
        Func<ValueTask<Result>> markBacklog,
        Func<ValueTask<Result<Guid>>> set)
    {
        if (enabled)
        {
            var marked = await markBacklog();
            if (marked.IsFailure)
                return marked.Error.ToProblemResult();
        }

        var result = await set();
        return result.IsSuccess ? Results.NoContent() : result.Error.ToProblemResult();
    }

    private static IResult UnknownSource() =>
        DomainError.Validation("NotificationFeed.UnknownSource", "Okänd notiskälla.").ToProblemResult();
}

/// <summary>
/// The body of "Markera alla som lästa" for one source: the token the feed returned for it, as the original string
/// (the API stores microseconds). Required on the wire: a body without it is a 400, never an unbound default.
/// </summary>
public sealed record MarkNotificationsReadThroughRequest([property: JsonRequired] DateTimeOffset ThroughToken);

/// <summary>
/// The body of "Rensa alla" for one source (#2402): the token the feed returned for it, as the original string, or
/// <c>null</c> when the feed returned none. The key is required on the wire, so a body without it is a 400 and never an
/// unbound <c>null</c>.
/// </summary>
public sealed record DismissNotificationsThroughRequest([property: JsonRequired] DateTimeOffset? ThroughToken);
