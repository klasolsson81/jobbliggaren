using System.Text;
using Jobbliggaren.Application.Resumes.Replay;
using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// The mode's own handling around a run (#2365, ADR 0197): what it does with a run it cannot compose
/// and with a line it cannot write. A run over stored originals is in
/// <c>Jobbliggaren.Worker.IntegrationTests</c>.
/// </summary>
public class CvImportReplayModeTests
{
    [Fact]
    public async Task ARunThatCannotBeComposed_WritesOneLineThatSaysSo_AndReturnsOne()
    {
        var stdout = new StringWriter();

        var exitCode = await CvImportReplayMode.RunAsync(
            stdout, _ => null, _ => throw new FileNotFoundException(), CancellationToken.None);

        exitCode.ShouldBe(1);
        var line = stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        line.ShouldContain("\"result\":\"Failed\"");
        line.ShouldContain("\"failure\":\"System.InvalidOperationException\"");
    }

    // A closed pipe: `docker compose run` whose reader has gone.
    [Fact]
    public async Task ALineThatCannotBeWritten_EndsWithExitCodeOne_AndNoExceptionLeavesTheMode()
    {
        var exitCode = await CvImportReplayMode.RunAsync(
            new ClosedPipe(), _ => null, _ => throw new FileNotFoundException(), CancellationToken.None);

        exitCode.ShouldBe(1);
    }

    // The actor is Program.cs's Ctrl+C or exit handler: a thread of its own that calls Cancel() on the
    // process source and catches only ObjectDisposedException. What becomes of a cancelled run is the
    // runner's, and CvImportReplayRunnerTests holds it.
    //
    // DECLARED UNREACHABLE (AGENTS.md §5 Tests): no callback the replay's chain registers on the run's
    // token is known to throw. Asserts only that one that did would be run in a task and would not
    // reach the handler's thread.
    [Fact]
    public async Task TheProcessTokenCancelledOnAHandlersThread_CancelsTheRunsToken_AndRunsTheRunsCallbacksInATask()
    {
        using var process = new CancellationTokenSource();
        var stdout = new StringWriter();
        var callbackRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool? callbackRanInATask = null;
        Exception? thrownOnTheHandlersThread = null;

        var exitCode = await CvImportReplayMode.RunAsync(
            stdout,
            StatedEnvironment,
            _ => throw new FileNotFoundException(),
            async (_, runToken) =>
            {
                using var registration = runToken.Register(() =>
                {
                    callbackRanInATask = Task.CurrentId is not null;
                    callbackRan.TrySetResult();
                    throw new InvalidOperationException("A cancellation callback of the run threw.");
                });

                var handler = new Thread(() =>
                {
                    try
                    {
                        process.Cancel();
                    }
                    catch (Exception ex)
                    {
                        thrownOnTheHandlersThread = ex;
                    }
                });
                handler.Start();
                handler.Join();

                await callbackRan.Task.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
                runToken.ThrowIfCancellationRequested();
                throw new InvalidOperationException("The run's token was not cancelled.");
            },
            process.Token);

        thrownOnTheHandlersThread.ShouldBeNull();
        callbackRanInATask.ShouldBe(true);
        exitCode.ShouldBe(1);
        var line = stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        line.ShouldContain("\"failure\":\"System.OperationCanceledException\"");
    }

    // A signal that arrived before the mode began: the process token is cancelled when the mode gets it.
    [Fact]
    public async Task AProcessTokenCancelledBeforeTheRun_HandsTheRunACancelledToken()
    {
        using var process = new CancellationTokenSource();
        await process.CancelAsync();
        bool? cancelledAtTheStart = null;

        await CvImportReplayMode.RunAsync(
            new StringWriter(),
            StatedEnvironment,
            _ => throw new FileNotFoundException(),
            (_, runToken) =>
            {
                cancelledAtTheStart = runToken.IsCancellationRequested;
                return Task.FromException<CvImportReplayRecord>(new OperationCanceledException(runToken));
            },
            process.Token);

        cancelledAtTheStart.ShouldBe(true);
    }

    // What CvImportReplayInputs.Read asks for and nothing more: no host, no key, no release.
    private static string? StatedEnvironment(string name) => name switch
    {
        "MIGRATE_APP_CONNECTION_STRING" => "Host=no-such-host.invalid;Database=none",
        "FieldEncryption__LocalMasterKeyBase64" => "not-a-key",
        "FieldEncryption__LocalMasterKeyId" => "not-a-key-id",
        CvImportReplayInputs.ReleaseCommitVariable => "0000000",
        _ => null,
    };

    private sealed class ClosedPipe : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override Task WriteLineAsync(string? value) => throw new IOException("Broken pipe");
    }
}
