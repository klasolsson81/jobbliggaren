namespace Jobbliggaren.Api.RateLimiting;

/// <summary>
/// Marks an endpoint that runs the review of a whole CV inside the request (#2535). The global limiter
/// runs one such request at a time per user, across all marked endpoints. The import is not marked: its
/// request also waits for the file to arrive, and <c>ResumeImportPolicy</c> already keeps it to a few
/// per minute.
/// </summary>
internal sealed class ReviewsCvTextMetadata
{
    public static readonly ReviewsCvTextMetadata Instance = new();
}
