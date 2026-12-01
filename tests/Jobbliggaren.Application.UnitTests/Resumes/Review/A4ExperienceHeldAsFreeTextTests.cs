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
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Review;

// #2357 (senior-cto-advisor R6; dotnet-architect's seam, 2026-12-01): when a saved CV holds part of the
// user's experience as free text under an Experience heading, A4 does not assert a gap, or "one dated
// role", that the free text may refute. Every CV goes the real way: segmenter → automatic save →
// linearizer → FromCanonical → engine. Synthetic throughout.
public class A4ExperienceHeldAsFreeTextTests
{
    private const string Reason = "En del av din erfarenhet är sparad som fritext, så tidsluckor kan inte bedömas säkert.";

    private static readonly string[] Newest = ["Testledare — Kund Ett AB", "2020 – 2023", "Ledde testarbetet för 12 releaser."];
    private static readonly string[] Oldest = ["Testare — Kund Två AB", "2014 – 2016", "Skrev 300 testfall i Selenium."];

    // The middle job without an employer: the save keeps it word for word under the heading.
    private static readonly string[] MovedMiddle = ["Frilansande fotograf", "2016 – 2020"];
    private static readonly string[] StructuredMiddle = ["Fotograf — Studio Exempel AB", "2016 – 2020"];

    private static string Cv(string heading, params string[][] jobs) =>
        string.Join('\n', [
            "Testa Testsson", "testa@example.com", "070-000 00 00", "Göteborg", "",
            heading, "", .. jobs.SelectMany(job => (string[])[.. job, ""]),
            "Utbildning", "", "Civilingenjör — Exempeluniversitetet", "2009 – 2014", "",
            "Kompetenser", "C#, Selenium, PostgreSQL"]);

    private static string WithProjects(string cv) => cv + "\n\nProjekt\nKassasystem för en påhittad butik.";

    private static ParsedResume Import(string text)
    {
        var result = CvParsingLexiconFixture.Segmenter().Segment(text);
        return ParsedResume.Create(
            JobSeekerId.New(), "cv.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, text, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;
    }

    private static CvReviewContext Canonical(string text)
    {
        var parsed = Import(text);
        var resume = AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume;
        var content = resume.MasterVersion.Content;
        return CvReviewContext.FromCanonical(content, ResumeContentLinearizer.Linearize(content), resume.Language);
    }

    private static ValueTask<CvReviewResult> ReviewAsync(CvReviewContext context)
    {
        var engine = new Infrastructure.Resumes.Review.CvReviewEngine(
            CvReviewFixtures.RealRubricProvider(), CvReviewFixtures.RealClicheLexicon(),
            CvReviewFixtures.RealVerbMapper(),
            new Infrastructure.TextAnalysis.LocalTextAnalyzer(new Infrastructure.TextAnalysis.SnowballStemmer()),
            new Infrastructure.TextAnalysis.HunspellSpellChecker(), CvReviewFixtures.RealAllowlist(),
            CvReviewFixtures.RealCvConventionsProvider(), CvReviewFixtures.RealParsingLexicon());
        return engine.ReviewAsync(context, RenderProfile.Ats, TestContext.Current.CancellationToken);
    }

    private static async Task<CvCriterionVerdict> A4Of(CvReviewContext context) =>
        CvReviewFixtures.Verdict(await ReviewAsync(context), "A4");

    private static void ShouldAbstain(CvCriterionVerdict a4)
    {
        a4.Verdict.ShouldBe(CriterionVerdict.NotAssessed);
        a4.NotAssessedKind.ShouldBe(NotAssessedKind.InsufficientData);
        a4.NotAssessedReason.ShouldBe(Reason);
    }

    [Fact]
    public async Task A4_AGapAMovedJobMayCover_Abstains()
    {
        ShouldAbstain(await A4Of(Canonical(Cv("Arbetslivserfarenhet", Newest, MovedMiddle, Oldest))));
    }

    [Fact]
    public async Task A4_TheSameCvWithTheMiddleJobStructured_StillPasses()
    {
        (await A4Of(Canonical(Cv("Arbetslivserfarenhet", Newest, StructuredMiddle, Oldest))))
            .Verdict.ShouldBe(CriterionVerdict.Pass);
    }

    [Fact]
    public async Task Review_AMovedMiddleJob_DiffersFromTheStructuredControlOnlyInA4()
    {
        // senior-cto-advisor R6, "Other criteria": the free text reaches no criterion but A4.
        var moved = await ReviewAsync(Canonical(Cv("Arbetslivserfarenhet", Newest, MovedMiddle, Oldest)));
        var control = await ReviewAsync(Canonical(Cv("Arbetslivserfarenhet", Newest, StructuredMiddle, Oldest)));

        moved.Verdicts.Select(v => v.CriterionId).ShouldBe(control.Verdicts.Select(v => v.CriterionId));
        moved.Verdicts.Zip(control.Verdicts)
            .Where(pair => pair.First.Verdict != pair.Second.Verdict)
            .Select(pair => pair.First.CriterionId)
            .ShouldBe(["A4"]);
    }

    [Fact]
    public async Task A4_TheSameGapWithNoFreeText_StillWarns()
    {
        var a4 = await A4Of(Canonical(Cv("Arbetslivserfarenhet", Newest, Oldest)));

        a4.Verdict.ShouldBe(CriterionVerdict.Warn);
    }

    [Fact]
    public async Task A4_TheSameGapBesideAFreeSectionOfAnotherKind_StillWarns()
    {
        // The heading's kind decides, not that some free section exists.
        (await A4Of(Canonical(WithProjects(Cv("Arbetslivserfarenhet", Newest, Oldest)))))
            .Verdict.ShouldBe(CriterionVerdict.Warn);
    }

    [Fact]
    public async Task A4_AGapBesideAnIntroKeptUnderTheExperienceHeading_Abstains_AcceptedAndKnown()
    {
        // #2347 already keeps an intro word for word under the Experience heading. A4 cannot tell it
        // from a moved job, so it abstains a little more often than strictly needed — the honest way.
        ShouldAbstain(await A4Of(Canonical(Cv("Arbetslivserfarenhet",
            ["Uppdragen nedan är ett urval av mina anställningar."], Newest, Oldest))));
    }

    [Fact]
    public async Task A4_OneDatedRoleBesideAnIntroUnderTheExperienceHeading_Abstains_AcceptedAndKnown()
    {
        // The intro case above, with one dated role instead of a gap: A4 cannot tell the intro from a
        // moved job here either (dotnet-architect, post-code pass 2026-12-01).
        ShouldAbstain(await A4Of(Canonical(Cv("Arbetslivserfarenhet",
            ["Uppdragen nedan är ett urval av mina anställningar."], Newest))));
    }

    [Fact]
    public async Task A4_AMovedJobUnderAnEnglishExperienceHeading_Abstains()
    {
        ShouldAbstain(await A4Of(Canonical(Cv("Work experience", Newest, MovedMiddle, Oldest))));
    }

    [Fact]
    public async Task A4_NoGapAndAMovedJob_StillPasses()
    {
        (await A4Of(Canonical(Cv("Arbetslivserfarenhet", Newest, StructuredMiddle, Oldest,
            ["Frilansande illustratör", "2012 – 2014"])))).Verdict.ShouldBe(CriterionVerdict.Pass);
    }

    [Fact]
    public async Task A4_OneDatedRoleBesideAMovedJob_Abstains_TheRoleCountIsAnAbsenceTheFreeTextMayRefute()
    {
        // Measured 2026-12-01 before the change: Pass, "En daterad roll; inga tidsluckor att bedöma."
        ShouldAbstain(await A4Of(Canonical(Cv("Arbetslivserfarenhet", Newest, MovedMiddle))));
    }

    [Fact]
    public async Task A4_OneDatedRoleWithNoFreeText_StillPasses()
    {
        (await A4Of(Canonical(Cv("Arbetslivserfarenhet", Newest)))).Verdict.ShouldBe(CriterionVerdict.Pass);
    }

    [Fact]
    public async Task A4_AnUnparseablePeriodAndAMovedJobAndAGap_KeepsTheUnparseablePeriodsReason()
    {
        // #493 part 2 comes first and keeps its own words: they name something the user can fix.
        var a4 = await A4Of(Canonical(Cv("Arbetslivserfarenhet", Newest, MovedMiddle, Oldest,
            ["Volontär — Fiktiva Hjälpföreningen"])));

        a4.Verdict.ShouldBe(CriterionVerdict.NotAssessed);
        a4.NotAssessedReason.ShouldBe("Någon period kunde inte tolkas till datum, så tidsluckor kan inte bedömas säkert.");
    }

    [Fact]
    public async Task A4_OnTheStagingArm_TheIntroCaseStillWarns_AcceptedAndKnown()
    {
        // The staging review reads the parse before anything moves and carries no free-section
        // geometry, so the intro case warns there and abstains on the saved CV.
        var parsed = Import(Cv("Arbetslivserfarenhet", ["Uppdragen nedan är ett urval av mina anställningar."], Newest, Oldest));

        (await A4Of(CvReviewContext.FromParsed(parsed))).Verdict.ShouldBe(CriterionVerdict.Warn);
    }

    // ── The seam ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void FromCanonical_CarriesTheLinearizersFreeSectionSpans_AndFromParsedCarriesNone()
    {
        var text = Cv("Arbetslivserfarenhet", Newest, MovedMiddle, Oldest);
        var parsed = Import(text);
        var content = AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;
        var linearized = ResumeContentLinearizer.Linearize(content);

        CvReviewContext.FromCanonical(content, linearized, ResumeLanguage.Sv).FreeSectionSpans
            .ShouldBe(linearized.Sections.Where(s => s.Kind == LinearSectionKind.Custom).ToList());
        CvReviewContext.FromParsed(parsed).FreeSectionSpans.ShouldBeNull();
    }

    [Theory]
    [InlineData("Arbetslivserfarenhet", ParsedSectionKind.Experience)]
    [InlineData("ARBETSLIVSERFARENHET", ParsedSectionKind.Experience)]
    [InlineData("Work experience", ParsedSectionKind.Experience)]
    [InlineData("Erfarenhet:", ParsedSectionKind.Experience)]
    [InlineData("Erfarenhet: Lärare", ParsedSectionKind.Experience)]
    [InlineData("Utbildning", ParsedSectionKind.Education)]
    [InlineData("Projekt", null)]
    [InlineData("Byggde en betaltjänst.", null)]
    public void KindOfHeadingLine_ALine_ReadsTheKindDetectReads(string line, ParsedSectionKind? expected)
    {
        var lexicon = CvParsingLexiconFixture.Load();

        CvHeadingDetector.KindOfHeadingLine(line, lexicon).ShouldBe(expected);
        CvHeadingDetector.Detect([line], lexicon).Headings.SingleOrDefault().Kind.ShouldBe(expected);
    }
}
