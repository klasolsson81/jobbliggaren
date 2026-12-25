using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// Loads the committed <c>skill-additions.v30.json</c> into <see cref="SkillAdditions"/> (#2368, ADR 0213). The
/// file shape stays here, and so do the rules that need nothing but the file. The rules that compare it with the
/// taxonomy are in <see cref="SkillTaxonomyIndex"/>.
///
/// <para>
/// An error names the rule and the entry's position. How a word is admitted is described in
/// <c>tools/skill-additions/README.md</c>.
/// </para>
/// </summary>
internal static partial class SkillAdditionsLoader
{
    private const string ResourceName = "Jobbliggaren.Infrastructure.Taxonomy.skill-additions.v30.json";

    private const int LeastAds = 10;
    private const int HitsToRead = 40;
    private const int LeastPercentRight = 95;

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,32}\z")]
    private static partial Regex ConceptIdPattern();

    [GeneratedRegex(@"^jbl-[a-z0-9]+(-[a-z0-9]+)*\z")]
    private static partial Regex OwnConceptIdPattern();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    internal static SkillAdditions Load()
    {
        using var stream = typeof(SkillAdditionsLoader).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return LoadFrom(stream);
    }

    /// <summary>Test seam: drives a synthetic stream through the real path.</summary>
    internal static SkillAdditions LoadFrom(Stream stream)
    {
        var file = JsonSerializer.Deserialize<ArtefactFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("The skill additions deserialised to null.");

        if (string.IsNullOrWhiteSpace(file.AdditionsVersion))
            throw new InvalidOperationException("The skill additions have no additionsVersion.");
        if (string.IsNullOrWhiteSpace(file.TaxonomyVersion))
            throw new InvalidOperationException("The skill additions have no taxonomyVersion.");
        if (string.IsNullOrWhiteSpace(file.MeasuredAt))
            throw new InvalidOperationException("The skill additions have no measuredAt.");
        if (file.MeasuredAds <= 0)
            throw new InvalidOperationException("The skill additions have no measuredAds above zero.");
        if (file.Synonyms is null)
            throw new InvalidOperationException("The skill additions have no synonyms list.");
        if (file.Adopted is null)
            throw new InvalidOperationException("The skill additions have no adopted list.");
        if (file.Own is null)
            throw new InvalidOperationException("The skill additions have no own list.");
        if (file.Synonyms.Count + file.Adopted.Count + file.Own.Count == 0)
            throw new InvalidOperationException("The skill additions list no entry.");

        var conceptIds = new HashSet<string>(StringComparer.Ordinal);
        var surfaceTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return new SkillAdditions(
            file.TaxonomyVersion,
            Read(ListKind.Synonyms, file.Synonyms, conceptIds, surfaceTexts),
            Read(ListKind.Adopted, file.Adopted, conceptIds, surfaceTexts),
            Read(ListKind.Own, file.Own, conceptIds, surfaceTexts));
    }

    private static List<SkillAddition> Read(
        ListKind list, IReadOnlyList<ArtefactEntry?> entries, HashSet<string> conceptIds, HashSet<string> surfaceTexts)
    {
        var additions = new List<SkillAddition>(entries.Count);
        for (var index = 0; index < entries.Count; index++)
        {
            var position = FormattableString.Invariant($"{NameOf(list)} entry {index}");
            var entry = entries[index] ?? throw Refused("an empty entry", position);

            if (entry.ConceptId is not { } conceptId || !ConceptIdPattern().IsMatch(conceptId))
                throw Refused("an invalid concept id", position);
            var followsOwnFormat = OwnConceptIdPattern().IsMatch(conceptId);
            if (list == ListKind.Own && !followsOwnFormat)
                throw Refused("an own concept id outside the own format", position);
            if (list != ListKind.Own && followsOwnFormat)
                throw Refused("an own concept id outside the own list", position);
            if (!conceptIds.Add(conceptId))
                throw Refused("a repeated concept id", position);

            if (string.IsNullOrWhiteSpace(entry.Reason))
                throw Refused("no reason", position);
            if (entry.PreferredLabel is not { } label || IsBlankOrUntrimmed(label))
                throw Refused("a blank or untrimmed preferredLabel", position);
            if (list == ListKind.Adopted && string.IsNullOrWhiteSpace(entry.FromVersion))
                throw Refused("no fromVersion", position);
            if (list != ListKind.Adopted && entry.FromVersion is not null)
                throw Refused("a fromVersion outside the adopted list", position);

            if (entry.Surfaces is not { Count: > 0 } listed)
                throw Refused("no surfaces", position);
            var surfaces = new List<SkillAdditionSurface>(listed.Count);
            for (var surface = 0; surface < listed.Count; surface++)
            {
                surfaces.Add(ReadSurface(
                    listed[surface], surfaceTexts, FormattableString.Invariant($"{position}, surface {surface}")));
            }

            if (list != ListKind.Synonyms && !string.Equals(label, surfaces[0].Text, StringComparison.OrdinalIgnoreCase))
                throw Refused("a preferredLabel that is not the first surface", position);

            additions.Add(new SkillAddition(conceptId, label, surfaces));
        }

        return additions;
    }

    private static SkillAdditionSurface ReadSurface(
        ArtefactSurface? surface, HashSet<string> surfaceTexts, string position)
    {
        if (surface?.Text is not { } text || IsBlankOrUntrimmed(text) || text.AsSpan().ContainsAny('\r', '\n'))
            throw Refused("a surface text that is blank, untrimmed or broken over two lines", position);
        if (!surfaceTexts.Add(text))
            throw Refused("a repeated surface text", position);
        if (surface.CapitalOnly is not { } capitalOnly)
            throw Refused("no capitalOnly", position);
        if (capitalOnly && !char.IsUpper(text[0]))
            throw Refused("capitalOnly on a surface that does not begin with an upper-case letter", position);

        var notBefore = surface.NotBefore ?? [];
        if (notBefore.Any(word => string.IsNullOrEmpty(word) || !word.All(char.IsLetterOrDigit)))
            throw Refused("a notBefore word that is not letters and digits alone", position);

        if (surface.Measured is not { } measured)
            throw Refused("no measured", position);
        if (measured.Ads < LeastAds)
            throw Refused("a surface in too few ads", position);
        if (measured.Read < Math.Min(HitsToRead, measured.Ads))
            throw Refused("too few hits read", position);
        if (measured.Right > measured.Read)
            throw Refused("more hits right than read", position);
        if (measured.Right * 100L < measured.Read * (long)LeastPercentRight)
            throw Refused("too few hits right", position);

        return new SkillAdditionSurface(text, capitalOnly, [.. notBefore.Select(word => word!)]);
    }

    private static bool IsBlankOrUntrimmed(string text) =>
        string.IsNullOrWhiteSpace(text) || text.Trim().Length != text.Length;

    private static string NameOf(ListKind list) => list switch
    {
        ListKind.Synonyms => "synonyms",
        ListKind.Adopted => "adopted",
        _ => "own",
    };

    private static InvalidOperationException Refused(string what, string position) =>
        new($"The skill additions have {what} at {position}.");

    private enum ListKind
    {
        Synonyms,
        Adopted,
        Own,
    }

    private sealed record ArtefactFile(
        [property: JsonPropertyName("additionsVersion")] string? AdditionsVersion,
        [property: JsonPropertyName("taxonomyVersion")] string? TaxonomyVersion,
        [property: JsonPropertyName("measuredAt")] string? MeasuredAt,
        [property: JsonPropertyName("measuredAds")] int MeasuredAds,
        [property: JsonPropertyName("synonyms")] IReadOnlyList<ArtefactEntry?>? Synonyms,
        [property: JsonPropertyName("adopted")] IReadOnlyList<ArtefactEntry?>? Adopted,
        [property: JsonPropertyName("own")] IReadOnlyList<ArtefactEntry?>? Own);

    private sealed record ArtefactEntry(
        [property: JsonPropertyName("conceptId")] string? ConceptId,
        [property: JsonPropertyName("preferredLabel")] string? PreferredLabel,
        [property: JsonPropertyName("fromVersion")] string? FromVersion,
        [property: JsonPropertyName("reason")] string? Reason,
        [property: JsonPropertyName("surfaces")] IReadOnlyList<ArtefactSurface?>? Surfaces);

    private sealed record ArtefactSurface(
        [property: JsonPropertyName("text")] string? Text,
        [property: JsonPropertyName("capitalOnly")] bool? CapitalOnly,
        [property: JsonPropertyName("notBefore")] IReadOnlyList<string?>? NotBefore,
        [property: JsonPropertyName("measured")] ArtefactMeasurement? Measured);

    private sealed record ArtefactMeasurement(
        [property: JsonPropertyName("ads")] int Ads,
        [property: JsonPropertyName("read")] int Read,
        [property: JsonPropertyName("right")] int Right);
}
