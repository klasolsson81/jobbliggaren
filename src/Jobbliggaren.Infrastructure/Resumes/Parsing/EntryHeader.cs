namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which of an entry's lines is its header line (#2353, senior-cto-advisor D11): the first line, or
/// the second when the first carries nothing but a period (#1060 β-1, a template that renders the
/// period cell before the role cell). The field reader splits this line and the description starts
/// after it, so the two read the same line as the header.
/// </summary>
internal static class EntryHeader
{
    /// <summary>The index of the header line among the entry's trimmed, non-empty lines.</summary>
    internal static int LineIndex(IReadOnlyList<string> lines) =>
        lines.Count >= 2 && DatePatterns.StripTrailingDate(lines[0]).Length == 0 ? 1 : 0;

    /// <summary>
    /// The entry's lines with its <paramref name="period"/> written last on the header line, or alone on its own (#2465):
    /// "Testare, Prov AB (2020 - 2023)", "Testare (2020 - 2023), Prov AB" and "2020 - 2023: Testare, Prov AB" as
    /// "Testare, Prov AB, 2020 - 2023", and the line "(2020 - 2023)" without its brackets. Only the text already read as the
    /// entry's period is moved, so no word is lost.
    /// </summary>
    internal static IReadOnlyList<string> WithPeriodLast(IReadOnlyList<string> lines, string? period)
    {
        if (string.IsNullOrEmpty(period))
            return lines;

        var inBrackets = $"({period})";
        return [.. lines.Select((line, i) =>
            line.Trim() == inBrackets ? period : i == 0 ? WithPeriodLast(line.Trim(), period, inBrackets) : line)];
    }

    // The comma before the period keeps "Testare, Mars (2020 - 2023)" from being read as the month Mars 2020. A list mark
    // is no part of a field.
    private static string WithPeriodLast(string line, string period, string inBrackets)
    {
        var text = CvLineShapes.WithoutLeadMarker(line);
        if (text.IndexOf(inBrackets, StringComparison.Ordinal) is > 0 and var at)
        {
            // "Konsult, Studio (2005 - 2010) Design" holds its brackets in a name.
            var after = text[(at + inBrackets.Length)..].TrimEnd(BesideAPeriod);
            if (after.Trim() is "." or "")
                after = string.Empty;

            return after.TrimStart() is { Length: > 0 } rest && char.IsLetterOrDigit(rest[0])
                ? line
                : $"{text[..at].TrimEnd()}{after}, {period}";
        }

        // A bare year first on the line can be part of a name ("2000 Provare AB"), and one in brackets is none.
        var first = text.StartsWith(inBrackets, StringComparison.Ordinal) ? inBrackets : period;
        return first.Length > YearLength
            && text.StartsWith(first, StringComparison.Ordinal)
            && text[first.Length..].TrimStart(BesideAPeriod) is { Length: > 0 } header
            && char.IsUpper(header[0])
                ? $"{header}, {period}"
                : line;
    }

    /// <summary>The text without the marks and the spaces that stand between it and a name before it: ", 2019 - 2023".</summary>
    internal static string WithoutSeparator(string text) => text.TrimStart(BesideAPeriod).TrimEnd();

    private const int YearLength = 4;

    private static readonly char[] BesideAPeriod =
        [' ', '\t', '\u00A0', ':', ',', ';', '|', '-', '\u2010', '\u2011', '–', '—'];
}
