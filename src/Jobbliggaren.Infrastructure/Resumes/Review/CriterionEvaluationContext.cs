using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Sections;

namespace Jobbliggaren.Infrastructure.Resumes.Review;

/// <summary>
/// The immutable inputs one <c>ICriterionRule</c> evaluates against (Fas 4 STEG 9, F4-9;
/// renamed from <c>CvReviewContext</c> in Fas 4b PR-4 when ADR 0093 §D8 gave that name to
/// the unified engine INPUT — this record is the engine's per-criterion bundle over it).
/// Built once per criterion by <see cref="CvReviewEngine"/>: the unified review context
/// (source-agnostic content view + linear citation substrate), the rubric criterion being
/// scored, the render profile, the analysis language, the knowledge-bank lists, the NLP
/// analyzer, and the pre-parsed dated experiences (so the conditional-Period rules
/// A4/B6/B7 share one parse — V-C).
/// </summary>
internal sealed record CriterionEvaluationContext(
    CvReviewContext Review,
    RubricCriterion Criterion,
    RenderProfile Profile,
    TextLanguage Language,
    ClicheList Cliches,
    VerbMapping Verbs,
    ITextAnalyzer Analyzer,
    // Fas 4b PR-6 (ADR 0093 §D4): the C7 spelling criterion reads the Hunspell checker +
    // the versioned proper-noun/tech-term allowlist through the context (rules are new()'d
    // with no ctor deps — parity with how Analyzer/Cliches/Verbs reach the rules).
    ISpellChecker SpellChecker,
    SpellingAllowlist Allowlist,
    IReadOnlyList<DatedExperience> DatedExperiences,
    // Fas 4b 8b.4b (ADR 0108): B1's ORDER half. Computed once per review by CvReviewEngine from
    // the linear text + the lexicon + cv-conventions, and reaching the rule through the context —
    // the same route Analyzer/Cliches/Verbs, SpellChecker/Allowlist and Layout already take (rules
    // are new()'d with no ctor deps). It is the SAME SectionOrderAnalyzer the improvement engine's
    // SectionReorderTransform proposes against, so the judge and the proposer cannot disagree.
    SectionOrderAssessment SectionOrder,
    // Fas 4b #891 (ADR 0108): D3's recommended body-font allowlist, from cv-conventions (a
    // RECOMMENDATION). The engine surfaces it here so D3StandardFontRule reaches it through the
    // context (parity SectionOrder/Allowlist — new()'d rules, no ctor deps). The <10 pt band is a
    // THRESHOLD read from the rubric via context.Criterion.RequiredThreshold, not carried here.
    IReadOnlyList<string> FontAllowlist,
    // #2357 (dotnet-architect, 2026-12-01): the typed kinds whose text the CV holds as free text,
    // read by the engine off each free section's heading (CvHeadingDetector.KindOfHeadingLine). A
    // rule that asserts something about a kind's structured entries asks this before it asserts an
    // absence the free text may refute (senior-cto-advisor R6). Empty on the staging arm.
    IReadOnlySet<ParsedSectionKind> FreeSectionKinds,
    // #2535: a rule that works through the text word by word checks this in its loop.
    CancellationToken CancellationToken)
{
    /// <summary>The source-agnostic structured content view (CV-PII, decrypted upstream).</summary>
    public ReviewableCv Content => Review.Content;

    /// <summary>
    /// The linear citation substrate cited spans resolve against (Invariant 2): the raw
    /// extraction for a staging CV, the shared linearizer's output for a canonical one
    /// (ADR 0093 §D8 — one member, two honest substrates).
    /// </summary>
    public string RawText => Review.LinearText;

    public CvReviewSourceKind Source => Review.Source;

    /// <summary>PII-safe scan outcome (B4): the gate's outcome for staging, the clean outcome of
    /// the save guard for canonical. It says what a scan found, never that none exists.</summary>
    public PersonnummerScanOutcome Personnummer => Review.Personnummer;

    /// <summary>Source filename (B8) — null on the canonical arm until PR-9's Form C.</summary>
    public string? SourceFileName => Review.SourceFileName;

    /// <summary>Source content type (D1) — null on the canonical arm (no source file).</summary>
    public string? SourceContentType => Review.SourceContentType;

    /// <summary>Parse-extraction integrity (D1) — null on the canonical arm (nothing was parsed).</summary>
    public ParseFallbackReason? ParseFallback => Review.ParseFallback;

    /// <summary>The parts of the source file the reader did not read (B4, D1).</summary>
    public UnreadParts Unread => Review.Unread;

    /// <summary>Non-PII PDF layout metrics (Fas 4b PR-6b) — B2 page count / D9 file size / E2
    /// whitespace. Null on the canonical arm (no source file until PR-9's Form C) so those
    /// geometry criteria verdict NotAssessed (honest ceiling).</summary>
    public CvLayoutMetrics? Layout => Review.Layout;

    /// <summary>The detected/known section kinds (D6) — parse-confidence-derived for
    /// staging, known-by-construction from the linearizer for canonical.</summary>
    public IReadOnlyList<ParsedSectionKind> DetectedSections => Review.DetectedSections;

    /// <summary>
    /// A NotAssessed verdict for this criterion carrying the rubric's (kind, reason) pair when the
    /// asset authors both, otherwise the given code fallback pair (#2083). The pair is taken whole
    /// or not at all, so a rubric reason is never shown beside a kind it was not authored with.
    /// </summary>
    public CvCriterionVerdict NotAssessedFromRubric(NotAssessedKind fallbackKind, string fallbackReason) =>
        Criterion is { NotAssessedKind: { } kind, NotAssessedReason: { } reason }
            ? CvCriterionVerdict.NotAssessed(Criterion.Id, Criterion.Category, kind, reason)
            : CvCriterionVerdict.NotAssessed(Criterion.Id, Criterion.Category, fallbackKind, fallbackReason);
}

/// <summary>
/// A work-experience entry with its period resolved to dates (V-C). A canonical entry
/// maps its structured <c>DateOnly</c>s directly (ongoing = the same far-future sentinel
/// the period parser emits); a staging entry is date-parsed from its freeform period
/// string. Entries whose period cannot be resolved have <see cref="Start"/>/<see cref="End"/>
/// null and <see cref="Parsed"/> = false — they are excluded from the date-based criteria,
/// which report NotAssessed when too few entries parse.
/// </summary>
internal sealed record DatedExperience(
    ReviewableExperience Source,
    DateOnly? Start,
    DateOnly? End,
    string? FormatToken)
{
    public bool Parsed => Start is not null && End is not null && FormatToken is not null;
}
