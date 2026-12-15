using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// #2367: loads the committed <c>occupation-head-rule.v1.json</c> into
/// <see cref="OccupationNameHeadRule"/>. The file shape stays here.
///
/// <para>
/// It runs when the import chain is registered, so a malformed artefact stops the host instead of a
/// derivation. An error names the rule and the entry's position.
/// </para>
/// </summary>
internal static class OccupationNameHeadRuleLoader
{
    private const string ResourceName = "Jobbliggaren.Infrastructure.Taxonomy.occupation-head-rule.v1.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    internal static OccupationNameHeadRule Load()
    {
        using var stream = typeof(OccupationNameHeadRuleLoader).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return LoadFrom(stream);
    }

    /// <summary>Test seam: drives a synthetic stream through the real path.</summary>
    internal static OccupationNameHeadRule LoadFrom(Stream stream)
    {
        var file = JsonSerializer.Deserialize<ArtefactFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("The occupation head rule deserialised to null.");

        if (string.IsNullOrWhiteSpace(file.RuleVersion))
            throw new InvalidOperationException("The occupation head rule has no ruleVersion.");
        if (string.IsNullOrWhiteSpace(file.TaxonomyVersion))
            throw new InvalidOperationException("The occupation head rule has no taxonomyVersion.");
        if (string.IsNullOrWhiteSpace(file.AlternativeSeparator))
            throw new InvalidOperationException("The occupation head rule has no alternativeSeparator.");
        if (file.AlternativeContinuesWhenLowercaseFollowsSeparator is not { } continues)
        {
            throw new InvalidOperationException(
                "The occupation head rule has no alternativeContinuesWhenLowercaseFollowsSeparator.");
        }
        if (file.QualifierOpeners is not { Count: > 0 } openers)
            throw new InvalidOperationException("The occupation head rule lists no qualifierOpeners.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var validated = new List<string>(openers.Count);
        for (var index = 0; index < openers.Count; index++)
        {
            var position = index.ToString(CultureInfo.InvariantCulture);
            var opener = openers[index];
            if (string.IsNullOrWhiteSpace(opener))
                throw new InvalidOperationException($"The occupation head rule has an empty qualifier opener at entry {position}.");
            if (!seen.Add(opener))
                throw new InvalidOperationException($"The occupation head rule repeats a qualifier opener at entry {position}.");
            validated.Add(opener);
        }

        return new OccupationNameHeadRule(file.AlternativeSeparator, continues, validated);
    }

    private sealed record ArtefactFile(
        [property: JsonPropertyName("ruleVersion")] string? RuleVersion,
        [property: JsonPropertyName("taxonomyVersion")] string? TaxonomyVersion,
        [property: JsonPropertyName("alternativeSeparator")] string? AlternativeSeparator,
        [property: JsonPropertyName("alternativeContinuesWhenLowercaseFollowsSeparator")]
        bool? AlternativeContinuesWhenLowercaseFollowsSeparator,
        [property: JsonPropertyName("qualifierOpeners")] IReadOnlyList<string?>? QualifierOpeners);
}
