using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2349: the shipped word list the wrap join reads.</summary>
public class PdfUnfinishedLineEndingsTests
{
    [Fact]
    public void TheShippedList_Loads_WithEveryWordWholeAndInLowerCase()
    {
        var (version, words) = PdfUnfinishedLineEndings.Load();

        version.ShouldBe(1);
        words.ShouldNotBeEmpty();
        words.ShouldAllBe(word => word.Length > 0 && word.All(char.IsLower));
    }

    // "hjälpte till", "satte på", "signed up": a finished line ends in these.
    [Theory]
    [InlineData("till")]
    [InlineData("i")]
    [InlineData("på")]
    [InlineData("med")]
    [InlineData("av")]
    [InlineData("för")]
    [InlineData("från")]
    [InlineData("om")]
    [InlineData("to")]
    [InlineData("in")]
    [InlineData("on")]
    [InlineData("up")]
    public void AWordThatIsAlsoAVerbParticle_IsNotOnTheList(string word) =>
        PdfUnfinishedLineEndings.Contains(word).ShouldBeFalse();
}
