using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Infrastructure.Resumes.Review;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Review.CvReviewFixtures;

namespace Jobbliggaren.Application.UnitTests.Resumes.Review;

/// <summary>
/// #2535: what one review reads is bounded (<see cref="CvReviewLimits"/>), a criterion that meets a
/// limit says "Ej bedömt" and why, and a cancelled request stops the work.
/// </summary>
public class CvReviewLimitsTests
{
    // The criteria that judge the file, or an outcome stored at import, and never the CV's text.
    private static readonly string[] FileCriteria = ["B2", "B4", "B8", "D1", "D3", "D9", "E2"];

    private static CvReviewEngine EngineWith(ISpellChecker checker) =>
        new(RealRubricProvider(), RealClicheLexicon(), RealVerbMapper(), Analyzer(), checker,
            RealAllowlist(), RealCvConventionsProvider(), RealParsingLexicon());

    // An uploaded CV whose text is exactly this long. The filler is ordinary short words.
    private static CvReviewContext UploadedCv(int length)
    {
        const string start = "Anna Andersson\n\nArbetslivserfarenhet\nLedde teamet om 8 personer.\n";
        const string filler = "och det är bra ";
        var text = start + string.Concat(Enumerable.Repeat(filler, (length / filler.Length) + 1));
        return CvReviewContext.FromParsed(Resume(rawText: text[..length]));
    }

    private static CvReviewContext SavedCv(int length)
    {
        var bare = Linearize("a").Text.Length - 1;
        var summary = string.Concat(Enumerable.Repeat("bra ", (length / 4) + 1))[..(length - bare - 1)] + "a";
        var content = Content(summary);
        var linearized = ResumeContentLinearizer.Linearize(content);
        return CvReviewContext.FromCanonical(content, linearized, ResumeLanguage.Sv);

        static ResumeContent Content(string text) => new(
            new PersonalInfo("Anna Andersson", "anna@example.com", null, "Stockholm"),
            experiences: [], educations: [], skills: [], summary: text,
            languages: [], skillGroups: [], sections: []);

        static LinearizedResume Linearize(string text) => ResumeContentLinearizer.Linearize(Content(text));
    }

    private static async Task<CvReviewResult> ReviewAsync(
        CvReviewContext context, RenderProfile profile = RenderProfile.Visual, ISpellChecker? checker = null) =>
        await EngineWith(checker ?? AllCorrectSpellChecker())
            .ReviewAsync(context, profile, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Review_ShouldJudgeTheText_WhenItIsExactlyAsLongAsTheLimit(bool saved)
    {
        var context = saved ? SavedCv(CvReviewLimits.MaxTextLength) : UploadedCv(CvReviewLimits.MaxTextLength);
        context.LinearText.Length.ShouldBe(CvReviewLimits.MaxTextLength);

        var result = await ReviewAsync(context);

        result.Verdicts.ShouldAllBe(v => v.NotAssessedKind != NotAssessedKind.BeyondLimit);
        VerdictOf(result, "C7").ShouldBe(CriterionVerdict.Pass);
    }

    [Theory]
    [InlineData(false, RenderProfile.Ats)]
    [InlineData(false, RenderProfile.Visual)]
    [InlineData(true, RenderProfile.Ats)]
    [InlineData(true, RenderProfile.Visual)]
    public async Task Review_ShouldNotJudgeAnyPartOfTheText_WhenItIsOneCharacterOverTheLimit(
        bool saved, RenderProfile profile)
    {
        const int length = CvReviewLimits.MaxTextLength + 1;
        var context = saved ? SavedCv(length) : UploadedCv(length);
        context.LinearText.Length.ShouldBe(length);

        var result = await ReviewAsync(context, profile);

        // Every criterion a rule judges is either about the file or says that the text is too long.
        var ruled = CvReviewEngine.BuildRules().Select(r => r.CriterionId).Except(FileCriteria).ToHashSet();
        var ofTheText = result.Verdicts.Where(v => ruled.Contains(v.CriterionId)).ToList();
        ofTheText.ShouldNotBeEmpty();
        foreach (var verdict in ofTheText)
        {
            verdict.Verdict.ShouldBe(CriterionVerdict.NotAssessed, verdict.CriterionId);
            verdict.NotAssessedKind.ShouldBe(NotAssessedKind.BeyondLimit, verdict.CriterionId);
            verdict.NotAssessedReason.ShouldBe(
                "CV:t är längre än 50\u00a0000 tecken, som är det mesta vi granskar. Korta ner det och ladda upp det igen.");
            verdict.Evidence.ShouldBeEmpty();
        }
    }

    [Theory]
    [InlineData(RenderProfile.Ats)]
    [InlineData(RenderProfile.Visual)]
    public async Task Review_ShouldStillJudgeTheFile_WhenTheTextIsOverTheLimit(RenderProfile profile)
    {
        var within = await ReviewAsync(UploadedCv(CvReviewLimits.MaxTextLength), profile);
        var over = await ReviewAsync(UploadedCv(CvReviewLimits.MaxTextLength + 1), profile);

        var ofTheFile = over.Verdicts.Where(v => FileCriteria.Contains(v.CriterionId)).ToList();
        ofTheFile.ShouldNotBeEmpty();
        foreach (var verdict in ofTheFile)
        {
            verdict.Verdict.ShouldBe(VerdictOf(within, verdict.CriterionId), verdict.CriterionId);
            verdict.NotAssessedKind.ShouldNotBe(NotAssessedKind.BeyondLimit, verdict.CriterionId);
        }
    }

    // ── C7: how many words the dictionary takes apart ────────────────────

    // Distinct lowercase words of letters only, so C7 looks up each one.
    private static string[] Words(int count) =>
        [.. Enumerable.Range(0, count).Select(i => $"ord{(char)('a' + (i / 26 % 26))}{(char)('a' + (i % 26))}")];

    private static CvReviewContext CvWithProfile(IEnumerable<string> words) =>
        CvReviewContext.FromParsed(Resume(profile: string.Join(' ', words)));

    // Counts what it is asked, and takes apart every word of Words().
    private sealed class CountingChecker(Func<string, bool> isCorrect, Action<int>? onExamine = null) : ISpellChecker
    {
        public int TakenApart { get; private set; }

        public SpellCheckOutcome Examine(string word, TextLanguage language)
        {
            if (!word.StartsWith("ord", StringComparison.Ordinal))
            {
                return new SpellCheckOutcome(IsCorrect: true, TakenApart: false);
            }

            TakenApart++;
            onExamine?.Invoke(TakenApart);
            return new SpellCheckOutcome(isCorrect(word), TakenApart: true);
        }

        public IReadOnlyList<string> Suggest(string word, TextLanguage language) => [];
    }

    [Fact]
    public async Task C7_ShouldJudge_WhenTheWordsTakenApartAreExactlyAtTheLimit()
    {
        var checker = new CountingChecker(_ => true);

        var c7 = Verdict(await ReviewAsync(CvWithProfile(Words(CvReviewLimits.MaxWordsTakenApart)), checker: checker), "C7");

        c7.Verdict.ShouldBe(CriterionVerdict.Pass);
        checker.TakenApart.ShouldBe(CvReviewLimits.MaxWordsTakenApart);
    }

    [Fact]
    public async Task C7_ShouldStopAndSayNotAssessed_WhenTheWordsTakenApartAreOverTheLimit()
    {
        var checker = new CountingChecker(_ => true);

        var c7 = Verdict(await ReviewAsync(CvWithProfile(Words(400)), checker: checker), "C7");

        c7.Verdict.ShouldBe(CriterionVerdict.NotAssessed);
        c7.NotAssessedKind.ShouldBe(NotAssessedKind.BeyondLimit);
        c7.NotAssessedReason.ShouldBe(CvReviewLimits.TooManyWordsReason);
        checker.TakenApart.ShouldBe(CvReviewLimits.MaxWordsTakenApart + 1);
    }

    [Fact]
    public async Task C7_ShouldNotCallOneMisspellingAPass_WhenItStoppedReading()
    {
        var words = Words(400);
        var checker = new CountingChecker(word => word != words[0]);

        var c7 = Verdict(await ReviewAsync(CvWithProfile(words), checker: checker), "C7");

        c7.Verdict.ShouldBe(CriterionVerdict.NotAssessed);
    }

    [Fact]
    public async Task C7_ShouldWarnWithALowerBound_WhenItFoundEnoughBeforeItStoppedReading()
    {
        var words = Words(400);
        var checker = new CountingChecker(word => word != words[0] && word != words[1]);

        var c7 = Verdict(await ReviewAsync(CvWithProfile(words), checker: checker), "C7");

        c7.Verdict.ShouldBe(CriterionVerdict.Warn);
        c7.Evidence.Cast<TextSpanEvidence>().Select(e => (e.Span.Quote, e.Note)).ShouldBe(
            [(words[0], "Minst 2 möjliga stavfel. Kontrollera stavningen mot ordlistan."), (words[1], null)]);
    }

    [Fact]
    public async Task C7_ShouldCountThePartsOfAHyphenatedWord()
    {
        var checker = new CountingChecker(word => !word.Contains('-'));

        var c7 = Verdict(await ReviewAsync(CvWithProfile([string.Join('-', Words(400))]), checker: checker), "C7");

        c7.NotAssessedKind.ShouldBe(NotAssessedKind.BeyondLimit);
        checker.TakenApart.ShouldBe(CvReviewLimits.MaxWordsTakenApart + 1);
    }

    // ── Cancellation ─────────────────────────────────────────────────────

    [Fact]
    public async Task Review_ShouldNotStart_WhenTheRequestIsAlreadyCancelled()
    {
        var checker = new CountingChecker(_ => true);

        await Should.ThrowAsync<OperationCanceledException>(async () =>
            await EngineWith(checker).ReviewAsync(
                CvWithProfile(Words(5)), RenderProfile.Ats, new CancellationToken(canceled: true)));

        checker.TakenApart.ShouldBe(0);
    }

    [Fact]
    public async Task Review_ShouldStopInsideTheSpellingCheck_WhenTheRequestIsCancelled()
    {
        using var request = new CancellationTokenSource();
        var checker = new CountingChecker(_ => true, onExamine: asked =>
        {
            if (asked == 3)
            {
                request.Cancel();
            }
        });

        await Should.ThrowAsync<OperationCanceledException>(async () =>
            await EngineWith(checker).ReviewAsync(CvWithProfile(Words(50)), RenderProfile.Ats, request.Token));

        checker.TakenApart.ShouldBe(3);
    }
}
