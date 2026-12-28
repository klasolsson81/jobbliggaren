using Jobbliggaren.Application.Resumes.Commands.ImportResume;

namespace Jobbliggaren.Application.Resumes.Queries;

public sealed record ResumeDetailDto(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ResumeVersionDto> Versions,
    // The persisted template options (Fas 4b PR-8b 8b.2, ADR 0096) — the substrate that
    // drives GET /{id}/render plus the persisted-state ATS label. The mallbyggare consumer
    // was retired (CV-pivot 2026-07-16, ADR 0112); the options stay load-bearing for render.
    CvTemplateOptionsDto TemplateOptions,
    // The CV's saved language, "Sv" or "En" (ADR 0191): the review page's language choice shows it.
    string Language,
    // The parts of the uploaded file the reader did not read (#2556), from the import this CV was saved from. None
    // once that import is purged, 30 days after the CV was saved (ParsedResumeRetentionJob).
    UnreadPartsDto Unread,
    // Whether that file was a PDF, by its name. False once the import is purged.
    bool ImportedFromPdf);
