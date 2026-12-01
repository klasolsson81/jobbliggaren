using System.Diagnostics.CodeAnalysis;

namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>
/// The release commit the operator states for a run. The images carry no revision label, so the value
/// is stated, never measured; the runbook compares it with the box's own status. Only the normalised
/// form is ever kept: the raw input is not echoed.
/// </summary>
public sealed record StatedReleaseCommit
{
    private const int MinLength = 7;
    private const int MaxLength = 40;

    private StatedReleaseCommit(string value) => Value = value;

    /// <summary>7 to 40 lower-case hexadecimal characters.</summary>
    public string Value { get; }

    public static bool TryParse(string? raw, [NotNullWhen(true)] out StatedReleaseCommit? commit)
    {
        commit = null;
        if (raw is null)
            return false;

        var trimmed = raw.Trim();
        if (trimmed.Length is < MinLength or > MaxLength || !trimmed.All(char.IsAsciiHexDigit))
            return false;

        commit = new StatedReleaseCommit(trimmed.ToLowerInvariant());
        return true;
    }
}
