namespace Jobbliggaren.Application.Resumes.Abstractions;

/// <summary>
/// What the file says about one line of <see cref="CvExtractionResult.RawText"/> beside its text: a PDF's
/// glyph geometry (#2353), and whether Word holds the line as a list item (#2465). Held in memory at import and
/// never persisted. A line without geometry, such as any DOCX line or a line on a PDF page the extractor could
/// not align, is not <see cref="Measured"/>.
/// </summary>
/// <param name="FirstSegmentLength">The trimmed length of the line's first physical segment when the
/// extractor joined a layout wrap into the line; null when the line is one physical line.</param>
/// <param name="Left">Where the line starts on its page, in PDF points; null when unmeasured.</param>
/// <param name="SpaceWidth">The line's own smallest gap between words, in PDF points; null when
/// unmeasured or when the line holds one word.</param>
/// <param name="IsListItem">A DOCX line in a paragraph that names a list. Word draws the bullet or the number itself, so
/// the mark is not in the text. A list whose mark is set to nothing counts too, because the mark is not read. Always
/// false for a PDF, whose text holds the mark.</param>
public readonly record struct CvLineProvenance(
    int? FirstSegmentLength, double? Left, double? SpaceWidth, bool IsListItem = false)
{
    public static CvLineProvenance Unmeasured => default;

    /// <summary>The extractor joined at least one layout wrap into this line.</summary>
    public bool Joined => FirstSegmentLength is not null;

    /// <summary>The extractor measured where this line starts.</summary>
    public bool Measured => Left is not null;
}
