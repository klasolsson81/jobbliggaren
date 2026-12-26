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

    private bool IsEmployer(string side) =>
        EmployerFirst.NamesOneOrganisation(side) && (lexicon.IsOrganisationName(side) || IsSchoolName(side));

    private bool IsSchoolName(string side) => lexicon.IsSchoolName(side, EmployerFirst.IsPlace);

    // An occupation name is a degree only beside a school ("Civilingenjör"). Beside a company under
    // Utbildning it is as easily a placement.
    private bool IsRole(string side, string employer, ParsedSectionKind kind, bool besideAYear) =>
        kind == ParsedSectionKind.Education
            ? (OccupationTitles.Contains(side) && IsSchoolName(employer))
                || (lexicon.IsDegreeName(side, EmployerFirst.IsPlace, besideAYear) && !lexicon.IsOrganisation(side))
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

    // "06/18", "vt-18", "juni 18", "'18".
    [GeneratedRegex(
        @"\b\d{1,2}[/.\-–]\d{2,4}\b|\b(?:[vh]t|" + CvMonthNames.Pattern + @")\W{0,3}\d{2,4}\b|['’]\d{2}\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShortDate();
}
