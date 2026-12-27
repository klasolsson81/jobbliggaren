using System.Text.Json.Serialization;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Queries.GetLatestPendingParsedResume;

/// <summary>How much of the file could be read (#2556). The web has a heading for each, see <c>pendingCvReadingSchema</c>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PendingCvReading>))]
public enum PendingCvReading
{
    /// <summary>All of it, as far as the import knows. An import from before the reader told of unread parts counts as this.</summary>
    Read,

    /// <summary>The CV's text, but not every page or part of the file.</summary>
    PartlyRead,

    /// <summary>No CV text at all.</summary>
    NoText,
}

internal static class PendingCvReadings
{
    // A reason that is not known to mean that the file was read never says that it was.
    public static PendingCvReading Of(ParseConfidence confidence) => confidence.Fallback switch
    {
        ParseFallbackReason.ScannedImageNoText or ParseFallbackReason.ExtractionFailed => PendingCvReading.NoText,
        ParseFallbackReason.None or ParseFallbackReason.NoSectionsDetected when !confidence.Unread.Any => PendingCvReading.Read,
        _ => PendingCvReading.PartlyRead,
    };
}
