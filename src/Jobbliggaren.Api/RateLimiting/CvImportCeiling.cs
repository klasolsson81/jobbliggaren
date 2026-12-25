using System.Threading.RateLimiting;

namespace Jobbliggaren.Api.RateLimiting;

/// <summary>
/// #2554: what the whole server takes on of CV imports at once, all users together. The bounds from #2538 are per
/// file and per user. An import holds its file in memory from the first byte to the answer, in the container it
/// shares with the reader process, so the number in flight is what bounds the memory.
/// <para>
/// Three limits in turn, all of them before the body is read: the imports present at all, the user's own line
/// (<see cref="HeavyCvWorkMetadata.Import"/>), and the places. A user's second import waits in the user's own
/// line, so it takes no place in the server's.
/// </para>
/// </summary>
internal static class CvImportCeiling
{
    /// <summary>The web app maps this code to its own copy (<c>api/cv/import/route.ts</c>).</summary>
    internal const string ServerBusyCode = "Resume.ServerBusy";

    private static readonly MetadataName<bool> ServerBusy = new("SERVER_BUSY");

    internal static PartitionedRateLimiter<HttpContext> Around(
        PartitionedRateLimiter<HttpContext> perUser, RateLimitingOptions.CvImportCeilingOptions options) =>
        PartitionedRateLimiter.CreateChained(
            ForImports("present", () => new BriefWaitLimiter(options.Present, waiting: 0, TimeSpan.Zero)),
            perUser,
            ForImports("places", () => new BriefWaitLimiter(
                options.AtOnce, options.Present, TimeSpan.FromMilliseconds(options.WaitMilliseconds))));

    internal static bool Refused(RateLimitLease lease) => lease.TryGetMetadata(ServerBusy, out _);

    internal static IResult Refusal() => Results.Problem(
        detail: "Servern är upptagen just nu. Det beror inte på din fil. Försök igen om en liten stund.",
        title: ServerBusyCode,
        statusCode: StatusCodes.Status503ServiceUnavailable);

    private static PartitionedRateLimiter<HttpContext> ForImports(string partition, Func<RateLimiter> limiter) =>
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
            context.GetEndpoint()?.Metadata.GetMetadata<HeavyCvWorkMetadata>() == HeavyCvWorkMetadata.Import
                ? RateLimitPartition.Get(partition, _ => limiter())
                : RateLimitPartition.GetNoLimiter("other-endpoints"));

    /// <summary>A <see cref="ConcurrencyLimiter"/> whose line is left when the wait has passed.</summary>
    internal sealed class BriefWaitLimiter(int atOnce, int waiting, TimeSpan wait) : RateLimiter
    {
        private readonly ConcurrencyLimiter _places = new(new ConcurrencyLimiterOptions
        {
            PermitLimit = atOnce,
            QueueLimit = waiting,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        });

        public override TimeSpan? IdleDuration => _places.IdleDuration;

        public override RateLimiterStatistics? GetStatistics() => _places.GetStatistics();

        protected override RateLimitLease AttemptAcquireCore(int permitCount) => OrBusy(_places.AttemptAcquire(permitCount));

        protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
        {
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var place = _places.AcquireAsync(permitCount, patience.Token);
            if (!place.IsCompleted)
                patience.CancelAfter(wait);

            try
            {
                return OrBusy(await place);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new BusyLease();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _places.Dispose();

            base.Dispose(disposing);
        }

        private static RateLimitLease OrBusy(RateLimitLease lease)
        {
            if (lease.IsAcquired)
                return lease;

            lease.Dispose();
            return new BusyLease();
        }
    }

    private sealed class BusyLease : RateLimitLease
    {
        public override bool IsAcquired => false;

        public override IEnumerable<string> MetadataNames => [ServerBusy.Name];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            metadata = metadataName == ServerBusy.Name ? true : null;
            return metadata is not null;
        }
    }
}
