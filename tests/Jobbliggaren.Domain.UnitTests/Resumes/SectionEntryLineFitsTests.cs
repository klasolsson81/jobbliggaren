using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;

namespace Jobbliggaren.Domain.UnitTests.Resumes;

// #2357: one line fits an entry on its own when it is within the entry's cap, the one cap no split at
// line boundaries can bring a line under. Literal numbers on purpose, so a change to the cap turns this
// red together with the aggregate's own tests (UpdateMasterContent_WithSectionEntryLinesOverLimit_*).
public class SectionEntryLineFitsTests
{
    [Fact]
    public void LineFits_ALineAtTheCap_Fits() =>
        SectionEntry.LineFits(new string('a', 2_000)).ShouldBeTrue();

    [Fact]
    public void LineFits_ALineOneOverTheCap_DoesNotFit() =>
        SectionEntry.LineFits(new string('a', 2_001)).ShouldBeFalse();

    [Fact]
    public void LineFits_ANullLine_Fits_AsItAddsNothingToTheMeasure() =>
        SectionEntry.LineFits(null).ShouldBeTrue();

    [Fact]
    public void LineFits_ALineOneOverTheCap_IsALineTheAggregateRefuses()
    {
        // The predicate answers what ValidateContent would: the entry holding that one line is refused.
        var resume = Resume.Create(new JobSeekerId(Guid.NewGuid()), "Mitt CV", "Testa Testsson",
            FakeDateTimeProvider.Default).Value;
        var content = new ResumeContent(
            new PersonalInfo("Testa Testsson", null, null, null),
            sections: [new ResumeSection("Projekt", [new SectionEntry(null, [new string('a', 2_001)])])]);

        resume.UpdateMasterContent(content, FakeDateTimeProvider.Default).Error.Code
            .ShouldBe("Resume.SectionEntryTooLong");
    }
}
