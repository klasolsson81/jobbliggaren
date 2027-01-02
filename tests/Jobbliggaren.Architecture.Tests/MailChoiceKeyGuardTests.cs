using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.JobSeekers;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// ADR 0217 (#1665) — which files may name the consents to the notification mails. Each mail's three keys are named by
/// their record, their one writer, their gate, the profile read, the job that mails it and the migrations that mapped them,
/// so a bell, a scan, a count or a new sender cannot start reading a mail choice, and no other command, backfill or nudge
/// can turn one on, without this test going red. The older e-mail consent's stamps and the carry-over mark are evidence that
/// nothing reads or writes. A source scan over <c>src/</c> with comments stripped, in the form of
/// <see cref="NotificationFeedSwitchKeyGuardTests"/>. The model snapshots (<c>*.Designer.cs</c> and
/// <c>AppDbContextModelSnapshot.cs</c>) spell out every key of the jsonb and read nothing, so they are left out.
/// </summary>
public sealed class MailChoiceKeyGuardTests
{
    private const string Domain = "Jobbliggaren.Domain/JobSeekers/";
    private const string Aggregate = Domain + "JobSeeker.cs";
    private const string Record = Domain + "Preferences.cs";
    private const string Handler =
        "Jobbliggaren.Application/JobSeekers/Commands/UpdateMailChoices/UpdateMailChoicesCommandHandler.cs";
    private const string Profile = "Jobbliggaren.Application/JobSeekers/Queries/GetMyProfile/JobSeekerProfileDto.cs";
    private const string Report = "Jobbliggaren.Application/PeriodicReport/";
    private const string Dispatcher =
        "Jobbliggaren.Application/Matching/Jobs/BackgroundMatching/TopMatchMailDispatcher.cs";
    private const string Migrations = "Jobbliggaren.Infrastructure/Persistence/Migrations/";
    private const string ConsentMigration = Migrations + "20261215075944_AddNotificationMailConsentAndRetireMailPause.cs";
    // Ended the consents that could not stand without the older e-mail consent; it read that one and never wrote it.
    private const string WithdrawalMigration =
        Migrations + "20261227111443_WithdrawWatchMailConsentsWhileTheReportIsOff.cs";
    private const string ChoiceMigration = Migrations + "20270102134702_ReplaceMailConsentWithOneChoicePerMail.cs";

    private static readonly Dictionary<MailChoice, (string Enabled, string At, string WithdrawnAt, string[] Readers)> Mails =
        new()
        {
            [MailChoice.TopMatch] = (
                "TopMatchMailEnabled", "TopMatchMailAt", "TopMatchMailWithdrawnAt",
                [Dispatcher, Report + "MatchReportSection.cs", Domain + "NotificationMail.cs"]),
            [MailChoice.TopMatchInReport] = (
                "TopMatchReportMailEnabled", "TopMatchReportMailAt", "TopMatchReportMailWithdrawnAt",
                [Report + "MatchReportSection.cs", Report + "PeriodicReportJob.cs", Domain + "NotificationMail.cs"]),
            [MailChoice.StrongMatchInReport] = (
                "StrongMatchReportMailEnabled", "StrongMatchReportMailAt", "StrongMatchReportMailWithdrawnAt",
                [Report + "MatchReportSection.cs", Report + "PeriodicReportJob.cs", Domain + "NotificationMail.cs"]),
            [MailChoice.GoodMatchInReport] = (
                "GoodMatchReportMailEnabled", "GoodMatchReportMailAt", "GoodMatchReportMailWithdrawnAt",
                [Report + "MatchReportSection.cs", Report + "PeriodicReportJob.cs", Domain + "NotificationMail.cs"]),
            [MailChoice.FollowedCompany] = (
                "FollowedCompanyNotificationsEnabled", "FollowedCompanyNotificationConsentAt",
                "FollowedCompanyNotificationConsentWithdrawnAt",
                [
                    Report + "FollowedCompanyReportSection.cs", Report + "PeriodicReportJob.cs",
                    Domain + "NotificationConsent.cs", WithdrawalMigration,
                ]),
            [MailChoice.CriterionAds] = (
                "CriterionAdMailConsentEnabled", "CriterionAdMailConsentAt", "CriterionAdMailConsentWithdrawnAt",
                [
                    Report + "CriterionReportSection.cs", Report + "PeriodicReportJob.cs",
                    Domain + "NotificationConsent.cs", WithdrawalMigration,
                ]),
        };

    public static TheoryData<MailChoice> EveryMail() => [.. Enum.GetValues<MailChoice>()];

    [Theory]
    [MemberData(nameof(EveryMail))]
    public void Only_the_mails_own_files_name_its_keys(MailChoice mail)
    {
        var (enabled, at, withdrawnAt, readers) = Mails[mail];

        FilesMatching($@"\b({enabled}|{at}|{withdrawnAt})\b")
            .ShouldBe([Aggregate, Record, Profile, ChoiceMigration, .. readers], ignoreOrder: true);
    }

    [Theory]
    [MemberData(nameof(EveryMail))]
    public void Only_JobSeeker_writes_a_mails_keys_and_in_one_place(MailChoice mail)
    {
        var (enabled, at, withdrawnAt, _) = Mails[mail];

        foreach (var key in new[] { enabled, at, withdrawnAt })
        {
            // The record declares each key with its default, which is off.
            FilesMatching($@"\b{key}\s*=[^=>]").ShouldBe([Aggregate, Record]);
            Regex.Count(Code(Aggregate), $@"\b{key}\s*=[^=>]").ShouldBe(1, $"one place in the aggregate writes {key}");
            Regex.Count(Code(Record), $@"\b{key}\s*=\s*(false|null)\s*[,)]").ShouldBe(1);
        }
    }

    // The watch's own withdrawal ends mails inside the aggregate; nothing else but the one command turns a mail on or off.
    [Fact]
    public void Only_the_one_command_turns_a_mail_on_or_off() =>
        FilesMatching(@"\bTurnMail(On|Off)\s*\(").ShouldBe([Handler, Aggregate]);

    // A scan or a bell that applied a gate would read a mail choice through it without naming it.
    [Fact]
    public void Only_the_two_mail_jobs_use_a_mail_gate()
    {
        FilesMatching(@"\bNotificationMail\.(TopMatch|TopMatchReport|StrongMatchReport|GoodMatchReport|FollowedCompany|CriterionAds)\b")
            .ShouldBe(
            [
                Dispatcher,
                Report + "CriterionReportSection.cs",
                Report + "FollowedCompanyReportSection.cs",
                Report + "MatchReportSection.cs",
                Report + "PeriodicReportJob.cs",
            ]);
        // Beside the gates, the report asks whether the consent an ad was mailed under still stands, so that it is not
        // mailed again as a match or as a Branschbevakning's.
        FilesMatching(@"\bNotificationConsent\.(FollowedCompany|CriterionAdMail)\b").ShouldBe(
            [Report + "AdsMailedFromWatches.cs", Report + "CriterionReportSection.cs", Domain + "NotificationMail.cs"]);
    }

    // Every gate of a match asks for the watch too, whatever the aggregate keeps true.
    [Fact]
    public void Every_gate_of_a_match_names_the_watch() =>
        Regex.Count(Code(Domain + "NotificationMail.cs"), @"\bNotificationConsent\.BackgroundMatch\b")
            .ShouldBe(MailChoices.OfMatches.Count);

    // The evidence for the mails sent under the older consent (Art. 7(1)), and the mark of the accounts it was mapped for.
    // A write anywhere else would forge that record, and a read would bring the retired consent back.
    [Theory]
    [InlineData("NotificationMailConsentAt", new[] { ConsentMigration, ChoiceMigration })]
    [InlineData("NotificationMailConsentWithdrawnAt", new[] { WithdrawalMigration, ChoiceMigration })]
    [InlineData("NotificationMailConsentCarriedOverAt", new[] { ConsentMigration })]
    [InlineData("MailChoicesCarriedOverAt", new[] { ChoiceMigration })]
    public void Only_the_record_and_the_migrations_name_the_history(string stamp, string[] migrations)
    {
        FilesMatching($@"\b{stamp}\b").ShouldBe([Record, .. migrations], ignoreOrder: true);

        var record = Code(Record);
        Regex.Count(record, $@"\b{stamp}\b").ShouldBe(1, "the record only declares the stamp");
        Regex.IsMatch(record, $@"\b{stamp}\s*=\s*null\s*[,)]").ShouldBeTrue();
    }

    // A row restored from an older backup may still carry a retired key, so a retired name is never reused.
    [Theory]
    [InlineData("EmailNotifications")]
    [InlineData("WeeklySummary")]
    [InlineData("NotificationMailOffAt")]
    [InlineData("NotificationMailConsentEnabled")]
    [InlineData("PeriodicReportMailOffAt")]
    [InlineData("TopMatchMailOffAt")]
    [InlineData("MatchSummaryMailOffAt")]
    public void No_file_outside_the_migrations_names_a_retired_preferences_key(string retired)
    {
        FilesMatching($@"\b{retired}\b")
            .Where(path => !path.StartsWith(Migrations, StringComparison.Ordinal))
            .ShouldBeEmpty();
        typeof(Preferences).GetProperty(retired).ShouldBeNull();
    }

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
