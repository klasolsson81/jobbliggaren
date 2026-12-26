using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2574: a middle dot between a known role and a known employer is read as the dash, and only where the
/// entry cannot be built without it. Every line is invented. In the rows a slash stands between two lines
/// and a double slash for a blank line; an entry is written "title | organisation | period | description",
/// with a dash for a field that has no value.
/// </summary>
public class DottedHeaderTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private static string Text(string heading, string body) =>
        heading + "\n" + body.Replace(" // ", "\n\n", StringComparison.Ordinal).Replace(" / ", "\n", StringComparison.Ordinal);

    private ParsedResumeContent Read(string text) => _sut.Segment(text).Content;

    private static string Show(string? title, string? organization, string? period, string? description) =>
        string.Join(" | ", new[] { title, organization, period, description }
            .Select(field => field?.Replace("\n", " / ", StringComparison.Ordinal) ?? "-"));

    private string Jobs(string body) => string.Join(" ## ", Read(Text("Arbetslivserfarenhet", body)).Experience
        .Select(j => Show(j.Title, j.Organization, j.Period, j.Description)));

    private string Educations(string body) => string.Join(" ## ", Read(Text("Utbildning", body)).Education
        .Select(e => Show(e.Degree, e.Institution, e.Period, e.Description)));

    [Theory]
    // The issue's own line.
    [InlineData("Exempel Frisör & Skönhet AB · Receptionist", "Receptionist", "Exempel Frisör & Skönhet AB")]
    [InlineData("Receptionist · Exempel Frisör & Skönhet AB", "Receptionist", "Exempel Frisör & Skönhet AB")]
    [InlineData("montör · Exempel AB", "montör", "Exempel AB")]
    [InlineData("Montör · Exempel Inc.", "Montör", "Exempel Inc.")]
    [InlineData("Handläggare · Exempels kommun", "Handläggare", "Exempels kommun")]
    [InlineData("Forskningsassistent · Exempeluniversitetet", "Forskningsassistent", "Exempeluniversitetet")]
    public void Segment_ADotBetweenAnOccupationAndAnEmployer_IsRead_WhereverThePeriodStands(
        string header, string role, string employer)
    {
        foreach (var body in new[] { $"{header} / 2020 – 2023", $"2020 – 2023 / {header}", $"{header} 2020 – 2023" })
            Jobs($"{body} / Skötte kassan.").ShouldBe($"{role} | {employer} | 2020 – 2023 | Skötte kassan.");
    }

    [Theory]
    [InlineData("Kandidatexamen · Exempeluniversitetet", "Kandidatexamen", "Exempeluniversitetet")]
    [InlineData("Exempels universitet · Kandidatexamen i historia", "Kandidatexamen i historia", "Exempels universitet")]
    [InlineData("Civilingenjör · Exempels tekniska högskola", "Civilingenjör", "Exempels tekniska högskola")]
    public void Segment_ADotBetweenADegreeAndASchool_IsRead(string header, string degree, string school)
    {
        foreach (var body in new[] { $"{header} / 2015 – 2018", $"2015 – 2018 / {header}", $"{header} 2015 – 2018" })
            Educations(body).ShouldBe($"{degree} | {school} | 2015 – 2018 | -");
    }

    // The dot is written as the dash and the section read as before, so the two spellings are one reading.
    [Theory]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Receptionist · Beta AB / 2016 – 2020 / Testade system.")]
    [InlineData("Montör · Exempel AB 2020 – 2023 / Skötte driften. / Receptionist · Beta AB 2016 – 2020 / Testade system.")]
    [InlineData("2020 – 2023 / Montör · Exempel AB / Skötte driften. / 2016 – 2020 / Receptionist · Beta AB / Testade system.")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Elektriker - Beta AB / 2016 – 2020 / Testade system.")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 // Skötte driften. // Receptionist · Beta AB / 2016 – 2020")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften / Receptionist · Beta AB / 2016 – 2020 / Bokade möten")]
    public void Segment_DottedJobs_ReadAsTheirTwinWithADash(string body)
    {
        Jobs(body).ShouldBe(Jobs(body.Replace(" · ", " - ", StringComparison.Ordinal)));
        Jobs(body).ShouldContain("Montör | Exempel AB | 2020 – 2023");
        Jobs(body).ShouldNotContain("·");
    }

    // What the saved CV carries as text is what the user wrote, never the dash it was read with.
    [Fact]
    public void Segment_ADottedJob_KeepsItsLinesAsWritten()
    {
        var job = Read(Text("Arbetslivserfarenhet", "Montör · Exempel AB / 2020 – 2023 / Drift · Underhåll")).Experience.ShouldHaveSingleItem();

        job.Title.ShouldBe("Montör");
        job.Organization.ShouldBe("Exempel AB");
        job.RawText.ShouldBe("Montör · Exempel AB\n2020 – 2023\nDrift · Underhåll");
        job.Description.ShouldBe("Drift · Underhåll");
    }

    // An entry that can be built without the dot is never read again (the independent read of PR 2591).
    [Theory]
    // The period ends the dotted line and the employer stands below it.
    [InlineData("Montör · Heltid 2020 – 2023 / Exempel AB / Skötte driften.", "Montör · Heltid | Exempel AB | 2020 – 2023 | Skötte driften.")]
    [InlineData("Montör · sommaren 2019 / Exempel AB / Skötte driften.", "Montör · sommaren | Exempel AB | 2019 | Skötte driften.")]
    // The line holds its own separator beside the dot.
    [InlineData("Systemutvecklare · Team Lead, Exempel AB / 2020 – 2023", "Systemutvecklare · Team Lead | Exempel AB | 2020 – 2023 | -")]
    [InlineData("Montör · Elektriker | Exempel AB / 2020 – 2023", "Montör · Elektriker | Exempel AB | 2020 – 2023 | -")]
    [InlineData("Montör · Vikariat hos Nordprov / 2020 – 2023", "Montör · Vikariat | Nordprov | 2020 – 2023 | -")]
    [InlineData("Montör · Heltid på Exempel AB 2020 – 2023", "Montör · Heltid | Exempel AB | 2020 – 2023 | -")]
    [InlineData("Lärare, Exempelskolan · Exempels Stad / 2020 – 2023", "Lärare | Exempelskolan · Exempels Stad | 2020 – 2023 | -")]
    // A detail line stands between the header and its period.
    [InlineData("Testledare, Exempel AB / Kund: Nordprov / Heltid · Distans / 2020 – 2023 / Ledde testarbetet.",
        "Testledare | Exempel AB | 2020 – 2023 | Kund: Nordprov / Heltid · Distans / Ledde testarbetet.")]
    [InlineData("Montör, Exempel AB / Ansvarig för driften. / Excel · SAP / 2020 – 2023",
        "Montör | Exempel AB | 2020 – 2023 | Ansvarig för driften. / Excel · SAP")]
    // A two-line header whose lower line is dotted.
    [InlineData("Montör / Exempel AB · Heltid / 2020 – 2023", "Montör | Exempel AB · Heltid | 2020 – 2023 | -")]
    [InlineData("Exempel AB / Montör · Heltid / 2020 – 2023", "Montör · Heltid | Exempel AB | 2020 – 2023 | -")]
    // Assignments under a job are its text, also where both sides of the dot are known.
    [InlineData("Konsult, Exempel Konsult AB 2018 – 2023 / Arbetade hos flera kunder. / Testledare · Nordprov AB 2021 – 2023",
        "Konsult | Exempel Konsult AB | 2018 – 2023 | Arbetade hos flera kunder. / Testledare · Nordprov AB 2021 – 2023")]
    public void Segment_AJobThatReadsWithoutTheDot_IsLeftAsItIs(string body, string expected) => Jobs(body).ShouldBe(expected);

    [Theory]
    [InlineData("Kandidatexamen · Ekonomi 2015 – 2018 / Exempeluniversitetet", "Kandidatexamen · Ekonomi | Exempeluniversitetet | 2015 – 2018 | -")]
    [InlineData("Systemvetenskap · 180 hp 2015 – 2018 / Exempeluniversitetet", "Systemvetenskap · 180 hp | Exempeluniversitetet | 2015 – 2018 | -")]
    [InlineData("Kandidatexamen · juni 2018 / Exempeluniversitetet", "Kandidatexamen · juni | Exempeluniversitetet | 2018 | -")]
    [InlineData("Civilingenjör · Datateknik, Exempeluniversitetet / 2015 – 2020", "Civilingenjör · Datateknik | Exempeluniversitetet | 2015 – 2020 | -")]
    public void Segment_AnEducationThatReadsWithoutTheDot_IsLeftAsItIs(string body, string expected) =>
        Educations(body).ShouldBe(expected);

    // Without evidence for both sides the line reads as before: the entry lacks a field, so the automatic
    // save holds the CV back or keeps the entry word for word.
    [Theory]
    [InlineData("C# · SQL")]
    [InlineData("Excel · SAP")]
    [InlineData("Heltid · Distans")]
    [InlineData("Göteborg · Malmö")]
    [InlineData("Montör · Heltid")]
    [InlineData("Montör · Göteborg")]
    [InlineData("Montör · Nordprov")]
    [InlineData("Nordprov · Montör")]
    [InlineData("Exempel AB · Heltid")]
    [InlineData("Exempel AB · Oslo")]
    [InlineData("Exempel AB · Göteborg (distans)")]
    [InlineData("Exempel AB · Nordprov AB")]
    [InlineData("Provprogram · Exempel IT AB")]
    // One dot, and no separator inside a side.
    [InlineData("Montör · Exempel AB · Göteborg")]
    [InlineData("Kund: Exempel AB · Montör")]
    public void Segment_ADotWithoutEvidenceForBothSides_IsNotRead(string line)
    {
        foreach (var body in new[] { $"{line} / 2020 – 2023 / Skötte driften.", $"{line} 2020 – 2023 / Skötte driften." })
            Jobs(body).ShouldBe($"{line} | - | 2020 – 2023 | Skötte driften.");

        Jobs($"2020 – 2023 / {line} / Skötte driften.").ShouldBe($"- | {line} | 2020 – 2023 | Skötte driften.");
    }

    [Theory]
    [InlineData("Heta arbeten · HLR 2021", "Heta arbeten · HLR | - | 2021 | -")]
    [InlineData("Kandidatexamen · Ekonomi / 2015 – 2018 / Exempeluniversitetet", "Kandidatexamen · Ekonomi | - | 2015 – 2018 | Exempeluniversitetet")]
    [InlineData("Ekonomi · Exempeluniversitetet / 2015 – 2018", "Ekonomi · Exempeluniversitetet | - | 2015 – 2018 | -")]
    [InlineData("Kandidatexamen · Exempelgymnasiet / 2015 – 2018", "Kandidatexamen · Exempelgymnasiet | - | 2015 – 2018 | -")]
    // What a stripped year leaves behind is no part of the degree, and neither is a scope in credits.
    [InlineData("Exempeluniversitetet · Kandidatexamen juni 2018", "Exempeluniversitetet · Kandidatexamen juni | - | 2018 | -")]
    [InlineData("Exempeluniversitetet · Kandidatexamen sommaren 2018", "Exempeluniversitetet · Kandidatexamen sommaren | - | 2018 | -")]
    [InlineData("Exempeluniversitetet · Kandidatexamen 180 hp / 2015 – 2018", "Exempeluniversitetet · Kandidatexamen 180 hp | - | 2015 – 2018 | -")]
    [InlineData("Exempeluniversitetet · Kandidatexamen Göteborg / 2015 – 2018", "Exempeluniversitetet · Kandidatexamen Göteborg | - | 2015 – 2018 | -")]
    [InlineData("Kandidatexamen Upplands Väsby · Exempeluniversitetet / 2015 – 2018", "Kandidatexamen Upplands Väsby · Exempeluniversitetet | - | 2015 – 2018 | -")]
    [InlineData("Kandidatexamen (Göteborg) · Exempeluniversitetet / 2015 – 2018", "Kandidatexamen (Göteborg) · Exempeluniversitetet | - | 2015 – 2018 | -")]
    [InlineData("Kandidatexamen (heltid) · Exempeluniversitetet / 2015 – 2018", "Kandidatexamen (heltid) · Exempeluniversitetet | - | 2015 – 2018 | -")]
    // The year on the line below would be in no field, so the line is not read.
    [InlineData("Kandidatexamen · Exempeluniversitetet / 2018", "Kandidatexamen · Exempeluniversitetet | - | - | -")]
    public void Segment_AnEducationWithoutEvidenceForBothSides_IsNotRead(string body, string expected) =>
        Educations(body).ShouldBe(expected);

    // A degree is evidence in an education and nowhere else.
    [Fact]
    public void Segment_ADegreeUnderAJobHeading_IsNoRole() =>
        Jobs("Ledarutbildning · Exempel AB / 2020 – 2023").ShouldBe("Ledarutbildning · Exempel AB | - | 2020 – 2023 | -");

    // The other jobs of the CV are read as they are, whatever a list beside a period says.
    [Theory]
    [InlineData("Montör - Exempel AB / 2020 – 2023 / Skötte driften. // C# · SQL Server 2019 // Elektriker - Beta AB / 2016 – 2020",
        "Montör | Exempel AB | 2020 – 2023 | Skötte driften. ## C# · SQL Server | - | 2019 | - ## Elektriker | Beta AB | 2016 – 2020 | -")]
    [InlineData("Montör - Exempel AB // 2020 – 2023 / Heltid · Distans / Skötte driften.",
        "Montör | Exempel AB | - | - ## - | Heltid · Distans | 2020 – 2023 | Skötte driften.")]
    [InlineData("2020 – 2023 / Montör / Exempel AB / Skötte driften. // C# · SQL / 2016 – 2020 / Testare / Beta AB",
        "- | Montör | 2020 – 2023 | Exempel AB / Skötte driften. ## C# · SQL | - | 2016 – 2020 | Testare / Beta AB")]
    [InlineData("2020 – 2023 / Heltid · Distans / Montör - Exempel Cars / Skötte driften.",
        "- | Heltid · Distans | 2020 – 2023 | Montör - Exempel Cars / Skötte driften.")]
    public void Segment_AListOrADetailLineBesideAPeriod_IsNoJob(string body, string expected) => Jobs(body).ShouldBe(expected);

    // Each blank-line run stands on its own: a job with an employer no vocabulary knows stops no other.
    [Fact]
    public void Segment_ADottedJobBesideOneThatIsNotKnown_IsRead() =>
        Jobs("Montör · Nordprov / 2020 – 2023 // Receptionist · Exempel AB / 2016 – 2020 // Testledare, Beta AB / 2014 – 2016").ShouldBe(
            "Montör · Nordprov | - | 2020 – 2023 | - ## Receptionist | Exempel AB | 2016 – 2020 | - ## Testledare | Beta AB | 2014 – 2016 | -");

    // Without a blank line the second job would be taken in by the first, and its period lost.
    [Fact]
    public void Segment_ADottedJobThatWouldTakeInTheNext_IsNotRead() =>
        Jobs("Montör · Exempel AB / 2020 – 2023 / Skötte driften / Receptionist · Nordprov / 2016 – 2020 / Bokade möten").ShouldBe(
            "Montör · Exempel AB | - | 2020 – 2023 | Skötte driften / Receptionist · Nordprov / Bokade möten");

    // A bare year at the end of a header is no period of its own, but a second header in the entry is seen.
    [Fact]
    public void Segment_ADottedJobThatWouldTakeInAnotherDottedHeader_IsNotRead() =>
        Jobs("Montör · Exempel AB 2020 / Skötte driften. / Receptionist · Beta AB 2017 / Bokade möten.").ShouldBe(
            "Montör · Exempel AB | - | 2020 | Skötte driften. / Receptionist · Beta AB 2017 / Bokade möten.");

    [Fact]
    public void Segment_ADottedEducationThatWouldSetTheNextAside_IsNotRead()
    {
        const string body = "Kandidatexamen · Exempeluniversitetet / 2017 – 2020 / Skrev en uppsats. / Civilingenjör · Nordprov / 2012 – 2017";

        Educations(body).ShouldStartWith("Kandidatexamen · Exempeluniversitetet | - | 2017 – 2020");
    }

    // A refused run is refused whole, whatever its lines would give one at a time, and stops no other run.
    [Fact]
    public void Segment_ARefusedRun_KeepsItsReading_AndTheOthersAreRead() =>
        Jobs("Montör · Exempel AB / 2020 – 2023 / Skötte driften / Receptionist · Nordprov / 2016 – 2020 // Handläggare · Beta AB / 2014 – 2016").ShouldBe(
            "Montör · Exempel AB | - | 2020 – 2023 | Skötte driften / Receptionist · Nordprov ## Handläggare | Beta AB | 2014 – 2016 | -");

    [Fact]
    public void Segment_ParagraphsBetweenJobs_StayWithTheJobTheyStoodUnder() =>
        Jobs("Testledare, Exempel AB / 2020 – 2023 // Ledde testarbetet. // Montör · Beta AB / 2016 – 2020 // Skötte driften.").ShouldBe(
            "Testledare | Exempel AB | 2020 – 2023 | Ledde testarbetet. ## Montör | Beta AB | 2016 – 2020 | Skötte driften.");

    // A long section is read at most three times, and each run is judged once.
    [Fact]
    public void Segment_ALongSectionOfDottedJobs_IsReadInFull() =>
        Read(Text("Arbetslivserfarenhet", string.Join(" // ", Enumerable.Repeat("Montör · Exempel AB / 2020 – 2023", 40))))
            .Experience.ShouldAllBe(j => j.Title == "Montör" && j.Organization == "Exempel AB");

    // Accepted: the line above gives the entry its two fields without the dot, wrong ones, so it stands.
    [Fact]
    public void Segment_ALineAboveADottedJob_IsStillReadAsItsRole_AcceptedAndKnown() =>
        Jobs("Jag trivs med teknik. / Montör · Exempel AB / 2020 – 2023").ShouldBe(
            "Jag trivs med teknik. | Montör · Exempel AB | 2020 – 2023 | -");

    [Fact]
    public void Segment_ADottedAssignment_LeavesItsHeadingAlone()
    {
        var content = Read(
            "Arbetslivserfarenhet\nMontör - Exempel AB\n2020 – 2023\nInstallerade elcentraler.\nFörtroendeuppdrag:\n"
            + "Jag är aktiv i föreningslivet.\nMontör · Nordprov AB\n2015 – 2018\nUtbildning\nGymnasieexamen, Exempelskolan\n2012 – 2015");

        content.Experience.ShouldHaveSingleItem().Description.ShouldBe("Installerade elcentraler.");
        content.Sections.ShouldHaveSingleItem().Heading.ShouldStartWith("Förtroendeuppdrag");
    }

    // Half a surrogate pair, as an icon font in a PDF can give. Built here, because an attribute cannot hold it.
    [Fact]
    public void Segment_HalfASurrogatePairBesideADot_DoesNotThrow()
    {
        foreach (var half in new[] { '\uD83D', '\uDE00' })
        {
            Should.NotThrow(() => Jobs($"{half} Montör · Exempel AB / 2020 – 2023"));
            Should.NotThrow(() => Educations($"Exempeluniversitetet · Kandidatexamen {half} / 2020 – 2023"));
            Should.NotThrow(() => Jobs($"Exempel AB · Montör{half} / 2020 – 2023"));
        }
    }

    // A comma whose second field is a no-break space, or a dot with nothing beside it, is no reason to throw.
    [Theory]
    [InlineData("Montör - Exempel AB / 2020 – 2023 / Truckkort, \u00a02019")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Truckkort, \u00a02019")]
    [InlineData("\u00a0 · Exempel AB / 2020 – 2023")]
    [InlineData("Montör · \u00a0 / 2020 – 2023")]
    [InlineData("Montör · 2020 – 2023")]
    [InlineData(" · / 2020 – 2023")]
    [InlineData("• · Exempel AB / 2020 – 2023")]
    [InlineData("2020 – 2023 / · / · ")]
    public void Segment_AnEmptyField_DoesNotThrow(string body)
    {
        Should.NotThrow(() => Jobs(body));
        Should.NotThrow(() => Educations(body));
    }
}
