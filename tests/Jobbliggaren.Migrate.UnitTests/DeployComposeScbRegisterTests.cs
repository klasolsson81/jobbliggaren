using System.Text.RegularExpressions;
using Jobbliggaren.TestSupport;
using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// #2403 (ADR 0198 D8) — the deploy stack CAN run the SCB register sync, and does not until the box's own <c>.env</c>
/// says so: a merge deploys itself, so what these pin is that the released file alone changes nothing. The key is the
/// worker's alone. api gets two values that are not secrets, for the admin card, and no <c>ScbRegister__</c> key.
/// The worker-only mount itself is pinned by <see cref="DeployComposeDmarcMailboxTests"/>.
/// </summary>
public class DeployComposeScbRegisterTests
{
    private const string ComposePath = "deploy/docker-compose.yml";
    private const string KeyFile = "ScbRegister__ApiKey";
    private const string Target = "/run/worker-secrets";

    private static readonly string[] WorkerLines =
    [
        "ScbRegister__Enabled: ${SCB_REGISTER_ENABLED:-false}",
        "ScbRegister__ApiKey_FILE: ${SCB_REGISTER_API_KEY_FILE:-}",
    ];

    private static readonly string[] ApiLines =
    [
        "CompanyRegisterObservation__SyncEnabled: ${SCB_REGISTER_ENABLED:-false}",
        "CompanyRegisterObservation__KeyExpiresAt: ${SCB_REGISTER_KEY_EXPIRES_AT:-}",
    ];

    private static readonly Regex Register =
        new("scb|companyregister", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string[] Read(string relativePath) =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, relativePath));

    private static string[] RegisterLines(IEnumerable<string> lines) =>
        [.. lines.Where(l => !l.TrimStart().StartsWith('#')).Where(l => Register.IsMatch(l)).Select(l => l.Trim())];

    [Fact]
    public void TheWorker_GetsTheSwitchOffAndABlankPointer_AndNothingElse() =>
        // Exactly these two: a third key (a cadence, a host, a floor) is configuration only a commit may change, and the
        // admin card's overdue limit rests on the shipped cadence.
        RegisterLines(new ComposeFile(ComposePath).ServiceBlock("worker")).ShouldBe(WorkerLines);

    [Fact]
    public void TheWorker_RunsWithoutADiagnosticsPipe() =>
        new ComposeFile(ComposePath).ServiceBlock("worker").Select(l => l.Trim())
            .ShouldContain("DOTNET_EnableDiagnostics: \"0\"");

    [Fact]
    public void TheApi_GetsTheSwitchAndTheExpiryDate_AndNoScbRegisterKey() =>
        RegisterLines(new ComposeFile(ComposePath).ServiceBlock("api")).ShouldBe(ApiLines);

    [Fact]
    public void NoOtherServiceAndNoAnchor_CarriesARegisterSetting() =>
        // The whole file, the x-* anchors included: an anchor both hosts merge would hand api the key's pointer.
        RegisterLines(Read(ComposePath)).ShouldBe([.. ApiLines, .. WorkerLines], ignoreOrder: true);

    [Fact]
    public void TheEnvExample_OffersTheThreeLinesCommentedOut_AndStatesNoDate()
    {
        var lines = Read("deploy/.env.example").Select(l => l.Trim()).ToArray();

        lines.ShouldContain($"#SCB_REGISTER_API_KEY_FILE={Target}/{KeyFile}");
        lines.ShouldContain("#SCB_REGISTER_KEY_EXPIRES_AT=");
        lines.ShouldContain("#SCB_REGISTER_ENABLED=true");
        lines.ShouldNotContain(l => l.StartsWith("SCB_REGISTER", StringComparison.Ordinal));
    }

    [Fact]
    public void TheInjectionScript_NamesTheSameFileAndTheSameVariables()
    {
        var script = string.Join('\n', Read("deploy/systemd/jobbliggaren-inject-secrets.sh"));

        script.ShouldContain($"readonly SCB_REGISTER_API_KEY=\"{KeyFile}\"\n");
        script.ShouldContain("env_value SCB_REGISTER_API_KEY_FILE");
        script.ShouldContain("env_value SCB_REGISTER_ENABLED");
        script.ShouldContain("inject_scb_register_key\n");
    }
}
