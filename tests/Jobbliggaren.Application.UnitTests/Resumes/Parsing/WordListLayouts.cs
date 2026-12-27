namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2465, ADR 0192 D19: invented sections with a Word list, and what each was written to say. In a body '|' ends a
/// line, '*' opens a list item and an empty line is a paragraph that gives a blank line.
///
/// <para>A header form names its lines in letters: R the role or degree, E the employer or school, P the period, T a
/// known town, X a town no vocabulary knows, C the country, H a scope and U a unit.</para>
/// </summary>
internal static class WordListLayouts
{
    /// <param name="Text">The lines of the entry's text.</param>
    /// <param name="Lines">Every line written for the entry.</param>
    /// <param name="Limit">The limit in ADR 0192 the entry can stand under, or 0.</param>
    internal sealed record Entry(string Role, string Employer, string? Period, string[] Text, string[] Lines, int Limit);

    internal sealed record Layout(bool IsEducation, string Body, Entry[] Entries);

    private static readonly string[] JobForms =
    [
        "R, E|P", "R, E P", "R|E|P", "R|E, T|P", "R|E P", "R|E, T P", "R|E|T|P", "P|R, E", "P|R|E", "P|R|E, T", "R P|E",
        "R P|E, T", "R|P|E, T", "R|P|E", "R, E", "R|E", "E, T|R|P", "E|R|P", "R - E|P", "R|U, E|P", "R|U|E|P", "R|E, U|P",
        "R|E|U|P", "R|E - T|P", "R|E|T, C|P", "R|E|T, C P", "E|R", "R|E, X|P", "R|E, X", "R|E|T P", "R|E|H|T|P",
        "E, T P|R", "E P|R",
    ];

    private static readonly string[] EducationForms =
    [
        "R, E|P", "R, E P", "R|E|P", "R|E, T|P", "R|E P", "P|R, E", "P|R|E", "R P|E", "R, E", "R|E", "R|E, T", "E|R",
        "R|E - T|P", "R|E|T, C|P", "R|E, X", "R|E, X|P", "R|E - T", "R, E|T P", "R|E|T P", "E, T P|R", "E P|R",
    ];

    private static readonly string[] Duties =
    [
        "", "*Budget", "*Testade betalflöden", "*Testade betalflöden|*Byggde testmiljö", "*Budget|*Personal|*Inköp",
        "*Testade betalflöden, Swish|*Byggde testmiljö", "*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden varje dag.",
        "Testade system åt kunder", "Ansvar för hela kedjan, från krav till leverans.|*Budget|*Personal",
        "*Testade betalflöden|*Testade kort, Swish", "*Kundservice|*Kassa, lager", "*Rapporter|*Excel, Word",
        "*Kassa, lager|*Excel, Word", "*Rapporter|*Excel, Word|*Inköp", "*Rapporter|*Personal|*Excel, Word",
        "*Testade betalflöden.|*Byggde testmiljö.", "Arbetsuppgifter:|*Testade betalflöden|*Byggde testmiljö",
    ];

    private static readonly string[] Courses =
    [
        "", "*Kurs i handel", "*Kurs i handel|*Kurs i juridik", "*Statistik, Juridik", "Läste även på halvfart.",
        "*Kurs i handel|*Kurs i juridik|Läste även på halvfart.", "*Läste på halvfart.",
        "*Läste på halvfart.|*Skrev en uppsats om handel.", "*Uppsats om handel 2015", "*Kurs i handel|*Excel, Word",
        "*Kurs i handel|*Bokföring, lön", "*Kurs i handel|*Kurs i juridik, Excel", "Innehåll:|*Kurs i handel|*Kurs i juridik",
    ];

    // The second entry has other tasks than the first, so a line that ends up in the wrong entry shows.
    private static readonly (string First, string Second)[] InTheSecond =
    [
        ("Testade", "Skrev"), ("Byggde", "Ledde"), ("Budget", "Lager"), ("Personal", "Kassa"), ("handel", "etik"),
        ("juridik", "logik"), ("Statistik", "Metod"),
    ];

    private static readonly string[] Roles = ["Testledare", "Säljare"], Degrees = ["Civilekonom", "Gymnasieexamen"];
    private static readonly string[] Employers = ["Exempel AB", "Prov AB"], UnknownEmployers = ["Exempelbutiken", "Provhuset"];
    private static readonly string[] Schools = ["Exempeluniversitetet", "Provuniversitetet"], UnknownSchools = ["Exempelskolan", "Provgymnasiet"];
    private static readonly string[] Periods = ["2020 - 2023", "2015 - 2018"], Towns = ["Göteborg", "Malmö"];
    private static readonly string[] UnknownTowns = ["Exempelby", "Provstad"], Units = ["Team Väst", "Team Öst"];

    /// <summary>Two entries in every pair of forms. In a pair of one form any of the header lines can be list items, in
    /// a pair of two forms none, the first or all.</summary>
    internal static IEnumerable<Layout> Pairs()
    {
        foreach (var education in Each(false, true))
        {
            var forms = education ? EducationForms : JobForms;
            var seen = new HashSet<string>();
            foreach (var layout in from first in forms from second in forms from layout in Pairs(education, first, second) select layout)
            {
                if (layout.Body.Contains('*', StringComparison.Ordinal) && seen.Add(layout.Body))
                    yield return layout;
            }
        }
    }

    private static IEnumerable<Layout> Pairs(bool education, string first, string second)
    {
        var all = (1 << first.Split('|').Length) - 1;
        var allBelow = (1 << second.Split('|').Length) - 1;
        return
            from known in Each(true, false)
            from items in first == second ? Enumerable.Range(0, all + 1) : Each(0, 1, all).Distinct()
            from itemsBelow in first == second ? Each(items) : Each(0, allBelow)
            from text in education ? Courses : Duties
            where first == second || text.Split('|').All(line => line.Length == 0 || line[0] == '*')
            from textApart in text.Length > 0 ? Each(false, true) : Each(false)
            from entriesApart in Each(false, true)
            let above = Write(first, items, education, known, 0, text, textApart)
            let below = Write(second, itemsBelow, education, known, 1, InTheSecond.Aggregate(text, (line, word) => line.Replace(word.First, word.Second, StringComparison.Ordinal)), textApart)
            select new Layout(education, above.Body + (entriesApart ? "||" : "|") + below.Body, [above.Entry, below.Entry]);
    }

    // One entry in a form, with those of its header lines as list items whose bits are set.
    private static (string Body, Entry Entry) Write(
        string form, int items, bool education, bool known, int place, string text, bool textApart, int? limit = null)
    {
        var role = (education ? Degrees : Roles)[place];
        var employer = (education ? known ? Schools : UnknownSchools : known ? Employers : UnknownEmployers)[place];
        var lines = form.Split('|');
        var written = lines.Select(Line).ToArray();
        var employerLine = lines.Where(line => line[0] == 'E')
            .Select(line => Line(line.Replace(" P", "", StringComparison.Ordinal))).FirstOrDefault(employer);
        string[] ownText = text.Length > 0 ? [.. text.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimStart('*'))] : [];
        var body = string.Join('|', written.Select((line, i) => ((items >> i) & 1) == 1 ? "*" + line : line));
        var period = form.Contains('P', StringComparison.Ordinal) ? Periods[place] : null;
        return (
            text.Length > 0 ? body + (textApart ? "||" : "|") + text : body,
            new Entry(role, employerLine, period, ownText, [.. written, .. ownText], limit ?? (period is null ? 1 : 0)));

        string Line(string line) => string.Concat(line.Select(letter => letter switch
        {
            'R' => role,
            'E' => employer,
            'P' => Periods[place],
            'T' => Towns[place],
            'X' => UnknownTowns[place],
            'C' => "Sverige",
            'H' => "Heltid",
            'U' => Units[place],
            _ => letter.ToString(),
        }));
    }

    /// <summary>The layouts the reads of #2465 found, that <see cref="Pairs()"/> does not hold.</summary>
    internal static IEnumerable<Layout> Found() =>
        Each(false, true).SelectMany(education =>
            DetailsBeforeThePeriod(education)
                .Concat(HeadersThatEndInAMark(education))
                .Concat(PeriodsWithShortYears(education))
                .Concat(PeriodFirst(education))
                .Concat(TwoOrders(education))
                .Concat(UnitsUnderTheRole(education))
                .Concat(PeriodsInTheText(education)));

    private static readonly (string Lines, int Limit)[] JobDetails =
    [
        ("Omfattning: Heltid|Avdelning: Nord", 0), ("Heltid|Avdelning: Nord", 0), ("Omfattning: Heltid|Team Väst", 0),
        ("Avdelning Nord|Kassa, lager och kundservice", 0), ("Kassa, lager och kundservice", 0), ("Kund: Team Väst, Prov AB", 0),
        ("Heltid", 0), ("Heltid, Göteborg", 0), ("Heltid - Göteborg", 0), ("Göteborg, Sverige", 0), ("Deltid, 50 %", 0),
        ("Heltid, Distans", 4), ("Oslo, Norge", 4), ("Avdelning Nord|Heltid", 4), ("Avdelning Nord|Heltid, Göteborg", 4),
    ];

    private static readonly (string Lines, int Limit)[] EducationDetails =
    [
        ("Program: Samhällsvetenskap|Inriktning: Ekonomi", 0), ("Samhällsprogrammet|Inriktning: Ekonomi", 0),
        ("Samhällsprogrammet|240 hp, heltid", 0), ("240 hp, heltid", 0), ("Samhällsprogrammet, inriktning ekonomi", 0),
        ("Distans", 0), ("Distans, Göteborg", 0), ("Distans - Göteborg", 0),
        ("Samhällsprogrammet, Ekonomi", 4), ("Samhällsprogrammet|Inriktning ekonomi", 4), ("Samhällsprogrammet|Distans, Göteborg", 4),
    ];

    // A role and its employer over details of the entry, and the period last, first or at the end of the details.
    private static IEnumerable<Layout> DetailsBeforeThePeriod(bool education) =>
        from known in Each(true, false)
        from first in Each("R, E|P", "R, E P", "P|R, E")
        from text in Each("", Text(education))
        from textApart in text.Length > 0 ? Each(false, true) : Each(false)
        from detail in education ? EducationDetails : JobDetails
        from form in first == "P|R, E" ? Each($"R|E|P|{detail.Lines}") : Each($"R|E|{detail.Lines}|P", $"R|E|{detail.Lines} P")
        from below in Each("", Text(education))
        let above = Write(first, 0, education, known, 0, text, textApart)
        let entry = WriteWithDetails(form, detail.Lines, detail.Limit, education, known, below)
        select new Layout(education, above.Body + "||" + entry.Body, [above.Entry, entry.Entry]);

    // The details are written as they stand: their capitals are no letters of a form.
    private static (string Body, Entry Entry) WriteWithDetails(
        string form, string details, int limit, bool education, bool known, string text)
    {
        var (body, entry) = Write(form.Replace(details, "#", StringComparison.Ordinal), 3, education, known, 1, text, textApart: false, limit);
        return (body.Replace("#", details, StringComparison.Ordinal),
            entry with { Lines = [.. entry.Lines.SelectMany(line => line.Replace("#", details, StringComparison.Ordinal).Split('|'))] });
    }

    // An undated entry with its header as a plain line over a list.
    private static IEnumerable<Layout> HeadersThatEndInAMark(bool education) =>
        from known in Each(true, false)
        from first in Each("R, E|P", "R, E P", "P|R, E")
        from mark in Each("", ".", ",", ":")
        from form in Each("R, E", "R hos E", "R på E", "R - E", "R")
        from text in education ? Courses : Duties
        where form == "R" || text.Contains('*', StringComparison.Ordinal)
        let above = Write(first, 0, education, known, 0, "", false)
        let entry = Write(form == "R" ? $"R{mark}|E" : form + mark, form == "R" ? 2 : 0, education, known, 1, text, false)
        select new Layout(education, above.Body + "||" + entry.Body, [above.Entry, entry.Entry]);

    /// <summary>An undated entry with its header as a plain line, over a list with a line below it that is no item.</summary>
    internal static IEnumerable<Layout> HeadersThatEndInAMarkOverALine() =>
        from education in Each(false, true)
        from known in Each(true, false)
        from first in Each("R, E|P", "R, E P", "P|R, E")
        from mark in Each("", ".", ",", ":")
        from form in Each("R, E", "R hos E", "R på E", "R - E", "R - egen firma", "R")
        where !education || form != "R - egen firma"
        from text in (education ? Courses : Duties).Where(text => text.StartsWith('*')).Append("*Testade betalflöden|*Byggde testmiljö|*Ledde ett team")
        from line in Each("Heltid", "Arbetade nära kunden", "Arbetade nära kunden.")
        let above = Write(first, 0, education, known, 0, "", false)
        let entry = Write(form == "R" ? $"R{mark}|E" : form + mark, form == "R" ? 2 : 0, education, known, 1, $"{text}|{line}", false)
        select new Layout(
            education, above.Body + "||" + entry.Body,
            [above.Entry, form == "R - egen firma" ? entry.Entry with { Employer = "egen firma" } : entry.Entry]);

    private static readonly string[] OtherPeriods =
    [
        "06/15 - 08/18", "15-18", "15/16", "09 - 12", "09/10 - 11/12", "150601-180630", "201506-201806", "Sommaren 15", "Sommaren -15",
        "Sommaren 2015", "Hösten 15 - våren 18", "HT15 - VT18", "HT 2015 - VT 2018", "aug 15 - jun 18", "feb-aug -15", "jan 15 till mars 18",
        "juni 2015 till augusti 2018", "2015 till 2018", "1 juni 2015 - 31 aug 2018", "2015", "2015 -", "2015 - 2018", "(2015 - 2018)", "2015/2016",
    ];

    // An entry as items with its period in a form the date patterns read or not.
    private static IEnumerable<Layout> PeriodsWithShortYears(bool education) =>
        from known in Each(true, false)
        from first in Each("R, E|P", "R, E P", "P|R, E")
        from period in OtherPeriods
        from fields in Each("*R|*E|*#", "*R|*E|*#|*A|*B", "*R|*E|*A|*B|*#", "*R|*E|*A|*B|*D|*#", "*R, E|*#", "*#|*R|*E")
        let above = Write(first, 0, education, known, 0, "", false)
        let entry = Write("R|E", 3, education, known, 1, "", false, limit: 0)
        let written = fields.Replace("*R", "*" + entry.Entry.Role, StringComparison.Ordinal)
            .Replace("*E", "*" + entry.Entry.Employer, StringComparison.Ordinal)
            .Replace(", E", ", " + entry.Entry.Employer, StringComparison.Ordinal)
            .Replace("*A", education ? "*Kurs i etik" : "*Skrev testfall", StringComparison.Ordinal)
            .Replace("*B", education ? "*Kurs i logik" : "*Ledde möten", StringComparison.Ordinal)
            .Replace("*D", education ? "*Kurs i media" : "*Skötte lagret", StringComparison.Ordinal)
            .Replace("#", period, StringComparison.Ordinal)
        select new Layout(education, above.Body + "||" + written, [above.Entry, entry.Entry with { Lines = [.. written.Split('|').Select(line => line[1..])] }]);

    // The period on the line above the header, which ends in a year or a mark or names the employer alone.
    private static IEnumerable<Layout> PeriodFirst(bool education) =>
        from known in Each(true, false)
        from text in Each("", Text(education).Split('|')[0], Text(education))
        from textApart in text.Length > 0 ? Each(false, true) : Each(false)
        from entriesApart in Each(false, true)
        from form in Each("P|R, E", "P|R, E 2010", "P|R, E.", "P|R, E:", "P|R, E,", "P|R hos E", "P|R på E.", "P|R", "P|E, T", "R|P|E, T", "R|P|E", "R|E|P", "P|R|E")
        from items in form[0] == 'R' ? Each(0, 1) : Each(0)
        from below in Each("", Text(education), education ? "Läste på halvfart." : "Kassa, lager och kundservice")
        let above = Write("P|R, E", 0, education, known, 0, text, textApart)
        let entry = Write(form, items, education, known, 1, InTheSecond.Aggregate(below, (line, word) => line.Replace(word.First, word.Second, StringComparison.Ordinal)), false)
        where (above.Body + entry.Body).Contains('*', StringComparison.Ordinal)
        select new Layout(education, above.Body + (entriesApart ? "||" : "|") + entry.Body, [above.Entry, entry.Entry]);

    // The role below its employer in the first entry and above it in the second, a header that ends in a year, and one
    // that ends in an abbreviation.
    private static IEnumerable<Layout> TwoOrders(bool education) =>
        from known in Each(true, false)
        from first in Each("E, T P|R", "E P|R", "E - T P|R", "E, U P|R", "R P|E", "R, kök m.m. P|E", "R, E|P", "R, E P", "R|E|P")
        from firstItems in first.Contains("|E", StringComparison.Ordinal) || first.EndsWith("|R", StringComparison.Ordinal) ? Each(0, 2) : Each(0)
        from text in Each("", Text(education), Text(education).Replace("|", ".|", StringComparison.Ordinal) + ".")
        from second in Each("R|E, T|P", "R|E, T P", "R|E|P", "R|E 2010|P", "R, E|P", "R, E 2010|P", "E, T|P", "R|E, U|P")
        from secondItems in second.StartsWith("R|", StringComparison.Ordinal) ? Each(0, 1) : Each(0)
        from below in Each("", Text(education))
        let above = Write(first, firstItems, education, known, 0, text, false)
        let entry = Write(
            second, secondItems, education, known, 1,
            InTheSecond.Aggregate(below, (line, word) => line.Replace(word.First, word.Second, StringComparison.Ordinal)), false,
            limit: second == "R|E, U|P" && secondItems == 1 ? 3 : null)
        where (above.Body + entry.Body).Contains('*', StringComparison.Ordinal)
        select new Layout(
            education, above.Body + "|" + entry.Body,
            [first.Contains("m.m.", StringComparison.Ordinal) ? above.Entry with { Role = above.Entry.Role + ", kök m.m." } : above.Entry, entry.Entry]);

    // A role over its scope or its unit, as items above the employer.
    private static IEnumerable<Layout> UnitsUnderTheRole(bool education) =>
        from known in Each(true, false)
        from first in Each("R, E|P", "R, E P", "R|E|P")
        from form in Each("R|U|E|P", "R|U|E, T|P", "R|H|U, E|P", "R|H|U|E|P", "R|H|E, U|P", "R|U|E P")
        from below in Each("", Text(education))
        let above = Write(first, 0, education, known, 0, "", false)
        let entry = Write(form, 3, education, known, 1, below, false, limit: 3)
        select new Layout(education, above.Body + "||" + entry.Body, [above.Entry, entry.Entry]);

    // An assignment, a placement or an exchange with a period of its own among the tasks.
    private static IEnumerable<Layout> PeriodsInTheText(bool education) =>
        from known in Each(true, false)
        from first in Each("R, E|P", "R, E P", "R|E|P", "P|R, E")
        from line in education
            ? Each("LIA, Exempelkliniken", "Testgymnasiet, Kista", "Utbytesstudier, London", "Praktik hos Betaskolan")
            : Each("Uppdrag, Provmyndigheten", "Uppdrag hos Provmyndigheten", "Föräldraledig, heltid")
        from period in Each(" 2021 - 2022", "|2021 - 2022")
        from item in Each("*", "")
        from tasksBelow in Each(false, true)
        from textApart in Each(false, true)
        from entriesApart in Each(false, true)
        let above = Write(
            first, 0, education, known, 0,
            $"{Text(education)}|{item}{line}{period.Replace("|", "|" + item, StringComparison.Ordinal)}" + (tasksBelow ? "|*Budget" : ""), textApart, limit: 5)
        let entry = Write("R, E|P", 0, education, known, 1, "", false)
        select new Layout(education, above.Body + (entriesApart ? "||" : "|") + entry.Body, [above.Entry, entry.Entry]);

    /// <summary>A list below an entry with a line that is no item among or below its items: the entry's text, or an
    /// undated entry over its own.</summary>
    internal static IEnumerable<Layout> ListsWithOtherLines() =>
        from education in Each(false, true)
        from known in Each(true, false)
        from first in Each("R, E|P", "R, E P", "P|R, E")
        from own in (education ? TextsWithALine.Select(text => text.Replace("Testade betalflöden", "Kurs i handel", StringComparison.Ordinal).Replace("Byggde testmiljö", "Kurs i juridik", StringComparison.Ordinal)) : TextsWithALine)
            .Select(text => (Text: text, Below: ((string Body, Entry Entry)?)null))
            .Concat(UndatedOverALine(education).Select(entry => (Text: "", Below: ((string Body, Entry Entry)?)entry)))
        let above = Write(first, 0, education, known, 0, own.Text, true)
        let last = Write(first, 0, education, known, 1, "", false)
        select own.Below is { } undated
            ? new Layout(education, above.Body + "||" + undated.Body, [above.Entry, undated.Entry])
            : new Layout(education, above.Body + "||" + last.Body, [above.Entry, last.Entry]);

    private static readonly string[] TextsWithALine =
        [.. from items in Each("*Testade betalflöden|*Byggde testmiljö#", "*Testade betalflöden#|*Byggde testmiljö", "*Kassa|*Lager#", "Arbetsuppgifter:|*Testade betalflöden|*Byggde testmiljö#")
            from line in Each("Arbetade nära kunden varje dag", "Arbetade nära kunden varje dag.", "Verktyg: Azure, Jira", "C#, .NET, Azure", "Java, Azure", "åt stora kunder")
            select items.Replace("#", "|" + line, StringComparison.Ordinal)];

    private static IEnumerable<(string Body, Entry Entry)> UndatedOverALine(bool education) =>
        from role in education ? Each("Gymnasieexamen", "Tekniskt basår", "Kurs i handel", "Studerade ekonomi") : Each("Säljare", "Vikarierande säljare", "Personlig assistent", "Volontär i kaféet", "Ansvarig för kassan", "Arbetade som vårdbiträde", "Jobbade i butik", "Blandade uppdrag", "Fjärde maskinist", "Fairtrade ambassadör")
        from employer in education ? Each("Provgymnasiet", "Provskolans vuxenutbildning") : Each("Provhuset", "Röda Korset", "Exempels bageri", "Privat arbetsgivare", "egen firma", "Exempels kommun", "Skövde kommun", "Skövde bostäder", "Tilde design")
        from employerFirst in Each(false, true)
        from line in Each("Jag trivdes.", "Jag trivdes", "Heltid", "heltid")
        let header = employerFirst ? Each(employer, role) : Each(role, employer)
        from isItem in Each(true, false)
        select ($"*{header[0]}|{(isItem ? "*" : "")}{header[1]}|{line}", new Entry(header[0], header[1], null, [line], [.. header, line], 1));

    /// <summary>A list under a job whose items or loose line end in full stops, a second list below it and a job with a
    /// period below that.</summary>
    internal static IEnumerable<Layout> ListsBelowSentences() =>
        from items in Each("*Testade betalflöden.|*Byggde testmiljö.", "*Testade betalflöden|*Byggde testmiljö", "*Testade betalflöden.|*Byggde testmiljö", "*Kassa.|*Lager.")
        from line in Each("", "|Arbetade nära kunden.", "|Arbetade nära kunden", "|Allt i nära samarbete med kunden.")
        from second in Each("*Skötte kassan|*Packade varor", "*Skötte kassan.|*Packade varor.", "*Skötte kassan|*Packade varor|Sålde kläder", "*Kassa|*Lager", "*Skötte kassan", "Ansvar:|*Kassa|*Lager")
        from below in Each("", "|", "||")
        from employer in below.Length == 0 ? Each("") : Each("Provhuset", "Prov AB", "Provhuset, Göteborg")
        from form in below.Length == 0 ? Each("") : Each("R, E|P", "R, E P", "P|R, E", "R|E|P")
        let own = $"{items}{line}|{second}".Split('|').Select(text => text.TrimStart('*')).ToArray()
        let header = form.Replace("R", "Säljare", StringComparison.Ordinal).Replace("E", employer, StringComparison.Ordinal).Replace("P", "2015 - 2018", StringComparison.Ordinal)
        select new Layout(
            false, $"Testledare, Exempel AB|2020 - 2023||{items}{line}||{second}{below}{header}",
            [new Entry("Testledare", "Exempel AB", "2020 - 2023", own, own, 0),
                .. below.Length == 0 ? [] : new[] { new Entry("Säljare", employer, "2015 - 2018", [], header.Split('|'), 0) }]);

    /// <summary>A job or an education that names no employer or school, over a list with a line that is no item.</summary>
    internal static IEnumerable<Layout> HeadersWithoutAnEmployer() =>
        from education in Each(false, true)
        let role = education ? "Civilekonom" : "Frilansfotograf"
        from form in Each("R|P", "R P", "P|R", "R, Göteborg|P", "R, Göteborg P", "P|R, Göteborg", "R, heltid|P", "R|heltid|P", "R|Göteborg|P")
        from period in Each("2020 - 2023", "2020-2023", "2020–2023")
        let header = form.Replace("R", role, StringComparison.Ordinal).Replace("P", period, StringComparison.Ordinal)
        from text in TextsWithALine
        let lines = text.Split('|').Select(line => line.TrimStart('*')).ToArray()
        select new Layout(education, $"{header}||{text}", [new Entry(role, "-", period, lines, lines, 0)]);

    /// <summary>The same with a line above the header that ends in a mark. The entry starts on the line below it.</summary>
    internal static IEnumerable<Layout> HeadersBelowALine() =>
        from education in Each(false, true)
        let role = education ? "Civilekonom" : "Frilansfotograf"
        let employer = education ? "Exempelskolan" : "Exempel AB"
        from line in Each("Konsultuppdrag:", "Testledare,", "Titel: Testledare", "Jag arbetade som konsult.")
        from form in Each("R, Göteborg|P", "R, Göteborg P", "R, heltid|P", "E, Göteborg|P", "E, Göteborg P", "R, E|P", "R, E P")
        let header = form.Replace("R", role, StringComparison.Ordinal).Replace("E", employer, StringComparison.Ordinal)
            .Replace("P", "2020 - 2023", StringComparison.Ordinal)
        from text in TextsWithALine
        let lines = text.Split('|').Select(line => line.TrimStart('*')).ToArray()
        select new Layout(
            education, $"{line}|{header}||{text}",
            [new Entry(form[0] == 'R' ? role : "-", form.Contains('E', StringComparison.Ordinal) ? employer : "-", "2020 - 2023", lines, [line, .. lines], 0)]);

    // ── Educations with the mark in the text, as a PDF has it (ADR 0194, amendment 2026-12-27) ──────

    private static readonly string[] MarkedSchools = ["Exempeluniversitetet", "Exempelskolan", "Exempel Utbildning AB"];

    private static readonly string[] SecondSchools = ["Provuniversitetet", "Provgymnasiet"];

    private static readonly Entry[] DatedEntries =
        [Marked("Civilekonom", "Exempelskolan", "2016 - 2019", "Civilekonom, Exempelskolan"), Marked("Gymnasieexamen", "Provgymnasiet", "2009 - 2012", "Gymnasieexamen, Provgymnasiet")];

    private static readonly string[] DatedLines = ["Civilekonom, Exempelskolan, 2016 - 2019", "Gymnasieexamen, Provgymnasiet, 2009 - 2012"];

    private static readonly string[][] PeriodsAbove =
        [["2012 - 2015", "2009 - 2012", "2006 - 2009"], ["2012 - 2015", "2009/10 - 2011/12", "HT06 - VT09"], ["2012 - 2015", "2011", "2010"]];

    private static readonly string[][] EducationsBelowThem =
    [
        ["Naturvetenskap"], ["Naturvetenskap", "Samhällskunskap"], ["Naturvetenskap", "Samhällskunskap", "Teknik"],
        ["Gymnasieexamen, Provskolan"], ["Gymnasieexamen, Provskolan", "Grundskola, Betaskolan"],
        ["Gymnasieexamen, Provskolan", "Grundskola, Betaskolan", "Musikskola, Deltaskolan"],
    ];

    // An education on one line, and the names it was written with.
    private static IEnumerable<(string Line, string Role, string Employer)> OneLine(string role, string[] schools) =>
        from school in schools
        from place in Each("", ", Göteborg", ", Exempelby", ", distans")
        select ($"{role}, {school}{place}", role, school + place);

    private static Entry Marked(string role, string employer, string? period, params string[] lines) =>
        new(role, employer, period, [], lines, 0);

    /// <summary>One education over its period as an item, alone or above what can stand below it.</summary>
    internal static IEnumerable<Layout> EducationsOverAPeriodItem() =>
        from mark in Each("• ", "- ")
        from headerMark in Each("", mark)
        from header in OneLine("Civilekonom", MarkedSchools)
            .Concat([
                ("Kandidatexamen|Exempeluniversitetet, Göteborg", "Kandidatexamen", "Exempeluniversitetet, Göteborg"),
                ("Kandidatexamen|Exempelskolan, Göteborg", "Kandidatexamen", "Exempelskolan, Göteborg"),
                ("Kandidatexamen|Exempeluniversitetet", "Kandidatexamen", "Exempeluniversitetet"),
            ])
        where headerMark.Length == 0 || !header.Item1.Contains('|', StringComparison.Ordinal)
        from below in Each(
            "", $"|{mark}Uppsats om handel", $"|{mark}Uppsats om handel|{mark}Betyg i alla ämnen", "|Läste även på halvfart.", "||Läste även på halvfart.",
            $"|{mark}Gymnasieexamen", $"|{mark}Gymnasieexamen|{mark}2009 - 2012", $"|{mark}Utbytesår 2013 - 2014|{mark}Uppsats om handel")
        select new Layout(true, $"{headerMark}{header.Item1}|{mark}2012 - 2015{below}", [Marked(header.Item2, header.Item3, "2012 - 2015", header.Item1.Split('|'))]);

    /// <summary>A list where each education stands over its period, with and without a mark on the period.</summary>
    internal static IEnumerable<Layout> ListsOfEducationsOverTheirPeriods() =>
        from mark in Each("• ", "- ")
        from periodMark in Each("", mark)
        from first in OneLine("Civilekonom", MarkedSchools)
        from second in OneLine("Gymnasieexamen", SecondSchools)
        from detail in Each("", $"|{mark}Betyg i alla ämnen")
        from last in Each("", "|" + mark + "Grundskola, Provskolan")
        select new Layout(
            true, $"{mark}{first.Line}|{periodMark}2012 - 2015{detail}|{mark}{second.Line}|{periodMark}2009 - 2012{detail}{last}",
            [Marked(first.Role, first.Employer, "2012 - 2015", first.Line), Marked(second.Role, second.Employer, "2009 - 2012", second.Line),
                .. last.Length > 0 ? new[] { Marked("Grundskola", "Provskolan", null, "Grundskola, Provskolan") } : []]);

    /// <summary>A list whose educations have their periods on their own lines, and one item over its period among them.</summary>
    internal static IEnumerable<Layout> DatedEducationsAroundAnItemOverItsPeriod(params (string Item, string? Role, string? Employer)[] items) =>
        from mark in Each("• ", "- ")
        from periodMark in Each("", mark)
        from item in items
        from place in Each(0, 1, 2)
        from detail in Each("", $"|{mark}Betyg i alla ämnen")
        let dated = DatedLines.Select(line => mark + line).ToArray()
        let lines = dated.Take(place).Append($"{mark}{item.Item}|{periodMark}2013 - 2014").Concat(dated.Skip(place))
        let known = item.Role is null ? [] : new[] { Marked(item.Role, item.Employer!, "2013 - 2014", item.Item) }
        select new Layout(
            true, string.Join('|', lines) + detail,
            [.. DatedEntries, .. known]);

    internal static (string Item, string? Role, string? Employer)[] EducationItems() =>
        [.. OneLine("Kandidatexamen", MarkedSchools).Append(("Kandidatexamen, Högskolan för scen och musik", "Kandidatexamen", "Högskolan för scen och musik"))
            .Append(("Kandidatexamen, Exempelskolan för handel och ekonomi", "Kandidatexamen", "Exempelskolan för handel och ekonomi"))];

    internal static (string Item, string? Role, string? Employer)[] ItemsThatFormRefuses() => NoEducations(
        "LIA, Exempel AB", "LIA, Exempel AB, Göteborg", "Kurser i Excel, Word och PowerPoint", "Kurser i Excel, Word samt PowerPoint", "Kurser i Excel, Word & PowerPoint",
        "Kurser i Excel, Word and PowerPoint", "Kurser i Excel, Word/PowerPoint", "Kurser i Excel, Word, PowerPoint", "Kurser i ekonomi, statistik", "Utbytesår, Göteborg", "Truckkort");

    internal static (string Item, string? Role, string? Employer)[] ItemsThatReadAsAnEducation() =>
        NoEducations("LIA, Exempelkliniken", "Ordförande, Studentkåren", "Kurser i Excel, Word", "Utbytesår, Exempelby");

    private static (string Item, string? Role, string? Employer)[] NoEducations(params string[] items) =>
        [.. items.Select(item => (item, (string?)null, (string?)null))];

    /// <summary>The periods stand above, and what stands first has none: a school and its town over its programmes, or an
    /// education whose period was not written.</summary>
    internal static IEnumerable<Layout> PeriodsAboveTheirEducations() =>
        from mark in Each("• ", "- ")
        from firstMark in Each("", mark)
        from first in Each(
            ("Exempeluniversitetet, Göteborg", "Exempeluniversitetet", "Göteborg"), ("Provgymnasiet, Göteborg", "Provgymnasiet", "Göteborg"),
            ("Provgymnasiet, Exempelby", "Provgymnasiet", "Exempelby"), ("Civilekonom, Exempelskolan", "Civilekonom", "Exempelskolan"),
            ("Civilekonom, Exempeluniversitetet", "Civilekonom", "Exempeluniversitetet"), ("Exempeluniversitetet|Handelsprogrammet, Göteborg", "Handelsprogrammet, Göteborg", "Exempeluniversitetet"))
        where firstMark.Length == 0 || !first.Item1.Contains('|', StringComparison.Ordinal)
        from periods in PeriodsAbove
        from below in EducationsBelowThem
        from detail in Each("", $"|{mark}Betyg i alla ämnen")
        select new Layout(
            true, $"{firstMark}{first.Item1}|" + string.Join('|', below.Select((line, i) => $"{mark}{periods[i]}|{mark}{line}{detail}")),
            [Marked(first.Item2, first.Item3, null, first.Item1.Split('|')),
                .. below.Select((line, i) => (Names: line.Split(", "), Line: line, Period: periods[i])).Where(entry => entry.Names.Length > 1)
                    .Select(entry => Marked(entry.Names[0], entry.Names[1], entry.Period, entry.Line))]);

    /// <summary>Two entries whose names stand on one line with a middle dot, over a list each.</summary>
    internal static IEnumerable<Layout> DottedHeaders() =>
        from education in Each(false, true)
        from form in Each("R · E|P", "R · E P", "P|R · E", "R · E 2023", "E · R|P", "R · E (P)")
        from second in Each("R · E|P", "R · E P", "R · E 2019", "R, E|P")
        from text in (education ? Courses : Duties).Concat(TextsWithALine)
            .Concat(TextsWithALine.Select(text => text.Replace("Azure, Jira", "Azure · Jira", StringComparison.Ordinal).Replace("nära kunden", "åt Nordprov AB", StringComparison.Ordinal))).Distinct()
        where text.Contains('*', StringComparison.Ordinal)
        from textBelow in Each("", Text(education))
        let above = Write(form, 0, education, true, 0, text, true, limit: 0)
        let below = Write(second, 0, education, true, 1, textBelow, true, limit: 0)
        select new Layout(education, above.Body + "||" + below.Body, [Dated(above.Entry, form), Dated(below.Entry, second)]);

    private static Entry Dated(Entry entry, string form) =>
        form.EndsWith("2023", StringComparison.Ordinal) || form.EndsWith("2019", StringComparison.Ordinal) ? entry with { Period = form[^4..] } : entry;

    private static string Text(bool education) =>
        education ? "*Kurs i handel|*Kurs i juridik" : "*Testade betalflöden|*Byggde testmiljö";

    private static T[] Each<T>(params T[] items) => items;
}
