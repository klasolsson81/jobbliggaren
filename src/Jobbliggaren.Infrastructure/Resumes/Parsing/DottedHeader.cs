using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which lines that glue two texts with a middle dot name a role and its employer, or a degree and its
/// school (#2574): "Montör · Exempel AB". The same dot glues the items of a list ("Excel · SAP") and a
/// role to its terms ("Montör · Heltid"), so both sides need evidence of their own: one is an
/// organisation or a school by its form, and the other is an occupation name, or in an education a
/// degree. That nothing speaks against a side is no evidence. The segmenter asks only where an entry
/// cannot be built without the dot.
/// </summary>
internal readonly struct DottedHeader(CvParsingLexiconData lexicon, CvPlaceLexicon places)
{
    private const char MiddleDot = '·';
    private const string Separator = " · ";
    private const string Dash = " - ";

    private EmployerFirstHeader EmployerFirst => new(lexicon, places);

    internal static bool HoldsADot(string line) => line.Contains(Separator, StringComparison.Ordinal);

    /// <summary>The line with its middle dot written as the dash every header reader splits on.</summary>
    internal static string WithDash(string line) => line.Replace(Separator, Dash, StringComparison.Ordinal);

    /// <summary>The two fields of a line both of whose sides are known, in either order. A date at the
    /// line's end belongs to neither.</summary>
    internal bool TryRead(string line, ParsedSectionKind kind, out string role, out string employer)
    {
        role = employer = string.Empty;
        if (!HoldsADot(line) || line.LastIndexOf(MiddleDot) != line.IndexOf(MiddleDot) || line.Contains(':', StringComparison.Ordinal))
            return false;

        var text = DatePatterns.StripTrailingDate(CvLineShapes.WithoutLeadMarker(line.Trim()));
        var at = text.IndexOf(Separator, StringComparison.Ordinal);
        if (at <= 0)
            return false;

        var first = text[..at].Trim();
        var second = text[(at + Separator.Length)..].Trim();
        if (SplitsByItself(first) || SplitsByItself(second))
            return false;

        if (EmployerFirst.NamesOneOrganisation(second) && IsRole(first, kind))
            (role, employer) = (first, second);
        else if (EmployerFirst.NamesOneOrganisation(first) && IsRole(second, kind))
            (role, employer) = (second, first);

        return role.Length > 0;
    }

    // "Team Lead, Exempel AB" holds two fields of its own, so the dot beside it is not the one that
    // separates the role from the employer.
    private static bool SplitsByItself(string side) => CvLineShapes.TryReadHeaderFields(side, out _, out _, out _);

    private bool IsRole(string side, ParsedSectionKind kind) =>
        OccupationTitles.Contains(side) || (kind == ParsedSectionKind.Education && IsDegree(side));

    // A bare year at the end of the line is taken out as its date, so "Kandidatexamen juni 2018" leaves the
    // month behind, and lexicon.IsDegree refuses it.
    private bool IsDegree(string side) =>
        lexicon.IsDegree(side)
        && !lexicon.IsOrganisation(side)
        && !EndsInAPlace(side);

    // "Kandidatexamen Upplands Väsby": the town may be more than one word, and may stand in parentheses.
    private bool EndsInAPlace(string side)
    {
        var words = CvParsingLexiconData.BareWords(side);
        for (var from = 0; from < words.Length; from++)
        {
            if (EmployerFirst.IsPlace(string.Join(' ', words[from..])))
                return true;
        }

        return false;
    }
}
