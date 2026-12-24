using Hangfire;
using Jobbliggaren.Application.Matching.Jobs.EndedAdMatchRetention;

namespace Jobbliggaren.Worker.Hosting;

/// <summary>#2138 (ADR 0208) — the nightly deletion of stored matches whose ad has ended.</summary>
public sealed class EndedAdMatchRetentionWorker(EndedAdMatchRetentionJob job)
{
    [DisableConcurrentExecution(timeoutInSeconds: 1800)]
    public Task RunAsync(CancellationToken cancellationToken) => job.RunAsync(cancellationToken);
}
