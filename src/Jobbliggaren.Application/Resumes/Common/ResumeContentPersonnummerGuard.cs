using System.Text;
using Jobbliggaren.Application.Resumes.Queries;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Application.Resumes.Common;

/// <summary>
/// Shared personnummer guard for every write surface that accepts a user-submitted
/// <see cref="ResumeContentDto"/> (ADR 0074 Invariant 1 — "no MVP exception path";
/// CLAUDE.md §5, the highest-priority PII rule). Runs the SAME
/// <c>CollectFreeText → Normalize → Scan</c> chain the import/promote guard runs, over the
/// RAW submitted free text (so zero-width / NBSP / OCR-gap / Unicode-dash forms are all
/// covered by the Domain guard, #497/#498), and blocks with a Resume-scoped validation
/// failure when a personnummer/samordningsnummer is present. The outcome carries only
/// count/kinds, never the raw value. Deterministic, no AI (ADR 0071).
///
/// <para><b>Why the Application boundary, not the aggregate (CTO Q3 = Approach H):</b> this is a
/// cross-cutting input-sanitisation / at-rest policy over the RAW DTO free text — the same class
/// as anti-injection sanitisation — not a structural aggregate invariant (CLAUDE.md §2.2). The
/// <c>Resume</c> aggregate's <c>ValidateContent</c> owns structure; the guard operates on the
/// transport <see cref="ResumeContentDto"/> (the raw text the scanner needs), before
/// <c>ResumeContentMapper.ToDomain</c>. An architecture test
/// (<c>ResumeContentPersonnummerGuardTests</c>, #499/#650) requires EVERY command handler that
/// is a resume-content write surface to call this guard, keyed on the UNION of two probes:
/// its command carries a <see cref="ResumeContentDto"/> anywhere in the public property graph,
/// OR the handler (transitively, within the Application module) calls a <c>Resume</c>/
/// <c>ResumeVersion</c> member taking a Domain <c>ResumeContent</c> — the sink-keyed tripwire.
/// The sink key is what makes the backstop fail-closed for a future TargetId-based apply
/// command (ids + frame inputs only, no DTO on the command) that composes content server-side:
/// the aggregate sink call, not the command shape, is the invariant point. Backstopped by
/// per-handler unit tests; non-Mediator write paths, sink calls delegated to a Domain
/// collaborator (the walk is Application-bounded, issue #669), and non-devirtualized
/// interface dispatch remain outside the tripwire's subject set (known residuals, documented
/// in the test).</para>
/// </summary>
internal static class ResumeContentPersonnummerGuard
{
    /// <summary>
    /// Succeeds when <paramref name="content"/> carries no personnummer in any free-text field;
    /// otherwise fails with <c>Resume.PersonnummerMustBeRemoved</c>. The code is Resume-scoped
    /// (distinct from the parse-gate's <c>ParsedResume.PersonnummerMustBeRemoved</c>) so telemetry
    /// can tell the write-content guard from the parse gate; the user message is identical.
    /// </summary>
    public static Result Check(ResumeContentDto content) =>
        Scan(content).Found
            ? Result.Failure(DomainError.Validation(
                "Resume.PersonnummerMustBeRemoved",
                "Ta bort personnummer ur CV:t innan det kan användas."))
            : Result.Success();

    /// <summary>
    /// The outcome <see cref="Check"/> decides on: today's scan over every free-text field of
    /// <paramref name="content"/>, as count and kinds only. <paramref name="foundInFileName"/> is
    /// carried through unchanged, because a file name is not part of the content.
    /// </summary>
    public static PersonnummerScanOutcome Scan(ResumeContentDto content, bool foundInFileName = false)
    {
        var scanCopy = PersonnummerTextNormalizer.Normalize(CollectFreeText(content), PersonnummerGapProfile.ExtractedDocumentText);
        return PersonnummerScanOutcome.FromMatches(PersonnummerScanner.Scan(scanCopy), foundInFileName);
    }

    /// <summary>
    /// Concatenates every user free-text field of the submitted content so the personnummer scan
    /// sees the whole surface (DQ6 — name/contact, profile links (#2356), summary, experience company/role/description/
    /// period, education institution/degree/period/description, skill names, the imported preamble (#1060),
    /// and the Fas 4b superset free text: spoken-language
    /// names, skill-group names + members, and dynamic-section headings/entry titles/lines —
    /// ADR 0095 D-E, mandatory: a personnummer typed into any of these must be flagged). Order is
    /// irrelevant — the scanner only flags. The superset collections (top-level AND nested) are
    /// optional on the transport (a pre-superset or partial client omits them → null); each is
    /// null-guarded.
    /// </summary>
    private static string CollectFreeText(ResumeContentDto content)
    {
        var sb = new StringBuilder();

        var pi = content.PersonalInfo;
        if (pi is not null)
        {
            sb.AppendLine(pi.FullName);
            sb.AppendLine(pi.Email);
            sb.AppendLine(pi.Phone);
            sb.AppendLine(pi.Location);

            // #2356: a link is scanned in every form a reader of the address can read it, so a
            // personnummer behind %2D or a plus sign is found too.
            foreach (var link in pi.Links ?? [])
            {
                foreach (var reading in ApplicationUrl.Readings(link ?? string.Empty))
                    sb.AppendLine(reading);
            }
        }

        sb.AppendLine(content.Summary);

        // #1060 — MANDATORY (CLAUDE.md §5, highest priority). The preamble is the most
        // personnummer-dense region of a CV (ContentRules.cs, A8's own note): it is the
        // un-headed top-of-document block where a Swedish CV puts its contact details, and
        // nothing upstream subtracts a personnummer from it (PreambleResidue subtracts only
        // what a recogniser claimed, and no recogniser knows that shape). This enumeration is
        // hand-written and FAIL-OPEN — a field it does not list is silently unscanned, and the
        // architecture tripwire keys on handlers CALLING the guard, never on fields being
        // COLLECTED — so the line has to be here for the field to be covered at all.
        sb.AppendLine(content.Preamble);

        foreach (var e in content.Experiences)
        {
            sb.AppendLine(e.Company);
            sb.AppendLine(e.Role);
            sb.AppendLine(e.Description);
            sb.AppendLine(e.RawPeriod);
        }

        foreach (var ed in content.Educations)
        {
            sb.AppendLine(ed.Institution);
            sb.AppendLine(ed.Degree);
            sb.AppendLine(ed.RawPeriod);
            sb.AppendLine(ed.Description);
        }

        foreach (var s in content.Skills)
            sb.AppendLine(s.Name);

        // Fas 4b AppCopy superset free text (ADR 0095 D-E). Nested collections are
        // null-guarded like the top-level ones (STJ passes null for an omitted member —
        // the guard must scan a partial payload, never NRE on it).
        foreach (var lang in content.Languages ?? [])
            sb.AppendLine(lang.Name);

        foreach (var group in content.SkillGroups ?? [])
        {
            sb.AppendLine(group.Name);
            // Members are name references that ValidateContent later constrains to the
            // (already scanned) Skill.Names — but the highest-priority guard stays
            // self-contained (security-auditor 2026-07-05): scan them directly rather
            // than rely on a collaborator invariant a future PR could relax silently.
            foreach (var member in group.Members ?? [])
                sb.AppendLine(member);
        }

        foreach (var section in content.Sections ?? [])
        {
            sb.AppendLine(section.Heading);
            foreach (var entry in section.Entries ?? [])
            {
                sb.AppendLine(entry.Title);
                foreach (var line in entry.Lines ?? [])
                    sb.AppendLine(line);
            }
        }

        return sb.ToString();
    }
}
