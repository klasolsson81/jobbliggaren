using System.Text.RegularExpressions;
using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Sections;

namespace Jobbliggaren.Infrastructure.Resumes.Review.Rules;

// Fas 4 STEG 9 (F4-9) — Structure-category (B) criterion rules. B5 (formatting) is
// assessed GEOMETRY-FREE from Fas 4b PR-6 (mixed bullet markers in the linearized text) —
// Warn or NotAssessed, never Pass (the font/heading half still needs PDF geometry, deferred).

/// <summary>
/// B1 Sektioner och ordning (High) — BOTH halves of the criterion's own name: the core sections are
/// present, AND they are in the order Swedish ATS systems read (Fas 4b 8b.4b, ADR 0108).
///
/// <para><b>The order half never existed until 8b.4b, and its absence was a mis-report.</b> B1's
/// <c>atsPassSignal</c> has carried the order chain since rubric v2.1.0 ("Kontakt → (Profil) →
/// Arbetslivserfarenhet → …") and <b>no code had ever read it</b>. The rule checked PRESENCE only
/// and returned <c>Pass</c> — so a CV with a chaotic section order was handed a green
/// "Sektioner och ordning · Godkänt" on the very dimension the criterion's <c>atsFailSignal</c>
/// calls out. The evidence sentence was true; the verdict it was attached to was not.</para>
///
/// <para><b>Why not NotAssessed.</b> That was the first fix attempted, and it is its own
/// mis-report: <c>CvReviewEngine</c> counts <c>Verdict != NotAssessed</c> as the assessed
/// set, so every well-formed CV would silently lose a High-weight criterion. A criterion that CAN
/// assess, must assess (senior-cto-advisor bind Round 2, 2026-07-14). B5 is not a precedent for it:
/// B5's assessable half can only ever produce a NEGATIVE, while B1's produces a genuine positive.</para>
///
/// <para>The order comes from <see cref="SectionOrderAnalyzer"/> via the context — the same
/// computation <c>SectionReorderTransform</c> proposes against, so the judge and the proposer cannot
/// disagree about the same CV.</para>
///
/// <para><b>Warn on deviation; Fail only on a long lead-in before the first core section (#890).</b>
/// The rubric's fail signal is "kreativ ordning som <i>döljer kärninfo</i>" — a STRONGER claim than
/// "deviates", and 8b.4b deliberately shipped only the weaker half because choosing the operational
/// definition of "döljer" carries real correctness risk: <b>a wrong definition FAILS good CVs.</b>
///
/// <b>The first attempt did exactly that, and the correction is worth recording.</b> It counted, per
/// core section, the sections above it that the convention ranks AFTER it — which treated "the
/// convention has no opinion about this section" as the strongest possible positional claim, so every
/// unranked section counted as burial. It Failed the Swedish healthcare CV that leads with
/// Legitimation, the IT CV with Certifieringar and Kurser, the portfolio CV with several project
/// sections, and a CV built from two layouts the bind itself called acceptable — telling that user
/// her own Utbildning section was burying her experience.
///
/// The definition finally bound (senior-cto-advisor re-bind 2026-07-25): <b>the LEAD-IN</b> — how many
/// sections stand before the FIRST core section — with the Fail threshold in rubric data, and measured
/// only when every core section was observed. Rank plays no part; the only knowledge consumed is the
/// core/non-core partition, which the asset sources. That is what lets it separate position from
/// presence: the same seven sections with one heading moved give a lead-in of 0 or of 4.
///
/// <b>The arm is narrow, and that is the decision, not an oversight.</b> Burial of
/// erfarenhet/utbildning is provably unmeasurable this way — healthcare, IT and portfolio CVs each put
/// four legitimate non-core sections above Arbetslivserfarenhet, so "tolerate 4" and "fire at 4"
/// contradict at every threshold. Fail where the claim is measurable, Warn where it is not (the same
/// honesty posture B2 and B5 already take). Nothing here claims to cover "döljer kärninfo" in
/// general.</para>
/// </summary>
internal sealed class B1SectionsRule : ICriterionRule
{
    public string CriterionId => "B1";

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var content = context.Content;

        var hasExperience = content.Experience.Count > 0;
        var hasEducation = content.Education.Count > 0;
        var hasContact = context.DetectedSections.Contains(ParsedSectionKind.Contact);

        // #2556 (ADR 0196 amendment 2026-12-28): a kind the CV holds only as free text is not missing.
        var experienceIsFreeText = ReviewText.IsHeldOnlyAsFreeText(context, ParsedSectionKind.Experience);
        var educationIsFreeText = ReviewText.IsHeldOnlyAsFreeText(context, ParsedSectionKind.Education);
        var lacksExperience = !hasExperience && !experienceIsFreeText;
        var lacksEducation = !hasEducation && !educationIsFreeText;

        var missing = new List<string>();
        if (!hasContact)
        {
            missing.Add("kontakt");
        }

        if (lacksExperience)
        {
            missing.Add("arbetslivserfarenhet");
        }

        if (lacksEducation)
        {
            missing.Add("utbildning");
        }

        // Fail-signal: "Saknar erfarenhet/utbildning".
        if (lacksExperience || lacksEducation)
        {
            return CvCriterionVerdict.Assessed("B1", category, CriterionVerdict.Fail,
                ReviewText.Cite(ReviewText.Structural($"Saknar kärnsektion(er): {string.Join(", ", missing)}.")));
        }

        if (missing.Count > 0)
        {
            return CvCriterionVerdict.Assessed("B1", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural($"Saknar sektion(er): {string.Join(", ", missing)}.")));
        }

        // Free text is written after every other section, so "in standard order" below would be untrue.
        if (experienceIsFreeText || educationIsFreeText)
        {
            var held = experienceIsFreeText && educationIsFreeText
                ? "Din erfarenhet och din utbildning är sparade som fritext"
                : experienceIsFreeText ? "Din erfarenhet är sparad som fritext" : "Din utbildning är sparad som fritext";
            return CvCriterionVerdict.NotAssessed("B1", category, NotAssessedKind.InsufficientData,
                $"{held}, så sektionerna och deras ordning kan inte bedömas.");
        }

        // Canonical arm: the content is app-managed and the linearizer emits the sections in
        // canonical order BY CONSTRUCTION (ADR 0097 §2). The answer is known — a genuine, evidenced
        // Pass, never a hedge (the D1FileFormatRule idiom, same discipline: hiding a known answer
        // would misreport).
        if (context.Source == CvReviewSourceKind.Canonical)
        {
            return CvCriterionVerdict.Assessed("B1", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural(
                    "App-hanterat innehåll: kärnsektionerna finns och skrivs ut i standardordning.")));
        }

        // The ORDER half — the reason this criterion is named "Sektioner och ordning". Warn, and
        // cite BOTH orders in the user's own headings so the verdict is never an opaque judgement
        // (§5: every verdict cites what grounds it).
        var order = context.SectionOrder;

        // ...and its Fail arm (#890): the LEAD-IN before the first core section. The measure is
        // position only — how many sections the reader passes before meeting the first of
        // kontakt/erfarenhet/utbildning — and the rubric owns the count at which it stops being a
        // nudge. It is present only when EVERY core section was observed (see SectionOrderAnalyzer:
        // an unlocated core section may sit at position 0, so measuring anyway can only over-count).
        //
        // No OrderObserved guard here, deliberately: a lead-in of N requires at least N+1 observed
        // sections, so any threshold >= 2 already implies the order was read. A guard that cannot
        // change an outcome is not a guard.
        var failFrom = context.Criterion.RequiredThreshold(
            RubricThresholdKeys.CoreLeadInFailAtLeast);

        if (order.CoreLeadIn is { } leadIn && leadIn.Count >= failFrom)
        {
            // States only what was measured: a count, and the user's own headings. No "döljer", no
            // claim about what an ATS does — we observe a section order, we do not observe an ATS.
            // "döljer kärninfo" is the criterion's LABEL, not a claim we make about her document.
            return CvCriterionVerdict.Assessed("B1", category, CriterionVerdict.Fail,
                ReviewText.Cite(ReviewText.Structural(
                    $"Den första kärnsektionen \"{leadIn.Heading}\" står efter {leadIn.Count} "
                    + $"andra sektioner: {leadIn.PrecedingHeadings}. "
                    + $"Nuvarande ordning: {order.ObservedHeadings}. "
                    + $"Rekommenderad ordning: {order.RecommendedHeadings}.")));
        }

        if (order.Deviates)
        {
            return CvCriterionVerdict.Assessed("B1", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural(
                    $"Kärnsektionerna finns, men ordningen avviker. Nuvarande ordning: "
                    + $"{order.ObservedHeadings}. Rekommenderad ordning: {order.RecommendedHeadings}.")));
        }

        // The order could not be READ (fewer than two headings were recognised — a flattened
        // one-column extraction, say). `Deviates == false` is TRUE here, but it means "we saw
        // nothing", not "it is correct" — and the two must never be said with the same sentence.
        //
        // Both review gates caught this arm missing: the Pass below asserted order conformance on a
        // CV whose order was never inspected. That is precisely the mis-report this step exists to
        // delete, committed inside its own fix, one layer down. The VERDICT stays Pass (presence is
        // assessed from the parsed content and is intact; NotAssessed would withdraw a High-weight
        // criterion and claim we could not read something we read perfectly well). Only the CLAIM
        // narrows to what was actually observed.
        if (!order.OrderObserved)
        {
            return CvCriterionVerdict.Assessed("B1", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural(
                    "Kontakt-, erfarenhets- och utbildningssektion finns. Sektionernas inbördes "
                    + "ordning gick inte att läsa ur CV-texten, eftersom inga rubriker kändes igen.")));
        }

        return CvCriterionVerdict.Assessed("B1", category, CriterionVerdict.Pass,
            ReviewText.Cite(ReviewText.Structural(
                "Kontakt-, erfarenhets- och utbildningssektion finns, och sektionerna står i "
                + "rekommenderad ordning.")));
    }
}

/// <summary>B3 Kontaktuppgifter kompletta (Critical) — email + phone present; structural evidence.</summary>
internal sealed class B3ContactRule : ICriterionRule
{
    public string CriterionId => "B3";

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var contact = context.Content.Contact;

        var hardMissing = new List<string>();
        if (contact is null || string.IsNullOrWhiteSpace(contact.Email))
        {
            hardMissing.Add("e-post");
        }

        if (contact is null || string.IsNullOrWhiteSpace(contact.Phone))
        {
            hardMissing.Add("telefon");
        }

        // Fail-signal: "Saknar e-post/telefon".
        if (contact is null || hardMissing.Count > 0)
        {
            return CvCriterionVerdict.Assessed("B3", category, CriterionVerdict.Fail,
                ReviewText.Cite(ReviewText.Structural(
                    $"Saknar {string.Join(" och ", hardMissing)}.")));
        }

        // The canonical arm grades no name: the CV takes none from the account (ADR 0142 D7), so a
        // name is neither missed nor claimed there.
        var canonical = context.Source == CvReviewSourceKind.Canonical;

        var softMissing = new List<string>();
        if (!canonical && string.IsNullOrWhiteSpace(contact.FullName))
        {
            softMissing.Add("namn");
        }

        if (string.IsNullOrWhiteSpace(contact.Location))
        {
            softMissing.Add("ort");
        }

        return softMissing.Count > 0
            ? CvCriterionVerdict.Assessed("B3", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural($"Kontaktsektion hittad; saknar {string.Join(", ", softMissing)}.")))
            : CvCriterionVerdict.Assessed("B3", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural(canonical
                    ? "E-post, telefon och ort finns i klartext."
                    : "Namn, e-post, telefon och ort finns i klartext.")));
    }
}

/// <summary>B4 Personnummer ej angivet (Critical) — reads the PII-safe scan outcome (Inv.1). Every
/// text says what the scan found, never that the CV holds no personnummer (#1811).</summary>
internal sealed class B4PersonnummerRule : ICriterionRule
{
    public string CriterionId => "B4";

    public bool ReadsText => false;

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var outcome = context.Personnummer;

        // Canonical arm (Fas 4b PR-4, CTO-bind Q6): ResumeContentPersonnummerGuard runs on every
        // write path (promote gap-fill + master edits) and EnsureReadyForPromotion blocks a flagged
        // import, so the last save found no personnummer. That is what this Pass knows and all it
        // says (#1811): a scan can miss a form it does not model (ADR 0134 D1), so the citation
        // states what was found and where the knowledge comes from, never that none exists.
        if (context.Source == CvReviewSourceKind.Canonical)
        {
            return CvCriterionVerdict.Assessed("B4", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural(
                    "Inget personnummer hittat i CV-texten. Innehållet kontrolleras vid varje sparning.")));
        }

        // Auto-fail when a personnummer is present IN THE CV BODY — cite only the count/
        // structure, NEVER the raw value or offsets (ADR 0074 Invariant 1; the outcome is
        // PII-safe by construction). #426: if the FILENAME also carries one, append the rename
        // prompt to the same observation (the body fail dominates; the filename note rides
        // along). Copy is em-dash-free per the design-copy skill (rendered Swedish text).
        if (outcome.Found)
        {
            var note = outcome.FoundInFileName
                ? $"Personnummer hittat ({outcome.Count} förekomst(er)) i filen. Ta bort före användning (IMY-rekommendation). Filnamnet innehåller också ett personnummer. Byt filnamn."
                : $"Personnummer hittat ({outcome.Count} förekomst(er)). Ta bort före användning (IMY-rekommendation).";
            return CvCriterionVerdict.Assessed("B4", category, CriterionVerdict.Fail,
                ReviewText.Cite(ReviewText.Structural(note)));
        }

        // Nothing found is a clean text only when the text was read. Something beside the main text may still
        // have been scanned (a Word file's header), so the reason names the main text.
        var mainTextWasRead = context.ParseFallback
            is not (ParseFallbackReason.ScannedImageNoText or ParseFallbackReason.ExtractionFailed);
        var unread = !mainTextWasRead
            ? "CV:ts huvudtext kunde inte läsas, så den är inte kontrollerad."
            : context.Unread.Any
                ? ReviewEvidenceLabels.UnreadIsNotChecked(context.Unread)
                : null;

        // #426 (defense-in-depth): the body is clean but the FILENAME carries a personnummer.
        // A Warn, not a Fail — a filename personnummer never reaches the canonical Resume, so it
        // must not block promotion (ParsedResume.EnsureReadyForPromotion reads the body signal
        // only); it prompts the user to rename the file.
        if (outcome.FoundInFileName)
        {
            return CvCriterionVerdict.Assessed("B4", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural(
                    "Personnummer i filnamnet. Byt filnamn före användning (IMY-rekommendation). "
                    + (unread ?? "Inget personnummer hittat i själva CV-texten."))));
        }

        if (unread is not null)
            return CvCriterionVerdict.NotAssessed("B4", category, NotAssessedKind.InsufficientData, unread);

        return CvCriterionVerdict.Assessed("B4", category, CriterionVerdict.Pass,
            ReviewText.Cite(ReviewText.Structural("Inget personnummer hittat i CV-texten.")));
    }
}

/// <summary>
/// B5 Konsekvent formatering (High, styleOnly) — GEOMETRY-FREE detection of mixed bullet
/// markers across the experience descriptions (Fas 4b PR-6, ADR 0093 §D4, CTO-bind D-G).
/// Warn when 2+ distinct lead markers are used; otherwise NotAssessed — NEVER Pass, since a
/// clean marker set does not prove the fonts/heading-levels B5 also covers were checked
/// (that needs PDF geometry the text parse cannot see; the honest ceiling, ADR 0071 OQ3).
/// The single text-derived signal keeps the verdict ARM-INDEPENDENT: the canonical
/// <c>SetFindingStatus</c> recompute yields the SAME verdict as the review the user saw, so
/// the styleOnly "Ignored" decision is genuinely reachable end-to-end — which is what closes
/// PR-5's intentional fail-closed gap (no styleOnly criterion had an assessable rule before).
/// </summary>
internal sealed class B5ConsistentFormattingRule : ICriterionRule
{
    public string CriterionId => "B5";

    // The lead glyphs are CvLineShapes' list-item glyphs. A detection-shape set (code, ADR 0093
    // §D3) — NOT a rubric threshold: two different bullet glyphs is inconsistency BY DEFINITION,
    // not a tunable policy.
    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;

        // SortedSet → distinct + deterministic order (the count is what drives the verdict;
        // the glyphs themselves are never echoed into the user-facing evidence).
        var markers = new SortedSet<char>();
        foreach (var experience in context.Content.Experience)
        {
            foreach (var line in ReviewText.DescriptionBullets(experience))
            {
                if (LeadMarker(line) is { } marker)
                {
                    markers.Add(marker);
                }
            }
        }

        if (markers.Count >= 2)
        {
            // Describe the problem WITHOUT echoing the raw glyphs (an em/en-dash echoed into
            // user copy would trip the civic no-em-dash rule; the user knows their own bullets).
            return CvCriterionVerdict.Assessed("B5", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural(
                    "Blandade punktsymboler i beskrivningarna. Välj en enhetlig punktstil.")));
        }

        // Never Pass: a single/no marker does not prove the full B5 (typsnitt, rubriknivåer)
        // is consistent — that needs PDF geometry (deferred, honest ceiling). Reason is
        // versioned rubric DATA (ADR 0071 reasons-as-data); N-1 fallback stays civic.
        return context.NotAssessedFromRubric(
            NotAssessedKind.NotInVersion, "Formateringens konsekvens bedöms inte i den här versionen.");
    }

    // The leading bullet glyph of a trimmed line, or null when the line does not start with a
    // known marker followed by whitespace (so a marker glyph glued to a word — a rare
    // false-positive like "*viktigt*" markdown emphasis mid-list — is not counted as a bullet;
    // a real bullet is "marker + space + text").
    private static char? LeadMarker(string line)
    {
        if (!CvLineShapes.TryLeadMarker(line, out var marker))
        {
            return null;
        }

        // A marker (esp. the ambiguous "-") leading a BARE date range ("- 2020 – nuvarande") is
        // a period line, not a bullet STYLE — excluding it avoids a spurious mixed-marker Warn
        // (architect PR-6a Minor). A date-only line demonstrates no punctuation style, so
        // dropping it costs nothing. Reuses the SAME parser DescriptionBullets filters full
        // period lines with (#487).
        var rest = line.TrimStart()[1..].TrimStart();
        if (PeriodParser.TryParse(rest, out _, out _, out _))
        {
            return null;
        }

        return marker;
    }
}

/// <summary>B6 Datumformat konsekvent (High) — conditional on parseable periods (V-C).</summary>
internal sealed class B6DateFormatRule : ICriterionRule
{
    public string CriterionId => "B6";

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var formats = context.DatedExperiences
            .Where(d => d.Parsed)
            .Select(d => d.FormatToken!)
            .Distinct()
            .ToList();

        if (formats.Count == 0)
        {
            return ReviewText.UnparsedPeriods(context, "datumformat");
        }

        // The distinct-format ceiling is rubric v1.2 DATA (thresholds.maxDistinctDateFormats),
        // read fail-loud — never a C# literal.
        return formats.Count <= context.Criterion.RequiredThreshold(RubricThresholdKeys.MaxDistinctDateFormats)
            ? CvCriterionVerdict.Assessed("B6", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural($"Konsekvent datumformat ({formats[0]}) genomgående.")))
            : CvCriterionVerdict.Assessed("B6", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural($"Blandade datumformat: {string.Join(", ", formats)}.")));
    }
}

/// <summary>B7 Kronologi tydlig (High) — conditional on parseable periods; reverse-chronological.</summary>
internal sealed class B7ChronologyRule : ICriterionRule
{
    public string CriterionId => "B7";

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        var dated = context.DatedExperiences.Where(d => d.Parsed).ToList();

        if (dated.Count == 0)
        {
            return ReviewText.UnparsedPeriods(context, "kronologi");
        }

        if (dated.Count == 1)
        {
            return CvCriterionVerdict.Assessed("B7", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural("En daterad roll; kronologi trivialt korrekt.")));
        }

        // Reverse-chronological = the entries, as listed, have non-increasing start dates.
        var starts = dated.Select(d => d.Start!.Value).ToList();
        var reverseChronological = starts.Zip(starts.Skip(1), (a, b) => a >= b).All(ordered => ordered);

        return reverseChronological
            ? CvCriterionVerdict.Assessed("B7", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural("Rollerna är listade omvänt kronologiskt (senaste först).")))
            : CvCriterionVerdict.Assessed("B7", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural("Rollerna är inte konsekvent omvänt kronologiska.")));
    }
}

/// <summary>B8 Filnamn (Low) — Arbetsförmedlingen's CV_Förnamn_Efternamn recommendation.</summary>
internal sealed partial class B8FileNameRule : ICriterionRule
{
    public string CriterionId => "B8";

    public bool ReadsText => false;

    [GeneratedRegex(@"^CV[_\- ]\p{L}+([_\- ]\p{L}+)+\.(pdf|docx)$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex RecommendedRegex();

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;
        // Canonical CVs carry no filename until PR-9's Form C stores the original file —
        // the empty-name branch below reports the honest NotAssessed (CTO-bind Q6).
        var fileName = context.SourceFileName ?? string.Empty;

        if (string.IsNullOrWhiteSpace(fileName))
        {
            return context.NotAssessedFromRubric(
                NotAssessedKind.TextOnly, "Filnamnet kunde inte läsas ur källfilen.");
        }

        if (RecommendedRegex().IsMatch(fileName))
        {
            return CvCriterionVerdict.Assessed("B8", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural($"Filnamnet följer rekommendationen: {fileName}.")));
        }

        var lower = fileName.ToLowerInvariant();
        var generic = lower is "cv.pdf" or "cv.docx"
            || lower.StartsWith("document", StringComparison.Ordinal)
            || lower.StartsWith("dokument", StringComparison.Ordinal)
            || lower.StartsWith("untitled", StringComparison.Ordinal);

        var note = generic
            ? $"Generiskt filnamn: {fileName}. Rekommendation: CV_Förnamn_Efternamn.pdf."
            : $"Filnamnet följer inte rekommendationen CV_Förnamn_Efternamn: {fileName}.";
        return CvCriterionVerdict.Assessed("B8", category, CriterionVerdict.Warn,
            ReviewText.Cite(ReviewText.Structural(note)));
    }
}

/// <summary>
/// B2 Längd (High) — the imported PDF's page count (Fas 4b PR-6b, ADR 0093 §D4). NotAssessed
/// without geometry (the canonical arm, a DOCX/failed parse, or a pre-PR-6b import — the honest
/// ceiling never fabricates a length it could not read). Warn when the CV runs longer than the
/// recommended maximum, else Pass. WARN, not Fail, on the over-length case: an academic CV can
/// legitimately run longer (the rubric's academic exception the page count alone cannot
/// detect), so the determinism nudges rather than fails.
/// </summary>
internal sealed class B2PageCountRule : ICriterionRule
{
    public string CriterionId => "B2";

    public bool ReadsText => false;

    public CvCriterionVerdict Evaluate(CriterionEvaluationContext context)
    {
        var category = context.Criterion.Category;

        if (context.Layout?.PageCount is not { } pages)
        {
            return context.NotAssessedFromRubric(
                NotAssessedKind.TextOnly, "CV-längden kunde inte läsas ur källfilen.");
        }

        // The recommended page ceiling is rubric v2.1 DATA (thresholds.maxPages), read fail-loud.
        var maxPages = (int)context.Criterion.RequiredThreshold(RubricThresholdKeys.MaxPages);

        return pages > maxPages
            ? CvCriterionVerdict.Assessed("B2", category, CriterionVerdict.Warn,
                ReviewText.Cite(ReviewText.Structural(
                    $"CV:t är {pages} sidor. Sikta på högst {maxPages} sidor om det inte är ett akademiskt CV med bilaga.")))
            : CvCriterionVerdict.Assessed("B2", category, CriterionVerdict.Pass,
                ReviewText.Cite(ReviewText.Structural(
                    $"CV:t är {pages} {(pages == 1 ? "sida" : "sidor")}.")));
    }
}
