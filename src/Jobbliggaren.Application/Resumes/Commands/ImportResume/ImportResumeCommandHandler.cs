using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Exceptions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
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
/// heavy lifting). Flow (ADR 0074): resolve file kind (MIME + magic bytes) → read the file, which gives its text and
/// the text's sections → run the personnummer guard over both BEFORE anything of them is used or
/// persisted (Invariant 1) → derive an SSYK proposal (F4-3, user confirms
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
    ICvFileReader reader,
    IOccupationCodeDeriver occupationDeriver,
    IOccupationExperienceDeriver occupationExperienceDeriver,
    ISkillResolver skillResolver,
    INeverProposedSkillConcepts neverProposedSkills,
    ICvParsingLexicon lexicon,
    IBinaryFieldSealer sealer,
    ICorrelationIdProvider correlationIdProvider,
    IRequestContextProvider requestContextProvider)
    : ICommandHandler<ImportResumeCommand, Result<ImportResumeResponse>>
{
    /// <summary>The web app maps these codes to its own copy (<c>api/cv/import/route.ts</c>).</summary>
    internal const string TooManyPagesCode = "Resume.TooManyPages";

    internal const string TooMuchTextCode = "Resume.TooMuchText";

    internal const string ReadTimedOutCode = "Resume.ReadTimedOut";

    internal const string ReaderStoppedCode = "Resume.ReaderStopped";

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

        // 1. The chain from the bytes to what the CV proposes: read, personnummer scan,
        //    occupation candidates, skill proposals. One chain, shared with the counts-only
        //    replay (CvImportAnalysis), so the two cannot read a file differently.
        var analysis = await new CvImportAnalysis(
                reader, occupationDeriver, skillResolver, neverProposedSkills, lexicon)
            .AnalyzeAsync(command.FileBytes, kind, cancellationToken);
        var extraction = analysis.Extraction;
        var content = analysis.Content;
        var language = analysis.Language;
        var confidence = analysis.Confidence;
        var candidates = analysis.OccupationCandidates;
        var skillProposals = analysis.SkillProposals;

        // 1a. A file over the reader's limits is refused before anything is stored (#2538). The user learns why,
        //     and never sees a part of the CV presented as the whole.
        if (RefusalOf(extraction.Status) is { } refusal)
            return Result.Failure<ImportResumeResponse>(refusal);
        if (analysis.Refusal is { } tooLong)
            return Result.Failure<ImportResumeResponse>(tooLong);

        // 1b. Non-PII page geometry, read in the same pass (Fas 4b PR-6b). A DOCX, corrupt or scanned file
        //     yields NotApplicable/Failed metrics with the file size known, so the geometry criteria
        //     (B2/D9/E2) verdict honestly.
        var layoutMetrics = analysis.Layout;

        // 2. Defense-in-depth (#426, ADR 0074 Invariant 1): the CV FILENAME is a second
        //    surface a personnummer can ride in on (e.g. "CV_811218-9876.pdf"); a body-only
        //    scan leaves a clean-body CV whose filename carries one unflagged (B4 falsely
        //    clean). Run the SAME Normalize→Scan path over the filename — a filename can
        //    carry NBSP/zero-width noise too, so this reuses the #427 guard rather than a
        //    weaker matcher — and carry the result as the SEPARATE FoundInFileName flag. It
        //    does NOT fold into Found/Count/Kinds (those stay body-exclusive), so a
        //    filename-only hit does NOT block promotion (the filename never reaches the
        //    canonical Resume); B4 surfaces it as a Warn prompting a rename. The filename is
        //    never logged and the outcome stays PII-safe (count + kinds + a location bool).
        var fileNameScanCopy = PersonnummerTextNormalizer.Normalize(command.FileName, PersonnummerGapProfile.ExtractedDocumentText);
        var foundInFileName = PersonnummerScanner.Scan(fileNameScanCopy).Count > 0;

        var personnummer = PersonnummerScanOutcome.FromMatches(analysis.BodyPersonnummerMatches, foundInFileName);

        // 3. Per-occupation experience attribution (ADR 0079-amendment, exp-per-occ PR-2): a
        //     SEPARATE pass (the union derivation in CvImportAnalysis untouched — OCP) re-derives each EXPERIENCE
        //     entry's group(s) and parses its period, aggregating per group as the merged-interval
        //     union of contributing spans (Klas-val "lifetime in the field"). Education periods are
        //     study years, not work experience → excluded (only content.Experience is passed), so
        //     an education-sourced group has no entry here → honest null. Only the int +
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

        // 4. Confirm-task presence flags (Fas 4b PR-8, CTO-bind Q5): denormalized HERE,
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
        //    DPIA M-F1/M-F5). Only a file the reader read all of is captured (#2556). Of
        //    those, a body-scan-clean upload is always captured; a personnummer-flagged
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
        var canStoreOriginal = extraction.Status == CvExtractionStatus.Extracted && !extraction.Unread.Any;
        if (canStoreOriginal && (!personnummer.Found || command.PersonnummerAcknowledged))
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

        return Result.Success(MapResponse(parsed, candidates, canStoreOriginal));
    }

    private static ImportResumeResponse MapResponse(
        ParsedResume parsed, IReadOnlyList<OccupationCandidate> candidates, bool canStoreOriginal)
    {
        var sections = parsed.Confidence.Sections
            .Select(s => new SectionConfidenceDto(
                s.Kind.ToString(), s.Level.ToString(), s.Evidence))
            .ToList();

        var confidence = new ParseConfidenceDto(
            parsed.Confidence.Overall.ToString(),
            parsed.Confidence.RequiresManualReview,
            parsed.Confidence.Fallback.ToString(),
            sections,
            UnreadPartsDto.From(parsed.Confidence.Unread));

        var personnummer = new PersonnummerScanDto(
            parsed.Personnummer.Found,
            parsed.Personnummer.Count,
            parsed.Personnummer.Kinds.Select(k => k.ToString()).ToList());

        return new ImportResumeResponse(
            parsed.Id.Value,
            parsed.DetectedLanguage.Name,
            confidence,
            personnummer,
            candidates,
            canStoreOriginal);
    }

    private static DomainError? RefusalOf(CvExtractionStatus status) => status switch
    {
        CvExtractionStatus.TooManyPages => DomainError.Validation(
            TooManyPagesCode,
            "PDF-filen har för många sidor, så inget sparades. En PDF får ha högst 50 sidor. Korta ner CV:t och ladda upp det igen."),
        CvExtractionStatus.TooDemanding => DomainError.Validation(
            TooMuchTextCode,
            "Filen innehåller för mycket text, så inget sparades. Korta ner CV:t och ladda upp det igen."),
        CvExtractionStatus.TimedOut => DomainError.Validation(
            ReadTimedOutCode,
            "Det tog för lång tid att läsa filen, så inget sparades. Försök igen om en stund. Händer det igen, spara om CV:t som en enklare PDF eller Word-fil (DOCX)."),
        CvExtractionStatus.ReaderStopped => DomainError.Validation(
            ReaderStoppedCode,
            "Vi kunde inte läsa hela filen, så inget sparades. Spara om CV:t som en enklare PDF eller Word-fil (DOCX) och ladda upp det igen."),
        CvExtractionStatus.Extracted or CvExtractionStatus.NoTextLayer or CvExtractionStatus.Empty => null,
        _ => throw new InvalidOperationException($"Unhandled {nameof(CvExtractionStatus)} '{status}': decide whether the import refuses it."),
    };
}
