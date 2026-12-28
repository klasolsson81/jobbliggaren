using System.Diagnostics;
using System.Globalization;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The body of <c>Jobbliggaren.PdfReader</c>: one CV file, PDF or DOCX, on standard input, one reading on standard
/// output, then the process ends (#2538). The text is segmented here too, so what that costs has the same bounds
/// (#2556). It gets no configuration, no connection string and no key. <see cref="CvFileReader"/> starts it and sets
/// its limits.
/// </summary>
public static class PdfReaderProcess
{
    internal const int OutOfMemoryExitCode = 3;

    internal const int SegmenterFailedExitCode = 4;

    /// <summary>Sent before the file is read, so the host can tell a reader that never ran from a file it refused.</summary>
    internal const byte Started = 1;

    public static int Run(CvFileKind kind) =>
        Run(kind, () => new HeadingDrivenResumeSegmenter(CvParsingLexiconLoader.Load(), CvPlaceLexiconLoader.Load()));

    /// <summary>For a test: a reader with another segmenter.</summary>
    public static int Run(CvFileKind kind, Func<IResumeSegmenter> segmenter)
    {
        // PdfPig and the extractor catch exceptions broadly and go on with what they have, running out of memory
        // included. What they then return is a part of the document, so one such exception refuses the file, wherever it is
        // thrown but in the earlier versions of a PDF: those are then reported as not read.
        var ranOutOfMemory = false;
        PdfEarlierVersions.NoteOutOfMemory();
        AppDomain.CurrentDomain.FirstChanceException += (_, thrown) =>
        {
            // Never written back as false: two threads may be here at once.
            if (thrown.Exception is OutOfMemoryException && !PdfEarlierVersions.NoteOutOfMemory())
                Volatile.Write(ref ranOutOfMemory, true);
        };

        OfferToBeKilledFirst();
        EndWithoutTheHost();

        // Loads its lexicons while the file is read, so that they cost a real CV little time.
        var loading = Task.Run(segmenter);

        try
        {
            using var output = Console.OpenStandardOutput();
            output.WriteByte(Started);
            output.Flush();

            byte[] file;
            using (var input = Console.OpenStandardInput())
            using (var buffer = new MemoryStream())
            {
                input.CopyTo(buffer);
                file = buffer.ToArray();
            }

            var reading = Read(file, kind, () => loading.GetAwaiter().GetResult(), CancellationToken.None);

            using var answer = new MemoryStream();
            PdfReaderAnswer.Write(answer, reading);
            if (ranOutOfMemory)
                return OutOfMemoryExitCode;

            answer.WriteTo(output);
            return 0;
        }
        catch (OutOfMemoryException)
        {
            return OutOfMemoryExitCode;
        }
        catch (SegmenterFailedException)
        {
            return ranOutOfMemory ? OutOfMemoryExitCode : SegmenterFailedExitCode;
        }
    }

    internal static CvFileReading Read(
        ReadOnlyMemory<byte> file, CvFileKind kind, Func<IResumeSegmenter> segmenter, CancellationToken cancellationToken)
    {
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(file, kind, cancellationToken);
        // Nobody uses the layout of a refused file, and scanning it could reach a limit before the reason is sent (#2584).
        var layout = extraction.Status is CvExtractionStatus.TooManyPages or CvExtractionStatus.TooDemanding
            ? LayoutOfARefusedFile(kind, file.Length)
            : PdfPigCvLayoutAnalyzer.Analyze(file, kind, cancellationToken);
        return new CvFileReading(
            extraction, layout, CvFileReading.HoldsText(extraction) ? Segment(extraction, segmenter) : null);
    }

    // The exception may quote the CV, so nothing of it is kept.
    private static ResumeSegmentationResult Segment(CvExtractionResult extraction, Func<IResumeSegmenter> segmenter)
    {
        try
        {
            return segmenter().Segment(extraction.RawText, extraction.Provenance);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new SegmenterFailedException();
        }
    }

    private sealed class SegmenterFailedException : Exception;

    internal static CvLayoutMetrics LayoutOfARefusedFile(CvFileKind kind, int bytes) =>
        kind == CvFileKind.Pdf ? CvLayoutMetrics.Failed(bytes) : CvLayoutMetrics.NotApplicable(bytes);

    // The host ends the reader at the deadline. This is for a host that is gone by then.
    private static void EndWithoutTheHost() =>
        new Thread(() =>
        {
            Thread.Sleep(PdfReaderLimits.Deadline + TimeSpan.FromSeconds(5));
            using var self = Process.GetCurrentProcess();
            self.Kill();
        })
        { IsBackground = true }.Start();

    // The reader shares its container's memory limit with the host that started it. If the kernel has to
    // choose, it is the reader that goes. A process may always raise its own score.
    private static void OfferToBeKilledFirst()
    {
        if (!OperatingSystem.IsLinux())
            return;

        try
        {
            File.WriteAllText("/proc/self/oom_score_adj", 1000.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The limits above still hold without it.
        }
    }
}
