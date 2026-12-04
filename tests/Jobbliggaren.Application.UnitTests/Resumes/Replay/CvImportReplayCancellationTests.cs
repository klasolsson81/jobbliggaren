using Jobbliggaren.Application.Resumes.Replay;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

/// <summary>
/// The replay's cancellation (#2382). A callback of the work must run in a task and never on the thread
/// that asked for the cancellation, so each test asks from a thread that is no task: one of its own, in
/// the place of a signal or exit handler, or the timer's.
///
/// <para>DECLARED UNREACHABLE (AGENTS.md §5 Tests): no callback the replay's chain registers on these
/// tokens is known to throw. The tests assert only that one that did would be run in a task and that
/// what it threw would be discarded.</para>
/// </summary>
public class CvImportReplayCancellationTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task CancelQuietlyAsync_ACallbackThatThrows_CancelsTheSourceAndThrowsNothing()
    {
        using var source = new CancellationTokenSource();
        using var registration = source.Token.Register(
            () => throw new InvalidOperationException("A cancellation callback threw."));

        await Should.NotThrowAsync(() => CvImportReplayCancellation.CancelQuietlyAsync(source));

        source.IsCancellationRequested.ShouldBeTrue();
    }

    // The actor is the run's end: it disposes its source, and a signal that arrives afterwards finds it so.
    [Fact]
    public async Task CancelQuietlyAsync_ASourceAlreadyDisposed_ThrowsNothing()
    {
        var source = new CancellationTokenSource();
        source.Dispose();

        await Should.NotThrowAsync(() => CvImportReplayCancellation.CancelQuietlyAsync(source));
    }

    [Fact]
    public async Task CancelQuietlyOn_TheTriggerCancelledOnAThreadOfItsOwn_CancelsTheTargetAtOnce_AndRunsItsCallbacksInATask()
    {
        using var trigger = new CancellationTokenSource();
        using var target = new CancellationTokenSource();
        using var onTrigger = CvImportReplayCancellation.CancelQuietlyOn(target, trigger.Token);
        var callback = new ThrowingCallback();
        using var registration = callback.RegisterOn(target.Token);

        var asked = CancelOnAThreadOfItsOwn(trigger, target);

        asked.Thrown.ShouldBeNull();
        asked.TargetWasCancelledWhenCancelReturned.ShouldBeTrue();
        (await callback.RanInATaskAsync(Patience)).ShouldBeTrue();
    }

    // A signal that arrived before the registration: the trigger is cancelled when it is registered on.
    [Fact]
    public void CancelQuietlyOn_ATriggerAlreadyCancelled_CancelsTheTargetAtOnce()
    {
        using var trigger = new CancellationTokenSource();
        using var target = new CancellationTokenSource();
        trigger.Cancel();

        using var onTrigger = CvImportReplayCancellation.CancelQuietlyOn(target, trigger.Token);

        target.IsCancellationRequested.ShouldBeTrue();
    }

    // The actor is the clock.
    [Fact]
    public async Task TimeLimit_TheTimeIsUp_CancelsTheToken_AndRunsItsCallbacksInATask()
    {
        using var limit = new CvImportReplayTimeLimit(TimeSpan.FromMilliseconds(200));
        var callback = new ThrowingCallback();
        using var registration = callback.RegisterOn(limit.Token);

        (await callback.RanInATaskAsync(Patience)).ShouldBeTrue();
        limit.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public async Task TimeLimit_TheOuterTokenCancelledOnAThreadOfItsOwn_CancelsTheToken_AndRunsItsCallbacksInATask()
    {
        using var outer = new CancellationTokenSource();
        using var limit = new CvImportReplayTimeLimit(TimeSpan.FromMinutes(5), outer.Token);
        var callback = new ThrowingCallback();
        using var registration = callback.RegisterOn(limit.Token);

        var asked = CancelOnAThreadOfItsOwn(outer);

        asked.Thrown.ShouldBeNull();
        (await callback.RanInATaskAsync(Patience)).ShouldBeTrue();
        limit.IsCancellationRequested.ShouldBeTrue();
    }

    // Cancel() runs the callbacks on the calling thread and throws what they threw, so the thread catches
    // it and the test reads it: a failure is then a failed assertion and not a dead test host.
    private static (Exception? Thrown, bool TargetWasCancelledWhenCancelReturned) CancelOnAThreadOfItsOwn(
        CancellationTokenSource trigger, CancellationTokenSource? target = null)
    {
        Exception? thrown = null;
        var targetWasCancelled = false;
        var thread = new Thread(() =>
        {
            try
            {
                trigger.Cancel();
                targetWasCancelled = target?.IsCancellationRequested ?? false;
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        });
        thread.Start();
        thread.Join();
        return (thrown, targetWasCancelled);
    }

    // Throws only where it runs in a task. On a timer's thread nothing would catch it and the test host
    // would die, so there it records where it ran and the test fails on that.
    private sealed class ThrowingCallback
    {
        private readonly TaskCompletionSource<bool> _ranInATask =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal CancellationTokenRegistration RegisterOn(CancellationToken token) => token.Register(() =>
        {
            var inATask = Task.CurrentId is not null;
            _ranInATask.TrySetResult(inATask);
            if (inATask)
                throw new InvalidOperationException("A cancellation callback threw.");
        });

        internal Task<bool> RanInATaskAsync(TimeSpan patience) =>
            _ranInATask.Task.WaitAsync(patience, CancellationToken.None);
    }
}
