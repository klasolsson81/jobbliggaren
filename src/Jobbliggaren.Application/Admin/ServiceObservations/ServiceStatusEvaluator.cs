using System.Globalization;
using Jobbliggaren.Application.Admin.ServiceObservations.Queries.GetServiceObservation;

namespace Jobbliggaren.Application.Admin.ServiceObservations;

/// <summary>
/// Judges a snapshot against the API's clock at the instant it is read (#1982, ADR 0159). Pure: it reads nothing
/// and takes the clock as an argument, so every verdict is a function of the snapshot and of "now".
///
/// <para>
/// A row whose sample is older than the stale limit is Unknown, never an old verdict: a statement about "now" that
/// is no longer current is not shown with a stale mark, it is withdrawn. A sample or a heartbeat dated later than
/// the API's own clock by more than the future tolerance is Unknown too.
/// No state means that something works. The words are the page's, and they say what was seen and when.
/// </para>
/// </summary>
public static class ServiceStatusEvaluator
{
    public static ServiceObservationDto Evaluate(
        ServiceObservationSnapshot snapshot,
        DateTimeOffset readAt,
        ServiceObservationOptions options,
        CompanyRegisterObservationOptions registerOptions)
    {
        var staleAfter = TimeSpan.FromSeconds(options.StaleAfterSeconds);

        return new ServiceObservationDto(
            readAt,
            options.StaleAfterSeconds,
            (int)ServiceObservationLimits.WorkerAliveWithin.TotalSeconds,
            (int)ServiceObservationLimits.ImportOverdueAfter.TotalSeconds,
            (int)ServiceObservationLimits.CompanyRegisterOverdueAfter.TotalSeconds,
            Worker(snapshot, readAt, staleAfter),
            VolatileStore(snapshot, readAt, staleAfter),
            Import(snapshot, readAt, staleAfter),
            CompanyRegister(snapshot, readAt, staleAfter, registerOptions),
            CompanyRegisterKey(readAt, registerOptions));
    }

    private static WorkerServiceDto Worker(ServiceObservationSnapshot snapshot, DateTimeOffset readAt, TimeSpan staleAfter)
    {
        var sample = snapshot.Worker;
        if (!Judgeable(sample, readAt, staleAfter, out var sampledAt) || sample.Value is not { } observation)
        {
            return WorkerServiceDto.Unknown;
        }

        var alive = ServiceObservationLimits.WorkerAliveWithin;

        // "No server" is a statement about an absence, so it needs a sampler that had been reading the storage for as
        // long as the alive window when it looked: until then a release in progress reads the same.
        var watchedLongEnough = sampledAt - observation.WatchedSince >= alive;

        if (observation.NewestHeartbeat is not { } heartbeat)
        {
            // A record without a time says nothing.
            if (observation.HasRecords)
            {
                return WorkerServiceDto.Unknown;
            }

            return watchedLongEnough ? WorkerServiceDto.NoServer(sampledAt) : WorkerServiceDto.Unknown;
        }

        var age = readAt - heartbeat;
        if (age < -ServiceObservationLimits.FutureTolerance)
        {
            return WorkerServiceDto.Unknown;
        }

        if (age <= alive)
        {
            return WorkerServiceDto.Alive(sampledAt, heartbeat);
        }

        if (observation.HasRecords)
        {
            return WorkerServiceDto.Silent(sampledAt, heartbeat);
        }

        return watchedLongEnough ? WorkerServiceDto.NoServer(sampledAt) : WorkerServiceDto.Unknown;
    }

    private static VolatileStoreServiceDto VolatileStore(
        ServiceObservationSnapshot snapshot, DateTimeOffset readAt, TimeSpan staleAfter)
    {
        var sample = snapshot.VolatileStore;
        if (!Judgeable(sample, readAt, staleAfter, out var sampledAt))
        {
            return VolatileStoreServiceDto.Unknown;
        }

        return sample.Value
            ? VolatileStoreServiceDto.Reachable(sampledAt)
            : VolatileStoreServiceDto.Unreachable(sampledAt);
    }

    private static JobImportServiceDto Import(ServiceObservationSnapshot snapshot, DateTimeOffset readAt, TimeSpan staleAfter)
    {
        var sample = snapshot.Import;
        if (!Judgeable(sample, readAt, staleAfter, out var sampledAt) || sample.Value is not { } observation)
        {
            return JobImportServiceDto.Unknown;
        }

        if (observation.Latest is not { } run)
        {
            return JobImportServiceDto.NoneRecorded(sampledAt);
        }

        var age = readAt - run.CompletedAt;
        if (age < -ServiceObservationLimits.FutureTolerance)
        {
            return JobImportServiceDto.Unknown;
        }

        return age > ServiceObservationLimits.ImportOverdueAfter
            ? JobImportServiceDto.Overdue(sampledAt, run.CompletedAt, run.Errors)
            : JobImportServiceDto.Recorded(sampledAt, run.CompletedAt, run.Errors);
    }

    private static CompanyRegisterServiceDto CompanyRegister(
        ServiceObservationSnapshot snapshot,
        DateTimeOffset readAt,
        TimeSpan staleAfter,
        CompanyRegisterObservationOptions options)
    {
        if (options.SyncIsOn() is false)
        {
            return CompanyRegisterServiceDto.Off;
        }

        // A switch that is neither true nor false was never sampled either, so it falls out as Unknown here.
        var sample = snapshot.CompanyRegister;
        if (!Judgeable(sample, readAt, staleAfter, out var sampledAt) || sample.Value is not { } observation)
        {
            return CompanyRegisterServiceDto.Unknown;
        }

        if (observation.Latest is not { } run)
        {
            return CompanyRegisterServiceDto.NoneRecorded(sampledAt);
        }

        var age = readAt - run.CompletedAt;
        if (age < -ServiceObservationLimits.FutureTolerance)
        {
            return CompanyRegisterServiceDto.Unknown;
        }

        return age > ServiceObservationLimits.CompanyRegisterOverdueAfter
            ? CompanyRegisterServiceDto.Overdue(sampledAt, run.CompletedAt, run.Outcome)
            : CompanyRegisterServiceDto.Recorded(sampledAt, run.CompletedAt, run.Outcome);
    }

    // Judged apart from the run, so an audit log that cannot be read never hides an expiry.
    private static CompanyRegisterKeyDto CompanyRegisterKey(DateTimeOffset readAt, CompanyRegisterObservationOptions options)
    {
        if (options.SyncIsOn() is not true)
        {
            return CompanyRegisterKeyDto.NotWatched;
        }

        if (!DateOnly.TryParseExact(
                options.KeyExpiresAt, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiresAt))
        {
            return CompanyRegisterKeyDto.NotStated;
        }

        var daysLeft = expiresAt.DayNumber - DateOnly.FromDateTime(readAt.UtcDateTime).DayNumber;
        return daysLeft switch
        {
            <= 0 => CompanyRegisterKeyDto.Expired(expiresAt),
            <= ServiceObservationLimits.CompanyRegisterKeyNoticeDays => CompanyRegisterKeyDto.ExpiresSoon(expiresAt),
            _ => CompanyRegisterKeyDto.Valid(expiresAt),
        };
    }

    private static bool Judgeable<T>(
        SourceSample<T> sample, DateTimeOffset readAt, TimeSpan staleAfter, out DateTimeOffset sampledAt)
    {
        sampledAt = default;
        if (!sample.HasValue || sample.SampledAt is not { } at)
        {
            return false;
        }

        var age = readAt - at;
        if (age > staleAfter || age < -ServiceObservationLimits.FutureTolerance)
        {
            return false;
        }

        sampledAt = at;
        return true;
    }
}
