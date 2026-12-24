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
/// Used only to look up <see cref="OccupationWords"/>, whole, and what a CV never proposes. A JobTech name is read by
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
    /// What is left to read of <paramref name="title"/> once the titles that <paramref name="leftOut"/> answers
    /// true for are taken out, or null where nothing is. The others keep their qualifiers. It answers null for
    /// what it does not know.
    /// </summary>
    internal string? Without(string title, Func<string, bool?> leftOut) =>
        leftOut(WithoutLeadingModifiers(title)) switch
        {
            true => null,
            false => title,
            null => heads.WithoutAlternatives(title, stated => leftOut(WithoutLeadingModifiers(stated))),
        };

    /// <summary>
    /// The title without its leading seniority, employment form or licence. Keeps the last word whatever it
    /// is: a title of modifiers alone states no trade either way. The rest is cut out once, at the end, because
    /// a line of a CV has no length limit.
    /// </summary>
    internal string WithoutLeadingModifiers(string title)
    {
        var start = 0;
        while (true)
        {
            var space = title.IndexOf(' ', start);
            if (space < 0 || !_leadingModifiers.Contains(title[start..space]))
                return title[start..];

            start = space + 1;
            while (start < title.Length && char.IsWhiteSpace(title[start]))
                start++;
        }
    }
}
