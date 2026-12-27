using System.IO.Compression;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Parsing.DocxRevisionMarkup;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2465: text that a Word file shows outside its runs reaches the personnummer scan and not the CV. A file with more
/// text than the scan reads is refused, never cut.
/// </summary>
public class DocxTextOutsideRunsTests
{
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Drawn = "http://schemas.microsoft.com/office/2007/relationships/diagramDrawing";

    private static readonly string Body = Para(Kept("Anna Andersson"));

    [Fact]
    public void Extract_DocxSmartArtAsWordWritesIt_IsScannedOnceAndLeftOutOfTheCv()
    {
        // Word 16 writes the text as data and once more as drawn (measured 2026-12-25).
        var result = Extract(Body, Part("document", Relationships + "diagramData", Paragraphs(Pnr)),
            Part("document", Drawn, Paragraphs(Pnr)));

        result.RawText.ShouldBe("Anna Andersson");
        result.AuxiliaryText.ShouldBe(Pnr);
        FlagCount(result).ShouldBe(1);
    }

    public static TheoryData<string, string> DrawingParts() => new()
    {
        { "document", Relationships + "diagramData" },
        { "document", Drawn },
        { "document", Relationships + "chart" },
        { "document", "http://schemas.microsoft.com/office/2014/relationships/chartEx" },
        { "header1", Relationships + "diagramData" },
        { "header1", Relationships + "chart" },
    };

    [Theory]
    [MemberData(nameof(DrawingParts))]
    public void Extract_DocxTextInADrawingsOwnPart_IsFlagged(string story, string type) =>
        FlagCount(Extract(Body, Part(story, type, Paragraphs(Pnr)))).ShouldBe(1);

    [Fact]
    public void Extract_DocxTextBoxDrawnOnAChart_IsFlagged() =>
        FlagCount(Extract(Body, Part("document", Relationships + "chart", Paragraphs("Rubrik")),
            Part("part1", Relationships + "chartUserShapes", Paragraphs(Pnr)),
            Part("part2", Relationships + "chart", Paragraphs("Runt")))).ShouldBe(1);

    public static TheoryData<string, string, int> DrawingLines() => new()
    {
        { "two runs", "<a:p><a:r><a:t>811218-</a:t></a:r><a:r><a:t>9876</a:t></a:r></a:p>", 1 },
        { "two paragraphs", Paragraphs("811218-", "9876"), 0 },
        { "a break", "<a:p><a:r><a:t>811218-</a:t></a:r><a:br/><a:r><a:t>9876</a:t></a:r></a:p>", 0 },
        { "digits in the next paragraph", Paragraphs(Pnr, "070"), 1 },
        { "a chart's label", "<c:cat><c:pt><c:v>" + Pnr + "</c:v></c:pt><c:pt><c:v>12</c:v></c:pt></c:cat>", 1 },
        { "two chart labels", "<c:cat><c:pt><c:v>811218-</c:v></c:pt><c:pt><c:v>9876</c:v></c:pt></c:cat>", 0 },
        { "a newer chart's label", "<cx:strDim><cx:lvl><cx:pt>" + Pnr + "</cx:pt><cx:pt>12</cx:pt></cx:lvl></cx:strDim>", 1 },
    };

    [Theory]
    [MemberData(nameof(DrawingLines))]
    public void Extract_DocxDrawingText_IsReadLineByLine(string shape, string content, int flags)
    {
        shape.ShouldNotBeEmpty();

        FlagCount(Extract(Body, Part("document", Relationships + "diagramData", content))).ShouldBe(flags);
    }

    // #2556: of a drawing only the labels are read as its text. The rest of the part is scanned beside them.
    [Fact]
    public void Extract_DocxTextOfADrawingThatIsNoLabel_IsScanned() =>
        FlagCount(Extract(Body, Part("document", Relationships + "chart", "<c:f>" + Pnr + "</c:f>"))).ShouldBe(1);

    public static TheoryData<string, string> TextInsideAStory() => new()
    {
        { "an equation", Para(Kept("Anna"), "<m:oMath><m:r><m:t>811218</m:t></m:r><m:r><m:t>-9876</m:t></m:r></m:oMath>") },
        { "old WordArt", Para("<w:r><w:pict><v:shape><v:textpath string=\"" + Pnr + "\"/></v:shape></w:pict></w:r>") },
        { "alternative text", Para("<w:r><w:drawing><wp:inline><wp:docPr id=\"1\" name=\"Bild\" descr=\"" + Pnr + "\"/></wp:inline></w:drawing></w:r>") },
        { "a picture's title", Para("<w:r><w:drawing><wp:inline><wp:docPr id=\"1\" name=\"Bild\" title=\"" + Pnr + "\"/></wp:inline></w:drawing></w:r>") },
        { "alternative text on an old shape", Para("<w:r><w:pict><v:shape alt=\"" + Pnr + "\"/></w:pict></w:r>") },
        { "a table's alternative text", "<w:tbl><w:tblPr><w:tblCaption w:val=\"" + Pnr + "\"/></w:tblPr></w:tbl>" + Para(Kept("Anna")) },
        { "a table's description", "<w:tbl><w:tblPr><w:tblDescription w:val=\"" + Pnr + "\"/></w:tblPr></w:tbl>" + Para(Kept("Anna")) },
        { "an old drop-down", Para("<w:r><w:fldChar><w:ffData><w:ddList><w:listEntry w:val=\"" + Pnr + "\"/></w:ddList></w:ffData></w:fldChar></w:r>") },
        { "DrawingML text", Para("<w:r><w:drawing><wp:inline><a:graphic>" + Paragraphs(Pnr) + "</a:graphic></wp:inline></w:drawing></w:r>") },
    };

    [Theory]
    [MemberData(nameof(TextInsideAStory))]
    public void Extract_DocxTextInsideAStoryButOutsideItsRuns_IsScannedAndLeftOutOfTheCv(string shape, string body)
    {
        shape.ShouldNotBeEmpty();

        var result = Extract(body);

        result.RawText.ShouldNotContain("811218");
        FlagCount(result).ShouldBe(1);
    }

    [Fact]
    public void Extract_DocxWithManyDrawings_ReadsThemAllAndTheHeader()
    {
        var charts = Enumerable.Range(1, 70).Select(i => Part("document", Relationships + "chart", Paragraphs("Rubrik " + i)));

        var result = Extract(Body, [.. charts, ("document", Relationships + "header", Para(Kept(Pnr)))]);

        FlagCount(result).ShouldBe(1);
        result.AuxiliaryText.Split('\n').Length.ShouldBe(71);
    }

    [Fact]
    public void Extract_DocxHeaderThatStopsInsideADrawingsText_IsNotJoinedToTheNextPart()
    {
        var result = Extract(Body, ("document", Relationships + "header", "<w:p><a:p><a:r><a:t>811218-</a:t></a:r><"),
            ("document", Relationships + "footer", "<a:t>9876</a:t>"));

        FlagCount(result).ShouldBe(0);
    }

    [Fact]
    public void Extract_DocxDrawingPartThatIsDamaged_CostsTheMainTextNothing()
    {
        var result = Extract(Body, Part("document", Relationships + "diagramData", Paragraphs(Pnr) + "<a:p>"));

        result.RawText.ShouldBe("Anna Andersson");
        result.Unread.HasOtherPart.ShouldBeTrue();
        FlagCount(result).ShouldBe(1);
    }

    // ---- More text than the scan reads --------------------------------------------------

    private const string Hyphen = "<w:r><w:noBreakHyphen/></w:r>";

    public static TheoryData<string> TooLongForms() =>
        ["one text", "a header", "a drawing", "a drawing's lines", "alternative text", "a deletion", "two readings of a line", "hyphens before the number", "a skipped branch, then a tracked change", "a skipped branch, then blank lines"];

    [Theory]
    [MemberData(nameof(TooLongForms))]
    public void Extract_DocxWithMoreTextThanTheScanReads_IsRefused(string form)
    {
        static string Skipped(int length) => "<mc:AlternateContent><mc:Choice Requires=\"wps\">" + Kept("x") +
            "</mc:Choice><mc:Fallback>" + Kept(new string('a', length)) + "</mc:Fallback></mc:AlternateContent>";

        var result = form switch
        {
            "one text" => Extract(Para(Kept(new string('a', 1_000_001)))),
            "a header" => Extract(Body, ("document", Relationships + "header", Para(Kept(new string('a', 1_000_001))))),
            "a drawing" => Extract(Body, Part("document", Relationships + "chart", Paragraphs(new string('a', 1_000_001)))),
            "a drawing's lines" => Extract(Body, Part("document", Relationships + "chart",
                Paragraphs(new string('a', 600_000), new string('b', 600_000)))),
            "alternative text" => Extract(Para("<w:r><w:drawing><wp:docPr descr=\"" + new string('a', 1_000_001) + "\"/></w:drawing></w:r>")),
            "a deletion" => Extract(Para(Del(DelText(new string('x', 1_000_001))), Kept(Pnr))),
            "two readings of a line" =>
                Extract(MarkedPara(DeletedMark, Kept(new string('a', 600_000)), Del(Kept("x")), Ins(Kept("y"))) + Para(Kept(Pnr))),
            "hyphens before the number" =>
                Extract(Para(Kept(new string('a', 999_980)), string.Concat(Enumerable.Repeat(Hyphen, 20)), Kept(Pnr))),
            "a skipped branch, then a tracked change" =>
                Extract(Para(Skipped(900_000)) +
                    Para(Del(Kept(new string('b', 150_000))), Ins(Kept("8112")), Del(Kept("18-9876")))),
            _ => Extract(Para(Kept(Pnr)) + Para(Skipped(1_000_000)) + string.Concat(Enumerable.Repeat("<w:p/>", 520_000))),
        };

        result.Status.ShouldBe(CvExtractionStatus.TooDemanding);
        result.ScanText.ShouldBeEmpty();
    }

    [Fact]
    public void Extract_DocxWithAsMuchTextAsTheScanReads_IsRead()
    {
        var result = Extract(Para(Kept(new string('a', 999_989) + Pnr)));

        result.RawText.Length.ShouldBe(1_000_000);
        FlagCount(result).ShouldBe(1);
    }

    // ---------------------------------------------------------------------------------------

    private static string Paragraphs(params string[] lines) =>
        string.Concat(lines.Select(line => "<a:p><a:r><a:t>" + line + "</a:t></a:r></a:p>"));

    private static (string Story, string Type, string Content) Part(string story, string type, string content) => (story, type, content);

    private static int FlagCount(CvExtractionResult result) =>
        PersonnummerScanner.Scan(PersonnummerTextNormalizer.Normalize(
            result.ScanText, PersonnummerGapProfile.ExtractedDocumentText)).Count;

    /// <summary>
    /// A package with a main story, one empty header, and the given parts, each related to the story that shows it.
    /// </summary>
    private static CvExtractionResult Extract(string bodyXml, params (string Story, string Type, string Content)[] parts)
    {
        const string namespaces =
            "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" " +
            "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" " +
            "xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" " +
            "xmlns:cx=\"http://schemas.microsoft.com/office/drawing/2014/chartex\" " +
            "xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\" " +
            "xmlns:v=\"urn:schemas-microsoft-com:vml\" " +
            "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" " +
            "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\"";

        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Write(string name, string xml)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(xml));
            }

            static string Listing(IEnumerable<(string Type, string Target)> listed) =>
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                string.Concat(listed.Select((part, i) =>
                    "<Relationship Id=\"rId" + (i + 1) + "\" Type=\"" + part.Type + "\" Target=\"" + part.Target + "\"/>")) +
                "</Relationships>";

            Write("_rels/.rels", Listing([(Relationships + "officeDocument", "word/document.xml")]));
            Write("word/document.xml", "<w:document " + namespaces + "><w:body>" + bodyXml + "</w:body></w:document>");
            Write("word/header1.xml", "<w:hdr " + namespaces + "/>");

            var named = parts.Select((part, i) => (part.Story, part.Type, part.Content, Name: "part" + (i + 1) + ".xml")).ToList();
            foreach (var part in named)
            {
                var root = part.Type.EndsWith("/header", StringComparison.Ordinal) ? "w:hdr" : "a:root";
                Write("word/" + part.Name, "<" + root + " " + namespaces + ">" + part.Content + "</" + root + ">");
            }

            foreach (var story in named.Select(part => part.Story).Append("document").Distinct())
            {
                var listed = named.Where(part => part.Story == story).Select(part => (part.Type, part.Name));
                Write("word/_rels/" + story + ".xml.rels",
                    Listing(story == "document" ? listed.Prepend((Relationships + "header", "header1.xml")) : listed));
            }
        }

        return PdfPigOpenXmlCvTextExtractor.Extract(stream.ToArray(), CvFileKind.Docx, CancellationToken.None);
    }
}
