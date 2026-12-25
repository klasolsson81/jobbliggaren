namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// An entry's description lines (#2353, senior-cto-advisor D11): the entry's block without its
/// header line (<see cref="EntryHeader"/>), the lines above it, its period lines, its organisation line
/// and a role line under an employer line (#2420), each line trimmed and otherwise verbatim. The segmenter stores them, with the
/// lines its typed reading attached to the entry (#2347), as the entry's description, and the review
/// reads the same lines from an entry stored before the segmenter did (#487 review side, #534
/// improve side).
/// </summary>
internal static class EntryDescription
{
    internal static string? Text(string entryText, string? title, string? organization) =>
        Lines(entryText, title, organization) is { Count: > 0 } lines ? string.Join('\n', lines) : null;

    /// <summary>
    /// The description with the lines the typed reading attached to the entry (#2347): the lines
    /// above its anchor, its own description lines, then the runs below it, in document order and
    /// verbatim. Attached lines never pass the header, period or organisation filter.
    /// </summary>
    internal static string? Text(
        string entryText, string? title, string? organization, IReadOnlyList<string> above,
        IEnumerable<IReadOnlyList<string>> below)
    {
        ArgumentNullException.ThrowIfNull(above);
        ArgumentNullException.ThrowIfNull(below);

        List<string> lines = [.. above, .. Lines(entryText, title, organization), .. below.SelectMany(run => run)];
        return lines.Count > 0 ? string.Join('\n', lines) : null;
    }

    internal static IReadOnlyList<string> Lines(string entryText, string? title, string? organization)
    {
        ArgumentNullException.ThrowIfNull(entryText);

        var lines = entryText
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();

        var description = new List<string>(lines.Count);
        var header = EntryHeader.LineIndex(lines);
        var first = IsEmployerAboveItsRole(lines, header, title, organization) ? header + 2 : header + 1;
        for (var i = first; i < lines.Count; i++)
        {
            var line = lines[i];

            // A line that is purely the period ("2013–2021", "01/2022 – nuvarande") is not a bullet.
            // A UNION of two predicates, deliberately not one (#1060 β-3 follow-up): neither subsumes
            // the other, in either direction. The axes live behind DatePatterns.IsDateOnlyLine's
            // docblock, which names DatePatternsDateOnlyLineTests as the adjudicating InlineData;
            // ReviewTextPeriodLineUnionTests and DateModelWideningReviewSideTests pin what a
            // released date row would do to the review.
            if (PeriodParser.TryParse(line, out _, out _, out _) || DatePatterns.IsDateOnlyLine(line))
                continue;

            // The organisation on its own line (the "Title\nCompany\nDates" layout) is not a bullet.
            if (!string.IsNullOrWhiteSpace(organization)
                && string.Equals(line, organization, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            description.Add(line);
        }

        return description;
    }

    // "Exempel AB" / "Montör" (#2420): the header line is the organisation and the line under it the title,
    // each without the date that may end it, as EmployerFirstHeader reads them.
    private static bool IsEmployerAboveItsRole(
        List<string> lines, int header, string? title, string? organization) =>
        !string.IsNullOrWhiteSpace(title)
        && !string.IsNullOrWhiteSpace(organization)
        && header + 1 < lines.Count
        && string.Equals(WithoutDate(lines[header]), organization, StringComparison.Ordinal)
        && string.Equals(WithoutDate(lines[header + 1]), title, StringComparison.Ordinal);

    private static string WithoutDate(string line) => DatePatterns.StripTrailingDate(line).Trim();
}
