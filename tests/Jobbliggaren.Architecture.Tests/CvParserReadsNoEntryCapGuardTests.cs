using System.IO;
using System.Text.RegularExpressions;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2347 (dotnet-architect, pre-code N1 and round-1 N4): the CV parser reads none of the Domain's caps
/// on a section entry or an experience. The aggregate enforces them and the auto-promote mapper fits
/// its output to them (ADR 0194's amendment); the parser reads the file as it is.
/// </summary>
public partial class CvParserReadsNoEntryCapGuardTests
{
    [Fact]
    public void ResumesParsing_ReadsNoSectionEntryOrExperienceCap()
    {
        var parsing = Path.Combine(FindRepoRoot(), "src", "Jobbliggaren.Infrastructure", "Resumes", "Parsing");
        Directory.Exists(parsing).ShouldBeTrue($"parsningsmappen saknas ({parsing}).");

        var files = Directory.EnumerateFiles(parsing, "*.cs", SearchOption.AllDirectories).ToList();
        files.Count.ShouldBeGreaterThan(20, "källscanningen hittade nästan inga filer — den vaktar då ingenting.");

        var offenders = files
            .Where(file => EntryCap().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetFileName(file))
            .ToList();

        offenders.ShouldBeEmpty(
            $"Dessa filer under Resumes/Parsing läser ett tak på SectionEntry eller Experience: {string.Join(", ", offenders)}. " +
            "Taken är aggregatets och mapperns, inte parserns.");
    }

    [GeneratedRegex(
        @"\bSectionEntry\s*\.\s*(TitleMaxLength|LinesMaxLength|LineLength|LinesLength)\b|\bExperience\s*\.\s*\w*MaxLength\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex EntryCap();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
            dir = dir.Parent;

        return dir.ShouldNotBeNull("kunde inte hitta repo-roten (CLAUDE.md) uppåt från test-bin.").FullName;
    }
}
