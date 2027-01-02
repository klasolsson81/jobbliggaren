using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// Reads an invented Word file as it is and once more in the Strict form, and holds that both readings are the same
/// (#2465). Most tests of the Word reader go through here, so the files they build say so for the form too.
/// <para>The Strict form is written as Word 16 writes it, by files it saved in both forms: a shape, a group and a
/// drawing canvas stand in the namespace of the drawing, the text of a text box in one of Word's own, and none of them in
/// two ways. A shape in VML keeps its names: Word writes it in a second way too, which this leaves out.</para>
/// </summary>
internal static partial class DocxBothForms
{
    private const string Ordinary = "http://schemas.openxmlformats.org/";
    private const string OrdinaryShapes = "http://schemas.microsoft.com/office/word/2010/";
    private const string Strict = "http://purl.oclc.org/ooxml/";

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

    private static readonly string[] Shapes = ["wordprocessingShape", "wordprocessingGroup", "wordprocessingCanvas"];

    internal static CvExtractionResult Extract(byte[] file)
    {
        var ordinary = PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Docx, CancellationToken.None);
        ShouldReadTheSame(PdfPigOpenXmlCvTextExtractor.Extract(InStrictForm(file), CvFileKind.Docx, CancellationToken.None), ordinary);
        return ordinary;
    }

    internal static void ShouldReadTheSame(CvExtractionResult strict, CvExtractionResult ordinary)
    {
        strict.Status.ShouldBe(ordinary.Status);
        strict.RawText.ShouldBe(ordinary.RawText);
        strict.ScanText.ShouldBe(ordinary.ScanText);
        strict.AuxiliaryText.ShouldBe(ordinary.AuxiliaryText);
        strict.RereadLength.ShouldBe(ordinary.RereadLength);
        strict.Unread.ShouldBeEquivalentTo(ordinary.Unread);
        ListItems(strict).ShouldBe(ListItems(ordinary));
    }

    internal static string[] ListItems(CvExtractionResult read) =>
        [.. read.RawText.Split('\n').Where((_, line) => read.Provenance[line].IsListItem)];

    // As Latin-1 every byte is one character and back, so a part that is no text stays as it was.
    private static byte[] InStrictForm(byte[] file)
    {
        using var source = new ZipArchive(new MemoryStream(file));
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var part in source.Entries)
            {
                using var reader = new StreamReader(part.Open(), Encoding.Latin1, detectEncodingFromByteOrderMarks: false);
                var content = reader.ReadToEnd();
                while (InTwoWays().Replace(content, InTheFirstWay) is var one && one.Length < content.Length)
                    content = one;
                foreach (var (ordinary, strict) in Names)
                    content = content.Replace(Ordinary + ordinary, Strict + strict, StringComparison.Ordinal);
                foreach (var shape in Shapes)
                    content = content.Replace(OrdinaryShapes + shape, Strict + "drawingml/wordprocessingDrawing", StringComparison.Ordinal);
                content = content
                    .Replace("<wps:txbx><w:txbxContent>", "<wps:txbx><wne:txbxContent xmlns:wne=\"http://schemas.microsoft.com/office/word/2006/wordml\">", StringComparison.Ordinal)
                    .Replace("</w:txbxContent></wps:txbx>", "</wne:txbxContent></wps:txbx>", StringComparison.Ordinal);

                using var written = archive.CreateEntry(part.FullName).Open();
                written.Write(Encoding.Latin1.GetBytes(content));
            }
        }

        return stream.ToArray();
    }

    // A block whose two ways hold different texts stays as it is.
    private static string InTheFirstWay(Match shape) =>
        !shape.Groups[2].Success || Tag().Replace(shape.Groups[1].Value, "") == Tag().Replace(shape.Groups[2].Value, "")
            ? shape.Groups[1].Value
            : shape.Value;

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();

    // A shape in DrawingML and once more in VML, with no other such pair inside.
    [GeneratedRegex(
        """<mc:AlternateContent><mc:Choice Requires=["']wp[sgc]["']>(?=(?:(?!</mc:Choice>).)*<wp[sgc]:)((?:(?!<mc:AlternateContent>).)*?)</mc:Choice>(?:<mc:Fallback>((?:(?!<mc:AlternateContent>).)*?)</mc:Fallback>)?</mc:AlternateContent>""",
        RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex InTwoWays();
}
