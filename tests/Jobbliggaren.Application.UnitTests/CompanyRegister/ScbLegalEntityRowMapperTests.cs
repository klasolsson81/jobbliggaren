using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// The row mapper maps every row and drops none, and it reads an advertising block and a natural
/// person's identity fail-closed: whatever SCB did not state plainly counts against the row.
/// </summary>
public class ScbLegalEntityRowMapperTests
{
    private static readonly Dictionary<string, string> Municipalities =
        new(StringComparer.Ordinal) { ["0180"] = "Stockholm" };

    private static ScbAfrLegalEntityRow Row(
        string? peOrgNr = "162321000016",
        string? orgNr = "2321000016",
        string? name = "Region Stockholm",
        string? municipality = "0180",
        string? status = "1",
        string? legalForm = "84",
        int? post = null,
        int? telephone = null,
        int? email = null,
        IReadOnlyList<ScbAfrIndustry?>? industries = null) =>
        new(peOrgNr, orgNr, name, municipality, status, legalForm, post, telephone, email, industries);

    [Fact]
    public void Map_CarriesEveryHarvestedField_Trimmed()
    {
        var record = ScbLegalEntityRowMapper.Map(
            Row(orgNr: " 2321000016 ", name: " Region Stockholm ", municipality: " 0180 ",
                status: " 1 ", legalForm: " 84 "),
            Municipalities);

        record.OrganizationNumber.ShouldBe("2321000016");
        record.Name.ShouldBe("Region Stockholm");
        record.SeatMunicipalityCode.ShouldBe("0180");
        record.SeatMunicipalityName.ShouldBe("Stockholm");
        record.RawStatusCode.ShouldBe("1");
        record.LegalFormCode.ShouldBe("84");
        record.HasNaturalPersonIdentity.ShouldBeFalse();
    }

    [Fact]
    public void Map_LeavesTheMunicipalityNameEmpty_WhenTheCodeIsNotInTheTable()
    {
        var record = ScbLegalEntityRowMapper.Map(Row(municipality: "9999"), Municipalities);

        record.SeatMunicipalityCode.ShouldBe("9999");
        record.SeatMunicipalityName.ShouldBeNull();
    }

    [Fact]
    public void Map_TurnsAMissingRowIntoAnEmptyRecord_SoTheFilterCountsIt()
    {
        var record = ScbLegalEntityRowMapper.Map(null, Municipalities);

        record.OrganizationNumber.ShouldBeEmpty();
        record.Name.ShouldBeEmpty();
        record.LegalFormCode.ShouldBeEmpty();
        record.SniCodes.ShouldBeEmpty();
        record.HasAdvertisingBlock.ShouldBeTrue();
        record.HasNaturalPersonIdentity.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("191212121212")]
    [InlineData("201212121212")]
    [InlineData("2321000016")]
    public void Map_ReadsAnyIdentityThatIsNotALegalEntitys_AsANaturalPersons(string? peOrgNr)
    {
        ScbLegalEntityRowMapper.Map(Row(peOrgNr: peOrgNr), Municipalities)
            .HasNaturalPersonIdentity.ShouldBeTrue();
    }

    [Fact]
    public void Map_ReadsALegalEntitysIdentity_EvenWithSurroundingSpace()
    {
        ScbLegalEntityRowMapper.Map(Row(peOrgNr: " 162321000016 "), Municipalities)
            .HasNaturalPersonIdentity.ShouldBeFalse();
    }

    [Fact]
    public void Map_OrdersIndustryCodesByScbsRank_AndKeepsAtMostFive()
    {
        var record = ScbLegalEntityRowMapper.Map(
            Row(industries:
            [
                new ScbAfrIndustry(3, "86103"),
                new ScbAfrIndustry(1, " 84110 "),
                null,
                new ScbAfrIndustry(2, "86101"),
                new ScbAfrIndustry(null, "49100"),
                new ScbAfrIndustry(4, "  "),
                new ScbAfrIndustry(5, "86901"),
                new ScbAfrIndustry(6, "86102"),
                new ScbAfrIndustry(7, "84110"),
            ]),
            Municipalities);

        record.SniCodes.ShouldBe(["84110", "86101", "86103", "86901", "86102"]);
    }

    [Fact]
    public void Map_GivesNoIndustryCodes_WhenScbSentNone()
    {
        ScbLegalEntityRowMapper.Map(Row(industries: null), Municipalities).SniCodes.ShouldBeEmpty();
        ScbLegalEntityRowMapper.Map(Row(industries: []), Municipalities).SniCodes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(1, null, null)]
    [InlineData(null, 1, 1)]
    [InlineData(1, 1, null)]
    [InlineData(4, 4, 4)]
    [InlineData(0, 0, 0)]
    [InlineData(-1, 99, 2147483647)]
    public void Map_ReadsAMissingOrUnknownBlockCode_AsABlock(int? post, int? telephone, int? email)
    {
        ScbLegalEntityRowMapper.Map(Row(post: post, telephone: telephone, email: email), Municipalities)
            .HasAdvertisingBlock.ShouldBeTrue();
    }

    [Theory]
    [InlineData(2, 1, 1)]
    [InlineData(1, 2, 1)]
    [InlineData(1, 3, 1)]
    [InlineData(1, 1, 2)]
    public void Map_ReadsADeclineOnAnyOneChannel_AsABlock(int post, int telephone, int email)
    {
        ScbLegalEntityRowMapper.Map(Row(post: post, telephone: telephone, email: email), Municipalities)
            .HasAdvertisingBlock.ShouldBeTrue();
    }

    [Fact]
    public void Map_ReadsNoBlock_OnlyWhenScbStatesAcceptanceOnAllThreeChannels()
    {
        ScbLegalEntityRowMapper.Map(Row(post: 1, telephone: 1, email: 1), Municipalities)
            .HasAdvertisingBlock.ShouldBeFalse();
    }
}
