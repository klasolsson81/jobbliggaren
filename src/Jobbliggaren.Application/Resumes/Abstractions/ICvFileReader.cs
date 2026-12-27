using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Abstractions;

/// <summary>
/// Reads a CV file: its text, for a PDF its page geometry, and the text's sections (F4-8, ADR 0093 §D4, no AI/LLM).
/// The PdfPig and OpenXml SDKs live behind this port and nowhere else.
///
/// <para>It never throws on a malformed, encrypted or scanned file: the extraction status says what
/// came of it, and the caller routes to manual entry (OQ5). A file that costs more to read and segment than the
/// reader allows is <see cref="CvExtractionStatus.TooManyPages"/>, <see cref="CvExtractionStatus.TooDemanding"/>,
/// <see cref="CvExtractionStatus.TimedOut"/> or <see cref="CvExtractionStatus.ReaderStopped"/> and carries no text, so a part of a CV is never taken for
/// the whole (#2538). The same bytes give the same reading, unless the time ran out. A cancellation
/// surfaces as <see cref="OperationCanceledException"/> (#272).</para>
/// </summary>
public interface ICvFileReader
{
    ValueTask<CvFileReading> ReadAsync(
        ReadOnlyMemory<byte> file, CvFileKind kind, CancellationToken cancellationToken);
}

/// <summary>
/// What <see cref="ICvFileReader"/> read. It carries CV text, so it is a class and not a record: a
/// record's generated <c>ToString</c> would print every member.
/// </summary>
public sealed class CvFileReading
{
    public CvFileReading(CvExtractionResult extraction, CvLayoutMetrics layout, ResumeSegmentationResult? segmentation)
    {
        if (HoldsText(extraction) != (segmentation is not null))
            throw new ArgumentException("A reading is segmented when it holds text, and only then.", nameof(segmentation));

        Extraction = extraction;
        Layout = layout;
        Segmentation = segmentation;
    }

    public CvExtractionResult Extraction { get; }

    public CvLayoutMetrics Layout { get; }

    /// <summary>The sections of the text. Null when the file gave none.</summary>
    public ResumeSegmentationResult? Segmentation { get; }

    public static bool HoldsText(CvExtractionResult extraction) =>
        extraction.Status == CvExtractionStatus.Extracted && !string.IsNullOrWhiteSpace(extraction.RawText);

    public override string ToString() => nameof(CvFileReading);
}
