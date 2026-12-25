using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;

namespace Jobbliggaren.PdfReader;

/// <summary>Reads one uploaded CV file, PDF or DOCX, in a process of its own (#2538). <c>CvFileReader</c> starts it.</summary>
public static class PdfReaderProgram
{
    private const int UsageExitCode = 64;

    private static int Main(string[] args)
    {
        if (Console.IsInputRedirected && args is [var name] && Enum.TryParse<CvFileKind>(name, out var kind)
            && Enum.IsDefined(kind))
        {
            return PdfReaderProcess.Run(kind);
        }

        Console.Error.WriteLine("Usage: Pdf|Docx, with the file on standard input. The application starts it for each uploaded CV.");
        return UsageExitCode;
    }
}
