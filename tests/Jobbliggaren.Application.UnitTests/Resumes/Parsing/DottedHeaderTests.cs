using System.Text.Json;
using Jobbliggaren.Application.Resumes.Abstractions;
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
    // The third read. A word in front of the employer, which the vocabularies know as something else.
    [InlineData("Lagerarbetare · via Exempel Bemanning AB / 2020 – 2023 / Plockade order.")]
    [InlineData("Lagerarbetare · Via Exempel Bemanning AB / 2020 – 2023 / Plockade order.")]
    [InlineData("Montör · vid Exempel AB / 2020 – 2023")]
    [InlineData("Hos Exempel AB · Montör / 2020 – 2023")]
    [InlineData("På Exempel AB · Montör / 2020 – 2023")]
    [InlineData("Säljare · Area sales manager Exempel AB / 2019 – 2023")]
    [InlineData("Testledare · kund Nordprov AB / 2020 – 2023")]
    [InlineData("Säljare · Butikschef Exempel AB 2019 – 2023")]
    [InlineData("Elektriker · Montör Exempel AB / 2020 – 2023")]
    [InlineData("Undersköterska · Personlig assistent Exempels kommun 2019")]
    [InlineData("Undersköterska · Vikarie Exempels kommun 2019")]
    [InlineData("Montör · Praktikant vid Exempel AB / 2020 – 2023 / Skötte driften.")]
    // An occupation beside a school in a block below a line that may be a heading.
    [InlineData("Montör, Nordprov AB / 2018 – 2023 / Skötte driften. // Utbildning och kurser // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 / Skötte driften. // Utbildning och kurser: // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 / Skötte driften. // Utbildning, kurser // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    // The same where the heading holds a date, an entry, a list mark or a full stop (the fourth read).
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning och kurser / Truckkort 2019 // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning och kurser / Exempelgymnasiet / 2005 – 2008 // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // • Utbildning och kurser // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning och kurser. // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning och kurser. / • Undersköterska 2012 // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    // The same where the heading names an occupation (the read of the last push).
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning till undersköterska // Undersköterska · Exempels folkhögskola / 2015 – 2016")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning till undersköterska: // Undersköterska · Exempels folkhögskola / 2015 – 2016")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning till undersköterska. // Undersköterska · Exempels folkhögskola / 2015 – 2016")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning (undersköterska) // Undersköterska · Exempels folkhögskola / 2015 – 2016")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Undersköterska // Undersköterska · Exempels folkhögskola / 2015 – 2016")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning till undersköterska / 2015 – 2016 // Undersköterska · Exempels folkhögskola / 2015 – 2016")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Studier till civilingenjör // Civilingenjör · Exempels tekniska högskola / 2012 – 2017")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning · Undersköterska / 2012 – 2014 // Undersköterska · Exempels folkhögskola / 2015 – 2016")]
    // An employer's own line between two dotted jobs, with no blank line in the section.
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempel AB, Kista / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempel AB i Kista / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempel Konsult i Kista AB / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempels kommun, Kista / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempels kommun i Kista / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Kista, Exempel AB / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Arbetsgivare: Exempel AB, Kista / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Olika befattningar, Exempel AB / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    // The employer with its department or a part of the town, and no comma.
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempel AB försäljning / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempel AB Säljavdelningen / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Arkitektkontoret Exempel AB / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempels kommun Socialförvaltningen / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempels kommun Hemtjänst / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempels stad Kista / Distriktschef · Region Dalarna / 2017 – 2020 / Säljare · Region Dalarna / 2015 – 2017")]
    // A line below a dotted job that is dated or named as a job of its own.
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Receptionist, Nordprov 201601–201912")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Receptionist, Nordprov 20160101–20191231")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / • Säljare, Exempels kommun")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / • Exempels kommun, Säljare")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Säljare, Hos Exempels kommun")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. // • Lärare, Exempels kommun")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. / Kunder: Nordprov AB, Beta AB")]
    [InlineData("Montör · Exempel AB / 2020 – 2023 / Skötte driften. // • Säljare, Exempels kommun")]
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
    // T2: a school's own company is an organisation and no degree, also where its last word names studies.
    [InlineData("Exempel Utbildning AB · Exempeluniversitetet / 2015 – 2018")]
    [InlineData("AB Svetsarutbildning · Exempeluniversitetet / 2015 – 2018")]
    // The third read: a word in front of the school, an occupation that ends as a degree does, and a line
    // that would be set aside from the education it stands in.
    [InlineData("Kandidatexamen · vid Exempels universitet / 2015 – 2018")]
    [InlineData("Gymnasieexamen, Exempelskolan / 2005 – 2008 // Uppdrag och annat // Forskningsassistent · Exempeluniversitetet / 2012 – 2017")]
    [InlineData("Exempel AB, Göteborg 2015 – 2023 // Kandidatexamen · Exempeluniversitetet / 2019 – 2022")]
    [InlineData("Gymnasieexamen, Exempelskolan / 2005 – 2008 // Webmaster · Exempel AB / 2019 – 2021")]
    [InlineData("Kandidatexamen · Exempeluniversitetet / 2015 – 2018 / Praktik, Göteborg")]
    public void Segment_AnEducationBlockThatIsNotUnderstoodInFull_IsReadWithoutTheDot(string body) =>
        ShouldReadWithoutTheDot(Text("Utbildning", body));

    // The third and fourth read: the roles below an employer's own block are that employer's. A name no
    // vocabulary knows counts where it is dated and stands alone or with a known place.
    [Theory]
    [InlineData("Exempel AB / 2015 – 2023")]
    [InlineData("2015 – 2023 / Exempel AB")]
    [InlineData("Exempel AB 2015 – 2023")]
    [InlineData("Exempel AB")]
    [InlineData("Exempel AB:")]
    [InlineData("Exempel AB · Göteborg / 2015 – 2023")]
    [InlineData("Exempel AB · 2015 – 2023")]
    [InlineData("Arbetsgivare: Exempel AB / 2015 – 2023")]
    [InlineData("Arbetsgivare: Exempel AB")]
    [InlineData("Exempel AB · Socialförvaltningen")]
    [InlineData("2015 – 2023 / Region Skåne var arbetsgivaren för oss alla.")]
    [InlineData("Exempel AB, Göteborg / 2015 – 2023")]
    [InlineData("Exempel AB, Göteborg 2015 – 2023")]
    [InlineData("Exempel AB, Göteborg")]
    [InlineData("Exempels kommun, Socialförvaltningen 2015 – 2023")]
    [InlineData("Exempel Cars / 2015 – 2023")]
    [InlineData("Exempel Cars 2015 – 2023")]
    [InlineData("Exempel Cars, Göteborg / 2015 – 2023")]
    [InlineData("Exempel Cars · Göteborg / 2015 – 2023")]
    // A place no vocabulary knows.
    [InlineData("Exempel Konsult AB · Kista / 2018 – 2023")]
    [InlineData("Exempel Konsult AB · Kista")]
    [InlineData("Exempel AB, Kista / 2018 – 2023")]
    [InlineData("Exempel AB, Kista")]
    [InlineData("Exempel AB, Oslo 2018 – 2023")]
    [InlineData("Exempel AB i Kista 2018 – 2023")]
    [InlineData("2018 – 2023 / Exempel AB · Kista")]
    // A line about the company.
    [InlineData("Exempel AB 2015 – 2023 / Detaljhandelskedja med 40 butiker")]
    [InlineData("Exempel AB / Detaljhandelskedja med 40 butiker / 2015 – 2023")]
    [InlineData("Exempel AB / Detaljhandelskedja med 40 butiker")]
    [InlineData("Exempel AB är en detaljhandelskedja med 40 butiker / 2015 – 2023")]
    [InlineData("Exempel AB är en detaljhandelskedja med 40 butiker.")]
    [InlineData("Exempel AB, Detaljhandel 2015 – 2023")]
    [InlineData("Exempel AB 2015 – 2023 / Detaljhandelskedja med 40 butiker / Säljare")]
    [InlineData("Exempel AB: Kista, Detaljhandel 2015 – 2023")]
    [InlineData("AB Exempelbolaget, Kista 2015 – 2023")]
    [InlineData("Exempeluniversitetet, Kista 2015 – 2023")]
    // The period in brackets, in front of the name or inside the line.
    [InlineData("Exempel AB (2015–2023)")]
    [InlineData("Exempel AB (2015 – 2023)")]
    [InlineData("Exempel AB (jan 2015 – nu)")]
    [InlineData("Exempel AB, Göteborg (2015 – 2023)")]
    [InlineData("2015 – 2023 Exempel AB")]
    [InlineData("2015–2023 Exempel AB")]
    [InlineData("2015 – 2023: Exempel AB, Göteborg")]
    [InlineData("Exempel AB 2015 – 2023, Göteborg")]
    [InlineData("Region Skåne (2015–2023)")]
    [InlineData("Exempeluniversitetet (2015–2023)")]
    [InlineData("Exempel Cars (2015–2023)")]
    [InlineData("Exempel Cars (2015 – 2023)")]
    [InlineData("Exempel Cars (2015 – nu)")]
    [InlineData("Exempel Cars (jan 2015 – dec 2023)")]
    [InlineData("Göteborg · Exempel AB · Kista / 2015 – 2023")]
    [InlineData("2015 – 2023 Exempel Cars")]
    [InlineData("Exempel Cars 2015 – 2023, Göteborg")]
    // A label, and words that are no known role.
    [InlineData("Arbetsgivare: Region Skåne / 2015 – 2023")]
    [InlineData("Anställd av Region Skåne 2015 – 2023")]
    [InlineData("Olika befattningar, Exempel AB 2015 – 2023")]
    [InlineData("Olika befattningar, Exempel AB")]
    [InlineData("Olika befattningar / Exempel AB / 2015 – 2023")]
    // The employer's line stands in the block of the dotted job before it.
    [InlineData("Montör · Beta AB / 2023 – 2024 / Exempel AB, Kista")]
    [InlineData("Montör · Beta AB / 2023 – 2024 / Skötte driften. / Olika befattningar, Exempel AB / Säljare · Region Dalarna / 2021 – 2023")]
    // An undated name with a preposition in it, and one behind a label or a word.
    [InlineData("Exempel Konsult i Kista AB")]
    [InlineData("Exempel Frisör och Hud i Kista AB")]
    [InlineData("Göteborg · Exempel Konsult i Kista AB")]
    [InlineData("Arbetsgivare: Exempel AB · Kista")]
    [InlineData("Konsultuppdrag via Exempel Konsult AB")]
    [InlineData("Konsultuppdrag via Exempels kommun")]
    [InlineData("Exempels kommun hemtjänsten")]
    [InlineData("Exempels kommun hemtjänsten / 2015 – 2023")]
    [InlineData("Konsultuppdrag via Exempel Konsult AB:")]
    // An employer with its department, and one whose name begins as a department does.
    [InlineData("Exempel AB norra Säljavdelningen")]
    [InlineData("Exempel AB norra Säljavdelningen / 2015 – 2023")]
    [InlineData("Exempel AB Säljavdelningen (2015–2023)")]
    [InlineData("Arkitektkontoret Exempel AB (2015–2023)")]
    [InlineData("Exempel AB Säljavdelningen")]
    [InlineData("Exempel AB Säljavdelningen / 2015 – 2023")]
    [InlineData("Exempels kommun Socialförvaltningen")]
    [InlineData("Exempels kommun Socialförvaltningen / 2015 – 2023")]
    [InlineData("Arkitektkontoret Exempel AB")]
    [InlineData("Arkitektkontoret Exempel AB / 2015 – 2023")]
    public void Segment_JobsBelowAnEmployersOwnBlock_AreReadWithoutTheDot(string employer)
    {
        foreach (var below in new[]
        {
            "Distriktschef · Region Dalarna / 2019 – 2023 // Säljare · Region Dalarna / 2015 – 2019",
            "Testledare · Nordprov AB / 2019 – 2023 // Projektledare · Beta AB / 2015 – 2019",
        })
        {
            ShouldReadWithoutTheDot(Text("Arbetslivserfarenhet", $"{employer} // {below}"));
            ShouldReadWithoutTheDot(Text("Arbetslivserfarenhet", $"{employer} // {below} // Montör, Nordprov AB / 2010 – 2015"));
        }
    }

    // What stands above and is no employer's block stops nothing: a job, a role without its employer, a
    // sentence, and an undated line where the employer below it can be nothing else.
    [Theory]
    [InlineData("Montör, Nordprov AB / 2010 – 2015")]
    [InlineData("Montör / Nordprov AB / 2010 – 2015")]
    [InlineData("Montör · Nordprov / 2010 – 2015")]
    [InlineData("Vikarierande montör / 2010 – 2015")]
    [InlineData("Montör, Göteborg / 2010 – 2015")]
    [InlineData("Jag har arbetat i tio år.")]
    [InlineData("Drog kabel åt kunder i nya hus. / 2010 – 2012")]
    [InlineData("Skötte driften av två anläggningar")]
    [InlineData("Skötte driften åt Nordprov AB")]
    [InlineData("Montör vid Nordprov AB (2010–2015)")]
    [InlineData("2010 – 2015 Montör, Nordprov AB")]
    [InlineData("Nordprov AB (2010–2015) / Montör")]
    [InlineData("Roll: Montör, Nordprov AB / 2010 – 2015")]
    [InlineData("■ Montör, Nordprov AB / 2010 – 2015")]
    [InlineData("Drog kabel hela dagarna. / 2010 – 2012")]
    [InlineData("Regionansvarig SE, Nordprov / 2010 – 2015")]
    [InlineData("Säsongsarbete, stad och land / 2010 – 2015")]
    [InlineData("Montör · Nordprov AB · Kista / 2010 – 2015")]
    [InlineData("Montör i Nordprov AB")]
    public void Segment_ADottedJobBelowWhatIsNoEmployer_IsRead(string above) =>
        Jobs($"{above} // Receptionist · Exempel AB / 2016 – 2020").ShouldEndWith("Receptionist | Exempel AB | 2016 – 2020 | -");

    // Nor does a sentence or a customer in the job's own text.
    [Theory]
    [InlineData("Samarbete med kommun och region")]
    [InlineData("Hjälpte Exempels kommun med IT")]
    [InlineData("Samarbete med skolor, Exempels kommun och föreningar")]
    [InlineData("Ansvarade för avtal med Exempels kommun")]
    [InlineData("Byggde system åt Exempels kommun och två skolor")]
    [InlineData("Exempel AB driver butiker")]
    [InlineData("Skötte driften åt Nordprov AB")]
    [InlineData("Exempel AB är en detaljhandelskedja med 40 butiker.")]
    [InlineData("Installerade elcentraler, belysning och larm i Kista")]
    public void Segment_ASentenceThatNamesACompany_IsTheJobsText(string text) =>
        Jobs($"Montör · Exempel AB / 2020 – 2023 / {text} / Receptionist · Beta AB / 2016 – 2020").ShouldBe(
            $"Montör | Exempel AB | 2020 – 2023 | {text} ## Receptionist | Beta AB | 2016 – 2020 | -");

    [Fact]
    public void Segment_AThesisAtACompanyUnderADottedEducation_IsItsText() =>
        Educations("Kandidatexamen · Exempeluniversitetet / 2015 – 2018 / Examensarbete åt Nordprov AB").ShouldBe(
            "Kandidatexamen | Exempeluniversitetet | 2015 – 2018 | Examensarbete åt Nordprov AB");

    // #2465: Word draws the mark of a list item itself, so only the provenance says that the line is one.
    [Fact]
    public void Segment_AWordListUnderADottedJob_IsThatJobsText()
    {
        string[] lines = ["Arbetslivserfarenhet", "Montör · Exempel AB", "2020 – 2023", "", "Skötte driften", "Bytte system",
            "", "Receptionist · Beta AB", "2016 – 2020", "Bokade möten"];
        var text = string.Join('\n', lines);
        var provenance = CvTextProvenance.For(text, [.. lines.Select(line => CvLineProvenance.Unmeasured with
            { IsListItem = line is "Skötte driften" or "Bytte system" or "Bokade möten" })]);

        string.Join(" ## ", _sut.Segment(text, provenance).Content.Experience.Select(j => Show(j.Title, j.Organization, j.Period, j.Description)))
            .ShouldBe("Montör | Exempel AB | 2020 – 2023 | Skötte driften / Bytte system ## Receptionist | Beta AB | 2016 – 2020 | Bokade möten");
    }

    [Theory]
    [InlineData("Forskningsassistent", "Exempeluniversitetet")]
    [InlineData("Undersköterska", "Region Skåne")]
    public void Segment_ARegionOrASchool_IsAnEmployer_UnlessTheBlockStandsBelowALineThatCouldNotBeRead(string role, string employer)
    {
        var header = $"{role} · {employer} / 2016 – 2020";

        Jobs($"Montör, Nordprov AB / 2020 – 2023 // {header}").ShouldEndWith($"{role} | {employer} | 2016 – 2020 | -");
        Jobs($"Montör · Nordprov / 2020 – 2023 // {header}").ShouldEndWith($"{role} | {employer} | 2016 – 2020 | -");
        foreach (var unclear in new[] { "Norra distriktet", "Olika befattningar · Exempel AB / 2020 – 2023", "Exempel Cars, Kista / 2020 – 2023", "Exempel Cars 2020 – 2023 / Detaljhandelskedja" })
            Jobs($"Montör, Nordprov AB / 2020 – 2023 // {unclear} // {header}").ShouldEndWith($"{role} · {employer} | - | 2016 – 2020 | -");
    }

    // Accepted and known: a word no vocabulary knows looks like a part of the employer's name.
    [Theory]
    [InlineData("Testledare · Kund Nordprov AB / 2020 – 2023", "Testledare | Kund Nordprov AB | 2020 – 2023 | -")]
    [InlineData("Montör · Heltid Exempel AB / 2020 – 2023", "Montör | Heltid Exempel AB | 2020 – 2023 | -")]
    [InlineData("Webbutvecklare · LIA Exempel AB 2021", "Webbutvecklare | LIA Exempel AB | 2021 | -")]
    [InlineData("Undersköterska · Sommarvikarie Exempels kommun 2019", "Undersköterska | Sommarvikarie Exempels kommun | 2019 | -")]
    [InlineData("Exempel Cars // Testledare · Nordprov AB / 2019 – 2023", "Exempel Cars | - | - | - ## Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Säljare · Region Stockholm / 2020 – 2023 / Exempel Cars", "Säljare | Region Stockholm | 2020 – 2023 | Exempel Cars")]
    public void Segment_WhatNoVocabularyKnows_IsNotSeen_AcceptedAndKnown(string body, string expected) =>
        Jobs(body).ShouldBe(expected);

    // Accepted and known: what stands above says too little to stop the job below it. The first is as easily a
    // role the vocabulary lacks ("Lärare · Exempels kommun"), the next two a role and an employer it lacks. A
    // heading in a job's own block is that job's text, and one no list knows does not stop a company. A name with a
    // word in lower case and a preposition in it has the form of a sentence that names a customer, and so has a
    // name with such words behind it on a line inside a job's block.
    [Theory]
    [InlineData("Olika befattningar · Exempel AB / 2015 – 2023", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Lärare · Exempels kommun / 2015 – 2018", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Exempel Cars, Kista / 2015 – 2023", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Exempel Cars 2015 – 2023 / Detaljhandelskedja", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 / Skötte driften. / Utbildning och kurser", "Civilingenjör · Exempels tekniska högskola / 2012 – 2017", "Civilingenjör | Exempels tekniska högskola | 2012 – 2017 | -")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 // Utbildning och kurser / Undersköterska, Exempel Vård AB / 2009 – 2011", "Civilingenjör · Exempels tekniska högskola / 2012 – 2017", "Civilingenjör | Exempels tekniska högskola | 2012 – 2017 | -")]
    [InlineData("Konsultuppdrag och tjänster via Exempel AB", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Montör, Nordprov AB / 2018 – 2023 / Utbildning och kurser / • Truckkort", "Civilingenjör · Exempels tekniska högskola / 2012 – 2017", "Civilingenjör | Exempels tekniska högskola | 2012 – 2017 | -")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempel AB med kontor i Kista / Distriktschef · Region Dalarna / 2017 – 2020", "Säljare · Region Dalarna / 2015 – 2017", "Säljare | Region Dalarna | 2015 – 2017 | -")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempel AB norra distriktet / Distriktschef · Region Dalarna / 2017 – 2020", "Säljare · Region Dalarna / 2015 – 2017", "Säljare | Region Dalarna | 2015 – 2017 | -")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempels kommun hemtjänsten / Distriktschef · Region Dalarna / 2017 – 2020", "Säljare · Region Dalarna / 2015 – 2017", "Säljare | Region Dalarna | 2015 – 2017 | -")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Exempels kommun avdelning nord / Distriktschef · Region Dalarna / 2017 – 2020", "Säljare · Region Dalarna / 2015 – 2017", "Säljare | Region Dalarna | 2015 – 2017 | -")]
    [InlineData("Arbetsgivare: Exempels kommun hemtjänsten", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Konsultuppdrag via Exempels kommun hemtjänsten", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Exempels kommun socialförvaltningen / 2015 – 2023 / Undersköterska", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Exempels kommun hemtjänsten / • Undersköterska 2018 – 2023 / • Receptionist 2015 – 2018", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Exempel frisör i Kista AB", "Testledare · Nordprov AB / 2019 – 2023", "Testledare | Nordprov AB | 2019 – 2023 | -")]
    [InlineData("Utbildning och kurser", "Systemutvecklare · Exempel Utbildning AB / 2015 – 2017", "Systemutvecklare | Exempel Utbildning AB | 2015 – 2017 | -")]
    [InlineData("Utvalda uppdrag", "Testledare · Nordprov AB / 2021 – 2022", "Testledare | Nordprov AB | 2021 – 2022 | -")]
    public void Segment_ABlockThatIsNotSeenAsAnEmployersOrAHeading_StopsNothing_AcceptedAndKnown(string above, string below, string expected) =>
        Jobs($"{above} // {below}").ShouldEndWith(expected);

    // Refused, though it is no employer's own block: a dated line that names one thing no vocabulary knows as a
    // role, and a job whose role it lacks, without a dot or with the employer first.
    [Theory]
    [InlineData("Föräldraledig / 2019 – 2020")]
    [InlineData("Lärare 2019 – 2020")]
    [InlineData("Lärare, Exempels kommun / 2019 – 2020")]
    [InlineData("Exempels kommun · Lärare / 2019 – 2020")]
    [InlineData("Konsult, Exempel Konsult AB / 2018 – 2023 / Arbetade hos flera kunder.")]
    [InlineData("Ansvarig under ombyggnaden, Göteborg 2020 – 2021")]
    // A short line about a customer, which has the form of a name.
    [InlineData("Montör, Nordprov AB / 2020 – 2023 // Byggde åt Nordprov AB")]
    [InlineData("Montör, Nordprov AB / 2020 – 2023 // Hjälpte Exempels kommun med IT")]
    [InlineData("Montör, Nordprov AB / 2020 – 2023 // • Hjälpte Exempels kommun med IT")]
    // The same inside a dotted job's block, where the name goes on or its form has a capital.
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Samarbete med Exempels kommun Hemtjänst")]
    [InlineData("Montör · Nordprov AB / 2020 – 2023 / Hjälpte Exempels Stad med IT")]
    public void Segment_ADottedJobBelowWhatMayBeAnEmployersBlock_IsNotRead_AcceptedAndKnown(string above) =>
        ShouldReadWithoutTheDot(Text("Arbetslivserfarenhet", $"{above} // Receptionist · Exempel AB / 2016 – 2020"));

    // Under Utbildning a degree says what it is, also below a line that could not be read or a course at a company.
    [Theory]
    [InlineData("Uppdrag och annat")]
    [InlineData("Truckkort, Exempel Utbildning AB 2010")]
    public void Segment_ADegreeBelowWhatIsNoEducation_IsRead(string above) =>
        Educations($"Gymnasieexamen, Exempelskolan / 2005 – 2008 // {above} // Kandidatexamen · Exempeluniversitetet / 2012 – 2015")
            .ShouldEndWith("Kandidatexamen | Exempeluniversitetet | 2012 – 2015 | -");

    // The contact line has the dot and a profile link, and the job below has the dot.
    [Fact]
    public void Segment_ADottedContactLineAndADottedJob_AreReadApart()
    {
        const string contact = "Anna Exempel\nanna@example.com\nGöteborg · 070-000 00 00 · linkedin.com/in/exempel\n\n";
        const string job = "Arbetslivserfarenhet\nSystemutvecklare · Exempel AB\n2020 – 2023";
        var content = Read(contact + job);

        var read = content.Experience.ShouldHaveSingleItem();
        (read.Title, read.Organization, read.Period).ShouldBe(("Systemutvecklare", "Exempel AB", "2020 – 2023"));
        content.Contact.ShouldBeEquivalentTo(Read(contact + job.Replace(" · ", " - ")).Contact);
        content.Contact.Links.ShouldHaveSingleItem().ShouldContain("linkedin.com/in/exempel");
    }

    // Dates and an order that are not read (known limits of ADR 0193), beside a year that is.
    [Theory]
    [InlineData("Arbetslivserfarenhet", "Montör · Exempel AB")]
    [InlineData("Arbetslivserfarenhet", "Montör · Exempel AB / juni 2020")]
    [InlineData("Arbetslivserfarenhet", "Montör · Exempel AB / 2020")]
    [InlineData("Arbetslivserfarenhet", "undersköterska · region skåne / 2020 – 2023")]
    [InlineData("Utbildning", "Exempels universitet · Kandidatexamen i historia 2018")]
    public void Segment_ADateOrAnOrderThatIsNotRead_IsReadWithoutTheDot(string heading, string body) =>
        ShouldReadWithoutTheDot(Text(heading, body));

    [Fact]
    public void Segment_ABareYearAboveTheHeader_IsRead() =>
        Jobs("2020 / Montör · Exempel AB").ShouldBe("Montör | Exempel AB | 2020 | -");

    // The entries past the hundredth are stored nowhere, and a line over 2,000 characters is dropped from an
    // entry with every line after it. Unread, the lines are kept as text or the CV is held back.
    [Fact]
    public void Segment_MoreDottedJobsThanASectionHolds_AreReadWithoutTheDot()
    {
        string Section(int jobs) => Text("Arbetslivserfarenhet", "Testledare, Nordprov AB / 2020 – 2023 // Anställningar / "
            + string.Join(" / ", Enumerable.Repeat("Montör · Exempel AB / 2019 – 2020", jobs)));

        Read(Section(99)).Experience.Count(job => job.Organization == "Exempel AB").ShouldBe(99);
        ShouldReadWithoutTheDot(Section(100));
        ShouldReadWithoutTheDot(Section(120));
        ShouldReadWithoutTheDot(Text("Utbildning", string.Join(" / ", Enumerable.Repeat("Kandidatexamen · Exempeluniversitetet / 2015 – 2018", 101))));
    }

    [Fact]
    public void Segment_ALineTooLongToSave_IsReadWithoutTheDot()
    {
        string Section(int length) => Text("Arbetslivserfarenhet", "Testledare, Nordprov AB / 2020 – 2023 // Montör · Exempel AB / 2019 – 2020 / "
            + new string('a', length) + " / Ansvar för lagret");

        Read(Section(2_000)).Experience[1].Organization.ShouldBe("Exempel AB");
        ShouldReadWithoutTheDot(Section(2_001));
    }

    // Two fields and a period fill at most 500 characters.
    [Fact]
    public void TryRead_ALineOverTheLimit_IsRefused()
    {
        var dotted = new EntryVocabulary(CvParsingLexiconFixture.Load(), CvParsingLexiconFixture.Places()).Dotted;

        dotted.TryRead(Line(500), ParsedSectionKind.Experience, out _, out _, out _).ShouldBeTrue();
        dotted.TryRead(Line(501), ParsedSectionKind.Experience, out _, out _, out _).ShouldBeFalse();

        static string Line(int length) => "Montör · Exempel AB" + "2020 – 2023".PadLeft(length - "Montör · Exempel AB".Length);
    }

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
        Jobs("Systemutvecklare, Exempel Konsult AB / 2018 – 2023 / Arbetade hos flera kunder. // Testledare · Nordprov AB / 2021 – 2023 / Ledde testarbetet.").ShouldBe(
            "Systemutvecklare | Exempel Konsult AB | 2018 – 2023 | Arbetade hos flera kunder. ## Testledare | Nordprov AB | 2021 – 2023 | Ledde testarbetet.");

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

        // The same in a block above the dotted one, where the names are asked whether they are an employer's.
        foreach (var above in new[] { $"2010 – 2015 / {bad} Nordprov", $"Nordprov, {bad} Göteborg / 2010 – 2015", $"{bad} Nordprov, Göteborg" })
            Should.NotThrow(() => Jobs($"{above} // Montör · Exempel AB / 2020 – 2023"));
        Should.NotThrow(() => Jobs($"Montör · Exempel AB / 2020 – 2023 / {bad} Säljare, Beta AB"));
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
