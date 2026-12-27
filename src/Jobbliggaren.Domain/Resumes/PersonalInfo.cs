namespace Jobbliggaren.Domain.Resumes;

/// <param name="Links">
/// The profile links of the CV (#2356, ADR 0215): LinkedIn, GitHub, a portfolio. Each is the text the
/// user wrote, label included ("LinkedIn: testa-testsson"). It is never completed to an address, never
/// opened and never judged. Null, and a stored CV from before the field existed, read as no links.
/// </param>
public sealed record PersonalInfo(
    string? FullName,
    string? Email,
    string? Phone,
    string? Location,
    IReadOnlyList<string>? Links = null)
{
    /// <summary>The most profile links one CV holds.</summary>
    public const int MaxLinks = 5;

    /// <summary>The most characters one profile link holds.</summary>
    public const int MaxLinkLength = 200;

    // One instance for every empty list, so two contacts without links stay equal by value.
    public IReadOnlyList<string> Links { get; init; } = Links is { Count: > 0 } ? Links : [];

    /// <summary>
    /// Whether an e-mail address, a phone number, a name or a place is present. A link alone does not
    /// make a contact section (#2356).
    /// </summary>
    public bool HasContactField() =>
        !string.IsNullOrWhiteSpace(FullName) || !string.IsNullOrWhiteSpace(Email)
        || !string.IsNullOrWhiteSpace(Phone) || !string.IsNullOrWhiteSpace(Location);
}
