using System.Text.Json;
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

    private readonly HeadingDrivenResumeSegmenter _withoutDots =
        new(CvParsingLexiconFixture.Load(), CvPlaceLexiconLoader.Load()) { ReadsDottedHeaders = false };

    // The whole CV is read as it is without the dot: every field, every line and every section.
    private void ShouldReadWithoutTheDot(string text) =>
        JsonSerializer.Serialize(Read(text)).ShouldBe(JsonSerializer.Serialize(_withoutDots.Segment(text).Content));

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
        var job = Read(Text("Arbetslivserfarenhet", "Montör · Exempel AB / 2020 – 2023 / Drift och underhåll")).Experience.ShouldHaveSingleItem();

        job.Title.ShouldBe("Montör");
        job.Organization.ShouldBe("Exempel AB");
        job.RawText.ShouldBe("Montör · Exempel AB\n2020 – 2023\nDrift och underhåll");
        job.Description.ShouldBe("Drift och underhåll");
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
    // Assignments in the job's own block are its text, also where both sides of the dot are known.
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

    [Fact]
    public void Segment_ALongSectionOfDottedJobs_IsReadInFull() =>
        Read(Text("Arbetslivserfarenhet", string.Join(" // ", Enumerable.Repeat("Montör · Exempel AB / 2020 – 2023", 40))))
            .Experience.Count(j => j.Title == "Montör" && j.Organization == "Exempel AB").ShouldBe(40);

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

    // A block is read only when every line of it with a date or a dot is a header or its date, and the names,
    // the date and every word reach a field (the second read of PR 2591). The number is the finding's.
    [Theory]
    // R1: a list of jobs where one employer is known.
    [InlineData("• Montör · Exempel AB 2020 – 2023 / • Receptionist · Nordprov 2016 – 2020 / • Lagerarbetare · Provgruppen 2012 – 2016")]
    [InlineData("• Montör · Exempel AB 2020 / • Receptionist · Nordprov 2017")]
    // R2: the next job is dated with a month or a year.
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Receptionist · Beta AB / juni 2018 / Bokade möten.")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Receptionist · Nordprov 2019 / Lagerarbetare · Provgruppen 2018")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Receptionist, Nordprov / ht-18")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Receptionist, Nordprov 06/18")]
    // R3 and E5: a range in the description.
    [InlineData("Projektledare · Exempel AB 2018 / Ledde arbetet med budgeten för 2019 – 2021 och följde upp den.")]
    [InlineData("Projektledare · Exempel AB / 2018 / Ledde arbetet med budgeten för 2019 – 2021 och följde upp den.")]
    [InlineData("Montör, Nordprov AB / 2010 – 2015 // Projektledare · Exempel AB 2019 / Tog fram planen för 2020 – 2023 med ledningen.")]
    [InlineData("Projektledare · Exempel AB 2019 / • Ledde ombyggnaden 2020 – 2021")]
    // R6 and X4: a word behind the period.
    [InlineData("Testledare, Beta AB / 2021 – 2023 // Montör · Exempel AB / 2018 – 2020 (vikariat) / Skötte driften.")]
    [InlineData("Testledare, Beta AB / 2021 – 2023 // Montör · Exempel AB 2018 – 2020 (vikariat) / Skötte driften.")]
    // S1: a job above the dotted one in the same block.
    [InlineData("Testledare, Beta AB / 2021 – 2023 // Receptionist · Nordprov 2019 / Skötte kassan. / Montör · Exempel AB 2016 – 2018 / Skötte driften.")]
    [InlineData("Testledare, Beta AB / 2021 – 2023 // Skötte kassan. / Montör · Exempel AB 2016 – 2018 / Skötte driften.")]
    // E1: the rest of a date behind the employer.
    [InlineData("Vårdbiträde, Exempel Omsorg AB / 2020 – 2023 // Undersköterska · Region Skåne sommaren 2019")]
    [InlineData("Undersköterska · Region Skåne aug 2019 –")]
    [InlineData("Undersköterska · Region Skåne juni–augusti 2019")]
    [InlineData("Undersköterska · Region Skåne 15 aug 2019 – nu")]
    // E3: a detail line with a comma and a range of its own.
    [InlineData("Montör · Exempel AB 2018 – 2023 / Skötte driften av två linjer. / Arbetsledare under ombyggnaden, Göteborg 2020 – 2021 / Testledare · Nordprov AB 2015 – 2018 / Ledde testarbetet.")]
    // E4: roles under an employer's own block, and an employer below the period.
    [InlineData("Exempel AB, Göteborg / 2015 – 2023 // Distriktschef · Region Dalarna / 2019 – 2023 // Säljare · Region Dalarna / 2015 – 2019 // Montör, Nordprov AB / 2010 – 2015")]
    [InlineData("Säljare · Region Dalarna / 2020 – 2023 / Exempel AB")]
    // X2 and X3: an open end.
    [InlineData("Montör · Exempel AB 2020 – / Skötte driften. / Testledare · Nordprov 2016 – 2019 / Ledde testarbetet.")]
    [InlineData("Montör · Exempel AB 2020 – / Skötte driften. // Testledare, Nordprov AB / 2016 – 2020")]
    [InlineData("Montör · Exempel AB / 2020 – / Skötte driften.")]
    // T2: the date does not stand beside the header, and a dot leads the line.
    [InlineData("Montör · Exempel AB / Skötte driften. / 2020 – 2023")]
    [InlineData("· Montör · Exempel AB / 2020 – 2023")]
    // The date stands at two places, or once below and once at the end.
    [InlineData("Montör · Exempel AB 2020 – 2023 / 2016 – 2020 / Skötte driften.")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Testledare · Beta AB 2016 – 2020")]
    // A paragraph below the job, which may be a job dated in a way that is not read.
    [InlineData("• Montör · Exempel AB 2016 – 2020 / Skötte driften. // • Receptionist · Exempels kommun ht-15 / Bokade möten.")]
    // A dotted line in the description.
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Excel · SAP")]
    public void Segment_ABlockThatIsNotUnderstoodInFull_IsReadWithoutTheDot(string body) =>
        ShouldReadWithoutTheDot(Text("Arbetslivserfarenhet", body));

    [Theory]
    // R5 and E6: an occupation beside a company is no degree.
    [InlineData("Gymnasieexamen · Exempelgymnasiet 2012 – 2015 / Vård och omsorg. // Undersköterska · Exempel Vård AB 2019 / Praktik på äldreboende.")]
    [InlineData("Systemutvecklare, Exempelskolan / 2019 – 2021 // Webbutvecklare · Exempel AB / 2020 – 2021")]
    // S2, E1 and E2: the rest of a date or a note, on either side.
    [InlineData("Kandidatexamen · Exempeluniversitetet juni 2018")]
    [InlineData("Kandidatexamen · Exempeluniversitetet 06/2018")]
    [InlineData("Kandidatexamen · Exempeluniversitetet VT 2018")]
    [InlineData("Kandidatexamen · Exempeluniversitetet 180 hp 2015 – 2018")]
    [InlineData("Kandidatexamen · Exempeluniversitetet (Heltid) / 2015 – 2018")]
    [InlineData("Exempeluniversitetet · Kandidatexamen VT 2018")]
    [InlineData("Exempeluniversitetet · Kandidatexamen HT 2015 – 2018")]
    [InlineData("Exempeluniversitetet · Kandidatexamen maj/juni 2018")]
    [InlineData("Exempeluniversitetet · Kandidatexamen hösttermin 2018")]
    [InlineData("Exempeluniversitetet · Kandidatexamen klar 2018")]
    [InlineData("Exempeluniversitetet · Examen i höst 2018")]
    // T1: a second known education that the first one would set aside.
    [InlineData("Kandidatexamen · Exempeluniversitetet 2020 / Skrev en uppsats. / Civilingenjör · Exempels universitet 2017")]
    // T2: a school's own company is an organisation and no degree.
    [InlineData("Exempel Utbildning AB · Exempeluniversitetet / 2015 – 2018")]
    public void Segment_AnEducationBlockThatIsNotUnderstoodInFull_IsReadWithoutTheDot(string body) =>
        ShouldReadWithoutTheDot(Text("Utbildning", body));

    // The studies name themselves, so a company beside them can be who gave them.
    [Fact]
    public void Segment_ACourseAtACompany_IsRead() =>
        Educations("Svetsarutbildning · Exempel Certifiering AB 2019").ShouldBe("Svetsarutbildning | Exempel Certifiering AB | 2019 | -");

    // D1 and X1 of the corpus reader: a dot read elsewhere never saves an entry that has one left in a name.
    [Theory]
    [InlineData("Montör · Nordprov, Göteborg / 2020 – 2023 / Skötte driften.", "Kandidatexamen · Exempeluniversitetet / 2015 – 2018")]
    [InlineData("Montör · Exempel AB, Göteborg 2020 – 2023", "Kandidatexamen · Exempeluniversitetet / 2015 – 2018")]
    [InlineData("Montör · Exempel AB / 2020 – 2023", "Civilingenjör, datateknik · Exempels tekniska högskola / 2012 – 2017")]
    public void Segment_ADotLeftInANameOfAnEntryThatBuilds_KeepsTheWholeCvAsItWas(string jobs, string educations) =>
        ShouldReadWithoutTheDot(Text("Arbetslivserfarenhet", jobs) + "\n\n" + Text("Utbildning", educations));

    // Accepted and known: nothing in the text tells an assignment in a block of its own from a job.
    [Fact]
    public void Segment_AnAssignmentInABlockOfItsOwn_IsAJobAtTheClient_AcceptedAndKnown() =>
        Jobs("Konsult, Exempel Konsult AB / 2018 – 2023 / Arbetade hos flera kunder. // Testledare · Nordprov AB / 2021 – 2023 / Ledde testarbetet.").ShouldBe(
            "Konsult | Exempel Konsult AB | 2018 – 2023 | Arbetade hos flera kunder. ## Testledare | Nordprov AB | 2021 – 2023 | Ledde testarbetet.");

    // Half a surrogate pair or a noncharacter, as an icon font in a PDF can give, by its code unit because an
    // attribute cannot hold it. The line is not read, so no name goes on to what normalizes it.
    [Theory]
    [InlineData(0xFFFE)]
    [InlineData(0xD83D)]
    [InlineData(0xDE00)]
    public void Segment_TextThatCannotBeNormalizedBesideADot_IsReadWithoutTheDot(int unit)
    {
        var bad = (char)unit;
        ShouldReadWithoutTheDot(Text(
            "Arbetslivserfarenhet",
            $"2020 – 2023 / Testledare, Exempel AB / Ledde testarbetet. // 2016 – 2020 / Montör{bad} · Nordprov AB / Skötte driften."));
        ShouldReadWithoutTheDot(Text("Arbetslivserfarenhet", $"{bad} Montör · Exempel AB / 2020 – 2023"));
        ShouldReadWithoutTheDot(Text("Utbildning", $"2015 – 2018 / {bad} Kandidatexamen · Exempeluniversitetet"));
    }

    // Beside a header that is read, such a character in the text is kept as it stands.
    [Theory]
    [InlineData(0xFFFE)]
    [InlineData(0xD83D)]
    public void Segment_TextThatCannotBeNormalizedInTheDescription_IsKept(int unit) =>
        Jobs($"Montör · Exempel AB / 2020 – 2023 / {(char)unit} Skötte driften.")
            .ShouldBe($"Montör | Exempel AB | 2020 – 2023 | {(char)unit} Skötte driften.");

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
