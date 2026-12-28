namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// What reading one CV file and segmenting its text may cost (#2538). A real CV uses a small part of each; a file
/// that reaches one is refused whole. <c>.github/scripts/cv-reader-in-image.sh</c> starts the reader with the same heap,
/// deadline and environment, so a change here is made there too.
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

    /// <summary>
    /// The most a reader may answer about the file itself. The largest answer measured for a CV that can be saved
    /// (<c>CvSize</c>) is 2.4 MB, with tracked changes in every line and in a header as long as the CV.
    /// </summary>
    public const int ReadingBytes = 8 * 1024 * 1024;

    /// <summary>
    /// The most its sections may take: 1 MB measured for a CV that can be saved, 5 MB for the longest text the reader
    /// lets through, both in Chinese. As objects they take many times the memory, and this process shares its container
    /// with every request.
    /// </summary>
    public const int SectionsBytes = 8 * 1024 * 1024;

    public const int AnswerBytes = ReadingBytes + SectionsBytes;
}
