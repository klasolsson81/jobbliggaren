using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// The names of an entry whose header holds its period in brackets or first (#2465): "Testledare, Exempel AB (2020 - 2023)"
/// was saved with the title "Testledare, Exempel AB (2020" and the employer "2023)". Every CV here is invented.
/// </summary>
public class EntryHeaderPeriodTests
{
    private readonly HeadingDrivenResumeSegmenter _segmenter = CvParsingLexiconFixture.Segmenter();

    public static TheoryData<string, string> HeadersAndPeriods()
    {
        string[] headers =
        [
            "Testledare, Exempel AB (#)", "Testledare - Exempel AB (#)", "Testledare | Exempel AB (#)", "Testledare hos Exempel AB (#)",
            "Testledare (#), Exempel AB", "Testledare (#) - Exempel AB", "Testledare, Exempel AB (#):", "Testledare, Exempel AB (#).",
            "Testledare, Exempel AB (#) :", "Testledare, Exempel AB (#) .", "Testledare, Exempel AB (#)\u2003:", "Testledare, Exempel AB (#) -",
            "• Testledare, Exempel AB (#)", "(#) Testledare, Exempel AB", "(#): Testledare, Exempel AB",
            "Testledare, Exempel AB\n(#)", "Testledare\nExempel AB\n(#)", "(#)\nTestledare, Exempel AB", "Testledare (#)\nExempel AB",
            "Exempel AB (#)\nTestledare",
        ];
        string[] first =
        [
            "# Testledare, Exempel AB", "#: Testledare, Exempel AB", "#, Testledare, Exempel AB", "# - Testledare, Exempel AB",
            "# – Testledare, Exempel AB", "# | Testledare, Exempel AB", "#\tTestledare, Exempel AB", "• # Testledare, Exempel AB",
            "# Testledare\nExempel AB",
        ];
        string[] ranges = ["2020 - 2023", "2020-2023", "2020 – 2023", "2020 - nu", "jan 2020 - dec 2023", "01/2020 - 12/2023", "2020-01 - 2023-12"];
        var data = new TheoryData<string, string>();
        foreach (var range in ranges)
        {
            foreach (var header in headers.Concat(first))
                data.Add(header.Replace("#", range, StringComparison.Ordinal), range);
        }

        // A year on a line of its own below the header is no period (#428).
        foreach (var header in headers.Where(header => !header.Contains("\n(#)", StringComparison.Ordinal)))
            data.Add(header.Replace("#", "2023", StringComparison.Ordinal), "2023");

        return data;
    }

    [Theory]
    [MemberData(nameof(HeadersAndPeriods))]
    public void Segment_AHeaderWithItsPeriodInBracketsOrFirst_HasItsRoleAndItsEmployer(string header, string period)
    {
        foreach (var text in new[] { "", "\n• Testade betalflöden\n• Byggde testmiljö", "\nJag testade betalflöden, varje dag." })
        {
            Jobs(header + text).ShouldBe(
                [("Testledare", "Exempel AB", period, text.Length > 0 ? text[1..] : null)], header + text);
        }
    }

    [Theory]
    [InlineData("Testledare, Exempel AB (publ) (2020 - 2023)", "Testledare", "Exempel AB (publ)")]
    [InlineData("Testledare (vikariat), Exempel AB (2020 - 2023)", "Testledare (vikariat)", "Exempel AB")]
    [InlineData("Testledare, Exempel AB, Göteborg (2020 - 2023)", "Testledare", "Exempel AB, Göteborg")]
    [InlineData("Testledare, Exempel AB (2020 - 2023), Göteborg", "Testledare", "Exempel AB, Göteborg")]
    [InlineData("Testledare, Studio 2005 (2020 - 2023)", "Testledare", "Studio 2005")]
    [InlineData("Testledare, Mars (2020 - 2023)", "Testledare", "Mars")]
    [InlineData("2020 - 2023 Testledare, Mars", "Testledare", "Mars")]
    public void Segment_WhatStandsBesideThePeriod_IsKeptInTheName(string header, string role, string employer) =>
        Jobs(header).ShouldBe([(role, employer, "2020 - 2023", null)]);

    // The degree and the school are read by the same rule.
    [Theory]
    [InlineData("Civilekonom, Exempelskolan (2020 - 2023)")]
    [InlineData("2020 - 2023: Civilekonom, Exempelskolan")]
    [InlineData("Civilekonom\nExempelskolan\n(2020 - 2023)")]
    public void Segment_AnEducationWithItsPeriodInBracketsOrFirst_HasItsDegreeAndItsSchool(string header)
    {
        var education = Read("Utbildning", header).Education.ShouldHaveSingleItem();

        (education.Degree, education.Institution, education.Period, education.Description)
            .ShouldBe(("Civilekonom", "Exempelskolan", "2020 - 2023", null));
        education.RawText.ShouldBe(header);
    }

    // A role with no employer is held back for the user. The period is never the employer.
    [Theory]
    [InlineData("Frilansfotograf (2020 - 2023)")]
    [InlineData("2020 - 2023 Frilansfotograf")]
    [InlineData("Frilansfotograf\n(2020 - 2023)")]
    public void Segment_ARoleAloneWithItsPeriod_HasNoEmployer(string header) =>
        Jobs(header).ShouldBe([("Frilansfotograf", null, "2020 - 2023", null)]);

    // The line below a role alone was its text while the period split the header, and stays its text.
    [Theory]
    [InlineData("Frilansfotograf (2020 - 2023)", "Testade betalflöden\nByggde testmiljö")]
    [InlineData("2020 - 2023: Frilansfotograf", "Testade betalflöden\nByggde testmiljö")]
    [InlineData("Frilansfotograf (jan 2020 – dec 2023)", "Testade betalflöden")]
    [InlineData("Frilansfotograf (2020 - 2023)", "Provhuset")]
    public void Segment_TheLineBelowARoleAloneWithItsPeriod_IsItsText(string header, string text)
    {
        var job = Jobs($"{header}\n{text}").ShouldHaveSingleItem();

        (job.Title, job.Organization, job.Description).ShouldBe(("Frilansfotograf", null, text));
    }

    // A vocabulary knows the employer or the school on the line below.
    [Theory]
    [InlineData("Arbetslivserfarenhet", "Testledare", "Exempel AB")]
    [InlineData("Arbetslivserfarenhet", "Testledare", "Provhuset, Göteborg")]
    [InlineData("Arbetslivserfarenhet", "Forskare", "Exempeluniversitetet")]
    [InlineData("Utbildning", "Civilekonom", "Exempeluniversitetet")]
    public void Segment_AKnownEmployerOrSchoolBelowTheHeader_IsRead(string heading, string first, string second)
    {
        var content = Read(heading, $"{first} (2020 - 2023)\n{second}\nSkrev en uppsats om handel.");
        var names = content.Experience.Select(job => (job.Title, job.Organization, job.Description))
            .Concat(content.Education.Select(education => (education.Degree, education.Institution, education.Description)));

        names.ShouldBe([(first, second, "Skrev en uppsats om handel.")]);
    }

    // An unknown employer that the header itself names is read, whether or not the line below repeats it.
    [Theory]
    [InlineData("(2020 - 2023)\nTestledare, Provhuset")]
    [InlineData("Testledare, Provhuset (2020 - 2023)\nProvhuset")]
    public void Segment_AnUnknownEmployerInTheHeader_IsRead(string entry) =>
        Jobs(entry).ShouldBe([("Testledare", "Provhuset", "2020 - 2023", null)]);

    // The limit in ADR 0193: a second date on a header line is in no field, as without the brackets around the first.
    [Theory]
    [InlineData("Exempel AB (2020 - 2023)")]
    [InlineData("Exempel AB 2020 - 2023")]
    public void Segment_ASecondDateOnTheRolesOwnLine_IsOnlyInTheVerbatimBlock(string employer)
    {
        var job = Read("Arbetslivserfarenhet", $"{employer}\nTestare 2017 - 2019 (vikariat)").Experience.ShouldHaveSingleItem();

        (job.Title, job.Organization, job.Period, job.Description).ShouldBe(("Testare", "Exempel AB", "2020 - 2023", null));
        job.RawText.ShouldContain("2017 - 2019 (vikariat)");
    }

    // The roles below an employer's own block are that employer's, so a dot in them is not read as role and employer (#2574).
    [Theory]
    [InlineData("Exempel Cars (2015-2023)")]
    [InlineData("Exempel Cars (2015 - 2023)")]
    [InlineData("2015-2023 Exempel Cars")]
    public void Segment_ADottedRoleBelowAnUnknownEmployersOwnBlock_IsReadWithoutTheDot(string employer) =>
        Jobs($"{employer}\nHandel med bilar\n\nMontör · Exempel AB\n2018 – 2023")[1]
            .ShouldBe(("Montör · Exempel AB", null, "2018 – 2023", null));

    // Every line of the entry is in a field, also when nothing in the header is a name.
    [Fact]
    public void Segment_APeriodInBracketsAboveARoleAndAnUnknownEmployer_KeepsBothLines()
    {
        var job = Jobs("(2020 - 2023)\nTestledare\nProvhuset").ShouldHaveSingleItem();

        (job.Title, job.Organization, job.Description).ShouldBe((null, "Testledare", "Provhuset"));
    }

    // Only the entry's own period is moved, and only from its header.
    [Theory]
    [InlineData("Testledare, Exempel AB\n2020 - 2023\nUppdrag Alfa (2021 - 2022)", "Uppdrag Alfa (2021 - 2022)")]
    [InlineData("Testledare, Exempel AB 2018 - 2023\nUppdrag Alfa\n(2021 - 2022)", "Uppdrag Alfa\n(2021 - 2022)")]
    [InlineData("Testledare, Exempel AB (2018 - 2023)\nUppdrag Alfa\n(2021 - 2022)", "Uppdrag Alfa\n(2021 - 2022)")]
    [InlineData("Testledare, Exempel AB\nUppdrag Alfa (2021 - 2022)", "Uppdrag Alfa (2021 - 2022)")]
    public void Segment_AnotherPeriodInTheText_StaysInTheText(string entry, string text)
    {
        var job = Jobs(entry).ShouldHaveSingleItem();

        (job.Title, job.Organization, job.Description).ShouldBe(("Testledare", "Exempel AB", text));
    }

    // Read as before: the brackets or the year can be part of a name, or the period is one the import does not date.
    [Theory]
    [InlineData("Konsult, Studio (2005 - 2010) Design", "Konsult, Studio (2005", "2010) Design")]
    [InlineData("Projektledare, Expo (2005)\n2020 - 2023", "Projektledare", "Expo (2005)")]
    [InlineData("2000 Provare AB, Testledare\n2020 - 2023", "Testledare", "2000 Provare AB")]
    [InlineData("2023 Testledare, Exempel AB", "2023 Testledare", "Exempel AB")]
    [InlineData("2020-2023 heltid, Exempel AB", "2020-2023 heltid", "Exempel AB")]
    [InlineData("Testledare, Exempel AB (2020/01 - 2023/06)", "Testledare, Exempel AB (2020/01", "2023/06)")]
    public void Segment_ANumberThatCanBePartOfAName_IsLeftWhereItStands(string header, string role, string employer)
    {
        var job = Jobs(header).ShouldHaveSingleItem();

        (job.Title, job.Organization).ShouldBe((role, employer));
    }

    // The user's own section is kept word for word.
    [Fact]
    public void Segment_ASectionOfTheUsersOwn_KeepsTheLineAsWritten()
    {
        var section = Read("Ideella uppdrag", "Testledare, Exempel AB (2020 - 2023)\nTestade betalflöden").Sections.ShouldHaveSingleItem();

        section.Entries.ShouldHaveSingleItem().Title.ShouldBe("Testledare, Exempel AB (2020 - 2023)");
    }

    private (string? Title, string? Organization, string? Period, string? Description)[] Jobs(string body) =>
        [.. Read("Arbetslivserfarenhet", body).Experience.Select(job => (job.Title, job.Organization, job.Period, job.Description))];

    private ParsedResumeContent Read(string heading, string body) =>
        _segmenter.Segment($"Testa Testsson\n\n{heading}\n{body}").Content;
}
