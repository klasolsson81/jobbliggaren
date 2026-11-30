using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// Accepted and known limits of the entry-boundary reader in a run without blank lines
/// (senior-cto-advisor 2026-11-29, Q2 and R2). #2346's shapes: a "Role" / "Employer, City" header that
/// no vocabulary decides has two readings, so the run is not cut there. Its later-anchor shape, with no
/// organisation form and a district, is pinned by
/// <c>EntryBoundariesSegmentationTests.Segment_TwoLineHeaderWhoseEmployerLineCarriesACity_StaysFused</c>.
/// Every fixture is synthetic.
/// </summary>
public class EntryBoundariesKnownLimitsTests
{
    private const string Experience = "Arbetslivserfarenhet";

    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private static string Cv(params string[][] entries) =>
        string.Join('\n', entries.SelectMany(entry => entry).Prepend(Experience));

    // #2346: at the first anchor, "Volvo Cars, Göteborg" carries no organisation form, so it reads both
    // as the employer line of a two-line header and as a "Role, City" header below an intro. The first
    // anchor has two readings whatever the place: Göteborg is in SCB's lists, Torslanda is a district
    // that is not.
    [Theory]
    [InlineData("Volvo Cars, Göteborg")]
    [InlineData("Volvo Cars, Torslanda")]
    public void Segment_FirstAnchorWhoseEmployerLineCarriesNoOrganisationForm_FusesTheWholeRun_AcceptedAndKnown(
        string employerLine)
    {
        var experience = _sut.Segment(Cv(
            ["Systemutvecklare", employerLine, "2019 – 2024", "Byggde integrationer."],
            ["Testare — Beta AB", "2015 – 2019", "Testade."])).Content.Experience.ShouldHaveSingleItem();

        experience.Title.ShouldBe("Systemutvecklare");
        experience.Organization.ShouldBe(employerLine);
        experience.RawText.ShouldContain("Testare — Beta AB");
    }

    // #2346: an organisation form beside a place SCB does not list is no employer line (rule B), so the
    // first anchor keeps its two readings.
    [Fact]
    public void Segment_FirstAnchorWhoseEmployerLineNamesAPlaceSCBDoesNotList_FusesTheWholeRun_AcceptedAndKnown()
    {
        var experience = _sut.Segment(Cv(
            ["Systemutvecklare", "Acme AB, Torslanda", "2019 – 2024", "Byggde integrationer."],
            ["Testare — Beta AB", "2015 – 2019", "Testade."])).Content.Experience.ShouldHaveSingleItem();

        experience.Title.ShouldBe("Systemutvecklare");
        experience.Organization.ShouldBe("Acme AB, Torslanda");
        experience.RawText.ShouldContain("Testare — Beta AB");
    }

    // P5: an unpunctuated description line above "Role — Employer AB". The organisation form decides
    // that the header is a role and its employer (rule A), so the line above is no role and the run is cut.
    [Fact]
    public void Segment_UnpunctuatedLineAboveARoleAndOrganisationHeader_IsCutIntoTwoEntries()
    {
        var experiences = _sut.Segment(Cv(
            ["Testledare — Acme AB", "2020 – 2023", "Ansvar för regressionstester"],
            ["Utvecklare — Beta AB", "2016 – 2020", "Byggde tjänster."])).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["Testledare", "Utvecklare"]);
        experiences.Select(e => e.Organization).ShouldBe(["Acme AB", "Beta AB"]);
        experiences[0].RawText.ShouldEndWith("Ansvar för regressionstester");
    }

    // P5's twin without a form (ADR 0193 D3's residual): "Utvecklare — Beta" reads both as a one-line
    // header and as the lower line of a two-line header below "Ansvar för regressionstester", so the run
    // stays one entry.
    [Fact]
    public void Segment_UnpunctuatedLineAboveAHeaderWithoutAnOrganisationForm_StaysOneEntry_AcceptedAndKnown()
    {
        var experience = _sut.Segment(Cv(
            ["Testledare — Acme AB", "2020 – 2023", "Ansvar för regressionstester"],
            ["Utvecklare — Beta", "2016 – 2020", "Byggde tjänster."])).Content.Experience.ShouldHaveSingleItem();

        experience.Title.ShouldBe("Testledare");
        experience.Organization.ShouldBe("Acme AB");
        experience.RawText.ShouldContain("Utvecklare — Beta");
    }

    // #2347 (R2, C-3 (c)), rule B: a place is read as SCB writes it, or in capitals on a line written in
    // capitals. Accepted and known: an employer line whose place is in lower case is no employer line, so
    // the run is not cut there.
    [Theory]
    [InlineData("Beta AB, Göteborg", 2)]
    [InlineData("BETA AB, GÖTEBORG", 2)]
    [InlineData("Beta AB, GÖTEBORG", 1)]
    public void Segment_LaterEmployerLine_IsCutOnlyWhenItsPlaceIsReadByTheCaseRule(string employerLine, int expectedEntries)
    {
        var experiences = _sut.Segment(Cv(
            ["Testledare — Acme AB", "2020 – 2023", "Testade betalflöden."],
            ["Utvecklare", employerLine, "2016 – 2020", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(expectedEntries);
        experiences[0].Title.ShouldBe("Testledare");
    }

    // #2347, rule C: in a two-line run, "X, place" is an organisation line only when the place is read by
    // the same case rule.
    [Theory]
    [InlineData("Volvo Cars, Göteborg", 2)]
    [InlineData("VOLVO CARS, GÖTEBORG", 2)]
    [InlineData("Volvo Cars, GÖTEBORG", 1)]
    public void Segment_LaterCommaPlaceLineInATwoLineRun_IsCutOnlyWhenItsPlaceIsReadByTheCaseRule(
        string organisationLine, int expectedEntries)
    {
        var experiences = _sut.Segment(Cv(
            ["Systemutvecklare", "Acme AB, Göteborg", "2019 – 2024", "Byggde integrationer."],
            ["Backend-utvecklare", organisationLine, "2015 – 2019", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(expectedEntries);
        experiences[0].Title.ShouldBe("Systemutvecklare");
    }

    // Accepted and known (ADR 0193's amendment, D1): rule B reads no place written in lower case, so an
    // employer line that carries one is no employer line and the run is not cut there.
    [Fact]
    public void Segment_LaterEmployerLineWhosePlaceIsInLowerCase_IsNoCut_AcceptedAndKnown() =>
        _sut.Segment(Cv(
                ["Testledare — Acme AB", "2020 – 2023", "Testade betalflöden."],
                ["Utvecklare", "Beta AB, göteborg", "2016 – 2020", "Byggde tjänster."]))
            .Content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Testledare");

    // Accepted and known (ADR 0193's amendment, D1): nor does rule C, so "X, place" is no organisation line.
    [Fact]
    public void Segment_LaterCommaPlaceLineWhosePlaceIsInLowerCase_IsNoCut_AcceptedAndKnown() =>
        _sut.Segment(Cv(
                ["Systemutvecklare", "Acme AB, Göteborg", "2019 – 2024", "Byggde integrationer."],
                ["Backend-utvecklare", "Volvo Cars, göteborg", "2015 – 2019", "Byggde tjänster."]))
            .Content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Systemutvecklare");
}
