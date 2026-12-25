using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2365: a religious office, and an occupation that can reveal faith, a political opinion, union
/// membership or health, is never proposed from a CV. The rule is <c>ProposableOccupations</c>, and it
/// holds only as long as every type that turns a CV into an occupation proposal, or a stored one into an
/// answer, asks it. A new path fails here by name.
/// </summary>
public class OccupationProposalBoundaryTests
{
    private const string Rule = "Jobbliggaren.Application.Resumes.Common.ProposableOccupations";

    private const string Deriver = "Jobbliggaren.Application.JobAds.Abstractions.IOccupationCodeDeriver";

    private const string DeriverImplementation = "Jobbliggaren.Infrastructure.Taxonomy.OccupationCodeDeriver";

    private const string Stored = "Jobbliggaren.Domain.Resumes.Parsing.ProposedOccupation";

    private const string Dto = "Jobbliggaren.Application.Resumes.Queries.GetParsedResume.OccupationProposalDto";

    private static readonly string[] Asking =
    [
        "Jobbliggaren.Application.JobAds.Queries.DeriveOccupationCodes.DeriveOccupationCodesQueryHandler",
        "Jobbliggaren.Application.Resumes.Import.CvImportAnalysis",
        "Jobbliggaren.Application.Resumes.Queries.GetCvProposalSource.GetCvProposalSourceQueryHandler",
        "Jobbliggaren.Application.Resumes.Queries.GetParsedResume.GetParsedResumeMapper",
        "Jobbliggaren.Application.Resumes.Queries.GetParsedResumeOccupations.GetParsedResumeOccupationsQueryHandler",
    ];

    [Fact]
    public void Every_proposing_path_asks_the_rule_and_no_other_type_does()
    {
        TypesThat(reference => reference.Name == "MayPropose" && reference.DeclaringType.FullName == Rule)
            .ShouldBe(Asking);
    }

    // The one that does not ask proposes nothing: the years pass only adds years to the groups the import
    // chain let through. The bransch picker answers a word the user typed, through the search (#2209).
    [Fact]
    public void Only_the_years_pass_derives_occupations_without_asking()
    {
        TypesThat(reference => reference.Name is "DeriveAsync" or "DeriveManyAsync"
                && reference.DeclaringType.FullName is Deriver or DeriverImplementation)
            .Except([DeriverImplementation, .. Asking])
            .ShouldBe(["Jobbliggaren.Infrastructure.Resumes.Parsing.OccupationExperienceDeriver"]);
    }

    [Fact]
    public void Only_the_import_makes_a_stored_proposal_and_only_two_reads_answer_with_one()
    {
        TypesThat(reference => reference.Name == ".ctor" && reference.DeclaringType.FullName == Stored)
            .Except([Stored])
            .ShouldBe(["Jobbliggaren.Application.Resumes.Commands.ImportResume.ImportResumeCommandHandler"]);
        TypesThat(reference => reference.Name == ".ctor" && reference.DeclaringType.FullName == Dto)
            .Except([Dto])
            .ShouldBe(
            [
                "Jobbliggaren.Application.Resumes.Queries.GetParsedResume.GetParsedResumeMapper",
                "Jobbliggaren.Application.Resumes.Queries.GetParsedResumeOccupations.GetParsedResumeOccupationsQueryHandler",
            ]);
    }

    // A stored list is read through the aggregate's property or, in a projection, through its field by name. A
    // read that answers with a type of its own, or with a count, fails here.
    [Fact]
    public void Only_the_three_reads_read_a_stored_list_and_all_three_ask()
    {
        const string aggregate = "Jobbliggaren.Domain.Resumes.Parsing.ParsedResume";
        const string mapping = "Jobbliggaren.Infrastructure.Persistence.Configurations.ParsedResumeConfiguration";

        var readers = TypesWhere(instruction => instruction.Operand switch
            {
                MethodReference reference => reference.Name == "get_OccupationProposals"
                    && reference.DeclaringType.FullName == aggregate,
                string text => text == "_occupationProposals",
                _ => false,
            })
            .Except([aggregate, mapping])
            // A migration's model snapshot names the mapped field and reads no row.
            .Where(type => !type.StartsWith("Jobbliggaren.Infrastructure.Persistence.Migrations.", StringComparison.Ordinal))
            .ToList();

        readers.ShouldBe(
        [
            "Jobbliggaren.Application.Resumes.Queries.GetCvProposalSource.GetCvProposalSourceQueryHandler",
            "Jobbliggaren.Application.Resumes.Queries.GetParsedResume.GetParsedResumeMapper",
            "Jobbliggaren.Application.Resumes.Queries.GetParsedResumeOccupations.GetParsedResumeOccupationsQueryHandler",
        ]);
        readers.ShouldBeSubsetOf(Asking);
    }

    // Everyone else asks MayPropose. The replay applies the rule inside the database, so it needs the ids. The
    // deriver takes every title of these groups out whole, so that its parts do not answer in its place.
    [Fact]
    public void Only_the_replays_cohort_and_the_deriver_read_the_never_proposed_groups()
    {
        TypesThat(reference => reference.Name == "get_NeverProposedGroups" && reference.DeclaringType.FullName == Rule)
            .Except([Rule])
            .ShouldBe(["Jobbliggaren.Infrastructure.Resumes.Replay.CvImportReplayCohort", DeriverImplementation]);
    }

    // The outermost types that name such a method, sorted, so a call inside an async method's state machine or
    // a lambda counts for the type that wrote it. A method group counts as a call.
    private static List<string> TypesThat(Func<MethodReference, bool> names) =>
        TypesWhere(instruction => instruction.Operand is MethodReference reference && names(reference));

    private static List<string> TypesWhere(Func<Instruction, bool> holds)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var assembly in ProductionAssemblies.All)
        {
            using var definition = assembly.ReadDefinition();
            found.UnionWith(definition.MainModule.GetTypes()
                .Where(type => type.Methods
                    .Where(method => method.HasBody)
                    .SelectMany(method => method.Body.Instructions)
                    .Any(holds))
                .Select(type => Outermost(type).FullName));
        }

        return [.. found];
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is { } outer)
            type = outer;

        return type;
    }
}
