using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2367: how the committed rule reads an occupation name into its heads. Every label is invented and
/// mirrors one convention of the JobTech names; the test's name says which.
/// </summary>
public sealed class OccupationNameHeadRuleTests
{
    private static readonly OccupationNameHeadRule Rule = OccupationNameHeadRuleLoader.Load();

    [Fact]
    public void APlainName_IsItsOwnHead() =>
        Rule.HeadsOf("Exempelmakare").ShouldBe(["Exempelmakare"]);

    [Fact]
    public void AQualifierAfterACommaAndASpace_IsNotPartOfTheHead() =>
        Rule.HeadsOf("Exempelledare, social inriktning").ShouldBe(["Exempelledare"]);

    [Fact]
    public void AQualifierAfterAColonAndASpace_IsNotPartOfTheHead() =>
        Rule.HeadsOf("Exempelkoordinator: kultur, media, film").ShouldBe(["Exempelkoordinator"]);

    [Fact]
    public void TheColonOfAnOrdinal_DoesNotEndTheHead() =>
        Rule.HeadsOf("1:e Exempelingenjör").ShouldBe(["1:e Exempelingenjör"]);

    [Fact]
    public void AQualifierInAParenthesis_IsNotPartOfTheHead() =>
        Rule.HeadsOf("Exempelskötare (inom exempelvård)").ShouldBe(["Exempelskötare"]);

    [Fact]
    public void TheFirstOpenerOfSeveral_EndsTheHead() =>
        Rule.HeadsOf("Exempelinspektör, EXV (Exempelverket)").ShouldBe(["Exempelinspektör"]);

    [Fact]
    public void ASlash_SeparatesAlternatives() =>
        Rule.HeadsOf("Exempelutvecklare/Exempelprogrammerare").ShouldBe(["Exempelutvecklare", "Exempelprogrammerare"]);

    [Fact]
    public void EachAlternative_LosesItsOwnQualifier() =>
        Rule.HeadsOf("Arbetsledare, exempeltjänst/Gruppledare, exempeltjänst").ShouldBe(["Arbetsledare", "Gruppledare"]);

    [Fact]
    public void ASlashBeforeAnUppercaseAbbreviation_SeparatesAlternatives() =>
        Rule.HeadsOf("Exempel Operations/EXO, exempelledning").ShouldBe(["Exempel Operations", "EXO"]);

    [Theory]
    [InlineData("Exempelmakare", null)]
    [InlineData("Exempelmakare, natt (vikariat)", null)]
    [InlineData("Exempelmakare, Exempelorten/Provledare, natt", "Provledare, natt")]
    [InlineData("Exempelmakare, inne", "Exempelmakare, inne")]
    [InlineData("Exempelmakare, inne, natt", "Exempelmakare, inne, natt")]
    [InlineData("Provledare, natt", "Provledare, natt")]
    public void AnAlternativeThatIsLeftOut_IsTakenAway_AndTheLongestKnownNameDecides(string label, string? expected) =>
        Rule.WithoutAlternatives(label, name => name switch
        {
            "Exempelmakare" => true,
            "Exempelmakare, inne" => false,
            _ => null,
        }).ShouldBe(expected);

    // A line of a CV can be as long as the CV. The number of beginnings that are read must not follow it.
    [Fact]
    public void AVeryLongLine_IsReadAFixedNumberOfTimes()
    {
        var asked = 0;

        Rule.WithoutAlternatives("Exempelmakare" + string.Concat(Enumerable.Repeat(", x", 5_000)), name =>
        {
            asked++;
            return name == "Exempelmakare" ? true : null;
        }).ShouldBeNull();

        asked.ShouldBeLessThan(200);
    }

    [Fact]
    public void ASlashBeforeADigit_SeparatesAlternatives() =>
        Rule.HeadsOf("Exempelantikvarie/1:e exempelantikvarie").ShouldBe(["Exempelantikvarie", "1:e exempelantikvarie"]);

    [Fact]
    public void ASlashBeforeALowercaseLetter_ContinuesTheAlternative() =>
        Rule.HeadsOf("Föreståndare exempelcamping/stugby/vandrarhem")
            .ShouldBe(["Föreståndare exempelcamping/stugby/vandrarhem"]);

    [Fact]
    public void AHeadOfSeveralWords_KeepsItsStopWord() =>
        Rule.HeadsOf("Lärare i exempelskolan, årskurs 1-6").ShouldBe(["Lärare i exempelskolan"]);

    [Fact]
    public void AnAndBetweenTwoWords_DoesNotSeparateAlternatives() =>
        Rule.HeadsOf("Exempelbagare och exempelkonditor").ShouldBe(["Exempelbagare och exempelkonditor"]);

    [Fact]
    public void ASuspendedHyphenInAQualifier_StaysInTheQualifier() =>
        Rule.HeadsOf("Exempelingenjör, väg- och exempelbyggnad").ShouldBe(["Exempelingenjör"]);

    // Declared unreachable: no name of the snapshot has an alternative that opens with a qualifier or is
    // empty (OccupationNameHeadRuleSnapshotTests reads every name). If one arrived it gives no head.
    [Theory]
    [InlineData(", exempelinriktning")]
    [InlineData(" (exempel)")]
    [InlineData("/")]
    [InlineData("")]
    public void AnAlternativeWithNoTextBeforeItsQualifier_GivesNoHead(string label) =>
        Rule.HeadsOf(label).ShouldBeEmpty();

    [Fact]
    public void AnEmptyAlternativeBesideANamedOne_GivesOnlyTheNamedHead() =>
        Rule.HeadsOf("Exempelmakare/").ShouldBe(["Exempelmakare"]);

    // The separator, the continuation and the openers are the rule's data, not the parse's.
    [Fact]
    public void ARuleWithOtherData_ReadsByItsOwnSeparatorAndOpeners()
    {
        var other = new OccupationNameHeadRule("|", false, [" - "]);

        other.HeadsOf("Exempelyrke - inriktning|annat exempelyrke, kvar/också kvar")
            .ShouldBe(["Exempelyrke", "annat exempelyrke, kvar/också kvar"]);
    }

    [Fact]
    public void ARuleWhoseAlternativeNeverContinues_SplitsAtEverySeparator()
    {
        var other = new OccupationNameHeadRule("/", false, [", "]);

        other.HeadsOf("Föreståndare exempelcamping/stugby").ShouldBe(["Föreståndare exempelcamping", "stugby"]);
    }

    // Declared unreachable: the loader refuses both before it builds the rule.
    [Fact]
    public void TheRule_RefusesAnEmptySeparator() =>
        Should.Throw<ArgumentException>(() => new OccupationNameHeadRule("", true, [", "]));

    [Fact]
    public void TheRule_RefusesAnEmptyQualifierOpener() =>
        Should.Throw<ArgumentException>(() => new OccupationNameHeadRule("/", true, [", ", ""]));
}
