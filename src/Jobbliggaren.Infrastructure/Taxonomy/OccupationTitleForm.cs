using System.Collections.Frozen;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// #2365: how a job title in a CV is read into the titles it states. People write several titles with a
/// slash ("Undersköterska/Vårdbiträde"), add a shift, an employer or a form of employment after a comma, a
/// bracket or a dash ("Lastbilschaufför, vikarie", "Sjuksköterska (natt)"), and put seniority, employment
/// form or licence first ("Junior webbutvecklare"). None of that names another trade. The separators and
/// the leading words come from the committed <c>occupation-title-form.v1.json</c>, read by
/// <see cref="OccupationTitleFormLoader"/>.
/// <para>
/// Used only to look up <see cref="OccupationWords"/>, whole. A JobTech name is read by
/// <see cref="OccupationNameHeadRule"/> as before.
/// </para>
/// </summary>
internal sealed class OccupationTitleForm(OccupationNameHeadRule heads, IEnumerable<string> leadingModifiers)
{
    private readonly FrozenSet<string> _leadingModifiers =
        leadingModifiers.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The titles <paramref name="title"/> states, in its order.</summary>
    internal IReadOnlyList<string> TitlesIn(string title) =>
        [.. heads.HeadsOf(title).Select(WithoutLeadingModifiers)];

    /// <summary>
    /// The title without its leading seniority, employment form or licence. Keeps the last word whatever it
    /// is: a title of modifiers alone states no trade either way.
    /// </summary>
    internal string WithoutLeadingModifiers(string title)
    {
        var rest = title;
        while (true)
        {
            var space = rest.IndexOf(' ', StringComparison.Ordinal);
            if (space < 0 || !_leadingModifiers.Contains(rest[..space]))
                return rest;
            rest = rest[(space + 1)..].TrimStart();
        }
    }
}
