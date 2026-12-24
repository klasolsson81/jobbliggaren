using Mono.Cecil;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #2538: a PDF from a user is opened in the reader process only, because no other place can bound what it
/// costs. Everyone else asks <c>ICvFileReader</c>.
/// </summary>
public class PdfIsReadInItsOwnProcessTests
{
    private const string Parsing = "Jobbliggaren.Infrastructure.Resumes.Parsing.";

    [Fact]
    public void Only_the_extractor_and_the_layout_analyser_open_a_PDF() =>
        Users(method => method.DeclaringType.FullName == "UglyToad.PdfPig.PdfDocument" && method.Name == "Open")
            .ShouldBe([Parsing + "PdfPigCvLayoutAnalyzer", Parsing + "PdfPigOpenXmlCvTextExtractor"], ignoreOrder: true);

    [Theory]
    [InlineData("PdfPigOpenXmlCvTextExtractor", "Extract")]
    [InlineData("PdfPigCvLayoutAnalyzer", "Analyze")]
    public void Only_the_reader_and_its_process_call_them(string type, string method) =>
        // CvFileReader calls them for a DOCX and starts PdfReaderProcess for a PDF; CvFileReaderTests holds that.
        Users(called => called.DeclaringType.FullName == Parsing + type && called.Name == method)
            .Except([Parsing + type], StringComparer.Ordinal)
            .ShouldBe([Parsing + "CvFileReader", Parsing + "PdfReaderProcess"], ignoreOrder: true);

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
