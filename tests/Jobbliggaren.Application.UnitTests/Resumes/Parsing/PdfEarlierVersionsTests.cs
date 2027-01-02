using System.Diagnostics;
using System.Globalization;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: the versions of a PDF before its last one are scanned for a personnummer, within limits. Every file is
/// written here by hand.
/// <para>They are read within a time, so no other test of this project runs beside them.</para>
/// </summary>
[Collection("CvReaderProcess")]
public class PdfEarlierVersionsTests
{
    // Ten digits, as many as a personnummer has. It is not one.
    private const string Number = "7000000001";

    private static readonly string Letters = new('a', 60);

    private static PositionedPdf Cv(params string[] lines)
    {
        var pdf = new PositionedPdf().Line(40, "Anna Andersson");
        foreach (var line in lines)
            pdf.Line(40, line);
        return pdf;
    }

    private static string Page(string text) => Stream($"BT /F1 11 Tf 40 700 Td ({text}) Tj ET");

    private static string Stream(string content, string entries = "") =>
        $"<</Length {content.Length}{entries}>>\nstream\n{content}\nendstream";

    private const string TheEnd = "startxref\n";

    // Where the last table of the file stands.
    private static string PlaceOfTable(string file) =>
        file[(file.LastIndexOf(TheEnd, StringComparison.Ordinal) + TheEnd.Length)..].Split('\n')[0];

    // A table and nothing else. A word processor may end a file with one that is empty and says what the first one
    // said.
    private static byte[] TableAdded(byte[] before, string entries = "0 0\n", Func<string, string>? says = null)
    {
        var file = Encoding.Latin1.GetString(before);
        var place = PlaceOfTable(file);
        var trailer = file[(file.LastIndexOf("trailer\n<<", StringComparison.Ordinal) + "trailer\n<<".Length)..].Split(">>\n")[0];
        var last = says is null ? $"{trailer} /Prev {place}/XRefStm 9" : says($"{trailer}/Prev {place}");
        return Encoding.Latin1.GetBytes($"{file}xref\n{entries}trailer\n<<{last}>>\nstartxref\n{file.Length}\n%%EOF\n");
    }

    // A program saves a change: the objects that changed, a table of them, and an end mark of its own.
    private static byte[] Saved(byte[] before, params (int Number, string Body)[] changed)
    {
        var file = new StringBuilder(Encoding.Latin1.GetString(before));
        var table = PlaceOfTable(file.ToString());
        var places = new StringBuilder();
        foreach (var (number, body) in changed)
        {
            places.Append(CultureInfo.InvariantCulture, $"{number} 1\n{file.Length:D10} 00000 n \n");
            file.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        var xref = file.Length;
        file.Append(CultureInfo.InvariantCulture,
            $"xref\n{places}trailer\n<</Size 50/Root 1 0 R/Prev {table}>>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());
    }

    private static CvExtractionResult Read(byte[] file)
    {
        var read = PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Pdf, CancellationToken.None);
        read.Status.ShouldBe(CvExtractionStatus.Extracted);
        read.Unread.Pages.ShouldBeEmpty();
        return read;
    }

    private const int Content = 4;

    [Fact]
    public void ANumberThatWasTakenOffThePage_IsScanned_AndIsNoPartOfTheText()
    {
        var read = Read(Saved(Cv(Number).ToBytes(), (Content, Page("Anna Andersson"))));

        read.RawText.ShouldBe("Anna Andersson");
        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    [Fact]
    public void ANumberThatWasTakenOutOfAField_IsScanned()
    {
        var before = Cv();
        before.Annotation($"/Subtype/Widget/FT/Tx/T(a)/V({Number})");

        var read = Read(Saved(before.ToBytes(), (6, "<</Type/Annot/Subtype/Widget/Rect[40 600 240 620]/F 4/FT/Tx/T(a)/V()>>")));

        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    // It is on no page any more, so the user is told that it stands outside the text.
    [Fact]
    public void ANumberThatAPageShowedInAnotherWay_IsScanned()
    {
        var before = Cv().Content($"/Span <</ActualText({Number})>> BDC EMC");

        var read = Read(Saved(before.ToBytes(), (Content, Page("Anna Andersson"))));

        read.RevisionText.ShouldBeEmpty();
        read.NumbersBesideText.ShouldBe(Number);
    }

    [Fact]
    public void UpToTheLimit_EveryVersionIsRead_NotOnlyTheOneBeforeTheLast()
    {
        var file = Cv(Number).ToBytes();
        for (var version = 0; version < PdfEarlierVersions.MaxVersions; version++)
            file = Saved(file, (Content, Page("Anna Andersson")));

        var read = Read(file);

        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    // The oldest is the one that is left out. A number in one that was read is told.
    [Theory]
    [InlineData(0, "")]
    [InlineData(5, Number)]
    public void MoreVersionsThanAreRead_MakeTheFileOneThatIsNotReadInFull(int withTheNumber, string told)
    {
        var file = Cv(withTheNumber == 0 ? [Number] : []).ToBytes();
        for (var version = 1; version <= PdfEarlierVersions.MaxVersions + 1; version++)
            file = Saved(file, (Content, Page(version == withTheNumber ? Number : "Anna Andersson")));

        var read = Read(file);

        read.RawText.ShouldBe("Anna Andersson");
        read.NumbersBesideText.ShouldBe(told);
        read.Unread.HasOtherPart.ShouldBeTrue();
    }

    // No reader needs the end mark, and the format lets any blank stand between two words.
    [Theory]
    [InlineData("\n%%EOF\n", "\n")]
    [InlineData("4 0 obj\n", "4\n0\nobj\n")]
    [InlineData("4 0 obj\n", "4 0\tobj ")]
    public void AVersionIsFound_HoweverAProgramWroteIt(string usual, string written)
    {
        var first = Encoding.Latin1.GetString(Cv(Number).ToBytes());
        var both = Encoding.Latin1.GetString(Saved(Encoding.Latin1.GetBytes(first), (Content, Page("Anna Andersson"))));
        var (before, saved) = (both[..first.Length], both[first.Length..]);
        if (usual.Contains("EOF", StringComparison.Ordinal))
            before = before.Replace(usual, written, StringComparison.Ordinal);
        else
            saved = saved.Replace(usual, written, StringComparison.Ordinal);

        var file = Encoding.Latin1.GetBytes(before + saved);
        PdfEarlierVersions.Find(file).Ends.ShouldBe([before.TrimEnd().Length]);
        Extract(file).NumbersBesideText.ShouldBe(Number);
    }

    [Theory]
    [InlineData("startxref")]
    [InlineData("startxref 9")]
    [InlineData("startxref x")]
    [InlineData("s%s%%EO")]
    public void AFileThatEndsInTheMiddleOfAMark_HasNoEarlierVersion(string end) =>
        PdfEarlierVersions.Find(Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n" + end))
            .ShouldSatisfyAllConditions(found => found.Ends.ShouldBeEmpty(), found => found.HasLooseObjects.ShouldBeFalse());

    // The limit is for the earlier versions: what the last one costs is spent when they are read.
    [Fact]
    public void AFileWhoseOwnPagesDrawMuch_IsStillReadInItsEarlierVersions()
    {
        var drawing = Stream(string.Concat(Enumerable.Repeat("q Q\n", PdfEarlierVersions.MaxOperations / 5 * 3))
            + "BT /F1 11 Tf 40 700 Td (Anna Andersson) Tj ET");

        var read = Read(Saved(Cv(Number).ToBytes(), (Content, drawing)));

        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    // The limits hold for all versions together, so that many saves of a heavy page are not all read.
    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void PagesThatDrawMoreThanIsRead_MakeTheFileOneThatIsNotReadInFull(int versions, bool unread)
    {
        var drawing = Stream(string.Concat(Enumerable.Repeat("q Q\n", PdfEarlierVersions.MaxOperations / 5)) + "BT /F1 11 Tf 40 700 Td (Anna) Tj ET");
        var file = Cv().ToBytes();
        for (var version = 0; version < versions; version++)
            file = Saved(file, (Content, drawing));

        Read(Saved(file, (Content, Page("Anna Andersson")))).Unread.HasOtherPart.ShouldBe(unread);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void MoreTextBesideThePagesThanIsRead_MakesTheFileOneThatIsNotReadInFull(int versions, bool unread)
    {
        var pdf = Cv();
        pdf.Catalog("/Metadata " + pdf.Stream(new string('a', PdfEarlierVersions.MaxChars / 5 * 2)));
        var file = pdf.ToBytes();
        for (var version = 0; version < versions; version++)
            file = Saved(file, (Content, Page("Anna Andersson")));

        Read(file).Unread.HasOtherPart.ShouldBe(unread);
    }

    // What the character stands for in a text that is copied from the page.
    private static string StandsFor(char character, string text) =>
        "/CIDInit /ProcSet findresource begin begincmap\n1 begincodespacerange <00> <FF> endcodespacerange\n"
        + $"1 beginbfchar <{(int)character:X2}> <{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text))}> endbfchar\n"
        + "1 beginbfrange <30> <39> <0030> endbfrange\nendcmap end";

    private static readonly string FontWithAMap =
        $"<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding/FirstChar 32/LastChar 126/Widths[{string.Concat(Enumerable.Repeat("500 ", 95))}]"
        + "/FontDescriptor<</Type/FontDescriptor/FontName/Helvetica/Flags 32>>/ToUnicode 6 0 R>>";

    // A character of the font stands for a line end, so the lines of the text are not those of the page.
    [Fact]
    public void ANumberOnAPageThatCannotBeMeasured_IsScanned()
    {
        var before = Saved(Cv().ToBytes(), (6, Stream(StandsFor('b', "\n"))), (5, FontWithAMap), (Content, Page($"{Number}b2")));
        using (var document = PdfDocument.Open(before))
        {
            var page = document.GetPage(1);
            PdfPigOpenXmlCvTextExtractor.TryMeasure(page, ContentOrderTextExtractor.GetText(page)).ShouldBeNull("the premise");
        }

        var read = Read(Saved(before, (5, "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>"), (Content, Page("Anna Andersson"))));

        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    // One character of the font stands for 250.
    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void MoreTextOnThePagesThanIsRead_MakesTheFileOneThatIsNotReadInFull(int versions, bool unread)
    {
        const int each = 250;
        var letters = string.Concat(Enumerable.Repeat($"({new string('a', 40)}) Tj 0 -2 Td ", PdfEarlierVersions.MaxChars / 5 * 2 / each / 40));
        var file = Saved(
            Cv().ToBytes(),
            (6, Stream(StandsFor('a', new string('a', each)))),
            (5, FontWithAMap),
            (Content, Stream($"BT /F1 1 Tf 1 0 0 1 40 800 Tm {letters}ET")));
        for (var version = 1; version < versions; version++)
            file = Saved(file, (7, "<<>>"));

        Read(Saved(file, (5, "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>"), (Content, Page("Anna Andersson"))))
            .Unread.HasOtherPart.ShouldBe(unread);
    }

    [Theory]
    [InlineData(PdfEarlierVersions.MaxPages, false)]
    [InlineData(PdfEarlierVersions.MaxPages + 1, true)]
    public void MorePagesThanAreRead_MakeTheFileOneThatIsNotReadInFull(int pages, bool unread)
    {
        static string Pages(int count) =>
            $"<</Type/Pages/Kids[{string.Concat(Enumerable.Repeat("3 0 R ", count))}]/Count {count}>>";
        var file = Saved(Cv().ToBytes(), (2, Pages(pages - 1)));

        Read(Saved(file, (2, Pages(1)))).Unread.HasOtherPart.ShouldBe(unread);
    }

    // Each version takes in the ones before it.
    [Theory]
    [InlineData(-10_000, false)]
    [InlineData(0, true)]
    public void MoreBytesThanAreRead_MakeTheFileOneThatIsNotReadInFull(int more, bool unread)
    {
        var pdf = Cv();
        pdf.Stream(new string('0', (int)PdfEarlierVersions.MaxBytes / 5 + more));
        var file = pdf.ToBytes();
        for (var version = 0; version < 5; version++)
            file = Saved(file, (Content, Page("Anna Andersson")));

        Read(file).Unread.HasOtherPart.ShouldBe(unread);
    }

    [Fact]
    public void AFileSavedOnce_HasNoEarlierVersion()
    {
        PdfEarlierVersions.Find(Cv(Number).ToBytes()).Ends.ShouldBeEmpty();
        PdfEarlierVersions.Find([]).Ends.ShouldBeEmpty();
        Read(Cv().ToBytes()).Unread.HasOtherPart.ShouldBeFalse();
    }

    [Fact]
    public void AFileThatEndsWithASecondEmptyTable_IsOneVersion_AndSoIsWhatIsAddedToIt()
    {
        var word = TableAdded(Cv(Number).Properties("/Title(CV)").ToBytes());
        PdfEarlierVersions.Find(word).Ends.ShouldBeEmpty();
        Extract(word).Unread.HasOtherPart.ShouldBeFalse();

        var saved = Saved(word, (Content, Page("Anna Andersson")));

        PdfEarlierVersions.Find(saved).Ends.Count.ShouldBe(1);
        var read = Read(saved);
        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    // The properties are still in the file, and nothing leads to them any more.
    [Fact]
    public void ATableThatTakesThePropertiesAway_LeavesAVersionThatHasThem()
    {
        var read = Read(TableAdded(
            Cv().Properties($"/Title({Number})").ToBytes(), says: before => before.Replace("/Info 6 0 R", string.Empty, StringComparison.Ordinal)));

        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    [Theory]
    [InlineData("0 0\n", "/Root 1 0 R", "/Root 7 0 R")]
    [InlineData("0 0\n", "/Info 6 0 R", "/Info 7 0 R")]
    [InlineData("0 0\n", "/Prev ", "/Prev 1")]
    [InlineData("0 0\n", ">", "/Encrypt 7 0 R")]
    [InlineData("6 1\n0000000000 00001 f \n", ">", "")]
    [InlineData("", ">", "")]
    public void ATableThatSaysSomethingElse_FollowsAVersion(string entries, string said, string says)
    {
        var first = Cv().Properties("/Title(CV)").ToBytes();

        PdfEarlierVersions.Find(TableAdded(first, entries, before => (before + ">").Replace(said, says, StringComparison.Ordinal).TrimEnd('>')))
            .Ends.ShouldBe([first.Length - 1]);
    }

    // The first version and the last one show the first copy of the page. The one between them shows the number, and
    // only a table of its own leads away from it.
    [Fact]
    public void WhatATableOfItsOwnLeadsAwayFrom_IsScanned()
    {
        var first = Cv().ToBytes();
        var at = Encoding.Latin1.GetString(first).IndexOf("4 0 obj", StringComparison.Ordinal);
        var saved = Saved(first, (Content, Page(Number)));
        Extract(saved).RawText.ShouldBe(Number, "the premise");

        var read = Extract(TableAdded(saved, $"4 1\n{at:D10} 00000 n \n", before => before));

        read.RawText.ShouldBe("Anna Andersson");
        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    // The change was cut off, or its end mark says nothing of a table. No table lists it, so no version shows it.
    [Theory]
    [InlineData("", "", true)]
    [InlineData("%%EOF\n", "", true)]
    [InlineData("%%EOF\n", "saved again", true)]
    [InlineData("", "a file without any table", false)]
    public void WhatWasAddedWithoutATable_MakesTheFileOneThatIsNotReadInFull(string end, string then, bool loose)
    {
        var file = Encoding.Latin1.GetString(Cv().ToBytes());
        if (then == "a file without any table")
            file = file[..file.IndexOf(TheEnd, StringComparison.Ordinal)];
        var added = Encoding.Latin1.GetBytes($"{file}7 0 obj\n({Number})\nendobj\n{end}");
        if (then == "saved again")
            added = Saved(added, (Content, Page("Anna Andersson")));

        PdfEarlierVersions.Find(added).HasLooseObjects.ShouldBe(loose);
        Read(added).Unread.HasOtherPart.ShouldBe(loose);
    }

    // It says how long it is, and that is where its second mark ends. A program that writes the file anew may leave
    // what it says as it was.
    [Theory]
    [InlineData("/Linearized 1/L ", 0, 1)]
    [InlineData("/Linearized 1/L ", 1, 1)]
    [InlineData("/Linearized 1/L ", 12, 2)]
    [InlineData("/Linearized 1/L ", 4000, 2)]
    [InlineData("/Title(a)/L ", 0, 2)]
    public void AFileMadeToBeReadOverTheWeb_IsOneVersionAfterItsFirstEndMark(string start, int past, int versions)
    {
        string File(int length) =>
            $"%PDF-1.7\n9 0 obj\n<<{start}{length:D5}>>\nendobj\n%%EOF\n1 0 obj\n<<>>\nendobj\n%%EOF\n";
        var file = File(File(0).Length - 1 + past) + "1 0 obj\n<<>>\nendobj\n%%EOF\n";

        PdfEarlierVersions.Find(Encoding.Latin1.GetBytes(file)).Ends.Count.ShouldBe(versions);
    }

    // The objects of the first page, a table of them that states no place, and then the rest of the file with its own.
    private static string MadeForTheWeb(string page)
    {
        var file = string.Empty;
        // Every place has the same width, so the second time they are right.
        for (var time = 0; time < 2; time++)
            file = Written(file);
        return file;

        string Written(string before)
        {
            int At(string what) => Math.Max(0, before.IndexOf(what, StringComparison.Ordinal));
            string Entry(int number) => $"{At($"\n{number} 0 obj") + 1:D10} 00000 n \n";
            return "%PDF-1.7\n"
                + $"6 0 obj\n<</Linearized 1/L {before.Length:D10}/H[0 0]/O 3/E 0/N 1/T {At("xref\n0 1"):D10}>>\nendobj\n"
                + $"xref\n1 1\n{Entry(1)}3 4\n{Entry(3)}{Entry(4)}{Entry(5)}{Entry(6)}"
                + $"trailer\n<</Size 7/Root 1 0 R/Prev {At("xref\n0 1"):D10}>>\nstartxref\n0\n%%EOF\n"
                + "1 0 obj\n<</Type/Catalog/Pages 2 0 R>>\nendobj\n"
                + "3 0 obj\n<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>\nendobj\n"
                + $"4 0 obj\n{page}\nendobj\n"
                + "5 0 obj\n<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>\nendobj\n"
                + "2 0 obj\n<</Type/Pages/Kids[3 0 R]/Count 1>>\nendobj\n"
                + $"xref\n0 1\n0000000000 65535 f \n2 1\n{Entry(2)}trailer\n<</Size 7>>\nstartxref\n{At("xref\n1 1")}\n%%EOF\n";
        }
    }

    // The table for its first page has an end mark of its own, and that is no version.
    [Theory]
    [InlineData("as it was made")]
    [InlineData("without its last line break")]
    [InlineData("after something else")]
    public void AFileMadeToBeReadOverTheWeb_IsReadInFull(string how)
    {
        var file = MadeForTheWeb(Page("Anna Andersson"));
        file = how switch
        {
            "without its last line break" => file[..^1],
            "after something else" => "\n\n" + file,
            _ => file,
        };

        var read = Read(Encoding.Latin1.GetBytes(file));

        read.RawText.ShouldBe("Anna Andersson");
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    [Fact]
    public void ANumberThatWasTakenOutOfAFileMadeToBeReadOverTheWeb_IsScanned()
    {
        var read = Read(Saved(Encoding.Latin1.GetBytes(MadeForTheWeb(Page(Number))), (Content, Page("Anna Andersson"))));

        read.RawText.ShouldBe("Anna Andersson");
        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    // As most programs write a file today: its small objects packed together, and its table a stream.
    [Fact]
    public void ANumberThatWasTakenOutOfAPackedFile_IsScanned()
    {
        string[] packed = ["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>"];
        var index = string.Join(' ', packed.Select((_, i) => $"{i + 1} {packed.Take(i).Sum(item => item.Length + 1)}")) + " ";
        string[] objects =
        [
            Page(Number),
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            Stream(index + string.Join(' ', packed), $"/Type/ObjStm/N 3/First {index.Length}"),
        ];
        var file = "%PDF-1.7\n";
        var places = new List<int>();
        foreach (var body in objects)
        {
            places.Add(file.Length);
            file += $"{places.Count + 3} 0 obj\n{body}\nendobj\n";
        }

        places.Add(file.Length);
        // What kind it is, its place or the object that holds it, and its number there.
        string[] table = ["000000FF", "02000600", "02000601", "02000602", .. places.Select(place => $"01{place:X4}00")];
        var hex = string.Concat(table) + ">";
        file += $"7 0 obj\n{Stream(hex, "/Type/XRef/W[1 2 1]/Size 8/Root 1 0 R/Filter/ASCIIHexDecode")}\nendobj\nstartxref\n{places[^1]}\n%%EOF\n";
        Extract(Encoding.Latin1.GetBytes(file)).RawText.ShouldBe(Number, "the premise");

        var read = Read(Saved(Encoding.Latin1.GetBytes(file), (Content, Page("Anna Andersson"))));

        read.RawText.ShouldBe("Anna Andersson");
        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeFalse();
    }

    // The reader has a time of its own, and a CV that takes longer is not read at all. The layout is read after this.
    [Theory]
    [InlineData(0, false)]
    [InlineData(5, true)]
    [InlineData(12, true)]
    public void AFileThatHasTakenLong_IsNotReadInItsEarlierVersions(int seconds, bool unread)
    {
        var started = Stopwatch.GetTimestamp() - seconds * Stopwatch.Frequency;

        PdfEarlierVersions.Read(Saved(Cv(Number).ToBytes(), (Content, Page("Anna Andersson"))), [], started, CancellationToken.None)
            .ShouldBe(new PdfEarlierVersions.Reading(unread ? string.Empty : Number, unread));
        PdfEarlierVersions.Read(Cv().ToBytes(), [], started, CancellationToken.None).HasUnreadPart
            .ShouldBeFalse("a file saved once has nothing to read");
    }

    [Fact]
    public void AReadingThatIsGivenUp_IsNoFileThatIsNotReadInFull() =>
        Should.Throw<OperationCanceledException>(() => PdfEarlierVersions.Read(
            Saved(Cv(Number).ToBytes(), (Content, Page("Anna Andersson"))), [], Stopwatch.GetTimestamp(), new CancellationToken(canceled: true)));

    // The parenthesis is open where the line is full, so the text goes on.
    [Fact]
    public void ANumberThatGoesOnOnTheNextLine_IsScanned()
    {
        var before = Cv("Ansvarade i registret hos exempelbolaget (personnummer 811218-", "9876)");
        Found(Extract(before.ToBytes())).ShouldBe(1, "the premise: the last version of a file is read so");

        Found(Read(Saved(before.ToBytes(), (Content, Page("Anna Andersson"))))).ShouldBe(1);
    }

    // The two halves stand below each other on the page, and another line stands between them in the file.
    [Fact]
    public void ANumberThatGoesOnOnTheNextLineOfThePage_IsScanned()
    {
        static string At(int y, string text) => $"BT /F1 11 Tf 1 0 0 1 40 {y} Tm ({text}) Tj ET\n";
        var page = At(752, @"Ansvarade i registret hos exempelbolaget \(personnummer 811218-") + At(724, "Plockade varor") + At(738, @"9876\)");
        var before = Saved(Cv().ToBytes(), (Content, Stream(page)));
        Extract(before).RawText.ShouldBe(
            "Ansvarade i registret hos exempelbolaget (personnummer 811218- 9876)\nPlockade varor", "the premise: the last version of a file is read so");

        Found(Read(Saved(before, (Content, Page("Anna Andersson"))))).ShouldBe(1);
    }

    private static CvExtractionResult Extract(byte[] file) =>
        PdfPigOpenXmlCvTextExtractor.Extract(file, CvFileKind.Pdf, CancellationToken.None);

    private static int Found(CvExtractionResult read) => CvPersonnummerScan.Find(read, CvFileKind.Pdf).Matches.Count;

    // Nothing says whether it was blank or could not be read.
    [Fact]
    public void AnEarlierVersionThatShowsNothing_MakesTheFileOneThatIsNotReadInFull() =>
        Read(Saved(new PositionedPdf().ToBytes(), (Content, Page("Anna Andersson")))).Unread.HasOtherPart.ShouldBeTrue();

    [Fact]
    public void ADrawnStampInAnEarlierVersion_MakesTheFileOneThatIsNotReadInFull()
    {
        var before = Cv();
        before.Annotation("/Subtype/Stamp/AP<</N " + before.Stream(
            $"BT /F1 11 Tf 2 4 Td ({Number}) Tj ET", "/Type/XObject/Subtype/Form/BBox[0 0 200 20]/Resources<</Font<</F1 5 0 R>>>>") + ">>");

        Read(Saved(before.ToBytes(), (7, "<<>>"))).Unread.HasOtherPart.ShouldBeTrue();
    }

    [Fact]
    public void AnUnreadPageInTheLastVersion_IsReported_WhateverAnEarlierOneHolds()
    {
        var read = Extract(Saved(
            Cv(Number).ToBytes(),
            (2, "<</Type/Pages/Kids[3 0 R 8 0 R]/Count 2>>"),
            (Content, Page("Anna Andersson")),
            (6, Picture),
            (7, Stream("q 595 0 0 842 0 0 cm /I Do Q\n")),
            (8, "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 7 0 R/Resources<</XObject<</I 6 0 R>>>>>>")));

        read.Status.ShouldBe(CvExtractionStatus.Extracted);
        read.Unread.Pages.ShouldBe([2]);
        read.NumbersBesideText.ShouldBeEmpty("the original is not kept, so the earlier version is not read");
    }

    private static readonly string Picture =
        Stream("\u0080", "/Type/XObject/Subtype/Image/Width 1/Height 1/ColorSpace/DeviceGray/BitsPerComponent 8");

    [Fact]
    public void AVersionThatCannotBeRead_MakesTheFileOneThatIsNotReadInFull()
    {
        var whole = Encoding.Latin1.GetString(Cv().ToBytes());

        var read = Read(Encoding.Latin1.GetBytes("%PDF-1.7\n%%EOF\n" + whole));

        read.RawText.ShouldBe("Anna Andersson");
        read.Unread.HasOtherPart.ShouldBeTrue();
    }

    // A number on a page that was read is told also when an exception ends the reading after it.
    [Fact]
    public void ANumberInTheNewestEarlierVersion_IsTold_WhenAnOlderOneCannotBeRead()
    {
        var before = Encoding.Latin1.GetBytes("%PDF-1.7\n%%EOF\n" + Encoding.Latin1.GetString(Cv(Number).ToBytes()));
        var file = Saved(before, (Content, Page("Anna Andersson")));
        PdfEarlierVersions.Find(file).Ends.Count.ShouldBe(2);

        var read = Read(file);

        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeTrue();
    }

    [Fact]
    public void ANumberOnAPageBeforeOneThatCannotBeRead_IsTold()
    {
        var before = Saved(
            Cv(Number).ToBytes(),
            (2, "<</Type/Pages/Kids[3 0 R 8 0 R]/Count 2>>"),
            (8, "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 99 0 R>>"));
        using (var document = PdfDocument.Open(before))
            Should.Throw<Exception>(() => document.GetPage(2), "the premise");

        var read = Read(Saved(before, (2, "<</Type/Pages/Kids[3 0 R]/Count 1>>"), (Content, Page("Anna Andersson"))));

        read.NumbersBesideText.ShouldBe(Number);
        read.Unread.HasOtherPart.ShouldBeTrue();
    }

    // A scan is a picture. A program that reads it adds the text to the page, and the picture stays.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AScannedPageInAnEarlierVersion_IsRead_WhenThePageStillShowsIt(bool stillShown, bool unread)
    {
        const string picture = "q 595 0 0 842 0 0 cm /I Do Q\n";
        var scanned = Saved(
            Cv().ToBytes(),
            (3, "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R"
                + "/Resources<</Font<</F1 5 0 R>>/XObject<</I 6 0 R>>>>>>"),
            (Content, Stream(picture)),
            (6, Picture));
        var text = string.Concat(Enumerable.Range(0, 5).Select(line => $"BT /F1 11 Tf 40 {700 - line * 14} Td ({Letters}) Tj ET\n"));

        var read = Read(Saved(scanned, (Content, Stream((stillShown ? picture : string.Empty) + text))));

        read.Unread.HasOtherPart.ShouldBe(unread);
    }
}
