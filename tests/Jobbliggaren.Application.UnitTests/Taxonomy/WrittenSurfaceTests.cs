using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2368, ADR 0213: the cases that define when a surface stands as written.
/// <c>tools/skill-additions/measure.mjs --self-test</c> runs the same file, so the rule a word was measured with
/// is the rule the product reads it with.
/// </summary>
public sealed class WrittenSurfaceTests
{
    private const string CasesResourceName = "Jobbliggaren.Application.UnitTests.Taxonomy.stands-as-written.cases.json";

    [Fact]
    public void EveryCase_OfTheSharedFile_Holds()
    {
        var cases = ReadCases();

        cases.Count.ShouldBeGreaterThanOrEqualTo(50, "The shared file no longer holds the cases this test reads.");
        cases.Where(c => new WrittenSurface(c.Surface).StandsIn(c.Text) != c.Stands)
            .Select(c => $"{c.Surface.Text} in \"{c.Text}\" should give {c.Stands}")
            .ShouldBeEmpty();
    }

    // Two edges the shared file does not hold: the ends of the text, and a blank that is no space.
    [Theory]
    [InlineData("", false)]
    [InlineData("agila", false)]
    [InlineData("agila ", false)]
    [InlineData("agila\u00A0arbetssätt", true)]
    [InlineData("agila\tarbetssätt", true)]
    [InlineData("agila\r\narbetssätt", false)]
    public void ASurfaceOfTwoWords_NeedsBothOnOneLine(string text, bool stands) =>
        new WrittenSurface(new SkillAdditionSurface("agila arbetssätt", CapitalOnly: false, [])).StandsIn(text)
            .ShouldBe(stands);

    // The word after the match is read to its end.
    [Theory]
    [InlineData("Azure DevOpsmiljö", true)]
    [InlineData("Azure DevOps-miljö", false)]
    [InlineData("Azure - DevOps", false)]
    [InlineData("Azure/DevOps", true)]
    [InlineData("Azure", true)]
    public void OnlyTheListedWord_KeepsASurfaceFromStanding(string text, bool stands) =>
        new WrittenSurface(new SkillAdditionSurface("Azure", CapitalOnly: false, ["DevOps"])).StandsIn(text)
            .ShouldBe(stands);

    private static List<Case> ReadCases()
    {
        using var stream = typeof(WrittenSurfaceTests).Assembly.GetManifestResourceStream(CasesResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {CasesResourceName} is missing.");
        using var document = JsonDocument.Parse(stream);
        return
        [
            .. document.RootElement.GetProperty("cases").EnumerateArray().Select(c =>
            {
                var surface = c.GetProperty("surface");
                return new Case(
                    new SkillAdditionSurface(
                        surface.GetProperty("text").GetString()!,
                        surface.GetProperty("capitalOnly").GetBoolean(),
                        surface.TryGetProperty("notBefore", out var words)
                            ? [.. words.EnumerateArray().Select(w => w.GetString()!)]
                            : []),
                    c.GetProperty("text").GetString()!,
                    c.GetProperty("stands").GetBoolean());
            }),
        ];
    }

    private sealed record Case(SkillAdditionSurface Surface, string Text, bool Stands);
}
