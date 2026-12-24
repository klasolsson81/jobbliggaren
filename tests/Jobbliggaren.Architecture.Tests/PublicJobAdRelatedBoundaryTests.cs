using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.JobAds.Queries.GetRelatedPublicJobAds;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// The related ads' wire (ADR 0182). The web parses the answer with a strict envelope over a strict row,
/// so a member the API adds or drops would leave the section out of every job page, and only in production: the smoke
/// runs against a stub that does not know the API. This holds the web's envelope to <see cref="RelatedPublicJobAdsDto"/>
/// and the row's keys to <see cref="PublicJobAdSummaryDto"/>.
/// </summary>
public class PublicJobAdRelatedBoundaryTests
{
    [Fact]
    public void TheWebEnvelopeIsTheStrictOneKeyListOfTheStrictRowSchema()
    {
        var schema = WebSource("src", "lib", "dto", "public-job-ad-related.ts");

        schema.ShouldContain("z.object({ items: z.array(publicJobAdSummarySchema) }).strict()",
            customMessage: "the envelope is no longer the strict one-key list of the summary row; update this test with it.");
        var row = Regex.Match(schema, @"publicJobAdSummarySchema = z\s*\.object\(\{(.*?)\}\)\s*\.strict\(\)", RegexOptions.Singleline);
        row.Success.ShouldBeTrue("the row is no longer a strict object; update this parse with it.");
        Regex.Matches(row.Groups[1].Value, @"^\s*(\w+):\s", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ShouldBe(
            typeof(PublicJobAdSummaryDto).GetProperties().Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..]),
            ignoreOrder: true);
        typeof(RelatedPublicJobAdsDto).GetProperties().Select(p => p.Name).ShouldBe(["Items"]);
        typeof(RelatedPublicJobAdsDto).GetProperty("Items")!.PropertyType
            .ShouldBe(typeof(IReadOnlyList<PublicJobAdSummaryDto>));
    }

    private static string WebSource(params string[] path) =>
        File.ReadAllText(Path.Combine([RepoRoot(), "web", "jobbliggaren-web", .. path]));

    // thisFile = <repo>/tests/Jobbliggaren.Architecture.Tests/PublicJobAdRelatedBoundaryTests.cs → up two = repo root.
    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));
}
