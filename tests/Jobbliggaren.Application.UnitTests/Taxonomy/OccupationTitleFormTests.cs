using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2365: how a CV's title is read into the titles it states, through the committed
/// <c>occupation-title-form.v1.json</c>. The malformed streams are declared unreachable: they assert how the
/// loader degrades if the committed file broke.
/// </summary>
public sealed class OccupationTitleFormTests
{
    private const string ArtefactResourceName = "Jobbliggaren.Infrastructure.Taxonomy.occupation-title-form.v1.json";

    // SHA-256 over formVersion, alternativeSeparator, each qualifier opener and then each leading modifier, in
    // the file's order, joined by a line feed. An occupation boundary of the counts-only replay (ADR 0197).
    private const string RecordedForm = "F1781A9220F99D8E85213D7157ABA20CA6810F726F045125E5713594402443A3";

    private const string WellFormed =
        """{"formVersion":"1","alternativeSeparator":"|","qualifierOpeners":[" - "],"leadingModifiers":["exempel"]}""";

    private static readonly OccupationTitleForm Form = OccupationTitleFormLoader.Load();

    [Fact]
    public void TheForm_IsTheRecordedOne()
    {
        using var stream = typeof(OccupationTitleFormLoader).Assembly.GetManifestResourceStream(ArtefactResourceName)!;
        using var artefact = JsonDocument.Parse(stream);
        var root = artefact.RootElement;

        root.EnumerateObject().Select(p => p.Name).ShouldBe(
            ["formVersion", "alternativeSeparator", "qualifierOpeners", "leadingModifiers"], ignoreOrder: true);
        string[] values =
        [
            root.GetProperty("formVersion").GetString()!,
            root.GetProperty("alternativeSeparator").GetString()!,
            .. root.GetProperty("qualifierOpeners").EnumerateArray().Select(v => v.GetString()!),
            .. root.GetProperty("leadingModifiers").EnumerateArray().Select(v => v.GetString()!),
        ];
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values)))).ShouldBe(RecordedForm);
    }

    // A line of a CV can be as long as the CV. What it costs to read must follow its length and not its square:
    // copying the rest for each leading word would allocate well over a hundred megabytes here.
    [Fact]
    public void AVeryLongRowOfLeadingWords_IsReadInOnePass()
    {
        var title = string.Concat(Enumerable.Repeat("vikarie  ", 5_000)) + "webbutvecklare";
        var before = GC.GetAllocatedBytesForCurrentThread();

        Form.WithoutLeadingModifiers(title).ShouldBe("webbutvecklare");

        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(5_000_000);
    }

    [Theory]
    [InlineData("Lastbilschaufför", "Lastbilschaufför")]
    [InlineData("Lastbilschaufför, vikarie", "Lastbilschaufför")]
    [InlineData("Sjuksköterska (natt)", "Sjuksköterska")]
    [InlineData("Lastbilschaufför - Exempel Åkeri AB", "Lastbilschaufför")]
    [InlineData("Webbutvecklare – konsult", "Webbutvecklare")]
    [InlineData("Webbutvecklare | Exempelbolaget", "Webbutvecklare")]
    [InlineData("Undersköterska/Vårdbiträde", "Undersköterska", "Vårdbiträde")]
    [InlineData("lastbilschaufför / lagerarbetare", "lastbilschaufför", "lagerarbetare")]
    [InlineData("Junior webbutvecklare", "webbutvecklare")]
    [InlineData("Tf. senior webbutvecklare, 50 %", "webbutvecklare")]
    [InlineData("LEGITIMERAD sjuksköterska", "sjuksköterska")]
    // A hyphen inside a word separates nothing, and a modifier alone stays.
    [InlineData("Frontend-utvecklare", "Frontend-utvecklare")]
    [InlineData("Vikarie", "Vikarie")]
    [InlineData("Vikarierande vikarie", "vikarie")]
    // Not read further: what follows could be a trade's specialty, so the title is left as it stands.
    [InlineData("Lastbilschaufför CE", "Lastbilschaufför CE")]
    [InlineData("Lärare i matematik", "Lärare i matematik")]
    public void TitlesIn_ReadsTheTitlesTheFieldStates(string field, params string[] titles) =>
        Form.TitlesIn(field).ShouldBe(titles);

    [Fact]
    public void LoadFrom_AWellFormedStream_LoadsTheFormItDescribes() =>
        OccupationTitleFormLoader.LoadFrom(Stream(WellFormed))
            .TitlesIn("Exempel yrke - inriktning|annat yrke, kvar").ShouldBe(["yrke", "annat yrke, kvar"]);

    [Theory]
    [InlineData("null", "null")]
    [InlineData("""{"alternativeSeparator":"/","qualifierOpeners":[","],"leadingModifiers":["junior"]}""", "no formVersion")]
    [InlineData("""{"formVersion":"1","qualifierOpeners":[","],"leadingModifiers":["junior"]}""", "no alternativeSeparator")]
    [InlineData("""{"formVersion":"1","alternativeSeparator":"/","qualifierOpeners":[],"leadingModifiers":["junior"]}""", "no qualifierOpeners")]
    [InlineData("""{"formVersion":"1","alternativeSeparator":"/","qualifierOpeners":[","]}""", "no leadingModifiers")]
    [InlineData("""{"formVersion":"1","alternativeSeparator":"/","qualifierOpeners":[",",null],"leadingModifiers":["junior"]}""", "empty value in qualifierOpeners at entry 1")]
    [InlineData("""{"formVersion":"1","alternativeSeparator":"/","qualifierOpeners":[","],"leadingModifiers":["junior","Junior"]}""", "repeats a value in leadingModifiers at entry 1")]
    [InlineData("""{"formVersion":"1","alternativeSeparator":"/","qualifierOpeners":[","],"leadingModifiers":["under utbildning"]}""", "several words at entry 0")]
    public void LoadFrom_AMalformedArtefact_ThrowsNamingTheRule(string json, string named) =>
        Should.Throw<InvalidOperationException>(() => OccupationTitleFormLoader.LoadFrom(Stream(json)))
            .Message.ShouldContain(named);

    private static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));
}
