namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: contact parts built from every pair and, one below the other, every three of what stands beside a phone
/// number, with each separator below, in whole CVs that also hold a job's dates and a referee's number. Every value is
/// invented.
/// </summary>
internal static class PhoneNumberLayouts
{
    internal const string RefereesNumber = "08-465 004 05";

    /// <summary>Ten digits in a row that also pass as a personnummer.</summary>
    internal const string NumberLikeAPersonnummer = "0101019818";

    internal static readonly string[] Dates =
        ["2021-05 - 2024-08", "01 2020 - 02 2021", "02-03-1985", "1985-01-02", "2020-01 \u2013 2022-06", "03-2021 \u2013 08-2024", "05-21 - 08-24"];

    internal static readonly string[] Addresses =
        ["linkedin.com/in/testa-0701740605", "LinkedIn: testa-0701740605", "testa-0701740605@example.se", "testa-012345678"];

    internal static readonly string[] Personnummer = ["010101-9818", NumberLikeAPersonnummer];

    /// <param name="Text">The CV.</param>
    /// <param name="OwnNumbers">The phone numbers in the contact part, each on one line.</param>
    internal sealed record Layout(string Text, string[] OwnNumbers);

    // What is written, and the phone number in it.
    internal static readonly (string Text, string? Number)[] Items =
    [
        ("070-000 00 00", "070-000 00 00"), ("08-000 00 00", "08-000 00 00"), ("+46 70 000 00 00", "+46 70 000 00 00"),
        ("0046 70 000 00 00", "0046 70 000 00 00"), ("(070) 111 11 11", "070) 111 11 11"), ("Tel: 010-111 11 11", "010-111 11 11"),
        ("www.example.se/070-0000000", "070-0000000"), ("Mobil: " + NumberLikeAPersonnummer, NumberLikeAPersonnummer),
        // From another country.
        ("+358 40 000 0000", "+358 40 000 0000"), ("0045 20 00 00 00", "0045 20 00 00 00"),
        // Broken over two lines: a mobile number between any two groups but the first, and a landline number at each.
        ("070-222\n22 22", "070-222 22 22"), ("070-222 22\n22", "070-222 22 22"), ("+46\n70 222 22 22", "+46 70 222 22 22"),
        ("+46 70\n000 00 00", "+46 70 000 00 00"), ("+46 70 222\n22 22", "+46 70 222 22 22"), ("+46 70 222 22\n22", "+46 70 222 22 22"),
        ("08-\n222 22 22", "08-222 22 22"), ("08-222\n22 22", "08-222 22 22"), ("08-222 22\n22", "08-222 22 22"),
        ("+358 40 000\n0000", "+358 40 000 0000"),
        ("412 58 Göteborg", null), ("Lgh 0903", null), ("1985", null), ("850312", null), ("2019 - 2023", null), (Dates[6], null),
        (Dates[0], null), (Dates[1], null), ("Född: " + Dates[2], null), (Dates[3], null),
        (Addresses[0], null), (Addresses[1], null), (Addresses[2], null), ("LinkedIn\n" + Addresses[3], null), ("Personnummer: " + Personnummer[0], null),
        ("Undersköterska", null), ("Göteborg", null), ("Van vid att arbeta i lag.", null),
    ];

    private static readonly string[] Separators = ["\n", "\n\n", " | ", " ", "\t"];

    private const string Own = "Testa Testsson\ntesta@example.org";
    private const string Job = "Testare, Exempel AB\n2020-01 \u2013 2022-06";
    private const string JobInYears = "Testare, Exempel AB\n2020 - 2022";
    private const string Referee = "Chef Chefsson, " + RefereesNumber;

    internal const string FirstEmployer = "Exempel AB";

    // More than the unsorted text can hold.
    private static readonly string LongCv = string.Join("\n\n", new[] { FirstEmployer, "Exempel Två AB", "Exempel Tre AB", "Exempel Fyra AB" }.Select(
        employer => $"Testare, {employer}\n03-2021 \u2013 08-2024\n" + string.Join('\n', Enumerable.Repeat("Provade och skrev ner vad som hände.", 20))))
        + "\nJag har körkort.";

    internal const string Link = "linkedin.com/in/testa-testsson";

    // Every pair with every separator in every CV, and every three in three of the CVs, by turns. The number of CVs is no
    // multiple of three, so what stands third meets all of them.
    internal static IEnumerable<Layout> All()
    {
        var turn = 0;
        foreach (var one in Items)
        {
            foreach (var other in Items.Where(item => item != one))
            {
                foreach (var part in Separators.Select(separator => one.Text + separator + other.Text))
                {
                    foreach (var cv in Cvs)
                        yield return new Layout(cv(part), Numbers(one, other));
                }

                yield return new Layout($"{Own}\n{one.Text}\n{other.Text}\n\n{LongCv}", Numbers(one, other));

                foreach (var third in Items.Where(item => item != one && item != other))
                {
                    for (var i = 0; i < 3; i++)
                        yield return new Layout(Cvs[turn++ % Cvs.Length]($"{one.Text}\n{other.Text}\n{third.Text}"), Numbers(one, other, third));
                }
            }
        }
    }

    private static readonly string[] SeparatorsBelowATitle = ["\n", " | ", " "];

    // A title that names the user's employer, right below the name.
    private static readonly string[] TitlesWithACompany =
        ["Säljare på Exempel AB", "Säljare hos Exempel AB", "Säljare i Exempel AB", "Säljare, Exempel AB", "Projektledare \u2013 Exempel AB"];

    private static readonly Func<string, string, string>[] CvsWithATitle =
    [
        // The contact lines stand between the title and the address, with and without a known heading below.
        (title, part) => $"Testa Testsson\n{title}\n{part}\ntesta@example.org\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}",
        (title, part) => $"Testa Testsson\n{title}\n{part}\ntesta@example.org\nKarriär\n{JobInYears}\nReferens\n{Referee}",
        (title, part) => $"Testa Testsson\n{title}\ntesta@example.org\n{part}\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}",
        // An address that does not say whose it is, below an employer's number.
        (title, part) => $"Testa Testsson\n{title}\n{RefereesNumber}\n412 58 Göteborg\nhej@example.org\n{part}\n\nErfarenhet\n{Job}",
        // The same line opens a referee's lines, right above the contact lines.
        (title, part) => $"Testa Testsson\nSäljare\nKarriär\n{Job}\nReferenspersoner\n{title}\n{RefereesNumber}\ntesta@example.org\n{part}",
    ];

    // Every pair below each other, on one row and beside each other, with every title in every CV.
    internal static IEnumerable<Layout> BelowATitleWithACompany() =>
        from one in Items
        from other in Items
        where one != other
        from separator in SeparatorsBelowATitle
        from cv in CvsWithATitle
        from title in TitlesWithACompany
        select new Layout(cv(title, one.Text + separator + other.Text), Numbers(one, other));

    // Titles with another person, another role or a word for a contact beside the company. None is the user's own title.
    internal static readonly string[] TitlesWithAnother =
    [
        "Säljare, kontakt Anna Andersson, Exempel AB", "Säljare | Kontakt Anna Andersson Exempel AB",
        "SÄLJARE | KONTAKT ANNA ANDERSSON EXEMPEL AB", "Säljare, Kontaktperson Anna Andersson Exempel AB",
        "Säljare, Tel Anna Andersson Exempel AB", "Säljare \u2013 Konsultchef Exempel Bemanning AB",
        "Säljare, Exempel AB (Anna Andersson)", "Säljare hos Anna Andersson, Exempel AB", "Säljare Anna Andersson på Exempel AB",
        "Säljare nu Anna Andersson på Exempel AB", "Undersköterska, Region Skåne växel", "Säljare, Region Skåne Anna Andersson",
        "Säljare, Region Skåne ring Anna", "Säljare, Region Kalmar län Anna", "Säljare, Exempel ring Anna AB",
    ];

    // The other's number, and then each of the user's, below such a title, with a referee's further down.
    internal static IEnumerable<Layout> BelowATitleWithAnother() =>
        from title in TitlesWithAnother
        from item in Items
        where item.Number is not null
        from job in Jobs
        select new Layout($"Testa Testsson\n{title}\n{RefereesNumber}\n{item.Text}\ntesta@example.org\n\nErfarenhet\n{job}\n\nReferenser\n{Referee}", Numbers(item));

    /// <summary>How many of the layouts give the user's own number, another's, none and anything else.</summary>
    internal static List<string> Counts(IEnumerable<Layout> layouts, Func<string, string?> phoneOf) =>
        [.. layouts.AsParallel().Select(cv => phoneOf(cv.Text) switch
            {
                null => "none",
                RefereesNumber => "another's",
                { } phone when cv.OwnNumbers.Contains(phone) => "the user's own",
                _ => "no number of the CV",
            }).GroupBy(kind => kind).OrderBy(kind => kind.Key, StringComparer.Ordinal).Select(kind => $"{kind.Count()} × {kind.Key}")];

    private static readonly string[] Jobs = [Job, JobInYears];

    // What can stand in front of the address on its line and begins with a digit, or is one of the other items.
    private static readonly string[] ItemsBesideTheAddress =
    [
        "412 58 Göteborg", "412 58 Göteborg, Sverige", "412 58 Göteborg | Körkort B", "0150 Oslo", "1010 Wien", "00-001 Warszawa",
        "3D-grafiker", "2 barn", "38 år", "5 års erfarenhet", "1:a linjens support", "12 B Exempelgatan", "1985", "850312", "0000", "22", "5",
        "Göteborg", "Undersköterska",
    ];

    private static readonly string[] NumbersAboveTheAddress =
    [
        "070-000 00 00", "+46 70 000 00 00", "08-000 000", "08-000 00 00", "031-000 00 00", "+46 8 000 00 00", "+47 000 00 000",
        "0045 20 00 00 00", "+48 000 000 000", "+358 40 000 0000",
    ];

    // Each number right above each item, on the address's line and on a line of its own, with and without digits above it.
    internal static IEnumerable<Layout> AboveWhatStandsBesideTheAddress() =>
        from number in NumbersAboveTheAddress
        from item in ItemsBesideTheAddress
        from separator in (string[])[" | ", "\n"]
        from above in (string[])["", "linkedin.com/in/testa-01234567\n", "Säljare på Exempel AB\n"]
        from job in Jobs
        select new Layout($"Testa Testsson\n{above}{number}\n{item}{separator}testa@example.se\n\nErfarenhet\n{job}\n\nReferenser\n{Referee}", [number]);

    private const string SwitchboardInAJob = $"Exempel AB, växel {RefereesNumber}\n2019 - 2023";

    // The user's own contact lines, below what holds an employer's or a referee's number.
    internal static readonly (string Name, Func<string, string> Cv)[] CvsWithTheContactLinesLast =
    [
        // Under a contact heading of their own, on each side of an address, one made of the user's name and one not. The
        // employer's number runs into a year, below a heading that is known and below one that is not.
        ("known heading, number below its address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{SwitchboardInAJob}\n\nKontakt\ntesta@example.org\n{part}"),
        ("known heading, number below another address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{SwitchboardInAJob}\n\nKontakt\nkattis85@example.org\n{part}"),
        ("known heading, number above its address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{SwitchboardInAJob}\n\nKontakt\n{part}\ntesta@example.org"),
        ("known heading, number above another address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{SwitchboardInAJob}\n\nKontakt\n{part}\nkattis85@example.org"),
        ("unknown heading, number below another address", part => $"Testa Testsson\nSäljare\n\nErfarenheter\n{SwitchboardInAJob}\n\nKontakt\nkattis85@example.org\n{part}"),
        ("unknown heading, number above its address", part => $"Testa Testsson\nSäljare\n\nErfarenheter\n{SwitchboardInAJob}\n\nKontakt\n{part}\ntesta@example.org"),
        ("unknown heading, number above another address", part => $"Testa Testsson\nSäljare\n\nErfarenheter\n{SwitchboardInAJob}\n\nKontakt\n{part}\nkattis85@example.org"),
        // No number but the user's own.
        ("no other number, its address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{JobInYears}\n\nKontakt\ntesta@example.org\n{part}"),
        ("no other number, another address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{JobInYears}\n\nKontakt\nkattis85@example.org\n{part}"),
        ("no other number, name under the heading", part => $"Erfarenhet\n{JobInYears}\n\nKontakt\nTesta Testsson\ntesta@example.org\n{part}"),
        ("no other number, name and another address under the heading", part => $"Erfarenhet\n{JobInYears}\n\nKontakt\nTesta Testsson\nkattis85@example.org\n{part}"),
        // A column beside the others, last in the text and without a heading.
        ("last under references, below its address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}\n\ntesta@example.org\n{part}"),
        ("last under references, above its address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}\n\n{part}\ntesta@example.org"),
        ("last under an education, below its address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{Job}\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\ntesta@example.org\n{part}"),
        ("last under an education, above its address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{Job}\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\n{part}\ntesta@example.org"),
        ("last under an education, blank line, above its address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{Job}\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\n\n{part}\ntesta@example.org"),
        ("last under an education, below another address", part => $"Testa Testsson\nSäljare\n\nErfarenhet\n{Job}\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\nkattis85@example.org\n{part}"),
        ("last under an education, no address", part => $"Testa Testsson\ntesta@example.org\n\nErfarenhet\n{Job}\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\n{part}"),
    ];

    // Every item and every pair, on one line and on two.
    internal static IEnumerable<(string Name, Layout Layout)> WithTheContactLinesLast() =>
        from cv in CvsWithTheContactLinesLast
        from one in Items
        from other in Items.Where(item => item != one).Prepend(default)
        from separator in other.Text is null ? (string[])[""] : [" | ", "\n"]
        select (cv.Name, new Layout(cv.Cv(one.Text + separator + other.Text), Numbers(one, other)));

    // The user has no number that can be read.
    private static readonly string[] NumbersNotRead =
        ["", "070.000.00.00", "070/000 00 00", "Tel: 070.000.00.00", "Mobil: 070/0000000", "+46.70.000.00.00", "Mobil: " + NumberLikeAPersonnummer,
         $"Mobil: {NumberLikeAPersonnummer}\n1985", $"Mobil: {NumberLikeAPersonnummer}\n1985-01-02", "Personnummer: 010101-9818", "412 58 Göteborg"];

    private static readonly Func<string, string>[] CvsWithAnothersNumber =
    [
        others => $"Erfarenhet\n{Job}\n\nReferenser\n{others}",
        others => $"Erfarenhet\n{JobInYears}\n\nReferenser\n{others}",
        others => $"Erfarenhet\n{Job}\nReferens: {others}\n\nUtbildning\nExempelgymnasiet",
        others => $"Utbildning\nExempelgymnasiet\n{others}\n\nErfarenhet\n{JobInYears}",
        others => $"Erfarenhet\n{JobInYears}\n\nReferenser: {others}",
        others => $"Erfarenhet\n{JobInYears}\n\nReferenser\n{others}\n\nSpråk\nSvenska",
        // Under a heading that is not known, and under a contact heading of a referee's.
        others => $"Erfarenheter\n{JobInYears}\n\nReferens\n{others}",
        others => $"Erfarenhet\n{JobInYears}\n\nReferenspersoner\n{others}",
        others => $"Erfarenhet\n{JobInYears}\n\nÖvrigt\n{others}",
        others => $"Erfarenhet\n{JobInYears}\n\nReferenser\nChef Chefsson\nKontakt: {others}",
    ];

    private static readonly string[] Others =
    [
        Referee, $"Chef Chefsson\n{RefereesNumber}", $"Chef Chefsson\nchef@example.com\n{RefereesNumber}", $"Chef Chefsson\n{RefereesNumber}\nchef@example.com",
        $"Chef Chefsson, {RefereesNumber}, 010-111 11 11",
    ];

    internal static IEnumerable<Layout> WithNoNumberOfTheUsers() =>
        from number in NumbersNotRead
        from cv in CvsWithAnothersNumber
        from others in Others
        from address in (string[])["testa@example.org", "kattis85@example.org", ""]
        select new Layout($"Testa Testsson\nSäljare\n{address}\n{number}\n\n{cv(others)}", []);

    // Another's number above the first known heading over jobs, educations and references.
    internal static readonly string[] AnothersNumberAtTheTop =
    [
        // Something says whose it is.
        $"Referenspersoner\nChef Chefsson\n{RefereesNumber}", $"Referenser: Chef Chefsson, {RefereesNumber}", $"\u2022 Referenser\nChef Chefsson\n{RefereesNumber}",
        $"Kontaktperson\nChef Chefsson\n{RefereesNumber}", $"Närmast anhörig: Anna Testsson, {RefereesNumber}", $"Nuvarande arbetsgivare: Exempel AB, växel {RefereesNumber}",
        $"Profil\nSäljare på Exempel AB, växel {RefereesNumber}", $"Profil\nRing Anna på {RefereesNumber}", $"Övrigt\nChef Chefsson, {RefereesNumber}",
        $"Övrigt\nChef Chefsson\n{RefereesNumber}", $"Chef Chefsson, {RefereesNumber}", $"\u2022 Erfarenhet\nTestare, Exempel AB\n{RefereesNumber}\n2020 - 2022",
        $"E R F A R E N H E T\nTestare, Exempel AB {RefereesNumber}\n2020 - 2022", $"Karriär\nTestare, Exempel AB {RefereesNumber}\n2020 - 2022",
        $"Karriär\nExempel AB\n{RefereesNumber}\n2020 - 2022",
        $"Chef Chefsson\n{RefereesNumber}", $"Exempel AB\n{RefereesNumber}", $"Karriär\nTestare\n{RefereesNumber}\nProvade och skrev ner vad som hände.\n2020 - 2022",
        // Nothing does.
        $"{RefereesNumber}", $"Exempel\n{RefereesNumber}", $"Chefen {RefereesNumber}", $"Profil\nExempel Två\n\n{RefereesNumber}",
    ];

    internal static IEnumerable<(string Name, Layout Layout)> WithAnothersNumberAtTheTop() =>
        from others in AnothersNumberAtTheTop
        from number in NumbersNotRead
        from address in (string[])["testa@example.org", "kattis85@example.org", ""]
        from job in Jobs
        select (others, new Layout($"Testa Testsson\nSäljare\n{address}\n{number}\n\n{others}\n\nErfarenhet\n{job}", []));

    // The user's own number, near words that could name another.
    internal static readonly Func<string, string>[] CvsWithOtherWordsAtTheTop =
    [
        part => $"Testa Testsson\nSoftware Engineer\n{part}\nkattis85@example.org", part => $"Testa Testsson\nSoftware Engineer | {part}\nkattis85@example.org",
        part => $"Testa Testsson\nSäljare på Exempel AB\n{part}\nkattis85@example.org", part => $"Testa Testsson\nGöteborg {part}\nkattis85@example.org",
        part => $"Testa Testsson\n\nProfil\nVan vid att arbeta i lag.\n\nKontakt\n{part}\nkattis85@example.org",
        part => $"Testa Testsson\n\nProfil\nVan vid att arbeta i lag.\n\n{part}\nkattis85@example.org",
        part => $"Testa Testsson\n\nOm mig\nJag har goda referenser från alla mina jobb som säljare.\n\n{part}\nkattis85@example.org",
        part => $"Testa Testsson\nRing mig på {part}\nkattis85@example.org", part => $"Testa Testsson\nTel Privat: {part}\nkattis85@example.org",
        part => $"Testa Testsson\nKONTAKT OM MIG\n{part}\nkattis85@example.org", part => $"Testa Testsson, {part}\nkattis85@example.org",
        part => $"T-testa TESTSSON 2\n{part}\nkattis85@example.org",
        part => $"Testa Testsson\n\nSoftware Engineer\n{part}\nkattis85@example.org", part => $"Testa Testsson\nSoftware Engineer, Exempel AB\n{part}\nkattis85@example.org",
        part => $"Testa Testsson\nProjektledare, IT, Exempel AB\n{part}\nkattis85@example.org", part => $"Testa Testsson\nSäljare, Exempel AB, Göteborg\n{part}\nkattis85@example.org",
    ];

    internal static IEnumerable<(string Name, Layout Layout)> WithOtherWordsAtTheTop() =>
        from cv in CvsWithOtherWordsAtTheTop
        from item in Items
        where item.Number is not null
        from job in Jobs
        select (cv("..."), new Layout($"{cv(item.Text)}\n\nErfarenhet\n{job}\n\nReferenser\n{Referee}", Numbers(item)));

    private static readonly Func<string, string>[] Cvs =
    [
        part => $"{Own}\n{part}\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}",
        part => $"{Own}\n{part}\n\nErfarenhet\n{JobInYears}\n\nReferenser\n{Referee}",
        // An address that does not say whose it is, beside a link and below a title.
        part => $"Testa Testsson\nUndersköterska\nhej@example.org | {Link}\n{part}\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}",
        // Under a contact heading: first, last, and last with a referee's number that runs into the next line above it.
        part => $"Testa Testsson\n\nKontakt\ntesta@example.org\n{part}\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}",
        part => $"Testa Testsson\n\nErfarenhet\n{JobInYears}\n\nReferenser\n{Referee}\n\nKontakt\ntesta@example.org\n{part}",
        part => $"Testa Testsson\n\nErfarenhet\n{Job}\n\nReferenser\nChef Chefsson\n{RefereesNumber}\n412 58 Göteborg\n\nKontakt\ntesta@example.org\n{part}",
        // The same with a heading that is not known.
        part => $"Testa Testsson\nSäljare\nErfarenheter\nExempel AB, växel {RefereesNumber}\n2019 - 2023\nUtbildning\nExempelgymnasiet\nKontakt\ntesta@example.org\n{part}",
        // The contact lines come last, right below a referee's number, and nothing above them is a known heading.
        part => $"Testa Testsson\nSäljare\nKarriär\n{Job}\nReferenspersoner\nChef Chefsson\nEnhetschef\n{RefereesNumber}\nKontakt\ntesta@example.org\n{part}",
        // Jobs and referees under unknown headings, above the first known one.
        part => $"{Own}\n{part}\n\nErfarenheter\n{Job}\n\nReferens\n{Referee}\n\nUtbildning\nExempelgymnasiet",
        // A contact heading inside a job, and under a referee.
        part => $"{Own}\n{part}\n\nErfarenhet\n{Job}\n\nKontakt: {Referee}",
        part => $"{Own}\n{part}\n\nErfarenhet\n{Job}\n\nReferenser\nChef Chefsson, Exempel AB\nKontaktuppgifter:\n{RefereesNumber}",
        // No known heading, with empty lines and, as in the text of a PDF, without them.
        part => $"{Own}\n{part}\n\n{Job}\n\n{Referee}",
        part => $"{Own}\n{part}\nKarriär\n{Job}\nReferens\n{Referee}",
    ];

    internal static string[] Numbers(params (string Text, string? Number)[] items) =>
        [.. items.Select(item => item.Number).OfType<string>()];
}
