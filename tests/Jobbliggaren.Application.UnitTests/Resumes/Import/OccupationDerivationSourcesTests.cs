using System.Security.Cryptography;
using System.Text;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Domain.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// #2418, ADR 0202: an experience entry feeds its Title and an education entry its Degree; Organization and
// Institution are never fed. Every field is invented. The shapes are the segmenter's: a role-first line
// gives Title the role, and a company-first line gives it the employer (the arm docx-company-first-header,
// ADR 0202's published cost), which the policy feeds as it stands.
public class OccupationDerivationSourcesTests
{
    // ADR 0197 reads this digest as a key of the replay's occupation boundary. A change to what the policy
    // feeds re-records it on purpose, and that re-record is the change's declaration.
    private const string RecordedPolicy = "B4DE6BDEE1D9562C70327DFA1A9028CB93C82B3BB4884E38EC1F9C65519A4035";

    [Fact]
    public void AnExperienceEntry_GivesItsTitle_AndNeverItsOrganization()
    {
        OccupationDerivationSources.Of(new ParsedExperience("Receptionist", "Exempel Frisör & Skönhet AB", "2019–2024", "raw"))
            .ShouldBe(["Receptionist"]);
    }

    [Fact]
    public void AnEducationEntry_GivesItsDegree_AndNeverItsInstitution()
    {
        OccupationDerivationSources.Of(new ParsedEducation("Frisörskolan Exempel", "Gymnasieexamen", "2012–2015", "raw"))
            .ShouldBe(["Gymnasieexamen"]);
    }

    [Fact]
    public void ACompanyFirstEntry_FeedsTheEmployerFromTitle_AndNeverTheRoleFromOrganization()
    {
        OccupationDerivationSources.Of(new ParsedExperience("Exempel Frisör & Skönhet AB", "Receptionist", "2019–2024", "raw"))
            .ShouldBe(["Exempel Frisör & Skönhet AB"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankField_GivesNothing(string? blank)
    {
        OccupationDerivationSources.Of(new ParsedExperience(blank, "Exempel AB", "2020", "raw")).ShouldBeEmpty();
        OccupationDerivationSources.Of(new ParsedEducation("Exempelskolan", blank, "2020", "raw")).ShouldBeEmpty();
    }

    [Fact]
    public void AField_IsTrimmed()
    {
        OccupationDerivationSources.Of(new ParsedExperience("  Lagerarbetare\t", null, "2020", "raw"))
            .ShouldBe(["Lagerarbetare"]);
    }

    [Fact]
    public void TheContent_FeedsEducationBeforeExperience()
    {
        var content = Content(
            education: [new ParsedEducation("Exempelskolan", "Systemutvecklare .NET", "Pågående", "raw")],
            experience: [new ParsedExperience("Operatör", "Exempel Plast AB", "2005–nu", "raw")]);

        OccupationDerivationSources.Of(content).ShouldBe(["Systemutvecklare .NET", "Operatör"]);
    }

    [Fact]
    public void TheContent_IsDistinctIgnoringCase_KeepingTheFirstSpelling()
    {
        var content = Content(
            education: [new ParsedEducation("Exempelskolan", "Systemutvecklare", "2018", "raw")],
            experience:
            [
                new ParsedExperience("SYSTEMUTVECKLARE", "Exempel IT AB", "2020", "raw"),
                new ParsedExperience("Lagerarbetare", "Exempel Logistik AB", "2019", "raw"),
                new ParsedExperience("lagerarbetare", "Exempel Lager AB", "2017", "raw"),
            ]);

        OccupationDerivationSources.Of(content).ShouldBe(["Systemutvecklare", "Lagerarbetare"]);
    }

    [Fact]
    public void TheContent_IsCappedAtTheBound()
    {
        var content = Content(
            education: [],
            experience: [.. Enumerable.Range(0, 45).Select(i => new ParsedExperience($"Roll {i:D2}", $"Exempel {i:D2} AB", "2020", "raw"))]);

        var sources = OccupationDerivationSources.Of(content);

        sources.Count.ShouldBe(OccupationDerivationSources.MaxDerivationSources);
        sources[^1].ShouldBe($"Roll {OccupationDerivationSources.MaxDerivationSources - 1:D2}");
    }

    // The union and the years pass read one policy: the content's sources are its entries' sources, education
    // first, distinct and capped, and nothing else.
    [Fact]
    public void TheContent_IsItsEntriesSources_DistinctAndCapped()
    {
        var content = PolicyFixture();

        var expected = content.Education.SelectMany(OccupationDerivationSources.Of)
            .Concat(content.Experience.SelectMany(OccupationDerivationSources.Of))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(OccupationDerivationSources.MaxDerivationSources);

        OccupationDerivationSources.Of(content).ShouldBe(expected);
    }

    [Fact]
    public void ThePolicy_IsTheRecordedOne()
    {
        var content = PolicyFixture();

        string[] values =
        [
            "education",
            .. content.Education.Select(entry => string.Join('\t', OccupationDerivationSources.Of(entry))),
            "experience",
            .. content.Experience.Select(entry => string.Join('\t', OccupationDerivationSources.Of(entry))),
            "content",
            .. OccupationDerivationSources.Of(content),
        ];

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values))))
            .ShouldBe(RecordedPolicy);
    }

    // Every one of the four fields populated, a blank of each kind, padding, a duplicate in another case
    // within and across the sections, a role-first and a company-first entry, and more sources than the
    // bound.
    private static ParsedResumeContent PolicyFixture() => Content(
        education:
        [
            new ParsedEducation("Exempelskolan", "Systemutvecklare .NET", "2016–2018", "raw"),
            new ParsedEducation(null, "  Kandidatexamen i företagsekonomi  ", "2010–2013", "raw"),
            new ParsedEducation("Exempel universitet", null, "2009", "raw"),
            new ParsedEducation(string.Empty, string.Empty, "2008", "raw"),
            new ParsedEducation("Frisörskolan Exempel", "   ", "2006", "raw"),
        ],
        experience:
        [
            new ParsedExperience("Receptionist", "Exempel Frisör & Skönhet AB", "2019–2024", "raw"),
            new ParsedExperience("Exempel Advokat AB", "Ekonomiassistent", "2017–2019", "raw"),
            new ParsedExperience("RECEPTIONIST", "Exempel Målare AB", "2016–2017", "raw"),
            new ParsedExperience(null, "Exempel Tandläkare", "2015", "raw"),
            new ParsedExperience("  Lagerarbetare  ", null, "2014", "raw"),
            new ParsedExperience(string.Empty, "   ", "2013", "raw"),
            new ParsedExperience("systemutvecklare .net", "Exempel IT AB", "2012", "raw"),
            .. Enumerable.Range(0, 40).Select(i => new ParsedExperience($"Roll {i:D2}", $"Exempel {i:D2} AB", "2011", "raw")),
        ]);

    private static ParsedResumeContent Content(
        IReadOnlyList<ParsedEducation> education, IReadOnlyList<ParsedExperience> experience) =>
        new(ParsedContact.Empty, experience: experience, education: education);
}
