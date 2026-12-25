using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2420: a header that writes the employer before the role is read with the role as the title, where the
/// vocabulary decides which side is which, and reads as before everywhere else. Every line is invented.
/// </summary>
public class EmployerFirstHeaderTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private (string? Title, string? Organization, string? Period, string? Description) Job(params string[] lines)
    {
        var entry = _sut.Segment(string.Join('\n', lines.Prepend("Arbetslivserfarenhet")))
            .Content.Experience.ShouldHaveSingleItem();
        return (entry.Title, entry.Organization, entry.Period, entry.Description);
    }

    private (string? Degree, string? Institution) Education(params string[] lines)
    {
        var entry = _sut.Segment(string.Join('\n', lines.Prepend("Utbildning")))
            .Content.Education.ShouldHaveSingleItem();
        return (entry.Degree, entry.Institution);
    }

    [Theory]
    [InlineData("Exempel Frisör & Skönhet AB - Receptionist", "Receptionist", "Exempel Frisör & Skönhet AB")]
    [InlineData("Exempel AB — Backend-utvecklare", "Backend-utvecklare", "Exempel AB")]
    [InlineData("Exempel AB, Receptionist", "Receptionist", "Exempel AB")]
    [InlineData("Exempel AB | Montör", "Montör", "Exempel AB")]
    [InlineData("AB Exempelverken – montör", "montör", "AB Exempelverken")]
    [InlineData("Region Skåne — Undersköterska", "Undersköterska", "Region Skåne")]
    [InlineData("Exempels kommun, Handläggare", "Handläggare", "Exempels kommun")]
    [InlineData("Exempel AB, Göteborg - Receptionist", "Receptionist", "Exempel AB, Göteborg")]
    [InlineData("Exempel AB, Receptionist, Göteborg", "Receptionist, Göteborg", "Exempel AB")]
    [InlineData("Exempels kommun - Chef för socialförvaltningens reception", "Chef för socialförvaltningens reception", "Exempels kommun")]
    public void Segment_AnEmployerBeforeItsRoleOnOneLine_GivesTheRoleAsTitle_WhereverThePeriodStands(
        string header, string role, string employer)
    {
        foreach (var job in new[]
                 {
                     Job(header, "2020 – 2023", "Skötte kassan."),
                     Job("2020 – 2023", header, "Skötte kassan."),
                     Job(header + " 2020 – 2023", "Skötte kassan."),
                 })
        {
            job.ShouldBe((role, employer, "2020 – 2023", "Skötte kassan."));
        }
    }

    [Fact]
    public void Segment_AnInstitutionBeforeItsDegree_GivesTheDegree()
    {
        Education("Exempelskolan AB - Ekonomikurs", "2015 – 2016").ShouldBe(("Ekonomikurs", "Exempelskolan AB"));
        Education("Exempelskolan AB", "Ekonomikurs", "2015 – 2016").ShouldBe(("Ekonomikurs", "Exempelskolan AB"));
        Education("Exempelskolan AB, Göteborg", "Ekonomikurs", "2015 – 2016")
            .ShouldBe(("Ekonomikurs", "Exempelskolan AB, Göteborg"));
    }

    // One row per guard: the first field is not an organisation alone, the second is no role, or the
    // separator itself says that the workplace comes second.
    [Theory]
    [InlineData("Montör vid Exempel AB - Avdelning Nord", "Montör vid Exempel AB", "Avdelning Nord")]
    [InlineData("Montör vid Exempel AB - Butik Syd", "Montör vid Exempel AB", "Butik Syd")]
    [InlineData("Lärare i Exempels kommun, årskurs 4–6", "Lärare i Exempels kommun", "årskurs 4–6")]
    [InlineData("MONTÖR VID EXEMPEL AB - BUTIK SYD", "MONTÖR VID EXEMPEL AB", "BUTIK SYD")]
    [InlineData("Consultant for Example Ltd - Payments", "Consultant for Example Ltd", "Payments")]
    [InlineData("Projektledare hos Exempel AB - Team Nord", "Projektledare hos Exempel AB", "Team Nord")]
    [InlineData("Konsult, Exempel AB - Team Väst", "Konsult, Exempel AB", "Team Väst")]
    [InlineData("Exempel AB, Systemutvecklare - Betalningar", "Exempel AB, Systemutvecklare", "Betalningar")]
    [InlineData("Exempel AB, Systemutvecklare - heltid", "Exempel AB, Systemutvecklare", "heltid")]
    [InlineData("Systemutvecklare · Acme AB, Torslanda", "Systemutvecklare · Acme AB", "Torslanda")]
    [InlineData("Exempel Frisör & Skönhet AB · Receptionist - heltid", "Exempel Frisör & Skönhet AB · Receptionist", "heltid")]
    [InlineData("Area Manager SE, Exempel Cars", "Area Manager SE", "Exempel Cars")]
    [InlineData("Handläggare Exempels kommun, Socialförvaltningen", "Handläggare Exempels kommun", "Socialförvaltningen")]
    [InlineData("Handläggare Exempels kommun på Socialkontoret", "Handläggare Exempels kommun", "Socialkontoret")]
    [InlineData("Handläggare Exempels kommun på plan två", "Handläggare Exempels kommun", "plan två")]
    [InlineData("Konsultbolaget Alfa AB — Kund Två AB", "Konsultbolaget Alfa AB", "Kund Två AB")]
    [InlineData("Exempel Konsult AB - Testledare hos Kund AB", "Exempel Konsult AB", "Testledare hos Kund AB")]
    [InlineData("Exempel AB, Göteborg, Receptionist", "Exempel AB", "Göteborg, Receptionist")]
    [InlineData("Exempel AB, Stockholm, Sverige", "Exempel AB", "Stockholm, Sverige")]
    [InlineData("Exempel AB, göteborg", "Exempel AB", "göteborg")]
    [InlineData("AB-montör, Exempel Cars", "AB-montör", "Exempel Cars")]
    [InlineData("Lagerarbetare Bolaget - Exempel Cars", "Lagerarbetare Bolaget", "Exempel Cars")]
    [InlineData("Exempel Cars - Montör", "Exempel Cars", "Montör")]
    [InlineData("Konsult hos Exempel AB", "Konsult", "Exempel AB")]
    [InlineData("Montör, Exempel AB", "Montör", "Exempel AB")]
    public void Segment_AHeaderTheVocabularyDoesNotDecide_ReadsAsBefore(string header, string title, string organization)
    {
        var job = Job(header, "2020 – 2023", "Skötte kassan.");

        job.Title.ShouldBe(title);
        job.Organization.ShouldBe(organization);
        job.Period.ShouldBe("2020 – 2023");
    }

    [Theory]
    [InlineData("Exempel AB", "Exempel AB")]
    [InlineData("Exempel AB, Göteborg", "Exempel AB, Göteborg")]
    [InlineData("Exempels kommun, Socialförvaltningen", "Exempels kommun, Socialförvaltningen")]
    public void Segment_AnEmployerLineAboveARoleLine_GivesBothFields_WhicheverLineHoldsThePeriod(
        string employerLine, string employer)
    {
        foreach (var job in new[]
                 {
                     Job(employerLine, "Montör", "2016 – 2020", "Installerade elcentraler."),
                     Job(employerLine, "Montör 2016 – 2020", "Installerade elcentraler."),
                     Job(employerLine + " 2016 – 2020", "Montör", "Installerade elcentraler."),
                     Job(employerLine + " 2016 – 2020", "Montör", "• Installerade elcentraler"),
                 })
        {
            job.Title.ShouldBe("Montör");
            job.Organization.ShouldBe(employer);
            job.Period.ShouldBe("2016 – 2020");
            job.Description.ShouldNotBeNull().TrimStart('•', ' ').TrimEnd('.').ShouldBe("Installerade elcentraler");
        }
    }

    [Theory]
    [InlineData("Exempel AB", "Göteborg", "2020 – 2023", "Exempel AB", "Göteborg")]
    [InlineData("Exempel AB", "Kund AB", "2020 – 2023", "Exempel AB", "Kund AB")]
    [InlineData("Handläggare Exempels kommun", "Socialförvaltningen", "2019 – 2023", "Handläggare Exempels kommun", "Socialförvaltningen")]
    [InlineData("Montör vid Exempel AB 2020 – 2023", "Installerade elcentraler i nybyggda hus", "Servade maskiner", "Montör vid Exempel AB", "Installerade elcentraler i nybyggda hus")]
    [InlineData("Area Manager SE", "Exempel Cars", "2020 – 2023", "Area Manager SE", "Exempel Cars")]
    [InlineData("Exempel AB, Receptionist", "Göteborg", "2020 – 2023", "Receptionist", "Exempel AB")]
    [InlineData("Exempel AB, Göteborg", "Testare", "Byggde tjänster.", "Exempel AB", "Göteborg")]
    // Nothing sets the second line apart from the description below it.
    [InlineData("Exempel AB, Göteborg 2020 – 2023", "Byggde tjänster", "Testade system", "Exempel AB", "Göteborg")]
    public void Segment_LinesThatAreNoEmployerAboveARole_AreNotReadAsOne(
        string first, string second, string third, string title, string organization)
    {
        var job = Job(first, second, third);

        job.Title.ShouldBe(title);
        job.Organization.ShouldBe(organization);
    }

    [Fact]
    public void Segment_ALoneEmployerBesideItsPeriod_IsUnchanged()
    {
        Job("Exempel AB", "2020 – 2023").ShouldBe(("Exempel AB", null, "2020 – 2023", null));
        Job("Exempel AB, Göteborg", "2020 – 2023").ShouldBe((null, "Exempel AB, Göteborg", "2020 – 2023", null));
    }

    // The entries are cut before their fields are read, so only the fields differ.
    [Fact]
    public void Segment_EmployerFirstJobsWithNoBlankLineBetweenThem_AreCutAsBefore()
    {
        var oneLine = _sut.Segment(string.Join('\n', "Arbetslivserfarenhet",
            "Exempel AB - Montör", "2020 – 2023", "Installerade elcentraler.",
            "Beta AB - Testare", "2016 – 2020", "Testade system.")).Content.Experience;
        var stacked = _sut.Segment(string.Join('\n', "Arbetslivserfarenhet",
            "Exempel AB", "Montör", "2020 – 2023", "Installerade elcentraler.",
            "Beta AB", "Testare", "2016 – 2020", "Testade system.")).Content.Experience;

        foreach (var jobs in new[] { oneLine, stacked })
        {
            jobs.Select(j => (j.Title, j.Organization, j.Period, j.Description)).ShouldBe(
            [
                ("Montör", "Exempel AB", "2020 – 2023", "Installerade elcentraler."),
                ("Testare", "Beta AB", "2016 – 2020", "Testade system."),
            ]);
        }
    }

    // Accepted and known (ADR 0193, amendment 2026-12-25). A role glued to its employer with no separator
    // and no preposition reads as one organisation name, so the text after it becomes the title.
    [Theory]
    [InlineData("Säljare Exempel AB - Butik Syd", "Butik Syd", "Säljare Exempel AB")]
    [InlineData("AB montör, Exempel Cars", "Exempel Cars", "AB montör")]
    // A place SCB does not list is not known to be a place.
    [InlineData("Exempel AB, Torslanda", "Torslanda", "Exempel AB")]
    [InlineData("Beta Ltd, Reading", "Reading", "Beta Ltd")]
    public void Segment_WhatTheVocabularyCannotSee_AcceptedAndKnown(string header, string title, string organization)
    {
        var job = Job(header, "2020 – 2023", "Skötte kassan.");

        job.Title.ShouldBe(title);
        job.Organization.ShouldBe(organization);
    }

    // Accepted and known: a third line that has to be searched for is not read (#1060 β-1).
    [Fact]
    public void Segment_APeriodAboveAnEmployerLineAboveARoleLine_HasNoTitle_AcceptedAndKnown()
    {
        var job = Job("2020 – 2023", "Exempel AB", "Montör");

        job.Title.ShouldBeNull();
        job.Organization.ShouldBe("Exempel AB");
    }
}
