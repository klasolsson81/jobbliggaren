namespace Jobbliggaren.Domain.Resumes.Parsing;

/// <summary>
/// One utbildning entry from a parsed CV. Best-effort structured fields (all optional)
/// plus the verbatim <see cref="RawText"/> for F4-9 span citation (ADR 0074
/// Invariant 2). CV-PII — persisted encrypted only.
/// </summary>
/// <param name="SectionHeading">
/// The heading of the section this entry was read under, VERBATIM — as the user wrote it, casing kept,
/// a trailing colon removed (#2357). Entries are read per heading occurrence (#2347), so this is that
/// occurrence's heading, never the first heading of the kind. Evidence of where the entry stands in the
/// document, not a decision about it: the automatic save keeps an entry the Domain cannot build word
/// for word under this heading, and never under a heading it writes itself (ADR 0071). Every entry the
/// segmenter writes carries one. Null only on an entry parsed before this field existed; such an entry
/// is never moved.
/// </param>
/// <param name="RoutedEntriesBefore">
/// Position evidence for <paramref name="SectionHeading"/>'s occurrence (#2357): how many entries the
/// segmenter had already set aside in that occurrence's own free section when it reached this entry —
/// its lead, and the lines attached to the entries above it (#2347). An entry moved into that section is
/// placed after them, so it keeps its place in the document. Computed by the one producer from the list
/// it is writing; read only together with a non-null <paramref name="SectionHeading"/>.
/// </param>
public sealed record ParsedEducation(
    string? Institution,
    string? Degree,
    string? Period,
    string RawText,
    string? SectionHeading = null,
    int RoutedEntriesBefore = 0);
