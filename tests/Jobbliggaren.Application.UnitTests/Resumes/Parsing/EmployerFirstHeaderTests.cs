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
    [InlineData("Exempel AB - Chef för ekonomiavdelningen", "Chef för ekonomiavdelningen", "Exempel AB")]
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

    [Theory]
    [InlineData("Exempels universitet - Fristående kurser", "Fristående kurser", "Exempels universitet")]
    [InlineData("Exempeluniversitetet, Civilingenjör", "Civilingenjör", "Exempeluniversitetet")]
    [InlineData("Exempels tekniska högskola - Civilingenjör", "Civilingenjör", "Exempels tekniska högskola")]
    [InlineData("Exempels universitet, Göteborg - Civilingenjör", "Civilingenjör", "Exempels universitet, Göteborg")]
    [InlineData("Högskolan i Exempelstad, Systemvetenskapliga programmet", "Systemvetenskapliga programmet", "Högskolan i Exempelstad")]
    // Undecided, so as before: no school, a level of study, a degree in the first field, or a school's part.
    [InlineData("KTH — Civilingenjör", "KTH", "Civilingenjör")]
    [InlineData("Tekniskt gymnasium, El- och energiprogrammet", "Tekniskt gymnasium", "El- och energiprogrammet")]
    [InlineData("Exempelska gymnasiet - Naturvetenskapsprogrammet", "Exempelska gymnasiet", "Naturvetenskapsprogrammet")]
    [InlineData("Lärarexamen vid Exempels universitet, Matematik", "Lärarexamen vid Exempels universitet", "Matematik")]
    [InlineData("Kandidatexamen Exempels universitet, Ekonomi", "Kandidatexamen Exempels universitet", "Ekonomi")]
    [InlineData("Exempels universitet, Institutionen för datavetenskap", "Exempels universitet", "Institutionen för datavetenskap")]
    [InlineData("Exempels universitet, Handelshögskolan", "Exempels universitet", "Handelshögskolan")]
    [InlineData("Exempels universitet, Göteborg", "Exempels universitet", "Göteborg")]
    [InlineData("Civilingenjör, Exempels universitet", "Civilingenjör", "Exempels universitet")]
    [InlineData("Högskola, Ekonomi", "Högskola", "Ekonomi")]
    public void Segment_ASchoolBeforeItsDegree_GivesTheDegree_OnlyWhereTheVocabularyDecides(
        string header, string degree, string institution)
    {
        Education(header, "2010 – 2015").ShouldBe((degree, institution));
        Education("2010 – 2015", header).ShouldBe((degree, institution));
    }

    [Theory]
    [InlineData("Exempels universitet")]
    [InlineData("Exempels universitet, Göteborg")]
    public void Segment_ASchoolLineAboveADegreeLine_GivesBothFields(string school)
    {
        Education(school, "Civilingenjör", "2010 – 2015").ShouldBe(("Civilingenjör", school));
        Education(school, "Civilingenjör, Göteborg", "2010 – 2015").ShouldBe(("Civilingenjör, Göteborg", school));
        Education(school, "Civilingenjör 2010 – 2015").ShouldBe(("Civilingenjör", school));
        Education(school + " 2010 – 2015", "Civilingenjör").ShouldBe(("Civilingenjör", school));
    }

    // A university is an employer too, and the same words decide it.
    [Fact]
    public void Segment_AUniversityBeforeARole_GivesTheRole() =>
        Job("Exempels universitet - Forskningsassistent", "2020 – 2023", "Samlade in data.")
            .ShouldBe(("Forskningsassistent", "Exempels universitet", "2020 – 2023", "Samlade in data."));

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
    [InlineData("Exempel Vård i Fokus AB - Undersköterska", "Exempel Vård i Fokus AB", "Undersköterska")]
    [InlineData("Exempel SE - Utvecklare", "Exempel SE", "Utvecklare")]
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
    [InlineData("Exempels kommun", "Socialförvaltningen", "Socialsekreterare", "Exempels kommun", "Socialförvaltningen")]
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

    // A bare year on a later line is no period, except on the role line, which is a header line (#428).
    [Fact]
    public void Segment_ABareYearOnEitherLineOfAStackedHeader_IsThePeriod()
    {
        Job("Exempel AB", "Montör 2019", "Installerade elcentraler.")
            .ShouldBe(("Montör", "Exempel AB", "2019", "Installerade elcentraler."));
        Job("Exempel AB 2019", "Montör", "Installerade elcentraler.")
            .ShouldBe(("Montör", "Exempel AB", "2019", "Installerade elcentraler."));
        Job("Exempel AB", "Montör", "Bytte ut 1998-stordatorn.").Period.ShouldBeNull();
    }

    // A range the engine cannot date is never saved as its first year (ADR 0136).
    [Fact]
    public void Segment_AnUnreadableRangeOnTheRoleLine_GivesNoPeriod() =>
        Job("Exempel AB", "Montör 2020/01 – 2024/12", "Installerade elcentraler.")
            .ShouldBe(("Montör", "Exempel AB", null, "Installerade elcentraler."));

    // A sentence or a list item under a dated employer is its description, never its role.
    [Theory]
    [InlineData("Exempel AB 2020 – 2023", "Installerade elcentraler.")]
    [InlineData("Exempel AB 2020 – 2023", "• Installerade elcentraler")]
    public void Segment_AProseLineUnderADatedEmployer_StaysInTheDescription(string employerLine, string prose) =>
        Job(employerLine, prose).ShouldBe(("Exempel AB", null, "2020 – 2023", prose));

    // A list item is no header line of a stacked header, so its two fields read as before.
    [Fact]
    public void Segment_AnEmployerWrittenAsAListItemAboveALine_ReadsAsBefore()
    {
        var job = Job("• Exempel AB", "Montör", "2020 – 2023");

        job.Title.ShouldBe("Exempel AB");
        job.Organization.ShouldBe("Montör");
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
    [InlineData("Doktorand Exempels universitet, Fysik", "Fysik", "Doktorand Exempels universitet")]
    // A place SCB does not list is not known to be a place.
    [InlineData("Exempel AB, Torslanda", "Torslanda", "Exempel AB")]
    [InlineData("Beta Ltd, Reading", "Reading", "Beta Ltd")]
    public void Segment_WhatTheVocabularyCannotSee_AcceptedAndKnown(string header, string title, string organization)
    {
        var job = Job(header, "2020 – 2023", "Skötte kassan.");

        job.Title.ShouldBe(title);
        job.Organization.ShouldBe(organization);
    }

    // Accepted and known: one line under a dated employer line may be the role or the whole description.
    [Fact]
    public void Segment_ASingleUnmarkedLineUnderADatedEmployerLine_IsReadAsTheRole_AcceptedAndKnown()
    {
        var job = Job("Exempel AB, Göteborg 2016 – 2020", "Byggde tjänster");

        job.Title.ShouldBe("Byggde tjänster");
        job.Organization.ShouldBe("Exempel AB, Göteborg");
    }

    // Accepted and known: the line under a lone employer is read as a field, as before, so an unmarked
    // description line there is now the title and no longer the organisation.
    [Fact]
    public void Segment_UnmarkedDescriptionLinesUnderALoneDatedEmployer_GiveTheFirstAsTheTitle_AcceptedAndKnown() =>
        Job("Exempel AB 2020 – 2023", "Byggde tjänster", "Testade system")
            .ShouldBe(("Byggde tjänster", "Exempel AB", "2020 – 2023", "Testade system"));

    // Accepted and known: a third line that has to be searched for is not read (#1060 β-1).
    [Fact]
    public void Segment_APeriodAboveAnEmployerLineAboveARoleLine_HasNoTitle_AcceptedAndKnown()
    {
        var job = Job("2020 – 2023", "Exempel AB", "Montör");

        job.Title.ShouldBeNull();
        job.Organization.ShouldBe("Exempel AB");
    }
}
