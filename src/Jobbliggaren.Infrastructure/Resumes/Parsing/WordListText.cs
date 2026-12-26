namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which Word list items in a typed section are an entry's text (#2465, ADR 0192 D19). Word draws the mark
/// itself, so the text does not tell "Testade betalflöden" from a job title, and a blank line above the list
/// made one of it. An item that can be the role or the employer of the entry it stands in or above is left as
/// it is (#2249), and so is every item where nothing shows that it is text or that another entry starts below it.
/// </summary>
internal static class WordListText
{
    // An entry's role, employer, place and period.
    private const int EntryFields = 4;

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
            var opening = MarkItemsAboveAHeader(run, periodFirst, entryTakesText, vocabulary);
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

    // Items, alone or under a label or a sentence. Items over a sentence can be a role and its employer.
    private static bool IsText(List<CvLine> run, EntryVocabulary vocabulary) =>
        run.All(line => !EntryBoundaries.IsDated(line.Text)
            && (line.IsListItem || (EntryBoundaries.IsProseLine(line.Text) && !IsHeaderBeforeItsColon(line))))
        && (!run[0].IsListItem || run.All(line => line.IsListItem))
        && run.FindAll(line => line.IsListItem) is { Count: > 0 } items
        && !OpensAnEntry(items, vocabulary);

    // Marks the undated items that stand directly above a line that is no item and heads an entry, and counts
    // those the run opens with.
    private static int MarkItemsAboveAHeader(
        List<CvLine> run, bool periodFirst, bool entryTakesText, EntryVocabulary vocabulary)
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

            // Without a date above the items no entry is known to take them, and a header found below them would
            // leave the entry they can be without fields.
            if (start == 0 ? !entryTakesText : !run.GetRange(0, start).Exists(line => EntryBoundaries.IsDated(line.Text)))
                continue;

            var leaveRun = start == 0;
            var end = Math.Max(start, i - RolesAbove(run, i, periodFirst, leaveRun, vocabulary));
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
    // does not show that an entry starts on it. leaveRun: the items marked here go to the entry before the run.
    private static int RolesAbove(
        List<CvLine> run, int i, bool periodFirst, bool leaveRun, EntryVocabulary vocabulary)
    {
        if (DatePatterns.IsDateOnlyLine(run[i].Text))
            return periodFirst && StartsWithPeriod(run, i) ? 0 : i;

        // One item can be the role over a team or an employer, whatever the lines below it hold.
        if (i < 2 || !IsUndatedItem(run[i - 2]) || EntryBoundaries.IsProseLine(run[i].Text))
            return i;

        if (StartsWithAPlace(run[i], vocabulary))
            return i;

        // A role over its employer is not found as a header below items that stay in its run, so marking them
        // would only take the fields of the entry they may be.
        if (!ReadsAsHeader(run[i]))
            return leaveRun && StartsATwoLineHeader(run, i, vocabulary) ? 0 : i;

        if (!IsDatedOrOverItsPeriod(run, i) || !HeadsAnEntry(run[i], vocabulary))
            return i;

        // "Prov AB, Göteborg" or "Prov AB - Göteborg": the item directly above can be the role, unless it has a mark
        // in its text.
        var header = DatePatterns.StripTrailingDate(run[i].Text);
        return !CvLineShapes.IsMarkerLed(run[i - 1].Text)
            && !vocabulary.IsRoleOrgLine(header)
            && !IsEmployerThenRole(header, vocabulary)
            && (vocabulary.IsOrganisation(header) || vocabulary.IsEmployerLine(header)) ? 1 : 0;
    }

    // Two fields, the second written as a name or an organisation. "Kassa, lager och kundservice" is a detail of the
    // entry above it, and "Kista, Stockholm" can be its address: only an organisation shows that a place ends a header.
    private static bool HeadsAnEntry(CvLine line, EntryVocabulary vocabulary)
    {
        var header = DatePatterns.StripTrailingDate(line.Text);
        return !header.Contains(':', StringComparison.Ordinal)
            && (vocabulary.IsRoleOrgLine(header) || ReadsAsEntry(line))
            && (!vocabulary.IsCommaPlaceLine(header) || vocabulary.IsOrganisation(header));
    }

    private static bool IsEmployerThenRole(string header, EntryVocabulary vocabulary) =>
        CvLineShapes.TryReadHeaderFields(header, out var first, out var second, out var separator)
        && vocabulary.EmployerFirst.IsEmployerThenRole(first, second, separator);

    // "Testare" over "Prov AB" over the period.
    private static bool StartsATwoLineHeader(List<CvLine> run, int i, EntryVocabulary vocabulary) =>
        !EntryBoundaries.IsDated(run[i].Text)
        && !vocabulary.IsOrganisation(run[i].Text)
        && i + 1 < run.Count
        && !run[i + 1].IsListItem
        && !EntryBoundaries.IsProseLine(run[i + 1].Text)
        && !DatePatterns.IsDateOnlyLine(run[i + 1].Text)
        && !StartsWithAPlace(run[i + 1], vocabulary)
        && IsDatedOrOverItsPeriod(run, i + 1);

    // "Göteborg" or "Göteborg, Sverige": where the entry above it was, and no header of its own.
    private static bool StartsWithAPlace(CvLine line, EntryVocabulary vocabulary)
    {
        var text = DatePatterns.StripTrailingDate(line.Text.Trim()).Trim();
        return vocabulary.IsPlace(CvLineShapes.TryReadHeaderFields(text, out var first, out _, out _) ? first : text);
    }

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

    // "Testare, Prov AB", or "Testare" over "Prov AB" in either order, or a year in an item that can be one of the
    // entry's fields: "2015 - 2018, Malmö", "(2015 - 2018)" and "Sommaren 2019" are periods too.
    private static bool OpensAnEntry(List<CvLine> items, EntryVocabulary vocabulary) =>
        items.Take(EntryFields).Any(item => DatePatterns.Year().IsMatch(item.Text))
        || ReadsAsEntry(items[0])
        || vocabulary.IsRoleOrgLine(items[0].Text)
        || (items.Count > 1
            && (IsRoleOverItsEmployer(items[0], items[1], vocabulary)
                || vocabulary.EmployerFirst.TryReadStacked([items[0].Text, items[1].Text], out _, out _)));

    // "Provhuset, Provstad" under a line of one field is an employer or a school and its town, also when no
    // vocabulary knows either.
    private static bool IsRoleOverItsEmployer(CvLine role, CvLine employer, EntryVocabulary vocabulary) =>
        (!ReadsAsHeader(role) && ReadsAsEntry(employer))
        || (IsNoOrganisation(role.Text, vocabulary)
            && (vocabulary.IsOrganisationLine(employer.Text) || vocabulary.IsSchool(employer.Text)));

    // "Area Manager SE" ends in an organisation's form that is also a region's code.
    private static bool IsNoOrganisation(string text, EntryVocabulary vocabulary) =>
        !vocabulary.IsOrganisation(text) || vocabulary.EmployerFirst.EndsInARegionCode(text);

    // "Testare, Prov AB": two fields, the second written as a name. "Byggde system, med hög kvalitet" and "Teknik:
    // Java, Azure" are text.
    private static bool ReadsAsEntry(CvLine item) =>
        !item.Text.Contains(':', StringComparison.Ordinal)
        && CvLineShapes.TryReadHeaderFields(CvLineShapes.WithoutLeadMarker(item.Text), out _, out var second, out _)
        && second.Length > 0
        && char.IsUpper(second[0]);

    // "Säljare - Provhuset:" over its list.
    private static bool IsHeaderBeforeItsColon(CvLine line) =>
        CvLineShapes.TryReadEntryFields(line.Text, out _, out var second, out _)
        && second.Length > 0
        && char.IsUpper(second[0]);

    private static bool ReadsAsHeader(CvLine line) =>
        CvLineShapes.TryReadHeaderFields(line.Text, out _, out _, out _);

    private static bool IsUndatedItem(CvLine line) => line.IsListItem && !EntryBoundaries.IsDated(line.Text);

    private static CvLine AsText(CvLine line) => line with { IsListText = true };
}
