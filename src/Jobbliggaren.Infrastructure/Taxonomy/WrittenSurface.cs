namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// When a surface of the skill additions stands as written in a text (#2368, ADR 0213). A stem is not enough
/// for these words: ".NET" shares its stem with every ".net" address, and "Excel" and "React" with English verbs.
/// <c>tools/skill-additions/stands-as-written.cases.json</c> defines the rule, for this type and for the
/// measuring tool.
/// </summary>
internal sealed class WrittenSurface(SkillAdditionSurface surface)
{
    /// <summary>
    /// True when the surface stands at one place in the text at least: the same characters ignoring case,
    /// with no letter or digit on either side, and in keeping with <c>CapitalOnly</c> and <c>NotBefore</c>.
    /// </summary>
    internal bool StandsIn(string text)
    {
        for (var start = 0; start < text.Length; start++)
        {
            if (start > 0 && char.IsLetterOrDigit(text[start - 1]))
                continue;

            var end = EndOfMatch(text, start);
            if (end < 0 || (end < text.Length && char.IsLetterOrDigit(text[end])))
                continue;

            // The loader admits CapitalOnly only on a surface whose first character is its first letter.
            if (surface.CapitalOnly && !char.IsUpper(text[start]))
                continue;

            if (!IsExcludedByTheNextWord(text, end))
                return true;
        }

        return false;
    }

    // The index after the match, or -1. One blank in the surface stands for any run of blanks in the text.
    private int EndOfMatch(string text, int start)
    {
        var at = start;
        foreach (var expected in surface.Text)
        {
            if (at >= text.Length)
                return -1;

            if (IsBlank(expected))
            {
                if (!IsBlank(text[at]))
                    return -1;
                while (at < text.Length && IsBlank(text[at]))
                    at++;
            }
            else if (char.ToUpperInvariant(text[at]) == char.ToUpperInvariant(expected))
            {
                at++;
            }
            else
            {
                return -1;
            }
        }

        return at;
    }

    // Blanks and hyphens join two words into one name ("Azure DevOps", "React-Native"). Any other character,
    // a line break included, parts them.
    private bool IsExcludedByTheNextWord(string text, int end)
    {
        if (surface.NotBefore.Count == 0)
            return false;

        var start = end;
        while (start < text.Length && (IsBlank(text[start]) || text[start] == '-'))
            start++;
        var stop = start;
        while (stop < text.Length && char.IsLetterOrDigit(text[stop]))
            stop++;

        foreach (var word in surface.NotBefore)
        {
            if (text.AsSpan(start, stop - start).Equals(word, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool IsBlank(char c) => char.IsWhiteSpace(c) && c is not ('\r' or '\n');
}
