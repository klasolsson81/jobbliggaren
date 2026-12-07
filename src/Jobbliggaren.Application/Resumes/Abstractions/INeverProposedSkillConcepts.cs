namespace Jobbliggaren.Application.Resumes.Abstractions;

/// <summary>
/// The skill concepts that are never proposed from a CV: a concept whose label, shown as the user's own
/// skill, can reveal a special category of personal data (GDPR Art. 9(1)). Decided by Klas as K3 (A) on
/// 2026-11-30 and recorded in the ADR 0079 STEG 3 amendment. Only the proposal is withheld: the user can
/// still add such a concept.
///
/// <para>A predicate only. The set itself is not handed out.</para>
/// </summary>
public interface INeverProposedSkillConcepts
{
    bool Contains(string conceptId);
}
