using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Import;

/// <summary>
/// Which strings of a parsed CV the occupation deriver is fed (ADR 0202): an education entry's
/// <see cref="ParsedEducation.Degree"/> and an experience entry's <see cref="ParsedExperience.Title"/>.
/// <see cref="ParsedEducation.Institution"/> and <see cref="ParsedExperience.Organization"/> name a place
/// and are never fed.
///
/// <para>The import's union (<see cref="CvImportAnalysis"/>) and the years pass
/// (<c>OccupationExperienceDeriver</c>) both read this type. Its output is pinned by
/// <c>OccupationDerivationSourcesTests.ThePolicy_IsTheRecordedOne</c>, which ADR 0197 reads as an
/// occupation boundary of the replay.</para>
/// </summary>
public static class OccupationDerivationSources
{
    // Bounds the in-memory taxonomy scan a long CV can fan out (the DoS/UX bound, CTO Decision 2).
    internal const int MaxDerivationSources = 40;

    // The other half of that bound: the deriver compares every word of a title with every occupation name, and a
    // line of a CV has no limit of its own. A longer line is prose: no saved CV may have it as a role or a degree
    // (ResumeEntryBuildability). It is not cut: what a cut leaves of "Fritidsledare i församling" could be another
    // occupation.
    internal const int MaxSourceLength = 200;

    public static IReadOnlyList<string> Of(ParsedExperience entry) => Field(entry.Title);

    public static IReadOnlyList<string> Of(ParsedEducation entry) => Field(entry.Degree);

    /// <summary>
    /// Every entry's sources, education first (Klas 2026-06-21: current studies are the
    /// desired-occupation signal), then experience, in document order; distinct ignoring case, the first
    /// spelling kept, and capped at <see cref="MaxDerivationSources"/>.
    /// </summary>
    public static IReadOnlyList<string> Of(ParsedResumeContent content)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        var entrySources = content.Education.SelectMany(Of).Concat(content.Experience.SelectMany(Of));
        foreach (var source in entrySources)
        {
            if (seen.Add(source))
                result.Add(source);
            if (result.Count >= MaxDerivationSources)
                break;
        }
        return result;
    }

    private static IReadOnlyList<string> Field(string? value) =>
        value?.Trim() is { Length: > 0 and <= MaxSourceLength } source ? [source] : [];
}
