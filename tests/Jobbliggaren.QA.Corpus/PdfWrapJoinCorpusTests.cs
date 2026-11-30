using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.QA.Corpus.Layout;
using Shouldly;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Jobbliggaren.QA.Corpus;

/// <summary>
/// #2353 D4 over every PDF arm of the layout corpus. The extractor measures every page (the GetText
/// mirror aligns), and its text equals the unjoined text except where a seam's <c>'\n'</c> became
/// <c>' '</c>. An arm declared <see cref="LayoutCase.ReadsInPageOrder"/> (#2365) holds the unjoined
/// text's lines, each whole, in the order the page shows them.
/// </summary>
public sealed class PdfWrapJoinCorpusTests
{
    public static TheoryData<string> PdfArms() =>
        [.. LayoutCaseCatalog.All.Where(c => c.ContentType == "application/pdf").Select(c => c.Id)];

    [Theory]
    [MemberData(nameof(PdfArms))]
    public void EveryPdfArm_IsMeasuredWhole_AndChangesOnlyAtJoinedSeams(string id)
    {
        var arm = LayoutCaseCatalog.All.Single(c => c.Id == id);
        var bytes = arm.Render(arm.Model);
        var unjoined = Unjoined(bytes);

        var result = new PdfPigOpenXmlCvTextExtractor().Extract(bytes, CvFileKind.Pdf, TestContext.Current.CancellationToken);

        var lineCount = result.RawText.Split('\n').Length;
        result.Provenance.LineCount.ShouldBe(lineCount);
        Enumerable.Range(0, lineCount).ShouldAllBe(line => result.Provenance[line].Measured);
        result.RawText.Length.ShouldBe(unjoined.Length);

        if (arm.ReadsInPageOrder)
        {
            var lines = result.RawText.Split('\n');
            lines.Order(StringComparer.Ordinal).ShouldBe(unjoined.Split('\n').Order(StringComparer.Ordinal));
            result.RawText.ShouldNotBe(unjoined);
            foreach (var (above, below) in PageOrder(arm.Model))
            {
                Array.IndexOf(lines, above).ShouldBeGreaterThanOrEqualTo(0);
                Array.IndexOf(lines, above).ShouldBeLessThan(Array.IndexOf(lines, below));
            }

            return;
        }

        Enumerable.Range(0, unjoined.Length)
            .Where(i => result.RawText[i] != unjoined[i] && !(unjoined[i] == '\n' && result.RawText[i] == ' '))
            .ShouldBeEmpty();

        if (arm.WrappedItems is not { } items)
        {
            result.RawText.ShouldBe(unjoined);
            return;
        }

        items.ShouldBeSubsetOf(result.RawText.Split('\n'));
        var spans = items.Select(item => (Start: result.RawText.IndexOf(item, StringComparison.Ordinal), item.Length)).ToList();
        Enumerable.Range(0, unjoined.Length)
            .Where(i => result.RawText[i] != unjoined[i])
            .ShouldAllBe(i => spans.Any(span => i > span.Start && i < span.Start + span.Length));
    }

    // What the page shows, whatever its stream holds: the name above the first heading, and each
    // section heading above the first line it heads.
    private static IEnumerable<(string Above, string Below)> PageOrder(CvModel m)
    {
        yield return (m.PersonName, m.Headings.Profile);
        yield return (m.Headings.Profile, m.ProfileLines[0]);
        yield return (m.Headings.Experience, $"{m.Employments[0].Role} - {m.Employments[0].Marker}");
        yield return (m.Headings.Education, $"{m.Educations[0].Degree} - {m.Educations[0].Marker}");
        yield return (m.Headings.Skills, m.Skills[0]);
        yield return (m.Headings.Languages, m.Languages[0]);
    }

    // The extraction before D4: GetText per page, pages joined by a line end, normalised.
    private static string Unjoined(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        var builder = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            var text = ContentOrderTextExtractor.GetText(page);
            if (text.Length > 0)
                builder.Append(text).Append('\n');
        }

        return builder.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
    }
}
