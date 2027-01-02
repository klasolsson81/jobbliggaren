using System.Globalization;
using System.IO.Compression;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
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
    private static string Packed(PositionedPdf pdf, int size) =>
        pdf.Stream(Zip(new string('a', size)), "/Filter/FlateDecode");

    private static string Zip(string text)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(Encoding.Latin1.GetBytes(text));
        return Encoding.Latin1.GetString(packed.ToArray());
    }

    // A CV whose tags stand in a packed object, as every newer PDF writer keeps its small objects.
    private static byte[] WithPackedTags(
        string alternate, int filling, string inTheCatalog = "", string onThePage = "", string before = "", int chain = 0)
    {
        const string content = "BT /F1 11 Tf 40 700 Td (Anna Andersson) Tj ET";
        var held = Zip($"6 0 <</Alt({alternate})>>" + new string(' ', filling));
        string[] objects =
        [
            $"<</Type/Catalog/Pages 2 0 R/StructTreeRoot 6 0 R{inTheCatalog}>>",
            "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>{onThePage}>>>>",
            $"<</Length {content.Length}>>\nstream\n{content}\nendstream",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            $"<</Type/ObjStm/N 1/First 4/Length {held.Length}/Filter/FlateDecode>>\nstream\n{held}\nendstream",
        ];
        int[] numbers = [1, 2, 3, 4, 5, 7];
        var file = new StringBuilder("%PDF-1.7\n" + before);
        var places = new Dictionary<int, int>();
        for (var i = 0; i < objects.Length; i++)
        {
            places[numbers[i]] = file.Length;
            file.Append(CultureInfo.InvariantCulture, $"{numbers[i]} 0 obj\n{objects[i]}\nendobj\n");
        }

        places[8] = file.Length;
        var size = 9 + chain;
        var table = string.Concat(Enumerable.Range(0, size).Select(number => number switch
        {
            0 => "\0\0\0\0\0",
            // Each is said to lie in the next one.
            >= 9 => $"\u0002\0{(char)((number + 1) >> 8)}{(char)((number + 1) & 0xFF)}\0",
            6 => "\u0002\0\0\u0007\0",
            _ => $"\u0001{(char)(places[number] >> 16)}{(char)((places[number] >> 8) & 0xFF)}{(char)(places[number] & 0xFF)}\0",
        }));
        file.Append(CultureInfo.InvariantCulture,
            $"8 0 obj\n<</Type/XRef/Size {size}/W[1 3 1]/Root 1 0 R/Length {table.Length}>>\nstream\n{table}\nendstream\nendobj\n"
            + $"startxref\n{places[8]}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());
    }

    // The tag stands in a packed object, and how each packed object is packed stands in the next one.
    private static byte[] WithPackedWaysOfPacking(int holders)
    {
        const string content = "BT /F1 11 Tf 40 700 Td (Anna Andersson) Tj ET";
        const int first = 6;
        var objects = new List<string>
        {
            $"<</Type/Catalog/Pages 2 0 R/StructTreeRoot {first + holders} 0 R>>",
            "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>",
            $"<</Length {content.Length}>>\nstream\n{content}\nendstream",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
        };
        for (var i = 0; i < holders; i++)
        {
            var number = first + holders + i;
            var start = number + " 0 ";
            var held = Zip(start + (i == 0 ? $"<</Alt({Number})>>" : "/FlateDecode"));
            var filter = i == holders - 1 ? "/FlateDecode" : $" {number + 1} 0 R";
            objects.Add($"<</Type/ObjStm/N 1/First {start.Length}/Length {held.Length}/Filter{filter}>>\nstream\n{held}\nendstream");
        }

        var file = new StringBuilder("%PDF-1.7\n");
        var table = new StringBuilder("\0\0\0\0\0");
        for (var i = 0; i < objects.Count; i++)
        {
            table.Append('\u0001').Append(Bytes(file.Length));
            file.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        for (var i = 0; i < holders; i++)
            table.Append('\u0002').Append(Bytes(first + i));

        var (place, size) = (file.Length, first + 2 * holders);
        file.Append(CultureInfo.InvariantCulture,
            $"{size} 0 obj\n<</Type/XRef/Size {size}/W[1 3 1]/Root 1 0 R/Length {table.Length}>>\nstream\n{table}\nendstream\nendobj\n"
            + $"startxref\n{place}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());

        // Three for the place, and one that is always zero.
        static string Bytes(int value) => $"{(char)(value >> 16)}{(char)((value >> 8) & 0xFF)}{(char)(value & 0xFF)}\0";
    }

    private static string Zeros(int bytes) => string.Concat(Enumerable.Repeat("0 ", bytes / 2));

    // That many references lead to the text, each to the next.
    private static string Chain(PositionedPdf pdf, int references)
    {
        var next = pdf.Object($"<</Alt({Number})>>");
        for (var i = 1; i < references; i++)
            next = pdf.Object(next);

        return next;
    }

    // The file with another line in its table for that object.
    private static byte[] WithPlace(PositionedPdf pdf, string reference, Func<int, string> line)
    {
        var file = Encoding.Latin1.GetString(pdf.ToBytes());
        var number = int.Parse(reference[..reference.IndexOf(' ')], CultureInfo.InvariantCulture);
        var at = file.IndexOf("0000000000 65535 f", StringComparison.Ordinal) + 20 * number;
        var place = int.Parse(file.AsSpan(at, 10), CultureInfo.InvariantCulture);
        return Encoding.Latin1.GetBytes(file[..at] + line(place) + file[(at + 20)..]);
    }

    private static byte[] WithoutPlace(PositionedPdf pdf, string reference) =>
        WithPlace(pdf, reference, _ => "0000000000 00000 f \n");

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
        ["text that eight references lead to"] = pdf => pdf.Catalog("/StructTreeRoot " + Chain(pdf, 8)),
        ["text for a picture, on the page"] = pdf =>
            pdf.Content($"/Figure <</Alt({Number})>> BDC BT /F1 11 Tf 40 500 Td (-) Tj ET EMC"),
        ["text for a screen reader that never ends, on the page"] = pdf =>
            pdf.Content($"/Figure <</Alt({Number})>> BDC"),
        ["text for a screen reader at a point, on the page"] = pdf => pdf.Content($"/Figure <</Alt({Number})>> DP"),
        ["number beside an id a program made"] = pdf => pdf.Catalog(
            $"/Metadata {pdf.Stream($"<x><id>uuid:3f2504e0-4f89-41d3-9a0c-0305e82c3301</id><t>{Number}</t></x>")}"),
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
        ["attached file in an older encoding"] = pdf => pdf.Catalog(Attached(pdf, "G\u00F6teborg " + Number)),
        ["broken packed text"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream("no such data " + Number, "/Filter/FlateDecode")}"),
        ["text packed twice that unpacks to more than is read"] = pdf => pdf.Catalog(
            $"/Metadata {pdf.Stream(Zip(Zip(new string('a', PdfTextBesidePages.MaxDecodedBytes + 1))), "/Filter[/FlateDecode/FlateDecode]")}"),
        ["text written as letters that unpacks to more than is read"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream(
            Convert.ToHexString(Encoding.Latin1.GetBytes(Zip(new string('a', PdfTextBesidePages.MaxDecodedBytes + 1)))) + ">",
            "/Filter[/ASCIIHexDecode/FlateDecode]")}"),
        ["text packed in a way that cannot be measured"] = pdf => pdf.Catalog(
            $"/Metadata {pdf.Stream(new string('6', 64_001) + ">", "/Filter/ASCIIHexDecode")}"),
        ["text packed twice, the second time in a way that cannot be measured"] = pdf =>
        {
            // 64 000 times two bytes that say "128 of these".
            var text = pdf.Stream(
                Zip(string.Concat(Enumerable.Repeat("\u0081a", 32_000))), "/Filter[/FlateDecode/RunLengthDecode]");
            pdf.Catalog("/K[" + string.Concat(Enumerable.Repeat($"<</Names<</EmbeddedFiles<</EF<</F {text}>>>>>>>>", 2)) + "]");
        },
        ["text packed in rows longer than are read"] = pdf => pdf.Catalog(
            $"/Metadata {pdf.Stream(Zip("a"), "/Filter/FlateDecode/DecodeParms<</Predictor 12/Columns 100000000>>")}"),
        ["object larger than is read"] = pdf => pdf.Catalog(
            "/Foo " + pdf.Object("[" + string.Concat(Enumerable.Repeat("0 ", PdfTextBesidePages.MaxObjectBytes / 2)) + "]")),
        ["object larger than is read, with a word in a string"] = pdf => pdf.Catalog("/Foo " + pdf.Object(
            "<</T(stream)/U(endobj)/K[" + Zeros(PdfTextBesidePages.MaxObjectBytes) + "]>>")),
        ["object larger than is read, with a word in a list"] = pdf => pdf.Catalog("/Foo " + pdf.Object(
            "[stream " + Zeros(PdfTextBesidePages.MaxObjectBytes) + "]")),
        ["way of packing larger than is read"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream(
            Zip("a"), "/Filter/FlateDecode/DecodeParms " + pdf.Object("<</K[" + Zeros(PdfTextBesidePages.MaxObjectBytes) + "]>>"))}"),
        ["text that more references lead to than are followed"] = pdf => pdf.Catalog("/StructTreeRoot " + Chain(pdf, 9)),
        ["text packed in more steps than are taken"] = pdf => pdf.Catalog("/Metadata " + pdf.Stream(
            "", "/Filter[" + string.Concat(Enumerable.Repeat("/Fl", PdfTextBesidePages.MaxObjects * 6 / 10)) + "]")),
        ["attached file in more forms than are read"] = pdf => pdf.Catalog("/Names<</EF<<"
            + string.Concat(Enumerable.Range(0, PdfTextBesidePages.MaxObjects + 1).Select(i => $"/F{i} {i}")) + ">>>>"),
        ["more numbers that the page shows than are kept"] = pdf =>
            pdf.Content($"/Span <</ActualText({new string('7', PersonnummerCandidates.MaxKeptChars + 1)})>> DP"),
        ["text packed as a picture"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream(
            "\0\u0001", "/Filter/CCITTFaxDecode/DecodeParms<</K -1/Columns 8/Rows 8>>")}"),
        ["field with more values than are read"] = pdf => Field(pdf, "/FT/Ch"
            + "/V[" + string.Concat(Enumerable.Repeat("99 0 R ", PdfTextBesidePages.MaxObjects + 1)) + "(a)]" + Drawn(pdf, "a")),
        ["field with the same long list many times"] = pdf =>
        {
            var list = pdf.Object("[" + Zeros(4000) + "]");
            Field(pdf, "/FT/Ch/V[" + string.Concat(Enumerable.Repeat(list + " ", 100)) + "(a)]" + Drawn(pdf, "a"));
        },
        ["stamp with more states than are read"] = pdf => pdf.Annotation("/Subtype/Stamp/AP<</N<<"
            + string.Concat(Enumerable.Range(0, PdfTextBesidePages.MaxObjects + 1).Select(i => $"/S{i} 5 0 R")) + ">>>>"),
        ["stamp with more pictures than are read"] = pdf => pdf.Annotation("/Subtype/Ink/AP<</N " + pdf.Stream(
            "q Q",
            "/Type/XObject/Subtype/Form/BBox[0 0 1 1]/Resources<</XObject<<"
            + string.Concat(Enumerable.Range(0, PdfTextBesidePages.MaxObjects + 1).Select(i => $"/X{i} 5 0 R")) + ">>>>") + ">>"),
        ["note with something after it"] = pdf => pdf.Catalog("/Foo " + pdf.Object($"<</Title({Number})>> x")),
        ["text packed as LZW"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream(new string('\u0080', 4_001), "/Filter/LZWDecode")}"),
        ["long text that many notes hold"] = pdf =>
        {
            var text = pdf.Object($"({new string('a', 100_000)})");
            for (var i = 0; i < 200; i++)
                pdf.Annotation($"/Subtype/FreeText/Contents {text}" + Drawn(pdf, "x"));
        },
        ["picture that many stamps show"] = pdf =>
        {
            var picture = pdf.Stream(new string('0', 1_000_000), "/Type/XObject/Subtype/Image/Width 1000/Height 1000");
            var names = string.Concat(Enumerable.Range(0, 100).Select(i => $"/X{i} {picture}"));
            pdf.Annotation("/Subtype/Stamp/AP<</N " + pdf.Stream(
                "q Q", $"/Type/XObject/Subtype/Form/BBox[0 0 1 1]/Resources<</XObject<<{names}>>>>") + ">>");
        },
        ["stamp in more layers than are read"] = pdf =>
        {
            var drawing = pdf.Stream("0 0 m", "/Type/XObject/Subtype/Form/BBox[0 0 1 1]");
            for (var layer = 0; layer < 8; layer++)
            {
                drawing = pdf.Stream(
                    "q /X Do Q", $"/Type/XObject/Subtype/Form/BBox[0 0 1 1]/Resources<</XObject<</X {drawing}>>>>");
            }

            pdf.Annotation($"/Subtype/Stamp/AP<</N {drawing}>>");
        },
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
        ["ids a program made, in the metadata"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream(
            $"<x><a>uuid:3f2504e0-4f89-41d3-9a0c-{Number}ab</a><b>xmp.did:F77F1174072068118083{Number}AB</b></x>", "/Subtype/XML")}"),
        ["link"] = pdf => pdf.Annotation("/Subtype/Link/A<</S/URI/URI(https://example.com/anna)>>"),
        ["metadata with nothing in it"] = pdf => pdf.Catalog($"/Metadata {pdf.Stream("", "/Subtype/XML/Filter/FlateDecode")}"),
        ["field drawn as nothing"] = pdf => Field(pdf, "/FT/Tx/AP<</N " + pdf.Stream(
            "", "/Type/XObject/Subtype/Form/BBox[0 0 200 20]/Filter/FlateDecode") + ">>"),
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

        read.NumbersBesideText.ShouldBe(Number);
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
        read.NumbersBesideText.ShouldBeEmpty();
        read.Unread.Any.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(PdfTextBesidePages.MaxObjectBytes, true)]
    public void AnObjectInAPackedOne_IsScanned_UnlessItUnpacksToMoreThanIsRead(int filling, bool unread)
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            WithPackedTags(Number, filling), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldBe("Anna Andersson");
        read.Unread.HasOtherPart.ShouldBe(unread);
        read.NumbersBesideText.ShouldBe(unread ? string.Empty : Number);
    }

    [Fact]
    public void ADamagedObject_IsReported_AndTheRestIsScanned()
    {
        var read = Read(pdf =>
        {
            var damaged = pdf.Object(string.Empty);
            pdf.Catalog($"/StructTreeRoot<</K[<</Alt({Number})>> {damaged}]>>/Outlines<</First {damaged}/Title(411 00)>>");
        });

        read.Unread.HasOtherPart.ShouldBeTrue();
        read.NumbersBesideText.ShouldBe(Number);
    }

    // The first object is not in the table, so the library searches the file for it.
    private const string OtherTag = "99 0 obj\n<</Alt(x)>>\nendobj\n6 0 obj\n<</Alt(x)>>\nendobj\n";

    [Fact]
    public void ATag_IsReadFromTheObjectTheTableLists()
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            WithPackedTags(Number, 0, "/Foo 99 0 R", before: OtherTag), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldBe("Anna Andersson");
        read.NumbersBesideText.ShouldBe(Number);
    }

    [Fact]
    public void ATagThatIsNotTheOneTheTableLists_IsReported()
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            WithPackedTags(Number, 0, onThePage: "/ExtGState<</G 99 0 R>>", before: OtherTag), CvFileKind.Pdf,
            CancellationToken.None);

        read.RawText.ShouldBe("Anna Andersson");
        read.Unread.HasOtherPart.ShouldBeTrue();
    }

    // Each of these is referred to in the file and left out of its table. It is read as the kind of text it is, or the
    // file is reported.
    private static readonly Dictionary<string, (Func<PositionedPdf, string> Add, bool Unread)> NotListed = new(StringComparer.Ordinal)
    {
        ["metadata"] = (pdf => Used(pdf.Stream($"<x><t>{Number}</t></x>", "/Subtype/XML"), "/Metadata ", pdf.Catalog), false),
        ["form data as XML"] = (
            pdf => Used(pdf.Stream($"<d><f>{Number}</f></d>"), "/AcroForm<</Fields[]/XFA ", pdf.Catalog, ">>"), false),
        ["value of a field"] = (pdf => Used(pdf.Stream(Number), "/Subtype/Widget/FT/Tx/V ", Annotate(pdf)), false),
        ["rich text"] = (
            pdf => Used(pdf.Object("(<p>70000<b>00001</b></p>)"), "/Subtype/Widget/FT/Tx/RV ", Annotate(pdf)), false),
        ["attached text file"] = (
            pdf => Used(pdf.Stream(Number), "/Names<</EmbeddedFiles<</Names[(a)<</F(a)/EF<</F ", pdf.Catalog, ">>>>]>>>>"), true),
        ["drawing of a field"] = (
            pdf => Used(Drawing(pdf, Number), "/Subtype/Widget/FT/Tx/AP<</N ", Annotate(pdf), ">>"), true),
        ["drawing of a stamp"] = (pdf => Used(Drawing(pdf, Number), "/Subtype/Stamp/AP<</N ", Annotate(pdf), ">>"), true),
        ["object larger than is read"] = (
            pdf => Used(pdf.Object("[" + Zeros(PdfTextBesidePages.MaxObjectBytes) + "]"), "/Foo ", pdf.Catalog), true),
        ["damaged object"] = (pdf => Used(pdf.Object(string.Empty), "/Foo ", pdf.Catalog), true),
        ["word and not an object"] = (pdf => Used(pdf.Object("x"), "/Foo ", pdf.Catalog), true),
    };

    public static TheoryData<string> NotListedCases => [.. NotListed.Keys];

    private static Func<string, PositionedPdf> Annotate(PositionedPdf pdf) => entries => pdf.Annotation(entries);

    private static string Used(string reference, string before, Func<string, PositionedPdf> add, string after = "")
    {
        add(before + reference + after);
        return reference;
    }

    [Theory]
    [MemberData(nameof(NotListedCases))]
    public void AnObjectTheTableDoesNotList_IsReadAsWhatItIs_OrReported(string name)
    {
        var (add, unread) = NotListed[name];
        var pdf = Cv();
        var file = WithoutPlace(pdf, add(pdf));

        var read = PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldBe(CvText);
        read.Unread.HasOtherPart.ShouldBe(unread);
        read.NumbersBesideText.ShouldBe(unread ? string.Empty : Number);
    }

    // The library then takes every object of the file apart to find it.
    [Theory]
    [InlineData(1_000, false)]
    [InlineData(PdfTextBesidePages.MaxObjectBytes / 8 * 5, false)]
    [InlineData(PdfTextBesidePages.MaxObjectBytes, true)]
    public void AnObjectThatIsNotWhereTheTableSays_IsScanned_UnlessTheFileIsMoreThanIsRead(int other, bool unread)
    {
        var pdf = Cv();
        var note = pdf.Object($"<</Alt({Number})>>");
        pdf.Catalog($"/StructTreeRoot {note}/Foo {pdf.Object("[" + Zeros(other) + "]")}");

        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            WithPlace(pdf, note, place => $"{place + 5:D10} 00000 n \n"), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldBe(CvText);
        read.Unread.HasOtherPart.ShouldBe(unread);
        read.NumbersBesideText.ShouldBe(unread ? string.Empty : Number);
    }

    // Each of the places lies in the photo, whose first byte opens a string that never ends.
    [Fact]
    public void ObjectsThatAreNotWhereTheTableSays_AreScanned_AlsoBesideALargePhoto()
    {
        var pdf = Cv();
        pdf.Stream("(" + new string('0', PdfTextBesidePages.MaxObjectBytes / 2), "/Type/XObject/Subtype/Image/Width 1000/Height 2000");
        var notes = Enumerable.Range(0, 5).Select(i => pdf.Object($"<</Alt({(i == 0 ? Number : "x")})>>")).ToArray();
        pdf.Catalog($"/StructTreeRoot<</K[{string.Join(' ', notes)}]>>");
        var file = Encoding.Latin1.GetString(pdf.ToBytes());
        var photo = file.IndexOf("(00", StringComparison.Ordinal);
        foreach (var note in notes)
        {
            var place = file.IndexOf($"\n{note[..^1]}obj", StringComparison.Ordinal) + 1;
            file = file.Replace($"\n{place:D10} ", $"\n{photo:D10} ", StringComparison.Ordinal);
        }

        var read = PdfPigOpenXmlCvTextExtractor.Extract(Encoding.Latin1.GetBytes(file), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldBe(CvText);
        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.Any.ShouldBeFalse();
    }

    // The note stands before all of them, so it was seen.
    [Fact]
    public void AnObjectTheTableDoesNotList_IsReported_WhenTheFileHasMorePlacesThanAreRead()
    {
        var pdf = Cv();
        var note = pdf.Object($"<</Alt({Number})>>");
        pdf.Catalog("/StructTreeRoot " + note);
        pdf.Stream(string.Concat(Enumerable.Repeat("8 0 obj ", PdfObjectPlaces.MaxPlaces)));

        PdfPigOpenXmlCvTextExtractor.Extract(WithoutPlace(pdf, note), CvFileKind.Pdf, CancellationToken.None)
            .Unread.HasOtherPart.ShouldBeTrue();
    }

    // A packed object stands in the file itself, never in another packed one.
    [Fact]
    public void PackedObjectsThatAreSaidToLieInEachOther_AreReported() =>
        PdfPigOpenXmlCvTextExtractor.Extract(
                WithPackedTags(Number, 0, "/Foo 9 0 R", chain: 50_000), CvFileKind.Pdf, CancellationToken.None)
            .Unread.HasOtherPart.ShouldBeTrue();

    // Nor does what tells how it is packed.
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(20_000, true)]
    public void APackedObjectWhoseWayOfPackingLiesInAnotherOne_IsReported(int holders, bool unread)
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            WithPackedWaysOfPacking(holders), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldBe("Anna Andersson");
        read.Unread.HasOtherPart.ShouldBe(unread);
        read.NumbersBesideText.ShouldBe(unread ? string.Empty : Number);
    }

    // 64 000 bytes that unpack to 4 MB, which many entries share.
    [Fact]
    public void TextThatUnpacksToMoreThanIsRead_IsUnpackedOnce()
    {
        var pdf = Cv();
        var text = pdf.Stream(string.Concat(Enumerable.Repeat("\u0081a", 32_000)), "/Filter/RunLengthDecode");
        pdf.Catalog("/K[" + string.Concat(Enumerable.Repeat($"<</EF<</F {text}>>>>", 100)) + "]");

        AllocatedToReport(pdf).ShouldBeLessThan(150_000_000);
    }

    [Fact]
    public void AWayOfPackingLargerThanIsRead_IsNotReadByTheLibraryEither()
    {
        var pdf = Cv();
        var filter = pdf.Object("[" + Zeros(PdfTextBesidePages.MaxObjectBytes) + "/FlateDecode]");
        pdf.Catalog($"/Metadata {pdf.Stream(Zip("a"), "/Filter " + filter)}");

        AllocatedToReport(pdf).ShouldBeLessThan(60_000_000);
    }

    private static long AllocatedToReport(PositionedPdf pdf)
    {
        var file = pdf.ToBytes();
        var before = GC.GetAllocatedBytesForCurrentThread();

        PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Pdf, CancellationToken.None).Unread.HasOtherPart.ShouldBeTrue();

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // The page gives the text for what it shows, so the number stands on the page and not beside it.
    [Theory]
    [InlineData("BDC BT /F1 11 Tf 40 500 Td (-) Tj ET EMC", true)]
    [InlineData("BDC", true)]
    [InlineData("DP", true)]
    [InlineData("BDC BT /F1 11 Tf 40 500 Td (-) Tj ET EMC", false)]
    public void ANumberThePageShowsInAnotherWay_IsScanned_AndNotSaidToStandOutsideTheText(string mark, bool hasText)
    {
        var pdf = hasText ? Cv() : new PositionedPdf();
        pdf.Content($"/Span <</ActualText(811218-9876)>> {(hasText ? mark : "BDC EMC")}");

        var read = PdfPigOpenXmlCvTextExtractor.Extract(pdf.ToBytes(), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldNotContain("811218");
        read.NumbersBesideText.ShouldBeEmpty();
        var found = CvPersonnummerScan.Find(read, CvFileKind.Pdf);
        found.Matches.Count.ShouldBe(1);
        found.AnyOutsideText.ShouldBeFalse();
    }

    [Theory]
    [InlineData("<</K<</S/Span/ActualText(811218-9876)>>>>")]
    [InlineData("<</K<</S/Span/ActualText 6 0 R>>>>")]
    public void ANumberATagGivesForWhatThePageShows_IsScanned_AndNotSaidToStandOutsideTheText(string tags)
    {
        var read = Read(pdf =>
        {
            pdf.Object("(811218-9876)");
            pdf.Catalog("/StructTreeRoot" + tags);
        });

        read.NumbersBesideText.ShouldBeEmpty();
        var found = CvPersonnummerScan.Find(read, CvFileKind.Pdf);
        found.Matches.Count.ShouldBe(1);
        found.AnyOutsideText.ShouldBeFalse();
    }

    // The text is then read a second time, from the top.
    [Fact]
    public void ANumberThePageShowsInAnotherWay_IsScanned_WhenThePageDrawsItsHeadingLast()
    {
        var pdf = Cv().Content("BT /F1 11 Tf 40 810 Td (PROFIL) Tj ET /Span <</ActualText(811218-9876)>> BDC EMC");

        var read = PdfPigOpenXmlCvTextExtractor.Extract(pdf.ToBytes(), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldStartWith("PROFIL\n");
        read.RevisionText.ShouldBe("811218-9876");
        CvPersonnummerScan.Find(read, CvFileKind.Pdf).AnyOutsideText.ShouldBeFalse();
    }

    // The heading between the two lines is drawn last. Only the order they are drawn in joins them, to a line that ends
    // in a digit, and the number the page shows comes after that line.
    [Fact]
    public void ANumberThePageShowsInAnotherWay_IsScanned_AfterALineThatOnlyTheOtherOrderHas()
    {
        const string line = "Ansvarade i registret hos exempelbolaget och dess kunder i hela landet, och utvecklade det";
        var pdf = new PositionedPdf().Line(40, line).Line(40, "").Line(40, "fram till 2021").Line(40, "Utbildning")
            .Content("BT /F1 11 Tf 1 0 0 1 40 752 Tm (PROFIL) Tj ET /Span <</ActualText(811218-9876)>> BDC EMC");

        var read = PdfPigOpenXmlCvTextExtractor.Extract(pdf.ToBytes(), CvFileKind.Pdf, CancellationToken.None);

        read.RevisionText.ShouldBe(line + " fram till 2021\n811218-9876");
        CvPersonnummerScan.Find(read, CvFileKind.Pdf).Matches.Count.ShouldBe(1);
    }

    // Neither object is in the table, and the first one leads to the second.
    [Fact]
    public void AnObjectBelowOneTheTableDoesNotList_IsScanned()
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            WithPackedTags("x", 0, "/Foo 20 0 R", before: $"20 0 obj\n<</K 21 0 R>>\nendobj\n21 0 obj\n<</Alt({Number})>>\nendobj\n"),
            CvFileKind.Pdf, CancellationToken.None);

        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.Any.ShouldBeFalse();
    }

    // The table is lost, so the library finds the objects itself.
    [Fact]
    public void AFileWithoutItsTable_HasTheRestScanned()
    {
        var pdf = Cv();
        pdf.Annotation($"/Subtype/FreeText/Contents({Number})" + Drawn(pdf, Number));
        var file = Encoding.Latin1.GetString(pdf.ToBytes());
        file = file.Remove(file.IndexOf("xref\n0 ", StringComparison.Ordinal), 5).Replace("startxref", "startxrfe", StringComparison.Ordinal);

        var read = PdfPigOpenXmlCvTextExtractor.Extract(Encoding.Latin1.GetBytes(file), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldBe(CvText);
        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.Any.ShouldBeFalse();
    }

    // The library searches the file for the first object.
    [Fact]
    public void AnObjectTheTableDoesNotList_DoesNotChangeTheText()
    {
        const string other = "99 0 obj\n<<>>\nendobj\n4 0 obj\n<</Length 44>>\nstream\nBT /F1 11 Tf 40 700 Td (Ett helt annat) Tj ET \nendstream\nendobj\n";
        var pdf = Cv();
        pdf.Catalog("/StructTreeRoot 99 0 R");
        var file = Encoding.Latin1.GetString(pdf.ToBytes());
        var table = file.IndexOf("xref\n0 ", StringComparison.Ordinal);
        file = file.Insert(table, other).Replace(
            $"startxref\n{table}\n", $"startxref\n{table + other.Length}\n", StringComparison.Ordinal);

        var read = PdfPigOpenXmlCvTextExtractor.Extract(Encoding.Latin1.GetBytes(file), CvFileKind.Pdf, CancellationToken.None);

        read.RawText.ShouldBe(CvText);
    }

    // The reader has 256 MB. A note of some kilobytes may unpack to millions of short numbers or tags.
    [Theory]
    [InlineData("1g")]
    [InlineData("<>")]
    public void ATextWithAMillionShortNumbersOrTags_CostsLittle(string part)
    {
        var pdf = Cv();
        pdf.Catalog($"/Metadata {pdf.Stream(Zip(string.Concat(Enumerable.Repeat(part, 1_500_000))), "/Filter/FlateDecode")}");
        var file = pdf.ToBytes();
        var before = GC.GetAllocatedBytesForCurrentThread();

        PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Pdf, CancellationToken.None).Unread.Any.ShouldBeFalse();

        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(130_000_000);
    }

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
        Found(Read(pdf => pdf.Annotation("/Subtype/Text" + entries)).NumbersBesideText).ShouldBe(1);

    [Fact]
    public void AFileWithNoTextOnItsPages_HasTheRestScanned()
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(
            new PositionedPdf().Properties($"/Title({Number})").ToBytes(), CvFileKind.Pdf, CancellationToken.None);

        read.Status.ShouldBe(CvExtractionStatus.NoTextLayer);
        read.NumbersBesideText.ShouldBe(Number);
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
            .NumbersBesideText.ShouldBe(Number);

    [Fact]
    public void ANumberInAnAttributeOfAnAttachedCopy_IsScanned() =>
        Read(pdf => pdf.Catalog(Attached(pdf, $"<cv id='{Number}'/>"))).NumbersBesideText.ShouldBe(Number);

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

        Found(Read(pdf => pdf.Annotation("/Subtype/Text/Contents" + Utf16(text))).NumbersBesideText).ShouldBe(1);
    }

    private static int Found(string text) => PersonnummerScanner.Scan(
        PersonnummerTextNormalizer.Normalize(text, PersonnummerGapProfile.ExtractedDocumentText)).Count;
}
