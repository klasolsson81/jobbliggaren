using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Import;

/// <summary>
/// The import's chain from a file's bytes to what it proposes: extract, scan the text for personnummer,
/// segment, derive occupation candidates, resolve skill proposals (ADR 0074, ADR 0079 STEG 3). The import
/// handler and the counts-only replay (#2365, ADR 0197) both run this one chain, so the replay measures
/// what the import does.
///
/// <para>It takes no file name and no clock, and it logs nothing. The file-kind gate, the file-name scan,
/// the layout metrics, the experience years and everything persisted stay with the import handler.</para>
/// </summary>
public sealed class CvImportAnalysis(
    ICvTextExtractor extractor,
    IResumeSegmenter segmenter,
    IOccupationCodeDeriver occupationDeriver,
    ISkillResolver skillResolver,
    INeverProposedSkillConcepts neverProposedSkills)
{
    // Bounds the in-memory taxonomy scan a long CV can fan out (the DoS/UX bound, CTO Decision 2).
    private const int MaxDerivationSources = 40;

    public async ValueTask<CvImportAnalysisResult> AnalyzeAsync(
        ReadOnlyMemory<byte> fileBytes, CvFileKind kind, CancellationToken cancellationToken)
    {
        // Never throws on a degraded file: it returns a fallback status. It honours the token
        // cooperatively (#272 SEC-2).
        var extraction = extractor.Extract(fileBytes, kind, cancellationToken);

        // Personnummer guard on the extracted text, a DOCX's other stories and tracked changes and a
        // PDF's stream-order lines included (ADR 0074 Invariant 1). The normalizer bridges
        // spaced/OCR-gapped forms on a transient scan copy only; the text that is segmented and stored is
        // the original, un-normalized extraction.
        var scanCopy = PersonnummerTextNormalizer.Normalize(
            extraction.ScanText, PersonnummerGapProfile.ExtractedDocumentText);
        var bodyPersonnummerMatches = PersonnummerScanner.Scan(scanCopy);

        // Segment the original text, or record a Failed confidence when extraction yielded no usable
        // text (OQ5).
        ParsedResumeContent content;
        ResumeLanguage language;
        ParseConfidence confidence;

        var segmented = extraction.Status == CvExtractionStatus.Extracted
            && !string.IsNullOrWhiteSpace(extraction.RawText);
        if (segmented)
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

        // SSYK derivation (F4-3, Tier 1 multi-signal — Klas 2026-06-21): propose from a UNION of the CV's
        // occupation-bearing strings, education first. The user confirms later (ADR 0040 Beslut 4); an
        // empty list means manual selection.
        var sourceTitles = BuildDerivationSources(content);
        IReadOnlyList<OccupationCandidate> candidates = [];
        if (sourceTitles.Count > 0)
        {
            var derivation = await occupationDeriver.DeriveManyAsync(sourceTitles, cancellationToken);
            candidates = derivation.Candidates;
        }

        // Skill resolution (ADR 0079 STEG 3): the CV's claimed skill names resolved to JobTech concept ids
        // through the same SkillTaxonomyIndex the ads are extracted against. Unresolvable names drop
        // silently, and a degraded parse has empty content.Skills, so no proposals.
        // K3 (A) (ADR 0079 STEG 3 amendment): a concept the never-proposed artefact lists is dropped here,
        // after resolution and not in the resolver, which also serves the user's own additions.
        var skillProposals = skillResolver
            .ResolveDetailed(content.Skills, cancellationToken)
            .Where(s => !neverProposedSkills.Contains(s.ConceptId))
            .Select(s => new ProposedSkill(s.ConceptId, s.Label))
            .ToList();

        return new CvImportAnalysisResult(
            extraction, segmented, bodyPersonnummerMatches, content, language, confidence, candidates, skillProposals);
    }

    // Tier 1 multi-signal sources (Klas 2026-06-21): the CV's occupation-bearing strings in priority
    // order — every education Degree + Institution first (current studies are the desired-occupation
    // signal), then every experience Title + Organization. Title and Organization are both fed because
    // the layout-naive parser may put the role in either slot; the deriver matches occupations and
    // self-filters companies and schools to nothing. Trimmed and distinct (ordinal, ignoring case),
    // keeping priority order.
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
