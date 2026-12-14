using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// #2365, K3 (A): loads the committed <c>never-proposed-skill-concepts.v30.json</c> into
/// <see cref="NeverProposedSkillConcepts"/>. The file shape stays here. Only the concept ids are read; the
/// label and the category beside each id are for the reader of the file.
///
/// <para>
/// It runs when the import chain is registered, so a malformed artefact stops the host instead of an
/// import. An error names the rule and the entry's position, never a concept id or a label.
/// </para>
///
/// <para>
/// <see cref="LoadConceptIds"/> hands the same ids, through the same validation, to the one statement
/// that applies the rule inside the database: the counts-only replay's cohort read (ADR 0197). Its one
/// caller is pinned (SkillProposalBoundaryTests).
/// </para>
/// </summary>
internal static partial class NeverProposedSkillConceptsLoader
{
    private const string ResourceName = "Jobbliggaren.Infrastructure.Taxonomy.never-proposed-skill-concepts.v30.json";

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,32}\z")]
    private static partial Regex ConceptIdPattern();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    internal static NeverProposedSkillConcepts Load()
    {
        using var stream = OpenArtefact();
        return LoadFrom(stream);
    }

    /// <summary>The member concept ids, for the replay's cohort statement and nothing else.</summary>
    internal static string[] LoadConceptIds()
    {
        using var stream = OpenArtefact();
        return [.. ReadConceptIds(stream)];
    }

    /// <summary>Test seam: drives a synthetic stream through the real path.</summary>
    internal static NeverProposedSkillConcepts LoadFrom(Stream stream) => new(ReadConceptIds(stream));

    private static Stream OpenArtefact() =>
        typeof(NeverProposedSkillConceptsLoader).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");

    private static HashSet<string> ReadConceptIds(Stream stream)
    {
        var file = JsonSerializer.Deserialize<ArtefactFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("The never-proposed skill concepts deserialised to null.");

        if (string.IsNullOrWhiteSpace(file.ListVersion))
            throw new InvalidOperationException("The never-proposed skill concepts have no listVersion.");
        if (string.IsNullOrWhiteSpace(file.TaxonomyVersion))
            throw new InvalidOperationException("The never-proposed skill concepts have no taxonomyVersion.");
        if (file.Concepts is not { Count: > 0 } concepts)
            throw new InvalidOperationException("The never-proposed skill concepts list no concepts.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < concepts.Count; index++)
        {
            var position = index.ToString(CultureInfo.InvariantCulture);
            var id = concepts[index]?.ConceptId;
            if (id is null || !ConceptIdPattern().IsMatch(id))
                throw new InvalidOperationException($"The never-proposed skill concepts have an invalid concept id at entry {position}.");
            if (!ids.Add(id))
                throw new InvalidOperationException($"The never-proposed skill concepts repeat a concept id at entry {position}.");
        }

        return ids;
    }

    private sealed record ArtefactFile(
        [property: JsonPropertyName("listVersion")] string? ListVersion,
        [property: JsonPropertyName("taxonomyVersion")] string? TaxonomyVersion,
        [property: JsonPropertyName("concepts")] IReadOnlyList<ArtefactEntry?>? Concepts);

    private sealed record ArtefactEntry([property: JsonPropertyName("conceptId")] string? ConceptId);
}
