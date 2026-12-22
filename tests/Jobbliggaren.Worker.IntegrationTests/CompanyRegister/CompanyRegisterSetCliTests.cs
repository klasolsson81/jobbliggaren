using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Shouldly;
using static Jobbliggaren.Worker.IntegrationTests.CompanyRegister.CompanyRegisterSetLab;

namespace Jobbliggaren.Worker.IntegrationTests.CompanyRegister;

/// <summary>
/// The three company-register set modes as processes (#2403, ADR 0198; K8): the real
/// <c>Jobbliggaren.Migrate</c> CLI, started with the environment the procedure gives it, against real
/// Postgres, for both kinds of set. This is the level at which "one line on stdout, nothing on stderr"
/// can be measured.
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public sealed class CompanyRegisterSetCliTests(WorkerTestFixture fixture) : IDisposable
{
    private const string Prefix = "JBL_COMPANY_REGISTER_SET ";
    private const string Forms = "legal-forms-21-22";
    private const string Estates = "org-nr-beginning-with-1";

    private readonly CompanyRegisterSetLab _lab = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The procedure's own text of an instant, written out here so that the process is held to it.
    private static string AsText(DateTimeOffset instant) =>
        instant.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture);

    public void Dispose() => _lab.Dispose();

    [Fact]
    public async Task ExportMeasureDeleteMeasure_EachPrintsOneLineAndNothingElse_AndTheSetIsGone()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.PathFor("set");
        var stamp = AsText(T0);

        var export = await InvokeAsync(
            "export-company-register-set",
            Forms,
            ("COMPANY_REGISTER_SET_STAMP", stamp),
            ("COMPANY_REGISTER_SET_EXPECTED_COUNT", "5"),
            ("COMPANY_REGISTER_SET_PATH", path));
        var exported = Record(export, exitCode: 0);
        exported.GetProperty("result").GetString().ShouldBe("Exported");
        exported.GetProperty("setSize").GetInt32().ShouldBe(5);
        exported.GetProperty("stamp").GetString().ShouldBe(stamp);
        CompanyRegisterSet.Read(path, 5, CompanyRegisterSetKind.LegalForms21And22).Set.ShouldNotBeNull();

        var measure = await InvokeAsync(
            "measure-company-register-set",
            Forms,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "5"),
            ("COMPANY_REGISTER_SET_NOT_SYNCED_AFTER", stamp));
        var measured = Record(measure, exitCode: 0);
        measured.GetProperty("result").GetString().ShouldBe("Measured");
        measured.GetProperty("matched").GetInt64().ShouldBe(5);
        measured.GetProperty("matchedDeregistered").GetInt64().ShouldBe(5);
        measured.GetProperty("syncedAfterCutoff").GetInt64().ShouldBe(0);

        var delete = await InvokeAsync(
            "delete-company-register-set",
            Forms,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "5"),
            ("COMPANY_REGISTER_SET_EXPECTED_COUNT", "5"),
            ("COMPANY_REGISTER_SET_NOT_SYNCED_AFTER", stamp));
        var deleted = Record(delete, exitCode: 0);
        deleted.GetProperty("result").GetString().ShouldBe("Deleted");
        deleted.GetProperty("rowsDeleted").GetInt64().ShouldBe(5);
        deleted.GetProperty("vacuumed").GetBoolean().ShouldBeTrue();

        var remeasure = await InvokeAsync(
            "measure-company-register-set",
            Forms,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "5"));
        var remeasured = Record(remeasure, exitCode: 0);
        remeasured.GetProperty("matched").GetInt64().ShouldBe(0);
        remeasured.TryGetProperty("syncedAfterCutoff", out _).ShouldBeFalse();
        remeasured.TryGetProperty("notSyncedAfter", out _).ShouldBeFalse();

        (await _lab.CountWhereOrgNrInAsync("company_register", runs.Kept, Ct)).ShouldBe(3);
        (await _lab.ReadDeletionAuditRowsAsync(Ct)).Count.ShouldBe(1);
        foreach (var run in new[] { export, measure, delete, remeasure })
        {
            foreach (var orgNr in runs.Dropped.Concat(runs.Kept))
                (run.StandardOutput + run.StandardError).ShouldNotContain(orgNr);
        }
    }

    // No default: a deletion that is not told how many rows to expect does not open a connection.
    [Fact]
    public async Task Delete_WithoutTheExpectedCount_ExitsThree_AsInvalidInput_AndDeletesNothing()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        var run = await InvokeAsync(
            "delete-company-register-set",
            Forms,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "5"),
            ("COMPANY_REGISTER_SET_NOT_SYNCED_AFTER", AsText(T0)));

        var record = Record(run, exitCode: 3);
        record.GetProperty("operation").GetString().ShouldBe("Delete");
        record.GetProperty("result").GetString().ShouldBe("Refused");
        record.GetProperty("reason").GetString().ShouldBe(CompanyRegisterSetRefusal.InvalidInput);
        record.GetProperty("input").GetString().ShouldBe("COMPANY_REGISTER_SET_EXPECTED_COUNT");
        (await _lab.ReadRegisterAsync(Ct)).ShouldBe(before);
        (await _lab.ReadDeletionAuditRowsAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ARefusedDelete_ExitsThree()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        var run = await InvokeAsync(
            "delete-company-register-set",
            Forms,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "5"),
            ("COMPANY_REGISTER_SET_EXPECTED_COUNT", "6"),
            ("COMPANY_REGISTER_SET_NOT_SYNCED_AFTER", AsText(T0)));

        var record = Record(run, exitCode: 3);
        record.GetProperty("reason").GetString().ShouldBe(CompanyRegisterSetRefusal.CountDiffersFromExpected);
        (await _lab.CountWhereOrgNrInAsync("company_register", runs.Dropped, Ct)).ShouldBe(5);
    }

    [Fact]
    public async Task TheEstatesRound_ExportMeasureDeleteMeasure_EachPrintsOneLine_AndOnlyTheSetIsGone()
    {
        await _lab.ResetAsync(Ct);
        var estates = BeginningWith1s(1, 4);
        var redelivered = BeginningWith1s(500_000, 3);
        var others = OrgNrs(1, 5);
        await _lab.SeedEstatesAsync(estates, redelivered, others, Ct);
        var path = _lab.PathFor("estates");
        var cutoff = AsText(T0);

        var export = await InvokeAsync(
            "export-company-register-set",
            Estates,
            ("COMPANY_REGISTER_SET_NOT_SYNCED_AFTER", cutoff),
            ("COMPANY_REGISTER_SET_EXPECTED_COUNT", "4"),
            ("COMPANY_REGISTER_SET_PATH", path));
        var exported = Record(export, exitCode: 0, Estates);
        exported.GetProperty("result").GetString().ShouldBe("Exported");
        exported.GetProperty("selected").GetInt64().ShouldBe(4);
        exported.GetProperty("notSyncedAfter").GetString().ShouldBe(cutoff);
        exported.GetProperty("latestSyncedAt").GetString().ShouldBe(AsText(T1));
        exported.TryGetProperty("stamp", out _).ShouldBeFalse();

        var measure = await InvokeAsync(
            "measure-company-register-set",
            Estates,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "4"),
            ("COMPANY_REGISTER_SET_NOT_SYNCED_AFTER", cutoff));
        var measured = Record(measure, exitCode: 0, Estates);
        measured.GetProperty("matched").GetInt64().ShouldBe(4);
        measured.GetProperty("beginningWith1OutsideSet").GetInt64().ShouldBe(3);

        var delete = await InvokeAsync(
            "delete-company-register-set",
            Estates,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "4"),
            ("COMPANY_REGISTER_SET_EXPECTED_COUNT", "4"),
            ("COMPANY_REGISTER_SET_NOT_SYNCED_AFTER", cutoff));
        Record(delete, exitCode: 0, Estates).GetProperty("rowsDeleted").GetInt64().ShouldBe(4);

        var remeasure = await InvokeAsync(
            "measure-company-register-set",
            Estates,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "4"));
        var remeasured = Record(remeasure, exitCode: 0, Estates);
        remeasured.GetProperty("matched").GetInt64().ShouldBe(0);
        remeasured.GetProperty("beginningWith1OutsideSet").GetInt64().ShouldBe(3);

        (await _lab.CountWhereOrgNrInAsync("company_register", estates, Ct)).ShouldBe(0);
        (await _lab.CountWhereOrgNrInAsync("company_register", redelivered, Ct)).ShouldBe(3);
        (await _lab.CountWhereOrgNrInAsync("company_register", others, Ct)).ShouldBe(5);
        foreach (var run in new[] { export, measure, delete, remeasure })
        {
            foreach (var orgNr in estates.Concat(redelivered).Concat(others))
                (run.StandardOutput + run.StandardError).ShouldNotContain(orgNr);
        }
    }

    // K8: without the kind no mode runs, and the line names the variable and carries no kind.
    [Theory]
    [InlineData(null)]
    [InlineData("estates")]
    public async Task AMissingOrUnknownKind_ExitsThree_AsInvalidInput_AndDeletesNothing(string? kind)
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        var run = await InvokeAsync(
            "delete-company-register-set",
            kind,
            ("COMPANY_REGISTER_SET_PATH", path),
            ("COMPANY_REGISTER_SET_SIZE", "5"),
            ("COMPANY_REGISTER_SET_EXPECTED_COUNT", "5"),
            ("COMPANY_REGISTER_SET_NOT_SYNCED_AFTER", AsText(T0)));

        var record = Record(run, exitCode: 3, kind: null);
        record.GetProperty("reason").GetString().ShouldBe(CompanyRegisterSetRefusal.InvalidInput);
        record.GetProperty("input").GetString().ShouldBe("COMPANY_REGISTER_SET_KIND");
        (await _lab.ReadRegisterAsync(Ct)).ShouldBe(before);
        (await _lab.ReadDeletionAuditRowsAsync(Ct)).ShouldBeEmpty();
    }

    private static JsonElement Record(CliRun run, int exitCode, string? kind = Forms)
    {
        run.ExitCode.ShouldBe(exitCode, run.StandardOutput);
        run.StandardError.ShouldBeEmpty();
        var line = run.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        line.ShouldStartWith(Prefix);
        run.StandardOutput.ShouldNotContain("Exception");
        using var json = JsonDocument.Parse(line[Prefix.Length..]);
        var record = json.RootElement.Clone();
        // K8: every line names its kind, except a refusal of the kind itself.
        if (kind is null)
            record.TryGetProperty("kind", out _).ShouldBeFalse();
        else
            record.GetProperty("kind").GetString().ShouldBe(kind);
        return record;
    }

    private async Task<CliRun> InvokeAsync(string mode, string? kind, params (string Key, string Value)[] variables)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "migrate-cli");
        var assembly = Path.Combine(directory, "Jobbliggaren.Migrate.dll");
        File.Exists(assembly).ShouldBeTrue("The project dependency must copy the real CLI runtime.");

        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(assembly);
        start.ArgumentList.Add(mode);
        foreach (var key in start.Environment.Keys
                     .Where(key => key.StartsWith("MIGRATE_", StringComparison.Ordinal)
                         || key.StartsWith("COMPANY_REGISTER_SET_", StringComparison.Ordinal))
                     .ToArray())
        {
            start.Environment.Remove(key);
        }

        start.Environment["MIGRATE_APP_CONNECTION_STRING"] = _lab.ConnectionString;
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        if (kind is not null)
            start.Environment["COMPANY_REGISTER_SET_KIND"] = kind;
        foreach (var (key, value) in variables)
            start.Environment[key] = value;

        using var process = Process.Start(start).ShouldNotBeNull();
        var stdout = process.StandardOutput.ReadToEndAsync(Ct);
        var stderr = process.StandardError.ReadToEndAsync(Ct);
        try
        {
            await process.WaitForExitAsync(Ct);
            return new CliRun(process.ExitCode, await stdout, await stderr);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    private sealed record CliRun(int ExitCode, string StandardOutput, string StandardError);
}
