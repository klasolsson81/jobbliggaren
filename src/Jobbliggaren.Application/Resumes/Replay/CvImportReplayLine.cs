using System.Text.Json;

namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>The one line a run prints: a fixed prefix and the record as JSON.</summary>
public static class CvImportReplayLine
{
    public const string Prefix = "JBL_CV_IMPORT_REPLAY ";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    public static string Format(CvImportReplayRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Prefix + JsonSerializer.Serialize(record, Options);
    }
}
