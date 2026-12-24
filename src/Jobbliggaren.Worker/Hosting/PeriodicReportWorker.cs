using Hangfire;
using Jobbliggaren.Application.PeriodicReport;

namespace Jobbliggaren.Worker.Hosting;

/// <summary>
/// The Hangfire wrapper of <see cref="PeriodicReportJob"/> (#1665, ADR 0211). One lock for every run, because the job
/// must be the only claimer of its rows. No Hangfire retry: the committed rows are the queue and the next minute's run
/// takes what is left. The lock wait stays under the one-minute schedule.
/// </summary>
public sealed class PeriodicReportWorker(PeriodicReportJob job)
{
    /// <summary>Every minute from 00:00 to 01:59, registered in Swedish time.</summary>
    public const string Cron = "* 0-1 * * *";

    [DisableConcurrentExecution("periodic-report", 30)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunAsync(CancellationToken cancellationToken) => job.RunAsync(cancellationToken);
}
