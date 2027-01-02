using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Common;

/// <summary>
/// Decides which parsed entries the automatic save offers the aggregate as structured entries, and
/// keeps the rest word for word in the user's own section (#2357, #1060 β-4). Klas, 2026-11-29: the CV
/// is saved, and an entry the Domain cannot build is kept word for word in a section under the heading
/// the user wrote. Klas, 2026-12-28: also when it is the CV's only job or only education (#2556, ADR 0196
/// amendment 2026-12-28).
///
/// <para><b>A content decision, not a projection.</b> <see cref="AutoPromoteContentMapper"/>'s policies
/// project every entry it is offered; this type decides what it is offered, so the two change for
/// different reasons and live apart (senior-cto-advisor, #1060 β-3 bind, 2026-08-02). It runs in
/// <see cref="AutoPromoteGate.Evaluate"/>, before the mapper, on the automatic save and its read side
/// alike. It is pure and returns the same instance when nothing moves.</para>
///
/// <para><b>Which entries move.</b> An entry moves when the Domain cannot build it — asked through
/// <see cref="ResumeEntryBuildability"/> about the very entry the aggregate would see, through the
/// mapper's own per-entry projection, so no rule is re-typed here — and the aggregate could hold it as
/// free text: its heading is present and within <see cref="ResumeSection.HeadingMaxLength"/>, and every
/// line is non-blank and fits (<see cref="SectionEntry.LineFits"/>). An entry that cannot be held stays
/// where it is and the CV is held back on its own code.</para>
///
/// <para><b>What else moves.</b> An entry that stays structured keeps the leading lines of its
/// description that fit its kind's cap (<see cref="Experience.DescriptionMaxLength"/>,
/// <see cref="Education.DescriptionMaxLength"/>); the lines past them that fit a free-section
/// entry move, word for word, as one entry in its own section at its place
/// (<see cref="AutoPromoteContentMapper.CutDescription"/>, the one cut both read; ADR 0194 D4). A first
/// line too long for either is kept nowhere.</para>
///
/// <para><b>Moving may empty a kind.</b> The saved CV then has no job, or no education, and holds the
/// text under the user's heading. The review reads that heading, so it says that the part cannot be
/// judged and never that it is missing. A kind with no buildable entry stays, and the CV is held back,
/// when it has <see cref="MostEntriesRead"/> entries: text past them may have been dropped, and the CV would
/// be saved without it and without a word.</para>
///
/// <para><b>What a moved entry is.</b> Its <see cref="ParsedExperience.RawText"/> or
/// <see cref="ParsedEducation.RawText"/> lines, verbatim and in document order, as one entry with no
/// title: the engine never promotes a line to a title (ADR 0071). It goes under the entry's own
/// <see cref="ParsedExperience.SectionHeading"/>, never under a heading the engine writes. An entry
/// with no heading — only an artifact stored before the heading was carried — never moves.</para>
///
/// <para><b>Where it goes.</b> Into the free section the segmenter made for the same occurrence, when
/// exactly one section carries that heading, at <see cref="ParsedExperience.RoutedEntriesBefore"/>
/// plus the entries already moved into it, so it keeps its place among the lines set aside around it.
/// When several sections carry the heading, it joins the first, at the end. When none does, a section
/// is made for it after every existing one, jobs before educations.</para>
/// </summary>
internal static class AutoPromoteEntryRouter
{
    // The segmenter reads at most this many entries of a kind and drops the rest
    // (HeadingDrivenResumeSegmenter.MaxEntries).
    internal const int MostEntriesRead = 100;

    public static ParsedResumeContent Route(ParsedResumeContent parsed)
    {
        ArgumentNullException.ThrowIfNull(parsed);

        var (keptExperience, movedExperience) = Partition(
            parsed.Experience,
            e => ResumeEntryBuildability.Validate(
                ResumeContentMapper.ToExperience(AutoPromoteContentMapper.ToExperienceDto(e))).IsSuccess,
            e => e.SectionHeading,
            e => e.RoutedEntriesBefore,
            e => e.RawText,
            e => AutoPromoteContentMapper.CutDescription(e.Description, Experience.DescriptionMaxLength).Movable);

        var (keptEducation, movedEducation) = Partition(
            parsed.Education,
            e => ResumeEntryBuildability.Validate(
                ResumeContentMapper.ToEducation(AutoPromoteContentMapper.ToEducationDto(e))).IsSuccess,
            e => e.SectionHeading,
            e => e.RoutedEntriesBefore,
            e => e.RawText,
            e => AutoPromoteContentMapper.CutDescription(e.Description, Education.DescriptionMaxLength).Movable);

        if (movedExperience.Count == 0 && movedEducation.Count == 0)
            return parsed;

        return parsed with
        {
            Experience = keptExperience,
            Education = keptEducation,
            Sections = Place(parsed.Sections, [.. movedExperience, .. movedEducation]),
        };
    }

    // An entry set aside, with the evidence of where it goes.
    private sealed record MovedEntry(string Heading, int RoutedEntriesBefore, ParsedSectionEntry Entry);

    private static (IReadOnlyList<T> Kept, IReadOnlyList<MovedEntry> Moved) Partition<T>(
        IReadOnlyList<T> entries,
        Func<T, bool> isBuildable,
        Func<T, string?> heading,
        Func<T, int> routedEntriesBefore,
        Func<T, string> rawText,
        Func<T, IReadOnlyList<string>> movableRemainder)
    {
        var kept = new List<T>();
        var moved = new List<MovedEntry>();
        foreach (var entry in entries)
        {
            var sectionHeading = heading(entry);
            if (!isBuildable(entry))
            {
                // An entry that moves carries its whole RawText, its description included, so nothing
                // of it is moved a second time.
                var lines = rawText(entry).Split('\n');
                if (sectionHeading is not null && CanHold(sectionHeading, lines))
                {
                    moved.Add(new MovedEntry(sectionHeading, routedEntriesBefore(entry), new ParsedSectionEntry(null, lines)));
                    continue;
                }

                kept.Add(entry);
                continue;
            }

            kept.Add(entry);

            // A structured entry keeps the lines of its description that fit the Domain's cap; the lines
            // past them go word for word to its own section, at its place (ADR 0194 D4; Klas 2026-12-01,
            // "Ja, i samma PR (Rek.)", for a job; an education the same way, #2358).
            if (sectionHeading is not null && movableRemainder(entry) is { Count: > 0 } remainder
                && CanHold(sectionHeading, remainder))
            {
                moved.Add(new MovedEntry(sectionHeading, routedEntriesBefore(entry), new ParsedSectionEntry(null, remainder)));
            }
        }

        return kept.Count == 0 && entries.Count >= MostEntriesRead ? (entries, []) : (kept, moved);
    }

    private static bool CanHold(string heading, IReadOnlyList<string> lines) =>
        !string.IsNullOrWhiteSpace(heading)
        && heading.Length <= ResumeSection.HeadingMaxLength
        && lines.All(line => !string.IsNullOrWhiteSpace(line) && SectionEntry.LineFits(line));

    private static IReadOnlyList<ParsedSection> Place(IReadOnlyList<ParsedSection> sections, IReadOnlyList<MovedEntry> moved)
    {
        var existing = sections.Select(s => (s.Heading, Entries: s.Entries.ToList())).ToList();
        var movedInto = new int[existing.Count];
        var created = new List<(string Heading, List<ParsedSectionEntry> Entries)>();

        foreach (var entry in moved)
        {
            var matches = Enumerable.Range(0, existing.Count)
                .Where(i => string.Equals(existing[i].Heading, entry.Heading, StringComparison.Ordinal))
                .ToList();

            if (matches.Count == 1)
            {
                var at = matches[0];
                // An offset outside the section cannot arise, because one producer writes both in one
                // pass; were it to, the entry is put at the nearest end rather than lost.
                var position = Math.Clamp((long)entry.RoutedEntriesBefore + movedInto[at], 0, existing[at].Entries.Count);
                existing[at].Entries.Insert((int)position, entry.Entry);
                movedInto[at]++;
                continue;
            }

            if (matches.Count > 1)
            {
                existing[matches[0]].Entries.Add(entry.Entry);
                continue;
            }

            var own = created.FindIndex(c => string.Equals(c.Heading, entry.Heading, StringComparison.Ordinal));
            if (own < 0)
                created.Add((entry.Heading, [entry.Entry]));
            else
                created[own].Entries.Add(entry.Entry);
        }

        return
        [
            .. existing.Select(s => new ParsedSection(s.Heading, s.Entries)),
            .. created.Select(s => new ParsedSection(s.Heading, s.Entries)),
        ];
    }
}
