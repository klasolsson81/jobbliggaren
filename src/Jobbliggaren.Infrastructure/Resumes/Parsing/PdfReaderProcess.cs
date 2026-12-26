using System.Diagnostics;
using System.Globalization;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The body of <c>Jobbliggaren.PdfReader</c>: one CV file, PDF or DOCX, on standard input, one reading on standard output,
/// then the process ends (#2538). It gets no configuration, no connection string and no key.
/// <see cref="CvFileReader"/> starts it and sets its limits.
/// </summary>
public static class PdfReaderProcess
{
    internal const int OutOfMemoryExitCode = 3;

    /// <summary>Sent before the file is read, so the host can tell a reader that never ran from a file it refused.</summary>
    internal const byte Started = 1;

    public static int Run(CvFileKind kind)
    {
        // PdfPig and the extractor catch exceptions broadly and go on with what they have, running out of memory
        // included. What they then return is a part of the document, so one such exception anywhere refuses the file.
        var ranOutOfMemory = false;
        AppDomain.CurrentDomain.FirstChanceException += (_, thrown) =>
            ranOutOfMemory |= thrown.Exception is OutOfMemoryException;

        OfferToBeKilledFirst();
        EndWithoutTheHost();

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

            var extraction = PdfPigOpenXmlCvTextExtractor.Extract(file, kind, CancellationToken.None);
            // Nobody uses the layout of a refused file, and scanning it could reach a limit before the reason is sent (#2584).
            var layout = extraction.Status is CvExtractionStatus.TooManyPages or CvExtractionStatus.TooDemanding
                ? LayoutOfARefusedFile(kind, file.Length)
                : PdfPigCvLayoutAnalyzer.Analyze(file, kind, CancellationToken.None);
            var reading = new CvFileReading(extraction, layout);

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
    }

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
