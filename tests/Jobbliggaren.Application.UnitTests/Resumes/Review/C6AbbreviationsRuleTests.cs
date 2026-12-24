using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Review;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Review.CvReviewFixtures;

namespace Jobbliggaren.Application.UnitTests.Resumes.Review;

/// <summary>
/// C6 "Förkortningar förklarade" through the real <see cref="CvReviewEngine"/> and the real rubric
/// (#2089): an acronym counts as explained only when a parenthesis beside it pairs it with its own
/// long form, and the evidence of every branch is true for the text it judges.
/// </summary>
public class C6AbbreviationsRuleTests
{
    private static async Task<CvCriterionVerdict> C6Async(string profile, IRubricProvider? rubric = null)
    {
        var engine = new CvReviewEngine(rubric ?? RealRubricProvider(), RealClicheLexicon(), RealVerbMapper(),
            Analyzer(), AllCorrectSpellChecker(), RealAllowlist(), RealCvConventionsProvider(), RealParsingLexicon());

        // An entry without acronyms, so the profile alone decides.
        var resume = Resume(profile: profile, experience:
        [
            Experience(title: "Utvecklare", organization: "Firman", period: "2021 – 2024",
                bullets: ["Byggde och förbättrade interna flöden."]),
        ]);

        var result = await engine.ReviewAsync(
            CvReviewContext.FromParsed(resume), RenderProfile.Ats, TestContext.Current.CancellationToken);
        return Verdict(result, "C6");
    }

    private static List<string> Quotes(CvCriterionVerdict verdict) =>
        verdict.Evidence.Select(e => e.ShouldBeOfType<TextSpanEvidence>().Span.Quote).ToList();

    private static List<string?> Notes(CvCriterionVerdict verdict) =>
        verdict.Evidence.Select(e => e.ShouldBeOfType<TextSpanEvidence>().Note).ToList();

    [Fact]
    public async Task C6_ShouldWarnCitingEveryAcronym_WhenAnUnrelatedParenthesisStandsInTheText()
    {
        var c6 = await C6Async("Konsult (heltid) med ansvar för API, SDK, CRM och åter API.");

        c6.Verdict.ShouldBe(CriterionVerdict.Warn);
        Quotes(c6).ShouldBe(["API", "SDK", "CRM"]);
        Notes(c6).ShouldBe(
            ["3 förkortningar är inte utskrivna. Skriv ut dem första gången.", null, null]);
    }

    [Fact]
    public async Task C6_ShouldSayHowManyAreShown_WhenTheListIsCut()
    {
        var acronyms = Enumerable.Range(0, 12).Select(i => $"QZ{(char)('A' + i)}").ToArray();

        var c6 = await C6Async($"Arbetade med {string.Join(", ", acronyms)}.");

        c6.Verdict.ShouldBe(CriterionVerdict.Warn);
        Quotes(c6).ShouldBe(acronyms.Take(10));
        Notes(c6)[0].ShouldBe(
            "12 förkortningar är inte utskrivna. De 10 första visas här. Skriv ut dem första gången.");
    }

    [Theory]
    [InlineData("Följde upp Key Performance Indicators (KPI) varje vecka.")]
    [InlineData("Följde upp KPI (Key Performance Indicator) varje vecka.")]
    [InlineData("Följde upp KPI:er (key performance indicators) varje vecka.")]
    [InlineData("Var verkställande direktör (VD) i ett mindre bolag.")]
    [InlineData("Arbetade enligt LSS (lagen om stöd och service till vissa funktionshindrade).")]
    [InlineData("Tolkade EKG (elektrokardiogram) dagligen.")]
    [InlineData("Ansvarade för IT (informationsteknik).")]
    [InlineData("Skrev XML (Extensible Markup Language).")]
    [InlineData("Arbetade med UX (User Experience).")]
    public async Task C6_ShouldPassSayingItIsWrittenOut_WhenTheLongFormStandsBeside(string profile)
    {
        var c6 = await C6Async(profile);

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>()
            .Observation.ShouldBe("1 förkortning hittades, och den är utskriven intill.");
    }

    [Fact]
    public async Task C6_ShouldTreatAPairAsWrittenOut_WhenBothLongFormsStandBeside()
    {
        var c6 = await C6Async("Satte upp Continuous Integration och Continuous Delivery (CI/CD). Skötte CI och CD.");

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>()
            .Observation.ShouldBe("2 förkortningar hittades, och alla är utskrivna intill.");
    }

    [Theory]
    [InlineData("Anställd i Firman AB (heltid).", "AB")]
    [InlineData("Skötte CRM (Salesforce) för kunderna.", "CRM")]
    [InlineData("Skrev SQL (Microsoft SQL Server Queries and Language).", "SQL")]
    [InlineData("Läste vid KTH (2019).", "KTH")]
    [InlineData("Deltog i möten. (KPI)", "KPI")]
    public async Task C6_ShouldCiteTheAcronym_WhenTheParenthesisIsNotItsLongForm(string profile, string acronym)
    {
        var c6 = await C6Async(profile);

        c6.Verdict.ShouldBe(CriterionVerdict.Pass, "one acronym is within the rubric's bound of 2.");
        Quotes(c6).ShouldBe([acronym]);
        Notes(c6).ShouldBe(["1 förkortning är inte utskriven, gränsen är 2."]);
    }

    [Fact]
    public async Task C6_ShouldExcuseOnlyTheAcronymThatIsWrittenOut()
    {
        var c6 = await C6Async("Följde upp Key Performance Indicators (KPI) i CRM och ERP.");

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        Quotes(c6).ShouldBe(["CRM", "ERP"]);
        Notes(c6).ShouldBe(["2 förkortningar är inte utskrivna, gränsen är 2.", null]);
    }

    [Fact]
    public async Task C6_ShouldClaimOnlyWhatItLookedFor_WhenNoAcronymIsFound()
    {
        var c6 = await C6Async("Arbetade i butik (deltid) med kassa och varor.");

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>()
            .Observation.ShouldBe("Inga förkortningar med 2 till 5 versaler hittades i texten.");
    }

    [Theory]
    // A translation or synonym does not hold the acronym's letters.
    [InlineData("Följde upp KPI (nyckeltal) varje vecka.")]
    // The long form stands without a parenthesis.
    [InlineData("Följde upp KPI, Key Performance Indicator, varje vecka.")]
    // The parenthesis holds more than the acronym.
    [InlineData("Följde upp Key Performance Indicators (KPI, nyckeltal) varje vecka.")]
    public async Task Residual_AnExplanationTheRuleDoesNotRecognise_IsCitedAsNotWrittenOut(string profile)
    {
        var c6 = await C6Async(profile);

        c6.Verdict.ShouldBe(CriterionVerdict.Pass, "one acronym is within the rubric's bound of 2.");
        Quotes(c6).ShouldBe(["KPI"]);
    }

    [Fact]
    public async Task C6_ShouldLookForTheLongForm_OnlyInTheWordsNearestTheParenthesis()
    {
        // A two-letter acronym is paired with at most four words. "analys" and "budget" stand
        // further away than that, so they do not supply the letters of AB.
        var c6 = await C6Async("Skrev analys, budget för vår nya kundgrupp (AB).");

        Quotes(c6).ShouldBe(["AB"]);
    }

    [Fact]
    public async Task C6_StaysFast_OnALongChainOfJoinedAcronyms()
    {
        // CV text is user input: a chain without a parenthesis must not be scanned again from
        // each of its parts.
        var chain = string.Join('/', Enumerable.Repeat("AB", 150_000));
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var c6 = await C6Async($"Arbetade med {chain} dagligen.");

        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
        Quotes(c6).ShouldBe(["AB"]);
    }

    [Fact]
    public async Task Residual_AWordThatHappensToHoldTheLetters_ExcusesTheAcronym()
    {
        // "arbetsledare" begins with A and holds a b, which is all the method asks of a long form.
        var c6 = await C6Async("Anställd i Firman AB (arbetsledare).");

        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>()
            .Observation.ShouldBe("1 förkortning hittades, och den är utskriven intill.");
    }
}
