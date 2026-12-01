using Jobbliggaren.QA.Corpus.Harness;
using Jobbliggaren.QA.Corpus.Layout;
using Shouldly;

namespace Jobbliggaren.QA.Corpus;

/// <summary>
/// The writer-side half of the null-heading split (#2357, senior-cto-advisor 2026-12-01 R2): over every
/// layout arm's real parse, every typed entry carries the heading it was read under. Only an artifact
/// stored before the carrier existed has an entry without one, and the automatic save never moves such
/// an entry; this test is what makes "a fresh parse never yields null" a measured fact rather than a
/// declaration. Production-touching by design: a segmenter path that writes an entry without its
/// heading turns it red, and red is the right answer, because that entry would silently stay blocked.
/// </summary>
public sealed class SectionHeadingCarrierCorpusTests
{
    [Fact]
    public async Task EveryEntryOfEveryLayoutArm_CarriesTheHeadingItWasReadUnder()
    {
        var ct = TestContext.Current.CancellationToken;
        var withoutHeading = new List<string>();
        var entriesSeen = 0;

        foreach (var layoutCase in LayoutCaseCatalog.All)
        {
            var o = await CvChainProbe.RunAsync(
                layoutCase.FileName, layoutCase.ContentType, layoutCase.Render(layoutCase.Model), ct);
            var content = o.Parsed?.Content;
            if (content is null)
                continue;

            entriesSeen += content.Experience.Count + content.Education.Count;
            withoutHeading.AddRange(content.Experience
                .Where(e => e.SectionHeading is null)
                .Select(_ => $"{layoutCase.Id}: an experience"));
            withoutHeading.AddRange(content.Education
                .Where(e => e.SectionHeading is null)
                .Select(_ => $"{layoutCase.Id}: an education"));
        }

        // Non-vacuity: a run that parsed nothing would pass over nothing.
        entriesSeen.ShouldBeGreaterThan(0);
        withoutHeading.ShouldBeEmpty(
            "A typed entry was written without the heading it was read under: "
            + string.Join(", ", withoutHeading));
    }
}
