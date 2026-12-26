using Jobbliggaren.Application.Matching.Jobs.BackgroundMatching;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Worker.Hosting;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// ADR 0161 D8 — <c>user_job_ad_matches</c> has no concurrency token, so a claim is an unconditional
/// update, and a row is mailed once only because exactly one method claims each grade's rows: the
/// Toppmatch dispatcher under <c>BackgroundMatchingWorker</c>'s lock, and the periodic report for Strong and Good rows under
/// <c>PeriodicReportWorker</c>'s (ADR 0211). <c>followed_company_ad_hits</c> and
/// <c>company_watch_criterion_ad_hits</c> have no token either, and the report is their only claimer.
/// An IL sweep of every production assembly for calls to <see cref="UserJobAdMatch.MarkQueued"/>,
/// with async state machines and lambdas mapped back to the method that declared them.
/// </summary>
public sealed class UserJobAdMatchClaimerTests
{
    // Internal to Application, so they are named as text; a rename empties the sweep and fails the test.
    private const string MatchRows = "Jobbliggaren.Application.PeriodicReport.MatchReportRows";
    private const string FollowedRows = "Jobbliggaren.Application.PeriodicReport.FollowedCompanyReportRows";
    private const string CriterionRows = "Jobbliggaren.Application.PeriodicReport.CriterionReportRows";

    [Fact]
    public void MarkQueued_IsCalledOnlyByTheToppmatchDispatcherAndTheReportsMatchSection()
    {
        var claimers = ReferencesTo(typeof(UserJobAdMatch), nameof(UserJobAdMatch.MarkQueued));

        claimers.ShouldContain($"{typeof(TopMatchMailDispatcher).FullName}.SendToRecipientAsync",
            "the sweep must see the claimer it guards");
        claimers.ShouldContain($"{MatchRows}.MarkQueued",
            "the sweep must see the claimer it guards");
        claimers.ShouldBe(
            [
                $"{MatchRows}.MarkQueued",
                $"{typeof(TopMatchMailDispatcher).FullName}.SendToRecipientAsync",
            ],
            ignoreOrder: true,
            "a second claimer of Top rows must share BackgroundMatchingWorker's lock or claim with a "
            + "conditional update (ADR 0161 D8). Claimers found: " + string.Join(", ", claimers));
    }

    [Fact]
    public void TheToppmatchDispatcher_IsReachedOnlyThroughTheLockedWorkerRun()
    {
        var dispatchCallers = ReferencesTo(typeof(TopMatchMailDispatcher), nameof(TopMatchMailDispatcher.DispatchAsync));
        var runCallers = ReferencesTo(typeof(BackgroundMatchingJob), nameof(BackgroundMatchingJob.RunAsync));

        dispatchCallers.ShouldBe([$"{typeof(BackgroundMatchingJob).FullName}.RunAsync"],
            "the dispatcher claims Top rows and runs only under BackgroundMatchingWorker's lock (ADR 0161 D8). "
            + "Callers found: " + string.Join(", ", dispatchCallers));
        runCallers.ShouldBe([$"{typeof(BackgroundMatchingWorker).FullName}.RunAsync"],
            "the job runs the dispatcher and runs only under BackgroundMatchingWorker's lock (ADR 0161 D8). "
            + "Callers found: " + string.Join(", ", runCallers));
    }

    [Fact]
    public void TheReportsRows_AreClaimedOnlyThroughTheLockedWorkerRun()
    {
        const string Sections = "Jobbliggaren.Application.PeriodicReport.PeriodicReportJob/Sections.MarkQueued";
        ReferencesTo(typeof(FollowedCompanyAdHit), nameof(FollowedCompanyAdHit.MarkQueued))
            .ShouldBe([$"{FollowedRows}.MarkQueued"]);
        ReferencesTo(typeof(CompanyWatchCriterionAdHit), nameof(CompanyWatchCriterionAdHit.MarkQueued))
            .ShouldBe([$"{CriterionRows}.MarkQueued"]);
        ReferencesTo(MatchRows, "MarkQueued").ShouldBe([Sections]);
        ReferencesTo(FollowedRows, "MarkQueued").ShouldBe([Sections]);
        ReferencesTo(CriterionRows, "MarkQueued").ShouldBe([Sections]);
        ReferencesTo(typeof(PeriodicReportJob), nameof(PeriodicReportJob.RunAsync))
            .ShouldBe([$"{typeof(PeriodicReportWorker).FullName}.RunAsync"],
                "the report claims without a concurrency token, so it runs only under its worker's lock (ADR 0211)");
    }

    internal static List<string> ReferencesTo(Type declaringType, string methodName) =>
        ReferencesTo(declaringType.FullName!, methodName);

    private static List<string> ReferencesTo(string declaringTypeName, string methodName)
    {
        var referrers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var production in ProductionAssemblies.All)
        {
            using var assembly = production.ReadDefinition();
            foreach (var method in assembly.Modules.SelectMany(module => module.GetTypes()).SelectMany(type => type.Methods))
            {
                if (method.HasBody && method.Body.Instructions.Any(instruction =>
                        (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt
                         || instruction.OpCode == OpCodes.Ldftn || instruction.OpCode == OpCodes.Ldvirtftn
                         || instruction.OpCode == OpCodes.Ldtoken)
                        && instruction.Operand is MethodReference callee
                        && string.Equals(callee.Name, methodName, StringComparison.Ordinal)
                        && string.Equals(callee.DeclaringType.FullName, declaringTypeName, StringComparison.Ordinal)))
                    referrers.Add(JobAdLifecycleReadRegistryTests.LogicalOwnerKey(method));
            }
        }

        return [.. referrers];
    }
}
