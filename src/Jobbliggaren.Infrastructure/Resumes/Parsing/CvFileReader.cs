using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Microsoft.Extensions.Logging;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// <see cref="ICvFileReader"/>. Every file is read in a process of its own, started for that file and ended
/// with it (#2538): PdfPig cannot be interrupted, and what a file costs is not known before it has
/// been read. A process has a heap the runtime enforces, a deadline, and an end that
/// takes nothing else with it.
/// </summary>
internal sealed partial class CvFileReader(ILogger<CvFileReader> logger) : ICvFileReader, IDisposable
{
    internal const string ReaderAssembly = "Jobbliggaren.PdfReader.dll";

    // 128 + SIGKILL, as .NET reports it on Linux.
    private const int KilledExitCode = 137;

    // What the runtime needs to start and to compare text as this process does. Nothing else is handed
    // over: a host's environment holds connection strings and keys.
    private static readonly string[] InheritedVariables =
    [
        "SystemRoot", "LANG", "LC_ALL", "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT",
        "DOTNET_SYSTEM_GLOBALIZATION_PREDEFINED_CULTURES_ONLY",
    ];

    private readonly SemaphoreSlim _readers = new(PdfReaderLimits.ReadersAtOnce);
    private readonly TimeSpan _deadline = PdfReaderLimits.Deadline;
    private readonly string _readerPath = ReaderPath;
    private long _bytesSinceMemoryWasReturned;

    /// <summary>For a test: a deadline it need not wait out, or a reader that cannot start.</summary>
    internal CvFileReader(ILogger<CvFileReader> logger, TimeSpan deadline, string? readerPath = null)
        : this(logger) => (_deadline, _readerPath) = (deadline, readerPath ?? ReaderPath);

    /// <summary>
    /// Called when a host registers the reader, so a build that cannot start it stops there and not at the
    /// first CV. It asks for what the runtime asks for: the reader, its two manifests and every assembly the
    /// dependency manifest names.
    /// </summary>
    internal static void EnsureReaderIsDeployed() => EnsureReaderIsDeployed(ReaderPath, DotnetPath());

    internal static void EnsureReaderIsDeployed(string readerPath, string dotnetPath)
    {
        var dependencies = Path.ChangeExtension(readerPath, ".deps.json");
        string[] needed = [dotnetPath, readerPath, Path.ChangeExtension(readerPath, ".runtimeconfig.json"), dependencies];
        var folder = Path.GetDirectoryName(readerPath)!;

        var missing = needed.Where(path => !File.Exists(path)).ToList();
        if (missing.Count == 0)
            missing = [.. AssembliesIn(dependencies).Where(name => !File.Exists(Path.Combine(folder, name)))];

        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"The CV file reader cannot start. Missing: {string.Join(", ", missing)}. The host has to reference the Jobbliggaren.PdfReader project.");
        }
    }

    // The manifest names a package's assembly by its place in the package; a build puts it beside the application.
    private static List<string> AssembliesIn(string dependencies)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(dependencies));
        return
        [
            .. manifest.RootElement.GetProperty("targets").EnumerateObject()
                .SelectMany(target => target.Value.EnumerateObject())
                .Where(library => library.Value.TryGetProperty("runtime", out _))
                .SelectMany(library => library.Value.GetProperty("runtime").EnumerateObject())
                .Select(assembly => Path.GetFileName(assembly.Name)),
        ];
    }

    private static string ReaderPath => Path.Combine(AppContext.BaseDirectory, ReaderAssembly);

    public async ValueTask<CvFileReading> ReadAsync(
        ReadOnlyMemory<byte> file, CvFileKind kind, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await _readers.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ReturnMemoryBeforeAReaderStarts(file.Length);
            return await ReadInItsOwnProcessAsync(file, kind, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _readers.Release();
        }
    }

    public void Dispose() => _readers.Dispose();

    // The reader shares the container's memory with this process, and the runtime does not know that a reader is
    // about to need it: it keeps what earlier files left behind until its own heap is large (#2554). It pauses
    // every request, so not Aggressive, which pauses for much longer; a background collection comes too late. An
    // ordinary CV is far below the limit and does not pay for this.
    private void ReturnMemoryBeforeAReaderStarts(int fileBytes)
    {
        if (Interlocked.Add(ref _bytesSinceMemoryWasReturned, fileBytes) < PdfReaderLimits.BytesBeforeMemoryIsReturned)
            return;

        Interlocked.Exchange(ref _bytesSinceMemoryWasReturned, 0);
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    private async Task<CvFileReading> ReadInItsOwnProcessAsync(
        ReadOnlyMemory<byte> file, CvFileKind kind, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        using var process = Process.Start(StartInfo(_readerPath, kind))
            ?? throw new InvalidOperationException("The CV file reader did not start.");
        using var clock = new CancellationTokenSource(_deadline);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(clock.Token, cancellationToken);

        byte[]? answer;
        Task errors = Task.CompletedTask;
        // Ending the process is what ends the reads and writes below, on every platform.
        await using (deadline.Token.Register(() => Kill(process)).ConfigureAwait(false))
        {
            try
            {
                // Read and thrown away: an unhandled exception's text may quote the file.
                errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, CancellationToken.None);
                await SendAsync(process, file).ConfigureAwait(false);
                answer = await ReceiveAsync(process.StandardOutput.BaseStream).ConfigureAwait(false);
            }
            finally
            {
                Kill(process);
                await errors.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var elapsedMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        // A fault of ours, not of the file: the user must not be told to change the CV.
        if (answer is ([] or [not PdfReaderProcess.Started, ..]) && !deadline.IsCancellationRequested)
            throw new InvalidOperationException($"The CV file reader ended before it started to read. Exit code: {process.ExitCode}.");

        if (answer is [PdfReaderProcess.Started, ..] && PdfReaderAnswer.TryRead(answer.AsMemory(1)) is { } reading)
        {
            LogRead(logger, kind, file.Length, elapsedMs, process.ExitCode);
            return WithThePageLimitNamed(reading);
        }

        // Ended by the kernel, which does so when the container is out of memory. The reader's own heap limit ends it
        // with another code, so this says nothing about the file either (#2554).
        if (answer is not null && process.ExitCode == KilledExitCode && !deadline.IsCancellationRequested)
            throw new InvalidOperationException("The CV file reader was ended from outside while it read.");

        var timedOut = deadline.IsCancellationRequested;
        LogRefused(logger, kind, file.Length, elapsedMs, timedOut, process.ExitCode);
        return new CvFileReading(
            new CvExtractionResult(
                string.Empty,
                timedOut ? CvExtractionStatus.TimedOut : CvExtractionStatus.ReaderStopped,
                string.Empty,
                string.Empty),
            kind == CvFileKind.Pdf
                ? CvLayoutMetrics.Failed(file.Length)
                : CvLayoutMetrics.NotApplicable(file.Length));
    }

    // The extractor has one status for too many pages and too much text, and the user can only act on the right one (#2584).
    private static CvFileReading WithThePageLimitNamed(CvFileReading reading) =>
        reading.Extraction.Status == CvExtractionStatus.TooDemanding && reading.Layout.PageCount > PdfReaderLimits.Pages
            ? new CvFileReading(reading.Extraction with { Status = CvExtractionStatus.TooManyPages }, reading.Layout)
            : reading;

    private static ProcessStartInfo StartInfo(string readerPath, CvFileKind kind)
    {
        var start = new ProcessStartInfo(DotnetPath())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        start.ArgumentList.Add(readerPath);
        start.ArgumentList.Add(kind.ToString());

        start.Environment.Clear();
        foreach (var name in InheritedVariables)
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
                start.Environment[name] = value;
        }

        start.Environment["DOTNET_GCHeapHardLimit"] =
            PdfReaderLimits.HeapBytes.ToString("X", CultureInfo.InvariantCulture);
        start.Environment["DOTNET_gcServer"] = "0";
        start.Environment["DOTNET_gcConcurrent"] = "0";
        // No diagnostics socket or crash dump: either would leave a trace of the file on disk.
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        start.Environment["DOTNET_TieredPGO"] = "0";
        return start;
    }

    // The runtime this process runs on: <root>/shared/Microsoft.NETCore.App/<version>/.
    private static string DotnetPath() => Path.GetFullPath(Path.Combine(
        RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..",
        OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    private static async Task SendAsync(Process process, ReadOnlyMemory<byte> file)
    {
        try
        {
            await using var input = process.StandardInput.BaseStream;
            await input.WriteAsync(file).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The reader is gone. It gives no answer, and that is what the caller acts on.
        }
    }

    // Null when the reader answers with more than an answer can be.
    private static async Task<byte[]?> ReceiveAsync(Stream output)
    {
        using var answer = new MemoryStream();
        var buffer = new byte[81920];
        try
        {
            int read;
            while ((read = await output.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            {
                if (answer.Length + read > PdfReaderLimits.AnswerBytes)
                    return null;

                answer.Write(buffer, 0, read);
            }
        }
        catch (IOException)
        {
            return null;
        }

        return answer.ToArray();
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It has already ended.
        }
    }

    // One line for every answer, so the server's log shows how many files were read and how long each took (#2584).
    [LoggerMessage(
        EventId = 25840, Level = LogLevel.Information,
        Message = "A CV file was read. Kind: {Kind}, bytes: {Bytes}, elapsed ms: {ElapsedMs}, exit code: {ExitCode}")]
    private static partial void LogRead(ILogger logger, CvFileKind kind, int bytes, long elapsedMs, int exitCode);

    [LoggerMessage(
        EventId = 25380, Level = LogLevel.Warning,
        Message = "A CV file was refused by the reader. Kind: {Kind}, bytes: {Bytes}, elapsed ms: {ElapsedMs}, deadline reached: {DeadlineReached}, exit code: {ExitCode}")]
    private static partial void LogRefused(
        ILogger logger, CvFileKind kind, int bytes, long elapsedMs, bool deadlineReached, int exitCode);
}
