using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2402 (security-auditor V31, ADR 0164 D1) — the bell's switch for the whole bell and its grade floor are the bell's
/// own, and the mails' choices are the mails' own, in both directions. Which files may name each key is pinned, so a
/// mail gate, a scan, Översikt's counts, <c>/matchningar</c>, <c>/foretag/bevakade/nya</c>, <c>NewMatchSet</c> or
/// <c>NewHits</c> cannot start reading a bell switch without this test going red, and the bell's gate cannot start
/// reading a mail choice. A source scan over <c>src/</c>, comments stripped and the migrations' model snapshots left out,
/// in the form of <c>NotificationFeedFlagWriterGuardTests</c>.
/// </summary>
public sealed class NotificationFeedSwitchKeyGuardTests
{
    private const string Domain = "Jobbliggaren.Domain/JobSeekers/";
    private const string Sources = "Jobbliggaren.Application/NotificationFeed/Sources/";
    private const string FeedQuery = "Jobbliggaren.Application/NotificationFeed/Queries/GetMyNotificationFeed/GetMyNotificationFeedQueryHandler.cs";

    // The whole bell's switch: its record, its setter, the gate it is conjoined into by construction, the three sources'
    // switch-on backlogs, and the settings read.
    [Fact]
    public void Only_the_bells_own_files_name_the_switch_for_the_whole_bell() =>
        FilesMatching(@"\bNotificationFeedOffAt\b")
            .ShouldBe(
            [
                FeedQuery,
                Sources + "CompanyWatchCriterionAdFeedSource.cs",
                Sources + "FollowedCompanyAdFeedSource.cs",
                Sources + "MatchFeedSource.cs",
                Domain + "JobSeeker.cs",
                Domain + "NotificationFeedGate.cs",
                Domain + "Preferences.cs",
            ]);

    // The grade floor: its record, its setter, the match source and the settings read. Never a gate (it decides rows, not
    // types; security V33), never the follow or Branschbevakning source.
    [Fact]
    public void Only_the_match_source_and_the_settings_read_name_the_grade_floor() =>
        FilesMatching(@"\bNotificationFeedNonTopMatchesOffAt\b")
            .ShouldBe(
            [
                FeedQuery,
                Sources + "MatchFeedSource.cs",
                Domain + "JobSeeker.cs",
                Domain + "Preferences.cs",
            ]);

    // The grade is stored as its name, and today's names sort in the grades' order, so an ordinal comparison would pass
    // every behaviour test (CTO B3): every grade comparison under the bell's sources is an equality.
    [Fact]
    public void The_bells_sources_compare_a_grade_by_equality_only()
    {
        Regex.IsMatch(Code(Sources + "MatchFeedSource.cs"), @"\.Grade\s*==\s*NotifiableMatchGrade\.Top\b")
            .ShouldBeTrue("positive control: the floor names Top by equality");
        FilesMatching(@"\.Grade\s*(<|>)")
            .Where(path => path.StartsWith("Jobbliggaren.Application/NotificationFeed/", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    // The other direction: the bell's gate names no mail choice (ADR 0217), and the mail's gate names no bell key.
    [Fact]
    public void Neither_gate_names_the_other_ones_keys()
    {
        var bellGate = Code(Domain + "NotificationFeedGate.cs");
        Regex.IsMatch(bellGate, MailKey).ShouldBeFalse();
        Regex.IsMatch(bellGate, @"\bNotificationConsent\.(FollowedCompany|CriterionAdMail)\b|\bNotificationMail\.").ShouldBeFalse();
        Regex.IsMatch(bellGate, @"\bNotificationFeed\w*OffAt\b").ShouldBeTrue("positive control: the gate names its own keys");

        var mailGate = Code(Domain + "NotificationMail.cs");
        Regex.IsMatch(mailGate, @"\bNotificationFeed\w*OffAt\b").ShouldBeFalse();
        Regex.IsMatch(mailGate, MailKey).ShouldBeTrue("positive control: the gate names its own keys");
    }

    private const string MailKey =
        @"\b((TopMatch|TopMatchReport|StrongMatchReport|GoodMatchReport)Mail(Enabled|At|WithdrawnAt)"
        + @"|FollowedCompanyNotification\w+|CriterionAdMailConsent\w+)\b";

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
            .Where(path => !IsBuildOutput(path))
            .Select(path => (Path: path, Code: StripComments(File.ReadAllText(path))))
            .Where(file => Regex.IsMatch(file.Code, pattern))
            .Select(file => Path.GetRelativePath(srcRoot, file.Path).Replace('\\', '/'))
            .Where(path => !IsMigration(path))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    // The model snapshots spell out every key of the jsonb; they read nothing.
    private static bool IsMigration(string relativePath) =>
        relativePath.StartsWith("Jobbliggaren.Infrastructure/Persistence/Migrations/", StringComparison.Ordinal);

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
