namespace Jobbliggaren.Application.Matching.Abstractions;

/// <summary>
/// Fas 4 STEG 15 (F4-15, ADR 0076 Decision 6) — resolves free-text CV skill names to
/// JobTech skill-taxonomy concept-ids, so the deterministic FULL match score can
/// compute skill overlap (CV skills ∩ ad <c>extracted_terms</c> concept-ids). NO
/// AI/LLM (ADR 0071). It REUSES the one inverted skill index that already backs the
/// ad-side keyword extractor (ADR 0075) — there is no parallel resolver (Decision 6);
/// the Infrastructure impl and the extractor share a single
/// <c>SkillTaxonomyIndex</c> singleton, so ad-side extraction and CV-side resolution
/// can never silently diverge on anchoring / most-specific-wins / Snowball parity.
/// <para>
/// <b>Fail-closed on absence (ADR 0076 Decision 7, CLAUDE.md §5):</b> a free-text
/// skill the taxonomy does not carry (a niche tool, a typo, an English term) is
/// dropped silently — it is normal, not an error. The method NEVER throws on an
/// unresolvable name and returns the set of successfully-resolved concept-ids
/// (possibly empty). An empty result flows into
/// <see cref="FullCandidateMatchProfile.CvSkillConceptIds"/> → the skill/requirement
/// dimensions report <c>NotAssessed</c> (degrade to Fast), never <c>NoMatch</c>.
/// </para>
/// <para>
/// The port surface is BCL-only (<c>string</c> in, concept-ids out). The impl lives
/// in Infrastructure (the embedded taxonomy + Snowball NLP are Infrastructure
/// machinery, parity <c>IJobAdKeywordExtractor</c>); it takes no <c>ILogger</c> and
/// never logs the skill names (they are decrypted CV-PII-adjacent, CLAUDE.md §5).
/// Synchronous — pure CPU over the in-memory index, no I/O (a fake-async signature
/// would imply I/O that does not exist).
/// </para>
/// </summary>
public interface ISkillResolver
{
    /// <summary>
    /// ADR 0079 STEG 3 — resolves the distinct JobTech skill concept-ids for
    /// <paramref name="freeTextSkills"/> (each a CV skill name), carrying each concept-id's
    /// preferred (canonical) label so the CV-seeded skill <b>chips</b> are user-readable
    /// (a bare concept-id is not — propose-and-approve needs the label, CLAUDE.md §5).
    /// Deduped per concept-id (one canonical label each), deterministic ordinal order.
    /// Fail-closed/honest-drop: unresolvable / blank entries are dropped, the result is
    /// possibly empty, never throws on an unresolvable name. Honours
    /// <paramref name="cancellationToken"/> between entries.
    /// </summary>
    IReadOnlyList<ResolvedSkill> ResolveDetailed(
        IEnumerable<string> freeTextSkills, CancellationToken cancellationToken);

    /// <summary>
    /// #2365, ADR 0210: the skills named in lines that are not a list of skills, for the import's reserve.
    /// The unit is one item within one line, and nothing is matched across two items or two lines. Three
    /// bounds <see cref="ResolveDetailed"/> does not have: words shaped like an e-mail or web address are
    /// not read; a label with a one-character lexeme ("C#", "A-truckar") counts only when it is the whole
    /// item; and a label of one lexeme counts inside a longer item only where it stands as written
    /// ("bakade" is not "Bakelser"). Same result shape and order as <see cref="ResolveDetailed"/>. Honours
    /// <paramref name="cancellationToken"/> between items.
    /// </summary>
    IReadOnlyList<ResolvedSkill> ResolveReserve(
        IEnumerable<string> lines, CancellationToken cancellationToken);

    /// <summary>
    /// ADR 0079 STEG 3 PR-C — skill typeahead for the editable skill chips' "add"
    /// affordance: a case-insensitive SUBSTRING match of <paramref name="query"/> against
    /// the taxonomy's labels + synonyms (the flat ~20k-concept vocabulary has no
    /// browsable hierarchy, unlike occupations). Deduped per concept-id, ranked
    /// prefix-before-contains then shortest label, capped. Each hit carries the canonical
    /// preferred label (never a synonym). A query shorter than the minimum, or blank,
    /// returns empty (no flooding). Distinct from <see cref="ResolveDetailed"/>, which
    /// resolves a FULL skill name via Snowball lexemes.
    /// </summary>
    IReadOnlyList<ResolvedSkill> Search(string query, CancellationToken cancellationToken);

    /// <summary>
    /// ADR 0079 STEG 3 PR-C — reverse-lookup: resolve stored skill concept-ids to their
    /// canonical labels (the skill analog of the occupation taxonomy reverse-lookup,
    /// ADR 0043). The flat ~20k-concept skill vocabulary is never shipped to the FE as a
    /// tree, so the settings page resolves the saved <c>PreferredSkills</c> concept-ids to
    /// names here for chip display instead of rendering opaque ids. Unknown ids are dropped
    /// silently (graceful — a stale/removed concept never crashes the read). Deterministic.
    /// </summary>
    IReadOnlyList<ResolvedSkill> ResolveLabels(
        IEnumerable<string> conceptIds, CancellationToken cancellationToken);

    /// <summary>
    /// #277 — group a set of skill concept-ids by the exact-label surface they share, so the
    /// ESCO + AF twins that one literal surface co-produces (e.g. "C#") render as ONE chip with
    /// both member ids. Each output group carries its canonical (preferred-first) concept-id +
    /// label and ALL member concept-ids (a concept-id with no co-resolving twin in the set → a
    /// one-member group). NEVER drops a concept-id (every input id appears in exactly one
    /// output group). Unknown/blank ids resolve to their own one-member group (id as label).
    /// Deterministic; honours <paramref name="cancellationToken"/> at the call boundary. The
    /// confirmed PreferredSkills set stays FLAT — this groups only at the read/offer surface.
    /// </summary>
    IReadOnlyList<ResolvedSkillGroup> GroupConceptIds(
        IEnumerable<string> conceptIds, CancellationToken cancellationToken);
}

/// <summary>
/// A resolved JobTech skill: its taxonomy concept-id + the preferred (canonical) label
/// for display. Non-PII taxonomy metadata. The Application-layer return shape of
/// <see cref="ISkillResolver.ResolveDetailed"/> (BCL-only), mapped to the Domain
/// <c>ProposedSkill</c> at the seeding call-site.
/// </summary>
public sealed record ResolvedSkill(string ConceptId, string Label);

/// <summary>
/// #277 — a grouped JobTech skill surface: the canonical (preferred-first) concept-id + its
/// display label, plus ALL the member concept-ids that share one exact-label surface (the ESCO
/// + AF twins one literal co-produces; a singleton carries exactly one member). Non-PII taxonomy
/// metadata. The Application-layer return shape of <see cref="ISkillResolver.GroupConceptIds"/>
/// (BCL-only). A read/offer-side projection only — the confirmed
/// <c>MatchPreferences.PreferredSkills</c> set stays FLAT (grade-inert by construction); a
/// chip carrying a multi-member group confirms ALL its member ids on the FE full-replace save.
/// </summary>
public sealed record ResolvedSkillGroup(
    string CanonicalConceptId, string Label, IReadOnlyList<string> MemberConceptIds);
