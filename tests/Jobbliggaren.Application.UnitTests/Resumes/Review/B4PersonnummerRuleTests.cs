using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Review;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Review.CvReviewFixtures;

namespace Jobbliggaren.Application.UnitTests.Resumes.Review;

/// <summary>
/// #1811: B4 says only what its check knows. On the staging arm it reads the outcome the
/// auto-promote gate reads, so the row never passes a parse the gate blocks on a personnummer.
/// On both arms a Pass says that none was found, never that the CV holds none. Synthetic CVs;
/// 811218-9876 is the repository's test number.
/// </summary>
public class B4PersonnummerRuleTests
{
    private static async Task<CvCriterionVerdict> B4Async(CvReviewContext context)
    {
        var engine = new CvReviewEngine(
            RealRubricProvider(), RealClicheLexicon(), RealVerbMapper(), Analyzer(),
            AllCorrectSpellChecker(), RealAllowlist(), RealCvConventionsProvider(), RealParsingLexicon());
        var result = await engine.ReviewAsync(context, RenderProfile.Ats, TestContext.Current.CancellationToken);
        return Verdict(result, "B4");
    }

    private static string Observation(CvCriterionVerdict verdict) =>
        verdict.Evidence.ShouldHaveSingleItem().ShouldBeOfType<StructuralEvidence>().Observation;

    // A parse whose stored scan outcome is older than the scanner: the two-separator form sits in
    // a projected field while the stored outcome is clean. The actor is a scanner widening, as in
    // eec4c31f2 (#665): a parse imported before it keeps its clean stored outcome until it is
    // promoted, discarded or purged (ParsedResumeRetentionJob, at most 90 days). The rows from
    // #665 itself are past that window, so this is the state the next widening leaves behind, not
    // one in the database today. AutoPromoteGateTests.PreWideningParse is the same state on the
    // gate's side.
    private static ParsedResume PreWideningParse(string sourceFileName = "CV_Anna_Andersson.pdf") =>
        Resume(
            experience: [Experience(organization: "Beta AB 811218--9876")],
            sourceFileName: sourceFileName,
            personnummer: sourceFileName.Contains("811218", StringComparison.Ordinal)
                ? PersonnummerScanOutcome.FromMatches([], foundInFileName: true)
                : PersonnummerScanOutcome.None);

    private static bool GateBlocksOnPersonnummer(ParsedResume parsed) =>
        AutoPromoteGate.Evaluate(
                parsed, ResumeLabelResolver.Resolve(nameOverride: null, FakeDateTimeProvider.Default),
                parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .BlockReason == AutoPromoteBlockReason.PersonnummerPresent;

    [Fact]
    public async Task Staging_FailsB4_WhenTheGateBlocksOnAPersonnummerTheStoredScanMissed()
    {
        var parsed = PreWideningParse();
        parsed.Personnummer.Found.ShouldBeFalse("the stored import scan is clean: that is the state under test");
        GateBlocksOnPersonnummer(parsed).ShouldBeTrue("the gate shows \"Filen innehåller ett personnummer\" for this parse");

        var b4 = await B4Async(CvReviewContext.FromParsed(parsed));

        b4.Verdict.ShouldBe(CriterionVerdict.Fail, "B4 must not pass a parse the gate blocks on a personnummer");
        Observation(b4).ShouldBe("Personnummer hittat (1 förekomst(er)). Ta bort före användning (IMY-rekommendation).");
    }

    [Fact]
    public async Task Staging_KeepsTheFileNameNote_WhenTheComposedContentIsFlagged()
    {
        var parsed = PreWideningParse(sourceFileName: "CV_811218-9876.pdf");

        var b4 = await B4Async(CvReviewContext.FromParsed(parsed));

        b4.Verdict.ShouldBe(CriterionVerdict.Fail);
        Observation(b4).ShouldContain("Filnamnet innehåller också ett personnummer.");
    }

    [Fact]
    public async Task Staging_EvidenceNeverCarriesTheNumber()
    {
        var b4 = await B4Async(CvReviewContext.FromParsed(PreWideningParse()));

        Observation(b4).ShouldNotContain("811218");
        Observation(b4).ShouldNotContain("9876");
    }

    [Fact]
    public async Task Staging_PassSaysNoneWasFound_NeverThatNoneExists()
    {
        var parsed = Resume();
        GateBlocksOnPersonnummer(parsed).ShouldBeFalse();

        var b4 = await B4Async(CvReviewContext.FromParsed(parsed));

        b4.Verdict.ShouldBe(CriterionVerdict.Pass);
        Observation(b4).ShouldBe("Inget personnummer hittat i CV-texten.");
    }

    [Fact]
    public async Task Staging_FileNameWarnSaysNoneWasFoundInTheText()
    {
        var parsed = Resume(personnummer: PersonnummerScanOutcome.FromMatches([], foundInFileName: true));

        var b4 = await B4Async(CvReviewContext.FromParsed(parsed));

        b4.Verdict.ShouldBe(CriterionVerdict.Warn);
        Observation(b4).ShouldEndWith("Inget personnummer hittat i själva CV-texten.");
    }

    // A file the reader got no main text from, as the import writes it (CvImportAnalysis).
    private static ParsedResume Unread(ParseFallbackReason reason, PersonnummerScanOutcome? personnummer = null) =>
        WithoutSections(string.Empty, ParseConfidence.Failed(reason), personnummer);

    private static ParsedResume WithoutSections(
        string rawText, ParseConfidence confidence, PersonnummerScanOutcome? personnummer = null) =>
        ParsedResume.Create(
            JobSeekerId.New(), "CV_Anna_Andersson.pdf", "application/pdf", ResumeLanguage.Sv,
            ParsedResumeContent.Empty, rawText, confidence,
            personnummer ?? PersonnummerScanOutcome.None, [], FakeDateTimeProvider.Default).Value;

    // Text without a heading was read, so B4 judges it.
    [Fact]
    public async Task Staging_Passes_WhenTheTextWasReadButHasNoHeadings()
    {
        var parsed = WithoutSections("En rad text utan rubriker.", ParseConfidence.FromSections([]));
        parsed.Confidence.Fallback.ShouldBe(ParseFallbackReason.NoSectionsDetected);

        var b4 = await B4Async(CvReviewContext.FromParsed(parsed));

        b4.Verdict.ShouldBe(CriterionVerdict.Pass);
    }

    [Theory]
    [InlineData(ParseFallbackReason.ScannedImageNoText)]
    [InlineData(ParseFallbackReason.ExtractionFailed)]
    public async Task Staging_IsNotAssessed_WhenTheMainTextWasNeverRead(ParseFallbackReason reason)
    {
        var b4 = await B4Async(CvReviewContext.FromParsed(Unread(reason)));

        b4.Verdict.ShouldBe(CriterionVerdict.NotAssessed);
        b4.NotAssessedKind.ShouldBe(NotAssessedKind.InsufficientData);
        b4.NotAssessedReason.ShouldBe("CV:ts huvudtext kunde inte läsas, så den är inte kontrollerad.");
    }

    // #2556: the number may stand in a property and not in the text.
    [Fact]
    public async Task Staging_ANumberInTheFileAndInItsName_IsSaidToStandInTheFile()
    {
        var both = PersonnummerScanOutcome.FromMatches(PersonnummerScanner.Scan("811218-9876"), true, foundOutsideText: true);

        var b4 = await B4Async(CvReviewContext.FromParsed(Resume(personnummer: both)));

        Observation(b4).ShouldBe(
            "Personnummer hittat (1 förekomst(er)) i filen. Ta bort före användning (IMY-rekommendation). Filnamnet innehåller också ett personnummer. Byt filnamn.");
    }

    // The header of a Word file whose main text is empty is scanned (#1810).
    [Fact]
    public async Task Staging_StillFails_WhenTheMainTextWasNeverReadAndAPersonnummerWasFound()
    {
        var found = PersonnummerScanOutcome.FromMatches(PersonnummerScanner.Scan("811218-9876"));

        var b4 = await B4Async(CvReviewContext.FromParsed(Unread(ParseFallbackReason.ExtractionFailed, found)));

        b4.Verdict.ShouldBe(CriterionVerdict.Fail);
    }

    [Fact]
    public async Task Staging_FileNameWarnDoesNotSayTheTextIsClean_WhenItWasNeverRead()
    {
        var fileName = PersonnummerScanOutcome.FromMatches([], foundInFileName: true);

        var b4 = await B4Async(CvReviewContext.FromParsed(Unread(ParseFallbackReason.ScannedImageNoText, fileName)));

        b4.Verdict.ShouldBe(CriterionVerdict.Warn);
        Observation(b4).ShouldEndWith("CV:ts huvudtext kunde inte läsas, så den är inte kontrollerad.");
    }

    // #2556: a CV whose text was read, with a page or a part the reader got nothing from.
    private static ParsedResume PartlyRead(UnreadParts unread, PersonnummerScanOutcome? personnummer = null) =>
        Resume(confidence: ConfidentConfidence() with { Unread = unread }, personnummer: personnummer);

    public static TheoryData<int[], bool, string> UnreadPartTexts => new()
    {
        { [2], false, "Sida 2 i filen kunde inte läsas och är inte kontrollerad." },
        { [2, 3], false, "Sidorna 2 och 3 i filen kunde inte läsas och är inte kontrollerade." },
        { [2, 3, 5], false, "Sidorna 2, 3 och 5 i filen kunde inte läsas och är inte kontrollerade." },
        { [2], true, "Sida 2 och en annan del av filen kunde inte läsas och är inte kontrollerade." },
        { [2, 3], true, "Sidorna 2 och 3 samt en annan del av filen kunde inte läsas och är inte kontrollerade." },
        { [], true, "En del av filen kunde inte läsas och är inte kontrollerad." },
    };

    [Theory]
    [MemberData(nameof(UnreadPartTexts))]
    public async Task Staging_IsNotAssessedAndNamesThePart_WhenAPartWasNeverRead(int[] pages, bool otherPart, string reason)
    {
        var b4 = await B4Async(CvReviewContext.FromParsed(PartlyRead(new UnreadParts(pages, otherPart))));

        b4.Verdict.ShouldBe(CriterionVerdict.NotAssessed);
        b4.NotAssessedKind.ShouldBe(NotAssessedKind.InsufficientData);
        b4.NotAssessedReason.ShouldBe(reason);
    }

    [Fact]
    public async Task Staging_StillFails_WhenAPartWasNeverReadAndAPersonnummerWasFound()
    {
        var found = PersonnummerScanOutcome.FromMatches(PersonnummerScanner.Scan("811218-9876"));

        var b4 = await B4Async(CvReviewContext.FromParsed(PartlyRead(new UnreadParts([2], false), found)));

        b4.Verdict.ShouldBe(CriterionVerdict.Fail);
    }

    [Fact]
    public async Task Staging_FileNameWarnDoesNotSayTheTextIsClean_WhenAPartWasNeverRead()
    {
        var fileName = PersonnummerScanOutcome.FromMatches([], foundInFileName: true);

        var b4 = await B4Async(CvReviewContext.FromParsed(PartlyRead(new UnreadParts([2], false), fileName)));

        b4.Verdict.ShouldBe(CriterionVerdict.Warn);
        Observation(b4).ShouldEndWith("Sida 2 i filen kunde inte läsas och är inte kontrollerad.");
    }

    [Fact]
    public async Task Canonical_PassSaysNoneWasFound_NeverThatNoneExists()
    {
        var parsed = Resume();
        var resume = AutoPromoteGate
            .Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume;
        var content = resume.MasterVersion.Content;

        var b4 = await B4Async(
            CvReviewContext.FromCanonical(content, ResumeContentLinearizer.Linearize(content), resume.Language));

        b4.Verdict.ShouldBe(CriterionVerdict.Pass);
        Observation(b4).ShouldBe("Inget personnummer hittat i CV-texten. Innehållet kontrolleras vid varje sparning.");
    }

    // ── AutoPromoteGate.PersonnummerOutcome: the one outcome both readers share ──────────

    [Fact]
    public void PersonnummerOutcome_IsTheStoredOutcome_WhenTheImportScanFlagged()
    {
        var stored = PersonnummerScanOutcome.FromMatches(
            PersonnummerScanner.Scan("Pnr 811218-9876 och igen 811218-9876."));
        var parsed = Resume(personnummer: stored);

        AutoPromoteGate.PersonnummerOutcome(parsed).ShouldBeSameAs(parsed.Personnummer);
        parsed.Personnummer.Count.ShouldBe(2);
    }

    [Fact]
    public void PersonnummerOutcome_IsTodaysScanOfTheComposedContent_WhenTheStoredOutcomeIsClean()
    {
        var outcome = AutoPromoteGate.PersonnummerOutcome(PreWideningParse(sourceFileName: "CV_811218-9876.pdf"));

        outcome.Found.ShouldBeTrue();
        outcome.Count.ShouldBe(1);
        outcome.FoundInFileName.ShouldBeTrue("the stored file-name flag is carried through");
    }

    [Fact]
    public void PersonnummerOutcome_IsTheStoredOutcome_WhenNeitherScanFlags()
    {
        var parsed = Resume(personnummer: PersonnummerScanOutcome.FromMatches([], foundInFileName: true));

        AutoPromoteGate.PersonnummerOutcome(parsed).ShouldBeSameAs(parsed.Personnummer);
    }

    [Fact]
    public void PersonnummerOutcome_AgreesWithTheGate_OnEveryArtifactArm()
    {
        ParsedResume[] parses =
        [
            Resume(),
            PreWideningParse(),
            Resume(personnummer: PersonnummerScanOutcome.FromMatches(PersonnummerScanner.Scan("Pnr 811218-9876."))),
            Resume(personnummer: PersonnummerScanOutcome.FromMatches([], foundInFileName: true)),
        ];

        foreach (var parsed in parses)
        {
            AutoPromoteGate.PersonnummerOutcome(parsed).Found.ShouldBe(GateBlocksOnPersonnummer(parsed));
        }
    }
}
