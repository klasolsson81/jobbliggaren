using System.Runtime.CompilerServices;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// Fitness function (#2357; dotnet-architect β-2 2026-08-02, triggered by the second caller,
/// senior-cto-advisor 2026-12-01 R9): every per-entry buildability code for a work-experience or
/// education entry is declared in <c>ResumeEntryBuildability</c>, and in no other Domain file.
///
/// <para><b>Why it is a rule and not a convention.</b> The automatic save routes an entry the
/// Domain cannot build into a free section by asking <c>ResumeEntryBuildability</c> about that one
/// entry. <c>Resume.ValidateContent</c> CALLS the same reader, so the two cannot disagree — until
/// someone writes a per-entry check inline in <c>ValidateContent</c>. That check would refuse an
/// entry the router was told is buildable, so a CV the router should save would be held back, with
/// nothing failing. A code literal for an experience or education constraint outside the reader is
/// the shape such a check takes.</para>
///
/// <para>A source-text scan anchored to the repo root, as <c>DomainErrorConstructionTests</c> is,
/// because NetArchTest sees type dependencies, not string literals. Scoped to the Domain project,
/// where codes are declared; elsewhere they are only read or quoted in prose. Known limitation: a
/// substring match, so a Domain comment that quotes such a code with its opening quote trips it.</para>
/// </summary>
public class PerEntryBuildabilityCodeTests
{
    private const string ReaderFile = "ResumeEntryBuildability.cs";

    private static readonly string[] PerEntryCodePrefixes = ["\"Resume.Experience", "\"Resume.Education"];

    [Fact]
    public void Per_entry_codes_are_declared_only_in_ResumeEntryBuildability()
    {
        var domainRoot = Path.Combine(RepoRoot(), "src", "Jobbliggaren.Domain");
        Directory.Exists(domainRoot).ShouldBeTrue($"Hittade inte Domain-roten: {domainRoot}");

        var files = Directory
            .EnumerateFiles(domainRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsGenerated(path))
            .ToList();

        var offenders = files
            .Where(path => !Path.GetFileName(path).Equals(ReaderFile, StringComparison.Ordinal))
            .Where(DeclaresAPerEntryCode)
            .Select(path => Path.GetRelativePath(domainRoot, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

        offenders.ShouldBeEmpty(
            "En erfarenhets- eller utbildningskod deklareras utanför ResumeEntryBuildability. "
            + "Den automatiska sparningen frågar ResumeEntryBuildability om en enskild post; en "
            + "kontroll som skrivs någon annanstans gör att aggregatet nekar en post som routern "
            + "fick veta var byggbar. Flytta kontrollen till ResumeEntryBuildability. Filer: "
            + string.Join(", ", offenders));

        // Non-vacuity: the reader itself must still declare them, or a renamed file or prefix would
        // leave this test green over nothing.
        files.Where(path => Path.GetFileName(path).Equals(ReaderFile, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .ShouldSatisfyAllConditions(path => DeclaresAPerEntryCode(path).ShouldBeTrue());
    }

    private static bool DeclaresAPerEntryCode(string path)
    {
        var text = File.ReadAllText(path);
        return PerEntryCodePrefixes.Any(prefix => text.Contains(prefix, StringComparison.Ordinal));
    }

    private static bool IsGenerated(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    // thisFile = <repo>/tests/Jobbliggaren.Architecture.Tests/PerEntryBuildabilityCodeTests.cs
    // → up two directories (Architecture.Tests, tests) = repo root, regardless of bin layout.
    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));
}
