using System.Runtime.CompilerServices;
using Jobbliggaren.Application.CompanyRegister.Abstractions;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>
/// The source registered when <c>ScbRegister:Enabled</c> is false (ADR 0091). It yields nothing and
/// never reads the key, so <c>AddScbCompanyRegister</c> can register the refresher's dependency
/// graph unconditionally while the real client is wired only when the population is deliberately
/// enabled. The orchestrator also returns early on <c>!Enabled</c>, so this is a construction-time
/// placeholder more than a runtime path.
/// </summary>
internal sealed class NullScbCompanyRegisterSource : IScbCompanyRegisterSource
{
    public async IAsyncEnumerable<IReadOnlyList<ScbCompanyRecord>> StreamLegalEntitiesAsync(
        ScbSyncOutcome outcome, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        // A clean, empty run (NOT truncated): 0 rows fetched → the orchestrator's absolute floor skips
        // the deregister sweep anyway, so no company is ever wrongly flagged.
        await Task.CompletedTask.ConfigureAwait(false);
        yield break;
    }
}
