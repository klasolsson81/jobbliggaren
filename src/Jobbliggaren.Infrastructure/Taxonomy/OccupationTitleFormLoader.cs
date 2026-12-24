using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// #2365: loads the committed <c>occupation-title-form.v1.json</c> into <see cref="OccupationTitleForm"/>.
/// The file shape stays here. It runs when the import chain is registered, so a malformed artefact stops
/// the host instead of a derivation.
/// </summary>
internal static class OccupationTitleFormLoader
{
    private const string ResourceName = "Jobbliggaren.Infrastructure.Taxonomy.occupation-title-form.v1.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    internal static OccupationTitleForm Load()
    {
        using var stream = typeof(OccupationTitleFormLoader).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return LoadFrom(stream);
    }

    /// <summary>Test seam: drives a synthetic stream through the real path.</summary>
    internal static OccupationTitleForm LoadFrom(Stream stream)
    {
        var file = JsonSerializer.Deserialize<ArtefactFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("The occupation title form deserialised to null.");

        if (string.IsNullOrWhiteSpace(file.FormVersion))
            throw new InvalidOperationException("The occupation title form has no formVersion.");
        if (string.IsNullOrWhiteSpace(file.AlternativeSeparator))
            throw new InvalidOperationException("The occupation title form has no alternativeSeparator.");

        var openers = Validated(file.QualifierOpeners, "qualifierOpeners");
        var modifiers = Validated(file.LeadingModifiers, "leadingModifiers");
        for (var index = 0; index < modifiers.Count; index++)
        {
            if (modifiers[index].Any(char.IsWhiteSpace))
            {
                throw new InvalidOperationException(
                    $"The occupation title form has a leading modifier of several words at entry {index.ToString(CultureInfo.InvariantCulture)}.");
            }
        }

        // A title's slash always separates: people write "lastbilschaufför/lagerarbetare" in lower case,
        // while a JobTech name uses that form for places ("camping/stugby").
        var heads = new OccupationNameHeadRule(
            file.AlternativeSeparator, alternativeContinuesWhenLowercaseFollowsSeparator: false, openers);
        return new OccupationTitleForm(heads, modifiers);
    }

    private static List<string> Validated(IReadOnlyList<string?>? values, string key)
    {
        if (values is not { Count: > 0 })
            throw new InvalidOperationException($"The occupation title form lists no {key}.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validated = new List<string>(values.Count);
        for (var index = 0; index < values.Count; index++)
        {
            var position = index.ToString(CultureInfo.InvariantCulture);
            var value = values[index];
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException($"The occupation title form has an empty value in {key} at entry {position}.");
            if (!seen.Add(value))
                throw new InvalidOperationException($"The occupation title form repeats a value in {key} at entry {position}.");
            validated.Add(value);
        }
        return validated;
    }

    private sealed record ArtefactFile(
        [property: JsonPropertyName("formVersion")] string? FormVersion,
        [property: JsonPropertyName("alternativeSeparator")] string? AlternativeSeparator,
        [property: JsonPropertyName("qualifierOpeners")] IReadOnlyList<string?>? QualifierOpeners,
        [property: JsonPropertyName("leadingModifiers")] IReadOnlyList<string?>? LeadingModifiers);
}
