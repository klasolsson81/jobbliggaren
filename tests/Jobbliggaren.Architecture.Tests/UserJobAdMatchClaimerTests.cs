using Jobbliggaren.Application.Matching.Jobs.BackgroundMatching;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Worker.Hosting;
using Microsoft.EntityFrameworkCore;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// ADR 0161 D8 — who may claim a match for a mail. Strong and Good rows have one claimer, the periodic report under
/// <c>PeriodicReportWorker</c>'s lock (ADR 0211). Top rows have two under different locks, the report and the Toppmatch
/// dispatcher under <c>BackgroundMatchingWorker</c>'s, and are mailed once because the row's status is its concurrency
/// token (#1665): a claim updates the row only while it still has the status it was read with. <c>followed_company_ad_hits</c>
/// and <c>company_watch_criterion_ad_hits</c> have no token, and the report is their only claimer.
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
        claimers.ShouldContain($"{MatchRows}.Claim",
            "the sweep must see the claimer it guards");
        claimers.ShouldBe(
            [
                $"{MatchRows}.Claim",
                $"{typeof(TopMatchMailDispatcher).FullName}.SendToRecipientAsync",
            ],
            ignoreOrder: true,
            "a new claimer must leave the rows the other two mail, and be a claimer the status token can refuse "
            + "(ADR 0161 D8). Claimers found: " + string.Join(", ", claimers));
    }

    // Without it two claims of one Top row would both succeed, and the ad would be mailed twice.
    [Fact]
    public void TheStatusOfAMatch_IsItsConcurrencyToken()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only").Options);

        db.Model.FindEntityType(typeof(UserJobAdMatch)).ShouldNotBeNull()
            .GetProperties().Where(property => property.IsConcurrencyToken).Select(property => property.Name)
            .ShouldBe([nameof(UserJobAdMatch.NotificationStatus)]);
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
        const string Sections = "Jobbliggaren.Application.PeriodicReport.PeriodicReportJob/Sections.Claim";
        ReferencesTo(typeof(FollowedCompanyAdHit), nameof(FollowedCompanyAdHit.MarkQueued))
            .ShouldBe([$"{FollowedRows}.MarkQueued"]);
        ReferencesTo(typeof(CompanyWatchCriterionAdHit), nameof(CompanyWatchCriterionAdHit.MarkQueued))
            .ShouldBe([$"{CriterionRows}.MarkQueued"]);
        ReferencesTo(typeof(UserJobAdMatch), nameof(UserJobAdMatch.MarkListedInReport)).ShouldBe([$"{MatchRows}.Claim"],
            "a match the Toppmatch mail sent is claimed for the report's list with the report's other rows (#1665)");
        ReferencesTo(MatchRows, "Claim").ShouldBe([Sections]);
        ReferencesTo(FollowedRows, "MarkQueued").ShouldBe([Sections]);
        ReferencesTo(CriterionRows, "MarkQueued").ShouldBe([Sections]);
        ReferencesTo(typeof(PeriodicReportJob), nameof(PeriodicReportJob.RunAsync))
            .ShouldBe([$"{typeof(PeriodicReportWorker).FullName}.RunAsync"],
                "the hit tables have no concurrency token, so the report runs only under its worker's lock (ADR 0211)");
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
