using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2574: a middle dot between the role and the employer splits a header line that stands beside its
/// period, and glues the items of a list everywhere else. Every line is invented.
/// </summary>
public class DottedHeaderTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private IReadOnlyList<(string? Title, string? Organization, string? Period, string? Description)> Jobs(params string[] lines) =>
        [.. _sut.Segment(string.Join('\n', lines.Prepend("Arbetslivserfarenhet"))).Content.Experience
            .Select(j => (j.Title, j.Organization, j.Period, j.Description))];

    [Theory]
    // The issue's own line.
    [InlineData("Exempel Frisör & Skönhet AB · Receptionist", "Receptionist", "Exempel Frisör & Skönhet AB")]
    [InlineData("Receptionist · Exempel Frisör & Skönhet AB", "Receptionist", "Exempel Frisör & Skönhet AB")]
    [InlineData("Systemutvecklare · Acme AB, Torslanda", "Systemutvecklare", "Acme AB, Torslanda")]
    [InlineData("Systemutvecklare · Acme AB, Göteborg", "Systemutvecklare", "Acme AB, Göteborg")]
    [InlineData("Handläggare · Exempels kommun, Socialförvaltningen", "Handläggare", "Exempels kommun, Socialförvaltningen")]
    [InlineData("Test Analyst, QA · Acme AB", "Test Analyst, QA", "Acme AB")]
    [InlineData("montör · Exempel AB", "montör", "Exempel AB")]
    // No vocabulary knows the employer, and nothing says that a side is something else.
    [InlineData("Montör · Exempel Cars", "Montör", "Exempel Cars")]
    public void Segment_AMiddleDotBesideThePeriod_SplitsRoleAndEmployer_WhereverThePeriodStands(
        string header, string role, string employer)
    {
        foreach (var jobs in new[]
                 {
                     Jobs(header, "2020 – 2023", "Skötte kassan."),
                     Jobs("2020 – 2023", header, "Skötte kassan."),
                     Jobs(header + " 2020 – 2023", "Skötte kassan."),
                 })
        {
            jobs.ShouldBe([(role, employer, "2020 – 2023", "Skötte kassan.")]);
        }
    }

    [Fact]
    public void Segment_AMiddleDotBetweenDegreeAndSchool_GivesBothFields_InEitherOrder()
    {
        foreach (var header in new[] { "Exempeluniversitetet · Ekonomie kandidat", "Ekonomie kandidat · Exempeluniversitetet" })
        {
            var education = _sut.Segment($"Utbildning\n{header}\n2015 – 2018").Content.Education.ShouldHaveSingleItem();
            education.Degree.ShouldBe("Ekonomie kandidat");
            education.Institution.ShouldBe("Exempeluniversitetet");
        }
    }

    // The boundary half: with no blank line between them, the entries are cut on the dotted lines.
    [Fact]
    public void Segment_DottedJobsWithNoBlankLineBetweenThem_AreCutLikeDashedOnes()
    {
        string[] Lines(string separator) =>
        [
            $"Montör{separator}Exempel AB", "2020 – 2023", "Installerade elcentraler.",
            $"Testare{separator}Beta AB", "2016 – 2020", "Testade system.",
        ];

        Jobs(Lines(" · ")).ShouldBe(
        [
            ("Montör", "Exempel AB", "2020 – 2023", "Installerade elcentraler."),
            ("Testare", "Beta AB", "2016 – 2020", "Testade system."),
        ]);
        Jobs(Lines(" · ")).ShouldBe(Jobs(Lines(" - ")));
    }

    // One row per guard. Every one of these CVs is read right today, so the dot changes nothing in it.
    [Theory]
    [InlineData("Montör, Exempel AB · Heltid", "Montör", "Exempel AB · Heltid")]
    [InlineData("Montör, Exempel Cars · Heltid", "Montör", "Exempel Cars · Heltid")]
    [InlineData("Montör på Exempel AB · Heltid", "Montör", "Exempel AB · Heltid")]
    [InlineData("Montör hos Exempel Cars · Heltid", "Montör", "Exempel Cars · Heltid")]
    [InlineData("Montör på Exempel Cars · Butik AB", "Montör", "Exempel Cars · Butik AB")]
    [InlineData("Montör | Exempel AB · Heltid", "Montör", "Exempel AB · Heltid")]
    [InlineData("Montör @ Exempel AB · Göteborg", "Montör", "Exempel AB · Göteborg")]
    [InlineData("Montör - Exempel AB · Heltid", "Montör", "Exempel AB · Heltid")]
    [InlineData("Montör, Exempel AB · Göteborg", "Montör", "Exempel AB · Göteborg")]
    public void Segment_AHeaderSplitByAnotherSeparatorBeforeTheDot_ReadsAsBefore(string header, string title, string organization)
    {
        Jobs(header, "2020 – 2023", "Skötte kassan.").ShouldBe([(title, organization, "2020 – 2023", "Skötte kassan.")]);
        Jobs(header + " 2020 – 2023", "Skötte kassan.").ShouldBe([(title, organization, "2020 – 2023", "Skötte kassan.")]);
    }

    // A dotted line below a line that can be its role is the lower line of a two-line header.
    [Theory]
    [InlineData("Exempel AB · Heltid", "Beta AB · Heltid")]
    [InlineData("Exempel AB · Kundservice", "Beta AB · Kundservice")]
    [InlineData("Exempel AB · Göteborg", "Beta AB · Malmö")]
    [InlineData("Exempel Cars · Heltid", "Beta Cars · Heltid")]
    [InlineData("Butik Nord · Exempel AB", "Butik Syd · Beta AB")]
    [InlineData("Butik Nord · Exempel AB, Göteborg", "Butik Syd · Beta AB, Malmö")]
    public void Segment_ADottedLineUnderARoleLine_StaysTheEmployerLine(string first, string second) =>
        Jobs(
            "Montör", first, "2020 – 2023", "Installerade elcentraler.",
            "Testare", second, "2016 – 2020", "Testade system.").ShouldBe(
        [
            ("Montör", first, "2020 – 2023", "Installerade elcentraler."),
            ("Testare", second, "2016 – 2020", "Testade system."),
        ]);

    // The unmarked text of one job stands above the next header, which is still read as one.
    [Fact]
    public void Segment_ADottedJobUnderAnUnmarkedLine_StartsAJobOfItsOwn() =>
        Jobs(
            "Montör · Exempel AB", "2020 – 2023", "Installerade elcentraler",
            "Testare · Beta AB", "2016 – 2020", "Testade system").ShouldBe(
        [
            ("Montör", "Exempel AB", "2020 – 2023", "Installerade elcentraler"),
            ("Testare", "Beta AB", "2016 – 2020", "Testade system"),
        ]);

    // The same glyph glues a list. No such line is split into a role and an employer.
    [Theory]
    [InlineData("Excel · SAP")]
    [InlineData("C# · SQL · Azure")]
    [InlineData("excel · sap")]
    [InlineData("Visma AB · Fortnox AB")]
    public void Segment_ADottedListUnderAJob_IsNoHeader(string list)
    {
        foreach (var blank in new[] { false, true })
        {
            string[] lines =
            [
                "Montör - Exempel AB", "2020 – 2023", "Installerade elcentraler.", .. blank ? (string[])[""] : [], list,
                "", "Testare - Beta AB", "2016 – 2020", "Testade system.",
            ];

            var jobs = Jobs(lines);

            jobs.Where(j => j.Organization is not null).Select(j => (j.Title, j.Organization))
                .ShouldBe([("Montör", "Exempel AB"), ("Testare", "Beta AB")]);
            if (!blank)
                jobs[0].Description.ShouldNotBeNull().ShouldContain(list);
        }
    }

    // A line under the period that can be the header itself keeps the dotted line above it a list.
    [Theory]
    [InlineData("Oracle · Exempel IT AB", "Lagerarbetare, Prov Logistik · Heltid")]
    [InlineData("Oracle · Exempel IT AB", "Lagerarbetare, Prov Logistik")]
    [InlineData("Excel · SAP", "Lagerarbetare - Prov Logistik")]
    public void Segment_ADottedListAboveAPeriodAndItsHeader_IsNoHeader(string list, string header) =>
        Jobs(list, "2020 – 2023", header, "Packade varor.").ShouldAllBe(j => j.Title == null || j.Title == list);

    // The entry's own text under the period is no header, also when it holds a comma or a preposition.
    [Theory]
    [InlineData("Skötte kassan, lager och inköp.")]
    [InlineData("Skötte kassan, lager och inköp")]
    [InlineData("Skrev rapporter på två språk")]
    public void Segment_ATextWithACommaOrAPrepositionUnderThePeriod_IsTheJobsText(string text) =>
        Jobs("Montör · Exempel Cars", "2020 – 2023", text).ShouldBe([("Montör", "Exempel Cars", "2020 – 2023", text)]);

    // The period stands first and a dotted detail line stands above the header.
    [Theory]
    [InlineData("Montör - Exempel AB")]
    [InlineData("Montör, Exempel AB")]
    [InlineData("Montör · Exempel AB")]
    public void Segment_ADottedLineBetweenThePeriodAndItsHeader_IsNoHeader(string header) =>
        Jobs("2020 – 2023", "Heltid · Distans", header, "Skötte kassan.")
            .ShouldAllBe(j => j.Title == null || j.Title == "Heltid · Distans");

    // An organisation form may end in a full stop, so a line the vocabularies decide is read.
    [Fact]
    public void Segment_AnEmployerWhoseFormEndsInAFullStop_IsRead() =>
        Jobs("Montör · Exempel Inc.", "2020 – 2023", "Skötte kassan.")
            .ShouldBe([("Montör", "Exempel Inc.", "2020 – 2023", "Skötte kassan.")]);

    // A label, a sentence, a place, a date, more than one dot, or no period beside the line: the dot is no header separator.
    [Theory]
    [InlineData("Göteborg · Malmö", "2020 – 2023")]
    [InlineData("Montör · Göteborg", "2020 – 2023")]
    [InlineData("excel · sap", "2020 – 2023")]
    [InlineData("Verktyg: Excel · SAP", "2020 – 2023")]
    [InlineData("Arbetade i Excel · SAP varje dag.", "2020 – 2023")]
    [InlineData("Montör · Exempel AB · Göteborg", "2020 – 2023")]
    [InlineData("Montör · Exempel AB", "Skötte kassan.")]
    public void Segment_ADottedLineWithoutTheEvidence_IsNotSplit(string line, string below) =>
        Jobs(line, below).ShouldAllBe(j => j.Title == null || j.Title == line);

    // Accepted and known (ADR 0193, amendment 2026-12-26): each reads the same way with " - ".
    [Theory]
    [InlineData("Montör · Heltid", "Montör", "Heltid")]
    [InlineData("Exempel Cars · Montör", "Exempel Cars", "Montör")]
    [InlineData("Säljare - butik · Exempel AB", "Säljare", "butik · Exempel AB")]
    public void Segment_WhatTheDotCannotTell_AcceptedAndKnown(string header, string title, string organization)
    {
        var job = Jobs(header, "2020 – 2023", "Skötte kassan.").ShouldHaveSingleItem();

        job.Title.ShouldBe(title);
        job.Organization.ShouldBe(organization);
    }
}
