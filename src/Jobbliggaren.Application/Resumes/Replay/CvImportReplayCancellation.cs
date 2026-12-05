namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>
/// How the replay cancels a token its work runs under (#2382, ADR 0197 D7): the cancellation is started
/// as a task, so the callbacks registered on the token run in that task and not on the thread that asked
/// for the cancellation. That thread may be a signal handler's, an exit handler's or a timer's, where an
/// exception a callback throws is caught by nothing and is printed by the runtime.
/// </summary>
public static class CvImportReplayCancellation
{
    /// <summary>Starts the source's cancellation as a task. What a callback throws is discarded unread.</summary>
    public static async Task CancelQuietlyAsync(CancellationTokenSource source)
    {
        try
        {
            await source.CancelAsync().ConfigureAwait(false);
        }
        // The source was disposed before the cancellation reached it, or a callback on its token threw.
        catch (Exception ex) when (ex is ObjectDisposedException or AggregateException)
        {
        }
    }

    /// <summary>When the trigger is cancelled, starts the target's cancellation as a task.</summary>
    public static CancellationTokenRegistration CancelQuietlyOn(CancellationTokenSource target, CancellationToken trigger) =>
        trigger.UnsafeRegister(static state => _ = CancelQuietlyAsync((CancellationTokenSource)state!), target);
}
