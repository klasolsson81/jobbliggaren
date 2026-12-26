using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;

namespace Jobbliggaren.Domain.UnitTests.Resumes;

// #2356 (ADR 0215): the bounds of the profile links, and where they stand in the text version.
public class ProfileLinkTests
{
    private const string Link = "LinkedIn: testa-testsson";

    public static TheoryData<string[], string?> Bounds() => new()
    {
        { [], null },
        { [.. Enumerable.Repeat(Link, PersonalInfo.MaxLinks)], null },
        { [.. Enumerable.Repeat(Link, PersonalInfo.MaxLinks + 1)], "Resume.TooManyLinks" },
        { [Link, " "], "Resume.LinkRequired" },
        { [Link, null!], "Resume.LinkRequired" },
        { [new string('a', PersonalInfo.MaxLinkLength)], null },
        { [new string('a', PersonalInfo.MaxLinkLength + 1)], "Resume.LinkTooLong" },
    };

    [Theory]
    [MemberData(nameof(Bounds))]
    public void ASavedCv_HoldsAtMostFiveLinks_NoneEmptyAndNoneTooLong(string[] links, string? expectedCode)
    {
        var result = Resume.CreateFromParsed(
            new(Guid.NewGuid()), "CV", new ResumeContent(new PersonalInfo(null, null, null, null, links)),
            ParsedResumeId.New(), ResumeLanguage.Sv, FakeDateTimeProvider.Default);

        result.IsSuccess.ShouldBe(expectedCode is null);
        if (expectedCode is not null)
            result.Error.Code.ShouldBe(expectedCode);
    }

    [Fact]
    public void TheTextVersion_PutsEachLinkOnItsOwnLineAfterThePlace()
    {
        var content = new ResumeContent(
            new PersonalInfo("Testa Testsson", "testa@example.com", null, "Åkersberga", [Link, "www.example.se"]),
            summary: "Testare.");

        ResumeContentLinearizer.Linearize(content).Text.ShouldBe(
            "Testa Testsson\ntesta@example.com\nÅkersberga\nLinkedIn: testa-testsson\nwww.example.se\n\nTestare.");
    }
}
