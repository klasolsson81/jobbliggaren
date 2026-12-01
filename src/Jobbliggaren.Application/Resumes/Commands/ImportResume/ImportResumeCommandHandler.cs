using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Exceptions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Auditing;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Files;
using Jobbliggaren.Domain.Resumes.Parsing;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.Resumes.Commands.ImportResume;

/// <summary>
/// F4-8 import/parse orchestration (thin handler — the Infrastructure ports do the
/// heavy lifting). Flow (ADR 0074): resolve file kind (MIME + magic bytes) → extract →
/// normalize a transient scan-copy → run the personnummer guard on the extracted text BEFORE
/// persist (Invariant 1) → segment → derive an SSYK proposal (F4-3, user confirms
/// later) → construct the aggregate → capture the original file as a Form C-sealed
/// <see cref="ResumeFile"/> when the body scan is clean OR the user acknowledged the
/// flagged storage (Fas 4b PR-9a, ADR 0100; consent path CV-pivot 5b, DPIA #659
/// Beslut 2(c) — the consented capture also writes its distinct Art. 7(1) audit row) →
/// persist (the SaveChanges interceptor encrypts the CV-PII shadows, Invariant 3).
/// CV text is never logged.
/// </summary>
public sealed class ImportResumeCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ICvTextExtractor extractor,
    ICvLayoutAnalyzer layoutAnalyzer,
    IResumeSegmenter segmenter,
    IOccupationCodeDeriver occupationDeriver,
    IOccupationExperienceDeriver occupationExperienceDeriver,
    ISkillResolver skillResolver,
    IBinaryFieldSealer sealer,
    ICorrelationIdProvider correlationIdProvider,
    IRequestContextProvider requestContextProvider)
    : ICommandHandler<ImportResumeCommand, Result<ImportResumeResponse>>
{
    public async ValueTask<Result<ImportResumeResponse>> Handle(
        ImportResumeCommand command, CancellationToken cancellationToken)
    {
        // AuthorizationBehavior has already thrown if !currentUser.IsAuthenticated.
        if (!currentUser.UserId.HasValue)
            throw new UnauthorizedException();

        var jobSeekerId = await db.JobSeekers
            .Where(js => js.UserId == currentUser.UserId.Value)
            .Select(js => js.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (jobSeekerId == default)
            return Result.Failure<ImportResumeResponse>(
                DomainError.NotFound("JobSeeker", currentUser.UserId.Value));

        // Magic-byte + MIME gate (a renamed payload is rejected regardless of declared
        // content-type; a declared/sniffed mismatch is rejected).
        if (!CvFileSignature.TryResolve(command.ContentType, command.FileBytes.Span, out var kind))
            return Result.Failure<ImportResumeResponse>(DomainError.Validation(
                "Resume.UnsupportedFileFormat",
                "Filformatet stöds inte. Ladda upp en PDF- eller Word-fil (DOCX)."));

        // 1. Extract raw text (never throws on a degraded file — returns a fallback
        //    status; honours the request ct cooperatively, #272 SEC-2).
        var extraction = extractor.Extract(command.FileBytes, kind, cancellationToken);

        // 1a. Read non-PII PDF page geometry from the SAME bytes (Fas 4b PR-6b) — the only
        //     place they exist (discarded after this handler). Fail-soft: a DOCX/corrupt/scanned
        //     file yields NotApplicable/Failed metrics (file size still known) so the geometry
        //     criteria (B2/D9/E2) verdict honestly. NEVER reads CV text (that is `extraction`).
        var layoutMetrics = layoutAnalyzer.Analyze(command.FileBytes, kind, cancellationToken);

        // 2. Personnummer guard on the extracted text, a DOCX's other stories and tracked changes and a
        //    PDF's stream-order lines included, BEFORE
        //    persist (Invariant 1). The normalizer bridges spaced/OCR-gapped forms on a transient
        //    scan-copy only; the persisted raw text is the original, un-normalized extraction.
        var scanCopy = PersonnummerTextNormalizer.Normalize(extraction.ScanText, PersonnummerGapProfile.ExtractedDocumentText);
        var personnummerMatches = PersonnummerScanner.Scan(scanCopy);

        // 2a. Defense-in-depth (#426, ADR 0074 Invariant 1): the CV FILENAME is a second
        //     surface a personnummer can ride in on (e.g. "CV_811218-9876.pdf"); a body-only
        //     scan leaves a clean-body CV whose filename carries one unflagged (B4 falsely
        //     clean). Run the SAME Normalize→Scan path over the filename — a filename can
        //     carry NBSP/zero-width noise too, so this reuses the #427 guard rather than a
        //     weaker matcher — and carry the result as the SEPARATE FoundInFileName flag. It
        //     does NOT fold into Found/Count/Kinds (those stay body-exclusive), so a
        //     filename-only hit does NOT block promotion (the filename never reaches the
        //     canonical Resume); B4 surfaces it as a Warn prompting a rename. The filename is
        //     never logged and the outcome stays PII-safe (count + kinds + a location bool).
        var fileNameScanCopy = PersonnummerTextNormalizer.Normalize(command.FileName, PersonnummerGapProfile.ExtractedDocumentText);
        var foundInFileName = PersonnummerScanner.Scan(fileNameScanCopy).Count > 0;

        var personnummer = PersonnummerScanOutcome.FromMatches(personnummerMatches, foundInFileName);

        // 3. Segment (on the original text) → content + confidence + detected language,
        //    or a Failed confidence when extraction yielded no usable text (OQ5).
        ParsedResumeContent content;
        ResumeLanguage language;
        ParseConfidence confidence;

        if (extraction.Status == CvExtractionStatus.Extracted
            && !string.IsNullOrWhiteSpace(extraction.RawText))
        {
            var segmentation = segmenter.Segment(extraction.RawText, extraction.Provenance);
            content = segmentation.Content;
            language = segmentation.DetectedLanguage;
            confidence = segmentation.Confidence;
        }
        else
        {
            content = ParsedResumeContent.Empty;
            language = ResumeLanguage.Sv;
            confidence = ParseConfidence.Failed(
                extraction.Status == CvExtractionStatus.NoTextLayer
                    ? ParseFallbackReason.ScannedImageNoText
                    : ParseFallbackReason.ExtractionFailed);
        }

        // 4. SSYK derivation (F4-3 call-site, Tier 1 multi-signal — Klas 2026-06-21): propose
        //    from a UNION of the CV's occupation-bearing strings, EDUCATION FIRST (what you
        //    study now is the likely desired occupation — the career-changer signal a
        //    work-history-only derivation misses), then work history. Non-occupation strings
        //    (a company, a school) self-filter to no match. The user confirms later (ADR 0040
        //    Beslut 4 — never auto-selected/persisted as confirmed). An empty list ⇒ manual
        //    selection. English CVs are out of scope here (Swedish-only NLP/taxonomy) — Tier 2.
        var sourceTitles = BuildDerivationSources(content);
        IReadOnlyList<OccupationCandidate> candidates = [];
        if (sourceTitles.Count > 0)
        {
            var derivation = await occupationDeriver.DeriveManyAsync(sourceTitles, cancellationToken);
            candidates = derivation.Candidates;
        }

        // 4a. Per-occupation experience attribution (ADR 0079-amendment, exp-per-occ PR-2): a
        //     SEPARATE pass (DeriveManyAsync above untouched — OCP) re-derives each EXPERIENCE
        //     entry's group(s) and parses its period, aggregating per group as the merged-interval
        //     union of contributing spans (Klas-val "lifetime in the field"). Education periods are
        //     study years, not work experience → excluded (only content.Experience is passed), so
        //     an education-sourced group has no entry here → honest null. Only the non-PII int +
        //     concept-id are projected; the raw periods stay DEK-encrypted (#159 precedent).
        var experienceYearsByGroup = await occupationExperienceDeriver
            .DeriveApproximateYearsAsync(content.Experience, cancellationToken);

        // The join on the UNION candidates is the authoritative filter: only a group the union
        // pass actually proposed can carry years, so the attributor re-deriving every entry
        // (uncapped, unlike the union source-builder's MaxDerivationSources) can never produce an
        // orphan year. Keep this join here — a future cap on the attributor must NOT silently drop
        // a legitimately-proposed group's years.
        var proposals = candidates
            .Select(c => new ProposedOccupation(
                c.OccupationGroupConceptId, c.OccupationGroupLabel, c.MatchedOn,
                experienceYearsByGroup.TryGetValue(c.OccupationGroupConceptId, out var years)
                    ? years
                    : null))
            .ToList();

        // 4b. Skill resolution (ADR 0079 STEG 3): resolve the CV's claimed skill names to
        //     JobTech skill concept-ids via the SAME shared SkillTaxonomyIndex the ads are
        //     extracted against (so the overlap is meaningful) and carry them as PROPOSALS
        //     (concept-id + canonical label, non-PII). Unresolvable names drop silently
        //     (fail-closed, normal). The user confirms later via the full-replace
        //     MatchPreferences save — never auto-confirmed (ADR 0040 Beslut 4). A degraded
        //     parse has empty content.Skills → no proposals.
        var skillProposals = skillResolver
            .ResolveDetailed(content.Skills, cancellationToken)
            .Select(s => new ProposedSkill(s.ConceptId, s.Label))
            .ToList();

        // 4c. Confirm-task presence flags (Fas 4b PR-8, CTO-bind Q5): denormalized HERE,
        //     the one place the plaintext parse exists (ADR 0059) — the hub meter and
        //     pending-summary projection stay decrypt-free. Booleans only, never text.
        var gaps = ParsedGapSummary.FromContent(content);

        // 5. Construct the aggregate (accepts a degraded parse) and persist. The
        //    SaveChanges interceptor encrypts Content (Form B) + RawText (Form A) using
        //    the warmed owner DEK (IRequiresFieldEncryptionKey).
        var created = ParsedResume.Create(
            jobSeekerId,
            command.FileName,
            command.ContentType,
            language,
            content,
            extraction.RawText,
            confidence,
            personnummer,
            proposals,
            clock,
            skillProposals,
            layoutMetrics,
            gaps);

        if (created.IsFailure)
            return Result.Failure<ImportResumeResponse>(created.Error);

        var parsed = created.Value;

        // 6. Original-file capture (Fas 4b PR-9a, ADR 0093 §D5/ADR 0100 — P1 "filen är helig",
        //    DPIA M-F1/M-F5). A body-scan-clean upload is always captured; a personnummer-flagged
        //    upload is captured ONLY with the user's acknowledge (CV-pivot 5b, DPIA §7
        //    Beslut 2(c) — the FE consent dialog re-POSTs the file with the flag). Flagged
        //    without acknowledge stays fail-closed exactly as PR-9a: no capture, no sealer call.
        //    The consent stamps are driven by the SERVER's scan, never the client flag alone —
        //    an acknowledge on a clean upload is inert (no stamps; the aggregate refuses stray
        //    evidence). A filename-only hit does NOT block capture — the file BYTES are clean
        //    and CaptureOriginal masks the filename at rest with the same redactor. The bytes
        //    are sealed EXPLICITLY (Form C, CTO Q2) under the owner DEK the prefetch behavior
        //    warmed (this command carries IRequiresFieldEncryptionKey; the sealer throws
        //    fail-closed if the DEK is not warm), so the aggregate only ever sees opaque
        //    ciphertext. Canonical MIME comes from the magic-byte-resolved kind — never the
        //    client-declared content-type (M-F2 groundwork). ATOMICITY IS STRUCTURAL:
        //    UnitOfWorkBehavior saves unconditionally (no IsSuccess guard), so NOTHING is added
        //    to the change tracker until BOTH results are validated — a failure return (or a
        //    sealer/seal exception, which precedes everything) can never leave a parsed row
        //    persisted without its captured original.
        ResumeFile? capturedFile = null;
        if (!personnummer.Found || command.PersonnummerAcknowledged)
        {
            var sealedContent = sealer.Seal(command.FileBytes);
            var canonicalContentType = kind switch
            {
                CvFileKind.Pdf => CvFileSignature.PdfContentType,
                CvFileKind.Docx => CvFileSignature.DocxContentType,
                // Exhaustive today; a future CvFileKind member must decide its canonical
                // MIME here explicitly, never silently inherit one.
                _ => throw new InvalidOperationException(
                    $"Ohanterad CvFileKind '{kind}' saknar kanonisk MIME-mappning."),
            };

            // The flag + stamps follow the SERVER scan (M-A inertness): a flagged capture is by
            // definition consented on this branch (the gate above), so it carries the full
            // Art. 7(1) evidence pair; a clean capture carries none — and the aggregate's
            // biconditional refuses every other combination.
            var captured = ResumeFile.CaptureOriginal(
                jobSeekerId,
                parsed.Id,
                sealedContent,
                canonicalContentType,
                command.FileName,
                command.FileBytes.Length,
                pnrFlagged: personnummer.Found,
                pnrConsentAt: personnummer.Found ? clock.UtcNow : null,
                pnrConsentDialogVersion: personnummer.Found ? PnrConsentDialog.Version : null,
                clock);

            if (captured.IsFailure)
                return Result.Failure<ImportResumeResponse>(captured.Error);

            capturedFile = captured.Value;
        }

        db.ParsedResumes.Add(parsed);
        if (capturedFile is not null)
            db.ResumeFiles.Add(capturedFile);

        // The distinct Art. 7(1) consent audit row (5b CTO-bind M-D) — consented-capture branch
        // ONLY, keyed on the AGGREGATE state (by the biconditional a captured PnrFlagged file IS
        // a consented capture). It cannot ride the blanket AuditBehavior: that slot is already
        // "Resume.Imported" (one command = one event type). PII-free — event + ids + IP/UA +
        // timestamp; never the personnummer, the filename, or any content. Same UoW save.
        if (capturedFile is { PnrFlagged: true })
        {
            db.AuditLogEntries.Add(AuditLogEntry.Create(
                occurredAt: clock.UtcNow,
                correlationId: correlationIdProvider.Current,
                userId: currentUser.UserId,
                eventType: ImportResumeCommand.PnrConsentAuditEventType,
                aggregateType: "ResumeFile",
                aggregateId: capturedFile.Id.Value,
                ipAddress: requestContextProvider.IpAddress,
                userAgent: requestContextProvider.UserAgent));
        }

        return Result.Success(MapResponse(parsed, candidates));
    }

    private static ImportResumeResponse MapResponse(
        ParsedResume parsed, IReadOnlyList<OccupationCandidate> candidates)
    {
        var sections = parsed.Confidence.Sections
            .Select(s => new SectionConfidenceDto(
                s.Kind.ToString(), s.Level.ToString(), s.Evidence))
            .ToList();

        var confidence = new ParseConfidenceDto(
            parsed.Confidence.Overall.ToString(),
            parsed.Confidence.RequiresManualReview,
            parsed.Confidence.Fallback.ToString(),
            sections);

        var personnummer = new PersonnummerScanDto(
            parsed.Personnummer.Found,
            parsed.Personnummer.Count,
            parsed.Personnummer.Kinds.Select(k => k.ToString()).ToList());

        return new ImportResumeResponse(
            parsed.Id.Value,
            parsed.DetectedLanguage.Name,
            confidence,
            personnummer,
            candidates);
    }

    // Tier 1 multi-signal sources (Klas 2026-06-21): the CV's occupation-bearing strings in
    // PRIORITY order — every education Degree + Institution FIRST (current studies are the
    // desired-occupation signal), then every experience Title + Organization. Title and
    // Organization are BOTH fed because the layout-naive parser may put the role in either slot
    // ("Plasman — Operatör" → the company can land in the Title slot); the deriver matches
    // occupations and self-filters companies/schools to nothing. Trim + distinct (Ordinal
    // ignore-case, preserving priority order), bounded to MaxDerivationSources so a long CV
    // cannot fan out the in-memory taxonomy scan (the DoS/UX bound, CTO Decision 2).
    private const int MaxDerivationSources = 40;

    private static List<string> BuildDerivationSources(ParsedResumeContent content)
    {
        IEnumerable<string?> Ordered()
        {
            foreach (var edu in content.Education)
            {
                yield return edu.Degree;
                yield return edu.Institution;
            }
            foreach (var exp in content.Experience)
            {
                yield return exp.Title;
                yield return exp.Organization;
            }
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var raw in Ordered())
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            var trimmed = raw.Trim();
            if (seen.Add(trimmed))
                result.Add(trimmed);
            if (result.Count >= MaxDerivationSources)
                break;
        }
        return result;
    }
}
