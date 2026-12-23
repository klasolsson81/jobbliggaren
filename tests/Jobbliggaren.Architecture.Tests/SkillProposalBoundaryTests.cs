using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2365, K3 (A): a skill concept that can reveal a special category is never proposed from a CV. The
/// filter sits where <c>CvImportAnalysis</c> turns resolved skills into proposals, so it holds only as
/// long as that is the one place a proposal is made.
/// </summary>
public class SkillProposalBoundaryTests
{
    private const string ProposedSkill = "Jobbliggaren.Domain.Resumes.Parsing.ProposedSkill";

    private const string NeverProposedLoader = "Jobbliggaren.Infrastructure.Taxonomy.NeverProposedSkillConceptsLoader";

    [Fact]
    public void Only_the_import_chain_constructs_a_skill_proposal()
    {
        var constructing = new List<string>();
        foreach (var assembly in ProductionAssemblies.All)
        {
            using var definition = assembly.ReadDefinition();
            constructing.AddRange(definition.MainModule.GetTypes()
                .Where(type => type.FullName != ProposedSkill && Constructs(type))
                .Select(type => Outermost(type).FullName));
        }

        constructing.Distinct(StringComparer.Ordinal)
            .ShouldBe(["Jobbliggaren.Application.Resumes.Import.CvImportAnalysis"]);
    }

    [Fact]
    public void Only_the_import_chain_its_handler_and_the_two_proposal_reads_take_the_never_proposed_concepts()
    {
        var dependency = typeof(Jobbliggaren.Application.Resumes.Abstractions.INeverProposedSkillConcepts);

        ProductionAssemblies.ReflectedTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .Where(type => type.GetConstructors(
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.Instance)
                .Any(constructor => constructor.GetParameters().Any(p => dependency.IsAssignableFrom(p.ParameterType))))
            .Select(type => type.FullName)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                "Jobbliggaren.Application.Resumes.Commands.ImportResume.ImportResumeCommandHandler",
                "Jobbliggaren.Application.Resumes.Import.CvImportAnalysis",
                "Jobbliggaren.Application.Resumes.Queries.GetCvProposalSource.GetCvProposalSourceQueryHandler",
                "Jobbliggaren.Application.Resumes.Queries.GetParsedResumeSkills.GetParsedResumeSkillsQueryHandler",
            ]);
    }

    // The port is a predicate and hands out no set. The one place the member ids themselves are read
    // is the replay's cohort statement, which applies the rule inside the database (ADR 0197).
    [Fact]
    public void Only_the_replays_cohort_reads_the_never_proposed_concept_ids()
    {
        var reading = new List<string>();
        foreach (var assembly in ProductionAssemblies.All)
        {
            using var definition = assembly.ReadDefinition();
            reading.AddRange(definition.MainModule.GetTypes()
                .Where(type => type.FullName != NeverProposedLoader && Calls(type, NeverProposedLoader, "LoadConceptIds"))
                .Select(type => Outermost(type).FullName));
        }

        reading.Distinct(StringComparer.Ordinal)
            .ShouldBe(["Jobbliggaren.Infrastructure.Resumes.Replay.CvImportReplayCohort"]);
    }

    // Each way into the artefact goes through the one validation: the ids handed to the statement are
    // read by ReadConceptIds, and nothing else in the loader deserialises.
    [Fact]
    public void The_loader_reads_the_artefact_through_its_one_validation()
    {
        using var definition = ProductionAssemblies.Infrastructure.ReadDefinition();
        var loader = definition.MainModule.GetTypes().Single(type => type.FullName == NeverProposedLoader);

        CallsOf(loader.Methods.Single(method => method.Name == "LoadConceptIds"))
            .ShouldContain(called => called.Name == "ReadConceptIds" && called.DeclaringType.FullName == NeverProposedLoader);
        loader.Methods
            .Where(method => CallsOf(method).Any(called =>
                called.Name == "Deserialize" && called.DeclaringType.FullName == "System.Text.Json.JsonSerializer"))
            .Select(method => method.Name)
            .ShouldBe(["ReadConceptIds"]);
    }

    private static IEnumerable<MethodReference> CallsOf(MethodDefinition method) =>
        method.HasBody
            ? method.Body.Instructions.Select(instruction => instruction.Operand).OfType<MethodReference>()
            : [];

    private static bool Calls(TypeDefinition type, string declaringType, string method) =>
        type.Methods
            .Where(candidate => candidate.HasBody)
            .SelectMany(candidate => candidate.Body.Instructions)
            .Any(instruction => instruction.Operand is MethodReference called
                && called.Name == method
                && called.DeclaringType.FullName == declaringType);

    private static bool Constructs(TypeDefinition type) =>
        type.Methods
            .Where(method => method.HasBody)
            .SelectMany(method => method.Body.Instructions)
            .Any(instruction => instruction.OpCode == OpCodes.Newobj
                && instruction.Operand is MethodReference { Name: ".ctor" } constructor
                && constructor.DeclaringType.FullName == ProposedSkill);

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is { } outer)
            type = outer;

        return type;
    }
}
