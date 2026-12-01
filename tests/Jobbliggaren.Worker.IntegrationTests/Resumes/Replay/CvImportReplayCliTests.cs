using System.Diagnostics;
using System.Text.Json;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.Resumes.Replay;

/// <summary>
/// The <c>replay-cv-import</c> mode as a process: the real <c>Jobbliggaren.Migrate</c> CLI, started with
/// the environment the compose service gives it, against real Postgres. This is the level at which
/// "one line on stdout, nothing on stderr" can be measured at all: the process's two streams are what
/// the box's log driver would keep.
/// </summary>
[Collection(CvImportReplayFixtureGroup.Name)]
[Trait("Category", "SmokeTest")]
public sealed class CvImportReplayCliTests(WorkerTestFixture fixture) : IAsyncDisposable
{
    private readonly CvImportReplayLab _lab = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _lab.DisposeAsync();

    [Fact]
    public async Task ARun_PrintsOneRecordLineAndNothingElse_AndLeavesTwoAuditRows()
    {
        await _lab.ResetAsync(Ct);
        var owner = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < CvImportReplayPolicy.Floor; i++)
            await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        var flagged = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(flagged, CvImportReplayLab.CvWithPersonnummer, Ct, acknowledgePersonnummer: true);
        // DECLARED UNREACHABLE: no writer in src/ alters a sealed envelope after it is stored. The byte is
        // flipped by hand, and this asserts only that an envelope that fails its authentication is
        // counted and that nothing about the failure is printed.
        var corrupted = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(corrupted, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.ExecuteAsync(
            "UPDATE resume_files SET content = set_byte(content, 20, get_byte(content, 20) # 1) WHERE job_seeker_id = {0}",
            Ct, corrupted.Id.Value);
        var keysBefore = await _lab.CountAsync("user_data_keys", Ct);

        var run = await InvokeAsync(commit: "D93236624");

        run.ExitCode.ShouldBe(0);
        run.StandardError.ShouldBeEmpty();
        var line = run.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        line.ShouldStartWith(CvImportReplayLine.Prefix);
        using var json = JsonDocument.Parse(line[CvImportReplayLine.Prefix.Length..]);
        var record = json.RootElement;
        record.GetProperty("result").GetString().ShouldBe("Completed");
        record.GetProperty("statedReleaseCommit").GetString().ShouldBe("d93236624");
        record.GetProperty("cutoff").GetDateTimeOffset().ShouldBe(CvImportReplayPolicy.Cutoff);
        var totals = record.GetProperty("totals");
        totals.GetProperty("cohort").GetInt32().ShouldBe(12);
        totals.GetProperty("excludedPnrFlagged").GetInt32().ShouldBe(1);
        totals.GetProperty("eligible").GetInt32().ShouldBe(11);
        totals.GetProperty("processed").GetInt32().ShouldBe(10);
        totals.GetProperty("failedOpen").GetInt32().ShouldBe(1);
        totals.GetProperty("skillsSection").GetProperty("readResolved").GetInt32().ShouldBe(10);

        var everything = run.StandardOutput + run.StandardError;
        everything.ShouldNotContain(CvImportReplayLab.Sentinel);
        everything.ShouldNotContain(CvImportReplayLab.SyntheticPersonnummer);
        everything.ShouldNotContain("Exception");

        (await _lab.ReplayAuditRowsAsync(Ct)).Select(row => row.EventType).ShouldBe(
            [CvImportReplayStarted.EventTypeName, CvImportReplayCompleted.EventTypeName]);
        (await _lab.CountAsync("user_data_keys", Ct)).ShouldBe(keysBefore);

        // The compose service's memory limit is 1024 MiB. With the indexes loaded and these small files
        // read, the process sits under half of it.
        run.PeakWorkingSetBytes.ShouldBeGreaterThan(0);
        (run.PeakWorkingSetBytes / (1024 * 1024)).ShouldBeLessThan(512);
    }

    [Fact]
    public async Task ARunBelowTheFloor_ExitsZero_PrintsNoTotal_AndLeavesTwoAuditRows()
    {
        await _lab.ResetAsync(Ct);
        var owner = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < CvImportReplayPolicy.Floor - 1; i++)
            await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);

        var run = await InvokeAsync(commit: "d93236624");

        run.ExitCode.ShouldBe(0);
        run.StandardError.ShouldBeEmpty();
        var line = run.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        using var json = JsonDocument.Parse(line[CvImportReplayLine.Prefix.Length..]);
        json.RootElement.GetProperty("result").GetString().ShouldBe("BelowFloor");
        json.RootElement.GetProperty("totals").ValueKind.ShouldBe(JsonValueKind.Null);
        (await _lab.ReplayAuditRowsAsync(Ct)).Select(row => row.EventType).ShouldBe(
            [CvImportReplayStarted.EventTypeName, CvImportReplayCompleted.EventTypeName]);
    }

    [Fact]
    public async Task AValueThatIsNoCommit_IsRefusedWithoutBeingEchoed_AndNothingIsRead()
    {
        await _lab.ResetAsync(Ct);
        const string notACommit = "d93236624; SENTINEL-NOT-A-COMMIT";

        var run = await InvokeAsync(commit: notACommit);

        run.ExitCode.ShouldBe(1);
        run.StandardError.ShouldBeEmpty();
        var line = run.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        using var json = JsonDocument.Parse(line[CvImportReplayLine.Prefix.Length..]);
        json.RootElement.GetProperty("result").GetString().ShouldBe("Failed");
        json.RootElement.GetProperty("failure").GetString().ShouldBe("System.FormatException");
        json.RootElement.GetProperty("statedReleaseCommit").ValueKind.ShouldBe(JsonValueKind.Null);
        json.RootElement.GetProperty("totals").ValueKind.ShouldBe(JsonValueKind.Null);
        run.StandardOutput.ShouldNotContain("SENTINEL-NOT-A-COMMIT");
        (await _lab.ReplayAuditRowsAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task WithoutTheMasterKey_TheRunIsRefusedBeforeItStarts()
    {
        await _lab.ResetAsync(Ct);

        var run = await InvokeAsync(commit: "d93236624", withMasterKey: false);

        run.ExitCode.ShouldBe(1);
        run.StandardError.ShouldBeEmpty();
        var line = run.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ShouldHaveSingleItem();
        using var json = JsonDocument.Parse(line[CvImportReplayLine.Prefix.Length..]);
        json.RootElement.GetProperty("result").GetString().ShouldBe("Failed");
        json.RootElement.GetProperty("failure").GetString().ShouldBe("System.InvalidOperationException");
        (await _lab.ReplayAuditRowsAsync(Ct)).ShouldBeEmpty();
    }

    private async Task<CliRun> InvokeAsync(string commit, bool withMasterKey = true)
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
        start.ArgumentList.Add("replay-cv-import");
        foreach (var key in start.Environment.Keys
                     .Where(key => key.StartsWith("MIGRATE_", StringComparison.Ordinal)
                         || key.StartsWith("FieldEncryption__", StringComparison.Ordinal)
                         || key.StartsWith("CV_REPLAY_", StringComparison.Ordinal))
                     .ToArray())
        {
            start.Environment.Remove(key);
        }

        start.Environment["MIGRATE_APP_CONNECTION_STRING"] = _lab.ConnectionString;
        start.Environment["CV_REPLAY_RELEASE_COMMIT"] = commit;
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        if (withMasterKey)
        {
            // Through the `_FILE` seam, as on the box. The file holds this fixture's test key, which is
            // public in the repo.
            var keyFile = Path.Combine(directory, "replay-test-master-key");
            await File.WriteAllTextAsync(keyFile, _lab.FieldEncryption.LocalMasterKeyBase64, Ct);
            start.Environment["FieldEncryption__Provider"] = "Local";
            start.Environment["FieldEncryption__LocalMasterKeyBase64_FILE"] = keyFile;
            start.Environment["FieldEncryption__LocalMasterKeyId"] = _lab.FieldEncryption.LocalMasterKeyId;
        }

        using var process = Process.Start(start).ShouldNotBeNull();
        var stdout = process.StandardOutput.ReadToEndAsync(Ct);
        var stderr = process.StandardError.ReadToEndAsync(Ct);
        long peak = 0;
        try
        {
            while (!process.HasExited)
            {
                try
                {
                    process.Refresh();
                    peak = Math.Max(peak, process.PeakWorkingSet64);
                }
                catch (InvalidOperationException)
                {
                    // The process exited between the check and the read.
                }

                await Task.Delay(100, Ct);
            }

            await process.WaitForExitAsync(Ct);
            return new CliRun(process.ExitCode, await stdout, await stderr, peak);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    private sealed record CliRun(int ExitCode, string StandardOutput, string StandardError, long PeakWorkingSetBytes);
}
