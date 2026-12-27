using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;

namespace Jobbliggaren.StubCvReader;

/// <summary>
/// The production reader process with another segmenter (#2556): one that never answers. When the text begins with
/// <see cref="Throws"/> it throws what it read, and with <see cref="RunsOutOfMemory"/> it hides that the memory ran out
/// behind another exception. <c>CvFileReaderTests</c> starts it.
/// </summary>
public static class StubCvReaderProgram
{
    public const string Throws = "Kasta";
    public const string RunsOutOfMemory = "Minne";

    private static int Main(string[] args) => PdfReaderProcess.Run(Enum.Parse<CvFileKind>(args[0]), () => new StubSegmenter());

    private sealed class StubSegmenter : IResumeSegmenter
    {
        public ResumeSegmentationResult Segment(string rawText, CvTextProvenance provenance)
        {
            if (rawText.StartsWith(Throws, StringComparison.Ordinal))
                throw new InvalidDataException(rawText);

            if (rawText.StartsWith(RunsOutOfMemory, StringComparison.Ordinal))
            {
                try
                {
                    GC.KeepAlive(new byte[512 * 1024 * 1024]);
                }
                catch (OutOfMemoryException full)
                {
                    throw new TypeInitializationException(nameof(StubSegmenter), full);
                }
            }

            Thread.Sleep(Timeout.Infinite);
            throw new InvalidOperationException("The wait has no end.");
        }
    }
}
