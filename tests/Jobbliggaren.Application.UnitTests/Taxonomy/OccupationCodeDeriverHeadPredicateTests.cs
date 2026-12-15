using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2367: the stemmed pass's head bound as a function of lexeme sets. Every set is what the Swedish
/// analyzer returns for the invented text beside it, and the heads are read by the committed rule.
/// </summary>
public sealed class OccupationCodeDeriverHeadPredicateTests
{
    private static readonly LocalTextAnalyzer Analyzer = new(new SnowballStemmer());

    private static readonly OccupationNameHeadRule Rule = OccupationNameHeadRuleLoader.Load();

    private static HashSet<string> Field(string text) =>
        Analyzer.ToLexemes(text, TextLanguage.Swedish).ToHashSet(StringComparer.Ordinal);

    private static List<IReadOnlyList<string>> HeadsOf(string occupationName) =>
        [.. Rule.HeadsOf(occupationName).Select(head => Analyzer.ToLexemes(head, TextLanguage.Swedish))];

    [Theory]
    [InlineData("Exempelutvecklare", "Exempelutvecklare, social inriktning")]
    [InlineData("Ledande exempelutvecklare på Exempelbolaget", "Exempelutvecklare/Exempelprogrammerare")]
    [InlineData("Exempelprogrammerare", "Exempelutvecklare/Exempelprogrammerare")]
    [InlineData("exempelutvecklaren", "Exempelutvecklare")]
    [InlineData("Ledande exempelmontör inom el", "Ledande exempelmontör, el")]
    [InlineData("Lärare exempelskolan", "Lärare i exempelskolan, årskurs 1-6")]
    public void AFieldThatHoldsEveryLexemeOfOneHead_IsAdmitted(string field, string occupationName) =>
        OccupationCodeDeriver.HoldsAWholeHead(Field(field), HeadsOf(occupationName)).ShouldBeTrue();

    [Theory]
    [InlineData("Exempelutveckling med social inriktning", "Exempelledare, social inriktning")]
    [InlineData("Ledande utvecklare", "Ledande exempelmontör, el")]
    [InlineData("IT-konsult", "PR-konsult")]
    [InlineData("Konsult", "PR-konsult")]
    [InlineData("Exempelmontör", "Ledande exempelmontör, el")]
    [InlineData("Exempelstugby AB", "Föreståndare exempelcamping/exempelstugby")]
    public void AFieldThatHoldsNoWholeHead_IsNotAdmitted(string field, string occupationName) =>
        OccupationCodeDeriver.HoldsAWholeHead(Field(field), HeadsOf(occupationName)).ShouldBeFalse();

    // Declared unreachable: every head of the snapshot has a lexeme (OccupationNameHeadRuleSnapshotTests
    // reads every name). A head of stop words alone has none, and every field would hold it.
    [Theory]
    [InlineData("Exempelutvecklare")]
    [InlineData("och")]
    [InlineData("")]
    public void AHeadWithNoLexeme_AdmitsNoField(string field)
    {
        var headOfStopWordsAlone = HeadsOf("Och, exempelinriktning");
        headOfStopWordsAlone.ShouldHaveSingleItem().ShouldBeEmpty();

        OccupationCodeDeriver.HoldsAWholeHead(Field(field), headOfStopWordsAlone).ShouldBeFalse();
    }

    [Fact]
    public void ANameWithNoHead_AdmitsNoField() =>
        OccupationCodeDeriver.HoldsAWholeHead(Field("Exempelutvecklare"), []).ShouldBeFalse();
}
