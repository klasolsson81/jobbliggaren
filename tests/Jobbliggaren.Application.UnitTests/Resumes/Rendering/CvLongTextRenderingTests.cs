using System.Diagnostics;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Infrastructure.Resumes.Rendering;
using Shouldly;
using UglyToad.PdfPig;

namespace Jobbliggaren.Application.UnitTests.Resumes.Rendering;

// #2538: a long text is laid out in several blocks, and nothing of it is lost.
public class CvLongTextRenderingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(CvDocumentComposer.MaxBlockLength, 1)]
    [InlineData(CvDocumentComposer.MaxBlockLength + 1, 2)]
    public void Parts_SplitsOnlyATextOverTheBlockLength(int length, int parts) =>
        CvDocumentComposer.Parts(new string('a', length)).Count().ShouldBe(parts);

    [Fact]
    public void Parts_EndsAtALineBreakThenAtASpaceThenBetweenCharacters_AndKeepsEverything()
    {
        const int Max = CvDocumentComposer.MaxBlockLength;
        var lines = string.Join('\n', Enumerable.Range(0, 3_000).Select(i => $"rad {i}"));
        var words = string.Join(' ', Enumerable.Range(0, 3_000).Select(i => $"ord{i}"));
        var emoji = "a" + string.Concat(Enumerable.Repeat("\U0001F600", Max));

        string.Join('\n', CvDocumentComposer.Parts(lines)).ShouldBe(lines);
        string.Concat(CvDocumentComposer.Parts(words)).ShouldBe(words);
        string.Concat(CvDocumentComposer.Parts(emoji)).ShouldBe(emoji);

        CvDocumentComposer.Parts(words).SkipLast(1).ShouldAllBe(part => part.EndsWith(' '));
        CvDocumentComposer.Parts(emoji).ShouldAllBe(part => !char.IsHighSurrogate(part.Last()));
        foreach (var text in new[] { lines, words, emoji, "\n" + new string('a', 3 * Max), new string('\n', 3 * Max) })
            CvDocumentComposer.Parts(text).ShouldAllBe(part => part.Length > 0 && part.Length <= Max);
    }

    [Theory]
    [InlineData(nameof(CvTemplate.Klar))]
    [InlineData(nameof(CvTemplate.MorkPanel))]
    public async Task RenderAsync_ALongSkillList_ShowsEverySkill(string template)
    {
        // Over one block, both in the group and beside it.
        var skills = Enumerable.Range(0, 1_200).Select(i => $"Kompetens{i:D4}").ToList();
        var content = new ResumeContent(
            new PersonalInfo("Anna", null, null, null),
            skills: [.. skills.Select(s => new Skill(s, null))],
            skillGroups: [new SkillGroup("Teknik", [.. skills.Take(600)])]);

        var rendered = await new CvRenderer().RenderAsync(
            content, ResumeLanguage.Sv,
            CvTemplateOptions.Default with { Template = CvTemplate.FromName(template) }, RenderProfile.Visual, Ct);

        using var pdf = PdfDocument.Open(rendered.PdfBytes);
        var text = string.Concat(pdf.GetPages().SelectMany(p => p.Letters).Select(l => l.Value))
            .Replace(" ", string.Empty, StringComparison.Ordinal);
        text.ShouldContain("Teknik:");
        skills.ShouldAllBe(skill => text.Contains(skill, StringComparison.Ordinal));
    }

    // A CV at both bounds, where the text is the kind that costs most. Seconds and not minutes is the claim;
    // the limit is wide because the test shares its computer with others.
    [Fact]
    public async Task RenderAsync_ACvAtBothBounds_IsDoneInSeconds()
    {
        var line = string.Concat(Enumerable.Repeat("a\u05D0 ", 7))[..19];
        var text = string.Join('\n', Enumerable.Repeat(line, 9_990));
        CvSize.Of(text).Validate().IsSuccess.ShouldBeTrue();
        var content = new ResumeContent(
            new PersonalInfo("Anna", null, null, null),
            experiences: [new Experience("Bolag", "Roll", null, null, text)]);

        var started = Stopwatch.GetTimestamp();
        await new CvRenderer().RenderAsync(content, ResumeLanguage.Sv, CvTemplateOptions.Default, RenderProfile.Visual, Ct);

        Stopwatch.GetElapsedTime(started).ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }
}
