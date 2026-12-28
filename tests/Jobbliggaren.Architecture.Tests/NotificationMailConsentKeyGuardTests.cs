using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2413 (D11 T7, dotnet-architect F-V5) — which files may name the e-mail consent. The consent's keys are named by its
/// own record, mutator, specification, command, endpoint, profile read and two migrations; the carry-over stamp by its
/// record and the one migration that writes it; the specification by the mail gate, which only ever conjoins it, and by
/// the aggregate, which refuses a yes that would mail nothing (#1665). A bell, a scan, a count or a new sender cannot
/// start reading the consent, and nothing but the migration can write the carry-over stamp, without this test going red. A source scan over <c>src/</c> with comments stripped, in the form of
/// <see cref="NotificationFeedSwitchKeyGuardTests"/>. The model snapshots (<c>*.Designer.cs</c> and
/// <c>AppDbContextModelSnapshot.cs</c>) spell out every key of the jsonb and read nothing, so they are left out.
/// </summary>
public sealed class NotificationMailConsentKeyGuardTests
{
    private const string Domain = "Jobbliggaren.Domain/JobSeekers/";
    private const string Command = "Jobbliggaren.Application/JobSeekers/Commands/UpdateNotificationMailConsent/";
    private const string Migration =
        "Jobbliggaren.Infrastructure/Persistence/Migrations/20261215075944_AddNotificationMailConsentAndRetireMailPause.cs";
    // Ends the two consents that cannot stand without the e-mail consent; it reads that one and never writes it.
    private const string WithdrawalMigration =
        "Jobbliggaren.Infrastructure/Persistence/Migrations/20261227111443_WithdrawWatchMailConsentsWhileTheReportIsOff.cs";

    [Fact]
    public void Only_the_consents_own_files_name_the_mail_consent()
    {
        FilesMatching("NotificationMailConsent")
            .ShouldBe(
            [
                "Jobbliggaren.Api/Endpoints/MeEndpoints.cs",
                Command + "UpdateNotificationMailConsentCommand.cs",
                Command + "UpdateNotificationMailConsentCommandHandler.cs",
                "Jobbliggaren.Application/JobSeekers/Queries/GetMyProfile/JobSeekerProfileDto.cs",
                Domain + "JobSeeker.cs",
                Domain + "NotificationConsent.cs",
                Domain + "Preferences.cs",
                Migration,
                WithdrawalMigration,
            ]);
    }

    // The stamp records that the migration carried a consent over; a write anywhere else would forge that record.
    [Fact]
    public void Only_the_record_and_the_migration_name_the_carry_over_stamp()
    {
        FilesMatching(@"\bNotificationMailConsentCarriedOverAt\b").ShouldBe([Domain + "Preferences.cs", Migration]);

        var record = Code(Domain + "Preferences.cs");
        Regex.Count(record, @"\bNotificationMailConsentCarriedOverAt\b")
            .ShouldBe(1, "the record only declares the stamp");
        Regex.IsMatch(record, @"\bNotificationMailConsentCarriedOverAt\s*=\s*null\s*[,)]").ShouldBeTrue();
    }

    [Fact]
    public void Only_the_mail_gate_names_the_mail_consents_specification()
    {
        FilesMatching(@"\bNotificationConsent\.NotificationMail\b").ShouldBe([Domain + "JobSeeker.cs", Domain + "NotificationMail.cs"]);
    }

    // #1665 (K1): the Branschbevakning mail consent is named by its own files and the migration that only ends it, so no
    // other command, migration, backfill or nudge can set it, and nothing but the mail gate and the report's own section and job can read it.
    [Fact]
    public void Only_the_consents_own_files_name_the_criterion_ad_mail_consent()
    {
        const string CriterionCommand = "Jobbliggaren.Application/JobSeekers/Commands/UpdateCriterionAdMailConsent/";

        FilesMatching("CriterionAdMailConsent")
            .ShouldBe(
            [
                "Jobbliggaren.Api/Endpoints/MeEndpoints.cs",
                CriterionCommand + "UpdateCriterionAdMailConsentCommand.cs",
                CriterionCommand + "UpdateCriterionAdMailConsentCommandHandler.cs",
                "Jobbliggaren.Application/JobSeekers/Queries/GetMyProfile/JobSeekerProfileDto.cs",
                "Jobbliggaren.Application/PeriodicReport/CriterionReportSection.cs",
                "Jobbliggaren.Application/PeriodicReport/PeriodicReportJob.cs",
                Domain + "JobSeeker.cs",
                Domain + "NotificationConsent.cs",
                Domain + "Preferences.cs",
                WithdrawalMigration,
            ]);
        FilesMatching(@"\bCriterionAdMailConsent(Enabled|At|WithdrawnAt)\s*=[^=>]")
            .ShouldBe([Domain + "JobSeeker.cs", Domain + "Preferences.cs"]);
        // The second reads the section's sent rows, so that an ad it mailed is not mailed again as a match.
        FilesMatching(@"\bNotificationConsent\.CriterionAdMail\b")
            .ShouldBe(["Jobbliggaren.Application/PeriodicReport/AdsMailedFromWatches.cs", Domain + "NotificationMail.cs"]);
    }

    // #1665: the choices of Top and Good matches in the report. Their keys are written by JobSeeker alone, so no other
    // command, migration, backfill or nudge can turn one on; the e-mail consent's command reaches them only through the
    // aggregate.
    [Theory]
    [InlineData("TopMatchReportMail")]
    [InlineData("GoodMatchReportMail")]
    public void Only_the_choices_own_files_name_it(string choice)
    {
        var choiceCommand = $"Jobbliggaren.Application/JobSeekers/Commands/Update{choice}/";

        FilesMatching(choice).Where(path => !path.EndsWith($"_Add{choice}.cs", StringComparison.Ordinal))
            .ShouldBe(
            [
                "Jobbliggaren.Api/Endpoints/MeEndpoints.cs",
                choiceCommand + $"Update{choice}Command.cs",
                choiceCommand + $"Update{choice}CommandHandler.cs",
                "Jobbliggaren.Application/JobSeekers/Queries/GetMyProfile/JobSeekerProfileDto.cs",
                "Jobbliggaren.Application/PeriodicReport/MatchReportSection.cs",
                "Jobbliggaren.Application/PeriodicReport/PeriodicReportJob.cs",
                Domain + "JobSeeker.cs",
                Domain + "NotificationMail.cs",
                Domain + "Preferences.cs",
            ],
            ignoreOrder: true);
        FilesMatching($@"\b{choice}(Enabled|At|WithdrawnAt)\s*=[^=>]")
            .ShouldBe([Domain + "JobSeeker.cs", Domain + "Preferences.cs"]);
        FilesMatching($@"\bUpdate{choice}\(")
            .ShouldBe([choiceCommand + $"Update{choice}CommandHandler.cs", Domain + "JobSeeker.cs"]);
        FilesMatching(@"\bGrantNotificationMailConsentCoveringTheReport\(")
            .ShouldBe([Command + "UpdateNotificationMailConsentCommandHandler.cs", Domain + "JobSeeker.cs"]);
        Regex.Count(Code(Domain + "JobSeeker.cs"), $@"\b{choice}At\s*=[^=>]")
            .ShouldBe(1, "one place in the aggregate writes the keys");
    }

    // A scan or a bell that applied a gate would read the consent through it without naming it.
    [Fact]
    public void Only_the_two_mail_jobs_use_a_mail_gate()
    {
        FilesMatching(@"\bNotificationMail\.(TopMatch|TopMatchReport|StrongMatchReport|GoodMatchReport|FollowedCompany|CriterionAds)\b").ShouldBe(
            [
                "Jobbliggaren.Application/Matching/Jobs/BackgroundMatching/TopMatchMailDispatcher.cs",
                "Jobbliggaren.Application/PeriodicReport/CriterionReportSection.cs",
                "Jobbliggaren.Application/PeriodicReport/FollowedCompanyReportSection.cs",
                "Jobbliggaren.Application/PeriodicReport/MatchReportSection.cs",
                "Jobbliggaren.Application/PeriodicReport/PeriodicReportJob.cs",
            ]);
    }

    // Every gate conjoins the consent in both forms; nothing negates or disjoins it.
    [Fact]
    public void The_mail_consent_is_only_ever_conjoined()
    {
        var gate = Code(Domain + "NotificationMail.cs");
        Regex.IsMatch(gate, @"\.Where\(\s*MailConsent\.Criteria\s*\)").ShouldBeTrue("positive control: the query form");
        Regex.IsMatch(gate, @"&&\s*MailConsent\.IsSatisfiedBy\(").ShouldBeTrue("positive control: the instance form");

        const string Consent = @"(NotificationConsent\.NotificationMail|\bMailConsent)\b";
        FilesMatching($@"!\s*\(?\s*{Consent}").ShouldBeEmpty();
        FilesMatching($@"\bNot\(\s*{Consent}").ShouldBeEmpty();
        FilesMatching($@"{Consent}\.IsSatisfiedBy\([^()]*\)\s*(==|!=)").ShouldBeEmpty();
        FilesMatching($@"\|\|\s*\(?\s*{Consent}|{Consent}[^;\n]*\|\|").ShouldBeEmpty();
    }

    // A row restored from an older backup may still carry a retired key, so a retired name is never reused.
    [Fact]
    public void No_file_outside_the_migrations_names_a_retired_preferences_key() =>
        FilesMatching(@"\b(EmailNotifications|WeeklySummary|NotificationMailOffAt)\b")
            .Where(path => !path.StartsWith("Jobbliggaren.Infrastructure/Persistence/Migrations/", StringComparison.Ordinal))
            .ShouldBeEmpty();

    private static string Code(string relativePath)
    {
        var path = Path.Combine(SrcRoot(), relativePath);
        File.Exists(path).ShouldBeTrue($"not found: {path}");
        return StripComments(File.ReadAllText(path));
    }

    private static List<string> FilesMatching(string pattern)
    {
        var srcRoot = SrcRoot();
        Directory.Exists(srcRoot).ShouldBeTrue($"src root not found: {srcRoot}");

        return Directory
            .EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path) && !IsModelSnapshot(path))
            .Select(path => (Path: path, Code: StripComments(File.ReadAllText(path))))
            .Where(file => Regex.IsMatch(file.Code, pattern))
            .Select(file => Path.GetRelativePath(srcRoot, file.Path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsModelSnapshot(string path) =>
        path.EndsWith(".Designer.cs", StringComparison.Ordinal)
        || path.EndsWith($"{Path.DirectorySeparatorChar}AppDbContextModelSnapshot.cs", StringComparison.Ordinal);

    private static string StripComments(string code) =>
        Regex.Replace(code, @"//[^\n]*|/\*[\s\S]*?\*/", string.Empty);

    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    private static string SrcRoot() => Path.Combine(RepoRoot(), "src");

    // thisFile = <repo>/tests/Jobbliggaren.Architecture.Tests/<this file> → up two = repo root.
    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));
}
