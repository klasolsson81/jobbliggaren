using System.Security.Cryptography;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.JobSeekers;
using Microsoft.Extensions.DependencyInjection;

namespace Jobbliggaren.Infrastructure.Resumes.Replay;

/// <summary>
/// Opens one scope per owner and closes it before it returns, so two owners' keys are never in one
/// scope and the scope's cache has zeroed a key before the next owner is touched. It resolves the
/// session and nothing else.
/// </summary>
internal sealed class CvImportOwnerReplayer(IServiceScopeFactory scopes) : ICvImportReplayOwnerReplayer
{
    public async Task<CvImportReplayOwnerResult> ReplayOwnerAsync(
        JobSeekerId owner, IReadOnlyList<CvImportReplayWorkItem> items, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<CvImportOwnerSession>();

        bool keyFound;
        try
        {
            keyFound = await session.BindAsync(owner, cancellationToken).ConfigureAwait(false);
        }
        // The owner has a key and it did not open (another master key, a rotation under way, an
        // unsupported key version). None of the owner's files is opened, and they are counted as not
        // opened, never as an owner without a key.
        catch (CryptographicException)
        {
            return new CvImportReplayOwnerResult(
                true,
                [.. items.Select(_ => CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedOpen))]);
        }

        if (!keyFound)
            return new CvImportReplayOwnerResult(false, []);

        var outcomes = new List<CvImportReplayFileOutcome>(items.Count);
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            outcomes.Add(await session.ReplayFileAsync(item, cancellationToken).ConfigureAwait(false));
        }

        return new CvImportReplayOwnerResult(true, outcomes);
    }
}
