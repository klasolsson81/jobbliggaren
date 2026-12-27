using System.Text.Json;
using Jobbliggaren.Application.Resumes.Queries.GetLatestPendingParsedResume;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Queries;

/// <summary>
/// #2556: the card on /cv takes its heading from the value's name, and the web shows an unknown name as
/// <see cref="PendingCvReading.PartlyRead"/>. A value added here without a heading there fails this.
/// </summary>
public class PendingCvReadingMatchesTheWebTests
{
    [Theory]
    [InlineData("sv")]
    [InlineData("en")]
    public void EveryValue_HasAHeadingOnTheCard(string language)
    {
        using var pages = JsonDocument.Parse(File.ReadAllText(WebFile("messages", language, "pages.json")));
        var headings = pages.RootElement
            .GetProperty("cv").GetProperty("pending").GetProperty("heading")
            .EnumerateObject().Select(heading => heading.Name);

        headings.ShouldBe(Enum.GetNames<PendingCvReading>(), ignoreOrder: true);
    }

    [Fact]
    public void EveryValue_IsKnownToTheWeb()
    {
        var names = string.Join(", ", Enum.GetNames<PendingCvReading>().Select(name => $"\"{name}\""));

        File.ReadAllText(WebFile("src", "lib", "dto", "parsed-resume.ts"))
            .ShouldContain($"pendingCvReadingSchema = z.enum([{names}])");
    }

    private static string WebFile(params string[] path)
    {
        var relative = Path.Combine(["web", "jobbliggaren-web", .. path]);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
        }

        throw new FileNotFoundException($"Could not find {relative} by walking up from {AppContext.BaseDirectory}.");
    }
}
