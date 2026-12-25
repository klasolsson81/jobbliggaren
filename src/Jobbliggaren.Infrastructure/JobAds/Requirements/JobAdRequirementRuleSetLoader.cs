using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.JobAds.Requirements;

namespace Jobbliggaren.Infrastructure.JobAds.Requirements;

/// <summary>
/// #2484 (ADR 0213) — loads the requirement rules (<c>job-ad-requirement-rules.v1.json</c>) from the assembly. Every
/// shape check fails loud at host build, because a malformed rule set is a public page that silently quotes nothing, or
/// quotes the wrong lines: a key the loader does not map, a missing list, a pattern that does not compile under the
/// linear-time engine, or a threshold that admits nothing.
/// </summary>
internal static class JobAdRequirementRuleSetLoader
{
    internal const string ResourceName = "Jobbliggaren.Infrastructure.JobAds.Requirements.job-ad-requirement-rules.v1.json";

    // Linear-time matching over third-party text (no backtracking).
    internal const RegexOptions PatternOptions = CaseSensitiveOptions | RegexOptions.IgnoreCase;

    // For a pattern in which a capital letter carries the meaning: IgnoreCase makes \p{Lu} match any cased letter.
    private const RegexOptions CaseSensitiveOptions = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;

    // A backstop only: the engine is what bounds the work. The limit is wall-clock time, so a stalled machine can reach
    // it, and the ad is then served without the section. It stays well under the time the web waits for this read
    // (five seconds, and two and a half in its probe), so that running out costs the section and never the page.
    internal static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    private static readonly Regex DeclaredVersionShape = new(@"^[0-9]+(\.[0-9]+){0,2}\z", RegexOptions.CultureInvariant, MatchTimeout);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    internal static JobAdRequirementRuleSet Load()
    {
        using var stream = typeof(JobAdRequirementRuleSetLoader).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded requirement rules missing: {ResourceName}. Check <EmbeddedResource> in Jobbliggaren.Infrastructure.csproj.");
        return LoadFrom(stream);
    }

    /// <summary>Test seam: drives a synthetic file through the real checks.</summary>
    internal static JobAdRequirementRuleSet LoadFrom(Stream stream)
    {
        JobAdRequirementRuleSetFile file;
        try
        {
            file = JsonSerializer.Deserialize<JobAdRequirementRuleSetFile>(stream, JsonOptions) ?? throw Fail("deserialised to null");
        }
        catch (JsonException e)
        {
            throw Fail("is not a rule file: a key it does not map, at any level, or a value of the wrong shape", e);
        }

        Require(DeclaredVersionShape.IsMatch(file.RuleSetVersion), "has no ruleSetVersion of the form major[.minor[.patch]]");
        Require(file.MinQuoteLength > 0 && file.MaxQuoteLength >= file.MinQuoteLength, "has quote lengths that admit no quote");

        var sentenceBoundary = Compile("sentenceBoundary", file.SentenceBoundary, CaseSensitiveOptions);
        Require(
            sentenceBoundary.GetGroupNames().Contains(JobAdRequirementRuleSet.SentenceEndGroup),
            $"has a sentenceBoundary without an '{JobAdRequirementRuleSet.SentenceEndGroup}' group");

        return new JobAdRequirementRuleSet(
            file.RuleSetVersion,
            file.MinQuoteLength,
            file.MaxQuoteLength,
            Positive("maxQuotesPerKind", file.MaxQuotesPerKind),
            Positive("maxBlockItems", file.MaxBlockItems),
            Positive("minSpacedItems", file.MinSpacedItems),
            Positive("maxHeadingLength", file.MaxHeadingLength),
            Positive("maxSectionLength", file.MaxSectionLength),
            Positive("proseLength", file.ProseLength),
            Positive("minCapitalLetters", file.MinCapitalLetters),
            Positive("maxDescriptionLength", file.MaxDescriptionLength),
            ToKind("required", file.Required),
            ToKind("merit", file.Merit),
            CompileAll("sectionHeadings", file.SectionHeadings),
            Compile("sectionPrefix", file.SectionPrefix),
            Compile("keyValueLine", file.KeyValueLine, CaseSensitiveOptions),
            Compile("contactLine", file.ContactLine),
            Compile("runningTextLine", file.RunningTextLine),
            Compile("openTail", file.OpenTail),
            Compile("blockEnd", file.BlockEnd),
            Compile("closedLine", file.ClosedLine),
            Compile("bullet", file.Bullet, CaseSensitiveOptions),
            sentenceBoundary,
            Characters("lineOpeners", file.LineOpeners),
            Characters("headingTrimStart", file.HeadingTrimStart),
            Characters("headingTrimEnd", file.HeadingTrimEnd),
            Characters("tokenTrimStart", file.TokenTrimStart),
            ToAbbreviations(file.Abbreviations));
    }

    private static JobAdRequirementKindRules ToKind(string name, JobAdRequirementKindFile kind) => new(
        CompileAll($"{name}.cues", kind.Cues),
        CompileAll($"{name}.negations", kind.Negations),
        CompileAll($"{name}.headings", kind.Headings));

    private static List<Regex> CompileAll(string name, IReadOnlyList<string> patterns)
    {
        Require(patterns.Count > 0, $"has no {name}");
        return patterns.Select((pattern, index) => Compile($"{name}[{index}]", pattern)).ToList();
    }

    private static Regex Compile(string name, string? pattern, RegexOptions options = PatternOptions)
    {
        Require(!string.IsNullOrWhiteSpace(pattern), $"has an empty pattern at {name}");
        try
        {
            return new Regex(pattern!, options, MatchTimeout);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            throw Fail($"has a pattern at {name} that does not compile under the linear-time engine", e);
        }
    }

    /// <summary>The reader looks a word up in lower case and up to its full stop, so any other entry could never match.</summary>
    private static HashSet<string> ToAbbreviations(IReadOnlyList<string> abbreviations)
    {
        Require(abbreviations.Count > 0, "has no abbreviations");
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var abbreviation in abbreviations)
        {
            Require(
                abbreviation is not null
                && abbreviation.EndsWith('.')
                && !abbreviation.Any(char.IsWhiteSpace)
                && !abbreviation.Any(char.IsUpper),
                "has an abbreviation that is not one lower-case word ending in a full stop");
            Require(set.Add(abbreviation!), "names one abbreviation twice");
        }

        return set;
    }

    private static int Positive(string name, int value)
    {
        Require(value > 0, $"has no positive {name}");
        return value;
    }

    private static string Characters(string name, string value)
    {
        Require(value.Length > 0, $"has no {name}");
        return value;
    }

    private static void Require(bool condition, string what)
    {
        if (!condition)
            throw Fail(what);
    }

    private static InvalidOperationException Fail(string what, Exception? inner = null) =>
        new($"The job ad requirement rule set {what}.", inner);
}

/// <summary>Deserialisation form; the JSON member names stay in Infrastructure. The top-level <c>"//"</c> key is
/// maintainer documentation: mapped, so that every other unmapped key at any level fails the load, and read by nothing.</summary>
internal sealed record JobAdRequirementRuleSetFile
{
    [JsonPropertyName("//")]
    public string? MaintainerNote { get; init; }

    [JsonPropertyName("ruleSetVersion")]
    public string RuleSetVersion { get; init; } = "";

    [JsonPropertyName("minQuoteLength")]
    public int MinQuoteLength { get; init; }

    [JsonPropertyName("maxQuoteLength")]
    public int MaxQuoteLength { get; init; }

    [JsonPropertyName("maxQuotesPerKind")]
    public int MaxQuotesPerKind { get; init; }

    [JsonPropertyName("maxBlockItems")]
    public int MaxBlockItems { get; init; }

    [JsonPropertyName("minSpacedItems")]
    public int MinSpacedItems { get; init; }

    [JsonPropertyName("maxHeadingLength")]
    public int MaxHeadingLength { get; init; }

    [JsonPropertyName("maxSectionLength")]
    public int MaxSectionLength { get; init; }

    [JsonPropertyName("proseLength")]
    public int ProseLength { get; init; }

    [JsonPropertyName("minCapitalLetters")]
    public int MinCapitalLetters { get; init; }

    [JsonPropertyName("maxDescriptionLength")]
    public int MaxDescriptionLength { get; init; }

    [JsonPropertyName("required")]
    public JobAdRequirementKindFile Required { get; init; } = new();

    [JsonPropertyName("merit")]
    public JobAdRequirementKindFile Merit { get; init; } = new();

    [JsonPropertyName("sectionHeadings")]
    public IReadOnlyList<string> SectionHeadings { get; init; } = [];

    [JsonPropertyName("sectionPrefix")]
    public string SectionPrefix { get; init; } = "";

    [JsonPropertyName("keyValueLine")]
    public string KeyValueLine { get; init; } = "";

    [JsonPropertyName("contactLine")]
    public string ContactLine { get; init; } = "";

    [JsonPropertyName("runningTextLine")]
    public string RunningTextLine { get; init; } = "";

    [JsonPropertyName("openTail")]
    public string OpenTail { get; init; } = "";

    [JsonPropertyName("blockEnd")]
    public string BlockEnd { get; init; } = "";

    [JsonPropertyName("closedLine")]
    public string ClosedLine { get; init; } = "";

    [JsonPropertyName("bullet")]
    public string Bullet { get; init; } = "";

    [JsonPropertyName("sentenceBoundary")]
    public string SentenceBoundary { get; init; } = "";

    [JsonPropertyName("lineOpeners")]
    public string LineOpeners { get; init; } = "";

    [JsonPropertyName("headingTrimStart")]
    public string HeadingTrimStart { get; init; } = "";

    [JsonPropertyName("headingTrimEnd")]
    public string HeadingTrimEnd { get; init; } = "";

    [JsonPropertyName("tokenTrimStart")]
    public string TokenTrimStart { get; init; } = "";

    [JsonPropertyName("abbreviations")]
    public IReadOnlyList<string> Abbreviations { get; init; } = [];
}

internal sealed record JobAdRequirementKindFile
{
    [JsonPropertyName("cues")]
    public IReadOnlyList<string> Cues { get; init; } = [];

    [JsonPropertyName("negations")]
    public IReadOnlyList<string> Negations { get; init; } = [];

    [JsonPropertyName("headings")]
    public IReadOnlyList<string> Headings { get; init; } = [];
}
