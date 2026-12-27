using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.QA.Corpus.Layout;

namespace Jobbliggaren.QA.Corpus.Harness;

/// <summary>Where one authored entry block landed in the PROMOTED CV (#2357, §2b). Evaluated in
/// declaration order; the first that holds is the fate.</summary>
public enum BlockFate
{
    /// <summary>The block's key is not in the extracted text, so nothing downstream of it means
    /// anything. An instrument signal, asserted empty by the report test.</summary>
    NotInExtractedText,

    /// <summary>The CV did not promote. Rendered as an em-dash, never as a count.</summary>
    NotAssessed,

    /// <summary>The key IS the field it names on a promoted entry of its side: an employer or
    /// institution marker is a <c>Company</c> or <c>Institution</c> value, a role key is a
    /// <c>Role</c> value. Exact ordinal equality, the marker trace's structural contract. A detail line
    /// is in the description of the education it was written under (#2358), and a profile link is one of the
    /// contact's links (#2356).</summary>
    OwnField,

    /// <summary>Not its field, but inside its side's structured section: fused into another value,
    /// in the other slot, or carrying a suffix.</summary>
    InItsSectionNotAsItsField,

    /// <summary>Held as free text in one of the promoted CV's own sections
    /// (<c>ResumeContent.Sections</c>). The trace says under which heading, and whether that is the
    /// document's own heading for the block's side and every text the document carries for the block
    /// stands in one entry.</summary>
    DemotedToFreeSection,

    /// <summary>In another structured section of the promoted CV: summary, skills, languages or
    /// contact.</summary>
    InAnotherSection,

    /// <summary>Only in the promoted CV's preamble, which the linearizer never emits.</summary>
    InPreamble,

    /// <summary>Nowhere in the promoted CV.</summary>
    NotInPromotedCv,
}

/// <summary>One authored block's fate. <see cref="Section"/> names where a non-structured block was
/// found: the free section's heading verbatim, or the linear section kind. The two booleans are set
/// for <see cref="BlockFate.DemotedToFreeSection"/> only.</summary>
public sealed record BlockFateTrace(
    AuthoredEntryBlock Block,
    BlockFate Fate,
    string? Section,
    bool? UnderDocumentHeading,
    bool? EveryCarriedTextInOneEntry);

/// <summary>
/// The §2b axis (#2357): for every entry block the MODEL authors, where the promoted CV holds it.
///
/// <para><b>It reads three things and nothing else:</b> the model, the extracted text and the promoted
/// <see cref="Resume"/>. It never reads the parse, a heading carrier or anything a router writes, so
/// it cannot grade a router by the router's own output (senior-cto-advisor, d3-next §5.1, 2026-08-02).
/// A minted heading reads as <c>UnderDocumentHeading = no</c>, a dropped or split line as
/// <c>EveryCarriedTextInOneEntry = no</c>, and a buildable block set aside leaves
/// <see cref="BlockFate.OwnField"/>.</para>
///
/// <para><b>Why it exists.</b> §2's verdict compares promoted counts with the employer-attributed
/// ground truth. A block that names no employer is outside that count, so a CV that holds it as free
/// text publishes <c>PromotedFaithful</c> with nothing disagreeing; and the marker trace reads a block
/// held in a free section exactly as one swallowed by a summary. This table is where the difference is
/// published.</para>
/// </summary>
internal static class BlockFateTracer
{
    internal static IReadOnlyList<BlockFateTrace> Trace(CvModel model, string rawText, Resume? promoted)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(rawText);

        var content = promoted?.MasterVersion.Content;
        var linear = content is null ? null : ResumeContentLinearizer.Linearize(content);

        return [.. model.AuthoredEntryBlocks.Select(block => TraceOne(model, block, rawText, content, linear))];
    }

    private static BlockFateTrace TraceOne(
        CvModel model, AuthoredEntryBlock block, string rawText, ResumeContent? content, LinearizedResume? linear)
    {
        if (!rawText.Contains(block.Key, StringComparison.Ordinal))
            return Plain(block, BlockFate.NotInExtractedText);

        if (content is null || linear is null)
            return Plain(block, BlockFate.NotAssessed);

        if (IsOwnField(model, block, content))
            return Plain(block, BlockFate.OwnField);

        var side = block.IsExperienceSide ? LinearSectionKind.Experience : LinearSectionKind.Education;
        if (InSpan(linear, side, block.Key))
            return new BlockFateTrace(block, BlockFate.InItsSectionNotAsItsField, side.ToString(), null, null);

        foreach (var section in content.Sections)
        {
            var entry = section.Entries.FirstOrDefault(e => EntryText(e).Contains(block.Key, StringComparison.Ordinal));
            if (entry is null)
                continue;

            var documentHeading = block.IsExperienceSide ? model.Headings.Experience : model.Headings.Education;
            var entryText = EntryText(entry);
            var carried = block.Texts.Where(text => rawText.Contains(text, StringComparison.Ordinal));

            return new BlockFateTrace(
                block,
                BlockFate.DemotedToFreeSection,
                section.Heading,
                UnderDocumentHeading: string.Equals(section.Heading, documentHeading, StringComparison.Ordinal),
                EveryCarriedTextInOneEntry: carried.All(text => entryText.Contains(text, StringComparison.Ordinal)));
        }

        var other = linear.Sections
            .Where(s => s.Kind != side && s.Kind != LinearSectionKind.Custom)
            .FirstOrDefault(s => linear.Text.AsSpan(s.Start, s.Length).Contains(block.Key, StringComparison.Ordinal));
        if (other is not null)
            return new BlockFateTrace(block, BlockFate.InAnotherSection, other.Kind.ToString(), null, null);

        if (content.Preamble is { } preamble && preamble.Contains(block.Key, StringComparison.Ordinal))
            return new BlockFateTrace(block, BlockFate.InPreamble, "Preamble", null, null);

        return Plain(block, BlockFate.NotInPromotedCv);
    }

    private static bool IsOwnField(CvModel model, AuthoredEntryBlock block, ResumeContent content) => block.Kind switch
    {
        AuthoredBlockKind.Employment =>
            content.Experiences.Any(e => string.Equals(e.Company, block.Key, StringComparison.Ordinal)),
        AuthoredBlockKind.Education =>
            content.Educations.Any(e => string.Equals(e.Institution, block.Key, StringComparison.Ordinal)),
        AuthoredBlockKind.UnattributedExperience or AuthoredBlockKind.UndatedRoleOnlyExperience =>
            content.Experiences.Any(e => string.Equals(e.Role, block.Key, StringComparison.Ordinal)),
        // #2358: a detail line is its own field only on the education the document wrote it under.
        AuthoredBlockKind.EducationDetail =>
            content.Educations.Any(e => e.Description?.Contains(block.Key, StringComparison.Ordinal) == true
                && model.Educations.Any(authored => authored.Detail == block.Key && authored.Marker == e.Institution)),
        AuthoredBlockKind.ProfileLink => content.PersonalInfo.Links.Contains(block.Key, StringComparer.Ordinal),
        _ => throw new ArgumentOutOfRangeException(nameof(block), block.Kind, "unknown block kind"),
    };

    private static bool InSpan(LinearizedResume linear, LinearSectionKind kind, string key) =>
        linear.Sections
            .Where(s => s.Kind == kind)
            .Any(s => linear.Text.AsSpan(s.Start, s.Length).Contains(key, StringComparison.Ordinal));

    // An entry's text as the document wrote it: its title, if any, above its lines.
    private static string EntryText(SectionEntry entry) => entry.Title is null
        ? string.Join('\n', entry.Lines)
        : entry.Title + "\n" + string.Join('\n', entry.Lines);

    private static BlockFateTrace Plain(AuthoredEntryBlock block, BlockFate fate) =>
        new(block, fate, null, null, null);
}
