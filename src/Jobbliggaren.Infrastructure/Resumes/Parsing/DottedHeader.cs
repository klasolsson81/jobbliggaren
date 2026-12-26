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

    /// <summary>The line writes a known role and a known employer with another separator than the dot.</summary>
    internal bool NamesARoleAndItsEmployer(string line) =>
        line.Length <= MaxLineLength
        && CanBeNormalized(line)
        && CvLineShapes.TryReadHeaderFields(
            DatePatterns.StripTrailingDate(CvLineShapes.WithoutLeadMarker(line.Trim())), out var first, out var second, out _)
        && ((OccupationTitles.Contains(first) && IsEmployer(second)) || (IsEmployer(first) && OccupationTitles.Contains(second)));

    /// <summary>The text is a role the vocabularies know, or under an education heading a degree.</summary>
    internal bool NamesARole(string text, ParsedSectionKind kind) =>
        CanBeNormalized(text)
        && (OccupationTitles.Contains(OccupationTitles.WithoutLeadingModifiers(text))
            || (kind == ParsedSectionKind.Education && lexicon.IsDegreeName(text, EmployerFirst.IsPlace, besideAYear: false)));

    /// <summary>
    /// The known employer of a header that has been read may be no employer: a region is also a sales district,
    /// and an occupation beside a school is as easily a degree under a job heading as a job under an education's.
    /// </summary>
    internal bool MayNameNoEmployer(string role, string employer, ParsedSectionKind kind) =>
        kind == ParsedSectionKind.Education
            ? !lexicon.IsDegreeName(role, EmployerFirst.IsPlace, besideAYear: false)
            : IsSchoolName(employer) || lexicon.IsRegionName(employer);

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
            || lexicon.IsWorkplacePreposition(words[0])
            || OccupationTitles.WithoutLeadingModifiers(side).Length < side.Length
            || Enumerable.Range(1, Math.Min(LongestTitleInFront, words.Length - 1))
                .Any(count => OccupationTitles.Contains(string.Join(' ', words[..count])));
    }

    private const int LongestTitleInFront = 3;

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
