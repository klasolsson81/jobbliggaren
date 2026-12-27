using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Import;

/// <summary>
/// The import's chain from a file's bytes to what it proposes: read, scan for personnummer, derive
/// occupation candidates, resolve skill proposals (ADR 0074, ADR 0079 STEG 3). The import handler and the counts-only
/// replay (#2365, ADR 0197) both run this one chain, so the replay measures what the import does. <para>It takes no
/// file name and no clock, and it logs nothing. The file-kind gate, the file-name scan, the experience years and
/// everything persisted stay with the import handler.</para>
/// </summary>
public sealed class CvImportAnalysis(
    ICvFileReader reader,
    IOccupationCodeDeriver occupationDeriver,
    ISkillResolver skillResolver,
    INeverProposedSkillConcepts neverProposedSkills,
    ICvParsingLexicon lexicon)
{
    public async ValueTask<CvImportAnalysisResult> AnalyzeAsync(
        ReadOnlyMemory<byte> fileBytes, CvFileKind kind, CancellationToken cancellationToken)
    {
        // Never throws on a degraded file: it returns a fallback status. It honours the token
        // cooperatively (#272 SEC-2).
        var reading = await reader.ReadAsync(fileBytes, kind, cancellationToken);
        var extraction = reading.Extraction;

        // Personnummer guard on the extracted text, a DOCX's other stories and tracked changes, a
        // PDF's stream-order lines and the numbers beside the text included (ADR 0074 Invariant 1). The normalizer bridges
        // spaced/OCR-gapped forms on a transient scan copy only; the text that is segmented and stored is
        // the original, un-normalized extraction. It comes before anything of the reading is used, shown, derived from
        // or stored. The reader process has segmented the text by then, and has kept nothing.
        var bodyPersonnummer = CvPersonnummerScan.Find(extraction, kind);
        var bodyPersonnummerMatches = bodyPersonnummer.Matches;

        // A text no CV may hold is refused before anything is derived from it: what follows runs in this process, without
        // the reader's limits (#2556). ParsedResume.Create holds the same rule.
        var size = CvSize.Of(extraction.RawText).Validate();
        if (size.IsFailure)
            return CvImportAnalysisResult.Refused(extraction, bodyPersonnummerMatches, reading.Layout, size.Error);

        // The sections the reader found in the original text, or a Failed confidence when extraction yielded no
        // usable text (OQ5).
        ParsedResumeContent content;
        ResumeLanguage language;
        ParseConfidence confidence;

        var segmented = false;
        if (reading.Segmentation is { } segmentation)
        {
            // Only when the text gave none, so the count the user is told is the text's own.
            if (bodyPersonnummerMatches.Count == 0)
                bodyPersonnummerMatches = CvPersonnummerScan.FindInSections(segmentation);

            segmented = true;
            content = segmentation.Content;
            language = segmentation.DetectedLanguage;
            confidence = segmentation.Confidence with { Unread = extraction.Unread };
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

        // SSYK derivation (F4-3, Tier 1 multi-signal — Klas 2026-06-21): propose from a UNION of the CV's
        // occupation-bearing strings, education first. The user confirms later (ADR 0040 Beslut 4); an
        // empty list means manual selection. What a CV never proposes is dropped here.
        var sourceTitles = OccupationDerivationSources.Of(content);
        IReadOnlyList<OccupationCandidate> candidates = [];
        if (sourceTitles.Count > 0)
        {
            var derivation = await occupationDeriver.DeriveManyAsync(sourceTitles, cancellationToken);
            candidates = [.. derivation.Candidates.Where(ProposableOccupations.MayPropose)];
        }

        // Skill resolution (ADR 0079 STEG 3): the CV's claimed skill names resolved to JobTech concept ids
        // through the same SkillTaxonomyIndex the ads are extracted against. Unresolvable names drop
        // silently, and a degraded parse has empty content.Skills, so no proposals.
        var declaredSkills = skillResolver.ResolveDetailed(content.Skills, cancellationToken);

        // The reserve (#2365, ADR 0210): only when the declared list gives nothing that may be proposed, so a
        // list that gives a proposal is never diluted. One that gives only never-proposed concepts counts as
        // one that resolves nothing.
        var declaredSkillsProposed = declaredSkills.Any(MayPropose);
        var reserveSkills = declaredSkillsProposed
            ? []
            : skillResolver.ResolveReserve(SkillReserveSources.Of(content, lexicon), cancellationToken);

        // K3 (A) (ADR 0079 STEG 3 amendment): a concept the never-proposed artefact lists is dropped here,
        // for both sources, after resolution and not in the resolver, which also serves the user's own
        // additions.
        var skillProposals = declaredSkills
            .Concat(reserveSkills)
            .Where(MayPropose)
            .Select(s => new ProposedSkill(s.ConceptId, s.Label))
            .ToList();

        return new CvImportAnalysisResult(
            extraction, segmented, bodyPersonnummerMatches, content, language, confidence, candidates, skillProposals,
            declaredSkillsProposed, reading.Layout)
        {
            PersonnummerOutsideText = bodyPersonnummer.AnyOutsideText,
        };

        bool MayPropose(ResolvedSkill skill) => !neverProposedSkills.Contains(skill.ConceptId);
    }
}
