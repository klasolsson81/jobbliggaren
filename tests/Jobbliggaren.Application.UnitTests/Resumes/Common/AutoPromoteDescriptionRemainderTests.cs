using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Common;

// #2357, ADR 0194 D4 (Klas 2026-12-01, "Ja, i samma PR (Rek.)"): a structured job keeps the leading lines
// of its description that fit the Domain's cap, and the lines past them are kept word for word in its own
// section, cut once (AutoPromoteContentMapper.CutDescription) and never moved a second time. Literal
// numbers on purpose, so a change to a cap turns these red with the Domain's own tests. Synthetic.
public class AutoPromoteDescriptionRemainderTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private const string Experience = "Arbetslivserfarenhet";
    private static readonly string[] JobTwo = ["Testare — Kund Två AB", "2017 – 2020"];

    private static string Line(char c, int length) => "R" + new string(c, length - 2) + ".";

    private ResumeContent Saved(params string[] jobOneDescription)
    {
        var text = string.Join('\n', [
            "Testa Testsson", "testa@example.com", "", Experience, "",
            "Testledare — Kund Ett AB", "2020 – 2023", .. jobOneDescription, "", .. JobTwo]);
        var result = _sut.Segment(text);
        var parsed = ParsedResume.Create(
            Domain.JobSeekers.JobSeekerId.New(), "cv.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, text, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;

        return AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;
    }

    // ── The cut ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void CutDescription_AtTheCap_KeepsItWholeAndMovesNothing()
    {
        var description = Line('a', 1_000) + "\n" + Line('b', 999);
        description.Length.ShouldBe(2_000);

        var cut = AutoPromoteContentMapper.CutDescription(description, 2_000);

        cut.Kept.ShouldBe(description);
        cut.Movable.ShouldBeEmpty();
    }

    [Fact]
    public void CutDescription_OneLineOverTheCap_KeepsTheLeadingRunAndMovesTheRest()
    {
        var a = Line('a', 1_500);
        var b = Line('b', 600);

        var cut = AutoPromoteContentMapper.CutDescription(a + "\n" + b, 2_000);

        cut.Kept.ShouldBe(a);
        cut.Movable.ShouldBe([b]);
    }

    [Fact]
    public void CutDescription_AFirstLineOverBothCaps_IsKeptNowhereAndMovedNowhere()
    {
        var cut = AutoPromoteContentMapper.CutDescription(Line('a', 2_001) + "\n" + Line('b', 50), 2_000);

        cut.Kept.ShouldBeNull();
        cut.Movable.ShouldBeEmpty();
    }

    [Fact]
    public void CutDescription_StopsAtTheFirstLineTooLongToMove_NeverSkippingIt()
    {
        var a = Line('a', 1_500);
        var b = Line('b', 1_000);

        var cut = AutoPromoteContentMapper.CutDescription(string.Join('\n', a, b, Line('c', 2_001), Line('d', 10)), 2_000);

        cut.Kept.ShouldBe(a);
        cut.Movable.ShouldBe([b]);
    }

    // #2358: an education's description is cut by the same rule, at its own cap, and its remainder goes to
    // the education's own section. The state is what the segmenter writes for an education with detail lines.
    [Fact]
    public void Route_AnEducationsDescriptionOverItsCap_KeepsTheLeadingLinesAndMovesTheRestToItsSection()
    {
        var a = Line('a', 1_500);
        var b = Line('b', 600);
        var education = new ParsedEducation("Exempeluniversitetet", "Civilingenjör", "2012 – 2017",
            $"Civilingenjör — Exempeluniversitetet\n2012 – 2017\n{a}\n{b}", "Utbildning", Description: a + "\n" + b);
        var parsed = new ParsedResumeContent(ParsedContact.Empty, education: [education]);

        var routed = AutoPromoteEntryRouter.Route(parsed);

        AutoPromoteContentMapper.ToContentDto(routed).Educations.ShouldHaveSingleItem().Description.ShouldBe(a);
        var section = routed.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe("Utbildning");
        section.Entries.ShouldHaveSingleItem().Lines.ShouldBe([b]);
    }

    [Fact]
    public void Route_AnEducationTheDomainCannotBuild_MovesItsDescriptionOnceWithTheRestOfItsText()
    {
        const string raw = "Kurs: Databaser 7,5 hp\nFördjupning i relationsdatabaser.";
        var parsed = new ParsedResumeContent(ParsedContact.Empty, education:
        [
            new ParsedEducation("Exempeluniversitetet", "Civilingenjör", null, "Civilingenjör — Exempeluniversitetet", "Utbildning"),
            new ParsedEducation(null, "Kurs: Databaser 7,5 hp", null, raw, "Utbildning",
                Description: "Fördjupning i relationsdatabaser."),
        ]);

        AutoPromoteEntryRouter.Route(parsed).Sections.ShouldHaveSingleItem()
            .Entries.ShouldHaveSingleItem().Lines.ShouldBe(raw.Split('\n'));
    }

    // ── Through the save ────────────────────────────────────────────────────────────────

    [Fact]
    public void Save_AParagraphPushingAJobsDescriptionOverTheCap_IsKeptInTheJobsSection()
    {
        // The measurement on #2357 (2026-11-30): a job's own 1 454 characters and a 675-character
        // paragraph attached below it. The job keeps its own; the paragraph is no longer lost.
        var own = "Ledde testarbetet för en påhittad bokningstjänst " + new string('a', 1_404) + ".";
        var paragraph = "Uppdraget fortsatte med " + new string('b', 650) + ".";

        var saved = Saved(own, "", paragraph);

        saved.Experiences[0].Description.ShouldBe(own);
        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe(Experience);
        var entry = section.Entries.ShouldHaveSingleItem();
        entry.Title.ShouldBeNull();
        entry.Lines.ShouldBe([paragraph]);
    }

    [Fact]
    public void Save_ARemainderLineExactlyAtTheSectionCap_IsKeptInTheJobsSection()
    {
        var own = Line('a', 1_500);
        var atCap = Line('b', 2_000);

        var saved = Saved(own, atCap);

        saved.Experiences[0].Description.ShouldBe(own);
        saved.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines.ShouldBe([atCap]);
    }

    [Fact]
    public void Save_ARemainderUnderAHeadingOverTheSectionHeadingCap_IsNotMoved_AndTheCvIsSaved()
    {
        // A typed heading is matched on its whitespace-collapsed form, so this one is read as Experience
        // and is longer than a section heading may be (senior-cto-advisor R5 (iii)). Moved, the remainder
        // would make the aggregate refuse the CV; kept back, the CV is saved without it.
        var heading = "Work" + new string(' ', ResumeSection.HeadingMaxLength) + "experience";
        var own = Line('a', 1_500);
        var text = string.Join('\n', [
            "Testa Testsson", "testa@example.com", "", heading, "",
            "Testledare — Kund Ett AB", "2020 – 2023", own, Line('b', 600), "", .. JobTwo]);
        var result = _sut.Segment(text);
        result.Content.Experience[0].SectionHeading.ShouldBe(heading);
        var parsed = ParsedResume.Create(
            Domain.JobSeekers.JobSeekerId.New(), "cv.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, text, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;

        var saved = AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;

        saved.Experiences[0].Description.ShouldBe(own);
        saved.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Save_AFirstDescriptionLineOverBothCaps_SavesTheJobWithoutItAndMovesNothing()
    {
        var saved = Saved(Line('a', 2_001));

        saved.Experiences[0].Description.ShouldBeNull();
        saved.Sections.ShouldBeEmpty();
    }

    // #2358, a known limit (ADR 0194, amendment of 2026-12-25): the jobs' rule holds for an education too.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_AnEducationLineOverBothCaps_SavesTheCvWithoutItAndWhatFollowsIt(bool blankAboveTheLongLine)
    {
        string[] gap = blankAboveTheLongLine ? [""] : [];
        var text = string.Join('\n', [
            "Testa Testsson", "testa@example.com", "", Experience, "", .. JobTwo, "",
            "Utbildning", "", "Civilingenjör — Exempeluniversitetet", "2012 – 2017",
            .. gap, Line('a', 2_001), "", "Utbytesår i Exempelstad."]);
        var result = _sut.Segment(text);
        var parsed = ParsedResume.Create(
            Domain.JobSeekers.JobSeekerId.New(), "cv.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, text, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;

        var saved = AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;

        var education = saved.Educations.ShouldHaveSingleItem();
        education.Institution.ShouldBe("Exempeluniversitetet");
        education.Description.ShouldBeNull();
        saved.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Save_ADescriptionWithinTheCap_MovesNothing()
    {
        var saved = Saved(Line('a', 1_000), Line('b', 999));

        saved.Experiences[0].Description!.Length.ShouldBe(2_000);
        saved.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Save_AJobThatMovesWhole_DoesNotMoveItsRemainderASecondTime()
    {
        // A job with no employer moves by its RawText, which already holds its whole description.
        var own = "Fotograferade bröllop " + new string('a', 1_480) + ".";
        var more = "Och evenemang " + new string('b', 700) + ".";
        var text = string.Join('\n', [
            "Testa Testsson", "testa@example.com", "", Experience, "",
            "Frilansande fotograf", own, more, "", "Testledare — Kund Ett AB", "2020 – 2023"]);
        var result = _sut.Segment(text);
        var parsed = ParsedResume.Create(
            Domain.JobSeekers.JobSeekerId.New(), "cv.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, text, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;

        var saved = AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;

        var lines = saved.Sections.ShouldHaveSingleItem().Entries.SelectMany(e => e.Lines).ToList();
        lines.ShouldBe(["Frilansande fotograf", own, more]);
    }
}
