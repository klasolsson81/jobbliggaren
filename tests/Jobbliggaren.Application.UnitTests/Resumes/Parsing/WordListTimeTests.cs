using System.Diagnostics;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// Runs alone in this test project. It waits on a clock, and beside the measurements that take every core two seconds
/// became more than thirty.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WordListTime
{
    public const string Name = "WordListTime";
}

/// <summary>#2465: how long a section with very many list items takes to read. Every text is invented.</summary>
[Collection(WordListTime.Name)]
public class WordListTimeTests
{
    private readonly HeadingDrivenResumeSegmenter _segmenter = CvParsingLexiconFixture.Segmenter();

    // Lines a hostile file can hold in any number. When the rule looked for a dated line above every group of items the
    // time grew with the square of the length: minutes for the four forms without a date. The first two still form such a
    // group, so they are the ones that fail if that search comes back.
    [Theory]
    [InlineData("", "*a|b, c|")]
    [InlineData("", "Kurs, Skola|*Handel|")]
    [InlineData("*x|", "-a|b;|")]
    [InlineData("", "a b.|*c|")]
    [InlineData("2020 - 2023|", "*a|b, c|")]
    [InlineData("2020 - 2023|Testledare, Exempel AB|", "*a|2017 - 2020|Testare, Prov AB|")]
    public void Segment_ManyGroupsOfItemsInOneSection_TakesLinearTime(string opening, string group)
    {
        var body = opening + string.Concat(Enumerable.Repeat(group, 16_000)).TrimEnd('|');
        var started = Stopwatch.GetTimestamp();

        Segment("Arbetslivserfarenhet", body);
        Segment("Utbildning", body);

        Stopwatch.GetElapsedTime(started).ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }

    private void Segment(string heading, string body)
    {
        string[] lines = ["Testa Testsson", heading, .. body.Split('|')];
        var text = string.Join('\n', lines.Select(line => line.TrimStart('*')));
        _segmenter.Segment(text, CvTextProvenance.For(text, [.. lines.Select(line => new CvLineProvenance(null, null, null, line.StartsWith('*')))]));
    }
}
