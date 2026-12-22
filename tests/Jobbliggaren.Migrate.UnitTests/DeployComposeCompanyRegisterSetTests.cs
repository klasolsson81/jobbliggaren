using Jobbliggaren.TestSupport;
using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// Pins the shape of the <c>company-register-set</c> compose service (#2403, ADR 0198 Amendment
/// 2026-12-15 (2)). It is handed a file that is treated as personal data and can delete rows, so what
/// it may reach, mount and be told in advance is part of the design.
/// </summary>
public class DeployComposeCompanyRegisterSetTests
{
    private const string ComposePath = "deploy/docker-compose.yml";
    private const string Service = "company-register-set";
    private const string OwnNetwork = "register-set-postgres";

    private static readonly ComposeFile Compose = new(ComposePath);

    private static IReadOnlyList<string> Block => Compose.ServiceBlock(Service);

    [Fact]
    public void Service_HasExactlyTheseSettings()
    {
        // The exact set, so that a `depends_on` (which would start another service), a `ports` or a
        // `container_name` cannot arrive unnoticed.
        ComposeFile.Keys(Block).Order(StringComparer.Ordinal).ShouldBe(
        [
            "command", "environment", "image", "logging", "mem_limit", "memswap_limit", "networks",
            "profiles", "pull_policy", "read_only", "restart", "security_opt", "tmpfs", "ulimits", "volumes",
        ]);
    }

    [Fact]
    public void Service_IsAnOperationsOneShotOnTheReleasesMigrateImage_ThatMeasuresUnlessToldOtherwise()
    {
        ComposeFile.ServiceSetting(Block, "profiles").ShouldBe("[\"ops\"]");
        ComposeFile.ServiceSetting(Block, "restart").ShouldBe("\"no\"");
        ComposeFile.ServiceSetting(Block, "command").ShouldBe($"[\"{CompanyRegisterSetModes.Measure}\"]");
        ComposeFile.ServiceSetting(Block, "image").ShouldBe("ghcr.io/klasolsson81/jobbliggaren-migrate:applied");
        ComposeFile.ServiceSetting(Block, "pull_policy").ShouldBe("never");
        ComposeFile.ListUnder(Block, "security_opt").ShouldBe(["no-new-privileges:true"]);
    }

    [Fact]
    public void Service_MountsOneSetFileReadOnly_AndNothingElse()
    {
        ComposeMounts.Of(Block).ShouldHaveSingleItem().ShouldBe(
        [
            "type: bind",
            "source: /run/jobbliggaren/company-register-set/company-register.set",
            "target: /run/company-register-set/company-register.set",
            "read_only: true",
            "bind:",
            // Without it a missing file is created as an empty DIRECTORY of that name.
            "create_host_path: false",
        ]);
    }

    [Fact]
    public void Service_EnvironmentIsTheAppConnectionAlone_AndStatesNoValueOfARun()
    {
        // No COMPANY_REGISTER_SET_* value, here or in the anchor: a count or a cutoff left in the file
        // would be one the next run deletes by.
        ComposeMounts.SettingsUnder(Block, "environment").ShouldBe(
        [
            "<<: *migrate-app-connection",
            "DOTNET_EnableDiagnostics: \"0\"",
        ]);
        Compose.Preamble.ShouldNotContain(l => l.Contains("COMPANY_REGISTER_SET_", StringComparison.Ordinal));
    }

    [Fact]
    public void Service_CanLeaveNoFileAndNoCoreBehind_AndIsBounded()
    {
        ComposeFile.ServiceSetting(Block, "read_only").ShouldBe("true");
        ComposeFile.ListUnder(Block, "tmpfs").ShouldBe(["/tmp:size=16m"]);
        ComposeMounts.SettingsUnder(Block, "ulimits").ShouldBe(["core: 0"]);

        var memory = ComposeFile.ServiceSetting(Block, "mem_limit");
        memory.ShouldNotBeNull();
        ComposeFile.Mebibytes(memory).ShouldBeGreaterThan(0);
        ComposeFile.ServiceSetting(Block, "memswap_limit").ShouldBe(memory);
    }

    [Fact]
    public void Service_ReachesOnlyItsOwnInternalNetwork_WhoseOtherMemberIsPostgres()
    {
        ComposeFile.ServiceSetting(Block, "networks").ShouldBe($"[{OwnNetwork}]");

        var network = Compose.ServiceBlock(OwnNetwork);
        ComposeFile.Setting(network, "internal").ShouldBe("true");
        ComposeFile.Setting(network, "com.docker.network.bridge.name").ShouldBe("br-jp-15");

        ComposeMounts.ServiceNames(ComposePath)
            .Where(name => ComposeMounts.NetworksOf(Compose, name).Contains(OwnNetwork))
            .Order(StringComparer.Ordinal)
            .ShouldBe([Service, "postgres"]);
    }
}
