namespace Jobbliggaren.Api.RateLimiting;

/// <summary>
/// Marks an endpoint whose work or memory grows with the length of the CV: the ones that run the review
/// (#2535), and the skill and section proposals of an uploaded CV (#2538). The global limiter runs one
/// such request at a time per user, across all marked endpoints. The import is not marked: its request
/// also waits for the file to arrive, and <c>ResumeImportPolicy</c> already keeps it to a few per minute.
/// </summary>
internal sealed class HeavyCvWorkMetadata
{
    public static readonly HeavyCvWorkMetadata Instance = new();
}
