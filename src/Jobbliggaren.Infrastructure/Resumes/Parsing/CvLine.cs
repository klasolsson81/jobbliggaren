using Jobbliggaren.Application.Resumes.Abstractions;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// One line of a section body as the segmenter reads it: its text and what the extractor measured
/// about it (#2353). Carried from <c>RawText</c>'s line index through the section and entry splits, so
/// the entry-boundary reader sees the same line the extractor measured. <paramref name="InLabelScope"/>
/// marks a line the heading detector read as a label, or as a line between a label and the entry below
/// it (#2345); no typed reading takes such a line as evidence of an entry. <paramref name="Row"/> is the
/// line's place in the section, set only while a section is read twice (#2574).
/// </summary>
internal readonly record struct CvLine(
    string Text, CvLineProvenance Provenance, bool InLabelScope = false, int Row = -1);
