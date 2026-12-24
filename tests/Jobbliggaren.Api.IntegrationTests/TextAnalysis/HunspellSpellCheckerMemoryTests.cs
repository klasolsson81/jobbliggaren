using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.TextAnalysis;

/// <summary>
/// #2535: <see cref="HunspellSpellChecker"/> says which words it had to take apart, and remembers
/// the answer for those words alone.
/// </summary>
public class HunspellSpellCheckerMemoryTests
{
    [Theory]
    [InlineData("arbete", true, false)] // in the dictionary
    [InlineData("arbetade", true, false)] // an inflected form of a word in the dictionary
    [InlineData("utvecklingsprojektledare", true, true)] // put together by the dictionary
    [InlineData("produktionsredo", true, true)] // accepted by the compound fallback alone
    [InlineData("arbtade", false, true)] // rejected
    public void Examine_ShouldGiveTheSameOutcome_WhenTheWordIsAskedAgain(string word, bool isCorrect, bool takenApart)
    {
        using var checker = new HunspellSpellChecker();
        var expected = new SpellCheckOutcome(isCorrect, takenApart);

        checker.Examine(word, TextLanguage.Swedish).ShouldBe(expected);
        checker.Examine(word, TextLanguage.Swedish).ShouldBe(expected);

        checker.RememberedAnswers.ShouldBe(takenApart ? 1 : 0);
    }

    [Fact]
    public void Examine_ShouldKeepTheLanguagesApart()
    {
        using var checker = new HunspellSpellChecker();

        checker.Examine("although", TextLanguage.Swedish).IsCorrect.ShouldBeFalse();
        checker.Examine("although", TextLanguage.English).IsCorrect.ShouldBeTrue();
    }
}
