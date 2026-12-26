using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Review.Abstractions;

/// <summary>Which lifecycle stage supplied the review input (ADR 0093 §D8 — two adapters, one engine).</summary>
public enum CvReviewSourceKind
{
    /// <summary>Pre-promote import artifact (<c>ParsedResume</c>) — raw extraction substrate.</summary>
    Staging,

    /// <summary>Post-promote canonical content (<c>Resume</c>/<c>ResumeContent</c>) — linearized substrate.</summary>
    Canonical,
}

/// <summary>
/// The unified review-engine input (Fas 4b PR-4, ADR 0093 §D8): "reviewable content +
/// linear text + section geometry", independent of which aggregate supplied it. Built by
/// exactly two pure adapters — <see cref="FromParsed"/> (staging) and
/// <see cref="FromCanonical"/> (canonical) — so ONE rubric engine serves both lifecycle
/// stages without forking. Carries aggregate-sourced data ONLY; the knowledge-bank lists
/// and the NLP analyzer stay injected on the engine (the port surface remains NLP-free,
/// pinned by <c>CvReviewEngineLayerTests</c>).
/// </summary>
/// <remarks>
/// Honest-capability inputs (CTO-bind PR-4 Q6): <see cref="Personnummer"/> is the gate's
/// outcome for staging (the stored import scan, or today's scan of the composed content) and
/// the clean outcome for canonical: the canonical write paths run
/// <c>ResumeContentPersonnummerGuard</c> on every save, so B4 knows that the last save found
/// none. Neither is a claim that no personnummer exists in the text (#1811). <see cref="SourceFileName"/>/
/// <see cref="SourceContentType"/>/<see cref="ParseFallback"/> are null on the canonical
/// arm (no source file until PR-9's Form C) — the rules verdict honestly on absence.
/// CV-PII in transit — never persisted, never logged (ADR 0074 Invariant 3).
/// </remarks>
public sealed record CvReviewContext(
    CvReviewSourceKind Source,
    ReviewableCv Content,
    string LinearText,
    IReadOnlyList<ParsedSectionKind> DetectedSections,
    ResumeLanguage Language,
    PersonnummerScanOutcome Personnummer,
    string? SourceFileName,
    string? SourceContentType,
    ParseFallbackReason? ParseFallback,
    // Fas 4b PR-6b — non-PII PDF layout metrics for the geometry criteria (B2 page count,
    // D9 file size, E2 whitespace). Present on the staging arm from an analyzed import; null
    // on the canonical arm (no source file until PR-9's Form C) → the rules verdict
    // NotAssessed on absence (honest ceiling, never fabricate geometry).
    CvLayoutMetrics? Layout,
    // #2357 (dotnet-architect, 2026-12-01): where the CV's own free sections stand in
    // LinearText — GEOMETRY ONLY, the spans the linearizer already wrote. The engine reads a
    // span's first line, its heading, to know which typed kind of the user's text is held as free
    // text; a rule never reads a section's body through this (ADR 0109 §1: free sections stay
    // outside AllProse). Null on the staging arm, whose artifact records no such geometry in
    // RawText (honest capability, as Layout).
    IReadOnlyList<LinearSection>? FreeSectionSpans)
{
    /// <summary>The parts of the source file the reader did not read (#2556). None on the canonical arm.</summary>
    public UnreadParts Unread { get; init; } = UnreadParts.None;

    /// <summary>
    /// The staging adapter: the parsed CV reviews against its own raw extraction —
    /// <c>RawText</c> stays the pre-promote citation substrate (ADR 0093 §D8), the
    /// detected sections come from the parse confidence, and the period strings stay
    /// freeform (the engine date-parses them, exactly as before PR-4). The personnummer outcome
    /// is the one <see cref="AutoPromoteGate"/> reads for this artifact (#1811), so B4 and the gate's
    /// block reason cannot disagree about the same parse.
    /// </summary>
    public static CvReviewContext FromParsed(ParsedResume parsed)
    {
        ArgumentNullException.ThrowIfNull(parsed);

        var content = parsed.Content;
        return new CvReviewContext(
            CvReviewSourceKind.Staging,
            new ReviewableCv(
                content.Contact is { } contact
                    ? new ReviewableContact(contact.FullName, contact.Email, contact.Phone, contact.Location)
                    : null,
                content.Profile,
                content.Experience
                    .Select(ReviewableExperience.FromParsed)
                    .ToList(),
                content.Education
                    .Select(e => new ReviewableEducation(e.Institution, e.Degree))
                    .ToList(),
                content.Skills,
                content.Languages,
                content.Preamble),
            parsed.RawText,
            parsed.Confidence.Sections
                .Where(s => s.Level != SectionConfidenceLevel.NotFound)
                .Select(s => s.Kind)
                .Distinct()
                .ToList(),
            parsed.DetectedLanguage,
            AutoPromoteGate.PersonnummerOutcome(parsed),
            parsed.SourceFileName,
            parsed.SourceContentType,
            parsed.Confidence.Fallback,
            parsed.LayoutMetrics,
            FreeSectionSpans: null)
        {
            Unread = parsed.Confidence.Unread,
        };
    }

    /// <summary>
    /// The canonical adapter: promoted/app-built content reviews against the shared
    /// linearizer's output (ADR 0093 §D8 SPOT — the caller runs
    /// <see cref="ResumeContentLinearizer.Linearize"/> first and passes the result, so
    /// this factory stays pure). Sections are known by construction, dates are
    /// structured (no period parsing), and the personnummer outcome is the
    /// guaranteed-clean one — see the type remarks for the honesty rationale.
    /// </summary>
    public static CvReviewContext FromCanonical(
        ResumeContent content, LinearizedResume linearized, ResumeLanguage language)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(linearized);
        ArgumentNullException.ThrowIfNull(language);

        return new CvReviewContext(
            CvReviewSourceKind.Canonical,
            new ReviewableCv(
                new ReviewableContact(
                    content.PersonalInfo.FullName,
                    content.PersonalInfo.Email,
                    content.PersonalInfo.Phone,
                    content.PersonalInfo.Location),
                content.Summary,
                content.Experiences
                    // Honest date absence (CTO-bind 5a-pre): the verbatim RawPeriod feeds
                    // PeriodText so the review's PeriodParser can recover a date-less
                    // entry's period from the user's own string — strictly-more-honest than
                    // the null it carried when structured dates were guaranteed present.
                    .Select(e => new ReviewableExperience(
                        e.Role, e.Company, e.RawPeriod, e.StartDate, e.EndDate,
                        e.Description ?? string.Empty,
                        TextIsDescriptionOnly: true))
                    .ToList(),
                content.Educations
                    .Select(e => new ReviewableEducation(e.Institution, e.Degree))
                    .ToList(),
                content.Skills.Select(s => s.Name).ToList(),
                content.Languages.Select(l => l.Name).ToList(),
                // #844/#1060: null for a TEMPLATE-origin CV, by construction and not from
                // inability — the linearizer emits every section under a heading (ADR 0097 §2),
                // so an app-built CV has no region above its first one. An IMPORT-origin CV does
                // have one, and since #1060 it is carried on the content itself, so this arm
                // reads it like any other field.
                //
                // This line is what stops the retired preamble gate re-creating #844 one layer
                // up. Without it A8 sees Profile == null (the file had no "Profil" heading) with
                // Preamble == null, takes its second arm, and tells the author as a HARD FAIL
                // that "Profiltext saknas helt." about a summary she wrote and the product is
                // holding. With it, A8 lands ADR 0109 §5's third row — NotAssessed, structural
                // reason only, no quote.
                content.Preamble),
            linearized.Text,
            MapSectionKinds(linearized.Sections, content.PersonalInfo.HasContactField()),
            language,
            PersonnummerScanOutcome.None,
            SourceFileName: null,
            SourceContentType: null,
            ParseFallback: null,
            // No source file on the canonical arm until PR-9's Form C → layout NotAssessed (D-F).
            Layout: null,
            FreeSectionSpans: [.. linearized.Sections.Where(s => s.Kind == LinearSectionKind.Custom)]);
    }

    // Standard linear sections map onto the parse-section vocabulary D6 verdicts on;
    // Custom sections have no standard-heading claim to make and are deliberately
    // excluded (their headings are the user's own). A contact block of profile links
    // alone is no contact section: B1 asks for a way to reach the person (#2356).
    private static List<ParsedSectionKind> MapSectionKinds(
        IReadOnlyList<LinearSection> sections, bool hasContactField) =>
        sections
            .Where(s => s.Kind != LinearSectionKind.Custom
                && (s.Kind != LinearSectionKind.Contact || hasContactField))
            .Select(s => s.Kind switch
            {
                LinearSectionKind.Contact => ParsedSectionKind.Contact,
                LinearSectionKind.Summary => ParsedSectionKind.Profile,
                LinearSectionKind.Experience => ParsedSectionKind.Experience,
                LinearSectionKind.Education => ParsedSectionKind.Education,
                LinearSectionKind.Skills => ParsedSectionKind.Skills,
                LinearSectionKind.Languages => ParsedSectionKind.Languages,
                _ => throw new InvalidOperationException($"Unmapped linear section kind: {s.Kind}"),
            })
            .Distinct()
            .ToList();
}
