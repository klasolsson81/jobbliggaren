using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Review;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Review;

/// <summary>
/// #2556, ADR 0196 amendment 2026-12-28: a CV whose only job or only education has one of its two names is
/// saved with that entry as free text. The review then says that the part cannot be judged, and never that it
/// is missing. Every CV goes the real way: segmenter → automatic save → linearizer → FromCanonical → engine.
/// Synthetic throughout.
/// </summary>
public class KindHeldOnlyAsFreeTextTests
{
    private static readonly string[] Contact = ["Testa Testsson", "testa@example.com", "070-000 00 00", "Göteborg"];
    private static readonly string[] Job = ["Arbetslivserfarenhet", "Testledare — Kund Ett AB", "2020 – 2023", "Ledde testarbetet för 12 releaser."];
    private static readonly string[] JobAsText = ["Arbetslivserfarenhet", "Frilansande fotograf", "2016 – 2020", "Fotograferade 40 bröllop."];
    private static readonly string[] Education = ["Utbildning", "Civilingenjör — Exempeluniversitetet", "2009 – 2014"];
    private static readonly string[] EducationAsText = ["Utbildning", "Exempelgymnasiet", "2009 – 2012"];
    private static readonly string[] Skills = ["Kompetenser", "C#, Selenium, PostgreSQL"];

    private const string ExperienceIsText = "Din erfarenhet är sparad som fritext, så ";
    private const string EducationIsText = "Din utbildning är sparad som fritext, så ";
    private const string SectionsAndOrder = "sektionerna och deras ordning kan inte bedömas.";
    private const string OnlyTheProfile = "Bara profiltexten är bedömd, eftersom din erfarenhet är sparad som fritext.";
    private const string OnlyTheProfileBesideAJob = "Bara profiltexten är bedömd, eftersom en del av din erfarenhet är sparad som fritext.";
    private const string CleanProfile = "Tekniker med tio års vana av service.";

    private static readonly string[] ProseCriteria = ["A7", "A9", "C2", "C3", "C4", "C6", "C7"];

    private static readonly CvReviewEngine Engine = new(
        CvReviewFixtures.RealRubricProvider(), CvReviewFixtures.RealClicheLexicon(), CvReviewFixtures.RealVerbMapper(),
        new LocalTextAnalyzer(new SnowballStemmer()), new HunspellSpellChecker(), CvReviewFixtures.RealAllowlist(),
        CvReviewFixtures.RealCvConventionsProvider(), CvReviewFixtures.RealParsingLexicon());

    private static string Cv(params string[][] blocks) => string.Join("\n\n", blocks.Select(block => string.Join('\n', block)));

    private static ResumeContent Save(string text)
    {
        var read = CvParsingLexiconFixture.Segmenter().Segment(text);
        var parsed = ParsedResume.Create(
            JobSeekerId.New(), "cv.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ResumeLanguage.Sv, read.Content, text, read.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;
        return AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;
    }

    private static async Task<Dictionary<string, CvCriterionVerdict>> ReviewAsync(ResumeContent content)
    {
        var context = CvReviewContext.FromCanonical(content, ResumeContentLinearizer.Linearize(content), ResumeLanguage.Sv);
        var result = await Engine.ReviewAsync(context, RenderProfile.Ats, TestContext.Current.CancellationToken);
        return result.Verdicts.ToDictionary(verdict => verdict.CriterionId);
    }

    private static Task<Dictionary<string, CvCriterionVerdict>> ReviewAsync(params string[][] blocks) => ReviewAsync(Save(Cv(blocks)));

    // Everything a verdict says in the product's own words.
    private static IEnumerable<string> Said(CvCriterionVerdict verdict) =>
        verdict.Evidence.Select(evidence => evidence switch
        {
            StructuralEvidence structural => structural.Observation,
            TextSpanEvidence span => span.Note ?? "",
            _ => "",
        }).Append(verdict.NotAssessedReason ?? "");

    private static void ShouldNotBeAssessed(CvCriterionVerdict verdict, string reason)
    {
        verdict.Verdict.ShouldBe(CriterionVerdict.NotAssessed, verdict.CriterionId);
        verdict.NotAssessedKind.ShouldBe(NotAssessedKind.HeldAsFreeText);
        verdict.NotAssessedReason.ShouldBe(reason);
    }

    private static void ShouldFail(CvCriterionVerdict verdict, string observation)
    {
        verdict.Verdict.ShouldBe(CriterionVerdict.Fail, verdict.CriterionId);
        verdict.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>().Observation.ShouldBe(observation);
    }

    [Fact]
    public async Task Review_TheOnlyEducationIsText_CannotJudgeIt()
    {
        var review = await ReviewAsync(Contact, Job, EducationAsText, Skills);

        ShouldNotBeAssessed(review["A10"], EducationIsText + "den kan inte bedömas.");
        ShouldNotBeAssessed(review["B1"], EducationIsText + SectionsAndOrder);
        review["A1"].Verdict.ShouldBe(CriterionVerdict.Pass);
    }

    [Fact]
    public async Task Review_TheOnlyJobIsText_CannotJudgeIt()
    {
        var review = await ReviewAsync(Contact, JobAsText, Education, Skills);

        ShouldNotBeAssessed(review["B1"], ExperienceIsText + SectionsAndOrder);
        review["A10"].Verdict.ShouldBe(CriterionVerdict.Pass);
        foreach (var (criterion, aspect) in new[]
        {
            ("A1", "mätbarhet"), ("A2", "handlingsverb"), ("A4", "tidsluckor"), ("A6", "konkretion"),
            ("A7", "klyschorna"), ("A9", "personlighetsadjektiven"), ("B6", "datumformat"), ("B7", "kronologi"),
            ("C2", "tonen"), ("C3", "språket"), ("C4", "perspektivet"), ("C6", "förkortningarna"), ("C7", "stavningen"),
        })
        {
            ShouldNotBeAssessed(review[criterion], $"{ExperienceIsText}{aspect} kan inte bedömas.");
        }
    }

    [Fact]
    public async Task Review_BothAreText_NamesBoth()
    {
        var review = await ReviewAsync(Contact, JobAsText, EducationAsText, Skills);

        ShouldNotBeAssessed(review["B1"], "Din erfarenhet och din utbildning är sparade som fritext, så " + SectionsAndOrder);
        ShouldNotBeAssessed(review["A10"], EducationIsText + "den kan inte bedömas.");
    }

    [Fact]
    public async Task Review_EverythingIsTextAndNothingElseIsRead_DoesNotSayThatTheSectionsAreMissing()
    {
        var review = await ReviewAsync(["Testa Testsson"], JobAsText, EducationAsText);

        ShouldNotBeAssessed(review["D6"], "Det som står under standardrubrikerna är sparat som fritext, så rubrikerna kan inte bedömas.");
        // The contact details are missing, and that is all that is.
        review["B1"].Verdict.ShouldBe(CriterionVerdict.Warn);
        Said(review["B1"]).ShouldContain("Saknar sektion(er): kontakt.");
    }

    // With a profile there is prose to judge, and the experience is not in it: here it holds three acronyms.
    // Each form of Pass over the prose says that the profile alone was judged. The same profile beside a job
    // whose text was read says nothing of it.
    [Theory]
    [InlineData("A7", "Driven lagspelare med tio års vana.", "enstaka klyscha under gränsen")]
    [InlineData("A9", CleanProfile, "Inga obestyrkta personlighetsadjektiv funna.")]
    [InlineData("A9", "Noggrann tekniker som minskade felen med 30 procent.", "Personlighetsadjektiv styrks")]
    [InlineData("C2", CleanProfile, "Saklig, neutral ton")]
    [InlineData("C3", CleanProfile, "Övervägande aktivt språk")]
    [InlineData("C4", CleanProfile, "Konsekvent perspektiv")]
    [InlineData("C6", CleanProfile, "Inga förkortningar med 2 till 5 versaler hittades i texten.")]
    [InlineData("C6", "Tekniker med tio års vana av regler inom EU.", "Bara en allmänt känd förkortning hittades, EU.")]
    [InlineData("C6", "Arbetar med Key Performance Indicator (KPI).", "1 förkortning hittades, och den är utskriven intill.")]
    [InlineData("C6", "Arbetar med KPI.", "1 förkortning är inte utskriven, gränsen är 2.")]
    [InlineData("C7", CleanProfile, "Inga misstänkta stavfel mot ordlistan.")]
    [InlineData("C7", "Tekniker med vana av kvalitetssäkringgg.", "1 möjligt stavfel, gränsen är 2.")]
    public async Task Review_AProfileBesideTheOnlyJobAsText_ThePassSaysThatOnlyTheProfileWasJudged(string criterion, string profile, string finding)
    {
        var alone = (await ReviewAsync(
            Contact, ["Profil", profile], ["Erfarenhet", "Frilansande fotograf", "2016 – 2020", "Ansvarade för KPI, NPS och ROI."], Education, Skills))[criterion];
        var control = (await ReviewAsync(Contact, ["Profil", profile], Job, Education, Skills))[criterion];

        alone.Verdict.ShouldBe(CriterionVerdict.Pass);
        Said(alone).First().ShouldStartWith(finding);
        alone.Evidence[^1].ShouldBeOfType<StructuralEvidence>().Observation.ShouldBe(OnlyTheProfile);

        control.Verdict.ShouldBe(CriterionVerdict.Pass);
        Said(control).ShouldAllBe(said => !said.Contains("profiltexten"));
        control.Evidence.Count.ShouldBe(alone.Evidence.Count - 1);
    }

    // A fault for each of the seven. Each verdict cites the profile's own text, so it says nothing of the rest.
    [Fact]
    public async Task Review_AProfileWithFaultsBesideTheOnlyJobAsText_CitesThemAndDoesNotSpeakOfTheExperience()
    {
        var review = await ReviewAsync(
            Contact,
            ["Profil", "Driven lagspelare! Social och noggrann! HEJSAN! Hon brinner för kvalitetssäkringgg och projektledninggg. Arbetet granskades av ABC, DEF och GHI."],
            ["Erfarenhet", "Frilansande fotograf", "2016 – 2020", "Fotograferade bröllop."], Education, Skills);

        foreach (var criterion in ProseCriteria)
        {
            review[criterion].Verdict.ShouldBeOneOf(CriterionVerdict.Warn, CriterionVerdict.Fail);
            Said(review[criterion]).ShouldAllBe(said => !said.Contains("erfarenhet") && !said.Contains("profiltexten"), criterion);
        }
    }

    // A job with both its names and no text of its own, beside one kept as text: a part is free text, and the
    // profile is still all that was read.
    [Fact]
    public async Task Review_AProfileBesideAJobWithoutTextAndOneKeptAsText_SaysThatAPartIsText()
    {
        var saved = Save(Cv(
            Contact, ["Profil", CleanProfile], ["Arbetslivserfarenhet", "Testledare — Kund Ett AB", "2020 – 2023", "", .. JobAsText[1..]], Education, Skills));
        saved.Experiences.ShouldHaveSingleItem().Company.ShouldBe("Kund Ett AB");
        saved.Sections.ShouldHaveSingleItem().Heading.ShouldBe("Arbetslivserfarenhet");

        var review = await ReviewAsync(saved);

        Said(review["A7"]).ShouldContain("Inga klyschor från klyscha-listan funna i profiltexten.");
        foreach (var criterion in ProseCriteria.Except(["A7"]))
        {
            review[criterion].Verdict.ShouldBe(CriterionVerdict.Pass, criterion);
            review[criterion].Evidence[^1].ShouldBeOfType<StructuralEvidence>().Observation.ShouldBe(OnlyTheProfileBesideAJob, criterion);
        }
    }

    [Fact]
    public async Task Review_AProfileWithoutClichesBesideTheOnlyJobAsText_SaysThatTheProfileWasRead()
    {
        var review = await ReviewAsync(
            Contact, ["Profil", "Noggrann tekniker med tio års vana."], ["Erfarenhet", "Frilansande fotograf", "Brinner för bröllop."], Education, Skills);

        review["A7"].Verdict.ShouldBe(CriterionVerdict.Pass);
        Said(review["A7"]).ShouldContain("Inga klyschor från klyscha-listan funna i profiltexten.");
        review["A7"].Evidence.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Review_AProfileBesideAJobWithText_SaysThatBothWereRead()
    {
        // The second job became text. That the built job alone was read beside the profile is a stated limit.
        var saved = Save(Cv(Contact, ["Profil", CleanProfile], [.. Job, "", .. JobAsText[1..]], Education, Skills));
        saved.Sections.ShouldHaveSingleItem().Heading.ShouldBe("Arbetslivserfarenhet");

        var review = await ReviewAsync(saved);

        Said(review["A7"]).ShouldContain("Inga klyschor från klyscha-listan funna i profil/erfarenhet.");
        foreach (var criterion in ProseCriteria)
            Said(review[criterion]).ShouldAllBe(said => !said.Contains("profiltexten"), criterion);
    }

    // Several jobs, none with both its names, are text as one job is, and the reason covers all of them.
    [Theory]
    [InlineData("Frilansande fotograf|2016 – 2020|Fotograferade bröllop.", "Frilansande illustratör|2012 – 2016|Ritade omslag.")]
    [InlineData("Exempelbolaget AB|2016 – 2020", "Provlagret AB|2012 – 2016")]
    [InlineData("Frilansande fotograf|2016 – 2020|Fotograferade bröllop.", "Provlagret AB|2012 – 2016", "Frilansande illustratör|2008 – 2012|Ritade omslag.")]
    public async Task Review_SeveralJobsAndNoneWithBothNames_AreAllTextAndNoneIsCalledMissing(params string[] jobs)
    {
        string[] written = [.. jobs.SelectMany(job => job.Split('|'))];

        var saved = Save(Cv([Contact, ["Arbetslivserfarenhet"], .. jobs.Select(job => job.Split('|')), Education, Skills]));

        saved.Experiences.ShouldBeEmpty();
        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe("Arbetslivserfarenhet");
        section.Entries.Count.ShouldBe(jobs.Length);
        section.Entries.SelectMany(entry => entry.Lines).ShouldBe(written);

        var review = await ReviewAsync(saved);
        ShouldNotBeAssessed(review["B1"], ExperienceIsText + SectionsAndOrder);
        ShouldNotBeAssessed(review["A1"], ExperienceIsText + "mätbarhet kan inte bedömas.");
        ShouldNotBeAssessed(review["A4"], ExperienceIsText + "tidsluckor kan inte bedömas.");
        review["A10"].Verdict.ShouldBe(CriterionVerdict.Pass);
    }

    // ── What is missing is still said to be ─────────────────────────────────────────────

    [Fact]
    public async Task Review_NoEducationAtAll_StillFails()
    {
        var review = await ReviewAsync(Contact, Job, Skills);

        ShouldFail(review["A10"], "Ingen utbildning angiven.");
        ShouldFail(review["B1"], "Saknar kärnsektion(er): utbildning.");
    }

    [Fact]
    public async Task Review_TheJobIsTextAndTheEducationMissing_FailsOnTheEducationAlone()
    {
        var review = await ReviewAsync(Contact, JobAsText, Skills);

        ShouldFail(review["A10"], "Ingen utbildning angiven.");
        ShouldFail(review["B1"], "Saknar kärnsektion(er): utbildning.");
    }

    [Fact]
    public async Task Review_TheEducationIsTextAndTheJobMissing_FailsOnTheJobAlone()
    {
        var review = await ReviewAsync(Contact, EducationAsText, Skills);

        ShouldFail(review["B1"], "Saknar kärnsektion(er): arbetslivserfarenhet.");
        ShouldNotBeAssessed(review["A10"], EducationIsText + "den kan inte bedömas.");
        review["A1"].NotAssessedReason.ShouldBe("Ingen arbetslivserfarenhet att bedöma mätbarhet på.");
    }

    // ── Part of the experience is text ──────────────────────────────────────────────────

    [Fact]
    public async Task Review_AJobWithoutTextBesideOneKeptAsText_DoesNotSayThatTheTextIsMissing()
    {
        var review = await ReviewAsync(
            Contact, ["Arbetslivserfarenhet", "Testledare — Kund Ett AB", "2020 – 2023", "", .. JobAsText[1..]], EducationAsText, Skills);

        ShouldNotBeAssessed(review["A1"], "En del av din erfarenhet är sparad som fritext, så mätbarhet kan inte bedömas säkert.");
        ShouldNotBeAssessed(review["C7"], "En del av din erfarenhet är sparad som fritext, så stavningen kan inte bedömas säkert.");
    }

    // ── Every heading the segmenter reads ───────────────────────────────────────────────

    public static TheoryData<ParsedSectionKind, string> Headings()
    {
        var data = new TheoryData<ParsedSectionKind, string>();
        foreach (var (heading, kind) in CvParsingLexiconFixture.Load().HeadingMap.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (kind is ParsedSectionKind.Experience or ParsedSectionKind.Education)
                data.Add(kind, heading);
        }

        return data;
    }

    // A line of its own, with a colon, in capitals, and with its content on the same line.
    [Theory]
    [MemberData(nameof(Headings))]
    public async Task Review_TextUnderAnyFormOfTheHeading_IsNeverCalledMissing(ParsedSectionKind kind, string heading)
    {
        string[] entry = kind == ParsedSectionKind.Experience ? JobAsText[1..] : EducationAsText[1..];
        string[][] forms =
        [
            [.. Contact, "", heading, .. entry],
            [.. Contact, "", heading + ":", .. entry],
            [.. Contact, "", heading.ToUpperInvariant(), .. entry],
            [.. Contact, "", $"{heading}: {entry[0]}", .. entry[1..]],
        ];

        foreach (var form in forms)
        {
            var saved = Save(string.Join('\n', form));

            // The premise: the kind was read, and holds nothing but text.
            saved.Experiences.ShouldBeEmpty();
            saved.Educations.ShouldBeEmpty();
            saved.Sections.Select(section => section.Heading.ToUpperInvariant()).ShouldBe([heading.ToUpperInvariant()], string.Join('|', form));

            var review = await ReviewAsync(saved);
            var other = kind == ParsedSectionKind.Experience ? "utbildning" : "arbetslivserfarenhet";
            ShouldFail(review["B1"], $"Saknar kärnsektion(er): {other}.");
            review["A10"].Verdict.ShouldBe(
                kind == ParsedSectionKind.Education ? CriterionVerdict.NotAssessed : CriterionVerdict.Fail);
            review["A1"].NotAssessedReason.ShouldBe(kind == ParsedSectionKind.Experience
                ? ExperienceIsText + "mätbarhet kan inte bedömas."
                : "Ingen arbetslivserfarenhet att bedöma mätbarhet på.");
        }
    }

    // With no blank line above it, a heading with its content on the same line is one only by the two entries
    // that follow (ADR 0195 D4). Those have both their names, so it is a third entry that becomes text. The
    // stored heading is the words alone, and they are enough.
    [Theory]
    [MemberData(nameof(Headings))]
    public async Task Review_TextUnderAHeadingReadOnlyByItsContext_IsKnownByTheHeadingAlone(ParsedSectionKind kind, string heading)
    {
        CvHeadingDetector.KindOfHeadingLine(heading, CvParsingLexiconFixture.Load()).ShouldBe(kind);
        if (kind != ParsedSectionKind.Experience)
            return;

        var saved = Save(string.Join('\n',
        [
            .. Contact, $"{heading}: Testledare — Kund Ett AB 2020 – 2023", "Testare — Kund Två AB 2008 – 2010", "", .. JobAsText[1..],
        ]));

        saved.Experiences.ShouldNotBeEmpty();
        saved.Sections.ShouldHaveSingleItem().Heading.ShouldBe(heading);
        (await ReviewAsync(saved))["A4"].NotAssessedReason.ShouldBe(
            "En del av din erfarenhet är sparad som fritext, så tidsluckor kan inte bedömas säkert.");
    }
}
