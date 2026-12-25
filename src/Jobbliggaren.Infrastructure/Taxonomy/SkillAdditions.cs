namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// Jobbliggaren's own skill words beside JobTech's snapshot (#2368, ADR 0213), from the committed
/// <c>skill-additions.v30.json</c> read by <see cref="SkillAdditionsLoader"/>. Only
/// <see cref="SkillTaxonomyIndex"/> reads them.
/// </summary>
/// <param name="TaxonomyVersion">The version of the skill taxonomy the words were chosen against.</param>
/// <param name="Synonyms">Further surfaces on concepts the snapshot has.</param>
/// <param name="Adopted">Concepts of a newer JobTech version, under JobTech's own id.</param>
/// <param name="Own">Concepts no JobTech version has. Users store the id, so it is permanent.</param>
internal sealed record SkillAdditions(
    string TaxonomyVersion,
    IReadOnlyList<SkillAddition> Synonyms,
    IReadOnlyList<SkillAddition> Adopted,
    IReadOnlyList<SkillAddition> Own)
{
    internal static SkillAdditions Empty { get; } = new(string.Empty, [], [], []);
}

/// <summary>One concept and the surfaces the additions give it.</summary>
internal sealed record SkillAddition(
    string ConceptId, string PreferredLabel, IReadOnlyList<SkillAdditionSurface> Surfaces);

/// <summary>One surface. <see cref="WrittenSurface"/> decides when it stands in a text.</summary>
internal sealed record SkillAdditionSurface(string Text, bool CapitalOnly, IReadOnlyList<string> NotBefore);
