using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2297 (ADR 0190 D1 item 3) — a public list shares <c>/jobb</c>'s filter composition, and these hold the only door
/// between them. <c>PublicJobAdFilter</c> carries the six public axes, and its <c>ToJuniorItCriteria</c> is the one way
/// from it to the shared <c>JobAdFilterCriteria</c>, with no free text, employer or occupation name. A public read that
/// built the criteria itself, copied them with a <c>with</c>, or reached the signed-in search port would pass every
/// other test while handing a public visitor what only <c>/jobb</c> may take.
/// </summary>
public class PublicJobAdFilterGuardTests
{
    private const string Criteria = "Jobbliggaren.Application.JobAds.Abstractions.JobAdFilterCriteria";
    private const string PublicFilter = "Jobbliggaren.Application.JobAds.Publication.PublicJobAdFilter";
    private const string Composition = "Jobbliggaren.Infrastructure.JobAds.JobAdSearchComposition";
    private const string JuniorPort = "Jobbliggaren.Infrastructure.JobAds.JuniorItJobAdQuery";

    /// <summary>Each type that builds the shared criteria from its own values: the signed-in reads, and the public filter.</summary>
    private static readonly string[] CriteriaBuilders =
    [
        "Jobbliggaren.Application.JobAds.Queries.GetFacetCounts.GetFacetCountsQueryHandler",
        "Jobbliggaren.Application.JobAds.Queries.GetMatchCountPreview.GetMatchCountPreviewQueryHandler",
        "Jobbliggaren.Application.JobAds.Queries.GetRemoteAdCount.GetRemoteAdCountQueryHandler",
        "Jobbliggaren.Application.JobAds.Queries.ListJobAds.ListJobAdsQueryHandler",
        "Jobbliggaren.Application.Matching.Queries.GetMyMatchCount.GetMyMatchCountQueryHandler",
        "Jobbliggaren.Application.RecentJobSearches.Queries.ListRecentSearches.ListRecentSearchesQueryHandler",
        "Jobbliggaren.Application.SavedSearches.SearchCriteriaMapping",
        PublicFilter,
    ];

    /// <summary>
    /// The reads behind <c>PublicJobAdsEndpoints</c>, named one by one: a new public read joins this list by hand, so it
    /// is judged here before it ships.
    /// </summary>
    private static readonly string[] PublicReads =
    [
        "Jobbliggaren.Application.JobAds.Queries.GetPublicJobAd.GetPublicJobAdQueryHandler",
        "Jobbliggaren.Application.JobAds.Queries.GetRelatedPublicJobAds.GetRelatedPublicJobAdsQueryHandler",
        "Jobbliggaren.Application.JobAds.Queries.GetListedJobAdIds.GetListedJobAdIdsQueryHandler",
        "Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue.GetPublicJobAdCatalogueQueryHandler",
        "Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds.GetPublicJuniorItJobAdsQueryHandler",
        "Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds.PublicJuniorItVocabulary",
    ];

    private static readonly string[] SignedInOnly =
    [
        Criteria,
        "Jobbliggaren.Application.JobAds.Abstractions.IJobAdSearchQuery",
        "Jobbliggaren.Application.RecentJobSearches.Common.RecentSearchCaptureGate",
        "Jobbliggaren.Application.RecentJobSearches.Common.IRecentSearchCandidate",
    ];

    [Fact]
    public void TheSharedCriteria_AreBuiltOnlyByTheSignedInReads_TheStoredSearchMapping_AndThePublicFilter()
    {
        var builders = Calls()
            .Where(call => call.OpCode == OpCodes.Newobj
                && call.CalleeType == Criteria
                && call.Owner != Criteria)
            .Select(call => call.Owner)
            .ToHashSet(StringComparer.Ordinal);

        builders.ShouldBe(CriteriaBuilders, ignoreOrder: true,
            "a new builder of JobAdFilterCriteria is a new way into the shared filter; a public one is a widening of "
            + "ADR 0166 trigger 22");
    }

    [Fact]
    public void TheSharedCriteria_AreCopiedWithAChangeOnlyByTheComposition()
    {
        Calls()
            .Where(call => call.CalleeType == Criteria && call.CalleeName == "<Clone>$")
            .Select(call => call.Owner)
            .ToHashSet(StringComparer.Ordinal)
            .ShouldBe([Composition], "a `with` on the criteria can set an axis the public filter does not carry");
    }

    [Fact]
    public void ThePublicFilter_ReachesTheSharedCriteriaOnlyInTheJuniorListsPort()
    {
        CallersOf(PublicFilter, "ToJuniorItCriteria").ShouldBe([JuniorPort]);
    }

    [Fact]
    public void TheListedGate_IsComposedOnlyByTheJuniorListsPort()
    {
        CallersOf(Composition, "ApplyListedFilter").ShouldBe([JuniorPort]);
    }

    [Fact]
    public void TheJuniorListsPort_NeverReachesTheSignedInSearch()
    {
        var reached = Calls()
            .Where(call => call.Owner == JuniorPort)
            .Where(call => call.CalleeName is "FacetCountsAsync"
                || (call.CalleeType == Composition && call.CalleeName == "ApplyFilter")
                || call.CalleeType is "Jobbliggaren.Application.JobAds.Abstractions.IJobAdSearchQuery"
                    or "Jobbliggaren.Infrastructure.JobAds.JobAdSearchQuery")
            .Select(call => call.CalleeFullName)
            .ToList();

        Calls().Count(call => call.Owner == JuniorPort).ShouldBeGreaterThan(0, "the scan read no call in the port");
        reached.ShouldBeEmpty();
    }

    [Fact]
    public void TheGateCore_StaysInsideTheComposition()
    {
        using var definition = ProductionAssemblies.Infrastructure.ReadDefinition();
        var composition = definition.MainModule.GetType(Composition);
        composition.ShouldNotBeNull();

        composition.Methods.Where(m => m.Name == "Compose").ShouldHaveSingleItem().IsPrivate.ShouldBeTrue();
        composition.NestedTypes.Where(t => t.Name == "LifecycleGate").ShouldHaveSingleItem().IsNestedPrivate.ShouldBeTrue();
    }

    [Fact]
    public void ThePublicReads_NeverNameTheSignedInSearch()
    {
        using var definition = ProductionAssemblies.Application.ReadDefinition();
        var types = definition.MainModule.GetTypes().ToList();
        var naming = new List<string>();
        foreach (var read in PublicReads)
        {
            types.Where(type => type.FullName == read).ShouldHaveSingleItem($"{read} is gone; update this list with it");
            foreach (var type in types.Where(type => Outermost(type).FullName == read))
            {
                naming.AddRange(Signatures(type)
                    .Where(signature => SignedInOnly.Any(name => signature.Contains(name, StringComparison.Ordinal)))
                    .Select(signature => $"{read}: {signature}"));
            }
        }

        naming.ShouldBeEmpty();
    }

    private static List<string> CallersOf(string declaringType, string method) =>
        [.. Calls()
            .Where(call => call.CalleeType == declaringType && call.CalleeName == method)
            .Select(call => call.Owner)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static readonly Lazy<List<Call>> AllCalls = new(ReadCalls);

    private static List<Call> Calls() => AllCalls.Value;

    /// <summary>One call or construction, named by the outermost type that makes it; read into strings while the IL is open.</summary>
    private sealed record Call(string Owner, OpCode OpCode, string CalleeType, string CalleeName, string CalleeFullName);

    private static List<Call> ReadCalls()
    {
        var calls = new List<Call>();
        foreach (var assembly in ProductionAssemblies.All)
        {
            using var definition = assembly.ReadDefinition();
            foreach (var type in definition.MainModule.GetTypes())
            {
                var owner = Outermost(type).FullName;
                foreach (var method in type.Methods.Where(m => m.HasBody))
                {
                    foreach (var instruction in method.Body.Instructions)
                    {
                        if (instruction.Operand is MethodReference callee)
                            calls.Add(new Call(owner, instruction.OpCode, callee.DeclaringType.FullName, callee.Name, callee.FullName));
                    }
                }
            }
        }

        calls.ShouldNotBeEmpty("the scan read no IL");
        return calls;
    }

    private static IEnumerable<string> Signatures(TypeDefinition type)
    {
        if (type.BaseType is { } baseType)
            yield return baseType.FullName;
        foreach (var contract in type.Interfaces)
            yield return contract.InterfaceType.FullName;
        foreach (var field in type.Fields)
            yield return field.FieldType.FullName;
        foreach (var property in type.Properties)
            yield return property.PropertyType.FullName;
        foreach (var method in type.Methods)
        {
            yield return method.FullName;
            if (!method.HasBody)
                continue;
            foreach (var variable in method.Body.Variables)
                yield return variable.VariableType.FullName;
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.Operand is MemberReference member)
                    yield return member.FullName;
            }
        }
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is { } outer)
            type = outer;

        return type;
    }
}
