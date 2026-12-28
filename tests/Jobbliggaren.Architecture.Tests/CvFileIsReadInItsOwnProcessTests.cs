using Mono.Cecil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2538: a CV file from a user, PDF or DOCX, is opened in the reader process only, because no other place can bound what it
/// costs. Everyone else asks <c>ICvFileReader</c>.
/// </summary>
public class CvFileIsReadInItsOwnProcessTests
{
    private const string Parsing = "Jobbliggaren.Infrastructure.Resumes.Parsing.";

    [Fact]
    public void Only_the_extractor_its_versions_and_the_layout_analyser_open_a_PDF() =>
        Users(method => method.DeclaringType.FullName == "UglyToad.PdfPig.PdfDocument" && method.Name == "Open")
            .ShouldBe(
                [Parsing + "PdfPigCvLayoutAnalyzer", Parsing + "PdfPigOpenXmlCvTextExtractor", Parsing + "PdfEarlierVersions"],
                ignoreOrder: true);

    [Fact]
    public void Only_the_extractor_reads_the_versions_of_a_PDF() =>
        Users(called => called.DeclaringType.FullName == Parsing + "PdfEarlierVersions" && called.Name != "NoteOutOfMemory")
            .Except([Parsing + "PdfEarlierVersions"], StringComparer.Ordinal)
            .ShouldBe([Parsing + "PdfPigOpenXmlCvTextExtractor"]);

    [Fact]
    public void Only_the_reader_process_asks_where_memory_ran_out() =>
        Users(called => called.DeclaringType.FullName == Parsing + "PdfEarlierVersions" && called.Name == "NoteOutOfMemory")
            .ShouldBe([Parsing + "PdfReaderProcess"]);

    [Fact]
    public void The_Word_SDK_never_opens_a_file() =>
        // It leaves a clear-text copy of the CV in the temp directory when the process that opened it is ended.
        Users(method => method.DeclaringType.FullName is
                "DocumentFormat.OpenXml.Packaging.WordprocessingDocument" or "System.IO.Packaging.Package"
                && method.Name == "Open")
            .ShouldBeEmpty();

    [Theory]
    [InlineData("PdfPigOpenXmlCvTextExtractor", "Extract")]
    [InlineData("PdfPigCvLayoutAnalyzer", "Analyze")]
    public void Only_the_reader_process_calls_them(string type, string method) =>
        Users(called => called.DeclaringType.FullName == Parsing + type && called.Name == method)
            .Except([Parsing + type], StringComparer.Ordinal)
            .ShouldBe([Parsing + "PdfReaderProcess"]);

    // #2556: what a text costs to segment has the same bounds as what the file costs to read.
    [Fact]
    public void Only_the_reader_process_segments_a_text() =>
        Users(called => called.Name == "Segment" && called.DeclaringType.FullName is
                "Jobbliggaren.Application.Resumes.Abstractions.IResumeSegmenter" or Parsing + "HeadingDrivenResumeSegmenter")
            .Except([Parsing + "HeadingDrivenResumeSegmenter"], StringComparer.Ordinal)
            .ShouldBe([Parsing + "PdfReaderProcess"]);

    // #2556: the sections come beside the text, so whoever reads them has to scan first, and one place does.
    [Fact]
    public void Only_the_import_chain_asks_the_reader_and_reads_its_sections()
    {
        const string Abstractions = "Jobbliggaren.Application.Resumes.Abstractions.";
        const string Chain = "Jobbliggaren.Application.Resumes.Import.CvImportAnalysis";

        Users(called => called.DeclaringType.FullName == Abstractions + "ICvFileReader" && called.Name == "ReadAsync")
            .ShouldBe([Chain]);
        Users(called => called.DeclaringType.FullName == Abstractions + "CvFileReading" && called.Name == "get_Segmentation")
            .ShouldBe([Chain, Parsing + "PdfReaderAnswer"], ignoreOrder: true);

        // Nor does anyone reach them past the port.
        Users(called => called.DeclaringType.FullName == Parsing + "CvFileReader" && called.Name == "ReadAsync")
            .Except([Parsing + "CvFileReader"], StringComparer.Ordinal).ShouldBeEmpty();
        Users(called => called.DeclaringType.FullName == Parsing + "PdfReaderAnswer" && called.Name == "TryRead")
            .ShouldBe([Parsing + "CvFileReader"]);
        Users(called => called.DeclaringType.FullName == Parsing + "PdfReaderProcess" && called.Name == "Read")
            .ShouldBe([Parsing + "PdfReaderProcess"]);
    }

    private static List<string> Users(Func<MethodReference, bool> wanted)
    {
        var users = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assembly in ProductionAssemblies.All)
        {
            using var definition = assembly.ReadDefinition();
            foreach (var type in definition.MainModule.GetTypes())
            {
                if (type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                    .Any(i => i.Operand is MethodReference called && wanted(called)))
                    users.Add(Outermost(type).FullName);
            }
        }

        return [.. users];
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is { } outer)
            type = outer;
        return type;
    }
}
