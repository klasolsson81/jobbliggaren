using Jobbliggaren.Application.Resumes.Commands.ImportResume;

namespace Jobbliggaren.Application.Resumes.Queries.GetCvProposalSource;

/// <summary>
/// The import the user's match-setup proposals come from (#2369). The two flags answer as the proposal
/// reads do, so a caller can say what it will offer before it reads the lists. No CV text.
/// </summary>
/// <param name="ParsedResumeId">The id <c>/parsed/{id}/occupations</c> and <c>/parsed/{id}/skills</c> take.</param>
/// <param name="SourceFileName">The uploaded file's name, personnummer-masked when it was stored.</param>
/// <param name="IsSaved">True when the import became a saved CV, false while it waits for review.</param>
/// <param name="CanStoreOriginal">False when the file is not stored because the reader could not read all of it (#2556).
/// <paramref name="Unread"/> names the pages when they are known.</param>
public sealed record CvProposalSourceDto(
    Guid ParsedResumeId,
    string SourceFileName,
    bool IsSaved,
    bool HasOccupationProposals,
    bool HasSkillProposals,
    bool CanStoreOriginal,
    UnreadPartsDto Unread);
