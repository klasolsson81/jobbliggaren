namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Which lines that glue two texts with a middle dot are an entry's header (#2574): "Montör · Exempel AB".
/// The same dot glues the items of a list ("Excel · SAP") and a workplace to its town, so the dot is a
/// header separator only with evidence: a period stands beside the line, and either the vocabularies
/// say which side is the employer and which the role, or nothing says that a side is something else.
/// A line without that evidence reads as if the dot were not there.
/// </summary>
internal readonly struct DottedHeader(CvParsingLexiconData lexicon, CvPlaceLexicon places)
{
    private EmployerFirstHeader EmployerFirst => new(lexicon, places);

    /// <summary>The line is a header split on its dot. The caller knows that a period stands beside it.</summary>
    internal bool IsHeader(string line) => TryRead(line, out _, out _);

    /// <summary>"Montör · Exempel AB": the second side names an organisation and the first does not.</summary>
    internal bool IsRoleThenEmployer(string line) =>
        TryRead(line, out var first, out var second)
        && lexicon.IsOrganisation(second)
        && !lexicon.IsOrganisation(first);

    /// <summary>
    /// The two sides of an entry's header line, for the field reader. Refused where no period stands
    /// beside the line, and where the line under the period is a header of its own: the dotted line is
    /// then the end of the entry above.
    /// </summary>
    internal bool TryReadFields(IReadOnlyList<string> lines, int headerLine, out string first, out string second)
    {
        first = second = string.Empty;
        return PeriodStandsBeside(lines, headerLine)
            && !IsHeaderUnderThePeriod(lines, headerLine)
            && !IsHeaderUnderTheLine(lines, headerLine)
            && TryRead(lines[headerLine], out first, out second);
    }

    private static bool PeriodStandsBeside(IReadOnlyList<string> lines, int headerLine)
    {
        var line = lines[headerLine].Trim();
        return DatePatterns.StripTrailingDate(line).Length < line.Length
            || (headerLine > 0 && DatePatterns.IsDateOnlyLine(lines[headerLine - 1]))
            || (headerLine + 1 < lines.Count && DatePatterns.IsDateOnlyLine(lines[headerLine + 1]));
    }

    // A sentence under the period is the entry's text, and so is a line whose comma or preposition is
    // followed by a lower-case word. Of two dotted lines the one the vocabularies decide is the header.
    private bool IsHeaderUnderThePeriod(IReadOnlyList<string> lines, int headerLine)
    {
        if (headerLine + 2 >= lines.Count || !DatePatterns.IsDateOnlyLine(lines[headerLine + 1]))
            return false;

        var below = lines[headerLine + 2];
        if (EntryBoundaries.IsProseLine(below))
            return false;

        if (IsHeader(below))
            return !IsDecided(lines[headerLine]) || IsDecided(below);

        return CvLineShapes.TryReadHeaderFields(below, out var first, out var second, out var separator)
            && (CvLineShapes.ReadsLowercaseHeader(separator)
                || AreRoleAndEmployer(first, second)
                || char.IsUpper(second[0]));
    }

    // "2020 – 2023" / "Heltid · Distans" / "Montör - Exempel AB": the period stands first, and the
    // vocabularies decide the line below the dotted one and not the dotted one.
    private bool IsHeaderUnderTheLine(IReadOnlyList<string> lines, int headerLine)
    {
        if (headerLine == 0 || headerLine + 1 >= lines.Count || !DatePatterns.IsDateOnlyLine(lines[headerLine - 1]))
            return false;

        var below = lines[headerLine + 1];
        return !EntryBoundaries.IsProseLine(below)
            && !IsDecided(lines[headerLine])
            && (IsDecided(below)
                || (CvLineShapes.TryReadHeaderFields(below, out var first, out var second, out _)
                    && AreRoleAndEmployer(first, second)));
    }

    private bool IsDecided(string line) =>
        CvLineShapes.TryReadDottedFields(line, out var first, out var second) && AreRoleAndEmployer(first, second);

    private bool TryRead(string line, out string first, out string second) =>
        CvLineShapes.TryReadDottedFields(line, out first, out second)
        && (AreRoleAndEmployer(first, second) || CouldBeRoleAndEmployer(first, second));

    // The vocabularies decide both sides, in either order.
    private bool AreRoleAndEmployer(string first, string second) =>
        EmployerFirst.IsEmployerThenRole(first, second)
        || (EmployerFirst.ReadsAsRole(first)
            && !HoldsRoleAndWorkplace(first)
            && (lexicon.IsOrganisation(second) || lexicon.IsSchool(second)));

    // The vocabularies do not decide. A line that opens in lower case is a list, one with a colon is a
    // labelled list and one that ends in a clause mark is a sentence. A place or a date is no field, and
    // a first side that splits by itself ("Montör, Nordprov · Heltid") holds both fields already.
    private bool CouldBeRoleAndEmployer(string first, string second) =>
        !char.IsLower(first[0])
        && !first.Contains(':', StringComparison.Ordinal)
        && !second.Contains(':', StringComparison.Ordinal)
        && !CvLineShapes.EndsInClauseMark(second)
        && !CvLineShapes.TryReadHeaderFields(first, out _, out _, out _)
        && IsNoPlaceOrDate(first)
        && IsNoPlaceOrDate(second);

    private bool IsNoPlaceOrDate(string field) =>
        !EmployerFirst.IsPlace(field) && !DatePatterns.IsDateOnlyLine(field);

    // "Montör på Nordprov". A comma says less: "Test Analyst, QA" is one role.
    private static bool HoldsRoleAndWorkplace(string field) =>
        CvLineShapes.TryReadHeaderFields(field, out _, out _, out var separator)
        && !CvLineShapes.IsCommaSeparator(separator);
}
