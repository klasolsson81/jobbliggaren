namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// Removes the words of a text that are shaped like an e-mail address or a web address (#2365, ADR 0210).
/// The word tokeniser splits an address into its parts, and "com" is a taxonomy label.
/// </summary>
internal static class WebAddressTokens
{
    /// <summary>
    /// The text without its addresses. <paramref name="isLabel"/> tells a name written like a host name
    /// ("ASP.NET") from an address.
    /// </summary>
    internal static string Remove(string text, Func<string, bool> isLabel)
    {
        var kept = new List<string>();
        var afterAddress = false;
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            // "anna@example .com" is one address that a PDF broke with a space. ".NET" elsewhere is a name.
            afterAddress = IsAddress(word, isLabel) || (afterAddress && word[0] == '.');
            if (!afterAddress)
                kept.Add(word);
        }

        return string.Join(' ', kept);
    }

    private static bool IsAddress(string word, Func<string, bool> isLabel)
    {
        if (word.Contains('@') || word.Contains("://", StringComparison.Ordinal))
            return true;

        // "exempel.com/anna", "(exempel.com)" and "se:exempel.com" each hold one host-shaped run.
        var start = 0;
        for (var i = 0; i <= word.Length; i++)
        {
            if (i < word.Length && (char.IsLetterOrDigit(word[i]) || word[i] is '.' or '-' or '_'))
                continue;

            var run = word[start..i].Trim('.', '-');
            if (IsHostShaped(run) && !isLabel(run))
                return true;
            start = i + 1;
        }

        return false;
    }

    private static bool IsHostShaped(string run)
    {
        var lastDot = run.LastIndexOf('.');
        return lastDot > 0
            && run.Length - lastDot > 2
            && run.AsSpan(lastDot + 1).IndexOfAnyExcept(AsciiLetters) < 0;
    }

    private static readonly System.Buffers.SearchValues<char> AsciiLetters =
        System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ");
}
