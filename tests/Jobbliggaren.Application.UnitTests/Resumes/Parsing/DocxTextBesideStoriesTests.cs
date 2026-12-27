using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml.CustomProperties;
using DocumentFormat.OpenXml.ExtendedProperties;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.VariantTypes;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: the text a Word file holds in the parts that are not read as the CV is scanned for a personnummer, or the
/// file is reported as not read in full.
/// </summary>
public class DocxTextBesideStoriesTests
{
    // Ten digits, as many as a personnummer has. It is not one.
    private const string Number = "7000000001";

    private const string CvText = "Anna Andersson";

    private const string W = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";

    private static byte[] Cv(string text = CvText) => DocxStoryFixture.Build("<w:p><w:r><w:t>" + text + "</w:t></w:r></w:p>");

    private static CvExtractionResult Read(byte[] file)
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Docx, CancellationToken.None);
        read.Status.ShouldBe(CvExtractionStatus.Extracted);
        return read;
    }

    // In the paragraph with the name.
    private static byte[] Body(string run) =>
        DocxStoryFixture.Build("<w:p><w:r><w:t>" + CvText + "</w:t></w:r><w:r>" + run + "</w:r></w:p>");

    private static byte[] With(byte[] file, params (string Name, byte[] Content)[] parts)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var (name, content) in parts)
            {
                using var part = archive.CreateEntry(name).Open();
                part.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static byte[] With(string name, string content) => With(Cv(), (name, Encoding.UTF8.GetBytes(content)));

    private static byte[] Properties(Action<WordprocessingDocument> set)
    {
        using var stream = new MemoryStream();
        stream.Write(Cv());
        using (var document = WordprocessingDocument.Open(stream, isEditable: true))
            set(document);

        return stream.ToArray();
    }

    // A workbook, as Word keeps one behind a chart.
    private static byte[] Workbook(string cell, params (string Name, byte[] Content)[] more)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var part = archive.CreateEntry("xl/sharedStrings.xml").Open();
            part.Write(Encoding.UTF8.GetBytes(
                "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><t>" + cell + "</t></si></sst>"));
        }

        return With(stream.ToArray(), more);
    }

    private static readonly Dictionary<string, Func<byte[]>> Readable = new(StringComparer.Ordinal)
    {
        ["title"] = () => Properties(document => document.PackageProperties.Title = "CV " + Number),
        ["subject"] = () => Properties(document => document.PackageProperties.Subject = Number),
        ["author"] = () => Properties(document => document.PackageProperties.Creator = "Anna Andersson " + Number),
        ["keywords"] = () => Properties(document => document.PackageProperties.Keywords = Number),
        ["comments"] = () => Properties(document => document.PackageProperties.Description = Number),
        ["company"] = () => Properties(document =>
            document.AddExtendedFilePropertiesPart().Properties = new(new Company(Number))),
        ["value of a custom property"] = () => Properties(document =>
            document.AddCustomFilePropertiesPart().Properties = new(new CustomDocumentProperty(new VTLPWSTR(Number)) { PropertyId = 2, Name = "Nr" })),
        ["name of a custom property"] = () => Properties(document =>
            document.AddCustomFilePropertiesPart().Properties = new(new CustomDocumentProperty(new VTLPWSTR("x")) { PropertyId = 2, Name = Number })),
        ["data a field is filled from"] = () => With("customXml/item1.xml", "<person><nummer>" + Number + "</nummer></person>"),
        ["data in an attribute"] = () => With("customXml/item1.xml", "<person nummer='" + Number + "'/>"),
        ["document variable"] = () => With(
            "word/settings.xml", $"<w:settings {W}><w:docVars><w:docVar w:name='nr' w:val='{Number}'/></w:docVars></w:settings>"),
        ["building block in several runs"] = () => With(
            "word/glossary/document.xml",
            $"<w:glossaryDocument {W}><w:p><w:r><w:t>70000</w:t></w:r><w:r><w:t>00001</w:t></w:r></w:p></w:glossaryDocument>"),
        ["typed text of a list"] = () => With(
            "word/numbering.xml", $"<w:numbering {W}><w:abstractNum><w:lvl><w:lvlText w:val='{Number}'/></w:lvl></w:abstractNum></w:numbering>"),
        ["name of a picture's file"] = () => Body(
            "<w:drawing><pic:pic><pic:nvPicPr><pic:cNvPr id='0' name='" + Number + ".jpg'/></pic:nvPicPr></pic:pic></w:drawing>"),
        ["code of a field, in pieces"] = () => Body(
            "<w:fldChar w:fldCharType='begin'/><w:instrText> ASK nr 70000</w:instrText><w:instrText>00001 </w:instrText><w:fldChar w:fldCharType='end'/>"),
        ["code of a simple field"] = () => DocxStoryFixture.Build(
            "<w:p><w:r><w:t>" + CvText + "</w:t></w:r><w:fldSimple w:instr=' ASK nr " + Number + "'/></w:p>"),
        ["choice of a list"] = () => DocxStoryFixture.Build(
            "<w:sdt><w:sdtPr><w:dropDownList><w:listItem w:displayText='" + Number + "' w:value='1'/></w:dropDownList></w:sdtPr>"
            + "<w:sdtContent><w:p><w:r><w:t>" + CvText + "</w:t></w:r></w:p></w:sdtContent></w:sdt>"),
        ["default of a form field"] = () => Body(
            "<w:fldChar w:fldCharType='begin'><w:ffData><w:textInput><w:default w:val='" + Number + "'/></w:textInput></w:ffData></w:fldChar>"),
        ["tip of a link"] = () => Body(
            "<w:fldChar w:fldCharType='begin'/><w:instrText> HYPERLINK \"https://example.com\" \\o \"" + Number + "\" </w:instrText><w:fldChar w:fldCharType='end'/>"),
        ["plain text"] = () => With("notes.txt", "Nr " + Number + " slut"),
        ["plain text in UTF-16"] = () => With(Cv(), ("notes.txt", Encoding.Unicode.GetBytes("Nr " + Number))),
        ["XML after a blank"] = () => With("customXml/item1", " <a>" + Number + "</a>"),
        ["description of a table in a building block"] = () => With(
            "word/glossary/document.xml",
            $"<w:glossaryDocument {W}><w:tbl><w:tblPr><w:tblDescription w:val='{Number}'/></w:tblPr></w:tbl></w:glossaryDocument>"),
        ["text for a picture in a building block"] = () => With(
            "word/glossary/document.xml",
            $"<w:glossaryDocument {W}><v:shape xmlns:v='urn:schemas-microsoft-com:vml' alt='{Number}'/></w:glossaryDocument>"),
        ["tip of a link in a drawing"] = () => With(
            "word/diagrams/data1.xml",
            "<a:p xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main'><a:r><a:rPr><a:hlinkClick tooltip='" + Number
            + "'/></a:rPr><a:t>x</a:t></a:r></a:p>"),
        ["cell in two formats"] = () => With(Cv(), ("word/embeddings/a.xlsx", Workbook(
            "x</t></si><si><r><rPr><b/></rPr><t>70000</t></r><r><rPr><i/></rPr><t>00001</t></r></si><si><t>x"))),
        ["workbook behind a chart"] = () => With(Cv(), ("word/embeddings/Microsoft_Excel_Sheet1.xlsx", Workbook(Number))),
        ["part in UTF-16"] = () => With(Cv(), ("customXml/item1.data",
            [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("<a>" + Number + "</a>")])),
    };

    private static readonly Dictionary<string, Func<byte[]>> Unreadable = new(StringComparer.Ordinal)
    {
        ["properties"] = () => With("docProps/core.xml", "<coreProperties><title>" + Number),
        ["custom properties with a DTD"] = () => With("docProps/custom.xml", "<!DOCTYPE a><a>" + Number + "</a>"),
        ["package in a package in the file"] = () => With(
            Cv(), ("word/embeddings/a.xlsx", Workbook("x", ("xl/embeddings/b.docx", Workbook(Number))))),
        ["damaged workbook"] = () => With("word/embeddings/a.xlsx", "PK and no more"),
        ["workbook in Excel's binary format"] = () => With(
            Cv(), ("word/embeddings/a.xlsb", Workbook("x", ("xl/worksheets/sheet1.bin", [1, 2, 3])))),
        ["older workbook"] = () => With(Cv(), ("word/embeddings/a.xls", [0xD0, 0xCF, 0x11, 0xE0])),
        ["digital signature"] = () => With(
            "_xmlsignatures/sig1.xml",
            "<Signature xmlns='http://www.w3.org/2000/09/xmldsig#'><X509Certificate>AAAA</X509Certificate></Signature>"),
        ["rejected lists"] = () => With("word/numbering.xml", "<!DOCTYPE a><a/>"),
        ["more numbers than are kept"] = () => With(
            "customXml/item1.xml", "<a>" + new string('7', PersonnummerCandidates.MaxKeptChars + 1) + "</a>"),
    };

    private static readonly Dictionary<string, Func<byte[]>> Ordinary = new(StringComparer.Ordinal)
    {
        ["nothing beside the text"] = () => Cv(),
        ["dates and counts"] = () => Properties(document =>
        {
            document.PackageProperties.Title = "CV Anna Andersson 2026";
            document.PackageProperties.Created = new DateTime(1981, 12, 18, 9, 8, 7, DateTimeKind.Utc);
            document.AddExtendedFilePropertiesPart().Properties = new(
                new Characters("1234567"), new ApplicationVersion("16.0000"));
        }),
        ["links in the properties"] = () => With(
            "docProps/app.xml",
            "<Properties xmlns='http://schemas.openxmlformats.org/officeDocument/2006/extended-properties'><HLinks>"
            + "<lpwstr>https://example.com/" + Number + "</lpwstr></HLinks><Company>Exempelbolaget AB</Company></Properties>"),
        ["number of Word's template"] = () => With(
            "docProps/custom.xml",
            "<Properties xmlns='http://schemas.openxmlformats.org/officeDocument/2006/custom-properties'>"
            + "<property name='_TemplateID'><lpwstr>TM028350519991</lpwstr></property></Properties>"),
        ["settings with long numbers"] = () => With(
            "word/settings.xml", $"<w:settings {W}><w:rsids><w:rsid w:val='{Number}'/></w:rsids></w:settings>"),
        ["code of a link"] = () => Body(
            "<w:fldChar w:fldCharType='begin'/><w:instrText> HYPERLINK \"tel:" + Number + "\" </w:instrText><w:fldChar w:fldCharType='end'/>"),
        ["bookmark a program named"] = () => Body(
            "<w:bookmarkStart w:id='1' w:name='__RefHeading___Toc1_" + Number + "'/>"
            + "<w:fldChar w:fldCharType='begin'/><w:instrText> PAGEREF __RefHeading___Toc1_" + Number + " </w:instrText><w:fldChar w:fldCharType='end'/>"),
        ["workbook with settings for a printer"] = () => With(
            Cv(), ("word/embeddings/a.xlsx", Workbook("x", ("xl/printerSettings/printerSettings1.bin", [1, 2, 3])))),
        ["rejected styles"] = () => With("word/styles.xml", "<!DOCTYPE a><a/>"),
        ["rejected theme"] = () => With("word/theme/theme1.xml", "<a>"),
        ["icon with a DTD"] = () => With("word/media/image1.svg", "<!DOCTYPE svg><svg/>"),
        ["path of an icon"] = () => With(
            "word/media/image1.svg", $"<svg xmlns='http://www.w3.org/2000/svg'><path d='M {Number} 0'/></svg>"),
        ["drawing by hand"] = () => With(
            "word/ink/ink1.xml", $"<i:ink xmlns:i='http://www.w3.org/2003/InkML'><i:trace>{Number}</i:trace></i:ink>"),
        ["picture stored as data"] = () => With(Cv(), ("word/media/image1.bin", [0xFF, 0xD8, 0xFF, 0xE0, 1, 2])),
        ["picture"] = () => With(Cv(), ("word/media/image1.jpeg", [0xFF, 0xD8, 0xFF, 0xE0, .. Encoding.ASCII.GetBytes(Number)])),
    };

    public static TheoryData<string> ReadableCases => [.. Readable.Keys];
    public static TheoryData<string> UnreadableCases => [.. Unreadable.Keys];
    public static TheoryData<string> OrdinaryCases => [.. Ordinary.Keys];

    [Theory]
    [MemberData(nameof(ReadableCases))]
    public void TextBesideTheStories_IsScanned_AndIsNoPartOfTheCv(string name)
    {
        var read = Read(Readable[name]());

        read.RawText.ShouldBe(CvText);
        read.AuxiliaryText.ShouldBe(Number);
        read.Unread.Any.ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(UnreadableCases))]
    public void APartThatCannotBeRead_IsReported(string name)
    {
        var read = Read(Unreadable[name]());

        read.RawText.ShouldBe(CvText);
        read.Unread.HasOtherPart.ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(OrdinaryCases))]
    public void AnOrdinaryFile_IsReadInFull_AndAddsNothingToTheScan(string name)
    {
        var read = Read(Ordinary[name]());

        read.RawText.ShouldBe(CvText);
        read.AuxiliaryText.ShouldBeEmpty();
        read.Unread.Any.ShouldBeFalse();
    }

    // Beside the digits nothing of a property leaves the reader.
    [Fact]
    public void OfAProperty_OnlyTheDigitsAreKept() =>
        Read(Properties(document => document.PackageProperties.Title = $"Hemligt {Number} namn")).AuxiliaryText.ShouldBe(Number);

    [Fact]
    public void ANumberThatIsAlsoInTheText_IsNotCountedTwice() =>
        Read(With(Cv(Number), ("customXml/item1.xml", Encoding.UTF8.GetBytes($"<a>{Number}</a>")))).AuxiliaryText.ShouldBeEmpty();

    [Fact]
    public void ANumberThatIsAlsoInAHeader_IsNotCountedTwice() =>
        Read(With(
            DocxStoryFixture.Build("<w:p><w:r><w:t>Anna</w:t></w:r></w:p>", DocxStoryFixture.Paragraph("header", Number)),
            ("customXml/item1.xml", Encoding.UTF8.GetBytes($"<a>{Number}</a>")))).AuxiliaryText.ShouldBe(Number);
}
