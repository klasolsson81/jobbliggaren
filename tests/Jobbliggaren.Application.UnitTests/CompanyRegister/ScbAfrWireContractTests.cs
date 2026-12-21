using System.Reflection;
using System.Text.Json.Serialization;
using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// Pins the exact set of SCB fields this build materialises. A register row also carries a telephone
/// number, an e-mail address and a postal address; they are never read because no wire type has a
/// member for them. Adding one is a change to what personal data the Worker holds in memory, and it
/// fails here first.
/// </summary>
public class ScbAfrWireContractTests
{
    private static readonly Dictionary<Type, string[]> Expected = new()
    {
        [typeof(ScbAfrCount)] = ["count", "path"],
        [typeof(ScbAfrApiInfo)] = ["apiNamn", "senasteUppdateringsDatum"],
        [typeof(ScbAfrCodeRow)] = ["kod", "klartext"],
        [typeof(ScbAfrPagination)] = ["nextCursorId", "limit", "hasMore"],
        [typeof(ScbAfrLegalEntityPage)] = ["jes", "pagination"],
        [typeof(ScbAfrLegalEntityRow)] =
        [
            "peOrgNr", "orgNr", "namn", "kommunSate", "ftgStat", "jurform",
            "reklamSparrTyp", "telefonSparrTyp", "epostSparrTyp", "naringsgrenar",
        ],
        [typeof(ScbAfrIndustry)] = ["rangordning", "naringsgren"],
    };

    private static string[] WireNames(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name != "EqualityContract")
            .Select(property => property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
                ?? "(no wire name: " + property.Name + ")")];

    [Fact]
    public void EveryWireType_ReadsExactlyItsListedFields()
    {
        foreach (var (type, fields) in Expected)
            WireNames(type).Order().ShouldBe(fields.Order(), $"{type.Name} reads another field set");
    }

    [Fact]
    public void TheListAbove_CoversEveryWireTypeInTheAssembly()
    {
        // A wire type added beside these would otherwise be read by nothing here.
        var wireTypes = typeof(ScbAfrCount).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(ScbAfrCount).Namespace
                && type.Name.StartsWith("ScbAfr", StringComparison.Ordinal)
                && type.GetProperties().Any(property =>
                    property.GetCustomAttribute<JsonPropertyNameAttribute>() is not null));

        wireTypes.Select(type => type.Name).Order()
            .ShouldBe(Expected.Keys.Select(type => type.Name).Order());
    }

    [Theory]
    [InlineData("tel")]
    [InlineData("epost")]
    [InlineData("postAdress")]
    [InlineData("gatuAdress")]
    [InlineData("coAdress")]
    [InlineData("foretagsnamn")]
    public void NoWireType_ReadsAContactField(string field) =>
        Expected.Keys.SelectMany(WireNames).ShouldNotContain(field);
}
