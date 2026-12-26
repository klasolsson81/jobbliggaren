namespace Jobbliggaren.Domain.Resumes.Parsing;

/// <summary>
/// The kontakt section of a parsed CV. Every field is optional — a deterministic
/// parse extracts what it can find and is honest about the rest (no synthesised
/// values, CLAUDE.md §5). This is CV-PII: it is persisted only inside the
/// field-encryption pipeline (ADR 0074 Invariant 3).
/// </summary>
/// <param name="Links">
/// The profile links read in the contact part (#2356, ADR 0215), at most
/// <see cref="PersonalInfo.MaxLinks"/>, each as the user wrote it. Text that would otherwise stand in
/// the preamble, so what is shown of an import goes through <see cref="ParsedResume.LinksToShow"/>.
/// </param>
public sealed record ParsedContact(
    string? FullName,
    string? Email,
    string? Phone,
    string? Location,
    IReadOnlyList<string>? Links = null)
{
    // One instance for every empty list, so two contacts without links stay equal by value.
    public IReadOnlyList<string> Links { get; init; } = Links is { Count: > 0 } ? Links : [];

    public static ParsedContact Empty { get; } = new(null, null, null, null);
}
