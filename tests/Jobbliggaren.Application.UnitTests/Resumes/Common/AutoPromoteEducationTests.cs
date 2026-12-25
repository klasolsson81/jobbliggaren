using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Common;

/// <summary>
/// #2358 through the save: the two shapes measured on the issue, and the limit of the second.
/// </summary>
public class AutoPromoteEducationTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    [Fact]
    public void Save_ASentenceDirectlyUnderTheDegreeAndItsPeriod_IsTheEducationsDescription()
    {
        var saved = Saved("Civilingenjör — Exempeluniversitetet", "2012 – 2017", "Examensarbete om testautomation.");

        var education = saved.Educations.ShouldHaveSingleItem();
        education.Degree.ShouldBe("Civilingenjör");
        education.Institution.ShouldBe("Exempeluniversitetet");
        education.RawPeriod.ShouldBe("2012 – 2017");
        education.Description.ShouldBe("Examensarbete om testautomation.");
        saved.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Save_TwoBulletedDatedEducations_SavesBoth()
    {
        var saved = Saved(
            "• Kandidatexamen i datavetenskap, Exempeluniversitetet, 2015 – 2018",
            "• Gymnasieexamen, Exempelgymnasiet, 2012 – 2015");

        saved.Educations.Select(e => (e.Degree, e.Institution, e.RawPeriod, e.Description)).ShouldBe([
            ("Kandidatexamen i datavetenskap", "Exempeluniversitetet", "2015 – 2018", null),
            ("Gymnasieexamen", "Exempelgymnasiet", "2012 – 2015", null)]);
        saved.Sections.ShouldBeEmpty();
    }

    // A known limit (ADR 0194, amendment of 2026-12-25): the list is split only when the section has no
    // blank line in it. The later items are kept word for word, never dropped.
    [Fact]
    public void Save_TheListWithABlankLineElsewhereInTheSection_KeepsTheLaterItemsUnderTheHeading()
    {
        var saved = Saved(
            "• Kandidatexamen i datavetenskap, Exempeluniversitetet, 2015 – 2018",
            "• Gymnasieexamen, Exempelgymnasiet, 2012 – 2015",
            "",
            "Kurser i statistik på fritiden.");

        saved.Educations.ShouldHaveSingleItem().Degree.ShouldBe("Kandidatexamen i datavetenskap");
        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe("Utbildning");
        section.Entries.SelectMany(e => e.Lines).ShouldBe([
            "• Gymnasieexamen, Exempelgymnasiet, 2012 – 2015", "Kurser i statistik på fritiden."]);
    }

    private ResumeContent Saved(params string[] education)
    {
        var text = string.Join('\n', [
            "Testa Testsson", "testa@example.com", "", "Arbetslivserfarenhet", "",
            "Testare — Kund Två AB", "2017 – 2020", "", "Utbildning", .. education]);
        var result = _sut.Segment(text);
        var parsed = ParsedResume.Create(
            Domain.JobSeekers.JobSeekerId.New(), "cv.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, text, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;

        return AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;
    }
}
