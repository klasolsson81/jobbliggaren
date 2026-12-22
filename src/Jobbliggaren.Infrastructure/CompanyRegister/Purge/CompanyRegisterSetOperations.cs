namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

/// <summary>
/// The one way into the Purge from outside Infrastructure (ADR 0198, Amendment 2026-12-15 (2)): the
/// set modes of <c>Jobbliggaren.Migrate</c> call it, and nothing else does. What each operation does
/// and refuses is documented on the internal type it delegates to.
/// </summary>
public static class CompanyRegisterSetOperations
{
    /// <inheritdoc cref="CompanyRegisterSetExporter.ExportStampedAsync"/>
    public static Task<CompanyRegisterSetOutcome> ExportStampedAsync(
        string appConnectionString,
        DateTimeOffset stamp,
        int expectedCount,
        string path,
        CancellationToken cancellationToken) =>
        new CompanyRegisterSetExporter(appConnectionString)
            .ExportStampedAsync(stamp, expectedCount, path, cancellationToken);

    /// <inheritdoc cref="CompanyRegisterSetExporter.ExportBeginningWith1Async"/>
    public static Task<CompanyRegisterSetOutcome> ExportBeginningWith1Async(
        string appConnectionString,
        DateTimeOffset notSyncedAfter,
        int expectedCount,
        string path,
        CancellationToken cancellationToken) =>
        new CompanyRegisterSetExporter(appConnectionString)
            .ExportBeginningWith1Async(notSyncedAfter, expectedCount, path, cancellationToken);

    /// <inheritdoc cref="CompanyRegisterSetMeasurer.MeasureAsync"/>
    public static Task<CompanyRegisterSetOutcome> MeasureAsync(
        string appConnectionString,
        CompanyRegisterSetKind kind,
        string path,
        int size,
        DateTimeOffset? notSyncedAfter,
        CancellationToken cancellationToken) =>
        new CompanyRegisterSetMeasurer(appConnectionString)
            .MeasureAsync(kind, path, size, notSyncedAfter, cancellationToken);

    /// <inheritdoc cref="CompanyRegisterSetDeleter.DeleteAsync"/>
    public static Task<CompanyRegisterSetOutcome> DeleteAsync(
        string appConnectionString,
        CompanyRegisterSetKind kind,
        string path,
        int size,
        int expectedCount,
        DateTimeOffset notSyncedAfter,
        CancellationToken cancellationToken) =>
        new CompanyRegisterSetDeleter(appConnectionString)
            .DeleteAsync(kind, path, size, expectedCount, notSyncedAfter, cancellationToken);
}
