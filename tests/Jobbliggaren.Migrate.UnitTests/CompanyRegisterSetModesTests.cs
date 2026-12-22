using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// The modes' own handling around an operation (#2403, ADR 0198, ADR 0033; K8): one line on stdout, the
/// exit code an operator reads, and what is printed of an input that is refused or an operation that
/// throws. Most tests stand in for the operation. Those that run the real one point it at a port nothing
/// listens on, so they can show only that it refuses before it reaches a database. The real operations
/// over a database, and the process's two streams, are in <c>Jobbliggaren.Worker.IntegrationTests</c>
/// (<c>CompanyRegisterSetCliTests</c>).
/// </summary>
public class CompanyRegisterSetModesTests
{
    // A ten-digit number that is no one's, standing for a row a database error could quote.
    private const string Sentinel = "5599000018";

    // Nothing listens on port 1. A run that reached the database would fail there (exit 1) rather than
    // be refused (exit 3).
    private const string ClosedPort = "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2";

    private const string Instant = "2026-12-15T07:16:09.399899+00:00";

    private static readonly string[] AllModes =
        [CompanyRegisterSetModes.Export, CompanyRegisterSetModes.Measure, CompanyRegisterSetModes.Delete];

    private static Func<string, string?> Env(params (string Key, string? Value)[] overrides) =>
        name =>
        {
            var match = Array.Find(overrides, pair => pair.Key == name);
            if (match.Key is not null)
                return match.Value;

            return name switch
            {
                CompanyRegisterSetInputs.KindVariable => CompanyRegisterSetKindText.LegalForms21And22,
                CompanyRegisterSetInputs.ConnectionStringVariable => ClosedPort,
                CompanyRegisterSetInputs.PathVariable => "/run/jbl-set/set.txt",
                _ => null,
            };
        };

    private static string Pair(string key, string value) => key + "=" + value;

    private static string NoFile(string path) =>
        throw new InvalidOperationException("The file reader was called unexpectedly.");

    private static Func<string, CompanyRegisterSetInputs, CancellationToken, Task<CompanyRegisterSetOutcome>> Returning(
        CompanyRegisterSetOutcome outcome) => (_, _, _) => Task.FromResult(outcome);

    private static Func<string, CompanyRegisterSetInputs, CancellationToken, Task<CompanyRegisterSetOutcome>> NotReached() =>
        (_, _, _) => throw new InvalidOperationException("Not reached: the input is refused first.");

    [Fact]
    public void TheModes_AreTheseThreeNames()
    {
        AllModes.ShouldBe(
            ["export-company-register-set", "measure-company-register-set", "delete-company-register-set"]);
    }

    [Fact]
    public async Task ARun_PrintsExactlyOneLine_WithThePrefix_AndTheOutcomeAsJson()
    {
        var stdout = new StringWriter();

        await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Measure, stdout, Env(), NoFile,
            Returning(new CompanyRegisterSetOutcome
            {
                Operation = CompanyRegisterSetOperation.Measure,
                Result = CompanyRegisterSetResult.Measured,
                Kind = CompanyRegisterSetKind.OrgNrBeginningWith1,
                SetSize = 8046,
                Matched = 8046,
                BeginningWith1OutsideSet = 313,
            }),
            CancellationToken.None);

        var record = SingleRecord(stdout);
        record.GetProperty("operation").GetString().ShouldBe("Measure");
        record.GetProperty("result").GetString().ShouldBe("Measured");
        record.GetProperty("kind").GetString().ShouldBe("org-nr-beginning-with-1");
        record.GetProperty("setSize").GetInt32().ShouldBe(8046);
        record.GetProperty("matched").GetInt64().ShouldBe(8046);
        record.GetProperty("beginningWith1OutsideSet").GetInt64().ShouldBe(313);
    }

    [Theory]
    [InlineData(CompanyRegisterSetResult.Exported, 0)]
    [InlineData(CompanyRegisterSetResult.Measured, 0)]
    [InlineData(CompanyRegisterSetResult.Deleted, 0)]
    [InlineData(CompanyRegisterSetResult.Refused, 3)]
    [InlineData(CompanyRegisterSetResult.LockNotAvailable, 4)]
    [InlineData(CompanyRegisterSetResult.Failed, 1)]
    public async Task TheExitCode_IsTheOutcomes(CompanyRegisterSetResult result, int exitCode)
    {
        var stdout = new StringWriter();

        var code = await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Delete, stdout, Env(), NoFile,
            Returning(new CompanyRegisterSetOutcome
            {
                Operation = CompanyRegisterSetOperation.Delete,
                Result = result,
                Kind = CompanyRegisterSetKind.LegalForms21And22,
            }),
            CancellationToken.None);

        code.ShouldBe(exitCode);
        SingleRecord(stdout).GetProperty("result").GetString().ShouldBe(result.ToString());
    }

    [Fact]
    public void TheTwoExitCodesOfTheirOwn_AreThreeAndFour()
    {
        CompanyRegisterSetModes.ExitRefused.ShouldBe(3);
        CompanyRegisterSetModes.ExitLockNotAvailable.ShouldBe(4);
    }

    // K1: a database or file error can quote what it failed on, so of an exception only the type name is
    // ever printed. The line still names the kind the run was about.
    [Theory]
    [InlineData("legal-forms-21-22")]
    [InlineData("org-nr-beginning-with-1")]
    public async Task AnOperationThatThrows_PrintsOnlyTheExceptionsTypeName_AndTheKind_AndReturnsOne(string kind)
    {
        var stdout = new StringWriter();

        var code = await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Delete, stdout, Env((CompanyRegisterSetInputs.KindVariable, kind)), NoFile,
            (_, _, _) => throw new InvalidOperationException(
                $"duplicate key value violates unique constraint: Key (organization_number)=({Sentinel}) already exists.",
                new FormatException($"inner {Sentinel}")),
            CancellationToken.None);

        code.ShouldBe(1);
        stdout.ToString().ShouldNotContain(Sentinel);
        stdout.ToString().ShouldNotContain("duplicate key");
        var record = SingleRecord(stdout);
        record.GetProperty("result").GetString().ShouldBe("Failed");
        record.GetProperty("operation").GetString().ShouldBe("Delete");
        record.GetProperty("kind").GetString().ShouldBe(kind);
        record.GetProperty("errorType").GetString().ShouldBe("System.InvalidOperationException");
    }

    [Fact]
    public async Task AnOperationThatFaultsItsTask_IsHandledTheSameWay()
    {
        var stdout = new StringWriter();

        var code = await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Export, stdout, Env(), NoFile,
            (_, _, _) => Task.FromException<CompanyRegisterSetOutcome>(new IOException($"cannot write {Sentinel}")),
            CancellationToken.None);

        code.ShouldBe(1);
        stdout.ToString().ShouldNotContain(Sentinel);
        SingleRecord(stdout).GetProperty("errorType").GetString().ShouldBe("System.IO.IOException");
    }

    // A cancelled run is a failure the line reports, and nothing leaves the mode for Program.cs's
    // catch, which would log the whole exception.
    [Fact]
    public async Task ACancelledOperation_PrintsAFailedLine_AndNothingLeavesTheMode()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var stdout = new StringWriter();

        var code = await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Delete, stdout, Env(), NoFile,
            (_, _, ct) => Task.FromCanceled<CompanyRegisterSetOutcome>(ct),
            cancelled.Token);

        code.ShouldBe(1);
        SingleRecord(stdout).GetProperty("errorType").GetString().ShouldBe("System.Threading.Tasks.TaskCanceledException");
    }

    [Theory]
    [InlineData(CompanyRegisterSetModes.Export, "Export", CompanyRegisterSetInputs.PathVariable)]
    [InlineData(CompanyRegisterSetModes.Measure, "Measure", CompanyRegisterSetInputs.PathVariable)]
    [InlineData(CompanyRegisterSetModes.Delete, "Delete", CompanyRegisterSetInputs.PathVariable)]
    [InlineData(CompanyRegisterSetModes.Delete, "Delete", CompanyRegisterSetInputs.ConnectionStringVariable)]
    public async Task AMissingVariable_IsRefusedAsInvalidInput_ByItsName_AndTheOperationNeverRuns(
        string mode, string operation, string missing)
    {
        var stdout = new StringWriter();

        var code = await CompanyRegisterSetModes.RunAsync(
            mode, stdout, Env((missing, null)), NoFile, NotReached(), CancellationToken.None);

        code.ShouldBe(3);
        var record = SingleRecord(stdout);
        record.GetProperty("operation").GetString().ShouldBe(operation);
        record.GetProperty("result").GetString().ShouldBe("Refused");
        record.GetProperty("reason").GetString().ShouldBe(CompanyRegisterSetRefusal.InvalidInput);
        record.GetProperty("input").GetString().ShouldBe(missing);
    }

    // K8/K11: every line but a refusal of the kind itself carries the kind, and the kind was read and
    // valid before the missing variable was looked at.
    [Theory]
    [InlineData(CompanyRegisterSetInputs.PathVariable)]
    [InlineData(CompanyRegisterSetInputs.ConnectionStringVariable)]
    public async Task ARefusalOfAVariableReadAfterTheKind_StillCarriesTheKind(string missing)
    {
        var stdout = new StringWriter();

        await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Delete,
            stdout,
            Env((CompanyRegisterSetInputs.KindVariable, CompanyRegisterSetKindText.OrgNrBeginningWith1), (missing, null)),
            NoFile,
            NotReached(),
            CancellationToken.None);

        var record = SingleRecord(stdout);
        record.GetProperty("input").GetString().ShouldBe(missing);
        record.TryGetProperty("kind", out var kind).ShouldBeTrue(
            "The refusal of " + missing + " has no kind field, though the kind was stated and valid.");
        kind.GetString().ShouldBe(CompanyRegisterSetKindText.OrgNrBeginningWith1);
    }

    // K8: every mode requires the kind. A refusal about the kind is the one line without one.
    [Theory]
    [InlineData(CompanyRegisterSetModes.Export, null)]
    [InlineData(CompanyRegisterSetModes.Measure, null)]
    [InlineData(CompanyRegisterSetModes.Delete, null)]
    [InlineData(CompanyRegisterSetModes.Delete, "LegalForms21And22")]
    [InlineData(CompanyRegisterSetModes.Export, "Org-Nr-Beginning-With-1")]
    [InlineData(CompanyRegisterSetModes.Measure, Sentinel)]
    public async Task AMissingOrUnknownKind_IsRefusedAsInvalidInput_AndTheLineHasNoKind(string mode, string? kind)
    {
        var stdout = new StringWriter();

        var code = await CompanyRegisterSetModes.RunAsync(
            mode, stdout, Env((CompanyRegisterSetInputs.KindVariable, kind)), NoFile, NotReached(), CancellationToken.None);

        code.ShouldBe(3);
        var record = SingleRecord(stdout);
        record.GetProperty("result").GetString().ShouldBe("Refused");
        record.GetProperty("reason").GetString().ShouldBe(CompanyRegisterSetRefusal.InvalidInput);
        record.GetProperty("input").GetString().ShouldBe(CompanyRegisterSetInputs.KindVariable);
        record.TryGetProperty("kind", out _).ShouldBeFalse();
        if (kind is not null)
            stdout.ToString().ShouldNotContain(kind);
    }

    // The real operation, so the order of its reads is what is measured. Each refuses before it reaches
    // the database: a run that connected would fail on the closed port instead.
    public static TheoryData<string, string, string[], string> RefusedBeforeTheDatabase() => new()
    {
        {
            "a deletion without its expected count",
            CompanyRegisterSetModes.Delete,
            [Pair(CompanyRegisterSetInputs.SizeVariable, "5"), Pair(CompanyRegisterSetInputs.NotSyncedAfterVariable, Instant)],
            CompanyRegisterSetInputs.ExpectedCountVariable
        },
        {
            "a deletion of the estates' kind without its expected count",
            CompanyRegisterSetModes.Delete,
            [
                Pair(CompanyRegisterSetInputs.KindVariable, CompanyRegisterSetKindText.OrgNrBeginningWith1),
                Pair(CompanyRegisterSetInputs.SizeVariable, "5"),
                Pair(CompanyRegisterSetInputs.NotSyncedAfterVariable, Instant),
            ],
            CompanyRegisterSetInputs.ExpectedCountVariable
        },
        {
            "a deletion without its cutoff",
            CompanyRegisterSetModes.Delete,
            [Pair(CompanyRegisterSetInputs.SizeVariable, "5"), Pair(CompanyRegisterSetInputs.ExpectedCountVariable, "5")],
            CompanyRegisterSetInputs.NotSyncedAfterVariable
        },
        {
            "an export of forms 21 and 22 that is also given a cutoff",
            CompanyRegisterSetModes.Export,
            [
                Pair(CompanyRegisterSetInputs.StampVariable, Instant),
                Pair(CompanyRegisterSetInputs.NotSyncedAfterVariable, Instant),
                Pair(CompanyRegisterSetInputs.ExpectedCountVariable, "5"),
            ],
            CompanyRegisterSetInputs.NotSyncedAfterVariable
        },
        {
            "an export of the estates' kind that is also given a stamp",
            CompanyRegisterSetModes.Export,
            [
                Pair(CompanyRegisterSetInputs.KindVariable, CompanyRegisterSetKindText.OrgNrBeginningWith1),
                Pair(CompanyRegisterSetInputs.StampVariable, Instant),
                Pair(CompanyRegisterSetInputs.NotSyncedAfterVariable, Instant),
                Pair(CompanyRegisterSetInputs.ExpectedCountVariable, "5"),
            ],
            CompanyRegisterSetInputs.StampVariable
        },
        {
            "an export of forms 21 and 22 without its stamp",
            CompanyRegisterSetModes.Export,
            [Pair(CompanyRegisterSetInputs.ExpectedCountVariable, "5")],
            CompanyRegisterSetInputs.StampVariable
        },
        {
            "an export of the estates' kind without its cutoff",
            CompanyRegisterSetModes.Export,
            [
                Pair(CompanyRegisterSetInputs.KindVariable, CompanyRegisterSetKindText.OrgNrBeginningWith1),
                Pair(CompanyRegisterSetInputs.ExpectedCountVariable, "5"),
            ],
            CompanyRegisterSetInputs.NotSyncedAfterVariable
        },
        {
            "an export without its expected count",
            CompanyRegisterSetModes.Export,
            [Pair(CompanyRegisterSetInputs.StampVariable, Instant)],
            CompanyRegisterSetInputs.ExpectedCountVariable
        },
        {
            "a measurement without its size",
            CompanyRegisterSetModes.Measure,
            [],
            CompanyRegisterSetInputs.SizeVariable
        },
    };

    [Theory]
    [MemberData(nameof(RefusedBeforeTheDatabase))]
    public async Task TheRealOperation_RefusesItsInputs_BeforeItReachesTheDatabase(
        string description, string mode, string[] variables, string refusedVariable)
    {
        var stdout = new StringWriter();
        (string Key, string? Value)[] pairs = [.. variables.Select(pair => (pair[..pair.IndexOf('=')], (string?)pair[(pair.IndexOf('=') + 1)..]))];

        var code = await CompanyRegisterSetModes.RunAsync(
            mode, stdout, Env(pairs), NoFile, CompanyRegisterSetModes.OperateAsync, CancellationToken.None);

        code.ShouldBe(3, description);
        var record = SingleRecord(stdout);
        record.GetProperty("result").GetString().ShouldBe("Refused", description);
        record.GetProperty("reason").GetString().ShouldBe(CompanyRegisterSetRefusal.InvalidInput, description);
        record.GetProperty("input").GetString().ShouldBe(refusedVariable, description);
        record.GetProperty("kind").GetString().ShouldNotBeNull(description);
    }

    [Fact]
    public async Task OperateAsync_ThrowsForTheExpectedCount_WhenADeletionIsNotGivenOne()
    {
        var inputs = CompanyRegisterSetInputs.Read(
            Env(
                (CompanyRegisterSetInputs.SizeVariable, "5"),
                (CompanyRegisterSetInputs.NotSyncedAfterVariable, Instant)),
            NoFile);

        var refused = await Should.ThrowAsync<CompanyRegisterSetInputException>(async () =>
            await CompanyRegisterSetModes.OperateAsync(CompanyRegisterSetModes.Delete, inputs, CancellationToken.None));

        refused.Variable.ShouldBe(CompanyRegisterSetInputs.ExpectedCountVariable);
    }

    [Fact]
    public async Task TheConnectionString_IsReadThroughTheFileSeam()
    {
        string? seen = null;

        await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Measure, new StringWriter(),
            Env(
                (CompanyRegisterSetInputs.ConnectionStringVariable, null),
                (CompanyRegisterSetInputs.ConnectionStringVariable + "_FILE", "/run/secrets/migrate_app")),
            path => path == "/run/secrets/migrate_app" ? "Host=db.invalid;Database=from-file\n" : NoFile(path),
            (_, inputs, _) =>
            {
                seen = inputs.AppConnectionString;
                return Task.FromResult(new CompanyRegisterSetOutcome
                {
                    Operation = CompanyRegisterSetOperation.Measure,
                    Result = CompanyRegisterSetResult.Measured,
                });
            },
            CancellationToken.None);

        seen.ShouldBe("Host=db.invalid;Database=from-file");
    }

    [Fact]
    public async Task TheLine_OmitsEveryFieldTheOperationDidNotSet()
    {
        var stdout = new StringWriter();

        await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Measure, stdout, Env(), NoFile,
            Returning(new CompanyRegisterSetOutcome
            {
                Operation = CompanyRegisterSetOperation.Measure,
                Result = CompanyRegisterSetResult.Measured,
                Kind = CompanyRegisterSetKind.LegalForms21And22,
            }),
            CancellationToken.None);

        SingleRecord(stdout).EnumerateObject().Select(p => p.Name).ShouldBe(["operation", "result", "kind"]);
    }

    // A closed pipe: `docker compose run` whose reader has gone.
    [Theory]
    [InlineData(CompanyRegisterSetResult.Deleted)]
    [InlineData(CompanyRegisterSetResult.Refused)]
    public async Task ALineThatCannotBeWritten_EndsWithExitCodeOne_AndNoExceptionLeavesTheMode(
        CompanyRegisterSetResult result)
    {
        var code = await CompanyRegisterSetModes.RunAsync(
            CompanyRegisterSetModes.Delete, new ClosedPipe(), Env(), NoFile,
            Returning(new CompanyRegisterSetOutcome { Operation = CompanyRegisterSetOperation.Delete, Result = result }),
            CancellationToken.None);

        code.ShouldBe(1);
    }

    [Fact]
    public void TheLinePrefix_IsFixed()
    {
        CompanyRegisterSetLine.Prefix.ShouldBe("JBL_COMPANY_REGISTER_SET ");
    }

    private static JsonElement SingleRecord(StringWriter stdout)
    {
        var line = stdout.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        line.ShouldStartWith(CompanyRegisterSetLine.Prefix);
        using var json = JsonDocument.Parse(line[CompanyRegisterSetLine.Prefix.Length..]);
        return json.RootElement.Clone();
    }

    private sealed class ClosedPipe : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override Task WriteLineAsync(string? value) => throw new IOException("Broken pipe");
    }
}
