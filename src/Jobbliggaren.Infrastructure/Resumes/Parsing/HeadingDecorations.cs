using System.Text;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The decorations a list heading is written with (#2365, ADR 0195 D9): a list mark or a number in
/// front of it, one word in a parenthesis after it, letter spacing, and two headings joined by a slash.
/// FORM, so it lives in C# and not in the lexicon (ADR 0108 §2). It looks no word up: the detector asks
/// the lexicon whether the parts are headings and whether the word in the parenthesis is a qualifier.
/// </summary>
internal static class HeadingDecorations
{
    /// <summary>What a decorated line holds once its decorations are taken off.</summary>
    /// <param name="First">The heading text, or the text before the slash.</param>
    /// <param name="Second">The text after the slash, when the line holds one slash.</param>
    /// <param name="Qualifier">The word in the trailing parenthesis, when the line ends in one.</param>
    /// <param name="Marker">The list mark the line opens with, when it opens with one.</param>
    /// <param name="Numbered">The line opens with a list number.</param>
    internal readonly record struct Reading(string First, string? Second, string? Qualifier, char? Marker, bool Numbered);

    /// <summary>
    /// Takes the decorations off a heading text, each at most once and in this order: the mark or the
    /// number, the parenthesis, the letter spacing, the slash. False when the text carries none.
    /// </summary>
    internal static bool TryRead(string heading, out Reading reading)
    {
        var text = heading.Trim();

        char? marker = null;
        var numbered = false;
        if (CvLineShapes.TryLeadMarker(text, out var glyph))
        {
            marker = glyph;
            text = CvLineShapes.WithoutLeadMarker(text);
        }
        else if (CvLineShapes.TryLeadEnumerator(text, out var rest))
        {
            numbered = true;
            text = rest;
        }

        string? qualifier = null;
        if (TryTrailingWord(text, out var head, out var word))
        {
            qualifier = word;
            text = head;
        }

        var spaced = TryCloseLetterSpacing(text, out var closed);
        if (spaced)
            text = closed;

        string? second = null;
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        if (slash > 0 && slash == text.LastIndexOf('/'))
        {
            var left = text[..slash].TrimEnd();
            var right = text[(slash + 1)..].TrimStart();
            if (left.Length > 0 && right.Length > 0)
            {
                text = left;
                second = right;
            }
        }

        reading = new Reading(text, second, qualifier, marker, numbered);
        return text.Length > 0 && (marker is not null || numbered || qualifier is not null || spaced || second is not null);
    }

    /// <summary>
    /// The text ends in a parenthesis that holds one word, with no white space and no parenthesis
    /// inside it, and text stands in front of it.
    /// </summary>
    internal static bool TryTrailingWord(string text, out string head, out string word)
    {
        head = word = string.Empty;
        var trimmed = text.TrimEnd();
        var open = trimmed.LastIndexOf('(');
        if (open <= 0 || !trimmed.EndsWith(')'))
            return false;

        var inner = trimmed[(open + 1)..^1];
        if (inner.Length == 0 || inner.Any(c => char.IsWhiteSpace(c) || c == ')'))
            return false;

        head = trimmed[..open].TrimEnd();
        word = inner;
        return head.Length > 0;
    }

    // "K O M P E T E N S E R": every character is a letter with white space before it. Two or more
    // spaces are a word gap. A character that is no letter is refused, so a spaced line holding a
    // separator ("I T - K U N S K A P E R") is not closed into a word (dotnet-architect V1).
    private static bool TryCloseLetterSpacing(string text, out string closed)
    {
        closed = string.Empty;
        var builder = new StringBuilder(text.Length);
        var gap = 0;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                gap++;
                continue;
            }

            if (!char.IsLetter(c) || (builder.Length > 0 && gap == 0))
                return false;

            if (gap >= 2)
                builder.Append(' ');

            builder.Append(c);
            gap = 0;
        }

        if (builder.Length < 2)
            return false;

        closed = builder.ToString();
        return true;
    }
}
