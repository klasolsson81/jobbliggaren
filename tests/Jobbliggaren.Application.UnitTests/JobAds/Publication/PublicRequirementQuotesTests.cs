using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Requirements;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Infrastructure.JobAds.Requirements;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Publication;

/// <summary>
/// #2484 (ADR 0214) — the gate between the reader and the anonymous page. The aggregate scrubs a description before it
/// is stored, so a live contact detail here stands for one the scrub of that day did not know; the marker is what the
/// scrub leaves today.
/// </summary>
public class PublicRequirementQuotesTests
{
    private static readonly JobAdRequirementRuleSet Rules = JobAdRequirementRuleSetLoader.Load();

    /// <summary>A group the catalogue offers a filter for.</summary>
    private const string Group = "grp_other";

    [Theory]
    [InlineData("Intyg krävs, mejla till bagare@example.com.")]
    [InlineData("Intyg krävs, ring 070-123 45 67.")]
    [InlineData("Intyg krävs, ange 811218-9876.")]
    [InlineData("Intyg krävs, ange 811218 - 9876.")]
    [InlineData("Intyg krävs, hör av dig till " + RecruiterContactRedactor.Marker + ".")]
    [InlineData("Intyg krävs, ange ******-****.")] // what the import leaves of an identity number
    [InlineData("Intyg krävs, ange ******** ****.")]
    [InlineData("Intyg krävs, ange ** ** ** - ** **.")]
    [InlineData("Har du frågor om krav för tjänsten, kontakta rekryterande chef Bo Ek.")] // a contact word, outside any list
    [InlineData("Kontakta gärna Bo Ek om du undrar vad tjänsten kräver av dig.")]
    public void Read_AQuoteThatPointsAtAPerson_IsDroppedAndItsNeighboursStay(string sentence)
    {
        JobAdRequirementReader.Read(Rules, sentence).Required.ShouldBe([sentence], "non-vacuity: the reader does quote it");

        var quotes = PublicRequirementQuotes.Read(
            Rules, $"Truckkort krävs. {sentence} Körkort B krävs. Finska är meriterande.", Group);

        quotes.ShouldNotBeNull();
        quotes.Required.ShouldBe(["Truckkort krävs.", "Körkort B krävs."]);
        quotes.Merits.ShouldBe(["Finska är meriterande."]);
    }

    [Fact]
    public void Read_WhenEveryQuoteIsDropped_IsNullAndNeverTwoEmptyLists() =>
        PublicRequirementQuotes.Read(Rules, "Intyg krävs, ring 070-123 45 67.", Group).ShouldBeNull();

    [Fact]
    public void Read_AnAdWithNothingToQuote_IsNull() =>
        PublicRequirementQuotes.Read(Rules, "Vi bakar bröd varje dag.", Group).ShouldBeNull();

    [Fact]
    public void Read_AQuoteWithAFewAsterisksOfItsOwn_Stays() =>
        PublicRequirementQuotes.Read(Rules, "Truckkort A** krävs. Körkort **B** krävs.", Group)
            .ShouldNotBeNull().Required.ShouldBe(["Truckkort A** krävs.", "Körkort **B** krävs."]);

    [Fact]
    public void Read_TheFewestAsterisksOfAMaskedIdentityNumber_AreItsTenDigits()
    {
        PersonnummerRedactor.Redact("811218-9876").Count(c => c == '*').ShouldBe(PublicRequirementQuotes.MaskedIdentityNumberAsterisks);
        PersonnummerRedactor.Redact("19811218-9876").Count(c => c == '*').ShouldBeGreaterThan(PublicRequirementQuotes.MaskedIdentityNumberAsterisks);
    }

    [Fact]
    public void Read_AnAdWithoutAGroup_IsWithheld_BecauseNothingSaysItIsNotOneOfTheWithheldGroups()
    {
        const string description = "Körkort B krävs.";
        PublicRequirementQuotes.Read(Rules, description, Group).ShouldNotBeNull("the control case");

        PublicRequirementQuotes.Read(Rules, description, occupationGroupConceptId: null).ShouldBeNull();
    }

    [Fact]
    public void Read_EveryGroupWithoutAPublicFilter_IsWithheld()
    {
        const string description = "Körkort B krävs.";
        PublicRequirementQuotes.Read(Rules, description, Group).ShouldNotBeNull("the control case");

        foreach (var group in OccupationGroupsWithoutPublicFilter.ConceptIds)
            PublicRequirementQuotes.Read(Rules, description, group).ShouldBeNull(group);
    }
}
