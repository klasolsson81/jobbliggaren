namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which entry headers write the employer before the role (#2420): "Exempel AB - Montör" on one line, or
/// "Exempel AB" above "Montör". It decides which text fills which field and never where an entry begins
/// (<see cref="EntryBoundaries"/>). The field reader and the reading of an education's lines ask, and
/// <see cref="DottedHeader"/> asks what names an employer (#2574).
///
/// <para>The order is read only where the vocabularies decide both sides. The first side must be an
/// organisation or a school and nothing else, because <see cref="CvParsingLexiconData.IsOrganisation"/> is also true
/// for "Montör vid Exempel AB" and "Konsult, Exempel AB", which already hold the role. The second must be
/// no organisation, no school, no part of one and no place. Every other header keeps the order it was written in.</para>
/// </summary>
internal readonly struct EmployerFirstHeader(CvParsingLexiconData lexicon, CvPlaceLexicon places)
{
    /// <summary>"Exempel AB - Montör": the two fields of a split header line, employer first.</summary>
    internal bool IsEmployerThenRole(string first, string second, string separator) =>
        !CvLineShapes.NamesWorkplace(separator) && IsEmployerAlone(first) && ReadsAsRole(second);

    /// <summary>
    /// "Exempel AB" / "Montör", with the period on a line of its own below them or at the end of either.
    /// Both fields are returned without the date.
    /// </summary>
    internal bool TryReadStacked(IReadOnlyList<string> lines, out string role, out string employer)
    {
        role = employer = string.Empty;
        if (lines.Count < 2 || EntryBoundaries.IsProseByForm(lines[0]) || EntryBoundaries.IsProseLine(lines[1]))
            return false;

        var top = DatePatterns.StripTrailingDate(lines[0].Trim()).Trim();
        var below = DatePatterns.StripTrailingDate(lines[1].Trim()).Trim();
        if (!ReadsAsRole(below))
            return false;

        // A lone employer's second line is a field already, so only its slot is decided here. An employer
        // line that carries its place or department splits into two fields of its own, so the line below it
        // is read as a field only where the period shows that it belongs to the header.
        if (!NamesOneOrganisation(top)
            && !(IsEmployerWithPlaceOrUnit(top) && IsHeaderLineByItsPeriod(lines, top)))
        {
            return false;
        }

        role = below;
        employer = top;
        return true;
    }

    // The second line belongs to the header when the period stands under it or ends it. When the period
    // ends the employer line, the second line must differ in form from the description: every line under it
    // is prose and it is not.
    private static bool IsHeaderLineByItsPeriod(IReadOnlyList<string> lines, string top) =>
        DatePatterns.TryStripTrailingDateRange(lines[1].Trim(), out _)
        || (lines.Count >= 3 && DatePatterns.IsDateOnlyLine(lines[2]))
        || (top.Length < lines[0].Trim().Length && lines.Skip(2).All(EntryBoundaries.IsProseLine));

    // "Exempel AB" or "Exempel AB, Göteborg".
    internal bool IsEmployerAlone(string field) =>
        NamesOneOrganisation(field)
        || (TrySplitOnComma(field, out var organisation, out var rest)
            && NamesOneOrganisation(organisation)
            && IsPlace(rest));

    // "Exempel AB, Göteborg" or "Exempels kommun, Socialförvaltningen".
    private bool IsEmployerWithPlaceOrUnit(string line) =>
        TrySplitOnComma(line, out var organisation, out var rest)
        && NamesOneOrganisation(organisation)
        && (IsPlace(rest) || lexicon.IsOrganisationUnit(rest));

    /// <summary>The field ends in an organisation's form that is also a region's code ("Area Manager SE").</summary>
    internal bool EndsInARegionCode(string field) => lexicon.EndsInARegionCode(field);

    // One item, with no header separator and no preposition that joins a role to its workplace.
    internal bool NamesOneOrganisation(string field) =>
        InlineSeparators.Split(field).Count(item => InlineSeparators.TrimGlue(item).Length > 0) == 1
        && !CvLineShapes.TryReadHeaderFields(field, out _, out _, out _)
        && (lexicon.IsSchool(field)
            || (lexicon.IsOrganisation(field)
                && !lexicon.JoinsARoleToAWorkplace(field)
                && !lexicon.EndsInARegionCode(field)));

    // The first item is asked for a place, so "Göteborg, Receptionist" is no role and "Receptionist,
    // Göteborg" is one.
    private bool ReadsAsRole(string text) =>
        text.Length > 0
        && !DatePatterns.IsDateOnlyLine(text)
        && !lexicon.IsOrganisation(text)
        && !InlineSeparators.Split(text).Any(lexicon.IsSchool)
        && !lexicon.IsOrganisationUnit(text)
        && !IsPlace(InlineSeparators.Split(text)[0]);

    // A place in any casing. A place here only keeps text out of the title or completes an employer, so the
    // case rule that guards the contact block and the entry boundaries (#2347) is not needed.
    internal bool IsPlace(string text) =>
        ContactPatterns.IsBarePlace(text.ToUpperInvariant(), LetterCase.Capitals, places);

    private static bool TrySplitOnComma(string text, out string first, out string rest) =>
        CvLineShapes.TryReadHeaderFields(text, out first, out rest, out var separator)
        && CvLineShapes.IsCommaSeparator(separator);
}
