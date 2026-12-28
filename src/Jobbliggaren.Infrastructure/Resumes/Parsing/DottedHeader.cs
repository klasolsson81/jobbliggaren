using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which lines that glue two texts with a middle dot name a role and its employer, or a degree and its
/// school (#2574): "Montör · Exempel AB". The same dot glues the items of a list ("Excel · SAP") and a
/// role to its terms ("Montör · Heltid"), so each side must be a name the vocabularies know, and nothing
/// more: "Region Skåne sommaren" and "Kandidatexamen VT" hold the rest of a date and are no names. That
/// nothing speaks against a side is no evidence. The segmenter asks only where an entry cannot be built
/// without the dot.
/// </summary>
internal readonly partial struct DottedHeader(CvParsingLexiconData lexicon, CvPlaceLexicon places)
{
    private const char MiddleDot = '·';
    private const string Separator = " · ";
    private const string Dash = " - ";

    // Two fields and a period at their longest (ResumeEntryBuildability). A Word paragraph is one line and
    // has no limit of its own, so a longer line is refused before any vocabulary reads it.
    private const int MaxLineLength = 500;

    private EmployerFirstHeader EmployerFirst => new(lexicon, places);

    internal static bool HoldsADot([NotNullWhen(true)] string? text) =>
        text is not null && text.Contains(Separator, StringComparison.Ordinal);

    /// <summary>The line with its middle dot written as the dash every header reader splits on.</summary>
    internal static string WithDash(string line) => line.Replace(Separator, Dash, StringComparison.Ordinal);

    /// <summary>
    /// The two names of a line, in either order, and the date written after them, null when there is none.
    /// </summary>
    internal bool TryRead(string line, ParsedSectionKind kind, out string role, out string employer, out string? date)
    {
        role = employer = string.Empty;
        date = null;
        if (!HoldsADot(line)
            || line.Length > MaxLineLength
            || line.LastIndexOf(MiddleDot) != line.IndexOf(MiddleDot)
            || line.Contains(':', StringComparison.Ordinal)
            || !CanBeNormalized(line))
        {
            return false;
        }

        var whole = CvLineShapes.WithoutLeadMarker(line.Trim());
        var text = DatePatterns.StripTrailingDate(whole);
        var at = text.IndexOf(Separator, StringComparison.Ordinal);
        if (at <= 0)
            return false;

        if (text.Length < whole.Length)
            date = whole[text.Length..].TrimStart(' ', '\t', ',', ';', '|', '-', '\u2010', '\u2011', '–', '—');

        var first = text[..at].Trim();
        var second = text[(at + Separator.Length)..].Trim();
        if (IsEmployer(second) && IsRole(first, second, kind, besideAYear: false))
            (role, employer) = (first, second);
        else if (IsEmployer(first) && IsRole(second, first, kind, besideAYear: date is { Length: 4 }))
            (role, employer) = (second, first);

        return role.Length > 0;
    }

    /// <summary>
    /// Does this line hold a date of any kind, anywhere in it? Wider than the period grammar on purpose: a
    /// line that is dated in a way the grammar does not read may still open a job of its own.
    /// </summary>
    internal static bool HoldsADate(string line) =>
        DatePatterns.Year().IsMatch(line) || ShortDate().IsMatch(line) || DatePatterns.IsDateOnlyLine(line.Trim());

    /// <summary>The line is an employer's name, alone or with its place.</summary>
    internal bool NamesAnEmployer(string line) =>
        line.Length <= MaxLineLength && EmployerFirst.IsEmployerAlone(line.Trim());

    /// <summary>
    /// The line names an employer and no role, whatever stands between it and its place or before it
    /// ("Exempel AB · Göteborg", "Arbetsgivare: Exempel AB"). A dated line that names one thing, and no role
    /// the vocabulary knows, may be an employer no vocabulary knows ("Exempel Cars").
    /// </summary>
    internal bool NamesOnlyAnEmployer(string line, bool isDated, ParsedSectionKind kind)
    {
        if (line.Length > MaxLineLength)
            return false;

        var text = DatePatterns.StripTrailingDate(CvLineShapes.WithoutLeadMarker(line.Trim())).TrimEnd(' ', ':', '.');
        List<string> names = [];
        foreach (var item in InlineSeparators.Split(text).Select(InlineSeparators.TrimGlue))
        {
            if (item.Length > 0 && !IsPlaceOrUnit(item))
                names.Add(item);
        }

        return names.Count > 0
            && (names.All(EmployerFirst.NamesOneOrganisation)
                || (isDated && names.Count == 1 && !EntryBoundaries.IsProseLine(line) && !NamesARole(names[0], kind)));
    }

    /// <summary>
    /// The two fields of an entry that was built hold an employer and its place or department, and no role.
    /// </summary>
    internal bool HasAnEmployerForTitle(string title, string organization, ParsedSectionKind kind) =>
        EmployerFirst.NamesOneOrganisation(title)
        || (kind == ParsedSectionKind.Experience && IsPlaceOrUnit(organization) && !NamesARole(title, kind));

    /// <summary>
    /// The line of a job's block that names no known role holds an employer's name. In a line with a dot only
    /// what stands first counts: "Exempel AB · Kista" is an employer and its place, and "Lärare · Exempels kommun"
    /// a role the vocabulary lacks. So it is in a paragraph with no date, where a sentence may name a customer.
    /// </summary>
    internal bool HoldsAnEmployer(string line, bool isParagraph)
    {
        if (line.Length > MaxLineLength)
            return false;

        // "Exempel AB Säljavdelningen" has the form of a department and holds the employer.
        var isPlace = IsPlaceOrUnit;
        var holds = HoldsAnEmployersName;
        var names = (isParagraph ? Names(line) : Items(line)).Where(name => holds(name) || !isPlace(name));
        return isParagraph || HoldsADot(line) ? names.Take(1).Any(holds) : names.Any(holds);
    }

    /// <summary>
    /// One of the fields of a line is written as an employer's name, whatever stands beside it: "Exempel AB, Kista",
    /// "Exempel AB i Kista" and "Olika befattningar, Exempel AB". In a line with a dot only the first counts, as above.
    /// </summary>
    internal bool HoldsAFieldWrittenAsAnEmployer(string line)
    {
        if (line.Length > MaxLineLength)
            return false;

        var isPlace = IsPlaceOrUnit;
        var isWritten = IsWrittenAsAnEmployer;
        var fields = Items(line).Where(item => isWritten(item) || !isPlace(item));
        return (HoldsADot(line) ? fields.Take(1) : fields).Any(isWritten);
    }

    // The field is an employer's name, alone or before a preposition ("Exempel AB i Kista"), or it holds one and is
    // written as a name: "Exempel Konsult i Kista AB", "Konsultuppdrag via Exempel AB". A sentence has other words
    // in lower case ("Skötte driften åt Nordprov AB"). The last word is not asked, because it can be the form of
    // the name ("Exempels kommun"), and nor is such a form between a name and a word that begins as one does
    // ("Exempels kommun Hemtjänst"). Before a word in lower case it stands in a sentence ("Hjälpte Exempels kommun med IT").
    private bool IsWrittenAsAnEmployer(string field)
    {
        if (Names(field) is [var first, ..] && EmployerFirst.NamesOneOrganisation(first))
            return true;

        var words = field.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var forms = lexicon.OrganisationSuffixes;
        return Enumerable.Range(0, words.Length - 1).All(at => words[at].Length <= LongestSmallWord || !char.IsLower(words[at][0])
                || (at > 0 && !char.IsLower(words[at - 1][0]) && forms.Contains(words[at])
                    && !char.IsLower(words[at + 1][0])))
            && HoldsAnEmployersName(field);
    }

    // "i", "via", "och" and "för" stand in lower case in a name.
    private const int LongestSmallWord = 3;

    /// <summary>
    /// The line names one thing, or that and its place, wherever a date stands in it: "Exempel Cars (2015–2023)".
    /// </summary>
    internal bool NamesOneThing(string line)
    {
        if (line.Length > MaxLineLength || EntryBoundaries.IsProseLine(line))
            return false;

        var isPlace = IsPlaceOrUnit;
        return Names(line).Count(name => !isPlace(name)) == 1;
    }

    /// <summary>One of the names in the line is a role the vocabulary knows.</summary>
    internal bool HoldsAKnownRole(string line)
    {
        if (line.Length > MaxLineLength)
            return false;

        var self = this;
        return Names(line).Any(name => self.NamesARole(name, ParsedSectionKind.Experience));
    }

    /// <summary>The first name in the line is a role the vocabulary knows.</summary>
    internal bool OpensWithAKnownRole(string line) =>
        line.Length <= MaxLineLength && Names(line) is [var first, ..] && NamesARole(first, ParsedSectionKind.Experience);

    /// <summary>
    /// The line opens with the name of an occupation, whatever follows it: "Butiksbiträde m.m.", "Bitr. rektor m.m.",
    /// "Säljare/kassör". A sentence can open with one too ("Testledare med tio års erfarenhet."). A line no vocabulary can
    /// read may do so.
    /// </summary>
    internal bool OpensWithAnOccupation(string line)
    {
        if (line.Length > MaxLineLength)
            return false;

        // The words as they stand, because a name can hold a full stop, a comma or "i" that ends the first name of the line.
        return !CanBeNormalized(line)
            || Opens(line, [' '])
            || (Names(line) is [var first, ..] && Opens(first, [' ', '/']));

        static bool Opens(string text, char[] between) => OpensWithAnOccupation(
            OccupationTitles.WithoutLeadingModifiers(text).Split(between, StringSplitOptions.RemoveEmptyEntries), LongestOccupation);
    }

    /// <summary>The line says something besides a date.</summary>
    internal bool NamesAnything(string line) => line.Length > MaxLineLength || Names(line).Count > 0;

    private bool HoldsAnEmployersName(string text) => lexicon.HoldsAnOrganisation(text) || lexicon.IsSchool(text);

    private static IEnumerable<string> Items(string line) =>
        InlineSeparators.Split(CvLineShapes.WithoutLeadMarker(line.Trim()))
            .SelectMany(item => item.Split('(', ')'))
            .Select(InlineSeparators.TrimGlue)
            .Where(item => item.Length > 0);

    // The items of a line, cut again at a date, a dash, a label's colon and a word that joins a role to its
    // workplace: "2015 – 2023 Montör vid Exempel AB" holds "Montör" and "Exempel AB".
    private List<string> Names(string line)
    {
        List<string> names = [];
        foreach (var item in Items(line))
        {
            List<string> name = [];
            foreach (var word in item.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var bare = InlineSeparators.TrimGlue(word).TrimEnd(':', '.');
                if (bare.Length > 0 && !IsPartOfADate(bare) && !JoinsToAWorkplace(bare))
                {
                    name.Add(bare);
                    if (!word.EndsWith(':'))
                        continue;
                }

                Close(name);
            }

            Close(name);
        }

        return names;

        void Close(List<string> name)
        {
            if (name.Count > 0)
                names.Add(string.Join(' ', name));
            name.Clear();
        }
    }

    private static bool IsPartOfADate(string word) =>
        HoldsADate(word) || CvMonthNames.TryGetOrdinal(word, out _)
        || PresentWords.Contains(word, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] PresentWords = CvMonthNames.PresentKeywords.Split('|');

    private bool JoinsToAWorkplace(string word) =>
        lexicon.IsWorkplacePreposition(word) || CvLineShapes.NamesWorkplace($" {word.ToLowerInvariant()} ");

    /// <summary>The line writes a known role and a known employer with another separator than the dot.</summary>
    internal bool NamesARoleAndItsEmployer(string line) =>
        line.Length <= MaxLineLength
        && CvLineShapes.TryReadHeaderFields(
            DatePatterns.StripTrailingDate(CvLineShapes.WithoutLeadMarker(line.Trim())), out var first, out var second, out _)
        && CanBeNormalized(line)
        && ((OccupationTitles.Contains(first) && IsEmployer(second)) || (IsEmployer(first) && OccupationTitles.Contains(second)));

    /// <summary>
    /// The text opens or ends as a role does ("Testledare i kassan", "Testarbetsledare"), so it is not taken for the name
    /// of an employer (#2556).
    /// </summary>
    internal bool OpensOrEndsAsARole(string text)
    {
        if (text.Length > MaxLineLength || !CanBeNormalized(text) || OpensWithAWordOfItsOwn(text))
            return true;

        var word = text[(text.LastIndexOf(' ') + 1)..];
        return Enumerable.Range(0, Math.Max(0, word.Length - ShortestEnding + 1))
            .Any(start => OccupationTitles.Contains(word[start..]));
    }

    private const int ShortestEnding = 5;

    /// <summary>The text is a role the vocabularies know, or under an education heading a degree.</summary>
    internal bool NamesARole(string text, ParsedSectionKind kind) =>
        CanBeNormalized(text)
        && (OccupationTitles.Contains(OccupationTitles.WithoutLeadingModifiers(text))
            || (kind == ParsedSectionKind.Education && lexicon.IsDegreeName(text, EmployerFirst.IsPlace, besideAYear: false)));

    /// <summary>
    /// The known employer of a header that has been read may be no employer. Below a line that is unclear, a
    /// region is also a sales district, and an occupation under Utbildning is as easily a job as a degree. In a
    /// job section an occupation beside a school is as easily a degree, unless only jobs stand above it.
    /// </summary>
    internal bool MayNameNoEmployer(
        string role, string employer, ParsedSectionKind kind, bool isBelowAnUnclearLine, bool isBelowOnlyJobs) =>
        kind == ParsedSectionKind.Education
            ? isBelowAnUnclearLine && !lexicon.IsDegreeName(role, EmployerFirst.IsPlace, besideAYear: false)
            : (!isBelowOnlyJobs && IsSchoolName(employer)) || (isBelowAnUnclearLine && lexicon.IsRegionName(employer));

    private bool IsPlaceOrUnit(string text) => EmployerFirst.IsPlace(text) || lexicon.IsOrganisationUnit(text);

    private bool IsEmployer(string side) =>
        EmployerFirst.NamesOneOrganisation(side)
        && (lexicon.IsOrganisationName(side) || IsSchoolName(side))
        && !OpensWithAWordOfItsOwn(side);

    // "via Exempel Bemanning AB", "Butikschef Exempel AB", "Vikarie Exempels kommun": the legal form shows that
    // an employer ends the side and says nothing about where its name begins. A word no vocabulary knows
    // ("Kund Nordprov AB") looks like a part of the name.
    private bool OpensWithAWordOfItsOwn(string side)
    {
        var words = side.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return char.IsLower(side[0])
            || JoinsToAWorkplace(words[0])
            || OccupationTitles.WithoutLeadingModifiers(side).Length < side.Length
            || OpensWithAnOccupation(words, Math.Min(LongestTitleInFront, words.Length - 1));
    }

    private static bool OpensWithAnOccupation(string[] words, int longest) =>
        Enumerable.Range(1, Math.Min(longest, words.Length))
            .Any(count => OccupationTitles.Contains(string.Join(' ', words[..count]).TrimEnd(',')));

    private const int LongestTitleInFront = 3;

    // In words. The one name that is longer opens with a shorter one.
    private const int LongestOccupation = 8;

    private bool IsSchoolName(string side) => lexicon.IsSchoolName(side, EmployerFirst.IsPlace);

    // An occupation name is a degree only beside a school ("Civilingenjör"). Beside a company under
    // Utbildning it is as easily a placement, also where it ends as a degree does ("Webmaster").
    private bool IsRole(string side, string employer, ParsedSectionKind kind, bool besideAYear) =>
        kind == ParsedSectionKind.Education
            ? OccupationTitles.Contains(side)
                ? IsSchoolName(employer)
                : (lexicon.IsDegreeName(side, EmployerFirst.IsPlace, besideAYear) && !lexicon.IsOrganisation(side))
            : OccupationTitles.Contains(side);

    // Text out of a PDF can hold half a surrogate pair or a noncharacter, and every key made of it throws:
    // the occupation names here, and the occupation deriver once the text is a title.
    private static bool CanBeNormalized(string line)
    {
        // The usual ones are seen first, so that a text full of them does not cost an exception for each line.
        for (var i = 0; i < line.Length; i++)
        {
            if (char.IsHighSurrogate(line[i]) && i + 1 < line.Length && char.IsLowSurrogate(line[i + 1]))
                i++;
            else if (char.IsSurrogate(line[i]) || line[i] == '\uFFFE')
                return false;
        }

        try
        {
            _ = line.Normalize(NormalizationForm.FormC);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // "06/18", "vt-18", "juni 18", "'18", "201601".
    [GeneratedRegex(
        @"\b\d{1,2}[/.\-–]\d{2,4}\b|\b(?:[vh]t|" + CvMonthNames.Pattern + @")\W{0,3}\d{2,4}\b|['’]\d{2}\b|\b(?:19|20)\d{2}(?:0[1-9]|1[0-2])(?:\d{2})?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShortDate();
}
