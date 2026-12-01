using System.Security.Cryptography;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Infrastructure.Resumes.Replay;

/// <summary>
/// One owner's replay, inside that owner's scope (#2365, ADR 0197). It is the only place in the replay
/// where a stored original exists in plaintext, and nothing but a class or a yes/no leaves it.
///
/// <para>The opener it uses is the owner-bound one the downloads use, unchanged: it opens only under
/// the key of the owner this scope is bound to. A scope is bound once and serves one owner.</para>
///
/// <para>What is zeroed is this type's own buffer of the decrypted bytes. The extractor's copies of
/// those bytes and the extracted text are managed memory, cannot be zeroed, and live until collected or
/// the process ends.</para>
/// </summary>
internal sealed class CvImportOwnerSession(
    AppDbContext db,
    ICurrentDataOwner currentOwner,
    ExistingDataKeyWarmer warmer,
    IBinaryFieldOpener opener,
    CvImportAnalysis analysis)
{
    private readonly TimeSpan _perFileLimit = CvImportReplayPolicy.PerFileLimit;
    private JobSeekerId? _owner;

    /// <summary>A shorter limit, so a test can reach the timed-out path without waiting a minute.</summary>
    internal CvImportOwnerSession(
        AppDbContext db,
        ICurrentDataOwner currentOwner,
        ExistingDataKeyWarmer warmer,
        IBinaryFieldOpener opener,
        CvImportAnalysis analysis,
        TimeSpan perFileLimit)
        : this(db, currentOwner, warmer, opener, analysis) => _perFileLimit = perFileLimit;

    /// <summary>False when the owner has no key row. Throws <see cref="CryptographicException"/> when
    /// the key exists and does not open.</summary>
    internal async Task<bool> BindAsync(JobSeekerId owner, CancellationToken cancellationToken)
    {
        if (_owner is not null)
            throw new InvalidOperationException("An owner session serves one owner.");

        _owner = owner;
        currentOwner.SetOwner(owner);
        return await warmer.TryWarmAsync(owner, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<CvImportReplayFileOutcome> ReplayFileAsync(
        CvImportReplayWorkItem item, CancellationToken cancellationToken)
    {
        if (_owner is not { } owner || item.OwnerId != owner)
            throw new InvalidOperationException("The file does not belong to the owner this session serves.");

        var sealedContent = await ReadSealedContentAsync(item, cancellationToken).ConfigureAwait(false);
        if (sealedContent is null)
            return CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedOpen);

        byte[] plaintext;
        try
        {
            plaintext = opener.Open(sealedContent);
        }
        catch (CryptographicException)
        {
            return CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedOpen);
        }

        CvImportAnalysisResult result;
        try
        {
            // The stored content type is the canonical one the import derived, so a file whose bytes no
            // longer resolve to it is a state the import cannot have written. It is counted, not trusted.
            if (!CvFileSignature.TryResolve(item.ContentType, plaintext, out var kind))
                return CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedAnalysis);

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(_perFileLimit);
            try
            {
                result = await analysis.AnalyzeAsync(plaintext, kind, limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                return CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.TimedOut);
            }
            // A file the chain cannot read is counted under its stage. The exception may quote the
            // file, so nothing of it is read, kept or rethrown. A cancelled run is not a file's failure.
            catch (Exception ex) when (ex is not OutOfMemoryException
                && !(ex is OperationCanceledException && cancellationToken.IsCancellationRequested))
            {
                return CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedAnalysis);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        // Outside the handler above: a fault in the instrument's own classification stops the run and
        // is not counted as a file the import could not read.
        return CvImportReplayClassifier.Classify(result);
    }

    private async Task<byte[]?> ReadSealedContentAsync(CvImportReplayWorkItem item, CancellationToken cancellationToken)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = CvImportReplaySql.SealedContent;
        command.AddParameter(CvImportReplaySql.CutoffParameter, CvImportReplayPolicy.Cutoff.ToUniversalTime());
        command.AddParameter(CvImportReplaySql.DiscardedParameter, ParsedResumeStatus.Discarded.Name);
        command.AddParameter(CvImportReplaySql.FileIdParameter, item.FileId.Value);
        command.AddParameter(CvImportReplaySql.OwnerIdParameter, item.OwnerId.Value);

        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as byte[];
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }
}
