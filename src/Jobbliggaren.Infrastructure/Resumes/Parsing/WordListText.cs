namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which Word list items in a typed section are an entry's text (#2465, ADR 0192 D19). Word draws the mark
/// itself, so the text does not tell "Testade betalflöden" from a job title, and a blank line above the list
/// made one of it. An item that can be an entry's header as well as its text is left as it is.
/// </summary>
internal static class WordListText
{
    /// <summary>
    /// The section's runs with those items marked. The items a run opens with, above a later header, are a
    /// run of their own when they belong to the entry before. A section without a Word list is not touched.
    /// </summary>
    internal static List<List<CvLine>> Read(List<List<CvLine>> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        if (!runs.Any(run => run.Any(line => line.Provenance.IsListItem)))
            return runs;

        var result = new List<List<CvLine>>(runs.Count);
        var entryTakesText = false;
        var periodFirst = false;
        foreach (var run in runs)
        {
            if (entryTakesText && IsText(run))
            {
                result.Add([.. run.Select(line => line.IsListItem ? AsText(line) : line)]);
                continue;
            }

            if (EntryBoundaries.IsProseRun(run))
            {
                result.Add(run);
                continue;
            }

            periodFirst |= !entryTakesText && StartsWithPeriod(run, 0);
            var opening = MarkItemsAboveAHeader(run, periodFirst);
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
        }

        return result;
    }

    // Items, alone or with the label or the sentences they stand under.
    private static bool IsText(List<CvLine> run) =>
        run.All(line => !EntryBoundaries.IsDated(line.Text)
            && (line.IsListItem || EntryBoundaries.IsProseLine(line.Text)))
        && !AllReadAsEntries(run.FindAll(line => line.IsListItem));

    // Marks the undated items that stand directly above a line that is no item and can be a header, and
    // counts those the run opens with.
    private static int MarkItemsAboveAHeader(List<CvLine> run, bool periodFirst)
    {
        var opening = 0;
        for (var i = 0; i < run.Count; i++)
        {
            if (IsHeaderUnderItsPeriod(run, i))
                continue;

            var start = i;
            while (i < run.Count && IsUndatedItem(run[i]))
                i++;

            if (i == start || i == run.Count || run[i].IsListItem || !CanHeadAnEntry(run, i, periodFirst)
                || AllReadAsEntries(run.GetRange(start, i - start)))
            {
                continue;
            }

            for (var item = start; item < i; item++)
                run[item] = AsText(run[item]);

            if (start == 0)
                opening = i;
        }

        return opening;
    }

    // "2015 - 2018" over the item: the line under a period that opens a run is the entry's header line
    // (EntryHeader), and the header line is no part of the description.
    private static bool IsHeaderUnderItsPeriod(List<CvLine> run, int i) =>
        i == 1 && run[i].IsListItem && DatePatterns.IsDateOnlyLine(run[0].Text);

    // The item above a period, or above a single field over a period, can be the role. Not above a period in a
    // section whose entries start with theirs.
    private static bool CanHeadAnEntry(List<CvLine> run, int i, bool periodFirst) =>
        DatePatterns.IsDateOnlyLine(run[i].Text)
            ? periodFirst && StartsWithPeriod(run, i)
            : !EntryBoundaries.IsProseLine(run[i].Text)
                && (ReadsAsHeader(run[i]) || i + 1 == run.Count || !DatePatterns.IsDateOnlyLine(run[i + 1].Text));

    private static bool StartsWithPeriod(List<CvLine> run, int i) =>
        i + 1 < run.Count
        && DatePatterns.IsDateOnlyLine(run[i].Text)
        && !run[i + 1].IsListItem
        && ReadsAsHeader(run[i + 1]);

    // An undated list can be a list of entries, so nothing below it is known to be text.
    private static bool TakesText(List<CvLine> run) =>
        run.Any(line => !line.IsListItem)
        || (run.Any(line => EntryBoundaries.IsDated(line.Text)) && !run.All(line => DatePatterns.IsDateOnlyLine(line.Text)));

    private static bool AllReadAsEntries(List<CvLine> items) => items.All(ReadsAsEntry);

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
