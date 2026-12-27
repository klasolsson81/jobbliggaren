namespace Jobbliggaren.Application.Resumes.Queries;

/// <param name="Links">
/// The profile links, each as the user wrote it (#2356). On a write, null means "not stated": the
/// handler keeps the links the CV already has, so a client that does not know the field cannot erase
/// them. An empty list removes them.
/// </param>
public sealed record PersonalInfoDto(
    string? FullName,
    string? Email,
    string? Phone,
    string? Location,
    IReadOnlyList<string>? Links = null);
