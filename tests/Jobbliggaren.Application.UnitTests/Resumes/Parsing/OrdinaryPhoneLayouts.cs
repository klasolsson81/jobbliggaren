namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: whole CVs of ordinary kinds in which the only phone number is the user's own. Each kind stands in a set, named by
/// what stands near the number. Every value is invented.
/// </summary>
internal static class OrdinaryPhoneLayouts
{
    private const string Its = "testa@example.org";
    private const string Another = "kattis85@example.org";
    private const string Job = "Erfarenhet\nTestare, Exempel AB\n2020 - 2022";
    private const string School = "Utbildning\nExempelgymnasiet\n2016 - 2019";
    private const string Top = "Testa Testsson\nSäljare";

    // Where one or two lines of contact details stand.
    private static readonly (string Set, Func<string, string> Cv)[] CvsWithABlock =
    [
        // A title and an employer right below the name.
        .. from title in (string[])["Säljare, Exempel Två", "Säljare på Exempel Två", "Säljare \u2013 Exempel Två", "Projektledare, Scrum Master",
               "Exempel Två, Säljare", "Exempel Två\nSäljare", "Exempel Två\nExempel Tre"]
           from address in (string[])[Its, Another]
           select Named($"title: {title.ReplaceLineEndings(" / ")}, {address}", part => $"Testa Testsson\n{title}\n{part}\n{address}\n\n{Job}"),

        // Contact lines after the jobs, with an address made of the name.
        ("after the jobs: number above the address", part => $"{Top}\n\n{Job}\n\nKontakt\n{part}\n{Its}"),
        ("after the jobs: number below the address", part => $"{Top}\n\n{Job}\n\nKontakt\n{Its}\n{part}"),
        ("after the jobs: number, blank line, address", part => $"{Top}\n\n{Job}\n\nKontakt\n{part}\n\n{Its}"),
        ("after the jobs: address, blank line, number", part => $"{Top}\n\n{Job}\n\nKontakt\n{Its}\n\n{part}"),
        ("after the jobs: town and country above", part => $"{Top}\n\n{Job}\n\nKontakt\nGöteborg, Sverige\n{part}\n{Its}"),
        ("after the jobs: street and town above", part => $"{Top}\n\n{Job}\n\nKontakt\nExempelgatan 1, Göteborg\n{part}\n{Its}"),
        ("after the jobs: town like a name above", part => $"{Top}\n\n{Job}\n\nKontakt\nVästra Frölunda\n{part}\n{Its}"),
        ("after the jobs: longer own name above", part => $"{Top}\n\n{Job}\n\nKontakt\nTesta Maria Testsson\n{part}\n{Its}"),
        ("after the jobs: address only at the top", part => $"Testa Testsson\n{Its}\n\n{Job}\n\nKontakt\n{part}"),
        ("after the jobs: no address in the CV", part => $"{Top}\n\n{Job}\n\nKontakt\n{part}"),
        ("after the jobs: name on two lines", part => $"TESTA\nTESTSSON\n\n{Job}\n\nKontakt\n{part}\n{Its}"),
        ("after the jobs: name on the third line", part => $"Curriculum Vitae\nSäljare\nTesta Testsson\n\n{Job}\n\nKontakt\n{Its}\n{part}"),
        ("side column first", part => $"{School}\n\nKontakt\n{part}\n{Its}\n\nTesta Testsson\nSäljare\n\n{Job}"),
        ("after the jobs, under an unknown contact heading: Kontaktinfo", part => $"{Top}\n\n{Job}\n\n{School}\n\nKontaktinfo\n{Its}\n{part}"),
        ("after the jobs, under an unknown contact heading: Personalia", part => $"{Top}\n\n{Job}\n\n{School}\n\nPersonalia\n{part}\n{Its}"),

        // The same with an address that is not made of the name.
        ("after the jobs, another address: number above", part => $"{Top}\n\n{Job}\n\nKontakt\n{part}\n{Another}"),
        ("after the jobs, another address: number below", part => $"{Top}\n\n{Job}\n\nKontakt\n{Another}\n{part}"),
        ("after the jobs, another address: town and country above", part => $"{Top}\n\n{Job}\n\nKontakt\nGöteborg, Sverige\n{part}\n{Another}"),
        ("after the jobs, another address, under Personuppgifter: number above", part => $"{Top}\n\n{Job}\n\nPersonuppgifter\n{part}\n{Another}"),
        ("after the jobs, another address, under Personuppgifter: number below", part => $"{Top}\n\n{Job}\n\nPersonuppgifter\n{Another}\n{part}"),
        ("after the jobs, another address: own name above", part => $"{Top}\n\n{Job}\n\nKontakt\nTesta Testsson\n{part}\n{Another}"),

        // Last in the CV without a heading of their own.
        ("last under an education: number above the address", part => $"{Top}\n\n{Job}\n\n{School}\n\n{part}\n{Its}"),
        ("last under an education: number below the address", part => $"{Top}\n\n{Job}\n\n{School}\n\n{Its}\n{part}"),
        ("last under an education, another address", part => $"{Top}\n\n{Job}\n\n{School}\n\n{Another}\n{part}"),
        ("last under an education, no address", part => $"{Top}\n\n{Job}\n\n{School}\n\n{part}"),
        ("last under an education, no blank line: number above the address", part => $"{Top}\n\n{Job}\n\n{School}\n{part}\n{Its}"),
        ("last under an education, no blank line: number below the address", part => $"{Top}\n\n{Job}\n\n{School}\n{Its}\n{part}"),
        ("last under the references: number above the address", part => $"{Top}\n\n{Job}\n\nReferenser\nReferenser lämnas på begäran.\n\n{part}\n{Its}"),
        ("last under the references: number below the address", part => $"{Top}\n\n{Job}\n\nReferenser\nReferenser lämnas på begäran.\n\n{Its}\n{part}"),
        .. from heading in (string[])["Språk\nSvenska, engelska", "Kompetenser\nExcel, Word", "Körkort\nB", "Intressen\nLöpning", "Certifikat\nTruckkort", "Övrigt\nJag är rökfri."]
           from below in (bool[])[true, false]
           select Named($"last under {heading.Split('\n')[0]}: number {(below ? "below" : "above")} the address",
               part => $"{Top}\n\n{Job}\n\n{heading}\n\n{(below ? $"{Its}\n{part}" : $"{part}\n{Its}")}"),

        ("under a job in the middle of the CV: number above the address", part => $"{Top}\n\n{Job}\n\n{part}\n{Its}\n\nSpråk\nSvenska, engelska"),
        ("under a job in the middle of the CV: number below the address", part => $"{Top}\n\n{Job}\n\n{Its}\n{part}\n\nSpråk\nSvenska, engelska"),

        // Above the first job.
        ("above the first job, under Kontakt: town like a name above", part => $"{Top}\n\nKontakt\nVästra Frölunda\n{part}\n{Its}\n\n{Job}"),
        ("above the first job, under Kontakt: town and country above", part => $"{Top}\n\nKontakt\nGöteborg Sverige\n{part}\n{Another}\n\n{Job}"),
        ("above the first job, under Kontakt: longer own name above", part => $"{Top}\n\nKontakt\nTesta Maria Testsson\n{part}\n{Its}\n\n{Job}"),
        ("above the first job, under Kontakt: a period in the profile", part => $"{Top}\n\nProfil\nSäljare på Exempel AB 2015 - 2020 med ansvar för butiken.\n\nKontakt\n{part}\n{Another}\n\n{Job}"),
        ("above the first job, under Kontakt: no blank line below", part => $"{Top}\n\nProfil\nVan vid lagarbete.\nKontakt\n{part}\n{Another}\n{Job}"),
    ];

    // Where one phone number stands on a line with other words.
    private static readonly (string Set, Func<string, string> Cv)[] CvsWithALine =
    [
        .. from line in (string[])["{0} | Körkort B", "Körkort B | {0}", "{0}, Körkort B", "Contact Number: {0}", "Telephone Number: {0}", "Web Developer | {0}", "{0} | Web Developer"]
           from address in (string[])[Its, Another]
           from beside in (bool[])[true, false]
           select Named($"line: {line.Replace("{0}", "...", StringComparison.Ordinal)}, {address} {(beside ? "on the line" : "below")}",
               number => $"Testa Testsson\n{line.Replace("{0}", number, StringComparison.Ordinal)}{(beside ? " | " : "\n")}{address}\n\n{Job}"),
        .. from heading in (string[])["Språk\nSvenska", "Körkort\nB", "Utbildning\nExempelgymnasiet\n2016 - 2019"]
           select Named($"last line of the CV, under {heading.Split('\n')[0]}: name, number and address",
               number => $"{Top}\n\n{Job}\n\n{heading}\n\nTesta Testsson | {number} | {Its}"),
        ("sentence in the profile", number => $"{Top}\n{Its}\n\nProfil\nRing mig gärna på {number} om du vill veta mer.\n\n{Job}"),
    ];

    // A whole number in groups that are less common.
    private static readonly string[] OtherGroups =
        ["070-555 2012", "07012 34567", "07 01 23 45 67", "+46 70 555 2012", "070 5552012", "0705 55 20 12", "070-55 520 12", "08 555 2012", "0701-234 567"];

    internal static IEnumerable<(string Set, PhoneNumberLayouts.Layout Layout)> All() =>
        (from cv in CvsWithABlock
         from one in PhoneNumberLayouts.Items
         from other in PhoneNumberLayouts.Items.Where(item => item != one).Prepend(default)
         where one.Number is not null || other.Number is not null
         from separator in other.Text is null ? (string[])[""] : [" | ", "\n"]
         select (cv.Set, new PhoneNumberLayouts.Layout(cv.Cv(one.Text + separator + other.Text), PhoneNumberLayouts.Numbers(one, other))))
        .Concat(
            from cv in CvsWithALine
            from one in PhoneNumberLayouts.Items
            where one.Number is not null && !one.Text.Contains('\n', StringComparison.Ordinal)
            select (cv.Set, new PhoneNumberLayouts.Layout(cv.Cv(one.Text), PhoneNumberLayouts.Numbers(one))))
        .Concat(
            from number in OtherGroups
            from address in (string[])[Its, Another]
            select ("other groups: " + number, new PhoneNumberLayouts.Layout($"Testa Testsson\n{number}\n{address}\n\n{Job}", [number])));

    /// <summary>The same CVs with months in the job's period, which <c>main</c> reads in another way.</summary>
    internal static IEnumerable<(string Set, PhoneNumberLayouts.Layout Layout)> WithMonths() =>
        All().Select(one => (one.Set, one.Layout with { Text = one.Layout.Text.Replace("2020 - 2022", "2019-01 - 2021-12", StringComparison.Ordinal) }));

    private const string TheirNumber = PhoneNumberLayouts.RefereesNumber;

    // What stands under a contact heading that is somebody else's.
    private static readonly string[] AnothersContactLines =
    [
        $"Chef Chefsson\n{TheirNumber}", $"Chef Chefsson, VD\n{TheirNumber}", $"Chef Chefsson\nPlatschef\n{TheirNumber}", $"Platschef: Chef Chefsson\n{TheirNumber}",
        $"Chef Chefsson, {TheirNumber}", $"{TheirNumber}\nChef Chefsson", $"Chef Chefsson\nchef@example.com\n{TheirNumber}", $"Kontaktperson\n{TheirNumber}",
        $"Växel {TheirNumber}", $"Exempel AB\n{TheirNumber}",
        // Nothing here names anybody.
        TheirNumber, $"Platschef\n{TheirNumber}", $"Närmaste chef\n{TheirNumber}", $"Anna\n{TheirNumber}", $"chef@example.com\n{TheirNumber}",
        $"{TheirNumber}\nchef@example.com", $"Exempelgatan 5, 412 58 Göteborg\n{TheirNumber}",
    ];

    /// <summary>A contact section below the first job that is a contact person's, an employer's or a referee's.</summary>
    internal static IEnumerable<(string Set, PhoneNumberLayouts.Layout Layout)> WithAnothersContactSection() =>
        from their in AnothersContactLines
        from heading in (string[])["Kontakt", "Kontaktuppgifter", "Personuppgifter"]
        from top in (string[])[Top, $"{Top}\n{Its}", $"{Top}\n{Another}", $"{Top}\n{Its}\n070.000.00.00"]
        from job in (string[])[Job, "Erfarenhet\nTestare, Exempel AB\n2020-01 \u2013 2022-06"]
        from cv in (string[])
        [
            $"{top}\n\n{job}\n\n{heading}\n{their}", $"{top}\n\n{job}\n\n{heading}\n{their}\n\n{School}",
            $"{top}\n\n{job}\n\nReferenser\nChef Chefsson, Exempel AB\n\n{heading}\n{their}",
        ]
        select ($"{heading}, another's: {their.ReplaceLineEndings(" / ")}", new PhoneNumberLayouts.Layout(cv, []));

    // What says whose the number is, among the user's own lines.
    private static readonly string[] AnothersAmongTheUsers =
    [
        $"Chef Chefsson\n{TheirNumber}", $"Chef Chefsson, {TheirNumber}", $"Chef Chefsson {TheirNumber}", $"{TheirNumber} Chef Chefsson", $"{TheirNumber} (Chef Chefsson)",
        $"Chef Chefsson, Platschef\n{TheirNumber}", $"Chef Chefsson\nPlatschef\n{TheirNumber}", $"Platschef: Chef Chefsson\n{TheirNumber}",
        $"Närmaste chef: {TheirNumber}", $"Närmaste chef\n{TheirNumber}", $"Sambo: {TheirNumber}", $"Sambo Anna: {TheirNumber}", $"Sambo\n{TheirNumber}",
        $"Kontakta Chef Chefsson på {TheirNumber}", $"Kontoret {TheirNumber}", $"Kontoret\n{TheirNumber}", $"Anna {TheirNumber}", $"Anna\n{TheirNumber}",
        $"Exempel AB\n{TheirNumber}", $"Växel {TheirNumber}", $"Chef Chefsson\nchef@example.com\n{TheirNumber}", $"chef@example.com\n{TheirNumber}",
        $"{TheirNumber}, Mamma", $"{TheirNumber} | Växel", $"{TheirNumber}; Närmaste chef", $"{TheirNumber}, Chef Chefsson, Platschef",
        $"Kontakta gärna min chef Chef Chefsson.\n{TheirNumber}", $"Referens är Chef Chefsson.\nTelefon: {TheirNumber}",
        $"Kontoret Storgatan 5\n{TheirNumber}", $"Kontoret: Storgatan 5, {TheirNumber}", $"Sambo: Storgatan 5 | {TheirNumber}",
        $"Kontoret: Storgatan 5, 111 22 Göteborg\n{TheirNumber}", $"Kontoret Storgatan 5, 111 22 Göteborg, {TheirNumber}", $"Kontoret: 111 22 Göteborg\n{TheirNumber}",
        $"Kontoret:Storgatan 5\n{TheirNumber}", $"Kontoret\nStorgatan 5, 111 22 Göteborg\n{TheirNumber}",
        $"Min sambo svarar.\n{TheirNumber}",
    ];

    /// <summary>CVs below whose first job another's number stands among the user's own lines, and no number of the user's.</summary>
    internal static IEnumerable<(string Set, PhoneNumberLayouts.Layout Layout)> WithAnotherAmongTheUsersLines() =>
        from their in AnothersAmongTheUsers
        from job in (string[])[Job, Job.Replace("2020 - 2022", "2019-01 - 2021-12", StringComparison.Ordinal)]
        from own in (string[])[$"Testa Testsson\n{Its}", Its, "Testa Testsson", $"{Its}\nSäljare"]
        from between in (string[])["\n", "\n\n"]
        from block in (string[])[own + between + their, their + between + own]
        from cv in (string[])
        [
            $"{Top}\n\n{job}\n\nKontakt\n{block}", $"{Top}\n\n{job}\n\nKontakt\n{block}\n\n{School}", $"{Top}\n\n{job}\n\nPersonuppgifter\n{block}",
            $"{Top}\n\n{job}\n\nReferenser\n{block}", $"{Top}\n\n{job}\n\n{School}\n\n{block}", $"{Top}\n\n{job}\n\n{block}\n\nSpråk\nSvenska, engelska",
        ]
        select ($"among the user's own: {their.ReplaceLineEndings(" / ")}", new PhoneNumberLayouts.Layout(cv, []));

    private static (string Set, Func<string, string> Cv) Named(string set, Func<string, string> cv) => (set, cv);
}
