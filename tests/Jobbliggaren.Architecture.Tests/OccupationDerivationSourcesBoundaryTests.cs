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

    private const string Policy = "Jobbliggaren.Application.Resumes.Import.OccupationDerivationSources";

    // The deriver's own single-field DeriveAsync delegates to DeriveManyAsync on itself, not through the
    // port, so it is not a caller here.
    [Fact]
    public void Only_the_import_chain_and_the_years_pass_call_the_derivers_union()
    {
        CallersOf(Deriver, "DeriveManyAsync").Order(StringComparer.Ordinal).ShouldBe(
        [
            "Jobbliggaren.Application.Resumes.Import.CvImportAnalysis",
            "Jobbliggaren.Infrastructure.Resumes.Parsing.OccupationExperienceDeriver",
        ]);
    }

    [Fact]
    public void Every_caller_of_the_derivers_union_reads_its_sources_from_the_policy()
    {
        var policyReaders = CallersOf(Policy, "Of");

        CallersOf(Deriver, "DeriveManyAsync")
            .Where(caller => !policyReaders.Contains(caller))
            .ShouldBeEmpty();
    }

    // Keyed by the outermost type, so a call inside an async method's state machine counts for the type
    // that wrote it.
    private static HashSet<string> CallersOf(string declaringType, string method)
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
                        && called.DeclaringType.FullName == declaringType))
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
