using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;

namespace Jobbliggaren.Domain.UnitTests.Resumes;

// #2538: how much text one CV may hold, saved or uploaded.
public class CvSizeTests
{
    private static readonly PersonalInfo Person = new("Anna", null, null, null);

    [Theory]
    [InlineData("", 1)]
    [InlineData("en rad", 1)]
    [InlineData("a\nb", 2)]
    [InlineData("a\r\nb", 2)]
    [InlineData("a\rb\r", 3)]
    [InlineData("a\u2028b\u2029c\u0085d\ve\ff", 6)]
    public void Of_Text_CountsEveryLineBreakOnce(string text, int lines) =>
        CvSize.Of(text).ShouldBe(new CvSize(text.Length, lines));

    [Fact]
    public void Of_Content_CountsEveryFieldThatHoldsText()
    {
        var content = new ResumeContent(
            new PersonalInfo("a", "b", "c", "d", ["x"]),
            [new Experience("e", "f", null, null, "g\nh", "i")],
            [new Education("j", "k", null, null, "l", "v\nw")],
            [new Skill("m", null)],
            "n",
            [new SpokenLanguage("o", LanguageProficiency.NotStated)],
            [new SkillGroup("p", ["m"])],
            [new ResumeSection("q", [new SectionEntry("r", ["s", ""]), new SectionEntry(null, ["t"])])],
            "u");

        // Every letter, the second "m" and the line break inside each of the two descriptions.
        CvSize.Of(content).ShouldBe(new CvSize(27, 26));
    }

    [Theory]
    [InlineData(CvSize.MaxCharacters, CvSize.MaxLines, true)]
    [InlineData(CvSize.MaxCharacters + 1, 1, false)]
    [InlineData(1, CvSize.MaxLines + 1, false)]
    public void Validate_AcceptsUpToBothBounds(int characters, int lines, bool accepted)
    {
        var result = new CvSize(characters, lines).Validate();

        result.IsSuccess.ShouldBe(accepted);
        if (accepted)
            return;

        result.Error.Code.ShouldBe("Resume.TooLong");
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
    }

    [Fact]
    public void UpdateMasterContent_OverTheBound_IsRefusedAndKeepsWhatWasSaved()
    {
        var resume = Resume.Create(JobSeekerId.New(), "CV", "Anna", FakeDateTimeProvider.Default).Value;
        var before = resume.MasterVersion.Content;

        // 2 fields and 10 entries of 1 000 short lines each.
        var tooLong = new ResumeContent(Person, sections:
        [
            new ResumeSection("Projekt",
                [.. Enumerable.Range(0, 10).Select(_ => new SectionEntry(null, [.. Enumerable.Repeat("a", 1_000)]))]),
        ]);

        resume.UpdateMasterContent(tooLong, FakeDateTimeProvider.Default).Error.Code.ShouldBe("Resume.TooLong");
        resume.MasterVersion.Content.ShouldBe(before);
        resume.CreateTailored(tooLong, FakeDateTimeProvider.Default).Error.Code.ShouldBe("Resume.TooLong");
    }

    [Fact]
    public void ParsedResume_WithATextOverTheBound_IsNotCreated()
    {
        Create(new string('a', CvSize.MaxCharacters)).IsSuccess.ShouldBeTrue();
        Create(new string('a', CvSize.MaxCharacters + 1)).Error.Code.ShouldBe("Resume.TooLong");
        Create(new string('\n', CvSize.MaxLines)).Error.Code.ShouldBe("Resume.TooLong");

        static Result<ParsedResume> Create(string rawText) => ParsedResume.Create(
            JobSeekerId.New(), "cv.docx", "application/pdf", ResumeLanguage.Sv, ParsedResumeContent.Empty,
            rawText, ParseConfidence.Failed(ParseFallbackReason.ExtractionFailed), PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default);
    }
}
