using System.Globalization;
using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Review.Rules;

// Fas 4 STEG 9 (F4-9) — ATS-parsability-category (D) criterion rules. D1 (file format, via
// the parse-confidence signal) and D6 (standard headings, via the detected sections) read the
// text parse; D3 (body font, via the imported font runs — #891/#957) and D9 (file size,
// PR-6b) read the layout metrics; D2/D4/D5/D7 (layout geometry), D8 (needs a target ad), and
// D10 have no rule and fall through to the engine's honest NotAssessed.
// Fas 4b PR-4 (ADR 0093 §D8): on the CANONICAL arm D1/D6 verdict on what is known BY
// CONSTRUCTION — app-managed content has no parsed source file, and its sections come from
// the shared linearizer's structure, not heading heuristics (D4-bind parity: app-generated
// CVs report Pass with StructuralEvidence).

/// <summary>D1 Filformat (Critical) — a scanned image-PDF without a text layer is not ATS-parsable.</summary>
internal sealed class D1FileFormatRule : ICriterionRule
{
    public string CriterionId => "D1";

    public bool ReadsText => false;

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;

        // Canonical arm: there is no source FILE under review — the content is
        // app-managed and its exports are generated text-based by construction
        // (QuestPDF ATS profile). A genuine, evidenced Pass (D4-bind parity), never
        // NotAssessed (the answer is known, hiding it would misreport — OQ3).
        if (context.Source == CvReviewSourceKind.Canonical)
        {
            return CvCriterionVerdict.Assessed("D1", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural(
                    "App-hanterat innehåll: genererade exporter är textbaserade och kan läsas av ett ATS.")));
        }

        var fallback = context.ParseFallback ?? ParseFallbackReason.None;

        return fallback switch
        {
            ParseFallbackReason.ScannedImageNoText => CvCriterionVerdict.Assessed(
                "D1", category, CriterionVerdict.Fail,
                ReviewText.Cite(ReviewText.Structural(
                    "Inscannad bild-PDF utan textlager: texten kan inte extraheras av ett ATS."))),

            ParseFallbackReason.ExtractionFailed or ParseFallbackReason.EncodingSuspect =>
                CvCriterionVerdict.Assessed("D1", category, CriterionVerdict.Warn,
                    ReviewText.Cite(ReviewText.Structural(
                        $"Osäker textextraktion ({ReviewEvidenceLabels.Fallback(fallback)})."))),

            _ when context.Unread.Any => CvCriterionVerdict.Assessed("D1", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural(ReviewEvidenceLabels.UnreadByAnAts(context.Unread)))),

            _ => CvCriterionVerdict.Assessed("D1", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural(
                    $"Textbaserad fil ({context.SourceContentType}): texten kan extraheras."))),
        };
    }
}

/// <summary>D6 Standardrubriker (High) — recognisable standard section headings were found.</summary>
internal sealed class D6StandardHeadingsRule : ICriterionRule
{
    public string CriterionId => "D6";

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var detected = context.DetectedSections;

        // #2556 (ADR 0196 amendment 2026-12-28): the standard sections are there, as free text.
        if (detected.Count == 0 && context.FreeSectionKinds.Count > 0)
        {
            return CvCriterionVerdict.NotAssessed("D6", category, NotAssessedKind.HeldAsFreeText,
                "Det som står under standardrubrikerna är sparat som fritext, så rubrikerna kan inte bedömas.");
        }

        if (detected.Count == 0)
        {
            // Staging: no heading heuristic hit (creative headings?). Canonical: the
            // content genuinely carries no standard section — same honest Warn.
            return CvCriterionVerdict.Assessed("D6", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural(
                    context.Source == CvReviewSourceKind.Canonical
                        ? "CV:t saknar standardsektioner (erfarenhet, utbildning, kompetenser)."
                        : "Inga standardsektioner kunde identifieras via rubriker (kreativa rubriker?).")));
        }

        var labels = detected.Select(ReviewEvidenceLabels.Section);
        return CvCriterionVerdict.Assessed("D6", category, CriterionVerdict.Pass,
            ReviewText.Cite(ReviewText.Structural(
                context.Source == CvReviewSourceKind.Canonical
                    ? $"Standardsektioner finns i CV-strukturen: {string.Join(", ", labels)}."
                    : $"Standardsektioner identifierade via rubriker: {string.Join(", ", labels)}.")));
    }
}

/// <summary>
/// D3 Standardtypsnitt (High, AtsOnly) — the CV's body text uses a standard, ATS-safe font at a
/// readable size (Fas 4b #891, ADR 0108). Reads the font runs the <c>ICvFileReader</c>
/// collected at import; the "body = the modal size by letter count" definition and the allowlist
/// match are assessment POLICY and live HERE (never baked into the import artifact, so the
/// definition stays revisable at review time). The posture is TERMINAL as of #957 (ADR 0108
/// amendment 2026-07-19): the one Fail is an ICON-FONT body (<see cref="IconFontClassifier"/> on
/// the modal body run — extracted "text" is symbols, a deterministic, citable ATS-parse break);
/// a non-allowlisted family stays WARN forever (the cv-conventions allowlist is an EXEMPLAR set —
/// Garamond/Lato parse fine yet are absent — and a genuine encoding break is D1's outcome-observed
/// signal, never a name guess); small body text stays WARN forever (no primary evidence sub-9pt
/// breaks extraction; §5: a false Fail on a good CV is the over-claim sin). NotAssessed without
/// font runs — the canonical arm (<c>context.Layout</c> is null there), a DOCX/failed parse, or a
/// pre-#891 import. The canonical arm deliberately has NO Pass-by-construction branch (unlike D1):
/// the app's own ATS export uses Lato, which is NOT allowlisted, so Pass-by-construction is
/// unavailable and a Warn would falsely blame a font the app itself chose — NotAssessed is the
/// only honest canonical verdict.
/// </summary>
internal sealed class D3StandardFontRule : ICriterionRule
{
    public string CriterionId => "D3";

    public bool ReadsText => false;

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;

        if (context.Layout?.FontRuns is not { Count: > 0 } fontRuns)
        {
            return context.NotAssessedFromRubric(
                NotAssessedKind.TextOnly, "Typsnittet kunde inte läsas ur källfilen.");
        }

        // Body size = the point size carrying the MOST letters (headings are larger and fewer);
        // dominant body family = the heaviest run at that size (deterministic ordinal tiebreak).
        var modalPt = fontRuns
            .GroupBy(run => run.PointSize)
            .OrderByDescending(group => group.Sum(run => run.LetterCount))
            .ThenBy(group => group.Key)
            .First().Key;

        var dominantRaw = fontRuns
            .Where(run => run.PointSize == modalPt)
            .OrderByDescending(run => run.LetterCount)
            .ThenBy(run => run.FontName, StringComparer.Ordinal)
            .First().FontName;

        // Icon-body FAIL (#957, ADR 0108 amendment 2026-07-19) — the one deterministic,
        // evidenceable ATS-parse break this criterion owns: a body set in an icon/dingbat
        // typeface extracts as symbols, not words. The trigger is the MODAL BODY run ONLY —
        // a non-modal icon run (accent/bullet/contact icons) is D4's territory, and D4's own
        // pass signal permits it ("Ikoner får finnas ..."). The evidence cites the
        // subset-tag-stripped observed name — never the mangled raw, never glyphs/CV text (§5).
        if (IconFontClassifier.IsIconFont(dominantRaw))
        {
            return CvCriterionVerdict.Assessed("D3", category, CriterionVerdict.Fail,
                ReviewText.Cite(ReviewText.Structural(
                    $"Brödtexten är satt i ett ikontypsnitt ({FontNameNormalizer.StripSubsetTag(dominantRaw)}). "
                    + "Ett ATS läser då symboler i stället för text. "
                    + "Byt till ett standardtypsnitt för brödtexten.")));
        }

        var dominantFamily = FontNameNormalizer.Normalize(dominantRaw);

        // The allowlist is DATA (cv-conventions), normalised the SAME way as the observed name so
        // EXACT equality is the predicate (prefix/substring would pass "Arial Narrow" as "Arial").
        // Resolve to the CLEAN allowlist entry so the evidence never echoes a subset-mangled name.
        var matchedFont = dominantFamily.Length == 0
            ? null
            : context.FontAllowlist.FirstOrDefault(font => FontNameNormalizer.Normalize(font) == dominantFamily);

        // The body-size floor is rubric v2.2 DATA (thresholds.fontBodyPtWarnBelow), read fail-loud.
        var warnBelowPt = context.Criterion.RequiredThreshold(RubricThresholdKeys.FontBodyPtWarnBelow);

        var fontOk = matchedFont is not null;
        var sizeOk = modalPt >= warnBelowPt;

        if (fontOk && sizeOk)
        {
            return CvCriterionVerdict.Assessed("D3", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural(
                    $"Brödtexten använder {matchedFont} i {modalPt} pt. Det är ett standardtypsnitt som ett ATS läser säkert.")));
        }

        // Warn — terminal for family and size (#957): an exemplar allowlist cannot honestly FAIL
        // a non-member (a genuine encoding break is D1's outcome-observed signal), and small
        // body text is a readability nudge, not an ATS-parse break (§5 under-claim). No threshold
        // number is echoed (it would drift from the datum — D9/E2 precedent); example fonts come
        // FROM the allowlist DATA, never a hardcoded C# list (§5).
        var exampleFonts = string.Join(", ", context.FontAllowlist.Take(2));
        var note = (fontOk, sizeOk) switch
        {
            (false, false) =>
                $"Brödtexten är liten och verkar inte använda ett standardtypsnitt (t.ex. {exampleFonts}). "
                + "Byt till ett vanligt typsnitt i en något större storlek för säkrare ATS-tolkning.",
            (false, true) =>
                $"Brödtexten verkar inte använda ett standardtypsnitt (t.ex. {exampleFonts}). "
                + "Byt till ett vanligt typsnitt för säkrare ATS-tolkning.",
            _ => // (true, false) — standard font, but the body text is small
                "Brödtexten är i minsta laget. Använd en något större brödtext för säkrare läsbarhet i ett ATS.",
        };

        return CvCriterionVerdict.Assessed("D3", category, CriterionVerdict.Warn,
            ReviewText.Cite(ReviewText.Structural(note)));
    }
}

/// <summary>
/// D9 Filstorlek (Low, AtsOnly) — the imported file size (Fas 4b PR-6b, ADR 0093 §D4).
/// NotAssessed without metrics (the canonical arm or a pre-PR-6b import). File size is
/// format-agnostic, so this assesses a DOCX import too (the analyzer reports the size even when
/// geometry is NotApplicable). Fail above the hard ceiling, Warn above the soft ceiling, else
/// Pass — both bounds are rubric v2.1 DATA (thresholds), read fail-loud.
/// </summary>
internal sealed class D9FileSizeRule : ICriterionRule
{
    public string CriterionId => "D9";

    public bool ReadsText => false;

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;

        if (context.Layout is not { } layout)
        {
            return context.NotAssessedFromRubric(
                NotAssessedKind.TextOnly, "Filstorleken kunde inte läsas ur källfilen.");
        }

        var warnBytes = context.Criterion.RequiredThreshold(RubricThresholdKeys.FileSizeWarnBytes);
        var failBytes = context.Criterion.RequiredThreshold(RubricThresholdKeys.FileSizeFailBytes);
        var bytes = layout.FileSizeBytes;

        // Decimal COMMA in UI copy (CLAUDE.md §10) — format invariant (deterministic, no current-
        // culture dependence, §5) then swap the point for a comma.
        var megabytes = (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture)
            .Replace('.', ',');

        // The copy deliberately does NOT echo the threshold value (the Fail/Warn/Pass split is
        // data-driven above): a hardcoded "under 2 MB" would drift from the rubric threshold AND
        // read as self-contradictory against the rounded size right at the boundary (architect +
        // code-reviewer PR-6b Minor). The measured size + "compress the images" is the honest nudge.
        if (bytes > failBytes)
        {
            return CvCriterionVerdict.Assessed("D9", category, CriterionVerdict.Fail,
                ReviewText.Cite(ReviewText.Structural(
                    $"Filen är {megabytes} MB och onödigt stor. Komprimera bilderna.")));
        }

        return bytes > warnBytes
            ? CvCriterionVerdict.Assessed("D9", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural(
                    $"Filen är {megabytes} MB. Komprimera gärna bilderna för en lättare fil.")))
            : CvCriterionVerdict.Assessed("D9", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural($"Filstorleken är {megabytes} MB.")));
    }
}
