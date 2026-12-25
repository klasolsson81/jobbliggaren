using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// Pins WHICH gap-bridging profile each production call site passes to
/// <c>PersonnummerTextNormalizer.Normalize</c> (#1415, ADR 0134).
///
/// <para><b>Why a fitness function and not just the compiler.</b> Making the profile a required
/// parameter forces a call site to CHOOSE; it cannot force the choice to be right, and the two
/// profiles are not orderable by strength. Either direction reads as reasonable in review and
/// neither shows up as a failing test anywhere else — measured on this PR: flipping a CV surface
/// to the wide profile leaves the entire Domain suite green. See ADR 0134 D8 for why the CV file
/// name in particular stays narrow.</para>
///
/// <para><b>What this register does NOT measure.</b> It measures ADOPTION — which profile an
/// EXISTING call site passes — and not COVERAGE. A surface that persists single-line user input
/// with no personnummer guard at all never calls <c>Normalize</c>, so it is structurally
/// invisible here and an all-green run says nothing about it (`dotnet-architect` + `security-auditor`,
/// PR #1421; the SavedSearch write paths are the measured instance). Mechanising coverage would
/// need a definition of "every single-line user-input sink" that does not exist.</para>
/// </summary>
public class PersonnummerGapProfileCallSiteTests
{
    // Call site -> the profile it must pass. Exact-match, so a NEW call site fails here too:
    // adding one is a decision about which policy governs a new kind of text, and that is
    // precisely the decision this file exists to make visible.
    private static readonly (string File, string Profile)[] Expected =
    [
        ("Jobbliggaren.Application/RecentJobSearches/Common/RecentSearchCaptureGate.cs", "SingleLineUserInput"),
        ("Jobbliggaren.Application/Resumes/Commands/ImportResume/ImportResumeCommandHandler.cs", "ExtractedDocumentText"),
        ("Jobbliggaren.Application/Resumes/Common/AutoPromoteGate.cs", "ExtractedDocumentText"),
        ("Jobbliggaren.Application/Resumes/Import/CvPersonnummerScan.cs", "ExtractedDocumentText"),
        ("Jobbliggaren.Application/Resumes/Common/ResumeContentPersonnummerGuard.cs", "ExtractedDocumentText"),
        ("Jobbliggaren.Domain/Resumes/Resume.cs", "ExtractedDocumentText"),
        ("Jobbliggaren.Infrastructure/Resumes/Parsing/PdfLineJoiner.cs", "ExtractedDocumentText"),
        ("Jobbliggaren.Infrastructure/Resumes/Parsing/PreambleResidue.cs", "ExtractedDocumentText"),
    ];

    // Matches a CALL, never a doc-comment mention: the profile argument must be present.
    // FindingTargetFingerprint.cs names the type in a comment warning AGAINST using it, and
    // a name-based scan would count that as a call site — the #1414 grep trap, in test form.
    private static readonly Regex CallWithProfile = new(
        @"PersonnummerTextNormalizer\.Normalize\([^;]*?PersonnummerGapProfile\.(\w+)\)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    // Deliberately the crudest possible form. An earlier draft carried a variable-length
    // lookbehind to skip commented-out calls; it was removed unverified rather than kept
    // clever, because a guard clause nothing exercises is a claim, not a mechanism — and a
    // commented-out call here SHOULD show up as a discrepancy worth a human's eye anyway.
    private static readonly Regex AnyCall = new(
        @"PersonnummerTextNormalizer\.Normalize\(",
        RegexOptions.Compiled);

    [Fact]
    public void Every_production_call_site_passes_the_profile_its_text_kind_requires()
    {
        // src/ only. tests/Jobbliggaren.QA.Corpus carries its own Normalize calls and is the
        // standing instrument for ADR 0134's reopening trigger; its profile choices are not
        // pinned here, so a harness that drifted to the other profile would measure something
        // production does not do, silently (the corpus is observe-only).
        var srcRoot = Path.Combine(RepoRoot(), "src");
        Directory.Exists(srcRoot).ShouldBeTrue($"Hittade inte src-roten: {srcRoot}");

        var actual = new List<(string File, string Profile)>();
        foreach (var path in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var relative = Path.GetRelativePath(srcRoot, path).Replace(Path.DirectorySeparatorChar, '/');
            foreach (Match m in CallWithProfile.Matches(File.ReadAllText(path)))
                actual.Add((relative, m.Groups[1].Value));
        }

        var actualSet = actual.Distinct().OrderBy(x => x.File, StringComparer.Ordinal)
            .ThenBy(x => x.Profile, StringComparer.Ordinal).ToList();
        var expectedSet = Expected.Distinct().OrderBy(x => x.File, StringComparer.Ordinal)
            .ThenBy(x => x.Profile, StringComparer.Ordinal).ToList();

        actualSet.ShouldBe(
            expectedSet,
            "the personnummer gap profile at a call site is a decision about what KIND of text " +
            "that call site holds, and the two profiles are not orderable by strength. Widening a " +
            "CV surface to SingleLineUserInput opens the date-column collision measured in " +
            "PersonnummerBridgeCollisionRateTests; narrowing ?q= restores the plaintext leak of " +
            "#1415. If this list is genuinely changing, change ADR 0134.");
    }

    [Fact]
    public void No_production_call_site_omits_the_profile()
    {
        // Non-vacuity for the scan above: it counts calls that CARRY a profile, so a call
        // written without one would simply not appear and the exact-match would pass while
        // the guard measured less than it claims. The compiler forbids that shape today; this
        // pins that the SCAN would notice if it ever stopped doing so.
        var srcRoot = Path.Combine(RepoRoot(), "src");

        var withProfile = 0;
        var anyCalls = 0;
        foreach (var path in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var text = File.ReadAllText(path);
            withProfile += CallWithProfile.Count(text);
            anyCalls += AnyCall.Count(text);
        }

        anyCalls.ShouldBe(
            withProfile,
            $"{anyCalls - withProfile} call site(s) reach Normalize without a " +
            "PersonnummerGapProfile argument the scan can see");
        withProfile.ShouldBe(
            8,
            "eight files, eight invocations: CvPersonnummerScan guards the CV body and " +
            "ImportResumeCommandHandler the file name, PreambleResidue lets the scan decide a hard cut the digit run " +
            "leaves nowhere else to put, PdfLineJoiner (#2349) keeps a number the layout split inside a list item whole, " +
            "and RecentSearchCaptureGate reaches Normalize ONCE — " +
            "through the single BearsPersonnummer predicate that both ?q= and the taxonomy " +
            "axes (#1419) call. It went 7 -> 8 -> 7 across those two PRs, and the way back down " +
            "was giving one predicate one home (#844), not removing a guard. #1741 PR B took it " +
            "from 8 to 7 by removing a surface: the account name, whose scan left with its last " +
            "writer. #2349 took it from 7 to 8. A drop means a guarded surface lost its guard, a predicate was consolidated, " +
            "or the surface itself went; a rise means a new " +
            "surface arrived and someone chose its profile — read ADR 0134 D2 before changing " +
            "this number, because that choice is the thing this file exists to make visible.");
    }

    // ADR 0134 D7's vacuity claim, pinned rather than asserted. The `/Resumes/` segment is a
    // PROXY for "this text is not single-line user input", not that property itself: a Redact of
    // a q value inside a file under Resumes/ would pass here. It is a tripwire on the event that
    // would actually make D7 false, not a proof of D7.
    [Fact]
    public void No_redaction_call_site_redacts_single_line_user_input_so_D7s_vacuity_holds()
    {
        var srcRoot = Path.Combine(RepoRoot(), "src");

        var callSites = new List<string>();
        foreach (var path in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            if (RedactCall.IsMatch(File.ReadAllText(path)))
                callSites.Add(Path.GetRelativePath(srcRoot, path).Replace(Path.DirectorySeparatorChar, '/'));
        }

        // Non-vacuity first: an empty set would satisfy the "all are under Resumes/" assertion
        // trivially, and this guard would then be measuring nothing at all.
        callSites.ShouldNotBeEmpty("no Redact call sites found — the scan is measuring nothing");

        var outsideResumes = callSites
            .Where(f => !f.Contains("/Resumes/", StringComparison.Ordinal)
                && !ImportedAdText.Contains(f))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        outsideResumes.ShouldBeEmpty(
            "ADR 0134 D7 says the widened SingleLineUserInput flag profile is safe because the " +
            "redaction path never sees the text it governs. A Redact call outside Resumes/ may " +
            "break that: if it redacts a single-line user input, the flag path can now detect " +
            "forms the redactor cannot mask, which is the flagged-but-unmasked superset break " +
            "#465 and #498 each had to close. Re-read D7 before adding one. Offending files: " +
            string.Join(", ", outsideResumes));
    }

    // #2098 (ADR 0106 D5 amendment 2026-10-11): an imported ad's Title/Description is third-party
    // text, not single-line user input, and no flag guard reads it — so there is no flag profile for
    // the redactor to be a subset of, and D7's vacuity holds for this site. The one place the scrub
    // lives is the aggregate (ADR 0106 D4); a second JobAds site would be a second normaliser.
    private static readonly HashSet<string> ImportedAdText = new(StringComparer.Ordinal)
    {
        "Jobbliggaren.Domain/JobAds/JobAd.cs",
    };

    private static readonly Regex RedactCall = new(
        @"PersonnummerRedactor\.Redact\(",
        RegexOptions.Compiled);

    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));
}
