using Jobbliggaren.Infrastructure.Resumes.Parsing;

namespace Jobbliggaren.PdfReader;

/// <summary>Reads one uploaded PDF, in a process of its own (#2538). <c>CvFileReader</c> starts it.</summary>
public static class PdfReaderProgram
{
    private const int UsageExitCode = 64;

    private static int Main()
    {
        if (Console.IsInputRedirected)
            return PdfReaderProcess.Run();

        Console.Error.WriteLine("Reads one PDF from standard input. The application starts it for each uploaded PDF.");
        return UsageExitCode;
    }
}
