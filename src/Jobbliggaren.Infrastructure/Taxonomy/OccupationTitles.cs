using System.Collections.Frozen;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// Is a text, whole, the name of an occupation (#2574)? The names are the JobTech occupation-names of the
/// committed snapshot, each read into its heads (<see cref="OccupationNameHeadRule"/>), and the words filed
/// under them (<see cref="OccupationWords"/>). It says nothing about which occupation: that, and the words
/// a CV must never be proposed, stay with <see cref="OccupationNameIndex"/>. A refused word is still the
/// name of an occupation, so it counts here.
///
/// <para>Read from the committed files and not from the database, because the CV segmenter that asks is
/// synchronous. <c>AddCvParsing</c> loads it when the host is built, so a malformed file stops the host and
/// not an import.</para>
/// </summary>
internal static class OccupationTitles
{
    private static readonly Lazy<FrozenSet<string>> Names = new(Load);

    internal static bool Contains(string text) =>
        IsValidText(text) && Names.Value.Contains(OccupationWords.KeyOf(text));

    // Text out of a PDF can hold half a surrogate pair, and the key's normalization throws on it.
    private static bool IsValidText(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i]))
                continue;

            if (!char.IsSurrogatePair(text, i))
                return false;

            i++;
        }

        return true;
    }

    /// <summary>Loads the names now. The number of names, so that a caller can see there are any.</summary>
    internal static int EnsureLoaded() => Names.Value.Count;

    private static FrozenSet<string> Load()
    {
        var heads = OccupationNameHeadRuleLoader.Load();
        var names = TaxonomySnapshotLoader.Load().OccupationFields
            .SelectMany(field => field.Occupations)
            .SelectMany(occupation => heads.HeadsOf(occupation.Label));

        return names.Concat(OccupationWordsLoader.Load().All.Select(word => word.Word))
            .Select(OccupationWords.KeyOf)
            .Where(key => key.Length > 0)
            .ToFrozenSet(StringComparer.Ordinal);
    }
}
