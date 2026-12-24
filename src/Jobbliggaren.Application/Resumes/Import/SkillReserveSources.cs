using System.Collections.Frozen;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Import;

/// <summary>
/// Which lines of a parsed CV the skill reserve may read (#2365, ADR 0210): an experience entry's
/// <see cref="ParsedExperience.Title"/> and <see cref="ParsedExperience.Description"/>, an education
/// entry's <see cref="ParsedEducation.Degree"/>, and the free sections in <see cref="ReadSections"/>.
///
/// <para>An allow-list. Whatever is not named here is refused: the preamble, the contact details, the
/// profile, the languages, an employer's or a school's name, a period and an entry's raw text. A free
/// section is judged by its lexicon key and never by the heading as written, so a heading the lexicon
/// gives no key is refused, and so is a key the lexicon gains later.</para>
/// </summary>
public static class SkillReserveSources
{
    private static readonly FrozenSet<string> ReadSections = new[]
    {
        "projekt", "uppdrag", "kurser", "certifikat", "legitimation", "korkort",
    }.ToFrozenSet(StringComparer.Ordinal);

    internal static bool Reads(string freeSectionId) => ReadSections.Contains(freeSectionId);

    /// <summary>The readable lines, one CV line each, in the order experience, education, free sections.</summary>
    public static IEnumerable<string> Of(ParsedResumeContent content, ICvParsingLexicon lexicon)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(lexicon);

        return content.Experience
            .SelectMany(entry => Readable(LinesOf(entry.Title), lexicon).Concat(Readable(LinesOf(entry.Description), lexicon)))
            .Concat(content.Education.SelectMany(entry => Readable(LinesOf(entry.Degree), lexicon)))
            .Concat(content.Sections
                .Where(section => lexicon.TryResolveFreeSectionId(section.Heading) is { } id && Reads(id))
                .SelectMany(section => Readable(section.Entries.SelectMany(LinesOf), lexicon)));
    }

    private static IEnumerable<string> LinesOf(string? field) => field?.Split('\n') ?? [];

    private static IEnumerable<string> LinesOf(ParsedSectionEntry entry) =>
        LinesOf(entry.Title).Concat(entry.Lines.SelectMany(LinesOf));

    // "Intressen: schack", "Intressen/Hobby" and "• Referenser" are no headings to the segmenter, so what they head can stand
    // inside a field that is read. The field is read no further than such a line.
    private static IEnumerable<string> Readable(IEnumerable<string> lines, ICvParsingLexicon lexicon) =>
        lines.TakeWhile(line => !OpensARefusedSection(line, lexicon));

    private static bool OpensARefusedSection(string line, ICvParsingLexicon lexicon)
    {
        var start = 0;
        while (start < line.Length && !char.IsLetter(line[start]))
            start++;

        // Up to the colon for a heading the lexicon spells with another sign ("Kurser & certifikat"), and up
        // to the first sign for one that the lexicon has without it ("Intressen (urval)").
        var colon = line.IndexOf(':', start);
        var sign = start;
        while (sign < line.Length && (char.IsLetter(line[sign]) || char.IsWhiteSpace(line[sign])))
            sign++;

        return IsRefused(colon < 0 ? line[start..] : line[start..colon]) || IsRefused(line[start..sign]);

        bool IsRefused(string label) => lexicon.TryResolveFreeSectionId(label) is { } id && !Reads(id);
    }
}
