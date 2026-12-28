using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// A CV saved as "Strict Open XML Document" reads as the same CV saved the ordinary way (#2465). The other tests of the
/// Word reader hold it for the files they build, through <see cref="DocxBothForms"/>. Every text is invented.
/// </summary>
public class DocxStrictFormTests
{
    // Saved by Word 16 from one document: a header, a footnote, a text box and two list items.
    [Fact]
    public void Extract_AFileWordSavedAsStrict_ReadsAsTheOrdinaryOne()
    {
        var strict = Read("strict");

        DocxBothForms.ShouldReadTheSame(strict, Read("ordinary"));
        strict.RawText.ShouldContain("Testledare, Exempel AB\n2020 - 2023");
        strict.AuxiliaryText.ShouldContain("Provtext i sidhuvudet");
        strict.AuxiliaryText.ShouldContain("Provtext i fotnoten");
        DocxBothForms.ListItems(strict).ShouldBe(["Testade betalfloden", "Byggde testmiljo"]);
    }

    // Saved by Word 16 from one document: floating text boxes after text, in the body and in a header, one tracked in and one
    // tracked out, one in VML, and a photo and text boxes in a group and in a drawing canvas that cover a third of the page.
    [Fact]
    public void Extract_ShapesWordSavedAsStrict_ReadAsTheOrdinaryOnes()
    {
        var strict = Read("shapes-strict");

        strict.RawText.Split('\n', StringSplitOptions.RemoveEmptyEntries).ShouldBe(
        [
            "Testa Testsson", "Provtext i textrutan", "Telefon 0701", "2345 Provgatan", "Tva stycken", "Forsta i rutan",
            "Andra i rutan", " och slut", "Insatt", "Insatt ruta", "Bort taget", "Grupp", "Text i gruppen",
            "Text i inre gruppen", "Rityta", "Text i ritytan", "Fore ordkonst", "Gammal ruta", "Sist",
        ]);
        strict.AuxiliaryText.ShouldContain("Sidhuvud 0702\n3456 Provvagen");
        strict.Unread.Any.ShouldBeFalse();
        DocxBothForms.ShouldReadTheSame(strict, Read("shapes-ordinary"));
    }

    // A Strict file gives the page's size with its unit. The picture is over the share of an A4 page, and not of an A3.
    // A side that cannot be read is that side of an A4, and the other keeps what it says.
    [Theory]
    [InlineData("595.30pt", "841.90pt", true)]
    [InlineData("841.90pt", "1190.55pt", false)]
    [InlineData("29.7cm", "42cm", false)]
    [InlineData("70pc", "99pi", false)]
    [InlineData("stor", "stor", true)]
    [InlineData("stor", "33676", false)]
    [InlineData("-5pt", "33676", false)]
    public void Extract_APageSizeWithAUnit_IsReadWithIt(string width, string height, bool isUnread)
    {
        var file = DocxStoryFixture.Build("<w:p><w:r><w:t>Anna Andersson</w:t></w:r></w:p>"
            + "<w:p><w:r><w:drawing><wp:inline><wp:extent cx=\"3600000\" cy=\"7200000\"/><a:blip/></wp:inline></w:drawing></w:r></w:p>"
            + $"<w:p><w:pPr><w:sectPr><w:pgSz w:w=\"{width}\" w:h=\"{height}\"/></w:sectPr></w:pPr></w:p>");

        DocxBothForms.Extract(file).Unread.Any.ShouldBe(isUnread);
    }

    private static CvExtractionResult Read(string name)
    {
        using var stream = typeof(DocxStrictFormTests).Assembly.GetManifestResourceStream("Word16." + name + ".docx").ShouldNotBeNull();
        using var file = new MemoryStream();
        stream.CopyTo(file);
        return PdfPigOpenXmlCvTextExtractor.Extract(file.ToArray(), CvFileKind.Docx, CancellationToken.None);
    }
}
