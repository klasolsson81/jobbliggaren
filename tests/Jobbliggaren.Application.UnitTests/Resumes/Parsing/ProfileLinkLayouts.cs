namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2356: contact parts built from every pair and three of what a contact part holds, in every order and
/// with each separator below, in five places: on one row, on two, with a row of prose above, under a contact
/// heading, and in a CV without a heading. Every value is invented.
/// </summary>
internal static class ProfileLinkLayouts
{
    internal static readonly string[] Links =
    [
        "linkedin.com/in/testa-testsson", "LinkedIn: testa-testsson", "https://github.com/testa/", "www.example.se",
        "Portfolio: example.org", "linkedin.com/in/testa-0701740605",
    ];

    internal static readonly string[] Others =
    [
        "Testa Testsson", "Undersköterska", "Jag trivs i team och tar ansvar.", "testa@example.se", "070-000 00 00",
        "412 58 Göteborg", "Åkersberga", "1990", "E-post:", "Exempelgatan 1",
    ];

    private static readonly string[] Separators =
        [" | ", "|", " · ", " • ", ", ", "; ", " - ", " – ", " — ", "/", " / ", " ", "\t", "\n", "\n\n"];

    private const string Job = "Undersköterska, Exempel AB\n2021 - 2024";

    internal static IEnumerable<string> All()
    {
        foreach (var items in Rows())
        {
            foreach (var separator in Separators)
            {
                var row = string.Join(separator, items);
                yield return $"{row}\n\nErfarenhet\n{Job}";
                yield return $"Jag har tio års erfarenhet av vård.\n{row}\n\nErfarenhet\n{Job}";
                yield return $"Testa Testsson\n\nKontakt\n{row}\n\nErfarenhet\n{Job}";
                yield return $"{row}\n\n{Job}";

                // The last item on a row of its own, above the row with the CV's own address.
                yield return $"{string.Join(separator, items[..^1])}\n{items[^1]} | testa@example.se\n\nErfarenhet\n{Job}";
            }
        }
    }

    private static IEnumerable<string[]> Rows()
    {
        string[] all = [.. Links, .. Others];
        string[] full = ["Testa Testsson", "070-000 00 00", "testa@example.se", "Åkersberga"];
        foreach (var link in Links)
        {
            // A full contact row, with the link in each place.
            for (var place = 0; place <= full.Length; place++)
                yield return [.. full[..place], link, .. full[place..]];

            foreach (var other in all.Where(item => item != link))
            {
                yield return [link, other];
                yield return [other, link];

                foreach (var third in all.Where(item => item != link && item != other))
                {
                    yield return [link, other, third];
                    yield return [other, link, third];
                    yield return [other, third, link];
                }
            }
        }
    }
}
