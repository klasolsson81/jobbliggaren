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
///
/// <para>A behaviour test cannot hold this at the two call sites that take a time limit: with a source
/// that cancels on a timer's thread, a callback that throws ends the test host. So the sites are pinned
/// in IL, by exact membership, over every production assembly.</para>
///
/// <para>The sweep reads constructors (<c>newobj</c>), calls and method groups (<c>ldftn</c>), and folds
/// a compiler-generated type (an async method's state machine) into the type that declares it. The
/// expected lists are its own controls: they name a constructor with a delay, and call sites that sit
/// in async methods.</para>
/// </summary>
public class CvImportReplayCancellationShapeTests
{
    private const string TimeLimit = "Jobbliggaren.Application.Resumes.Replay.CvImportReplayTimeLimit";

    private static readonly string Source = typeof(CancellationTokenSource).FullName!;

    private static readonly OpCode[] MemberReferences =
        [OpCodes.Newobj, OpCodes.Call, OpCodes.Callvirt, OpCodes.Ldftn, OpCodes.Ldvirtftn];

    [Fact]
    public void TheReplay_CreatesACancellationSourceOnlyInTheModeAndTheTimeLimit_AndCancelsNoneOnTheCallingThread()
    {
        var uses = ReplayUsesOf(member =>
            member.DeclaringType.FullName == Source
            && member.Name is ".ctor" or "Cancel" or "CancelAfter" or "CreateLinkedTokenSource");

        uses.ShouldBe(
        [
            "Jobbliggaren.Application.Resumes.Replay.CvImportReplayTimeLimit: .ctor()",
            "Jobbliggaren.Application.Resumes.Replay.CvImportReplayTimeLimit: .ctor(System.TimeSpan)",
            "Jobbliggaren.Migrate.CvImportReplayMode: .ctor()",
        ]);
    }

    [Fact]
    public void TheTimeLimit_IsTakenByTheOwnerSessionAndTheRunner()
    {
        var uses = ReplayUsesOf(member => member.DeclaringType.FullName == TimeLimit && member.Name == ".ctor");

        uses.ShouldBe(
        [
            "Jobbliggaren.Application.Resumes.Replay.CvImportReplayRunner: .ctor(System.TimeSpan,System.Threading.CancellationToken)",
            "Jobbliggaren.Infrastructure.Resumes.Replay.CvImportOwnerSession: .ctor(System.TimeSpan,System.Threading.CancellationToken)",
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

                foreach (var instruction in type.Methods.Where(method => method.HasBody)
                    .SelectMany(method => method.Body.Instructions))
                {
                    if (MemberReferences.Contains(instruction.OpCode)
                        && instruction.Operand is MethodReference member
                        && watched(member))
                    {
                        var parameters = string.Join(',', member.Parameters.Select(parameter => parameter.ParameterType.FullName));
                        uses.Add($"{user}: {member.Name}({parameters})");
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
}
