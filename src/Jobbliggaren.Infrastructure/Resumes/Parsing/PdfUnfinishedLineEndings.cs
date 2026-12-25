using System.Collections.Frozen;
using System.Text.Json;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The words a finished line does not end in (#2349), read by <see cref="PdfLineJoiner"/>. Vocabulary,
/// so it is a versioned data file. Loaded on first use, because the reader process composes no
/// services; <c>PdfUnfinishedLineEndingsTests</c> loads the shipped file.
/// </summary>
internal static class PdfUnfinishedLineEndings
{
    private const string ResourceName =
        "Jobbliggaren.Infrastructure.Resumes.Parsing.pdf-unfinished-line-endings.v1.json";

    private static readonly Lazy<FrozenSet<string>> Words = new(() => Load().Words);

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// The word is on the list. Lower case only: a capital makes it a name or an opening word.
    /// </summary>
    internal static bool Contains(string word) => Words.Value.Contains(word);

    internal static (int Version, FrozenSet<string> Words) Load()
    {
        using var stream = typeof(PdfUnfinishedLineEndings).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource missing: {ResourceName}.");
        var file = JsonSerializer.Deserialize<EndingsFile>(stream, JsonOptions);
        if (file is not { Version: > 0, Sv.Count: > 0, En.Count: > 0 })
            throw new InvalidOperationException($"{ResourceName} lacks a version or one of its word lists.");

        return (file.Version, file.Sv.Concat(file.En).ToFrozenSet(StringComparer.Ordinal));
    }

    private sealed record EndingsFile(int Version, IReadOnlyList<string> Sv, IReadOnlyList<string> En);
}
