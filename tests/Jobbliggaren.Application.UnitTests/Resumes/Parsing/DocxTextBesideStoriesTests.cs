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
        var read = DocxBothForms.Extract(file);
        read.Status.ShouldBe(CvExtractionStatus.Extracted);
        return read;
    }

    // In the paragraph with the name.
    private static byte[] Body(string run) =>
        DocxStoryFixture.Build("<w:p><w:r><w:t>" + CvText + "</w:t></w:r><w:r>" + run + "</w:r></w:p>");

    private static byte[] With(byte[] file, params (string Name, byte[] Content)[] parts) =>
        With(file, CompressionLevel.Optimal, parts);

    private static byte[] With(byte[] file, CompressionLevel level, params (string Name, byte[] Content)[] parts)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var (name, content) in parts)
            {
                using var part = archive.CreateEntry(name, level).Open();
                part.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static byte[] With(string name, string content) => With(Cv(), (name, Encoding.UTF8.GetBytes(content)));

    // As Word keeps an object that another program made: a part of its own, which a story names with the program.
    private static byte[] WithObject(string program, byte[] content, string story = "main")
    {
        const string text = "<w:p><w:r><w:t>" + CvText + "</w:t></w:r></w:p>";
        var shown = $"<w:p><w:r><w:object><o:OLEObject Type=\"Embed\" ProgID=\"{program}\" r:id=\"rIdObject\"/></w:object></w:r></w:p>";
        using var stream = new MemoryStream();
        stream.Write(story == "main"
            ? DocxStoryFixture.Build(text + shown)
            : DocxStoryFixture.Build(text, DocxStoryFixture.Part(story, shown)));
        using (var document = WordprocessingDocument.Open(stream, isEditable: true))
        {
            var main = document.MainDocumentPart!;
            var holder = story == "main" ? (OpenXmlPart)main : main.HeaderParts.Single();
            var part = holder.AddNewPart<EmbeddedObjectPart>("application/vnd.openxmlformats-officedocument.oleObject", "rIdObject");
            using var data = new MemoryStream(content);
            part.FeedData(data);
        }

        var file = stream.ToArray();
        using var archive = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
        archive.Entries.ShouldContain(entry => entry.FullName.EndsWith(".bin", StringComparison.Ordinal));
        return file;
    }

    // The object stands in both branches, each with a part of its own.
    private static byte[] PastedInATextBox(string secondWay = "<o:OLEObject Type='Embed' ProgID='PBrush' r:id='rIdB'/>")
    {

        using var stream = new MemoryStream();
        stream.Write(Body("<mc:AlternateContent><mc:Choice Requires='wps'><w:drawing><wp:anchor><wp:extent cx='1' cy='1'/>"
            + "<w:object><o:OLEObject Type='Embed' ProgID='PBrush' r:id='rIdA'/></w:object></wp:anchor></w:drawing></mc:Choice>"
            + $"<mc:Fallback><w:object>{secondWay}</w:object></mc:Fallback></mc:AlternateContent>"));
        using (var document = WordprocessingDocument.Open(stream, isEditable: true))
        {
            foreach (var id in new[] { "rIdA", "rIdB" })
            {
                using var data = new MemoryStream(Compound);
                document.MainDocumentPart!.AddNewPart<EmbeddedObjectPart>(
                    "application/vnd.openxmlformats-officedocument.oleObject", id).FeedData(data);
            }
        }

        return stream.ToArray();
    }

    // How a file from an older Office program starts, and what an object placed in Word is wrapped in.
    private static readonly byte[] Compound = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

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
        ["name somebody gave a drawing, before the number of the drawing"] = () => Body(
            $"<w:drawing><wp:inline><wp:docPr id='2' name='CV {Number} 2'/></wp:inline></w:drawing>"),
        ["file of a picture"] = () => Body(
            "<w:fldChar w:fldCharType='begin'/><w:instrText> INCLUDEPICTURE \"file:///C:/CV/" + Number
            + ".jpg\" </w:instrText><w:fldChar w:fldCharType='end'/>"),
        ["text of a drawing in SVG"] = () => With(
            "word/media/image1.svg", $"<svg xmlns='http://www.w3.org/2000/svg'><text>{Number}</text></svg>"),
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
        ["name of a picture's file that an address is written with"] = () => Body(
            "<w:fldChar w:fldCharType='begin'/><w:instrText> INCLUDEPICTURE \"" + Number + ".jpg\" </w:instrText><w:fldChar w:fldCharType='end'/>"),
        ["number beside an id a program made"] = () => With(
            "customXml/item1.xml", "<a>{3F2504E0-4F89-41D3-9A0C-0305E82C3301} " + Number + "</a>"),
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
        ["number that crosses the longest run of a text"] = () => With(
            "notes.txt", "0" + new string(' ', PersonnummerCandidates.MaxKeptChars - 5) + Number),
        ["PDF that says it is a picture from Paint"] = () => WithObject("PBrush", "%PDF-1.7 "u8.ToArray()),
        ["damaged workbook"] = () => With("word/embeddings/a.xlsx", "PK and no more"),
        ["workbook in Excel's binary format"] = () => With(
            Cv(), ("word/embeddings/a.xlsb", Workbook("x", ("xl/worksheets/sheet1.bin", [1, 2, 3])))),
        ["PDF placed in the text"] = () => With("word/embeddings/a.pdf", "%PDF-1.7 " + Number),
        ["text longer than is kept in memory"] = () => With("customXml/item1.xml", "<a>" + new string('a', 5_000_000) + "</a>"),
        ["packed text"] = () => With(Cv(), ("customXml/item1.gz", [0x1F, 0x8B, 8, 0])),
        ["object that no story names"] = () => With(Cv(), ("word/embeddings/oleObject1.bin", Compound)),
        // A small file: the workbook is not packed, but the file is.
        ["workbook larger than an uploaded file may be"] = () => With(Cv(), ("word/embeddings/a.xlsx", With(
            Workbook("x"), CompressionLevel.NoCompression,
            ("xl/media/image1.png", new byte[DocxTextBesideStories.MaxPackageBytes])))),
        ["workbook with more parts than are read"] = () => With(Cv(), ("word/embeddings/a.xlsx", With(
            Workbook("x"), CompressionLevel.NoCompression,
            [.. Enumerable.Range(0, DocxTextBesideStories.MaxParts).Select(i => ($"a{i}", Array.Empty<byte>()))]))),
        // A small file: the zeros are packed twice.
        ["workbook that unpacks to more than is read"] = () => With(Cv(), ("word/embeddings/a.xlsx", Workbook(
            "x", ("xl/a.txt", new byte[65 * 1024 * 1024])))),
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
        ["picture pasted from Paint"] = () => WithObject("PBrush", Compound),
        // Word writes a text box twice.
        ["picture pasted from Paint in a text box"] = () => PastedInATextBox(),
        ["the same with its second way as a Strict file has it"] = () =>
            PastedInATextBox("<w:objectEmbed w:progId='PBrush' r:id='rIdB'/>"),
        ["formula from an older Word"] = () => WithObject("Equation.3", Compound),
        ["picture pasted into a header"] = () => WithObject("Paint.Picture", Compound, "header"),
        // The first bytes of an embedded font are mixed with a random key.
        ["font that starts as XML does"] = () => With(Cv(), ("word/fonts/font1.odttf", "<\u0001\u0002\u0003"u8.ToArray())),
        ["font that starts as a package does"] = () => With(Cv(), ("word/fonts/font1.odttf", "PK\u0002\u0003"u8.ToArray())),
        ["picture as a PDF"] = () => With("word/media/image1.pdf", "%PDF-1.7\n0001012345 00000 n"),
        ["id a program made"] = () => With(
            "customXml/item1.xml", $"<a id='{{3F2504E0-4F89-41D3-9A0C-{Number}AB}}'>uuid:3f2504e0-4f89-41d3-9a0c-ab{Number}</a>"),
        ["id of 32 digits and letters"] = () => With("customXml/item1.xml", "<a>xmp.did:F77F-" + Hex + "</a>"),
        ["id SharePoint gave the file"] = () => With(
            "customXml/item1.xml",
            $"<p:properties xmlns:p='http://schemas.microsoft.com/office/2006/metadata/properties' xmlns:d='a'><d:_dlc_DocId>CV-{Number}-12</d:_dlc_DocId>"
            + $"<d:_dlc_DocIdUrl><d:Url>https://example.com/?ID=CV-{Number}-12</d:Url></d:_dlc_DocIdUrl></p:properties>"),
        ["id SharePoint gave the file, in a property"] = () => With(
            "docProps/custom.xml",
            "<Properties xmlns='http://schemas.openxmlformats.org/officeDocument/2006/custom-properties'>"
            + $"<property name='_dlc_DocId'><lpwstr>CV-{Number}-12</lpwstr></property>"
            + $"<property name='_dlc_DocIdUrl'><lpwstr>https://example.com/?ID=CV-{Number}-12, CV-{Number}-12</lpwstr></property></Properties>"),
        ["name Word for Mac gave a pasted picture"] = () => Body(
            "<w:fldChar w:fldCharType='begin'/><w:instrText> INCLUDEPICTURE \"/var/folders/x/T/com.microsoft.Word/WebArchiveCopyPasteTempFiles/page1image"
            + Number + "\" \\* MERGEFORMATINET </w:instrText><w:fldChar w:fldCharType='end'/>"),
        ["name a program gave a drawing"] = () => Body(
            $"<w:drawing><wp:inline><wp:docPr id='{Number}' name='Bild {Number}'/></wp:inline></w:drawing>"),
        ["address of a picture"] = () => Body(
            "<w:fldChar w:fldCharType='begin'/><w:instrText> INCLUDEPICTURE \"https://example.com/photo?e=" + Number
            + "&amp;v=beta\" \\* MERGEFORMATINET </w:instrText><w:fldChar w:fldCharType='end'/>"),
        ["record of a program for references"] = () => Body(
            "<w:fldChar w:fldCharType='begin'/><w:instrText> ADDIN EN.CITE &lt;key app=\"EN\" timestamp=\"" + Number
            + "\"&gt; </w:instrText><w:fldChar w:fldCharType='end'/>"),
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

    private const string Hex = "F77F1174072068118083" + Number + "AB";

    public static TheoryData<string> ReadableCases => [.. Readable.Keys];
    public static TheoryData<string> UnreadableCases => [.. Unreadable.Keys];
    public static TheoryData<string> OrdinaryCases => [.. Ordinary.Keys];

    [Theory]
    [MemberData(nameof(ReadableCases))]
    public void TextBesideTheStories_IsScanned_AndIsNoPartOfTheCv(string name)
    {
        var read = Read(Readable[name]());

        read.RawText.ShouldBe(CvText);
        read.NumbersBesideText.ShouldBe(Number);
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
        read.NumbersBesideText.ShouldBeEmpty();
        read.Unread.Any.ShouldBeFalse();
    }

    // Beside the digits nothing of a property leaves the reader.
    [Fact]
    public void OfAProperty_OnlyTheDigitsAreKept() =>
        Read(Properties(document => document.PackageProperties.Title = $"Hemligt {Number} namn")).NumbersBesideText.ShouldBe(Number);

    // A quote that never closes, before a long text. It has to be looked for once and not for every folder.
    [Fact]
    public void ALongFieldCodeWithAnOpenQuote_IsScanned()
    {
        var code = string.Concat(Enumerable.Repeat("/WebArchiveCopyPasteTempFiles/", 120_000));

        var part = Encoding.UTF8.GetBytes($"<w:instrText {W}>INCLUDEPICTURE \"{code} {Number}</w:instrText>");

        // As much as is read of one file.
        Read(With(Cv(), [.. Enumerable.Range(1, 4).Select(i => ($"customXml/item{i}.xml", part))]))
            .NumbersBesideText.ShouldBe(Number);
    }

    // The reader has 256 MB. A part of some kilobytes may unpack to millions of short numbers.
    [Theory]
    [InlineData("notes.txt", "Nr ", "", 10_000_000)]
    [InlineData("customXml/item1.xml", "<a>", "</a>", 100_000_000)]
    public void APartWithAMillionShortNumbers_CostsLittle(string name, string start, string end, int most)
    {
        var file = With(name, start + string.Concat(Enumerable.Repeat("1g", 1_500_000)) + end);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var read = PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Docx, CancellationToken.None);
        read.Status.ShouldBe(CvExtractionStatus.Extracted);
        read.Unread.Any.ShouldBeFalse();

        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(most);
    }
}
