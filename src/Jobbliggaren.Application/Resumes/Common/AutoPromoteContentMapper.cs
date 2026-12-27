using Jobbliggaren.Application.Resumes.Queries;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Common;

/// <summary>
/// The bound verbatim projection <c>ParsedResumeContent → ResumeContentDto</c> (CV-pivot
/// PR 5a mapping table, CTO-bind 2026-07-17 §1). Projects to the TRANSPORT shape — not the
/// domain — so auto-promote funnels through the exact same promote pipeline as user-promote
/// (personnummer guard on the DTO → <c>ResumeContentMapper.ToDomain</c> →
/// <c>Resume.CreateFromParsed</c>), keeping ONE guard surface and ONE validation authority.
///
/// <para>Pure projection, four bound policies, zero synthesis (ADR 0071/CLAUDE.md §5):</para>
/// <list type="bullet">
/// <item><b>Name:</b> none (ADR 0142 D7), and the parsed <c>Contact.FullName</c> is never used
/// (Klas-bound 2026-07-16).</item>
/// <item><b>Dates:</b> the parse carries only loose period strings, so structured dates are
/// honestly absent (null/null) and the verbatim <c>Period</c> rides <c>RawPeriod</c>
/// UNTRUNCATED — an over-long period is for the buildability gate to reject, not for this
/// projection to silently shorten (#914 honest-date-absence).</item>
/// <item><b>Description:</b> the segmenter's own description of the entry, a job's (#2353,
/// senior-cto-advisor D11) and an education's alike (#2358): the block without its header, period and
/// organisation lines, with the lines the segmenter
/// attached above and below it (#2347), verbatim and in document order. Never the
/// <c>RawText</c> block itself, which would double those lines in render and feed them to the review
/// engine as <c>TextIsDescriptionOnly</c> prose. Over the kind's own cap
/// (<see cref="Experience.DescriptionMaxLength"/>, <see cref="Education.DescriptionMaxLength"/>) the
/// description keeps its longest leading run of whole lines within the cap, and none when its first
/// line alone is over it (senior-cto-advisor 2026-11-30, addendum 6), so a description never moves an
/// entry from Promoted to Blocked (<see cref="CutDescription"/>). The lines past the cut are kept word
/// for word in the entry's own section by <see cref="AutoPromoteEntryRouter"/> (#2357). An entry parsed
/// before the segmenter read descriptions promotes with none; nothing is re-parsed or backfilled
/// (CTO-bind §1 fork (a), whose premise D11 retired).</item>
/// <item><b>Sections:</b> a free-section entry over the Domain's caps is re-partitioned, never
/// truncated (#2348, senior-cto-advisor 2026-11-29). A Title over
/// <see cref="SectionEntry.TitleMaxLength"/> becomes the entry's first line, and lines over
/// <see cref="SectionEntry.LinesMaxLength"/> are split at line boundaries into consecutive entries,
/// the first keeping the Title. A single line over the cap (one that does not
/// <see cref="SectionEntry.LineFits"/>) stays whole, and the buildability gate
/// refuses it.</item>
/// </list>
///
/// <para>Entries are NEVER filtered or dropped here: an entry missing its organization projects
/// with an empty company (identical under the buildability rule's <c>IsNullOrWhiteSpace</c>,
/// which <c>ValidateContent</c> applies)
/// and the buildability gate turns it into an honest <c>LeftPending(IncompleteContent)</c> —
/// silently dropping the entry would promote a CV that says less than the file did. Which entries
/// this projection is OFFERED is decided before it, by <see cref="AutoPromoteEntryRouter"/> (#2357),
/// which keeps an entry the Domain cannot build as free text under its own heading.</para>
/// </summary>
internal static class AutoPromoteContentMapper
{
    public static ResumeContentDto ToContentDto(ParsedResumeContent parsed)
    {
        var contact = parsed.Contact;

        var experiences = parsed.Experience.Select(ToExperienceDto).ToList();

        var educations = parsed.Education.Select(ToEducationDto).ToList();

        var skills = parsed.Skills
            .Select(name => new SkillDto(name, YearsExperience: null))
            .ToList();

        // Import parsing yields language NAMES only — an unknown level is unknown, not
        // "basic" (LanguageProficiency.NotStated, ADR 0074 OQ3 honesty).
        var languages = parsed.Languages
            .Select(name => new SpokenLanguageDto(name, LanguageProficiency.NotStated.Name))
            .ToList();

        var sections = parsed.Sections
            .Select(s => new ResumeSectionDto(
                s.Heading,
                s.Entries
                    .SelectMany(ProjectSectionEntry)
                    .ToList()))
            .ToList();

        // Preamble → Preamble, the IDENTITY projection, and it is the whole of #1060's carrier
        // bind (CTO 2026-07-27). Until then the preamble was deliberately not mapped, because a
        // policy gate had already refused every parse that carried one; retiring that gate
        // without carrying the text would have been ADR 0109 §3's "dropping is the bug" — and
        // reading it back off the staging artifact instead (the earlier D2(d) bind) would have
        // been the same drop on a 30-day timer, because the promoted parse is hard-deleted then.
        //
        // Identity is the only honest mapping available. → Summary would MINT "this IS your
        // profile", ADR 0109 §1's one absolute prohibition. → Section is impossible without
        // minting a heading the user never wrote (Resume.SectionHeadingRequired), and that
        // heading would render into a document she sends to employers. Carrying it under its
        // own name asserts nothing about what it is, which is exactly what the doctrine asks:
        // the engine describes, the user classifies.
        //
        // SkillGroups: the parse has no grouping concept — an empty overlay, never an
        // invented one.
        return new ResumeContentDto(
            new PersonalInfoDto(FullName: null, contact.Email, contact.Phone, contact.Location, contact.Links),
            experiences,
            educations,
            skills,
            Summary: parsed.Profile,
            Languages: languages,
            SkillGroups: [],
            Sections: sections,
            Preamble: parsed.Preamble);
    }

    /// <summary>One work-experience entry, as <see cref="ToContentDto"/> projects every one of them:
    /// the Dates and Description policies above. Named so a caller that asks the Domain about ONE
    /// entry (#2357) asks about the entry the aggregate will see, with no
    /// second copy of the projection.</summary>
    public static ExperienceDto ToExperienceDto(ParsedExperience e) => new(
        Company: e.Organization ?? string.Empty,
        Role: e.Title ?? string.Empty,
        StartDate: null,
        EndDate: null,
        Description: CutDescription(e.Description, Experience.DescriptionMaxLength).Kept,
        RawPeriod: e.Period);

    /// <summary>One education entry, as <see cref="ToContentDto"/> projects every one of them
    /// (#2357), its description under the same policy as a job's (#2358).</summary>
    public static EducationDto ToEducationDto(ParsedEducation e) => new(
        Institution: e.Institution ?? string.Empty,
        Degree: e.Degree ?? string.Empty,
        StartDate: null,
        EndDate: null,
        RawPeriod: e.Period,
        Description: CutDescription(e.Description, Education.DescriptionMaxLength).Kept);

    /// <summary>The Description policy's one cut (addendum 6; #2357), read by this projection for what
    /// the entry keeps and by <see cref="AutoPromoteEntryRouter"/> for what it may move. A description
    /// within <paramref name="maxLength"/>, the kind's own cap, is kept whole. Over it, the entry keeps the
    /// longest leading run of whole lines whose joined text, the string the Domain measures, fits; the
    /// cut stops at the first line that does not and never skips one to fit a later one. Of the lines
    /// past the cut, <see cref="DescriptionCut.Movable"/> is their leading run that each fit a free-section
    /// entry (<see cref="SectionEntry.LineFits"/>), stopping, by the same rule, at the first that does not.
    /// A first line that fits neither cap is therefore kept nowhere and moved nowhere.</summary>
    internal static DescriptionCut CutDescription(string? description, int maxLength)
    {
        if (description is null || description.Length <= maxLength)
            return new DescriptionCut(description, []);

        var cut = description.LastIndexOf('\n', maxLength);
        var kept = cut > 0 ? description[..cut] : null;
        var rest = (cut >= 0 ? description[(cut + 1)..] : description).Split('\n');

        return new DescriptionCut(kept, [.. rest.TakeWhile(SectionEntry.LineFits)]);
    }

    /// <summary>What an entry's description keeps, and the lines past it the automatic save may move.</summary>
    internal readonly record struct DescriptionCut(string? Kept, IReadOnlyList<string> Movable);

    // The Sections policy: a Title over its cap becomes the first line, then the lines are split
    // greedily at line boundaries so no entry's lines pass SectionEntry.LinesMaxLength, measured by
    // the Domain's own LineLength. Order is kept and the first entry keeps the Title.
    private static IEnumerable<SectionEntryDto> ProjectSectionEntry(ParsedSectionEntry entry)
    {
        var title = entry.Title;
        IReadOnlyList<string> lines = entry.Lines;
        if (title is { Length: > SectionEntry.TitleMaxLength })
        {
            lines = [title, .. lines];
            title = null;
        }

        var chunk = new List<string>();
        var length = 0;
        foreach (var line in lines)
        {
            var lineLength = SectionEntry.LineLength(line);
            if (chunk.Count > 0 && length + lineLength > SectionEntry.LinesMaxLength)
            {
                yield return new SectionEntryDto(title, chunk);
                title = null;
                chunk = [];
                length = 0;
            }

            chunk.Add(line);
            length += lineLength;
        }

        yield return new SectionEntryDto(title, chunk);
    }
}
