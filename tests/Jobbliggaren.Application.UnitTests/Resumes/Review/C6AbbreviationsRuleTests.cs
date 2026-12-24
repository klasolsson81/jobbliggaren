using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Review;
using NSubstitute;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Review.CvReviewFixtures;

namespace Jobbliggaren.Application.UnitTests.Resumes.Review;

/// <summary>
/// C6 "Förkortningar förklarade" through the real <see cref="CvReviewEngine"/> and the real rubric
/// (#2089): an acronym counts as explained only when a parenthesis beside it pairs it with its own
/// long form, and the evidence of every branch is true for the text it judges. The acronyms every
/// reader knows, and the parts of a name written with a full stop, are not counted (#2466).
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

    // The real rubric with another list on C6, so a test can tell data from code.
    private static IRubricProvider RubricWithExemptTerms(IReadOnlyList<string>? terms)
    {
        var real = RealRubricProvider().GetRubric();
        var patched = real.Criteria
            .Select(c => c.Id == "C6" ? c with { ExemptTerms = terms } : c)
            .ToList();

        var provider = Substitute.For<IRubricProvider>();
        provider.GetRubric().Returns(real with { Criteria = patched });
        return provider;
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
    [InlineData("Samordnade systematiskt arbetsmiljöarbete (SAM) på två enheter.")]
    [InlineData("Arbetade enligt LSS (lagen om stöd och service till vissa funktionshindrade).")]
    [InlineData("Tolkade EKG (elektrokardiogram) dagligen.")]
    [InlineData("Ansvarade för BI (business intelligence).")]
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
    [InlineData("Arbetade enligt LSS (heltid).", "LSS")]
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
        // A two-letter acronym is paired with at most four words. "underlag" stands further away
        // than that, so it does not supply the U of UX.
        var c6 = await C6Async("Skrev underlag, text för vår nya exportgrupp (UX).");

        Quotes(c6).ShouldBe(["UX"]);
    }

    [Fact]
    public async Task C6_StaysFast_OnALongChainOfJoinedAcronyms()
    {
        // CV text is user input: a chain without a parenthesis must not be scanned again from
        // each of its parts.
        var chain = string.Join('/', Enumerable.Repeat("QZ", 150_000));
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var c6 = await C6Async($"Arbetade med {chain} dagligen.");

        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
        Quotes(c6).ShouldBe(["QZ"]);
    }

    [Fact]
    public async Task Residual_AWordThatHappensToHoldTheLetters_ExcusesTheAcronym()
    {
        // "bildarkiv" begins with B and holds an i, which is all the method asks of a long form.
        var c6 = await C6Async("Skötte BI (bildarkiv).");

        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>()
            .Observation.ShouldBe("1 förkortning hittades, och den är utskriven intill.");
    }

    // ---------------------------------------------------------------
    // Acronyms every reader knows, and names written with a full stop (#2466)
    // ---------------------------------------------------------------

    [Fact]
    public async Task C6_ShouldCiteOnlyTheTradeAcronym_WhenTheRestAreGenerallyKnownOrPartOfAName()
    {
        // The five the review cited on a real CV before this: AI, NET (out of ".NET"), LLM, GDPR, VD.
        var c6 = await C6Async("Byggde AI-stöd i .NET med LLM, enligt GDPR, och rapporterade till VD.");

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        Quotes(c6).ShouldBe(["LLM"]);
        Notes(c6).ShouldBe(
        [
            "1 förkortning är inte utskriven, gränsen är 2. " +
            "Allmänt kända förkortningar, som AI och GDPR, räknas inte.",
        ]);
    }

    [Theory]
    [InlineData("Byggde tjänster i .NET och ASP.NET.")]
    [InlineData("Skrev gränssnitt i Node.JS och Vue.JS.")]
    [InlineData("Utvecklade i ASP.NET, VB.NET och ADO.NET.")]
    public async Task C6_ShouldNotReadTheParts_OfANameWrittenWithAFullStop(string profile)
    {
        var c6 = await C6Async(profile);

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>()
            .Observation.ShouldBe("Inga förkortningar med 2 till 5 versaler hittades i texten.");
    }

    [Fact]
    public async Task C6_ShouldStillCiteAnAcronym_ThatEndsASentence()
    {
        // A full stop that ends the sentence does not make the word before it part of a name.
        var c6 = await C6Async("Byggde ett publikt API. Skötte sedan ett CRM.");

        Quotes(c6).ShouldBe(["API", "CRM"]);
    }

    [Fact]
    public async Task C6_ShouldWarnOnTheTradeAcronymsAlone_WhenGenerallyKnownOnesStandBeside()
    {
        // Three trade acronyms are over the bound of 2. Five more that every reader knows change
        // neither the count nor the citations. The row of a Warn shows the pass criterion, which
        // says they are not counted, so the note does not repeat it.
        var c6 = await C6Async("Som VD i ett AB inom EU skötte jag IT och HR med API, SDK och CRM.");

        c6.Verdict.ShouldBe(CriterionVerdict.Warn);
        Quotes(c6).ShouldBe(["API", "SDK", "CRM"]);
        Notes(c6).ShouldBe(
            ["3 förkortningar är inte utskrivna. Skriv ut dem första gången.", null, null]);
    }

    [Fact]
    public async Task C6_ShouldPass_WhenGenerallyKnownAcronymsAloneWouldHaveBeenOverTheBound()
    {
        var c6 = await C6Async("Som VD i ett AB inom EU skötte jag IT och HR.");

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>().Observation.ShouldBe(
            "Bara allmänt kända förkortningar hittades, som VD och AB. De behöver inte skrivas ut.");
    }

    [Fact]
    public async Task C6_ShouldNameTheOne_WhenASingleGenerallyKnownAcronymIsAllItFound()
    {
        var c6 = await C6Async("Var VD i ett mindre bolag, och VD igen i ett större.");

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>().Observation.ShouldBe(
            "Bara en allmänt känd förkortning hittades, VD. Den behöver inte skrivas ut.");
    }

    [Fact]
    public async Task C6_ShouldSayWhatItDidNotCount_WhenEveryCountedAcronymIsWrittenOut()
    {
        var c6 = await C6Async("Följde upp Key Performance Indicators (KPI) åt VD.");

        c6.Verdict.ShouldBe(CriterionVerdict.Pass);
        c6.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>().Observation.ShouldBe(
            "1 förkortning hittades, och den är utskriven intill. " +
            "Allmänt kända förkortningar, som VD, räknas inte.");
    }

    [Theory]
    // The list holds whole acronyms: a longer one that begins with a listed one still counts.
    [InlineData("Arbetade med ITIL dagligen.", "ITIL")]
    [InlineData("Arbetade med HRM dagligen.", "HRM")]
    public async Task C6_ShouldStillCount_AnAcronymTheListDoesNotHoldAsAWhole(string profile, string acronym)
    {
        var c6 = await C6Async(profile);

        Quotes(c6).ShouldBe([acronym]);
    }

    [Fact]
    public async Task C6_ShouldReadItsListFromTheRubric_AndNotFromTheCode()
    {
        // The same text under a rubric whose list holds LLM instead: the verdict follows the data.
        var c6 = await C6Async(
            "Byggde stöd med LLM och rapporterade till VD.", RubricWithExemptTerms(["LLM"]));

        Quotes(c6).ShouldBe(["VD"]);
        Notes(c6).ShouldBe(
        [
            "1 förkortning är inte utskriven, gränsen är 2. " +
            "Allmänt kända förkortningar, som LLM, räknas inte.",
        ]);
    }

    [Fact]
    public async Task C6_ShouldFailLoud_WhenTheRubricCarriesNoList()
    {
        // A rubric and a rule that have drifted apart must not review as if nothing were exempt.
        var act = () => C6Async("Arbetade med API.", RubricWithExemptTerms(null));

        (await act.ShouldThrowAsync<InvalidOperationException>()).Message.ShouldContain("exemptTerms");
    }
}
