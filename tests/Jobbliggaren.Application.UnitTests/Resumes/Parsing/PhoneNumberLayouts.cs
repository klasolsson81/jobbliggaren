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
        ["linkedin.com/in/testa-0701740605", "LinkedIn: testa-0701740605", "testa-0701740605@example.se"];

    internal static readonly string[] Personnummer = ["010101-9818", NumberLikeAPersonnummer];

    /// <param name="Text">The CV.</param>
    /// <param name="OwnNumbers">The phone numbers in the contact part, each on one line.</param>
    internal sealed record Layout(string Text, string[] OwnNumbers);

    // What is written, and the phone number in it.
    private static readonly (string Text, string? Number)[] Items =
    [
        ("070-000 00 00", "070-000 00 00"), ("08-000 00 00", "08-000 00 00"), ("+46 70 000 00 00", "+46 70 000 00 00"),
        ("0046 70 000 00 00", "0046 70 000 00 00"), ("(070) 111 11 11", "070) 111 11 11"), ("Tel: 010-111 11 11", "010-111 11 11"),
        ("www.example.se/070-0000000", "070-0000000"), ("Mobil: " + NumberLikeAPersonnummer, NumberLikeAPersonnummer),
        // Broken over two lines.
        ("070-222 22\n22", "070-222 22 22"), ("+46 70 222\n22 22", "+46 70 222 22 22"),
        ("412 58 Göteborg", null), ("Lgh 0903", null), ("1985", null), ("850312", null), ("2019 - 2023", null), (Dates[6], null),
        (Dates[0], null), (Dates[1], null), ("Född: " + Dates[2], null), (Dates[3], null),
        (Addresses[0], null), (Addresses[1], null), (Addresses[2], null), ("Personnummer: " + Personnummer[0], null),
        ("Undersköterska", null), ("Göteborg", null), ("Van vid att arbeta i lag.", null),
    ];

    private static readonly string[] Separators = ["\n", "\n\n", " | ", " ", "\t"];

    private const string Own = "Testa Testsson\ntesta@example.org";
    private const string Job = "Testare, Exempel AB\n2020-01 \u2013 2022-06";
    private const string JobInYears = "Testare, Exempel AB\n2020 - 2022";
    private const string Referee = "Chef Chefsson, " + RefereesNumber;

    // More than the unsorted text can hold.
    private static readonly string LongCv = string.Join("\n\n", Enumerable.Repeat(
        "Testare, Exempel AB\n03-2021 \u2013 08-2024\n" + string.Join('\n', Enumerable.Repeat("Provade och skrev ner vad som hände.", 20)), 4))
        + "\nJag har körkort.";

    internal static IEnumerable<Layout> All()
    {
        foreach (var one in Items)
        {
            foreach (var other in Items.Where(item => item != one))
            {
                foreach (var separator in Separators)
                {
                    foreach (var layout in Cvs(separator, one, other))
                        yield return layout;
                }

                yield return new Layout(
                    $"{Own}\n{one.Text}\n{other.Text}\n\n{LongCv}", Numbers([one, other]));

                foreach (var third in Items.Where(item => item != one && item != other))
                {
                    foreach (var layout in Cvs("\n", one, other, third))
                        yield return layout;
                }
            }
        }
    }

    private static IEnumerable<Layout> Cvs(string separator, params (string Text, string? Number)[] items)
    {
        var part = string.Join(separator, items.Select(item => item.Text));
        var numbers = Numbers(items);
        yield return new Layout($"{Own}\n{part}\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}", numbers);
        yield return new Layout($"{Own}\n{part}\n\nErfarenhet\n{JobInYears}\n\nReferenser\n{Referee}", numbers);
        yield return new Layout(
            $"Testa Testsson\n\nKontakt\ntesta@example.org\n{part}\n\nErfarenhet\n{Job}\n\nReferenser\n{Referee}", numbers);
        yield return new Layout(
            $"Testa Testsson\n\nErfarenhet\n{Job}\n\nReferenser\nChef Chefsson\n{RefereesNumber}\n412 58 Göteborg\n\nKontakt\ntesta@example.org\n{part}",
            numbers);
        yield return new Layout(
            $"Testa Testsson\n\nErfarenhet\n{JobInYears}\n\nReferenser\n{Referee}\n\nKontakt\ntesta@example.org\n{part}",
            numbers);
        yield return new Layout($"{Own}\n{part}\n\n{Job}\n\n{Referee}", numbers);
    }

    private static string[] Numbers((string Text, string? Number)[] items) => [.. items.Select(item => item.Number).OfType<string>()];
}
