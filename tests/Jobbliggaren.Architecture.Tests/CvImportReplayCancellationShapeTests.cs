using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// Where the CV import replay creates a cancellation source and how it cancels one (#2382, ADR 0197 D7).
/// A source the replay's work runs under must be cancelled through <c>CvImportReplayCancellation</c>,
/// which starts the cancellation as a task. <c>Cancel()</c>, <c>CancelAfter</c>, a constructor that
/// takes a delay and a linked source all run the work's callbacks on the thread of whoever cancels: a
/// signal or exit handler's, or a timer's.
/// </summary>
public partial class CvImportReplayCancellationShapeTests
{
    private const string TimeLimit = "Jobbliggaren.Application.Resumes.Replay.CvImportReplayTimeLimit";

    private static readonly string Source = typeof(CancellationTokenSource).FullName!;

    private static readonly OpCode[] MemberReferences =
        [OpCodes.Newobj, OpCodes.Call, OpCodes.Callvirt, OpCodes.Ldftn, OpCodes.Ldvirtftn];

    [Fact]
    public void TheReplay_CreatesACancellationSourceOnlyInTheModeAndTheTimeLimit_AndCancelsOneOnlyInCancelQuietlyAsync()
    {
        var uses = ReplayUsesOf(member =>
            member.DeclaringType.FullName == Source
            && member.Name is ".ctor" or "Cancel" or "CancelAsync" or "CancelAfter" or "CreateLinkedTokenSource");

        uses.ShouldBe(
        [
            "Jobbliggaren.Application.Resumes.Replay.CvImportReplayCancellation::CancelQuietlyAsync uses CancelAsync()",
            "Jobbliggaren.Application.Resumes.Replay.CvImportReplayTimeLimit::.ctor uses .ctor()",
            "Jobbliggaren.Application.Resumes.Replay.CvImportReplayTimeLimit::.ctor uses .ctor(System.TimeSpan)",
            "Jobbliggaren.Migrate.CvImportReplayMode::RunAsync uses .ctor()",
        ]);
    }

    [Fact]
    public void TheTimeLimit_IsTakenByTheOwnerSessionAndTheRunner()
    {
        var uses = ReplayUsesOf(member => member.DeclaringType.FullName == TimeLimit && member.Name == ".ctor");

        uses.ShouldBe(
        [
            "Jobbliggaren.Application.Resumes.Replay.CvImportReplayRunner::RunAsync uses .ctor(System.TimeSpan,System.Threading.CancellationToken)",
            "Jobbliggaren.Infrastructure.Resumes.Replay.CvImportOwnerSession::ReplayFileAsync uses .ctor(System.TimeSpan,System.Threading.CancellationToken)",
        ]);
    }

    private static List<string> ReplayUsesOf(Func<MethodReference, bool> watched)
    {
        var uses = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var production in ProductionAssemblies.All)
        {
            using var assembly = production.ReadDefinition();
            foreach (var type in assembly.Modules.SelectMany(module => module.GetTypes()))
            {
                var user = Outermost(type).FullName;
                if (!CvImportReplayScope.Holds(user))
                    continue;

                foreach (var method in type.Methods.Where(method => method.HasBody))
                {
                    foreach (var instruction in method.Body.Instructions)
                    {
                        if (MemberReferences.Contains(instruction.OpCode)
                            && instruction.Operand is MethodReference member
                            && watched(member))
                        {
                            var parameters = string.Join(',', member.Parameters.Select(parameter => parameter.ParameterType.FullName));
                            uses.Add($"{user}::{WrittenIn(method)} uses {member.Name}({parameters})");
                        }
                    }
                }
            }
        }

        return [.. uses];
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is { } declaring)
            type = declaring;
        return type;
    }

    private static string WrittenIn(MethodDefinition method)
    {
        if (SourceMethodName().Match(method.Name) is { Success: true } inMethodName)
            return inMethodName.Groups[1].Value;

        for (var type = method.DeclaringType; type.DeclaringType is not null; type = type.DeclaringType)
        {
            if (SourceMethodName().Match(type.Name) is { Success: true } inTypeName)
                return inTypeName.Groups[1].Value;
        }

        return method.Name;
    }

    [GeneratedRegex("<([^>]+)>")]
    private static partial Regex SourceMethodName();
}
