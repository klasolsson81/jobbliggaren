using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// #2365: loads the committed <c>occupation-words.v30.json</c> into <see cref="OccupationWords"/>. The file
/// shape stays here.
///
/// <para>
/// It runs when the import chain is registered, so a malformed artefact stops the host instead of a
/// derivation. An error names the rule and the entry's position.
/// </para>
/// </summary>
internal static partial class OccupationWordsLoader
{
    private const string ResourceName = "Jobbliggaren.Infrastructure.Taxonomy.occupation-words.v30.json";

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,32}\z")]
    private static partial Regex ConceptIdPattern();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    internal static OccupationWords Load()
    {
        using var stream = typeof(OccupationWordsLoader).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return LoadFrom(stream);
    }

    /// <summary>Test seam: drives a synthetic stream through the real path.</summary>
    internal static OccupationWords LoadFrom(Stream stream)
    {
        var file = JsonSerializer.Deserialize<ArtefactFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("The occupation words deserialised to null.");

        if (string.IsNullOrWhiteSpace(file.WordsVersion))
            throw new InvalidOperationException("The occupation words have no wordsVersion.");
        if (string.IsNullOrWhiteSpace(file.TaxonomyVersion))
            throw new InvalidOperationException("The occupation words have no taxonomyVersion.");
        if (file.Words is not { Count: > 0 } entries)
            throw new InvalidOperationException("The occupation words list no words.");

        var keys = new HashSet<string>(StringComparer.Ordinal);
        var words = new List<OccupationWord>(entries.Count);
        for (var index = 0; index < entries.Count; index++)
        {
            var position = index.ToString(CultureInfo.InvariantCulture);
            var entry = entries[index];
            if (string.IsNullOrWhiteSpace(entry?.Word) || OccupationWords.KeyOf(entry.Word) is not { Length: > 0 } key)
                throw new InvalidOperationException($"The occupation words have an empty word at entry {position}.");
            if (!keys.Add(key))
                throw new InvalidOperationException($"The occupation words repeat a word at entry {position}.");
            if (entry.ConceptIds is not { Count: > 0 } names)
                throw new InvalidOperationException($"The occupation words have a word without occupation names at entry {position}.");
            if (names.Any(id => id is null || !ConceptIdPattern().IsMatch(id)))
                throw new InvalidOperationException($"The occupation words have an invalid concept id at entry {position}.");
            // An empty reason is a refusal somebody forgot to explain, not a word that may be proposed.
            if (entry.Refused is not null && string.IsNullOrWhiteSpace(entry.Refused))
                throw new InvalidOperationException($"The occupation words have a refusal without a reason at entry {position}.");

            words.Add(new OccupationWord(entry.Word, [.. names.Select(id => id!)], entry.Refused is not null));
        }

        return new OccupationWords(words);
    }

    private sealed record ArtefactFile(
        [property: JsonPropertyName("wordsVersion")] string? WordsVersion,
        [property: JsonPropertyName("taxonomyVersion")] string? TaxonomyVersion,
        [property: JsonPropertyName("words")] IReadOnlyList<ArtefactEntry?>? Words);

    private sealed record ArtefactEntry(
        [property: JsonPropertyName("word")] string? Word,
        [property: JsonPropertyName("conceptIds")] IReadOnlyList<string?>? ConceptIds,
        [property: JsonPropertyName("refused")] string? Refused);
}
