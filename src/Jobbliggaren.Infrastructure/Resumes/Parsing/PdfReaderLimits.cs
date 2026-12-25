namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// What reading one CV file may cost (#2538). A real CV uses a small part of each; a file that reaches one is
/// refused whole.
/// </summary>
internal static class PdfReaderLimits
{
    /// <summary>The managed heap of the reader process. The runtime itself takes about 70 MB more.</summary>
    public const long HeapBytes = 256L * 1024 * 1024;

    /// <summary>From the start of the reader process to its answer.</summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);

    /// <summary>The most pages a PDF may have. The extractor refuses a longer one.</summary>
    public const int Pages = 50;

    /// <summary>
    /// Reader processes at once in one host. The import takes one per user
    /// (<c>HeavyCvWorkMetadata.Import</c>), so one user cannot hold them all.
    /// </summary>
    public const int ReadersAtOnce = 2;

    /// <summary>How many bytes of CV files this process handles before it returns their memory.</summary>
    public const long BytesBeforeMemoryIsReturned = 4L * 1024 * 1024;

    /// <summary>The most a reader may answer: room for the longest text it returns, twice.</summary>
    public const int AnswerBytes = 16 * 1024 * 1024;
}
