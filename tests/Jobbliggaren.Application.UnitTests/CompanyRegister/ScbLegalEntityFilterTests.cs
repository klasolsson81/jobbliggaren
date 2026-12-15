using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// Unit tests for the register's legal-entities-only ingest guard (ADR 0091). Its exclusions are what
/// keep natural persons out of <c>company_register</c>, so each one is pinned here DB-free, together
/// with the order they run in: the counters are what the sweep gate and the audit row read.
/// </summary>
public class ScbLegalEntityFilterTests
{
    private static ScbCompanyRecord Record(
        string orgNr,
        string name = "Acme AB",
        string status = "1",
        bool advertisingBlock = false,
        string legalForm = "49",
        bool naturalPersonIdentity = false,
        params string[] sni) =>
        new(orgNr, name, "0180", "Stockholm", sni, advertisingBlock, status, legalForm, naturalPersonIdentity);

    [Fact]
    public void Apply_ExcludesPersonnummerShapedOrgNr_AndNeverPersistsIt()
    {
        // 1901012384: third digit '0' < '2', so personnummer-shaped (a sole trader's org.nr equals a
        // personnummer). Whatever SCB says the row is, the register never stores it.
        var batch = new[] { Record("1901012384", name: "Anna Andersson") };

        var result = ScbLegalEntityFilter.Apply(batch);

        result.Entries.ShouldBeEmpty();
        result.ExcludedPersonnummerShaped.ShouldBe(1);
        result.ExcludedInvalid.ShouldBe(0);
    }

    [Theory]
    [InlineData("8512319876", true)]   // 3rd digit '1' < '2' → personnummer-shaped → excluded
    [InlineData("2120000142", false)]  // 3rd digit '2' → legal entity → kept
    public void Apply_HandlesTheExactPersonnummerShapeBoundary(string orgNr, bool expectedExcluded)
    {
        // The GDPR boundary lives in OrganizationNumber.IsPersonnummerShaped (3rd digit < '2'); pin it
        // explicitly AT the persistence guard so a regression there is readable here, not only in the VO.
        var result = ScbLegalEntityFilter.Apply([Record(orgNr)]);

        if (expectedExcluded)
        {
            result.Entries.ShouldBeEmpty();
            result.ExcludedPersonnummerShaped.ShouldBe(1);
        }
        else
        {
            result.Entries.ShouldHaveSingleItem().OrganizationNumber.ShouldBe(orgNr);
            result.ExcludedPersonnummerShaped.ShouldBe(0);
        }
    }

    [Fact]
    public void Apply_ExcludesInvalidOrgNr()
    {
        var batch = new[] { Record("not-ten-digits"), Record("123") };

        var result = ScbLegalEntityFilter.Apply(batch);

        result.Entries.ShouldBeEmpty();
        result.ExcludedInvalid.ShouldBe(2);
        result.ExcludedPersonnummerShaped.ShouldBe(0);
    }

    [Fact]
    public void Apply_MapsValidLegalEntity_WithAllFields()
    {
        // 5560125790 (Volvo): third digit '6' ≥ '2' → a legal entity, not personnummer-shaped.
        var batch = new[]
        {
            Record("5560125790", name: "Volvo AB", status: "1", advertisingBlock: true, sni: ["29100", "45200"]),
        };

        var result = ScbLegalEntityFilter.Apply(batch);

        var entry = result.Entries.ShouldHaveSingleItem();
        entry.OrganizationNumber.ShouldBe("5560125790");
        entry.Name.ShouldBe("Volvo AB");
        entry.SeatMunicipalityCode.ShouldBe("0180");
        entry.SeatMunicipalityName.ShouldBe("Stockholm");
        entry.SniCodes.ShouldBe(["29100", "45200"]);
        entry.HasAdvertisingBlock.ShouldBeTrue();
        entry.ScbStatusRaw.ShouldBe("1");
        entry.Status.ShouldBe(CompanyRegisterStatus.Active);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData("9", false)]
    [InlineData("", false)]
    [InlineData("unexpected", false)]
    public void MapStatus_DerivesActiveOnlyForCode1(string raw, bool expectedActive)
    {
        var expected = expectedActive ? CompanyRegisterStatus.Active : CompanyRegisterStatus.Deregistered;
        ScbLegalEntityFilter.MapStatus(raw).ShouldBe(expected);
    }

    [Fact]
    public void Apply_TreatsEmptyRawStatusAsNull_ColumnStaysNullNotEmptyString()
    {
        var result = ScbLegalEntityFilter.Apply([Record("5560125790", status: "")]);

        var entry = result.Entries.ShouldHaveSingleItem();
        entry.ScbStatusRaw.ShouldBeNull();
        entry.Status.ShouldBe(CompanyRegisterStatus.Deregistered);
    }

    [Fact]
    public void Apply_SeparatesGuardsInAMixedBatch()
    {
        var batch = new[]
        {
            Record("5560125790"),   // legal → kept
            Record("1901012384"),   // pnr-shaped → excluded
            Record("bad"),          // invalid → excluded
            Record("5565021846"),   // legal → kept
        };

        var result = ScbLegalEntityFilter.Apply(batch);

        result.Entries.Count.ShouldBe(2);
        result.ExcludedPersonnummerShaped.ShouldBe(1);
        result.ExcludedInvalid.ShouldBe(1);
    }

    // Declared unreachable: no path in src/ hands the filter a row that states form 10, 21, 22 or 91.
    // The client never asks for any of them and drops a row whose form is not the one it asked for
    // (ScbCompanyRegisterClientTraversalTests.ARowOfAnotherLegalFormThanTheOneAskedFor_GoesNoFurther).
    // The assertions say only that the filter refuses such a row if that ever breaks.
    [Theory]
    [InlineData("10")]
    [InlineData("21")]
    [InlineData("22")]
    [InlineData("91")]
    [InlineData(" 91 ")]
    [InlineData("021")]
    [InlineData("022")]
    [InlineData("091")]
    [InlineData("010")]
    [InlineData("0091")]
    [InlineData("+91")]
    public void Apply_ExcludesARowThatStatesAnExcludedLegalForm_WhateverItsOrgNrLooksLike(string legalForm)
    {
        // 5560125790 is not personnummer-shaped, so only the row's own legal form can stop it.
        var result = ScbLegalEntityFilter.Apply([Record("5560125790", legalForm: legalForm)]);

        result.Entries.ShouldBeEmpty();
        result.ExcludedLegalForm.ShouldBe(1);
        result.ExcludedTotal.ShouldBe(1);
    }

    [Fact]
    public void Apply_ExcludesARowWhoseIdentityIsNotALegalEntitys()
    {
        var result = ScbLegalEntityFilter.Apply([Record("5560125790", naturalPersonIdentity: true)]);

        result.Entries.ShouldBeEmpty();
        result.ExcludedNaturalPersonIdentity.ShouldBe(1);
        result.ExcludedLegalForm.ShouldBe(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Apply_CountsARowWithNoNameAsInvalid(string name)
    {
        var result = ScbLegalEntityFilter.Apply([Record("5560125790", name: name)]);

        result.Entries.ShouldBeEmpty();
        result.ExcludedInvalid.ShouldBe(1);
    }

    [Fact]
    public void Apply_CountsEachRowUnderTheFirstGuardItFails()
    {
        // Each row fails more than one guard. The counters keep the meaning they have had since ADR
        // 0091 only if the two number-based guards are read first.
        var batch = new[]
        {
            Record("bad", legalForm: "10", naturalPersonIdentity: true),         // invalid first
            Record("1901012384", legalForm: "10", naturalPersonIdentity: true),  // then pnr-shaped
            Record("5560125790", legalForm: "91", naturalPersonIdentity: true),  // then legal form (unreachable, as above)
        };

        var result = ScbLegalEntityFilter.Apply(batch);

        result.Entries.ShouldBeEmpty();
        result.ExcludedInvalid.ShouldBe(1);
        result.ExcludedPersonnummerShaped.ShouldBe(1);
        result.ExcludedLegalForm.ShouldBe(1);
        result.ExcludedNaturalPersonIdentity.ShouldBe(0);
        result.ExcludedTotal.ShouldBe(3);
    }

    [Fact]
    public void ExcludedLegalForms_AreExactlyNaturalPersonsThePartnershipsAndUndividedEstates()
    {
        // The reviewed constant. A code added or removed here changes who the register holds.
        ScbExcludedLegalForms.Codes.OrderBy(code => code, StringComparer.Ordinal)
            .ShouldBe(["10", "21", "22", "91"]);
        ScbExcludedLegalForms.Contains(null).ShouldBeFalse();
        ScbExcludedLegalForms.Contains("").ShouldBeFalse();
        ScbExcludedLegalForms.Contains("49").ShouldBeFalse();
        ScbExcludedLegalForms.Contains("910").ShouldBeFalse();
        ScbExcludedLegalForms.Contains("99999999999999999999").ShouldBeFalse(); // too long for a number: no throw
    }
}
