using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;

namespace Jobbliggaren.TestSupport;

/// <summary>
/// What the reader process does with a file, done here and not in the reader process. For a test about what
/// a CV's text leads to: starting a process for each file is slow, and on a machine short of memory one can miss the
/// reader's deadline and fail a test that is not about it. The reading is written and read back as the process hands it
/// over, so what the answer cannot carry fails here. <c>CvFileReaderTests</c> pins that the process returns the same
/// reading, and tests the deadline.
/// </summary>
internal sealed class InProcessCvFileReader(IResumeSegmenter segmenter) : ICvFileReader
{
    public ValueTask<CvFileReading> ReadAsync(
        ReadOnlyMemory<byte> file, CvFileKind kind, CancellationToken cancellationToken)
    {
        using var answer = new MemoryStream();
        PdfReaderAnswer.Write(answer, PdfReaderProcess.Read(file, kind, () => segmenter, cancellationToken));
        return ValueTask.FromResult(PdfReaderAnswer.TryRead(answer.ToArray())
            ?? throw new InvalidOperationException("The reader's answer to this file is refused by the host."));
    }
}
