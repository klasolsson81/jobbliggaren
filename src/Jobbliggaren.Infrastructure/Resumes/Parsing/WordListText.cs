using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which Word list items in a typed section are an entry's text (#2465, ADR 0192 D19). Word draws the mark
/// itself, so the text does not tell "Testade betalflöden" from a job title, and a blank line above the list
/// made one of it. An item that can be the role or the employer of the entry it stands in or above is left as
/// it is (#2249), and so is every item where nothing shows that it is text or that another entry starts below it.
/// </summary>
internal static partial class WordListText
{
    // An entry's role, employer, place and period.
    private const int EntryFields = 4;

    /// <summary>
    /// The section's runs with those items marked. The items a run opens with, above a later header, are a
    /// run of their own when they belong to the entry before. A section without a Word list is not touched.
    /// </summary>
    internal static List<List<CvLine>> Read(
        List<List<CvLine>> runs, ParsedSectionKind kind, EntryVocabulary vocabulary)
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
            if (entryTakesText && IsText(run, kind, vocabulary))
            {
                result.Add([.. run.Select(AsText)]);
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

    // Items, alone or, in a job, with lines that are no items: a label or a sentence above them, any detail below the
    // first of them. A run in a label's scope is prose already and needs no answer here. In an education the other line
    // can be a degree or its school: "Gymnasium:" over "Provgymnasiet".
    private static bool IsText(List<CvLine> run, ParsedSectionKind kind, EntryVocabulary vocabulary) =>
        run.TrueForAll(line => !EntryBoundaries.IsDated(line.Text))
        && run.FindAll(line => line.IsListItem) is { Count: > 0 } items
        && !OpensAnEntry(items, vocabulary)
        && (items.Count == run.Count
            || (kind != ParsedSectionKind.Education
                && run.TakeWhile(line => !line.IsListItem).All(line => EntryBoundaries.IsProseLine(line.Text))
                && run.TrueForAll(line => line.IsListItem || !CanHeadAnEntry(line, vocabulary))
                && (IsAListUnderSentences(run, items[0], vocabulary)
                    || (PastTense().IsMatch(items[0].Text) && !HoldsARoleOverItsEmployer(run)))));

    // "Säljare" over "Provhuset", which no vocabulary has to know.
    private static bool HoldsARoleOverItsEmployer(List<CvLine> run) =>
        run.Zip(run.Skip(1)).Any(pair => IsOneField(pair.First) && IsOneField(pair.Second));

    private static bool IsOneField(CvLine line) => !line.IsListItem && !EntryBoundaries.IsProseLine(line.Text);

    // An undated role and its employer can stand over any line. They are no list under a label or a sentence, and no role
    // or employer opens as a task does: "Testade betalflöden".
    private static bool IsAListUnderSentences(List<CvLine> run, CvLine firstItem, EntryVocabulary vocabulary) =>
        !run[0].IsListItem
        && !NamesAnOrganisation(firstItem, vocabulary)
        && run.TrueForAll(line => line.IsListItem || EntryBoundaries.IsProseLine(line.Text));

    // "Testade", "Byggde", "Sålde", "Körde", "Köpte" or "Skötte" before a word in small letters. Roles that end so are left
    // out: "Kronofogde i", "Kyrkoherde i", "Garde manger", "Trade marketing manager", "Arcade manager", "Upgrade manager".
    [GeneratedRegex(
        @"^(?:\p{L}{3,}(?<![cç]|gr)ade|\p{L}+(?:[djlv]de|(?<![Ff]o)gde|(?<![Hh]e|[Gg]a)rde|[kp]te|ötte)) \p{Ll}",
        RegexOptions.CultureInvariant)]
    private static partial Regex PastTense();

    // A header that reads as a sentence by its last mark: "Säljare - Provhuset:", "Säljare, Provhuset 2015 - 2018:" and
    // the role "Vik. adj.".
    private static bool CanHeadAnEntry(CvLine line, EntryVocabulary vocabulary) =>
        IsHeaderBeforeItsMark(line, vocabulary) || EducationRuns.IsAbbreviation(line.Text)
        || HoldsAPeriod(line.Text) || EndsInAYear(line.Text);

    // "Kandidatexamen i ekonomi." over "Exempeluniversitetet".
    private static bool NamesAnOrganisation(CvLine item, EntryVocabulary vocabulary) =>
        vocabulary.IsOrganisationLine(item.Text) || vocabulary.IsSchool(item.Text);

    // Marks the undated items that stand directly above a line that is no item and heads an entry, and counts
    // those the run opens with.
    private static int MarkItemsAboveAHeader(
        List<CvLine> run, bool periodFirst, bool entryTakesText, EntryVocabulary vocabulary)
    {
        var opening = 0;
        var firstDated = run.FindIndex(line => EntryBoundaries.IsDated(line.Text));
        for (var i = 0; i < run.Count; i++)
        {
            if (i > 0 && run[i].IsListItem && CanBeAFieldUnder(run, i - 1, vocabulary))
                continue;

            var start = i;
            while (i < run.Count && IsUndatedItem(run[i]))
                i++;

            if (i == start || i == run.Count || run[i].IsListItem
                || OpensAnEntry(run.GetRange(start, i - start), vocabulary))
                continue;

            // Without a date above the items no entry is known to take them, and a header found below them would
            // leave the entry they can be without fields. In a run without a date no header is found below them.
            if (start == 0 ? !entryTakesText : firstDated >= start)
                continue;

            var end = Math.Max(start, i - RolesAbove(run, i, periodFirst, vocabulary));
            for (var item = start; item < end; item++)
                run[item] = AsText(run[item]);

            if (start == 0)
                opening = end;
        }

        return opening;
    }

    // The item under a period can be the header of the entry the period opens, the item under a role written alone can
    // be its employer, and the one under "Exempel AB, Göteborg 2020 - 2023" can be its role.
    private static bool CanBeAFieldUnder(List<CvLine> run, int i, EntryVocabulary vocabulary) =>
        (!IsUndatedItem(run[i]) && !SplitsIntoFields(run[i]))
        || (EntryBoundaries.IsDated(run[i].Text) && IsEmployerOverItsRole(run, i, vocabulary));

    // The item alone, because the entry can end at any item below it. The field reader asks again with the entry's lines.
    private static bool IsEmployerOverItsRole(List<CvLine> run, int i, EntryVocabulary vocabulary) =>
        vocabulary.EmployerFirst.TryReadStacked([run[i].Text, run[i + 1].Text], out _, out _);

    // How many of the items above the line at i can belong to the entry it heads. All of them where the line
    // does not show that an entry starts on it.
    private static int RolesAbove(List<CvLine> run, int i, bool periodFirst, EntryVocabulary vocabulary)
    {
        if (DatePatterns.IsDateOnlyLine(run[i].Text))
        {
            return periodFirst && StartsWithPeriod(run, i) && HoldsItsPeriodWhole(run, i)
                && !EndsInAYear(run[i + 1].Text)
                && !StartsWithAPlace(run[i + 1], vocabulary) && HeadsAnEntry(run[i + 1], vocabulary)
                    ? RolesAboveAHeader(run, i, run[i + 1], vocabulary) : i;
        }

        // One item can be the role over a team or an employer, whatever the lines below it hold.
        if (i < 2 || !IsUndatedItem(run[i - 2]) || EntryBoundaries.IsProseLine(run[i].Text))
            return i;

        if (StartsWithAPlace(run[i], vocabulary) || !HoldsItsPeriodWhole(run, i))
            return i;

        if (!ReadsAsHeader(run[i]))
            return StartsATwoLineHeader(run, i, vocabulary) ? 0 : i;

        if (!IsDatedOrOverItsPeriod(run, i) || !HeadsAnEntry(run[i], vocabulary) || IsOverARoleWithAYear(run, i, vocabulary))
            return i;

        return RolesAboveAHeader(run, i, run[i], vocabulary);
    }

    // "Prov AB, Göteborg" or "Prov AB - Göteborg": the item directly above can be the role, unless it has a mark in its
    // text. A role that ends in a year ("Bytte system 2019") would lose it beside the entry's period.
    private static int RolesAboveAHeader(List<CvLine> run, int i, CvLine line, EntryVocabulary vocabulary)
    {
        var header = DatePatterns.StripTrailingDate(line.Text);
        var canHaveItsRoleAbove = !CvLineShapes.IsMarkerLed(run[i - 1].Text)
            && !vocabulary.IsRoleOrgLine(header)
            && !IsEmployerThenRole(header, vocabulary)
            && (vocabulary.IsOrganisation(header) || vocabulary.IsEmployerLine(header));
        if (!canHaveItsRoleAbove)
            return 0;

        return EndsInAYear(run[i - 1].Text) ? i : 1;
    }

    // "Exempeluniversitetet, Juridiska institutionen 2012 - 2015" over "Lärare 2016" or "Lärare 2016 - 2017": the entry
    // would keep the first period and drop the second.
    private static bool IsOverARoleWithAYear(List<CvLine> run, int i, EntryVocabulary vocabulary) =>
        i + 1 < run.Count
        && EntryBoundaries.IsDated(run[i].Text)
        && EndsInAYear(run[i + 1].Text)
        && IsEmployerOverItsRole(run, i, vocabulary);

    // Two fields, the second written as a name or an organisation. "Kassa, lager och kundservice" is a detail of the
    // entry above it, and "Kista, Stockholm" can be its address: only an organisation shows that a place ends a header.
    private static bool HeadsAnEntry(CvLine line, EntryVocabulary vocabulary)
    {
        var header = DatePatterns.StripTrailingDate(line.Text);
        return !header.Contains(':', StringComparison.Ordinal)
            && !EntryBoundaries.IsProseLine(line.Text)
            && (vocabulary.IsRoleOrgLine(header) || ReadsAsEntry(line))
            && (!EndsInAPlace(header, vocabulary) || vocabulary.IsEmployerLine(header));
    }

    private static bool IsEmployerThenRole(string header, EntryVocabulary vocabulary) =>
        CvLineShapes.TryReadHeaderFields(header, out var first, out var second, out var separator)
        && vocabulary.EmployerFirst.IsEmployerThenRole(first, second, separator);

    // "Testare" over "Prov AB" over the period.
    private static bool StartsATwoLineHeader(List<CvLine> run, int i, EntryVocabulary vocabulary) =>
        !EntryBoundaries.IsDated(run[i].Text)
        && !vocabulary.IsOrganisation(run[i].Text)
        && !run[i].Text.Contains(':', StringComparison.Ordinal)
        && i + 1 < run.Count
        && !run[i + 1].IsListItem
        && !run[i + 1].Text.Contains(':', StringComparison.Ordinal)
        && !EntryBoundaries.IsProseLine(run[i + 1].Text)
        && (!ReadsAsHeader(run[i + 1]) || ReadsAsEntry(run[i + 1]) || vocabulary.IsRoleOrgLine(run[i + 1].Text))
        && !DatePatterns.IsDateOnlyLine(run[i + 1].Text)
        && (EntryBoundaries.IsDated(run[i + 1].Text) || !EndsInAYear(run[i + 1].Text))
        && !StartsWithAPlace(run[i + 1], vocabulary)
        && IsDatedOrOverItsPeriod(run, i + 1);

    // "Göteborg" or "Göteborg, Sverige": where the entry above it was, and no header of its own.
    private static bool StartsWithAPlace(CvLine line, EntryVocabulary vocabulary)
    {
        var text = DatePatterns.StripTrailingDate(line.Text.Trim()).Trim();
        return vocabulary.IsPlace(CvLineShapes.TryReadHeaderFields(text, out var first, out _, out _) ? first : text);
    }

    // "Heltid, Göteborg" and "Heltid - Göteborg".
    private static bool EndsInAPlace(string header, EntryVocabulary vocabulary) =>
        CvLineShapes.TryReadHeaderFields(header, out _, out var second, out _) && vocabulary.IsPlace(second);

    private static bool IsDatedOrOverItsPeriod(List<CvLine> run, int i) =>
        EntryBoundaries.IsDated(run[i].Text)
        || (i + 1 < run.Count && !run[i + 1].IsListItem && DatePatterns.IsDateOnlyLine(run[i + 1].Text));

    // An entry cut out here keeps its period and drops the rest of the period's line: "2009 - 2012 (180 hp)", or all of
    // "2009/10 - 2011/12". A header's last year is dropped beside its period: "Säljare, Provhuset 2018" over "2015 - 2018".
    // Not cut out, the line stays whole in the text it stands in.
    private static bool HoldsItsPeriodWhole(List<CvLine> run, int i)
    {
        if (!EntryBoundaries.IsDated(run[i].Text) && EndsInAYear(run[i].Text))
            return false;

        // The bound is for the cost: a header's own date is on it or on one of the two lines below it.
        var line = run.Skip(i).Take(EntryFields).FirstOrDefault(line => EntryBoundaries.IsDated(line.Text)).Text?.Trim();
        return line is null
            || !DatePatterns.TryStripTrailingDateRange(line, out _)
            || (DatePatterns.DateRange().Match(line) is { Success: true } period
                && period.Index + period.Length == line.Length);
    }

    private static bool StartsWithPeriod(List<CvLine> run, int i) =>
        i + 1 < run.Count
        && DatePatterns.IsDateOnlyLine(run[i].Text)
        && !run[i + 1].IsListItem
        && ReadsAsHeader(run[i + 1]);

    // Under an undated entry a list can be the next undated entry, so only a dated one is known to take it.
    private static bool TakesText(List<CvLine> run) =>
        (run.Exists(line => EntryBoundaries.IsDated(line.Text)) && !run.TrueForAll(line => DatePatterns.IsDateOnlyLine(line.Text)))
        || (HoldsAPeriodInItsHeader(run) && run.Exists(line => NamesMoreThanAPeriod(line.Text)));

    // "Testledare, Exempel AB (2020 - 2023)", "2020 - 2023 Testledare, Exempel AB", "Sommaren 2019" under its header. A
    // range is the entry's wherever it stands. Another form is one below the first line only when it is the whole line:
    // "Kurs HT15 - VT16" is a detail. A year alone counts only on a first line of two fields: "Kurs i Office 2016".
    private static bool HoldsAPeriodInItsHeader(List<CvLine> run) =>
        run.Take(EntryFields).Where((line, i) => !EntryBoundaries.IsProseLine(line.Text)
            && (DatePatterns.DateRange().IsMatch(line.Text)
                || (HoldsAPeriod(line.Text) && (i == 0 || !NamesMoreThanAPeriod(line.Text))))).Any()
        || (SplitsIntoFields(run[0]) && !EntryBoundaries.IsProseLine(run[0].Text) && DatePatterns.Year().IsMatch(run[0].Text));

    // "Sommaren 2019" alone can stand over the entry it dates.
    private static bool NamesMoreThanAPeriod(string text)
    {
        var rest = TermOrShortPeriod().Replace(DatePatterns.DateRange().Replace(text, string.Empty), string.Empty);
        return DatePatterns.Year().Replace(rest, string.Empty).Any(char.IsUpper);
    }

    // "Testare, Prov AB", or "Testare" over "Prov AB" in either order, or the degree "Fil. kand.", or a period in any item:
    // "2015 - 2018, Malmö", "(2015 - 2018)", "Sommaren 2019" and "HT09 - VT12". A year alone shows one only in an item that
    // can be one of the entry's fields: "Bytte system 2019" further down is a task.
    private static bool OpensAnEntry(List<CvLine> items, EntryVocabulary vocabulary) =>
        items.Exists(item => HoldsAPeriod(item.Text))
        || items.Take(EntryFields).Any(item => DatePatterns.Year().IsMatch(item.Text))
        || (EducationRuns.IsAbbreviation(items[0].Text) && !CvLineShapes.IsSingleWord(items[0].Text.Trim()))
        || ReadsAsEntry(items[0])
        || vocabulary.IsRoleOrgLine(items[0].Text)
        || (items.Count > 1
            && (IsRoleOverItsEmployer(items[0], items[1], vocabulary)
                || vocabulary.EmployerFirst.TryReadStacked([items[0].Text, items[1].Text], out _, out _)));

    private static bool HoldsAPeriod(string text) =>
        DatePatterns.DateRange().IsMatch(text)
        || TermOrShortPeriod().IsMatch(text)
        || DatePatterns.Year().Count(text) > 1
        || (text.Count(char.IsAsciiDigit) >= 4 && !text.Any(char.IsLetter));

    // "Säljare, Provhuset 2019:", a year before the line's last mark, and "2018 - 2019 (vikariat)", where the bracket is
    // part of what is dropped.
    private static bool EndsInAYear(string text)
    {
        return DropsADate(text) || DropsADate(text.TrimEnd(' ', '.', ':', ',', ';', ')'));

        static bool DropsADate(string line) => DatePatterns.StripTrailingDate(line).Length < line.Length;
    }

    // Periods that no date pattern reads: "HT09", "VT2012", "aug 15 - jun 18", "feb-aug -19", "201506 - 201806",
    // "Sommaren 19" and "Sommaren 2019".
    [GeneratedRegex(
        @"\b[HV]T[ .]?[" + DatePatterns.Hyphens + @"–'’]?(?:\d{4}|\d{2})\b"
        + @"|\b(?:" + CvMonthNames.Pattern + @"\.?|sommaren|hösten|vintern|våren) ?[" + DatePatterns.Hyphens + @"–'’]?(?:\d{4}|\d{2})\b"
        + @"|\b(?:19|20)\d{2}(?:0[1-9]|1[0-2]) ?[" + DatePatterns.Hyphens + @"–—] ?(?:(?:19|20)\d{2}(?:0[1-9]|1[0-2])|"
        + CvMonthNames.PresentKeywords + @")\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TermOrShortPeriod();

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

    // "Säljare, Provhuset:" over its list. A sentence can hold two such fields, so a full stop ends a header only where a
    // vocabulary knows the employer, or where a dash, a bar or " @ " stands between them. "Ansvar för drift - Azure." has
    // that form too, and is left as it reads without the list. Without a last mark the reader splits on more than those.
    private static bool IsHeaderBeforeItsMark(CvLine line, EntryVocabulary vocabulary)
    {
        var text = line.Text.Trim();
        var header = line with { Text = text.TrimEnd('.', ':', ',', ';') };
        return vocabulary.IsRoleOrgLine(header.Text)
            || (!CvLineShapes.EndsInSentenceMark(text) && ReadsAsEntry(header))
            || (CvLineShapes.EndsInClauseMark(text)
                && CvLineShapes.TryReadEntryFields(text, out _, out var second, out _)
                && second.Length > 0
                && char.IsUpper(second[0]));
    }

    // As the field reader splits it: "Inköpare, kök m.m. 2020 - 2023" is one field, with the employer on the next line.
    private static bool SplitsIntoFields(CvLine line) =>
        CvLineShapes.TryReadEntryFields(line.Text, out _, out _, out _);

    private static bool ReadsAsHeader(CvLine line) =>
        CvLineShapes.TryReadHeaderFields(line.Text, out _, out _, out _);

    private static bool IsUndatedItem(CvLine line) => line.IsListItem && !EntryBoundaries.IsDated(line.Text);

    private static CvLine AsText(CvLine line) => line with { IsListText = true };
}
