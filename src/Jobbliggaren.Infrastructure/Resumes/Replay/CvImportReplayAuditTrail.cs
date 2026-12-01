using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Infrastructure.Auditing;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jobbliggaren.Infrastructure.Resumes.Replay;

/// <summary>
/// Writes the two audit rows of a replay run (#2365, ADR 0197). Each write builds its own context on a
/// connection that may write and disposes it before it returns, so that connection exists only before
/// the first owner's scope and after the last one, and no owner's scope can resolve it: it is not a
/// service of the replay's container.
///
/// <para>The context has no field-encryption interceptor. That is correct only while
/// <c>audit_log</c> has no encrypted field (CvImportReplayBoundaryTests).</para>
/// </summary>
internal sealed class CvImportReplayAuditTrail(string auditConnectionString) : ICvImportReplayAuditTrail
{
    public Task RecordStartedAsync(CvImportReplayStarted started, CancellationToken cancellationToken) =>
        RecordAsync(started, cancellationToken);

    public Task RecordCompletedAsync(CvImportReplayCompleted completed, CancellationToken cancellationToken) =>
        RecordAsync(completed, cancellationToken);

    private async Task RecordAsync(SystemAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(auditConnectionString)
            .UseSnakeCaseNamingConvention()
            .UseLoggerFactory(NullLoggerFactory.Instance)
            .Options;

        await using var db = new AppDbContext(options);
        var auditor = new SystemEventAuditor(
            db, new RunCorrelation(auditEvent.AggregateId), NullLogger<SystemEventAuditor>.Instance);

        await auditor.RecordAsync(auditEvent, cancellationToken).ConfigureAwait(false);
    }

    // A run's two rows share the run id as their correlation id.
    private sealed class RunCorrelation(Guid runId) : ICorrelationIdProvider
    {
        public Guid Current { get; } = runId;
    }
}
