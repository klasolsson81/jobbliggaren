using Jobbliggaren.TestSupport;
using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// Pins the shape of the <c>cv-import-replay</c> compose service (#2365, ADR 0197). The service is
/// handed the master key and decrypts stored originals, so what it may reach, mount and leave behind is
/// part of the design and not of the YAML's taste: each property here is a condition of
/// security-auditor's on the replay, and a change to any of them is a change she reviews.
/// </summary>
public class DeployComposeCvImportReplayTests
{
    private const string ComposePath = "deploy/docker-compose.yml";
    private const string Service = "cv-import-replay";
    private const string OpsNetwork = "rewrap-postgres";
    private const string SecretsDirectory = "/run/jobbliggaren/secrets/";
    private const string MountedDirectory = "/run/app-secrets/";

    private static readonly string[] MasterKeyFiles =
        ["FieldEncryption__LocalMasterKeyBase64", "FieldEncryption__LocalMasterKeyId"];

    private static readonly ComposeFile Compose = new(ComposePath);

    private static IReadOnlyList<string> Block => Compose.ServiceBlock(Service);

    [Fact]
    public void Service_HasExactlyTheseSettings()
    {
        // The exact set, so that a `depends_on` (which would start another service), a `ports`, a
        // `container_name` or any further mount or capability cannot arrive unnoticed.
        ComposeFile.Keys(Block).Order(StringComparer.Ordinal).ShouldBe(
        [
            "command", "cpus", "environment", "image", "logging", "mem_limit", "memswap_limit", "networks",
            "profiles", "pull_policy", "read_only", "restart", "security_opt", "tmpfs", "ulimits", "volumes",
        ]);
    }

    [Fact]
    public void Service_IsAnOperationsOneShotOnTheReleasesMigrateImage()
    {
        ComposeFile.ServiceSetting(Block, "profiles").ShouldBe("[\"ops\"]");
        ComposeFile.ServiceSetting(Block, "restart").ShouldBe("\"no\"");
        ComposeFile.ServiceSetting(Block, "command").ShouldBe($"[\"{CvImportReplayMode.Name}\"]");
        ComposeFile.ServiceSetting(Block, "image").ShouldBe("ghcr.io/klasolsson81/jobbliggaren-migrate:applied");
        ComposeFile.ServiceSetting(Block, "pull_policy").ShouldBe("never");
        ComposeFile.ListUnder(Block, "security_opt").ShouldBe(["no-new-privileges:true"]);
    }

    [Fact]
    public void Service_MountsTheTwoMasterKeyFilesReadOnly_AndNothingElse()
    {
        var mounts = ComposeMounts.Of(Block);

        mounts.Count.ShouldBe(MasterKeyFiles.Length);
        foreach (var (mount, file) in mounts.Zip(MasterKeyFiles))
        {
            // A single file each, never the secrets directory: the three peppers stay outside.
            mount.ShouldBe(
            [
                "type: bind",
                $"source: {SecretsDirectory}{file}",
                $"target: {MountedDirectory}{file}",
                "read_only: true",
                "bind:",
                // Without it a missing source is created as a DIRECTORY named like the key file.
                "create_host_path: false",
            ]);
        }

        string.Join('\n', Block).ShouldNotContain("*app-secrets");
    }

    [Fact]
    public void Service_EnvironmentIsTheAppConnectionTheMasterKeyPointersAndNothingThatDumps()
    {
        EnvironmentEntries(Block).ShouldBe(
        [
            "<<: *migrate-app-connection",
            "FieldEncryption__Provider: Local",
            $"FieldEncryption__LocalMasterKeyBase64_FILE: {MountedDirectory}{MasterKeyFiles[0]}",
            $"FieldEncryption__LocalMasterKeyId_FILE: {MountedDirectory}{MasterKeyFiles[1]}",
            "DOTNET_EnableDiagnostics: \"0\"",
        ]);

        // A dump of this process would hold the master key and several users' documents. The two
        // settings are named in a comment, so the entries are what is read.
        EnvironmentEntries(Block).ShouldNotContain(e => e.StartsWith("DOTNET_DbgEnableMiniDump", StringComparison.Ordinal));
        EnvironmentEntries(Block).ShouldNotContain(e => e.StartsWith("DOTNET_EnableCrashReport", StringComparison.Ordinal));
    }

    [Fact]
    public void Service_CanLeaveNoFileAndNoCoreBehind_AndIsBounded()
    {
        ComposeFile.ServiceSetting(Block, "read_only").ShouldBe("true");
        ComposeFile.ListUnder(Block, "tmpfs").ShouldBe(["/tmp:size=16m"]);
        SettingsUnder(Block, "ulimits").ShouldBe(["core: 0"]);

        var memory = ComposeFile.ServiceSetting(Block, "mem_limit");
        memory.ShouldNotBeNull();
        ComposeFile.Mebibytes(memory).ShouldBeGreaterThan(0);
        // Equal, so the process is never paged out with the master key in it.
        ComposeFile.ServiceSetting(Block, "memswap_limit").ShouldBe(memory);
        // The per-file time limit is cooperative; this is what bounds a file that ignores it.
        ComposeFile.ServiceSetting(Block, "cpus").ShouldBe("1.0");
    }

    [Fact]
    public void Service_ReachesOnlyTheInternalOperationsNetwork_WhoseMembersArePinned()
    {
        ComposeFile.ServiceSetting(Block, "networks").ShouldBe($"[{OpsNetwork}]");

        var network = Compose.ServiceBlock(OpsNetwork);
        ComposeFile.Setting(network, "internal").ShouldBe("true");
        ComposeFile.Setting(network, "com.docker.network.bridge.name").ShouldBe("br-jp-5");

        // A fourth member would be able to reach, or be reached by, a process that holds the master key.
        ComposeMounts.ServiceNames(ComposePath)
            .Where(name => NetworksOf(name).Contains(OpsNetwork))
            .Order(StringComparer.Ordinal)
            .ShouldBe([Service, "migrate-rewrap", "postgres"]);
    }

    [Fact]
    public void TheSchemaService_StaysWithoutAnyMountAndWithoutTheMasterKey()
    {
        // `migrate` runs on every `up`. It gets no crypto material: the replay is a sibling service
        // precisely so that this stays true.
        var migrate = Compose.ServiceBlock("migrate");

        ComposeMounts.Of(migrate).ShouldBeEmpty();
        string.Join('\n', migrate.Where(l => !l.TrimStart().StartsWith('#'))).ShouldNotContain("FieldEncryption");
    }

    private static List<string> NetworksOf(string service)
    {
        var inline = ComposeFile.ServiceSetting(Compose.ServiceBlock(service), "networks");
        inline.ShouldNotBeNull($"`{service}` declares its networks inline; if that changed, this pin must be rewritten.");
        inline.ShouldStartWith("[");
        return [.. inline.Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }

    private static List<string> EnvironmentEntries(IReadOnlyList<string> block) => SettingsUnder(block, "environment");

    /// <summary>The `key: value` lines directly under a mapping key of the service, comments skipped.</summary>
    private static List<string> SettingsUnder(IReadOnlyList<string> block, string key)
    {
        var lines = block.Where(l => !l.TrimStart().StartsWith('#') && !string.IsNullOrWhiteSpace(l)).ToList();
        var at = lines.FindIndex(l => l.Trim() == $"{key}:");
        at.ShouldBeGreaterThan(-1);

        var keyIndent = lines[at].Length - lines[at].TrimStart().Length;
        return [.. lines
            .Skip(at + 1)
            .TakeWhile(l => l.Length - l.TrimStart().Length > keyIndent)
            .Select(l => l.Trim())];
    }
}
