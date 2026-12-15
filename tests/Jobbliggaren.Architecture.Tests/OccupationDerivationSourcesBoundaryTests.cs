using Mono.Cecil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2418, ADR 0202: which strings of a CV the occupation deriver is fed is one policy,
/// <c>OccupationDerivationSources</c>. It holds only as long as every production caller of the deriver's
/// union reads its sources there, so a third caller with sources of its own fails here by name.
/// </summary>
public class OccupationDerivationSourcesBoundaryTests
{
    private const string Deriver = "Jobbliggaren.Application.JobAds.Abstractions.IOccupationCodeDeriver";

    private const string DeriverImplementation = "Jobbliggaren.Infrastructure.Taxonomy.OccupationCodeDeriver";

    private const string Policy = "Jobbliggaren.Application.Resumes.Import.OccupationDerivationSources";

    [Fact]
    public void Only_the_import_chain_and_the_years_pass_call_the_derivers_union()
    {
        UnionCallers().Order(StringComparer.Ordinal).ShouldBe(
        [
            "Jobbliggaren.Application.Resumes.Import.CvImportAnalysis",
            "Jobbliggaren.Infrastructure.Resumes.Parsing.OccupationExperienceDeriver",
        ]);
    }

    [Fact]
    public void Every_caller_of_the_derivers_union_reads_its_sources_from_the_policy()
    {
        var policyReaders = CallersOf([Policy], "Of");

        UnionCallers()
            .Where(caller => !policyReaders.Contains(caller))
            .ShouldBeEmpty();
    }

    private static IEnumerable<string> UnionCallers() =>
        CallersOf([Deriver, DeriverImplementation], "DeriveManyAsync")
            .Where(caller => caller != DeriverImplementation);

    // Keyed by the outermost type, so a call inside an async method's state machine counts for the type
    // that wrote it.
    private static HashSet<string> CallersOf(string[] declaringTypes, string method)
    {
        var callers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assembly in ProductionAssemblies.All)
        {
            using var definition = assembly.ReadDefinition();
            callers.UnionWith(definition.MainModule.GetTypes()
                .Where(type => type.Methods
                    .Where(candidate => candidate.HasBody)
                    .SelectMany(candidate => candidate.Body.Instructions)
                    .Any(instruction => instruction.Operand is MethodReference called
                        && called.Name == method
                        && declaringTypes.Contains(called.DeclaringType.FullName)))
                .Select(type => Outermost(type).FullName));
        }

        return callers;
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is { } outer)
            type = outer;

        return type;
    }
}
