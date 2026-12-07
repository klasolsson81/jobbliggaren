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
    public void Only_the_import_chain_its_handler_and_the_proposals_read_take_the_never_proposed_concepts()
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
                "Jobbliggaren.Application.Resumes.Queries.GetParsedResumeSkills.GetParsedResumeSkillsQueryHandler",
            ]);
    }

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
