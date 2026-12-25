namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which Word list items in a typed section are an entry's text (#2465, ADR 0192 D19). Word draws the mark
/// itself, so the text does not tell "Testade betalflöden" from a job title, and a blank line above the list
/// made one of it. An item that can be the role or the employer of the entry it stands in or above is left as
/// it is (#2249).
/// </summary>
internal static class WordListText
{
    /// <summary>
    /// The section's runs with those items marked. The items a run opens with, above a later header, are a
    /// run of their own when they belong to the entry before. A section without a Word list is not touched.
    /// </summary>
    internal static List<List<CvLine>> Read(List<List<CvLine>> runs, EntryVocabulary vocabulary)
    {
        ArgumentNullException.ThrowIfNull(runs);

        if (!runs.Any(run => run.Any(line => line.Provenance.IsListItem)))
            return runs;

        var result = new List<List<CvLine>>(runs.Count);
        var entryTakesText = false;
        var headerAbove = false;
        var periodFirst = false;
        foreach (var run in runs)
        {
            if (entryTakesText && IsText(run, vocabulary))
            {
                result.Add([.. run.Select(line => line.IsListItem ? AsText(line) : line)]);
                continue;
            }

            if (EntryBoundaries.IsProseRun(run))
            {
                result.Add(run);
                continue;
            }

            periodFirst |= !headerAbove && StartsWithPeriod(run, 0);
            var opening = MarkItemsAboveAHeader(run, periodFirst, vocabulary);
            if (entryTakesText && opening > 0)
            {
                result.Add(run.GetRange(0, opening));
                result.Add(run.GetRange(opening, run.Count - opening));
            }
            else
            {
                result.Add(run);
            }

            entryTakesText = TakesText(run);
            headerAbove = entryTakesText || run.Exists(line => !line.IsListItem);
        }

        return result;
    }

    // Items, alone or with the label or the sentences they stand under.
    private static bool IsText(List<CvLine> run, EntryVocabulary vocabulary) =>
        run.All(line => !EntryBoundaries.IsDated(line.Text)
            && (line.IsListItem || EntryBoundaries.IsProseLine(line.Text)))
        && run.FindAll(line => line.IsListItem) is { Count: > 0 } items
        && !OpensAnEntry(items, vocabulary);

    // Marks the undated items that stand directly above a line that is no item and heads an entry, and counts
    // those the run opens with.
    private static int MarkItemsAboveAHeader(List<CvLine> run, bool periodFirst, EntryVocabulary vocabulary)
    {
        var opening = 0;
        for (var i = 0; i < run.Count; i++)
        {
            if (i > 0 && run[i].IsListItem && CanBeAFieldUnder(run[i - 1]))
                continue;

            var start = i;
            while (i < run.Count && IsUndatedItem(run[i]))
                i++;

            if (i == start || i == run.Count || run[i].IsListItem
                || OpensAnEntry(run.GetRange(start, i - start), vocabulary))
                continue;

            var end = Math.Max(start, i - RolesAbove(run, i, periodFirst, vocabulary));
            for (var item = start; item < end; item++)
                run[item] = AsText(run[item]);

            if (start == 0)
                opening = end;
        }

        return opening;
    }

    // The item under a period can be the header of the entry the period opens, and the item under a role written
    // alone can be its employer.
    private static bool CanBeAFieldUnder(CvLine line) =>
        DatePatterns.IsDateOnlyLine(line.Text)
        || (!IsUndatedItem(line) && !ReadsAsHeader(line) && !EntryBoundaries.IsProseLine(line.Text));

    // How many of the items above the line at i can belong to the entry it heads. All of them where the line
    // does not show that an entry starts on it.
    private static int RolesAbove(List<CvLine> run, int i, bool periodFirst, EntryVocabulary vocabulary)
    {
        if (DatePatterns.IsDateOnlyLine(run[i].Text))
            return periodFirst && StartsWithPeriod(run, i) ? 0 : i;

        // One item can be the role over a team or an employer, whatever the lines below it hold.
        if (i < 2 || !IsUndatedItem(run[i - 2]) || EntryBoundaries.IsProseLine(run[i].Text))
            return i;

        if (!ReadsAsHeader(run[i]))
            return IsRoleOverItsEmployer(run, i, vocabulary) ? 0 : i;

        if (!IsDatedOrOverItsPeriod(run, i))
            return i;

        // "Prov AB, Göteborg": the item directly above can be the role.
        var header = DatePatterns.StripTrailingDate(run[i].Text);
        return !vocabulary.IsRoleOrgLine(header) && vocabulary.IsOrganisationLine(header) ? 1 : 0;
    }

    // "Testare" over "Prov AB" over the period.
    private static bool IsRoleOverItsEmployer(List<CvLine> run, int i, EntryVocabulary vocabulary) =>
        !EntryBoundaries.IsDated(run[i].Text)
        && !vocabulary.IsOrganisation(run[i].Text)
        && !vocabulary.IsPlace(run[i].Text)
        && i + 1 < run.Count
        && !run[i + 1].IsListItem
        && !EntryBoundaries.IsProseLine(run[i + 1].Text)
        && !DatePatterns.IsDateOnlyLine(run[i + 1].Text)
        && IsDatedOrOverItsPeriod(run, i + 1);

    private static bool IsDatedOrOverItsPeriod(List<CvLine> run, int i) =>
        EntryBoundaries.IsDated(run[i].Text)
        || (i + 1 < run.Count && !run[i + 1].IsListItem && DatePatterns.IsDateOnlyLine(run[i + 1].Text));

    private static bool StartsWithPeriod(List<CvLine> run, int i) =>
        i + 1 < run.Count
        && DatePatterns.IsDateOnlyLine(run[i].Text)
        && !run[i + 1].IsListItem
        && ReadsAsHeader(run[i + 1]);

    // Under an undated entry a list can be the next undated entry, so only a dated one is known to take it.
    private static bool TakesText(List<CvLine> run) =>
        run.Exists(line => EntryBoundaries.IsDated(line.Text))
        && !run.TrueForAll(line => DatePatterns.IsDateOnlyLine(line.Text));

    // "Testare, Prov AB", or "Testare" over "Prov AB", or either of the two with a year at its end.
    private static bool OpensAnEntry(List<CvLine> items, EntryVocabulary vocabulary) =>
        ReadsAsEntry(items[0])
        || EndsInADate(items[0])
        || (items.Count > 1
            && (EndsInADate(items[1])
                || (!vocabulary.IsOrganisation(items[0].Text)
                    && (vocabulary.IsOrganisationLine(items[1].Text) || vocabulary.IsSchool(items[1].Text)))));

    private static bool EndsInADate(CvLine line) =>
        DatePatterns.StripTrailingDate(line.Text).Length < line.Text.Trim().Length;

    // "Testare, Prov AB": two fields, the second written as a name. "Byggde system, med hög kvalitet" is text.
    private static bool ReadsAsEntry(CvLine item) =>
        CvLineShapes.TryReadHeaderFields(CvLineShapes.WithoutLeadMarker(item.Text), out _, out var second, out _)
        && second.Length > 0
        && char.IsUpper(second[0]);

    private static bool ReadsAsHeader(CvLine line) =>
        CvLineShapes.TryReadHeaderFields(line.Text, out _, out _, out _);

    private static bool IsUndatedItem(CvLine line) => line.IsListItem && !EntryBoundaries.IsDated(line.Text);

    private static CvLine AsText(CvLine line) => line with { IsListText = true };
}
