using System.Data;
using System.Data.Common;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Resumes.Files;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jobbliggaren.Infrastructure.Resumes.Replay;

/// <summary>
/// Reads the cohort in a scope of its own, closed before the first owner's scope is opened. Raw SQL
/// over jsonb, so it lives behind the Application port (AGENTS.md §2.1). No aggregate is materialised.
///
/// <para>The stored skill and occupation proposals are judged inside the statement against the
/// never-proposed ids, which this reader binds. One yes/no of each comes back per file: the raw emptiness
/// of a stored list is not read beside it, because the two together would say of one file that it held
/// never-proposed ones only.</para>
/// </summary>
internal sealed class CvImportReplayCohort(IServiceScopeFactory scopes) : ICvImportReplayCohort
{
    private readonly string[] _neverProposedSkills = NeverProposedSkillConceptsLoader.LoadConceptIds();
    private readonly string[] _neverProposedOccupations = [.. ProposableOccupations.NeverProposedGroups];

    public async Task<CvImportReplayCohortSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = CvImportReplaySql.Cohort;
        command.AddParameter(CvImportReplaySql.CutoffParameter, CvImportReplayPolicy.Cutoff.ToUniversalTime());
        command.AddParameter(CvImportReplaySql.DiscardedParameter, ParsedResumeStatus.Discarded.Name);
        command.AddParameter(CvImportReplaySql.NeverProposedSkillsParameter, _neverProposedSkills);
        command.AddParameter(CvImportReplaySql.NeverProposedOccupationsParameter, _neverProposedOccupations);

        int cohort = 0, pnrFlagged = 0, discardedParse = 0, ownerMissing = 0, ownerDeleting = 0;
        var items = new List<CvImportReplayWorkItem>();

        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var reader = await command
                .ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken)
                .ConfigureAwait(false);

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                cohort++;
                switch (reader.GetInt32(0))
                {
                    case CvImportReplaySql.ExcludedPnrFlagged: pnrFlagged++; break;
                    case CvImportReplaySql.ExcludedDiscardedParse: discardedParse++; break;
                    case CvImportReplaySql.ExcludedOwnerMissing: ownerMissing++; break;
                    case CvImportReplaySql.ExcludedOwnerDeleting: ownerDeleting++; break;
                    case CvImportReplaySql.Eligible:
                        items.Add(new CvImportReplayWorkItem(
                            new ResumeFileId(reader.GetGuid(1)),
                            new JobSeekerId(reader.GetGuid(2)),
                            reader.GetString(3),
                            hasParseRow: reader.GetBoolean(4),
                            storedSkillsOffered: reader.GetBoolean(5),
                            storedOccupationsOffered: reader.GetBoolean(6)));
                        break;
                    default:
                        throw new InvalidOperationException("The cohort read returned an exclusion it does not know.");
                }
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }

        return new CvImportReplayCohortSnapshot(
            new CvImportReplayCohortAccounting(
                cohort, pnrFlagged, discardedParse, ownerMissing, ownerDeleting, items.Count),
            items);
    }
}

internal static class CvImportReplayCommandExtensions
{
    internal static void AddParameter(this DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
