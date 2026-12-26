using System.Text;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// The words the taxonomy files under its occupation-names (#2365, #2213, ADR 0180 Amendment 2026-12-24):
/// its job titles ("Lastbilschaufför") and the names' alternative labels, from the committed
/// <c>occupation-words.v30.json</c> read by <see cref="OccupationWordsLoader"/>.
/// <see cref="OccupationNameIndex"/> resolves each word to its names and groups, and
/// <see cref="OccupationTitles"/> asks only whether a text is one of them (#2574).
/// </summary>
internal sealed class OccupationWords(IReadOnlyList<OccupationWord> words)
{
    internal IReadOnlyList<OccupationWord> All { get; } = words;

    /// <summary>
    /// How a word is compared: NFC, lower case, and without spaces and hyphens, so "frontend utvecklare",
    /// "Frontend-utvecklare" and "Frontendutvecklare" are one word. Diacritics are not folded. The generator
    /// merges words by the same key, so no two words of the artefact share one.
    /// </summary>
    internal static string KeyOf(string text)
    {
        var key = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormC))
        {
            if (!char.IsWhiteSpace(c) && c is not ('-' or '\u2010' or '\u2011' or '\u2013'))
                key.Append(char.ToLowerInvariant(c));
        }
        return key.ToString();
    }
}

/// <summary>
/// One word and the concept ids of the occupation-names it is filed under. A refused word is one that must
/// not be proposed from a CV; <c>tools/occupation-words/refused-words.v30.json</c> holds the reason.
/// </summary>
internal sealed record OccupationWord(string Word, IReadOnlyList<string> OccupationNameIds, bool Refused);
