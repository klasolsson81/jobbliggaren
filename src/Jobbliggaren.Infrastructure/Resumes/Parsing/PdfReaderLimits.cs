namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// What reading one CV file and segmenting its text may cost (#2538). A real CV uses a small part of each; a file
/// that reaches one is refused whole.
/// </summary>
internal static class PdfReaderLimits
{
    /// <summary>The managed heap of the reader process. The runtime itself takes about 70 MB more.</summary>
    public const long HeapBytes = 256L * 1024 * 1024;

    /// <summary>From the start of the reader process to its answer.</summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Reader processes at once in one host. The import takes one per user
    /// (<c>HeavyCvWorkMetadata.Import</c>), so one user cannot hold them all.
    /// </summary>
    public const int ReadersAtOnce = 2;

    /// <summary>How many bytes of CV files this process handles before it returns their memory.</summary>
    public const long BytesBeforeMemoryIsReturned = 4L * 1024 * 1024;

    /// <summary>The most a reader may answer about the file itself: room for the longest text it returns, twice.</summary>
    public const int ReadingBytes = 16 * 1024 * 1024;

    /// <summary>
    /// The most its sections may take. The longest text gives 2 MB, or 5 MB in Chinese. As objects they take many
    /// times the memory, and this process shares its container with every request.
    /// </summary>
    public const int SectionsBytes = 8 * 1024 * 1024;

    public const int AnswerBytes = ReadingBytes + SectionsBytes;
}
