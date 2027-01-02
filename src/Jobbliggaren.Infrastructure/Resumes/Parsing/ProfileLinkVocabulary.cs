using System.Collections.Frozen;
using System.Text.Json;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The words and addresses <see cref="ProfileLinkReader"/> knows a profile link by (#2356). Vocabulary,
/// so it is a versioned data file, and the file's note says what each list is for.
/// </summary>
internal sealed record ProfileLinkVocabulary(
    int Version,
    FrozenSet<string> ServiceLabels,
    FrozenSet<string> SiteLabels,
    IReadOnlyList<ProfileLinkVocabulary.ProfileAddress> Addresses,
    FrozenSet<string> TopDomains,
    FrozenSet<string> TopDomainsAfterWww,
    FrozenSet<string> Captions,
    FrozenSet<string> PhoneCaptions,
    FrozenSet<string> WordsForAnother,
    FrozenSet<string> WordsBeforeAName,
    FrozenSet<string> WordsAboutTheUser,
    IReadOnlyList<string> StreetEndings,
    FrozenSet<string> WordsBeforeAPlace,
    FrozenSet<string> PersonalHeadings)
{
    /// <summary>Where a service keeps a person's page: a host and the start of the path.</summary>
    internal sealed record ProfileAddress(string Host, string Path);

    private const string ResourceName =
        "Jobbliggaren.Infrastructure.Resumes.Parsing.profile-links.v1.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly Lazy<ProfileLinkVocabulary> LazyShipped = new(Load);

    internal static ProfileLinkVocabulary Shipped => LazyShipped.Value;

    private static ProfileLinkVocabulary Load()
    {
        using var stream = typeof(ProfileLinkVocabulary).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource missing: {ResourceName}.");
        var file = JsonSerializer.Deserialize<LinksFile>(stream, JsonOptions);
        if (file is not
            {
                Version: > 0, ServiceLabels.Count: > 0, SiteLabels.Count: > 0, Addresses.Count: > 0,
                TopDomains.Count: > 0, TopDomainsAfterWww.Count: > 0, Captions.Count: > 0, PhoneCaptions.Count: > 0,
                WordsForAnother.Count: > 0, WordsBeforeAName.Count: > 0, WordsAboutTheUser.Count: > 0, StreetEndings.Count: > 0,
                WordsBeforeAPlace.Count: > 0, PersonalHeadings.Count: > 0
            })
        {
            throw new InvalidOperationException($"{ResourceName} lacks a version or one of its lists.");
        }

        return new ProfileLinkVocabulary(
            file.Version,
            file.ServiceLabels.ToFrozenSet(StringComparer.Ordinal),
            file.SiteLabels.ToFrozenSet(StringComparer.Ordinal),
            [.. file.Addresses.Select(ToAddress)],
            file.TopDomains.ToFrozenSet(StringComparer.Ordinal),
            file.TopDomainsAfterWww.ToFrozenSet(StringComparer.Ordinal),
            file.Captions.Concat(file.PhoneCaptions).ToFrozenSet(StringComparer.Ordinal),
            file.PhoneCaptions.ToFrozenSet(StringComparer.Ordinal),
            file.WordsForAnother.ToFrozenSet(StringComparer.Ordinal),
            file.WordsBeforeAName.ToFrozenSet(StringComparer.Ordinal),
            file.WordsAboutTheUser.ToFrozenSet(StringComparer.Ordinal),
            file.StreetEndings,
            file.WordsBeforeAPlace.ToFrozenSet(StringComparer.Ordinal),
            file.PersonalHeadings.ToFrozenSet(StringComparer.Ordinal));
    }

    private static ProfileAddress ToAddress(string entry)
    {
        var slash = entry.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && entry.EndsWith('/')
            ? new ProfileAddress(entry[..slash], entry[slash..])
            : throw new InvalidOperationException($"{ResourceName}: '{entry}' is not a host and the start of a path.");
    }

    private sealed record LinksFile(
        int Version,
        IReadOnlyList<string> ServiceLabels,
        IReadOnlyList<string> SiteLabels,
        IReadOnlyList<string> Addresses,
        IReadOnlyList<string> TopDomains,
        IReadOnlyList<string> TopDomainsAfterWww,
        IReadOnlyList<string> Captions,
        IReadOnlyList<string> PhoneCaptions,
        IReadOnlyList<string> WordsForAnother,
        IReadOnlyList<string> WordsBeforeAName,
        IReadOnlyList<string> WordsAboutTheUser,
        IReadOnlyList<string> StreetEndings,
        IReadOnlyList<string> WordsBeforeAPlace,
        IReadOnlyList<string> PersonalHeadings);
}
