using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// Fas 4 STEG 15 (F4-15, ADR 0076 Decision 6) — the CV-side <see cref="ISkillResolver"/>.
/// A thin adapter over the shared <see cref="SkillTaxonomyIndex"/> (the SAME singleton
/// the ad-side <see cref="JobAdKeywordExtractor"/> uses) — there is no parallel index
/// (Decision 6). Resolves EACH skill name independently (a CV's <c>Skills</c> are
/// discrete claimed competencies, unlike an ad's free prose) and unions the resolved
/// concept-ids, so two unrelated CV skills can never combine into a spurious
/// multi-word concept match. NO AI/LLM; never logs the names (CLAUDE.md §5).
/// </summary>
internal sealed class SkillResolver(SkillTaxonomyIndex index) : ISkillResolver
{
    // ADR 0079 STEG 3 — labelled resolution for CV-seeded skill chips. Unions across CV
    // skills, dedupes per concept-id (first preferred label wins — MatchForms already
    // keeps one form per concept-id, and the same concept-id resolves to the same label
    // regardless of which CV skill hit it), and returns a deterministic ordinal order so
    // the proposal jsonb + chips are reproducible.
    public IReadOnlyList<ResolvedSkill> ResolveDetailed(
        IEnumerable<string> freeTextSkills, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(freeTextSkills);

        var byConcept = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var skill in freeTextSkills)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(skill))
                continue;
            foreach (var form in index.ResolveForms(skill))
                byConcept.TryAdd(form.ConceptId, form.PreferredLabel);
        }

        return InConceptOrder(byConcept);
    }

    public IReadOnlyList<ResolvedSkill> ResolveReserve(
        IEnumerable<string> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var byConcept = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in lines.SelectMany(InlineSeparators.Split))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var form in ReserveForms(item))
                byConcept.TryAdd(form.ConceptId, form.PreferredLabel);
        }

        return InConceptOrder(byConcept);
    }

    private IEnumerable<SkillForm> ReserveForms(string item)
    {
        var text = InlineSeparators.TrimGlue(item);
        if (!index.IsLabel(text))
            text = text.TrimEnd('.', ':');

        // "C" alone is a driving-licence class as often as a language.
        if (text.Length < 2)
            return [];

        // An item that is a label resolves to that label alone. A surface of our own additions must also stand
        // there as written (ADR 0213): "react" and "excel" between two commas of a sentence are English verbs.
        if (index.IsLabel(text))
            return index.ResolveForms(text).Where(form => form.AsWritten?.StandsIn(text) ?? true);

        // In a running text a label of several lexemes is matched by its stems, and a label of one only where
        // it stands as written. "C#", "C++" and "C" share the lexeme "c", and "Modul 2" holds both lexemes of
        // "Modula-2", so a label with a one-character lexeme is not matched there at all. A surface of our own
        // additions counts where it stands as written (ADR 0213). ResolveForms does not ask that of a prose that
        // is a label once its addresses are gone ("excel anna@exempel.se"), so it is asked here.
        var prose = WebAddressTokens.Remove(text, index.IsLabel);
        return index.ResolveForms(prose)
            .Where(form => form.AsWritten?.StandsIn(prose) ?? form.Lexemes.Count > 1)
            .Concat(WrittenLabels.In(prose, index))
            .Where(form => form.Lexemes.All(lexeme => lexeme.Length > 1));
    }

    private static List<ResolvedSkill> InConceptOrder(Dictionary<string, string> labelByConcept) =>
        labelByConcept
            .Select(kv => new ResolvedSkill(kv.Key, kv.Value))
            .OrderBy(r => r.ConceptId, StringComparer.Ordinal)
            .ToList();

    // ADR 0079 STEG 3 PR-C — skill typeahead. Thin adapter over the shared index's
    // substring search; caps results so the picker stays bounded. Synchronous CPU over
    // the in-memory index (ct honoured at the call boundary only — a single capped scan).
    private const int MaxSearchResults = 20;

    public IReadOnlyList<ResolvedSkill> Search(string query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return index
            .Search(query, MaxSearchResults)
            .Select(hit => new ResolvedSkill(hit.ConceptId, hit.Label))
            .ToList();
    }

    // ADR 0079 STEG 3 PR-C — reverse-lookup for saved skill chips. Thin adapter over the
    // shared index's concept-id → label map; unknown ids drop silently.
    public IReadOnlyList<ResolvedSkill> ResolveLabels(
        IEnumerable<string> conceptIds, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return index
            .ResolveLabels(conceptIds)
            .Select(hit => new ResolvedSkill(hit.ConceptId, hit.Label))
            .ToList();
    }

    // #277 — group concept-ids by shared exact-label surface (ESCO + AF twins → one chip). Thin
    // adapter over the shared index's GroupConceptIds; the index guards the no-drop/partition
    // invariant. Synchronous CPU over the in-memory index (ct honoured at the call boundary).
    public IReadOnlyList<ResolvedSkillGroup> GroupConceptIds(
        IEnumerable<string> conceptIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conceptIds);
        cancellationToken.ThrowIfCancellationRequested();
        return index
            .GroupConceptIds(conceptIds)
            .Select(g => new ResolvedSkillGroup(g.CanonicalConceptId, g.CanonicalLabel, g.MemberConceptIds))
            .ToList();
    }
}
