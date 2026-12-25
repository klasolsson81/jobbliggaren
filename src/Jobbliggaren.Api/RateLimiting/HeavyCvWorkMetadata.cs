namespace Jobbliggaren.Api.RateLimiting;

/// <summary>
/// Marks an endpoint whose work or memory grows with the size of the CV (#2535, #2538): it reviews,
/// decrypts, renders or returns the whole text, or reads every proposal an import stored. The global
/// limiter runs one such request at a time per user, across all endpoints with <see cref="Instance"/>.
/// </summary>
internal sealed class HeavyCvWorkMetadata
{
    public static readonly HeavyCvWorkMetadata Instance = new("heavy-cv-work", 1);

    /// <summary>
    /// The uploaded file as it was. It leaves at the speed of the reader's connection, so it has a line of
    /// its own: a slow download must not hold up the pages that show the CV.
    /// </summary>
    public static readonly HeavyCvWorkMetadata FileDownload = new("cv-file-download", 2);

    /// <summary>
    /// The import. Its request lasts while the file arrives, so a slow upload has a line of its own too.
    /// <c>ResumeImportPolicy</c> counts how many start in a window, not how many overlap.
    /// </summary>
    public static readonly HeavyCvWorkMetadata Import = new("cv-import", 1);

    private HeavyCvWorkMetadata(string line, int atOnce)
    {
        Line = line;
        AtOnce = atOnce;
    }

    public string Line { get; }

    public int AtOnce { get; }
}
