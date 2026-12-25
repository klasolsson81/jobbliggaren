using System.Security.Cryptography;
using System.Text;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.UnitTests.Taxonomy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// #2418, ADR 0202: an experience entry feeds its Title and an education entry its Degree; Organization and
// Institution are never fed. Every field is invented. The shapes are the segmenter's: a role-first line
// gives Title the role, and a company-first line gives it the employer where no vocabulary knows the
// employer (#2420), which the policy feeds as it stands.
public class OccupationDerivationSourcesTests
{
    // ADR 0197 reads this digest as a key of the replay's occupation boundary. A change to what the policy
    // feeds re-records it on purpose, and that re-record is the change's declaration.
    private const string RecordedPolicy = "668FC818EF29C3359A6773BFCEB00F6624C67D901A66EE231F0FC6ABB2D0AF25";

    [Fact]
    public void AnExperienceEntry_GivesItsTitle_AndNeverItsOrganization()
    {
        OccupationDerivationSources.Of(new ParsedExperience("Receptionist", "Exempel Frisör & Skönhet AB", "2019–2024", "raw"))
            .ShouldBe(["Receptionist"]);
    }

    [Fact]
    public void AnEducationEntry_GivesItsDegree_AndNeverItsInstitutionOrDescription()
    {
        OccupationDerivationSources.Of(new ParsedEducation("Frisörskolan Exempel", "Gymnasieexamen", "2012–2015", "raw",
                Description: "Praktik som receptionist"))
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

    // What a proposal costs must not follow the length of a line in the file.
    [Fact]
    public void ALineTooLongToBeATitle_GivesNothing_AndTakesNoPlaceInTheContent()
    {
        var longest = new string('x', 200);
        var tooLong = longest + "x";

        OccupationDerivationSources.Of(new ParsedExperience($" {longest} ", "Exempel AB", "2020", "raw")).ShouldBe([longest]);
        OccupationDerivationSources.Of(new ParsedExperience(tooLong, "Exempel AB", "2020", "raw")).ShouldBeEmpty();
        OccupationDerivationSources.Of(new ParsedEducation("Exempelskolan", tooLong, "2020", "raw")).ShouldBeEmpty();
        OccupationDerivationSources.Of(Content(
                education: [new ParsedEducation("Exempelskolan", tooLong, "2018", "raw")],
                experience: [new ParsedExperience(tooLong, "Exempel AB", "2020", "raw"), new ParsedExperience("Lagerarbetare", "Exempel AB", "2019", "raw")]))
            .ShouldBe(["Lagerarbetare"]);
    }

    // The limit's reason: a line that is not read could not be saved as a role or a degree either.
    [Theory]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void TheLimit_IsTheLongestRoleAndDegreeASavedCvMayHave(int length, bool allowed)
    {
        var line = new string('x', length);

        ResumeEntryBuildability.Validate(new Experience("Exempel AB", line, null, null, null)).IsSuccess.ShouldBe(allowed);
        ResumeEntryBuildability.Validate(new Education("Exempelskolan", line, null, null)).IsSuccess.ShouldBe(allowed);
        OccupationDerivationSources.Of(new ParsedExperience(line, null, "2020", "raw")).Any().ShouldBe(allowed);
        OccupationDerivationSources.Of(new ParsedEducation(null, line, "2020", "raw")).Any().ShouldBe(allowed);
    }

    // The limit is far above every title the taxonomy knows, so no ordinary one is lost to it.
    [Fact]
    public async Task EveryOccupationNameAndJobTitle_IsRead()
    {
        var index = await SnapshotOccupations.Index.GetAsync(TestContext.Current.CancellationToken);
        var titles = index.Names.Select(name => name.NameLabel).Concat(index.Words.Values.Select(word => word.Word)).ToList();
        titles.Count.ShouldBeGreaterThan(10_000);

        titles.Where(title => OccupationDerivationSources.Of(new ParsedExperience(title, null, "2020", "raw")) is not [var read] || read != title)
            .ShouldBeEmpty();
        titles.Max(title => title.Length).ShouldBeLessThan(OccupationDerivationSources.MaxSourceLength / 2);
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
                Education("Exempelskolan", new string('u', 200), "2008"),
                Education("Exempelskolan", new string('v', 201), "2007"),
            ],
            experience:
            [
                Experience("Receptionist", "Exempel Frisör & Skönhet AB", "2019–2024"),
                Experience("Exempel Advokatbyrå", "Ekonomiassistent", "2017–2019"),
                Experience("RECEPTIONIST", "Exempel Målare AB", "2016–2017"),
                Experience(null, "Exempel Tandvård AB, Göteborg", "2015"),
                Experience("Lagerarbetare", null, "2014"),
                Experience("systemutvecklare .net", "Exempel IT AB", "2012"),
                Experience(new string('e', 200), "Exempel AB", "2010"),
                Experience(new string('f', 201), "Exempel AB", "2009"),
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
