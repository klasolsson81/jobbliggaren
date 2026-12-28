using System.IO.Compression;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// A CV saved as "Strict Open XML Document" reads as the same CV saved the ordinary way (#2465): its text, its lists, and
/// everything the personnummer scan reads. Every text is invented.
/// </summary>
public class DocxStrictFormTests
{
    // Ten digits, as many as a personnummer has. It is not one.
    private const string Number = "7000000001";

    private const string Ordinary = "http://schemas.openxmlformats.org/";

    private const string W = "xmlns:w=\"" + Ordinary + "wordprocessingml/2006/main\"";

    private const string Relation = Ordinary + "officeDocument/2006/relationships/";

    private const string Name = "<w:p><w:r><w:t>Anna Andersson</w:t></w:r></w:p>";

    // The names of the ordinary form, and those of the Strict one (ISO/IEC 29500-1).
    private static readonly (string Ordinary, string Strict)[] Names =
    [
        ("wordprocessingml/2006/main", "wordprocessingml/main"),
        ("drawingml/2006/wordprocessingDrawing", "drawingml/wordprocessingDrawing"),
        ("drawingml/2006/main", "drawingml/main"),
        ("drawingml/2006/picture", "drawingml/picture"),
        ("drawingml/2006/chartDrawing", "drawingml/chartDrawing"),
        ("drawingml/2006/chart", "drawingml/chart"),
        ("drawingml/2006/diagram", "drawingml/diagram"),
        ("spreadsheetml/2006/main", "spreadsheetml/main"),
        ("officeDocument/2006/math", "officeDocument/math"),
        ("officeDocument/2006/extended-properties", "officeDocument/extendedProperties"),
        ("officeDocument/2006/relationships", "officeDocument/relationships"),
    ];

    private static CvExtractionResult Read(byte[] file) =>
        PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Docx, CancellationToken.None);

    private static byte[] Fixture(string name)
    {
        using var stream = typeof(DocxStrictFormTests).Assembly.GetManifestResourceStream("Word16." + name + ".docx").ShouldNotBeNull();
        using var file = new MemoryStream();
        stream.CopyTo(file);
        return file.ToArray();
    }

    private static byte[] Strict(byte[] file)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var part in archive.Entries.ToList())
            {
                string xml;
                using (var reader = new StreamReader(part.Open()))
                    xml = reader.ReadToEnd();

                foreach (var (ordinary, strict) in Names)
                    xml = xml.Replace(Ordinary + ordinary, "http://purl.oclc.org/ooxml/" + strict, StringComparison.Ordinal);

                using var written = part.Open();
                written.SetLength(0);
                written.Write(Encoding.UTF8.GetBytes(xml));
            }
        }

        return stream.ToArray();
    }

    // The parts of the document, each named by a relationship of the part it stands under.
    private static byte[] With(string body, params (string Holder, string Type, string Xml)[] parts)
    {
        using var stream = new MemoryStream();
        stream.Write(DocxStoryFixture.Build(Name + body));
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var holder in parts.Select((part, i) => (part, i)).GroupBy(part => part.part.Holder))
            {
                var listed = string.Concat(holder.Select(part =>
                    $"<Relationship Id=\"rIdMore{part.i}\" Type=\"{part.part.Type}\" Target=\"/word/more{part.i}.xml\"/>"));
                Write(archive, $"word/_rels/{holder.Key}.xml.rels",
                    $"<Relationships xmlns=\"{Ordinary}package/2006/relationships\">{listed}</Relationships>");
                foreach (var (part, i) in holder)
                    Write(archive, $"word/more{i}.xml", part.Xml);
            }
        }

        return stream.ToArray();
    }

    private static void Write(ZipArchive archive, string name, string xml)
    {
        archive.GetEntry(name)?.Delete();
        using var part = archive.CreateEntry(name).Open();
        part.Write(Encoding.UTF8.GetBytes(xml));
    }

    private static string Drawn(string root, string text) =>
        $"<{root} xmlns:a=\"{Ordinary}drawingml/2006/main\" xmlns:c=\"{Ordinary}drawingml/2006/chart\">{text}</{root}>";

    private static readonly string Paragraph = $"<a:p><a:r><a:t>{Number}</a:t></a:r></a:p>";

    private static readonly Dictionary<string, Func<byte[]>> Files = new(StringComparer.Ordinal)
    {
        ["the text"] = () => With($"<w:p><w:r><w:t>{Number}</w:t></w:r></w:p>"),
        ["a number in two runs with a hyphen Word draws"] = () => With("<w:p><w:r><w:t>700000</w:t><w:noBreakHyphen/><w:t>0001</w:t></w:r></w:p>"),
        ["text a tracked change took away"] = () => With($"<w:p><w:del><w:r><w:delText>{Number}</w:delText></w:r></w:del></w:p>"),
        ["a header"] = () => DocxStoryFixture.Build(Name, DocxStoryFixture.Paragraph("header", Number)),
        ["a footer"] = () => DocxStoryFixture.Build(Name, DocxStoryFixture.Paragraph("footer", Number)),
        ["a footnote"] = () => DocxStoryFixture.Build(Name, DocxStoryFixture.Paragraph("footnote", Number)),
        ["an endnote"] = () => DocxStoryFixture.Build(Name, DocxStoryFixture.Paragraph("endnote", Number)),
        ["a comment"] = () => DocxStoryFixture.Build(Name, DocxStoryFixture.Paragraph("comment", Number)),
        ["a text box"] = () => With(
            $"<w:p><w:r><w:drawing><wp:anchor><wps:wsp><wps:txbx><w:txbxContent><w:p><w:r><w:t>{Number}</w:t></w:r></w:p></w:txbxContent></wps:txbx></wps:wsp></wp:anchor></w:drawing></w:r></w:p>"),
        ["the alternative text of a picture"] = () => With(
            $"<w:p><w:r><w:drawing><wp:inline><wp:docPr id=\"2\" name=\"Bild\" descr=\"{Number}\"/></wp:inline></w:drawing></w:r></w:p>"),
        ["an equation"] = () => With(
            $"<w:p><m:oMath xmlns:m=\"{Ordinary}officeDocument/2006/math\"><m:r><m:t>{Number}</m:t></m:r></m:oMath></w:p>"),
        ["SmartArt"] = () => With(string.Empty, ("document", Relation + "diagramData", Drawn("a:x", Paragraph))),
        ["a chart's title"] = () => With(string.Empty, ("document", Relation + "chart", Drawn("c:chart", Paragraph))),
        ["a chart's label"] = () => With(string.Empty, ("document", Relation + "chart", Drawn("c:chart", $"<c:cat><c:pt><c:v>{Number}</c:v></c:pt></c:cat>"))),
        ["what is drawn on a chart"] = () => With(string.Empty,
            ("document", Relation + "chart", Drawn("c:chart", "<a:p/>")), ("more0", Relation + "chartUserShapes", Drawn("a:x", Paragraph))),
        ["the code of a field"] = () => With($"<w:p><w:r><w:fldChar w:fldCharType=\"begin\"/><w:instrText> ASK nr {Number} </w:instrText><w:fldChar w:fldCharType=\"end\"/></w:r></w:p>"),
        ["a document variable"] = () => With(string.Empty, ("document", Relation + "settings",
            $"<w:settings {W}><w:docVars><w:docVar w:name=\"nr\" w:val=\"{Number}\"/></w:docVars></w:settings>")),
        ["a building block in several runs"] = () => With(string.Empty, ("document", Relation + "glossaryDocument",
            $"<w:glossaryDocument {W}><w:p><w:r><w:t>70000</w:t></w:r><w:r><w:rPr><w:b/></w:rPr><w:t>00001</w:t></w:r></w:p></w:glossaryDocument>")),
        ["the company in the properties"] = () => With(string.Empty, ("document", Relation + "extended-properties",
            $"<Properties xmlns=\"{Ordinary}officeDocument/2006/extended-properties\"><Company>{Number}</Company></Properties>")),
        ["a cell in two formats"] = () => With(string.Empty, ("document", Relation + "package",
            $"<sst xmlns=\"{Ordinary}spreadsheetml/2006/main\"><si><r><rPr><b/></rPr><t>70000</t></r><r><t>00001</t></r></si></sst>")),
    };

    public static TheoryData<string> Places() => [.. Files.Keys];

    [Theory]
    [MemberData(nameof(Places))]
    public void Extract_ANumberInAStrictFile_IsReadWhereItIsReadInAnOrdinaryOne(string place)
    {
        var ordinary = Read(Files[place]());
        var strict = Read(Strict(Files[place]()));

        ordinary.ScanText.Replace("\u2011", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal)
            .ShouldContain(Number, Case.Sensitive, "the ordinary file must hold the number for the row to say anything");
        ShouldReadTheSame(strict, ordinary);
    }

    // The list of addresses is left out of the numbers, because an address often looks like one.
    [Fact]
    public void Extract_TheAddressesInTheProperties_AreLeftOutOfAStrictFileToo()
    {
        var file = With(string.Empty, ("document", Relation + "extended-properties",
            $"<Properties xmlns=\"{Ordinary}officeDocument/2006/extended-properties\"><HLinks>{Number}</HLinks></Properties>"));

        Read(file).NumbersBesideText.ShouldBeEmpty();
        Read(Strict(file)).NumbersBesideText.ShouldBeEmpty();
    }

    // A Strict file gives the page's size with its unit. The picture is over the share of an A4 page, and not of an A3.
    [Theory]
    [InlineData("595.30pt", "841.90pt", true)]
    [InlineData("841.90pt", "1190.55pt", false)]
    [InlineData("29.7cm", "42cm", false)]
    public void Extract_AStrictFilesPageSize_IsReadWithItsUnit(string width, string height, bool isUnread)
    {
        var file = DocxStoryFixture.Build(Name
            + "<w:p><w:r><w:drawing><wp:inline><wp:extent cx=\"3600000\" cy=\"7200000\"/><a:blip/></wp:inline></w:drawing></w:r></w:p>"
            + $"<w:p><w:pPr><w:sectPr><w:pgSz w:w=\"{width}\" w:h=\"{height}\"/></w:sectPr></w:pPr></w:p>");

        Read(Strict(file)).Unread.Any.ShouldBe(isUnread);
    }

    // Saved by Word 16 from one document: a header, a footnote, a text box and two list items.
    [Fact]
    public void Extract_AFileWordSavedAsStrict_ReadsAsTheOrdinaryOne()
    {
        var strict = Read(Fixture("strict"));

        ShouldReadTheSame(strict, Read(Fixture("ordinary")));
        strict.RawText.ShouldContain("Testledare, Exempel AB\n2020 - 2023");
        strict.AuxiliaryText.ShouldContain("Provtext i sidhuvudet");
        strict.AuxiliaryText.ShouldContain("Provtext i fotnoten");
        ListItems(strict).ShouldBe(["Testade betalfloden", "Byggde testmiljo"]);
    }

    private static void ShouldReadTheSame(CvExtractionResult strict, CvExtractionResult ordinary)
    {
        strict.Status.ShouldBe(CvExtractionStatus.Extracted);
        strict.ScanText.ShouldBe(ordinary.ScanText);
        strict.RawText.ShouldBe(ordinary.RawText);
        strict.Unread.ShouldBeEquivalentTo(ordinary.Unread);
        ListItems(strict).ShouldBe(ListItems(ordinary));
    }

    private static string[] ListItems(CvExtractionResult read) =>
        [.. read.RawText.Split('\n').Where((_, line) => read.Provenance[line].IsListItem)];
}
