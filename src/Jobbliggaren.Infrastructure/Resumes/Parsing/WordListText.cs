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
        List<List<CvLine>> runs, ParsedSectionKind kind, string? excludedName, EntryVocabulary vocabulary)
    {
        ArgumentNullException.ThrowIfNull(runs);

        if (!runs.Any(run => run.Any(line => line.Provenance.IsListItem)))
            return runs;

        var result = new List<List<CvLine>>(runs.Count);
        var entryTakesText = false;
        var entryTakesALooseLine = false;
        var headerAbove = false;
        var periodFirst = false;
        foreach (var run in runs)
        {
            if (entryTakesText && IsText(run, kind, vocabulary))
            {
                result.Add([.. run.Select(AsText)]);
                continue;
            }

            // Sentences alone are the entry's already, and say nothing about the list after them.
            if (EntryBoundaries.IsProseRun(run))
            {
                result.Add(run);
                continue;
            }

            // A list set apart below this one can be the next entry, as it can below an undated one.
            if (entryTakesText && entryTakesALooseLine && IsATaskListOverALine(run, kind, vocabulary))
            {
                result.Add([.. run.Select(AsText)]);
                entryTakesText = false;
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

            var entry = LinesOfTheEntry(run.GetRange(opening, run.Count - opening), kind, excludedName, vocabulary);
            var isDated = IsDatedEntry(run);
            var isSaved = !CanBeReadTwice(run) && IsSavedWithBothNames(entry, kind, isDated, vocabulary);
            entryTakesText = isDated || (isSaved && HoldsAPeriodInItsHeader(entry));
            entryTakesALooseLine = isDated && isSaved;
            headerAbove = isDated || run.Exists(line => !line.IsListItem);
        }

        return result;
    }

    // Items, alone or, in a job, below a label or a sentence. A run in a label's scope is prose already and needs no answer
    // here. In an education the other line can be a degree or its school: "Gymnasium:" over "Provgymnasiet".
    private static bool IsText(List<CvLine> run, ParsedSectionKind kind, EntryVocabulary vocabulary) =>
        UndatedItems(run, vocabulary) is { } items
        && (items.Count == run.Count
            || (kind != ParsedSectionKind.Education
                && !run[0].IsListItem
                && !NamesAnOrganisation(items[0], vocabulary)
                && run.TrueForAll(line => line.IsListItem || (EntryBoundaries.IsProseLine(line.Text) && !CanHeadAnEntry(line, vocabulary)))));

    // A job's tasks with a line among or below them that is no item, whatever it says. An undated job as items can stand
    // over any line, so the first item and the line below it must both open as a task does: a role or an employer that
    // happens to look so has the other one below it, and that is a name. A line above the items can be an undated job's
    // header whatever mark ends it, "Kock - egen firma.", so the run opens with an item. That item can be such a header
    // too, "Blandade uppdrag - egen firma", so it is one field.
    private static bool IsATaskListOverALine(List<CvLine> run, ParsedSectionKind kind, EntryVocabulary vocabulary) =>
        kind != ParsedSectionKind.Education
        && run is [{ IsListItem: true } first, var second, ..]
        && UndatedItems(run, vocabulary) is not null
        && OpensAsATask(first, vocabulary)
        && OpensAsATask(second, vocabulary)
        && !SplitsIntoFields(first)
        && !NamesAnOrganisation(first, vocabulary)
        && run.TrueForAll(line => line.IsListItem || !(CanHeadAnEntry(line, vocabulary) || NamesAnOrganisation(line, vocabulary)))
        && !HoldsARoleOverItsEmployer(run);

    // The items of a run where no line is dated and the items open no entry, or null.
    private static List<CvLine>? UndatedItems(List<CvLine> run, EntryVocabulary vocabulary) =>
        run.TrueForAll(line => !EntryBoundaries.IsDated(line.Text))
        && run.FindAll(line => line.IsListItem) is { Count: > 0 } items
        && !OpensAnEntry(items, vocabulary)
            ? items
            : null;

    // "Säljare" over "Provhuset", which no vocabulary has to know.
    private static bool HoldsARoleOverItsEmployer(List<CvLine> run) =>
        run.Zip(run.Skip(1)).Any(pair => IsOneField(pair.First) && IsOneField(pair.Second));

    private static bool IsOneField(CvLine line) => !line.IsListItem && !EntryBoundaries.IsProseLine(line.Text);

    // "Skövde bostäder" is an employer, and "Arbetade som vårdbiträde" a role.
    private static bool OpensAsATask(CvLine line, EntryVocabulary vocabulary) =>
        TaskVerb().Match(line.Text) is { Success: true } verb && !vocabulary.IsPlace(verb.Groups[1].Value);

    // Some of the endings a past tense has, before a word in small letters: "Testade", "Byggde", "Sålde", "Körde", "Köpte"
    // and "Skötte", and not "Skrev" or "Löste". Some roles and names end so too. The commonest are left out: "Kronofogde i",
    // "Kyrkoherde i", "Garde manger", "Trade marketing manager", "Arcade manager", "Upgrade manager".
    [GeneratedRegex(
        @"^(\p{L}{3,}(?<![cç]|gr)ade|\p{L}+(?:[djlv]de|(?<![Ff]o)gde|(?<![Hh]e|[Gg]a)rde|[kp]te|ötte))(?! som\b) \p{Ll}",
        RegexOptions.CultureInvariant)]
    private static partial Regex TaskVerb();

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
    private static bool IsDatedEntry(List<CvLine> run) =>
        run.Exists(line => EntryBoundaries.IsDated(line.Text)) && !run.TrueForAll(line => DatePatterns.IsDateOnlyLine(line.Text));

    // A section that holds a middle dot anywhere can be read a second time with a dash for it (#2574), and the second reading
    // is kept only when nothing else has moved. A rule that asks for the two names could answer differently then, so it is
    // not asked in such a section, read twice or not. A CV whose dotted names cannot be read so is read once more as it
    // stands, and there it is asked.
    private static bool CanBeReadTwice(List<CvLine> run) => run[0].Row >= 0;

    // A line above the entry is none of its names: "Konsultuppdrag:" over "Exempel AB, Göteborg".
    private static List<CvLine> LinesOfTheEntry(
        List<CvLine> run, ParsedSectionKind kind, string? excludedName, EntryVocabulary vocabulary)
    {
        var above = HeadingDrivenResumeSegmenter.LinesAboveTheEntry(run, kind, excludedName, vocabulary);
        return run.GetRange(above, run.Count - above);
    }

    // The entry has both names and can be saved. "Frilansfotograf" over "2018 - 2023" has one, and "Göteborg" or "heltid"
    // after a comma is no employer. An entry that cannot be saved leaves the list, which can be all that is. A period that
    // dates no line is none of the names: "Frilansfotograf (HT15 - VT18)" has one too, and so has "Extrajobb 2018-2020 i olika
    // butiker" over the jobs it speaks of.
    private static bool IsSavedWithBothNames(
        List<CvLine> entry, ParsedSectionKind kind, bool isDated, EntryVocabulary vocabulary)
    {
        if (HeadingDrivenResumeSegmenter.NamesOfASavedEntry(entry, kind, vocabulary) is not var (_, employer))
            return false;

        if (!isDated)
        {
            List<CvLine> undated = [.. entry.Select(line => line with { Text = WithoutPeriods(line.Text).Trim() })];
            if (HeadingDrivenResumeSegmenter.NamesOfASavedEntry(undated, kind, vocabulary) is not var (role, name)
                || SaysOnlyWhen(role)
                || SaysOnlyWhen(name))
            {
                return false;
            }

            employer = name.Trim(' ', ',', '(', ')', '-', '–');
        }

        return !char.IsLower(employer[0]) && !vocabulary.IsPlace(employer);
    }

    // A period that dates no line: "Testledare, Exempel AB (2020 - 2023)", "2020 - 2023 Testledare, Exempel AB", a year
    // on a first line of two fields, "Exempel AB (2020 - 2023)" under a role alone, or "Sommaren 2019" and
    // "2020 - 2023, Göteborg" under the header. "Ledde 2019 - 2020 ett team" and "Kurs HT15 - VT16" there are details.
    private static bool HoldsAPeriodInItsHeader(List<CvLine> run) =>
        run.Take(EntryFields).Where((line, i) => !EntryBoundaries.IsProseLine(line.Text)
            && (i == 0 ? NamesAPeriod(line.Text) : line.Text.Split(',')[0] is var first && NamesAPeriod(first) && SaysOnlyWhen(first))).Any()
        || (SplitsIntoFields(run[0])
            ? !EntryBoundaries.IsProseLine(run[0].Text) && DatePatterns.Year().IsMatch(run[0].Text)
            : run.Count > 1 && run[1].Text.EndsWith(')') && EntryBoundaries.IsDated(run[1].Text[..^1].Replace('(', ' ')));

    // Nothing is left but figures and marks when the periods and the words between them are taken away.
    private static bool SaysOnlyWhen(string text) =>
        !WordInAPeriod().Replace(WithoutPeriods(text), string.Empty).Any(char.IsLetter);

    private static string WithoutPeriods(string text) =>
        DatePatterns.Year().Replace(TermOrShortPeriod().Replace(DatePatterns.DateRange().Replace(text, string.Empty), string.Empty), string.Empty);

    // "Sept-Dec 2019", "Från 2019 till 2020".
    [GeneratedRegex(
        @"\b(?:" + CvMonthNames.Pattern + @"|sommaren|hösten|vintern|våren|[HV]T|från|till|och|" + CvMonthNames.PresentKeywords + @")\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex WordInAPeriod();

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

    // A number alone can be a period in a form nobody has seen, and is one only where that leaves the item as it is.
    private static bool HoldsAPeriod(string text) =>
        NamesAPeriod(text) || (text.Count(char.IsAsciiDigit) >= 4 && !text.Any(char.IsLetter));

    private static bool NamesAPeriod(string text) =>
        DatePatterns.DateRange().IsMatch(text)
        || TermOrShortPeriod().IsMatch(text)
        || DatePatterns.Year().Count(text) > 1;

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
