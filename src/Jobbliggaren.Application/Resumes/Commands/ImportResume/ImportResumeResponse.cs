using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Commands.ImportResume;

/// <summary>
/// The result surfaced to the caller after a CV import (F4-8). Carries the new
/// artifact id plus the explainable parse signals the UX needs (OQ5): the
/// confident-vs-degraded distinction, the personnummer-removal prompt (masked), and
/// the unconfirmed SSYK proposals. No CV-PII (no parsed content, no raw text) crosses
/// this boundary.
/// </summary>
/// <param name="CanStoreOriginal">Whether this file may be stored as an original at all: the reader read
/// all of it.</param>
public sealed record ImportResumeResponse(
    Guid ParsedResumeId,
    string DetectedLanguage,
    ParseConfidenceDto Confidence,
    PersonnummerScanDto Personnummer,
    IReadOnlyList<OccupationCandidate> OccupationProposal,
    bool CanStoreOriginal);

/// <summary>Document + per-section parse confidence (OQ5), explainable not opaque.</summary>
public sealed record ParseConfidenceDto(
    string Overall,
    bool RequiresManualReview,
    string Fallback,
    IReadOnlyList<SectionConfidenceDto> Sections,
    UnreadPartsDto Unread);

/// <summary>The parts of the file the reader did not read (#2556): a PDF's page numbers, and whether some other
/// part of a PDF or Word file was skipped. Numbers only.</summary>
public sealed record UnreadPartsDto(IReadOnlyList<int> Pages, bool HasOtherPart)
{
    public static UnreadPartsDto From(UnreadParts unread) => new(unread.Pages, unread.HasOtherPart);
}

/// <summary>One section's confidence verdict + cited (non-PII) evidence.</summary>
public sealed record SectionConfidenceDto(
    string Section,
    string Level,
    IReadOnlyList<string> Evidence);

/// <summary>PII-safe personnummer-scan summary: count, kinds and whether one was found outside the CV's main text (#2556),
/// never a raw value (ADR 0074 Invariant 1).</summary>
public sealed record PersonnummerScanDto(
    bool Found,
    int Count,
    IReadOnlyList<string> Kinds,
    bool FoundOutsideText)
{
    public static PersonnummerScanDto From(PersonnummerScanOutcome outcome) =>
        new(outcome.Found, outcome.Count, [.. outcome.Kinds.Select(kind => kind.ToString())], outcome.FoundOutsideText);
}
