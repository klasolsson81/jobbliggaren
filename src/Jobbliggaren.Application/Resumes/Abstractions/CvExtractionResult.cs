using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Abstractions;

/// <summary>
/// The extraction-level status of a CV text extraction (F4-8). Distinguishes "we got
/// text" from the two manual-fallback triggers a deterministic extractor can detect
/// without segmentation (OQ5). It describes <see cref="CvExtractionResult.RawText"/> only.
/// </summary>
public enum CvExtractionStatus
{
    /// <summary>Usable text was extracted.</summary>
    Extracted,

    /// <summary>The document had pages/parts but no text layer, or none but a stamp or a page number — almost certainly a
    /// scanned image. Maps to <c>ParseFallbackReason.ScannedImageNoText</c>.</summary>
    NoTextLayer,

    /// <summary>No main text was extracted: it is empty, or the file could not be read. Maps to
    /// <c>ParseFallbackReason.ExtractionFailed</c>.</summary>
    Empty,

    /// <summary>The file holds more text (#2465) than the reader allows, so none of it is returned (#2538).
    /// The import refuses the file.</summary>
    TooDemanding,

    /// <summary>The reader reached its deadline (#2584). It says little about the file: the same one may be read
    /// at the next try. The import refuses it.</summary>
    TimedOut,

    /// <summary>The reader ended while it read, before the deadline and without an answer: most often its heap
    /// limit. The import refuses the file.</summary>
    ReaderStopped,

    /// <summary>A PDF with more pages than the reader allows, so none of it is returned (#2538). The import refuses
    /// the file.</summary>
    TooManyPages,
}

/// <summary>
/// The result of extracting raw text from a CV file (F4-8). Application-layer
/// <c>record class</c> (CLAUDE.md §3.3) — no PdfPig/OpenXml/EF type crosses the port
/// (parity <c>OccupationDerivationResult</c>). <see cref="RawText"/> is the normalized main
/// text; segmentation and persistence read it. <see cref="AuxiliaryText"/> is the text of
/// a DOCX's headers, footers, footnotes, endnotes and comments, read the same way.
/// It also holds, once for each line, what any of its stories shows outside its runs (#2465): the
/// text of SmartArt, charts, equations and old WordArt, alternative text, and the choices of an old drop-down field.
/// <see cref="RevisionText"/> holds, for each group of a DOCX story (the stretch between two line
/// ends every reading shares), the lines that further readings give and <see cref="RawText"/> or
/// <see cref="AuxiliaryText"/> does not hold. Where a tracked change stands: the run text as written,
/// deleted text left out and every paragraph end and break a line end; the text with every change accepted;
/// and the text with every insertion rejected and every deletion kept, the last two with and without the lines
/// of a text box that the change takes away. Where the page shows less than
/// the file holds, or ends a line the markup does not (#2465): the same text with every branch of an
/// <c>mc:AlternateContent</c>, without its non-breaking hyphens, and with run content outside a
/// paragraph running on into the next one.
/// For a PDF it holds the lines that reading every page in the content stream's order gives and
/// <see cref="RawText"/>, where a page is read top to bottom, does not hold (#2365), and after them the runs of digits in
/// the text that the pages' own content or a tag of the document gives for what the page shows (#2556).
/// For a PDF <see cref="AuxiliaryText"/> is empty, but for a scan with a stamp or a page number as text, which it
/// holds (#2556). <see cref="RevisionText"/> is empty for a DOCX
/// whose readings hold the same lines and for a PDF whose readings do and that gives no such text. The personnummer scan reads
/// all of it through <see cref="ScanText"/>, so the scanned surface is larger than
/// <see cref="RawText"/> (#1810, #1803). It is CV-PII and must never be logged
/// (ADR 0074 Invariant 3).
/// </summary>
public sealed record CvExtractionResult(
    string RawText,
    CvExtractionStatus Status,
    string AuxiliaryText,
    string RevisionText)
{
    /// <summary>Per-line geometry of <see cref="RawText"/> for a PDF the extractor could measure, and the list
    /// items of a DOCX that has any; <see cref="CvTextProvenance.None"/> otherwise. The segmenter reads it in the reader
    /// process, and the host always gets <see cref="CvTextProvenance.None"/>. It is never persisted.</summary>
    public CvTextProvenance Provenance { get; init; } = CvTextProvenance.None;

    /// <summary>The parts of the file the reader knows it did not read, neither as text nor for the personnummer
    /// scan (#2556). The text it did read is here in full.</summary>
    public UnreadParts Unread { get; init; } = UnreadParts.None;

    /// <summary>How much of a DOCX's <see cref="RevisionText"/>, from its start, is the main text read again (#2556).
    /// After it stands what a tracked change took away, and the further readings of the headers, notes and comments. A
    /// PDF's is its pages read again, all of it, and has no number here.</summary>
    public int RereadLength { get; init; }

    /// <summary>The runs of digits, long enough to be a personnummer, that the file holds beside its text, each on
    /// a line of its own (#2556): in a PDF its fields, notes, bookmarks, properties, attached text files, the text for
    /// a screen reader, and its earlier versions as far as they are read; in a DOCX its properties, the data in its other
    /// parts and what its markup does not show. Read by the personnummer scan alone.</summary>
    public string NumbersBesideText { get; init; } = string.Empty;

    /// <summary>What the personnummer scan reads: <see cref="RawText"/>, then
    /// <see cref="AuxiliaryText"/>, then <see cref="RevisionText"/>, then <see cref="NumbersBesideText"/>, each that is
    /// not empty on a line of its own, so no candidate spans a seam.</summary>
    public string ScanText =>
        RawText
        + (AuxiliaryText.Length == 0 ? string.Empty : "\n" + AuxiliaryText)
        + (RevisionText.Length == 0 ? string.Empty : "\n" + RevisionText)
        + (NumbersBesideText.Length == 0 ? string.Empty : "\n" + NumbersBesideText);

    /// <summary>Where in <see cref="ScanText"/> the further readings of the same lines start, and after them the
    /// numbers beside the text; its length when there are neither.</summary>
    public int FurtherReadingsStart => RawText.Length + (AuxiliaryText.Length == 0 ? 0 : 1 + AuxiliaryText.Length);

    /// <summary>Where in <see cref="ScanText"/> a DOCX's main text read again ends; where the further readings start
    /// when there is none.</summary>
    public int RereadEnd => FurtherReadingsStart + (RereadLength == 0 ? 0 : 1 + RereadLength);

    /// <summary>Where in <see cref="ScanText"/> the numbers beside the text start; its length when there are
    /// none.</summary>
    public int NumbersBesideTextStart => ScanText.Length - NumbersBesideText.Length;
}
