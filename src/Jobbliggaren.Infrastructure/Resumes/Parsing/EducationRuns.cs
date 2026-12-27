using System.Text.RegularExpressions;
namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which lines under an education heading belong to which education (#2358, ADR 0194, amendment of
/// 2026-12-25). An education's detail lines are its description, so a line put in the wrong one says
/// something false about a degree. A line that itself reads as an education is therefore never part of
/// another's: it is handed back, verbatim, for the section under the user's own heading.
/// </summary>
internal static partial class EducationRuns
{
    // A header written over two lines, the degree and the school, above its date.
    private const int HeaderLinesAboveDate = 2;

    /// <summary>
    /// An education's own lines, the runs below it that describe it, and the groups of lines that do not
    /// belong to it, in document order.
    /// </summary>
    internal readonly record struct Reading(
        IReadOnlyList<CvLine> Own,
        IReadOnlyList<IReadOnlyList<CvLine>> Below,
        IReadOnlyList<IReadOnlyList<CvLine>> Detached);

    /// <summary>
    /// Reads one education's lines and the runs below it. What follows the first line or run that is not
    /// the education's may belong to that one instead, so it is detached with it. A run further down that opens with a
    /// period (<paramref name="aPeriodOpensARunBelow"/>) shows that the periods can stand above.
    /// </summary>
    internal static Reading Read(
        IReadOnlyList<CvLine> lines, IReadOnlyList<IReadOnlyList<CvLine>> below, bool aPeriodOpensARunBelow, EntryVocabulary vocabulary)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(below);

        // The lines below a period that is a list item may be the next education's, so they are detached.
        if (!aPeriodOpensARunBelow && PeriodItem(lines, vocabulary) is { } item)
        {
            var period = lines[item] with { Text = CvLineShapes.WithoutLeadMarker(lines[item].Text) };
            var rest = lines.Skip(item + 1).ToList();
            var described = rest.Count > 0 ? 0 : below.TakeWhile(DescribesTheEducationAbove).Count();
            return new Reading(
                [.. lines.Take(item), period],
                [.. below.Take(described)],
                rest.Count > 0 ? [rest, .. below] : [.. below.Skip(described)]);
        }

        var own = OwnLineCount(lines, vocabulary);
        if (own < lines.Count)
            return new Reading([.. lines.Take(own)], [], [[.. lines.Skip(own)], .. below]);

        var attached = below.TakeWhile(DescribesTheEducationAbove).Count();
        return new Reading(lines, [.. below.Take(attached)], [.. below.Skip(attached)]);
    }

    /// <summary>The run's first line holds a year and is no degree with its school. "HT09 - VT12" splits as two names do.</summary>
    internal static bool OpensWithAPeriod(IReadOnlyList<CvLine> run, EntryVocabulary vocabulary) =>
        run.Count > 0 && HoldsAYear(run[0].Text)
        && (!NamesADegreeAndItsSchool(run[0], vocabulary) || HoldsAYear(run[0].Text.Split(" - ")[0].Split(',')[0]));

    /// <summary>
    /// The educations of a run written as a list, one dated item each ("• Degree, School, 2015 – 2018") or one
    /// item over its period, or null when the run is not such a list. <see cref="EntryBoundaries.Split"/> takes no
    /// list item as a header, because under a job an item is a detail. The run is refused when anything but a plain
    /// sentence stands above the first item: an undated degree there may own the items below it.
    /// </summary>
    internal static EntryBoundaries.RunSplit? SplitListed(
        IReadOnlyList<CvLine> run, string? excludedName, EntryVocabulary vocabulary)
    {
        ArgumentNullException.ThrowIfNull(run);

        var starts = new List<int>();
        var periodsCanStandAbove = PeriodsCanStandAbove(run, vocabulary);
        for (var i = 0; i < run.Count; i++)
        {
            if (IsListedHeader(run, i, periodsCanStandAbove, excludedName, vocabulary) && (starts.Count == 0 || run[i].Text[0] == run[starts[0]].Text[0]))
                starts.Add(i);
        }

        if (starts.Count < 2 || !run.Take(starts[0]).All(IsPlainSentence))
            return null;

        var entries = new List<IReadOnlyList<CvLine>>(starts.Count);
        for (var s = 0; s < starts.Count; s++)
        {
            var end = s + 1 < starts.Count ? starts[s + 1] : run.Count;
            entries.Add([.. run.Skip(starts[s]).Take(end - starts[s])]);
        }

        return new EntryBoundaries.RunSplit([.. run.Take(starts[0])], entries);
    }

    /// <summary>
    /// How many sentences a run opens with, when the education's header stands directly below them, or
    /// null. A sentence is no header line, but a header over two lines is read only from the run's first
    /// line, so without this a sentence above it would be read as the degree.
    /// </summary>
    internal static int? SentencesAboveTheHeader(
        IReadOnlyList<CvLine> run, string? excludedName, EntryVocabulary vocabulary)
    {
        ArgumentNullException.ThrowIfNull(run);

        var sentences = run.TakeWhile(IsPlainSentence).Count();
        return sentences > 0
            && EntryBoundaries.FirstEntryStart([.. run.Skip(sentences)], excludedName, vocabulary) == 0
                ? sentences
                : null;
    }

    // How many of the entry's lines are its own: all of them, or those above the first line that itself
    // reads as an education below the entry's header and date. An undated entry shows no end of its
    // header, so there only a list item can be another education.
    private static int OwnLineCount(IReadOnlyList<CvLine> entry, EntryVocabulary vocabulary)
    {
        string[] texts = [.. entry.Select(line => line.Text)];
        if (texts.Length == 0)
            return 0;

        var header = HeaderEnd(texts, vocabulary);

        // A dated list item below the header is never the entry's own date.
        var date = Array.FindIndex(texts, CarriesDate);
        if (date > header && CvLineShapes.IsMarkerLed(texts[date]))
            date = -1;

        var fieldsEnd = Math.Max(header, date);
        for (var i = header + 1; i < entry.Count; i++)
        {
            var isCandidate = CvLineShapes.IsMarkerLed(texts[i]) || (date >= 0 && i > fieldsEnd);
            if (!isCandidate || !ReadsAsEducation(entry[i]))
                continue;

            // A date on a line of its own takes the header lines above it with it.
            var start = i;
            if (DatePatterns.IsDateOnlyLine(texts[i]))
            {
                while (start - 1 > fieldsEnd && i - start < HeaderLinesAboveDate && CouldBeHeaderLine(entry[start - 1]))
                    start--;
            }

            return start;
        }

        return entry.Count;
    }

    // The last line that holds the entry's degree or school. The line under the header is one of them when
    // it is the degree under a school line (#2420), or a school line ("Exempeluniversitetet, Göteborg")
    // under a header that names no school.
    private static int HeaderEnd(string[] texts, EntryVocabulary vocabulary)
    {
        var header = EntryHeader.LineIndex(texts);
        if (header + 1 >= texts.Length || CvLineShapes.IsMarkerLed(texts[header + 1]))
            return header;

        return vocabulary.EmployerFirst.TryReadStacked(texts, out _, out _)
            || IsSchoolLineUnder(texts[header], texts[header + 1], vocabulary)
                ? header + 1
                : header;
    }

    // A university is known by its name. Another school is known only by the place after it, and then
    // only under a header that is one field, the degree.
    private static bool IsSchoolLineUnder(string header, string line, EntryVocabulary vocabulary)
    {
        if (!CvLineShapes.TryReadEntryFields(line, out var first, out _, out _))
            return false;

        return vocabulary.IsSchool(first)
            ? !InlineSeparators.Split(DatePatterns.StripTrailingDate(header)).Any(vocabulary.IsSchool)
            : vocabulary.IsCommaPlaceLine(line) && !CvLineShapes.TryReadEntryFields(header, out _, out _, out _);
    }

    // A run below an education, after a blank line, describes it unless a line in it reads as an education
    // or the run is a list on its own: "Truckkort A och B" set apart gives no evidence of what it belongs to.
    private static bool DescribesTheEducationAbove(IReadOnlyList<CvLine> run) =>
        !run.Any(ReadsAsEducation) && !IsAListOnItsOwn(run);

    // A list with its marks in the text is one always (#2358). Items that Word marks are one too, because the first can
    // be a degree, unless they are sentences or stand under the education's own label (#2465).
    private static bool IsAListOnItsOwn(IReadOnlyList<CvLine> run)
    {
        if (run.All(line => CvLineShapes.IsMarkerLed(line.Text)))
            return true;

        return run.All(line => line.IsListItem)
            && !run.All(line => line.InLabelScope || EntryBoundaries.IsProseLine(line.Text));
    }

    // The line carries a date at its end, or two fields whose second is written as a name. A line in a
    // label's scope ("Kurser:") is a detail whatever it holds.
    private static bool ReadsAsEducation(CvLine line)
    {
        if (line.InLabelScope)
            return false;

        var text = CvLineShapes.WithoutLeadMarker(line.Text.Trim());
        if (CarriesDate(text))
            return true;

        return !text.Contains(':', StringComparison.Ordinal)
            && CvLineShapes.TryReadEntryFields(text, out _, out var second, out _)
            && second.Length > 0
            && char.IsUpper(second[0]);
    }

    private static bool CarriesDate(string text) =>
        text.Length > 0 && !string.Equals(DatePatterns.StripTrailingDate(text), text, StringComparison.Ordinal);

    private static bool CouldBeHeaderLine(CvLine line) =>
        !line.InLabelScope && !EntryBoundaries.IsProseLine(line.Text);

    private static bool IsListedHeader(
        IReadOnlyList<CvLine> run, int i, bool periodsCanStandAbove, string? excludedName, EntryVocabulary vocabulary)
    {
        var line = run[i];
        if (line.InLabelScope || !CvLineShapes.IsMarkerLed(line.Text))
            return false;

        var header = CvLineShapes.WithoutLeadMarker(line.Text);
        var period = !periodsCanStandAbove && i + 1 < run.Count && IsWholePeriod(run[i + 1]) && !HoldsAYear(header) && NamesADegreeAndItsSchool(line, vocabulary)
            ? " " + CvLineShapes.WithoutLeadMarker(run[i + 1].Text)
            : "";
        return EntryBoundaries.IsDatedHeader(line with { Text = header + period }, excludedName);
    }

    // The education's period as a list item directly under the line with its degree and school, or with the school and its
    // town under the degree. Under one of the two alone it can be the next education's. A header with a year has a date.
    private static int? PeriodItem(IReadOnlyList<CvLine> lines, EntryVocabulary vocabulary)
    {
        string[] texts = [.. lines.Select(line => line.Text)];
        if (texts.Length < 2)
            return null;

        var header = HeaderEnd(texts, vocabulary);
        return header + 1 < texts.Length
            && CvLineShapes.IsMarkerLed(texts[header + 1])
            && IsWholePeriod(lines[header + 1])
            && !PeriodsCanStandAbove(lines, vocabulary)
            && !texts.Take(header + 1).Any(HoldsAYear)
            && (header > 0 ? ReadsAsEducation(lines[header]) : NamesADegreeAndItsSchool(lines[header], vocabulary))
                ? header + 1
                : null;
    }

    // Read from the top, a list where each period stands above its education and the first has none has the lines of a list
    // where each stands below and the last has none: "Provgymnasiet, Kista" / "2012 - 2015" / "Naturvetenskap" /
    // "2009 - 2012" / "Samhällskunskap". So no period is taken from below where two lines hold a year, or an undated
    // education stands below the one that does, unless the last line is a period or an education with its own.
    private static bool PeriodsCanStandAbove(IReadOnlyList<CvLine> lines, EntryVocabulary vocabulary)
    {
        var last = CvLineShapes.WithoutLeadMarker(lines[^1].Text).Trim();
        if (DatePatterns.IsDateOnlyLine(last) || (WordListText.HoldsAPeriod(last) && NamesADegreeAndItsSchool(lines[^1], vocabulary)))
            return false;

        return lines.Count(line => HoldsAYear(line.Text)) > 1
            || lines.SkipWhile(line => !HoldsAYear(line.Text)).Skip(1).Any(ReadsAsEducation);
    }

    // Two fields, the second with a capital letter. No field is asked to be a degree or a school a vocabulary knows. What is
    // refused is a first field that is known as a school or an organisation, and a second that is a known town, a known
    // organisation that is no school ("LIA, Exempel AB"), or lists things: "Kurser i Excel, Word och PowerPoint".
    private static bool NamesADegreeAndItsSchool(CvLine line, EntryVocabulary vocabulary) =>
        ReadsAsEducation(line)
        && CvLineShapes.TryReadEntryFields(CvLineShapes.WithoutLeadMarker(line.Text), out var first, out var second, out _)
        && !vocabulary.IsSchool(first)
        && !vocabulary.IsOrganisation(first)
        && !vocabulary.IsPlace(second)
        && second.Split(',')[0] is var name
        && (vocabulary.IsSchool(name) || !(vocabulary.IsOrganisation(name) || ListsThings(second, vocabulary)));

    // "Word och PowerPoint", "Word/PowerPoint" and "Word, PowerPoint". "Exempelskolan, Göteborg" is a school and its town.
    private static bool ListsThings(string field, EntryVocabulary vocabulary) =>
        JoiningWord().IsMatch(field) || (NameAfterAComma().IsMatch(field) && !vocabulary.IsCommaPlaceLine(field));

    [GeneratedRegex(@" (?:och|samt|and|&) |/", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex JoiningWord();

    [GeneratedRegex(@", ?\p{Lu}", RegexOptions.CultureInvariant)]
    private static partial Regex NameAfterAComma();

    // "(2015)", "2015/2018", "HT12 - VT15" and "15-18" too, which end no line as a date does.
    private static bool HoldsAYear(string text) =>
        DatePatterns.Year().IsMatch(text) || WordListText.HoldsAPeriod(text) || TwoShortYears().IsMatch(text);

    [GeneratedRegex(@"(?<!\d)\d{2} ?[-–/] ?\d{2}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex TwoShortYears();

    private static bool IsWholePeriod(CvLine line)
    {
        var text = CvLineShapes.WithoutLeadMarker(line.Text).Trim();
        return DatePatterns.DateRange().Match(text) is { Success: true } period && period.Length == text.Length;
    }

    private static bool IsPlainSentence(CvLine line) =>
        !line.InLabelScope
        && !CvLineShapes.IsMarkerLed(line.Text)
        && !CarriesDate(line.Text)
        && CvLineShapes.EndsInSentenceMark(line.Text.Trim())
        && !IsAbbreviation(line.Text)
        && EntryBoundaries.IsProseLine(line.Text);

    // "Fil. kand.", "Tekn. lic.": every word ends in a full stop, so the line is a degree and no sentence.
    internal static bool IsAbbreviation(string line) =>
        line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(word => word.EndsWith('.'));
}
