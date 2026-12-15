using System.Reflection;
using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// Pins every path the SCB client can send. SCB's API also returns rows for natural persons (legal form
/// 10), for simple and shipping partnerships (21, 22), for estates (91) and for the register
/// unfiltered; the client must never ask for them, and the way that is guaranteed is that no builder
/// exists. These tests are that guarantee's reading.
/// </summary>
public class ScbAfrPathsTests
{
    private static ScbLegalFormCode Code(string raw)
    {
        ScbLegalFormCode.TryCreate(raw, out var code).ShouldBeTrue();
        return code!;
    }

    [Fact]
    public void TheFixedPaths_AreTheDatasetDate_TwoCodeTables_AndTheRegisterCount()
    {
        ScbAfrPaths.ApiInfo.ShouldBe("api-info");
        ScbAfrPaths.LegalFormCodes.ShouldBe("kodtabeller/jurformkoder");
        ScbAfrPaths.MunicipalityCodes.ShouldBe("kodtabeller/kommunkoder");
        ScbAfrPaths.RegisterCount.ShouldBe("juridiskaenheter/count");
    }

    [Theory]
    [InlineData("10")]
    [InlineData("21")]
    [InlineData("22")]
    [InlineData("91")]
    public void AnExcludedLegalForm_CanBecomeACountPath_AndNothingElse(string excluded)
    {
        var code = Code(excluded);

        code.IsExcluded.ShouldBeTrue();
        ScbAfrPaths.LegalFormCount(code).ShouldBe($"juridiskaenheter/juridiskform/{excluded}/count");
        ScbTraversedLegalForm.TryCreate(code, out var form).ShouldBeFalse();
        form.ShouldBeNull();
    }

    [Fact]
    public void ATraversedLegalForm_HasACountPath_AndAPagePathWithAndWithoutACursor()
    {
        var code = Code("84");
        ScbTraversedLegalForm.TryCreate(code, out var form).ShouldBeTrue();

        ScbAfrPaths.LegalFormCount(code).ShouldBe("juridiskaenheter/juridiskform/84/count");
        ScbAfrPaths.LegalFormPage(form!, 5000, cursorId: null)
            .ShouldBe("juridiskaenheter/juridiskform/84/full?limit=5000");
        ScbAfrPaths.LegalFormPage(form!, 5, cursorId: 1234567)
            .ShouldBe("juridiskaenheter/juridiskform/84/full?limit=5&cursorId=1234567");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("8/4")]
    [InlineData("84/full")]
    [InlineData("../10")]
    [InlineData("84?limit=1")]
    [InlineData("8 4")]
    [InlineData("AB")]
    [InlineData("１０")] // full-width digits: digits to char.IsDigit, not to a URL
    [InlineData("12345")]
    public void ALegalFormCode_IsDigitsOnly_SoItCannotCarryAPath(string? raw)
    {
        ScbLegalFormCode.TryCreate(raw, out var code).ShouldBeFalse();
        code.ShouldBeNull();
    }

    [Theory]
    [InlineData("010")]
    [InlineData("091")]
    [InlineData("0084")]
    [InlineData("00")]
    public void ALegalFormCode_WithALeadingZero_IsRefused(string raw)
    {
        ScbLegalFormCode.TryCreate(raw, out var code).ShouldBeFalse();
        code.ShouldBeNull();
    }

    [Fact]
    public void ALegalFormCode_IsTrimmed()
    {
        Code(" 84 ").Value.ShouldBe("84");
        Code(" 91 ").IsExcluded.ShouldBeTrue();
    }

    [Fact]
    public void ThePathSurface_IsExactlyFourConstantsAndTwoBuilders_AndNoBuilderTakesText()
    {
        // The whole surface, by reflection: a builder added for another endpoint, or one that takes a
        // raw string where a validated type stands today, fails here before it can be called.
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
            | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        typeof(ScbAfrPaths).GetFields(all).Select(field => field.Name).Order()
            .ShouldBe(["ApiInfo", "LegalFormCodes", "MunicipalityCodes", "RegisterCount"]);

        var builders = typeof(ScbAfrPaths).GetMethods(all)
            .Select(method => method.Name + "(" + string.Join(",", method.GetParameters()
                .Select(parameter => parameter.ParameterType.Name)) + ")")
            .Order()
            .ToArray();
        builders.ShouldBe(
        [
            "LegalFormCount(ScbLegalFormCode)",
            "LegalFormPage(ScbTraversedLegalForm,Int32,Nullable`1)",
        ]);

        // Neither validated type can be made except through its TryCreate.
        typeof(ScbLegalFormCode).GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty();
        typeof(ScbTraversedLegalForm).GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty();
    }
}
