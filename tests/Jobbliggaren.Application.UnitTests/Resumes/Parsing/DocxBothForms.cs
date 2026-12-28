using System.IO.Compression;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// Reads an invented Word file as it is and once more in the Strict form, and holds that both readings are the same
/// (#2465). The tests of the Word reader go through here, so each file they build says so for the form too.
/// </summary>
internal static class DocxBothForms
{
    private const string Ordinary = "http://schemas.openxmlformats.org/";

    // The names of the ordinary form, and those of the Strict one (ISO/IEC 29500-1).
    private static readonly (string Ordinary, string Strict)[] Names =
    [
        ("wordprocessingml/2006/main", "wordprocessingml/main"),
        ("drawingml/2006/wordprocessingDrawing", "drawingml/wordprocessingDrawing"),
        ("drawingml/2006/main", "drawingml/main"),
        ("drawingml/2006/picture", "drawingml/picture"),
        ("drawingml/2006/lockedCanvas", "drawingml/lockedCanvas"),
        ("drawingml/2006/chartDrawing", "drawingml/chartDrawing"),
        ("drawingml/2006/chart", "drawingml/chart"),
        ("drawingml/2006/diagram", "drawingml/diagram"),
        ("spreadsheetml/2006/main", "spreadsheetml/main"),
        ("officeDocument/2006/math", "officeDocument/math"),
        ("officeDocument/2006/extended-properties", "officeDocument/extendedProperties"),
        ("officeDocument/2006/relationships", "officeDocument/relationships"),
    ];

    internal static CvExtractionResult Extract(byte[] file)
    {
        var ordinary = PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Docx, CancellationToken.None);
        ShouldReadTheSame(PdfPigOpenXmlCvTextExtractor.Extract(Strict(file), CvFileKind.Docx, CancellationToken.None), ordinary);
        return ordinary;
    }

    internal static void ShouldReadTheSame(CvExtractionResult strict, CvExtractionResult ordinary)
    {
        strict.Status.ShouldBe(ordinary.Status);
        strict.RawText.ShouldBe(ordinary.RawText);
        strict.ScanText.ShouldBe(ordinary.ScanText);
        strict.RereadLength.ShouldBe(ordinary.RereadLength);
        strict.Unread.ShouldBeEquivalentTo(ordinary.Unread);
        ListItems(strict).ShouldBe(ListItems(ordinary));
    }

    internal static string[] ListItems(CvExtractionResult read) =>
        [.. read.RawText.Split('\n').Where((_, line) => read.Provenance[line].IsListItem)];

    // As Latin-1 every byte is one character and back, so a part that is no text stays as it was.
    private static byte[] Strict(byte[] file)
    {
        using var source = new ZipArchive(new MemoryStream(file));
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var part in source.Entries)
            {
                using var reader = new StreamReader(part.Open(), Encoding.Latin1, detectEncodingFromByteOrderMarks: false);
                var content = reader.ReadToEnd();
                foreach (var (ordinary, strict) in Names)
                    content = content.Replace(Ordinary + ordinary, "http://purl.oclc.org/ooxml/" + strict, StringComparison.Ordinal);

                using var written = archive.CreateEntry(part.FullName).Open();
                written.Write(Encoding.Latin1.GetBytes(content));
            }
        }

        return stream.ToArray();
    }
}
