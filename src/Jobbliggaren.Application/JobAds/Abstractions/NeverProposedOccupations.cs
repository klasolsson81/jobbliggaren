using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jobbliggaren.Application.JobAds.Abstractions;

/// <summary>
/// The occupations that can reveal their holder's faith, political opinion, union membership or health (GDPR
/// Art. 9(1)): they place the holder in a congregation, a party, a government or a union, or are usually
/// described as building on the holder's own experience of mental ill-health. A CV proposes none of them, because
/// a proposal is preselected and is stored with the name it matched. Klas decided it on 2026-12-24 (#2365). The
/// religious offices are <see cref="RecentJobSearches.Common.ReligiousOccupationGroups"/>.
///
/// <para>The list is <c>never-proposed-occupations.v30.json</c>, which gives the reason of each entry. It is read
/// once, when the import chain is registered, so a malformed file stops the host instead of leaving an empty
/// list. An error names the rule and the entry's position, never a name.</para>
///
/// <para>Only what is read from a CV: <see cref="IOccupationSearcher"/> still finds every one of them for a user
/// who looks for it, and what a user has chosen stays.</para>
/// </summary>
public static class NeverProposedOccupations
{
    private const string ResourceName = "Jobbliggaren.Application.JobAds.never-proposed-occupations.v30.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    private static readonly NeverProposedOccupationList List = Load();

    /// <summary>The groups that are left out whole.</summary>
    public static FrozenSet<string> GroupConceptIds => List.GroupConceptIds;

    /// <summary>The occupation names and job titles that are left out of a group that is open to others:
    /// "Kyrkvaktmästare" is filed under Fastighetsskötare.</summary>
    public static FrozenSet<string> Titles => List.Titles;

    public static bool Contains(string title) => Titles.Contains(title);

    private static NeverProposedOccupationList Load()
    {
        using var stream = typeof(NeverProposedOccupations).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return LoadFrom(stream);
    }

    /// <summary>Test seam: drives a synthetic stream through the real path.</summary>
    internal static NeverProposedOccupationList LoadFrom(Stream stream)
    {
        var file = JsonSerializer.Deserialize<ListFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("The never-proposed occupations deserialised to null.");

        if (string.IsNullOrWhiteSpace(file.ListVersion))
            throw new InvalidOperationException("The never-proposed occupations have no listVersion.");
        if (string.IsNullOrWhiteSpace(file.TaxonomyVersion))
            throw new InvalidOperationException("The never-proposed occupations have no taxonomyVersion.");
        if (file.Reasons is not { Count: > 0 } reasons || reasons.Values.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("The never-proposed occupations have a reason without a meaning, or no reasons.");

        return new NeverProposedOccupationList(
            Read("groups", file.Groups, reasons, StringComparer.Ordinal, entry => entry.ConceptId),
            Read("names", file.Names, reasons, StringComparer.OrdinalIgnoreCase, entry => entry.Label)
                .Union(Read("words", file.Words, reasons, StringComparer.OrdinalIgnoreCase, entry => entry.Word))
                .ToFrozenSet(StringComparer.OrdinalIgnoreCase));
    }

    private static FrozenSet<string> Read(
        string part, IReadOnlyList<ListEntry?>? entries, IReadOnlyDictionary<string, string> reasons,
        StringComparer comparer, Func<ListEntry, string?> valueOf)
    {
        if (entries is not { Count: > 0 })
            throw new InvalidOperationException($"The never-proposed occupations list no {part}.");

        var values = new HashSet<string>(comparer);
        for (var index = 0; index < entries.Count; index++)
        {
            var position = index.ToString(CultureInfo.InvariantCulture);
            var value = entries[index] is { } entry ? valueOf(entry) : null;
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim())
                throw new InvalidOperationException($"The never-proposed occupations have an invalid entry {position} in {part}.");
            if (entries[index]!.Reason is not { } reason || !reasons.ContainsKey(reason))
                throw new InvalidOperationException($"The never-proposed occupations have no known reason at entry {position} in {part}.");
            if (!values.Add(value))
                throw new InvalidOperationException($"The never-proposed occupations repeat entry {position} in {part}.");
        }

        return values.ToFrozenSet(comparer);
    }

    private sealed record ListFile(
        [property: JsonPropertyName("listVersion")] string? ListVersion,
        [property: JsonPropertyName("taxonomyVersion")] string? TaxonomyVersion,
        [property: JsonPropertyName("reasons")] IReadOnlyDictionary<string, string>? Reasons,
        [property: JsonPropertyName("groups")] IReadOnlyList<ListEntry?>? Groups,
        [property: JsonPropertyName("names")] IReadOnlyList<ListEntry?>? Names,
        [property: JsonPropertyName("words")] IReadOnlyList<ListEntry?>? Words);

    private sealed record ListEntry(
        [property: JsonPropertyName("conceptId")] string? ConceptId,
        [property: JsonPropertyName("label")] string? Label,
        [property: JsonPropertyName("word")] string? Word,
        [property: JsonPropertyName("reason")] string? Reason);
}

internal sealed record NeverProposedOccupationList(FrozenSet<string> GroupConceptIds, FrozenSet<string> Titles);
