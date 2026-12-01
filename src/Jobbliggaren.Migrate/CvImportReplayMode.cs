using System.Runtime.InteropServices;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Replay;
using Microsoft.Extensions.DependencyInjection;

namespace Jobbliggaren.Migrate;

/// <summary>
/// The <c>replay-cv-import</c> mode: the counts-only replay of the CV import over every stored original
/// (#2365, ADR 0197, ADR 0033 amendment). It is started by one compose service under the <c>ops</c>
/// profile and by nothing else, and each run on the box needs Klas's own GO
/// (docs/runbooks/cv-import-replay.md).
///
/// <para>It writes exactly one line to stdout, the run's record, and never a log line: the container it
/// composes has no logger provider. Of an exception only the type name is ever printed.</para>
/// </summary>
internal static class CvImportReplayMode
{
    internal const string Name = "replay-cv-import";

    internal static Task<int> RunAsync(TextWriter stdout, CancellationToken processToken) =>
        RunAsync(stdout, Environment.GetEnvironmentVariable, File.ReadAllText, processToken);

    internal static async Task<int> RunAsync(
        TextWriter stdout,
        Func<string, string?> getEnv,
        Func<string, string> readFile,
        CancellationToken processToken)
    {
        CvImportReplayRecord record;
        try
        {
            using var run = CancellationTokenSource.CreateLinkedTokenSource(processToken);

            // Without this, SIGTERM ends the process after its exit handlers and the run's end row is
            // never written. Cancelling the signal lets the run stop between two owners and write it.
            using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                // Not awaited: the callbacks registered on the token run on the pool, so one that throws
                // faults this task and not the signal thread.
                _ = CancelQuietlyAsync(run);
            });

            var inputs = CvImportReplayInputs.Read(getEnv, readFile);

            await using var services = new ServiceCollection()
                .AddCvImportReplay(inputs.AppConnectionString, inputs.FieldEncryption)
                .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            record = await services.GetRequiredService<CvImportReplayRunner>().RunAsync(
                inputs.Commit,
                CvImportReplayRegistration.CreateAuditTrail(inputs.AppConnectionString),
                run.Token);
        }
        // Reached only before a run has an identity: an input was refused, or the services could not be
        // composed. The runner turns its own failures into a record.
        catch (Exception ex)
        {
            record = CvImportReplayRecord.Refused(new DateTimeProvider().UtcNow, ex.GetType());
        }

        try
        {
            await stdout.WriteLineAsync(CvImportReplayLine.Format(record));
        }
        // The line could not be written. The exit code is what is left to say so.
        catch (Exception)
        {
            return 1;
        }

        return record.Result == CvImportReplayResult.Failed ? 1 : 0;
    }

    private static async Task CancelQuietlyAsync(CancellationTokenSource run)
    {
        try
        {
            await run.CancelAsync().ConfigureAwait(false);
        }
        // The run ended and disposed its source between the signal and this call.
        catch (ObjectDisposedException)
        {
        }
    }
}
