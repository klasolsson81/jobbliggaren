using System.Security.Cryptography;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Infrastructure.Security;

/// <summary>
/// Unwraps an owner's EXISTING data key into the scope's cache, and never creates one (#2365, ADR 0197).
/// The counts-only replay of the CV import warms its owner scope through this type, so that reading a
/// stored original can never mint a key for an owner who has none. <c>IUserDataKeyStore</c>, whose only
/// read also creates, is not registered in the replay's container at all.
/// </summary>
internal sealed class ExistingDataKeyWarmer(
    AppDbContext db,
    IDataKeyProvider dataKeyProvider,
    ScopedUserDataKeyCache cache)
{
    /// <summary>
    /// False when the owner has no key row; nothing is cached. True when the key is in the scope's
    /// cache. A key that exists and does not unwrap, or is of an unsupported version, throws: that is a
    /// different fact from "no key" and must not be counted as one.
    /// </summary>
    internal async Task<bool> TryWarmAsync(JobSeekerId owner, CancellationToken cancellationToken)
    {
        var existing = await db.Set<UserDataKey>()
            .AsNoTracking()
            .Where(k => k.JobSeekerId == owner)
            .OrderByDescending(k => k.DekVersion)
            .Select(k => new { k.DekVersion, k.WrappedDek })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
            return false;

        UserDataKeyStore.EnsureSupportedVersion(existing.DekVersion);

        // The cache keeps its own buffer and zeroes it when the scope ends. What it hands back is a
        // clone nobody uses here.
        var clone = await cache
            .GetOrUnwrapAsync(
                owner,
                () => dataKeyProvider.UnwrapDataKeyAsync(owner, existing.WrappedDek, cancellationToken),
                cancellationToken)
            .ConfigureAwait(false);
        CryptographicOperations.ZeroMemory(clone);

        return true;
    }
}
