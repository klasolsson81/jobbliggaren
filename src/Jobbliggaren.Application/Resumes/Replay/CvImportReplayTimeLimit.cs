namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>
/// A time limit on one piece of the replay's work (#2382): a token that is cancelled when the time is up
/// or when the outer token is. The timer cancels a source of its own, and both cancellations reach the
/// work's token through <see cref="CvImportReplayCancellation"/>, so the timer's thread runs none of the
/// work's callbacks.
/// </summary>
public sealed class CvImportReplayTimeLimit : IDisposable
{
    private readonly CancellationTokenSource _limit = new();
    private readonly CancellationTokenSource _timer;
    private readonly CancellationTokenRegistration _onOuter;
    private readonly CancellationTokenRegistration _onTimer;

    public CvImportReplayTimeLimit(TimeSpan after, CancellationToken outer = default)
    {
        _onOuter = CvImportReplayCancellation.CancelQuietlyOn(_limit, outer);
        _timer = new CancellationTokenSource(after);
        _onTimer = CvImportReplayCancellation.CancelQuietlyOn(_limit, _timer.Token);
    }

    /// <summary>The token the work runs under.</summary>
    public CancellationToken Token => _limit.Token;

    /// <summary>True once the time is up or the outer token is cancelled.</summary>
    public bool IsCancellationRequested => _limit.IsCancellationRequested;

    public void Dispose()
    {
        _onTimer.Dispose();
        _onOuter.Dispose();
        _timer.Dispose();
        _limit.Dispose();
    }
}
