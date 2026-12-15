using System.Security.Cryptography;
using System.Text;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Domain.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// #2418, ADR 0202: an experience entry feeds its Title and an education entry its Degree; Organization and
// Institution are never fed. Every field is invented. The shapes are the segmenter's: a role-first line
// gives Title the role, and a company-first line gives it the employer, which the policy feeds as it stands.
public class OccupationDerivationSourcesTests
{
    // ADR 0197 reads this digest as a key of the replay's occupation boundary. A change to what the policy
    // feeds re-records it on purpose, and that re-record is the change's declaration.
    private const string RecordedPolicy = "726DFD3F1AAA971AB1D7572677C0F4D369EAEF52A2AA0F9A3C267A4493B88EEA";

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
        OccupationDerivationSources.Of(new ParsedExperience("Exempel Frisör & Skönhet", "Receptionist", "2019–2024", "raw"))
            .ShouldBe(["Exempel Frisör & Skönhet"]);
    }

    [Fact]
    public void ANullField_GivesNothing()
    {
        OccupationDerivationSources.Of(new ParsedExperience(null, "Exempel AB", "2020", "raw")).ShouldBeEmpty();
        OccupationDerivationSources.Of(new ParsedEducation("Exempelskolan", null, "2020", "raw")).ShouldBeEmpty();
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
        var underTheCap = Filled(
            education: [Education("Exempelskolan", "Systemutvecklare .NET", "2016–2018")],
            experience:
            [
                Experience("Receptionist", "Exempel Frisör & Skönhet AB", "2019–2024"),
                Experience("RECEPTIONIST", "Exempel Målare AB", "2016–2017"),
                Experience(null, "Exempel Tandvård AB, Göteborg", "2015"),
                Experience("systemutvecklare .net", "Exempel IT AB", "2012"),
            ]);
        var overTheCap = underTheCap with
        {
            Experience = [.. underTheCap.Experience, .. Roles(OccupationDerivationSources.MaxDerivationSources)],
        };

        foreach (var content in new[] { underTheCap, overTheCap })
        {
            var expected = content.Education.SelectMany(OccupationDerivationSources.Of)
                .Concat(content.Experience.SelectMany(OccupationDerivationSources.Of))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(OccupationDerivationSources.MaxDerivationSources);

            OccupationDerivationSources.Of(content).ShouldBe(expected);
        }
    }

    [Fact]
    public void ThePolicy_IsTheRecordedOne()
    {
        var overTheCap = Fixture(OccupationDerivationSources.MaxDerivationSources);
        var underTheCap = Fixture(0);

        string[] values =
        [
            "education",
            .. overTheCap.Education.Select(entry => string.Join('\t', OccupationDerivationSources.Of(entry))),
            "experience",
            .. overTheCap.Experience.Select(entry => string.Join('\t', OccupationDerivationSources.Of(entry))),
            "content",
            .. OccupationDerivationSources.Of(overTheCap),
            "content under the cap",
            .. OccupationDerivationSources.Of(underTheCap),
        ];

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values))))
            .ShouldBe(RecordedPolicy);

        static ParsedResumeContent Fixture(int roles) => Filled(
            education:
            [
                Education("Exempelskolan", "Systemutvecklare .NET", "2016–2018"),
                Education(null, "Kandidatexamen i företagsekonomi", "2010–2013"),
                Education("Exempel universitet", null, "2009"),
            ],
            experience:
            [
                Experience("Receptionist", "Exempel Frisör & Skönhet AB", "2019–2024"),
                Experience("Exempel Advokatbyrå", "Ekonomiassistent", "2017–2019"),
                Experience("RECEPTIONIST", "Exempel Målare AB", "2016–2017"),
                Experience(null, "Exempel Tandvård AB, Göteborg", "2015"),
                Experience("Lagerarbetare", null, "2014"),
                Experience("systemutvecklare .net", "Exempel IT AB", "2012"),
                .. Roles(roles),
            ]);
    }

    private static ParsedResumeContent Content(
        IReadOnlyList<ParsedEducation> education, IReadOnlyList<ParsedExperience> experience) =>
        new(ParsedContact.Empty, experience: experience, education: education);

    private static ParsedResumeContent Filled(
        IReadOnlyList<ParsedEducation> education, IReadOnlyList<ParsedExperience> experience) =>
        new(
            new ParsedContact("Anna Exempel", "anna@example.com", "000-000 00 00", "Göteborg"),
            profile: "Lagerarbetare som söker en tjänst som truckförare.",
            experience: experience,
            education: education,
            skills: ["Truckkort", "Kassahantering"],
            languages: ["Svenska", "Engelska"],
            sections: [new ParsedSection("Referenser", [new ParsedSectionEntry("Projektledare", ["Lämnas på begäran."])])],
            preamble: "Erfaren lagerarbetare med tio år i yrket");

    private static ParsedExperience Experience(string? title, string? organization, string period) =>
        new(title, organization, period, RawText(title, organization, period),
            Description: "Arbetade som kassabiträde och lagerarbetare.", SectionHeading: "Arbetslivserfarenhet");

    private static ParsedEducation Education(string? institution, string? degree, string period) =>
        new(institution, degree, period, RawText(degree, institution, period), SectionHeading: "Utbildning");

    private static IEnumerable<ParsedExperience> Roles(int count) =>
        Enumerable.Range(0, count).Select(i => Experience($"Roll {i:D2}", $"Exempel {i:D2} AB", "2011"));

    private static string RawText(params string?[] fields) => string.Join(", ", fields.OfType<string>());
}
