namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// The labels that stand as a word of their own in a running text (#2365, ADR 0210). A label that is one
/// word is too weak to be matched by its stem there: "bakade" would give "Bakelser" and "vila" would give
/// "ViLA". A surface of our own additions is not read here: <see cref="WrittenSurface"/> decides for it.
/// </summary>
internal static class WrittenLabels
{
    // Up to this length a name and an ordinary word are too often spelled the same ("Såg", "Bas", "Dos").
    private const int ShortLabel = 3;

    internal static IEnumerable<SkillForm> In(string text, SkillTaxonomyIndex index)
    {
        var opensSentence = true;
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var first = opensSentence;
            foreach (var part in PartsOf(word))
            {
                if (index.IsLabel(part))
                {
                    foreach (var form in index.ResolveForms(part))
                    {
                        // A label that is a stop word ("Vi", an editor) has no lexeme and is never read here.
                        if (form.AsWritten is null
                            && form.Lexemes.Count == 1
                            && StandsAsWritten(part, form.MatchedOn, first))
                            yield return form;
                    }
                }

                first = false;
            }

            opensSentence = word[^1] is '.' or ':' or '!' or '?';
        }
    }

    // "Java-utvecklare" and "HTML/CSS" name what their parts name, and "CI/CD" is a label itself.
    private static IEnumerable<string> PartsOf(string word)
    {
        var whole = Bare(word);
        if (whole.Length < 2)
            return [];

        var parts = whole.Split('/', '-');
        return parts.Length == 1 ? [whole] : parts.Select(Bare).Where(part => part.Length > 1).Prepend(whole);
    }

    private static string Bare(string word)
    {
        var start = 0;
        var end = word.Length;
        while (start < end && !char.IsLetterOrDigit(word[start]))
            start++;
        while (end > start && !char.IsLetterOrDigit(word[end - 1]) && word[end - 1] is not ('#' or '+'))
            end--;

        return word[start..end];
    }

    // The same letters and the same capitals, the first letter aside. For a short label the first letter
    // counts too, and a capital that only opens a sentence is no evidence of a name.
    private static bool StandsAsWritten(string word, string label, bool opensSentence)
    {
        if (!word.AsSpan(1).SequenceEqual(label.AsSpan(1)))
            return false;

        return label.Length > ShortLabel
            || (word[0] == label[0] && !(opensSentence && char.IsUpper(word[0]) && !word.AsSpan(1).ContainsAnyInRange('A', 'Z')));
    }
}
