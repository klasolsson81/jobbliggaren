using System.IO.Compression;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: the text a PDF holds beside its pages' own text is scanned for a personnummer, or the file is reported as
/// not read in full. Every file is written here after the PDF format; no form tool's own file was read.
/// </summary>
public class PdfTextBesidePagesTests
{
    // Ten digits, as many as a personnummer has. It is not one.
    private const string Number = "7000000001";

    private const string CvText = "Anna Andersson\nSystemutvecklare - Exempelbolaget AB\n2021 - 2026";

    private static PositionedPdf Cv() =>
        new PositionedPdf().Line(40, "Anna Andersson").Line(40, "Systemutvecklare - Exempelbolaget AB").Line(40, "2021 - 2026");

    private static CvExtractionResult Read(Action<PositionedPdf> add)
    {
        var pdf = Cv();
        add(pdf);
        var read = PdfPigOpenXmlCvTextExtractor.Extract(pdf.ToBytes(), CvFileKind.Pdf, CancellationToken.None);
        read.Status.ShouldBe(CvExtractionStatus.Extracted);
        read.Unread.Pages.ShouldBeEmpty();
        return read;
    }

    private static string Utf16(string text) =>
        "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text)) + ">";

    // What the field or the note looks like on the page.
    private static string Drawn(PositionedPdf pdf, string text) => "/AP<</N " + Drawing(pdf, text) + ">>";

    private static string Drawing(PositionedPdf pdf, string text) => pdf.Stream(
        $"/Tx BMC BT /F1 11 Tf 2 4 Td ({text}) Tj ET EMC",
        "/Type/XObject/Subtype/Form/BBox[0 0 200 20]/Resources<</Font<</F1 5 0 R>>>>");

    private static string Attached(PositionedPdf pdf, string content) =>
        $"/Names<</EmbeddedFiles<</Names[(a){pdf.Object($"<</Type/Filespec/F(a)/EF<</F {pdf.Stream(content)}>>>>")}]>>>>";

    // A text file of that size, packed as a PDF writer packs it.
    private static string Packed(PositionedPdf pdf, int size)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(Encoding.ASCII.GetBytes(new string('a', size)));
        return pdf.Stream(Encoding.Latin1.GetString(packed.ToArray()), "/Filter/FlateDecode");
    }

    // A field on the page and in the document's form.
    private static void Field(PositionedPdf pdf, string entries)
    {
        pdf.Annotation("/Subtype/Widget/T(a)" + entries);
        pdf.Catalog("/AcroForm<</Fields[]>>");
    }

    private static readonly Dictionary<string, Action<PositionedPdf>> Readable = new(StringComparer.Ordinal)
    {
        ["field"] = pdf => Field(pdf, $"/FT/Tx/V({Number})" + Drawn(pdf, Number)),
        ["field in UTF-16"] = pdf => Field(pdf, "/FT/Tx/V" + Utf16(Number)),
        ["field with a stream"] = pdf => Field(pdf, "/FT/Tx/V " + pdf.Stream(Number)),
        ["field with its value on the parent"] = pdf =>
            Field(pdf, $"/Parent {pdf.Object($"<</FT/Tx/T(b)/V({Number})>>")}" + Drawn(pdf, Number)),
        ["field on no page"] = pdf => pdf.Catalog($"/AcroForm<</Fields[{pdf.Object($"<</FT/Tx/T(a)/V({Number})>>")}]>>"),
        ["choice"] = pdf => Field(pdf, $"/FT/Ch/V(b)/Opt[(a)[(b)({Number})]]"),
        ["rich text with a tag in the number"] = pdf => Field(pdf, "/FT/Tx/RV(<p>70000<b>00001</b></p>)"),
        ["form data as XML"] = pdf =>
            pdf.Catalog($"/AcroForm<</Fields[]/XFA[(datasets){pdf.Stream($"<d><f>{Number}</f></d>")}]>>"),
        ["text box"] = pdf => pdf.Annotation($"/Subtype/FreeText/Contents({Number})" + Drawn(pdf, Number)),
        ["note"] = pdf => pdf.Annotation($"/Subtype/Text/Contents({Number})"),
        ["hidden note"] = pdf => pdf.Annotation($"/Subtype/Highlight/F 2/Contents({Number})"),
        ["bookmark"] = pdf =>
            pdf.Catalog($"/Outlines {pdf.Object($"<</First {pdf.Object($"<</Title({Number})>>")}>>")}"),
        ["document title"] = pdf => pdf.Properties($"/Title({Number})"),
        ["document property of another name"] = pdf => pdf.Properties($"/Kommentar({Number})"),
        ["description of a table in the tags"] = pdf => pdf.Catalog(
            $"/StructTreeRoot<</K<</S/Table/A<</O/Table/Summary({Number})>>>>>>"),
        ["metadata of a picture"] = pdf => pdf.Annotation("/Subtype/Stamp/AP<</N " + pdf.Stream(
            "0 0 m",
            $"/Type/XObject/Subtype/Form/BBox[0 0 1 1]/Metadata {pdf.Stream($"<t>{Number}</t>")}") + ">>"),
        ["script"] = pdf => pdf.Catalog($"/OpenAction<</S/JavaScript/JS {pdf.Stream($"a='{Number}'")}>>"),
        ["rich text in two paragraphs"] = pdf => Field(pdf, $"/FT/Tx/RV(<p>07000</p><p>{Number}</p>)"),
        ["name of an attached file"] = pdf => pdf.Annotation(
            $"/Subtype/FileAttachment/FS<</Type/Filespec/F(a.txt)/UF({Number}.txt)/EF<</F {pdf.Stream("a")}>>>>"),
        ["name in the list of attached files"] = pdf => pdf.Catalog(
            $"/Names<</EmbeddedFiles<</Names[({Number})<</Type/Filespec/F(a)>>]>>>>"),
        ["document metadata in UTF-16"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream(
            Convert.ToHexString([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes($"<t>{Number}</t>")]) + ">",
            "/Subtype/XML/Filter/ASCIIHexDecode")}"),
        ["document metadata"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream($"<x><t>{Number}</t></x>", "/Subtype/XML")}"),
        ["text for a screen reader, in the tags"] = pdf => pdf.Catalog(
            $"/StructTreeRoot {pdf.Object($"<</K[{pdf.Object($"<</S/Figure/K[0]/Alt({Number})>>")}]>>")}"),
        ["text for a screen reader, on the page"] = pdf =>
            pdf.Content($"/Span <</ActualText({Number})>> BDC BT /F1 11 Tf 40 500 Td (-) Tj ET EMC"),
        ["attached copy of the CV as XML"] = pdf => pdf.Catalog(Attached(pdf, $"<cv><id>{Number}</id></cv>")),
        ["text file attached to a page"] = pdf => pdf.Annotation(
            $"/Subtype/FileAttachment/FS<</Type/Filespec/F(a.txt)/EF<</F {pdf.Stream(Number)}>>>>"),
    };

    private static readonly Dictionary<string, Action<PositionedPdf>> Unreadable = new(StringComparer.Ordinal)
    {
        ["field that is only drawn"] = pdf => Field(pdf, "/FT/Tx" + Drawn(pdf, Number)),
        ["text box that is only drawn"] = pdf => pdf.Annotation("/Subtype/FreeText" + Drawn(pdf, Number)),
        ["stamp in two layers"] = pdf => pdf.Annotation("/Subtype/Stamp/AP<</N " + pdf.Stream(
            "q /X Do Q",
            $"/Type/XObject/Subtype/Form/BBox[0 0 200 20]/Resources<</XObject<</X {Drawing(pdf, Number)}>>>>") + ">>"),
        ["stamp with a comment"] = pdf => pdf.Annotation("/Subtype/Stamp/Contents(Klar)" + Drawn(pdf, Number)),
        ["digital signature"] = pdf => Field(
            pdf,
            $"/FT/Sig/V {pdf.Object("<</Type/Sig/Name(Anna Andersson)/ByteRange[0 1 2 3]/Contents<3730>>>")}"),
        ["metadata in an encoding it does not tell"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream(
            Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(Number)) + ">", "/Filter/ASCIIHexDecode")}"),
        ["attached file that unpacks to more than is read"] = pdf => pdf.Catalog(
            $"/Names<</EmbeddedFiles<</Names[(a)<</Type/Filespec/F(a)/EF<</F {Packed(pdf, PdfTextBesidePages.MaxDecodedBytes + 1)}>>>>]>>>>"),
        ["attached PDF"] = pdf => pdf.Catalog(Attached(pdf, "%PDF-1.7 " + Number)),
        ["attached file that is not text"] = pdf => pdf.Catalog(Attached(pdf, "PK\u0003\u0004\0\0" + Number)),
        ["more text than is kept"] = pdf =>
            pdf.Annotation($"/Subtype/Text/Contents({new string('7', PersonnummerCandidates.MaxKeptChars + 1)})"),
        ["more objects than are walked"] = pdf => pdf.Catalog("/StructTreeRoot<</K["
            + string.Concat(Enumerable.Repeat("<<>>", PdfTextBesidePages.MaxObjects + 1)) + "]>>"),
    };

    private static readonly Dictionary<string, Action<PositionedPdf>> Ordinary = new(StringComparer.Ordinal)
    {
        ["nothing beside the page"] = _ => { },
        ["empty field"] = pdf => Field(pdf, "/FT/Tx"),
        ["field with a short value"] = pdf => Field(pdf, "/FT/Tx/V(411 00)" + Drawn(pdf, "411 00")),
        ["ticked box"] = pdf => Field(pdf, "/FT/Btn/V/Yes/AS/Yes" + Drawn(pdf, "4")),
        ["box with a drawing for each state"] = pdf => Field(
            pdf, "/FT/Btn/V/Yes/AS/Yes" + Drawn(pdf, "4").Replace("/N ", "/N<</Yes ", StringComparison.Ordinal) + ">>"),
        ["signature drawn by hand"] = pdf => pdf.Annotation(
            "/Subtype/Ink/AP<</N " + pdf.Stream("0 0 m 10 10 l S", "/Type/XObject/Subtype/Form/BBox[0 0 200 20]") + ">>"),
        ["field drawn as an empty text"] = pdf => Field(pdf, "/FT/Tx" + Drawn(pdf, "")),
        ["link to a phone number"] = pdf => pdf.Annotation($"/Subtype/Link/Contents(tel:{Number})/A<</S/URI/URI(tel:{Number})>>"),
        ["empty signature field"] = pdf => Field(pdf, "/FT/Sig"),
        ["attached text that unpacks to less than is read"] = pdf => pdf.Catalog(
            $"/Names<</EmbeddedFiles<</Names[(a)<</Type/Filespec/F(a)/EF<</F {Packed(pdf, 1_000_000)}>>>>]>>>>"),
        ["dates of the document"] = pdf => pdf.Properties("/CreationDate(D:198112189876)/ModDate(D:198112189876)"),
        ["link"] = pdf => pdf.Annotation("/Subtype/Link/A<</S/URI/URI(https://example.com/anna)>>"),
        ["broken note"] = pdf => pdf.Annotation("/Subtype/FreeText/Contents 99 0 R/AP 5"),
    };

    public static TheoryData<string> ReadableCases => [.. Readable.Keys];
    public static TheoryData<string> UnreadableCases => [.. Unreadable.Keys];
    public static TheoryData<string> OrdinaryCases => [.. Ordinary.Keys];

    [Theory]
    [MemberData(nameof(ReadableCases))]
    public void TextBesideThePage_IsScanned_AndIsNoPartOfTheCv(string name)
    {
        var read = Read(Readable[name]);

        read.AuxiliaryText.ShouldBe(Number);
        read.Unread.Any.ShouldBeFalse();
        read.RawText.ShouldNotContain(Number);
    }

    [Theory]
    [MemberData(nameof(UnreadableCases))]
    public void TextThatCannotBeRead_IsReported(string name) => Read(Unreadable[name]).Unread.HasOtherPart.ShouldBeTrue();

    [Theory]
    [MemberData(nameof(OrdinaryCases))]
    public void AnOrdinaryFile_IsReadInFull_AndAddsNothingToTheScan(string name)
    {
        var read = Read(Ordinary[name]);

        read.RawText.ShouldBe(CvText);
        read.AuxiliaryText.ShouldBeEmpty();
        read.Unread.Any.ShouldBeFalse();
    }

    [Fact]
    public void ANumberThatIsAlsoOnThePage_IsNotCountedTwice() =>
        Read(pdf => Field(pdf.Line(40, Number), $"/FT/Tx/V({Number})")).AuxiliaryText.ShouldBeEmpty();

    // The scan does not find a number that is a part of a longer one.
    [Fact]
    public void ANumberThatIsPartOfALongerOneOnThePage_IsScanned() =>
        Read(pdf => Field(pdf.Line(40, $"5{Number}5"), $"/FT/Tx/V({Number})")).AuxiliaryText.ShouldBe(Number);

    // The number is invented.
    [Theory]
    [InlineData("/Contents<3831313231388539383736>")]
    [InlineData("/Contents<EFBBBF383131323138C2A039383736>")]
    [InlineData(@"/Contents(811218\2059876)")]
    [InlineData(@"/Contents(\357\273\277811218\302\2409876)")]
    [InlineData("/RC(<p>811218&#45;9876</p>)")]
    [InlineData("/RC(<p>811218&#8211;9876</p>)")]
    [InlineData("/RC(<p>811218<b>-9876</b></p>)")]
    public void ADashOrASpaceWrittenInAnotherWay_IsReadInTheNumber(string entries) =>
        Found(Read(pdf => pdf.Annotation("/Subtype/Text" + entries)).AuxiliaryText).ShouldBe(1);

    [Fact]
    public void AFileWithNoTextOnItsPages_HasTheRestScanned()
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            new PositionedPdf().Properties($"/Title({Number})").ToBytes(), CvFileKind.Pdf, CancellationToken.None);

        read.Status.ShouldBe(CvExtractionStatus.NoTextLayer);
        read.AuxiliaryText.ShouldBe(Number);
    }

    // As a scan with a line of text on it, which is the page's own picture.
    [Theory]
    [InlineData("0 0 595 842", "by reference", true)]
    [InlineData("0 0 595 842", "in its own content", true)]
    [InlineData("0 0 595 842", "in one of its states", true)]
    [InlineData("40 600 240 700", "by reference", false)]
    public void APictureInAStamp_IsAScanWhenItCoversThePage(string place, string drawn, bool scan)
    {
        const string form = "/Type/XObject/Subtype/Form/BBox[0 0 200 20]";
        var pdf = Cv();
        var picture = pdf.Stream("0", "/Type/XObject/Subtype/Image/Width 1/Height 1/BitsPerComponent 8/ColorSpace/DeviceGray");
        var drawing = drawn == "in its own content"
            ? pdf.Stream("q BI /W 1 /H 1 /BPC 8 /CS /G ID 0 EI Q", form)
            : pdf.Stream("q /X Do Q", $"{form}/Resources<</XObject<</X {picture}>>>>");
        pdf.Annotation(
            $"/Subtype/Stamp/AP<</N {(drawn == "in one of its states" ? $"<</On {drawing}>>/AS/On" : drawing)}>>", place);

        var read = PdfPigOpenXmlCvTextExtractor.Extract(pdf.ToBytes(), CvFileKind.Pdf, CancellationToken.None);

        read.Status.ShouldBe(scan ? CvExtractionStatus.NoTextLayer : CvExtractionStatus.Extracted);
        read.Unread.Any.ShouldBeFalse();
    }

    [Fact]
    public void ATreeThatLeadsBackToItself_Ends() =>
        Read(pdf => pdf.Catalog($"/StructTreeRoot {pdf.Object($"<</K 6 0 R/Alt({Number})>>")}"))
            .AuxiliaryText.ShouldBe(Number);

    [Fact]
    public void ANumberInAnAttributeOfAnAttachedCopy_IsScanned() =>
        Read(pdf => pdf.Catalog(Attached(pdf, $"<cv id='{Number}'/>"))).AuxiliaryText.ShouldBe(Number);

    // An attached copy of a CV may hold the photo as letters and digits.
    [Fact]
    public void AnAttachedCopyWithAPhoto_IsReadInFull()
    {
        var photo = Convert.ToBase64String(Enumerable.Range(0, 300_000).Select(i => (byte)(i * i / 7)).ToArray());

        Read(pdf => pdf.Catalog(Attached(pdf, $"<cv><photo>{photo}</photo><id>{Number}</id></cv>")))
            .Unread.Any.ShouldBeFalse();
    }

    // Every way of writing it that the scan finds in a text. The number is invented.
    [Theory]
    [InlineData("811218-9876")]
    [InlineData("Personnummer:198112189876.")]
    [InlineData("811218 9876")]
    [InlineData("811218\u00A0-9876")]
    [InlineData("811218\t\u20139876")]
    [InlineData("811218\u22129876")]
    [InlineData("8112\u200B18\u200B-9876")]
    [InlineData("tel 070-1234567, 811218--9876 Anna")]
    public void WhatTheScanFindsInAText_ItFindsInANote(string text)
    {
        Found(text).ShouldBe(1);

        Found(Read(pdf => pdf.Annotation("/Subtype/Text/Contents" + Utf16(text))).AuxiliaryText).ShouldBe(1);
    }

    private static int Found(string text) => PersonnummerScanner.Scan(
        PersonnummerTextNormalizer.Normalize(text, PersonnummerGapProfile.ExtractedDocumentText)).Count;
}
