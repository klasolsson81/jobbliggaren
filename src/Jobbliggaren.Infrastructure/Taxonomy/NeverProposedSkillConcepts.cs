using System.Collections.Frozen;
using Jobbliggaren.Application.Resumes.Abstractions;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// The <see cref="INeverProposedSkillConcepts"/> over the concept ids of the committed artefact, copied
/// once into a frozen set.
/// </summary>
internal sealed class NeverProposedSkillConcepts : INeverProposedSkillConcepts
{
    private readonly FrozenSet<string> _conceptIds;

    public NeverProposedSkillConcepts(IEnumerable<string> conceptIds)
    {
        ArgumentNullException.ThrowIfNull(conceptIds);

        _conceptIds = conceptIds.ToFrozenSet(StringComparer.Ordinal);
    }

    public bool Contains(string conceptId)
    {
        ArgumentNullException.ThrowIfNull(conceptId);

        return _conceptIds.Contains(conceptId);
    }
}
