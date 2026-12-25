using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Parsing.DocxRevisionMarkup;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2465: a Word CV is read as it looks. A text box that Word writes twice is read once (#1801), a non-breaking
/// hyphen is a hyphen (#1802), and run content outside a paragraph ends its own line (#1806). The personnummer scan also
/// reads across a text box that a tracked change removes or adds (#1821), and loses no number it found before.
/// </summary>
public class DocxWordShapesTests
{
    private const string Hyphen = "<w:r><w:noBreakHyphen/></w:r>";

    // ---- The scan keeps what it found ----------------------------------------------------

    /// <summary>Forms the scan flagged before #2465, each through one reading alone.</summary>
    private static readonly Dictionary<string, string> FlaggedBefore = new(StringComparer.Ordinal)
    {
        ["loose insertion, then a paragraph"] = Ins(Kept("811218-")) + Para(Kept("9876")),
        ["loose deletion, then a paragraph"] = Del(DelText("811218-")) + Para(Kept("9876")),
        ["loose deletion and insertion, then a paragraph"] = Del(DelText("8112")) + Ins(Kept("x")) + Para(Kept("18-9876")),
        ["loose insertion and deletion, then a paragraph"] = Ins(Kept("8112")) + Del(DelText("x")) + Para(Kept("18-9876")),
        ["two loose insertions"] = Ins(Kept("811218-")) + Ins(Kept("9876")) + Para(Kept("Rad")),
        ["deleted mark, loose deletion, then a paragraph"] =
            MarkedPara(DeletedMark, Kept("8112")) + Del(DelText("x")) + Para(Kept("18-9876")),
        ["loose insertion, an empty paragraph, then a paragraph"] = Ins(Kept("811218-")) + "<w:p/>" + Para(Kept("9876")),
        ["deleted mark, an empty paragraph, then a paragraph"] =
            MarkedPara(DeletedMark, Kept("8112")) + "<w:p/>" + Para(Kept("18-9876")),
        ["deleted number with a spaced hyphen"] = Para(Del(DelText("811218 "), Hyphen, DelText(" 9876"))),
        ["deleted number with three hyphens"] =
            Para(Del(DelText("1981"), Hyphen, DelText("12"), Hyphen, DelText("18"), Hyphen, DelText("9876"))),
        ["kept number with a spaced hyphen"] = Para(Kept("811218 "), Hyphen, Kept(" 9876")),
        ["kept number with three hyphens"] =
            Para(Kept("1981"), Hyphen, Kept("12"), Hyphen, Kept("18"), Hyphen, Kept("9876")),
        ["three hyphens over a deleted mark"] =
            MarkedPara(DeletedMark, Kept("1981"), Hyphen, Kept("12"), Hyphen, Kept("18")) + Para(Hyphen, Kept("9876")),
        ["a deleted text box inside the fallback's number"] =
            Para(Alternate(Kept("y"), Kept("811218-") + Del(TextBoxRun(Para(Kept("x")))) + Kept("9876"))),
        ["both inline branches, then an empty inner block"] =
            Para(Alternate(Kept("Nr 8112") + Alternate("<w:r/>", "<w:r/>"), Kept("Nr 8112") + Alternate("<w:r/>", "<w:r/>")),
                Kept("18-9876")),
        ["both inline branches, then the rest"] = Para(Alternate(Kept("Nr 8112"), Kept("Nr 8112")), Kept("18-9876")),
        ["the number only in the fallback"] =
            Para(Alternate(TextBoxRun(Para(Kept("Kontakt"))), TextBoxRun(Para(Kept(Pnr))))),
        ["the number only in the fallback, deleted"] =
            Para(Alternate(TextBoxRun(Para(Kept("Kontakt"))), TextBoxRun(Para(Del(DelText(Pnr)))))),
        ["the number only in the inner fallback"] =
            Para(Alternate(TextBoxRun(Para(Alternate(Kept("Kontakt"), Kept(Pnr)))), TextBoxRun(Para(Kept("Kontakt"))))),
        ["a letter before the number in both inline branches"] =
            Para(Alternate(Kept("x" + Pnr), Kept("x" + Pnr)), Kept(" 070")),
        ["a picture between digits, with a fallback that is empty"] =
            Para(Kept(Pnr), "<w:r>" + Alternate("<w:drawing><wp:inline/></w:drawing>", "<w:bookmarkEnd w:id=\"0\"/>") + "</w:r>",
                Kept("070")),
        ["deleted mark, then a deleted text box before digits"] =
            MarkedPara(DeletedMark, Kept("8112")) + Para(Kept("18-9876"), Del(TextBoxRun(Para(Kept("x")))), Kept("070-1")),
        ["half the number in each branch, then deleted text before a digit"] =
            Para(Alternate(Kept("811218"), Kept("-9876")), Del(Kept("1")), Kept("5")),
    };

    public static TheoryData<string> FormsFlaggedBefore() => [.. FlaggedBefore.Keys];

    [Theory]
    [MemberData(nameof(FormsFlaggedBefore))]
    public void Extract_DocxFormTheScanFlagged_IsStillFlagged(string form) =>
        FlagCount(Extract(FlaggedBefore[form])).ShouldBeGreaterThanOrEqualTo(1);

    // ---- #1801: one branch of mc:AlternateContent ----------------------------------------

    [Fact]
    public void Extract_DocxTextBoxAsWordWritesIt_IsReadOnce()
    {
        var result = Extract(Para(Kept("Anna"), Box(Pnr), Kept("Andersson")));

        result.RawText.ShouldBe("Anna\n811218-9876\nAndersson");
        result.RevisionText.ShouldBeEmpty();
        FlagCount(result).ShouldBe(1);
    }

    [Fact]
    public void Extract_DocxTextBoxInAHeader_IsReadOnce()
    {
        var result = Extract(Para(Kept("Anna")), DocxStoryFixture.Part("header", Para(Box(Pnr))));

        result.AuxiliaryText.ShouldBe(Pnr);
        FlagCount(result).ShouldBe(1);
    }

    public static TheoryData<string, string, string> BranchChoices() => new()
    {
        // Word writes an emoji as an element no reader here knows, and the character itself in the fallback.
        { "text only in the fallback", Alternate("<w16se:symEx xmlns:w16se=\"urn:example\"/>", Kept("Kontakt")), "Anna Kontakt B" },
        { "a picture as the fallback", Alternate(Kept("Kontakt"), Picture), "Anna Kontakt B" },
        { "a picture, then text", Alternate(Picture, Kept("Kontakt")), "Anna Kontakt B" },
        { "a picture in both", Alternate(Picture, Picture), "Anna  B" },
        { "a choice alone", "<mc:AlternateContent><mc:Choice Requires=\"wps\">" + Kept("Kontakt") + "</mc:Choice></mc:AlternateContent>", "Anna Kontakt B" },
        { "two choices", "<mc:AlternateContent><mc:Choice Requires=\"a\">" + Kept("Kontakt") + "</mc:Choice><mc:Choice Requires=\"b\">" +
            Kept("Annat") + "</mc:Choice></mc:AlternateContent>", "Anna Kontakt B" },
        { "blank text, then text", Alternate(Kept(" "), Kept("Kontakt")), "Anna Kontakt B" },
        { "an empty text box, then text", Alternate(TextBoxRun("<w:p></w:p>"), Kept("Kontakt")), "Anna Kontakt B" },
        { "a block inside a block", Alternate(Kept("Kon") + Alternate(Kept("takt"), Kept("takt")), Kept("Kontakt")), "Anna Kontakt B" },
        { "a block that holds only a block", Alternate(Alternate(Kept("Kontakt"), Kept("Annat")), Kept("Annat")), "Anna Kontakt B" },
        { "a block inside the fallback", Alternate(Picture, Kept("Kon") + Alternate(Picture, Kept("takt"))), "Anna Kontakt B" },
    };

    [Theory]
    [MemberData(nameof(BranchChoices))]
    public void Extract_DocxAlternateContent_ReadsTheFirstBranchThatHoldsText(string shape, string block, string rawText)
    {
        shape.ShouldNotBeEmpty();

        Extract(Para(Kept("Anna "), block, Kept(" B"))).RawText.ShouldBe(rawText);
    }

    [Fact]
    public void Extract_DocxInlineAlternateContentInsideAWord_AddsNoSpace() =>
        Extract(Para(Kept("C"), Alternate(Kept("#"), Kept("#")), Kept("."))).RawText.ShouldBe("C#.");

    [Fact]
    public void Extract_DocxEmptyTextBoxInBothBranches_YieldsOneBlankLine() =>
        Extract(Para(Kept("Anna")) + Para(Alternate(TextBoxRun("<w:p></w:p>"), TextBoxRun("<w:p></w:p>")), Kept("B")))
            .RawText.ShouldBe("Anna\n\nB");

    [Fact]
    public void Extract_DocxNumberOnlyInTheFallback_IsFlaggedButNotInRawText()
    {
        var result = Extract(FlaggedBefore["the number only in the fallback"]);

        result.RawText.ShouldBe("Kontakt");
        result.RevisionText.ShouldBe(Pnr);
        FlagCount(result).ShouldBe(1);
    }

    [Fact]
    public void Extract_DocxFallbackSpelledWithAnEndTagAndNoContent_KeepsWhatTheChoiceGave() =>
        Extract(Para(Kept("Anna"), "<w:r>" + Alternate(Picture, "") + "</w:r>", Kept("B"))).RawText.ShouldBe("Anna B");

    // ---- #1802: the non-breaking hyphen ---------------------------------------------------

    public static TheoryData<string, string, string> Hyphens() => new()
    {
        { "a period", Kept("2019") + Hyphen + Kept("2021"), "2019-2021" },
        { "a phone number", Kept("070") + Hyphen + Kept("123 45 67"), "070-123 45 67" },
        { "a word", Kept("e") + Hyphen + Kept("handel"), "e-handel" },
        { "a run that Word writes", "<w:r><w:t>2019</w:t></w:r><w:r><w:noBreakHyphen/><w:t>2021</w:t></w:r>", "2019-2021" },
        { "inside a deletion", Kept("a") + Del(DelText("b"), Hyphen) + Kept("c"), "ac" },
        { "an optional hyphen", Kept("system") + "<w:r><w:softHyphen/></w:r>" + Kept("utvecklare"), "systemutvecklare" },
    };

    [Theory]
    [MemberData(nameof(Hyphens))]
    public void Extract_DocxHyphenElement_ReadsAsItLooks(string shape, string runs, string rawText)
    {
        shape.ShouldNotBeEmpty();

        var result = Extract(Para(runs));

        result.RawText.ShouldBe(rawText);
        FlagCount(result).ShouldBe(0);
    }

    [Fact]
    public void Extract_DocxPersonnummerAroundAnOptionalHyphen_IsFlaggedOnce() =>
        FlagCount(Extract(Para(Kept("811218"), "<w:r><w:softHyphen/></w:r>", Kept("9876")))).ShouldBe(1);

    // ---- #1806: run content outside a paragraph --------------------------------------------

    public static TheoryData<string, string, string> LooseContent() => new()
    {
        { "an insertion in the body", Ins(Kept(Pnr)) + Para(Kept("070-123 45 67")), "811218-9876\n070-123 45 67" },
        { "a move in the body", MovedTo(Kept(Pnr)) + Para(Kept("070-123 45 67")), "811218-9876\n070-123 45 67" },
        { "between two paragraphs", Para(Kept("Anna")) + Ins(Kept(Pnr)) + Para(Kept("070")), "Anna\n811218-9876\n070" },
        { "before an empty paragraph with an end tag", Ins(Kept(Pnr)) + "<w:p></w:p>" + Para(Kept("070")), "811218-9876\n\n070" },
        { "in a content control", "<w:sdt><w:sdtContent>" + Ins(Kept(Pnr)) + "</w:sdtContent></w:sdt>" + Para(Kept("070")), "811218-9876\n070" },
        { "in a table cell", "<w:tbl><w:tr><w:tc>" + Ins(Kept(Pnr)) + "</w:tc><w:tc>" + Ins(Kept("070")) + "</w:tc></w:tr></w:tbl>",
            "811218-9876\n070" },
        { "last in a table, before more of it", "<w:tbl><w:tr><w:tc>" + Ins(Kept(Pnr)) + "</w:tc></w:tr></w:tbl>" + Ins(Kept("070")),
            "811218-9876\n070" },
        { "before a table", Ins(Kept(Pnr)) + "<w:tbl><w:tr><w:tc>" + Ins(Kept("070")) + "</w:tc></w:tr></w:tbl>", "811218-9876\n070" },
        { "before a block whose choice is an empty paragraph", Ins(Kept(Pnr)) + Alternate("<w:p></w:p>", Para(Kept("070"))),
            "811218-9876\n070" },
        { "last in a text box", Para(TextBoxRun(Para(Kept("Ruta")), Ins(Kept(Pnr))), Kept("070")), "Ruta\n811218-9876\n070" },
        { "last in a text box, then a shape", Para("<w:r><w:pict><v:shape><v:textbox><w:txbxContent>" + Ins("<w:r><w:pict/></w:r>", Kept(Pnr)) +
            "</w:txbxContent></v:textbox></v:shape><v:shape/></w:pict></w:r>", Kept("070")), "811218-9876\n070" },
    };

    [Theory]
    [MemberData(nameof(LooseContent))]
    public void Extract_DocxRunContentOutsideAParagraph_EndsItsLine(string shape, string body, string rawText)
    {
        shape.ShouldNotBeEmpty();

        var result = Extract(body);

        result.RawText.ShouldBe(rawText);
        FlagCount(result).ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public void Extract_DocxDeletedRunContentOutsideAParagraph_IsFlaggedBeforeDigits()
    {
        var result = Extract(Del(DelText(Pnr)) + Para(Kept("0701234567")));

        result.RawText.ShouldBe("0701234567");
        FlagCount(result).ShouldBe(1);
    }

    [Fact]
    public void Extract_DocxDeletedMarkBeforeAParagraph_IsNoLooseLine() =>
        Extract(MarkedPara(DeletedMark, Kept("Anna")) + Para(Kept("Andersson"))).RawText.ShouldBe("Anna Andersson");

    // ---- #1821: a number split around a text box that a change removes or adds -----------

    public static TheoryData<string, string> TrackedTextBoxes() => new()
    {
        { "deleted", Para(Kept("8112"), Del(TextBoxRun(Para(Kept("x")), Para(Kept("y")))), Kept("18-9876")) },
        { "inserted", Para(Kept("8112"), Ins(TextBoxRun(Para(Kept("x")), Para(Kept("y")))), Kept("18-9876")) },
        { "inserted, at the hyphen", Para(Kept("811218-"), Ins(TextBoxRun(Para(Kept("x")))), Kept("9876")) },
    };

    [Theory]
    [MemberData(nameof(TrackedTextBoxes))]
    public void Extract_DocxPersonnummerSplitAroundATrackedTextBox_IsFlagged(string change, string body)
    {
        change.ShouldNotBeEmpty();

        FlagCount(Extract(body)).ShouldBe(1);
    }

    // ---------------------------------------------------------------------------------------

    private const string Picture = "<w:r><w:drawing><wp:inline/></w:drawing></w:r>";

    /// <summary>Two branches, as content of a paragraph or of a run.</summary>
    private static string Alternate(string choice, string fallback) =>
        "<mc:AlternateContent><mc:Choice Requires=\"wps\">" + choice + "</mc:Choice><mc:Fallback>" + fallback +
        "</mc:Fallback></mc:AlternateContent>";

    /// <summary>
    /// A text box as Word 16 writes it (measured 2026-12-25): the same content anchored as DrawingML and floating as VML.
    /// </summary>
    private static string Box(string text)
    {
        var content = "<w:txbxContent>" + Para(Kept(text)) + "</w:txbxContent>";
        return "<w:r>" + Alternate(
            "<w:drawing><wp:anchor><a:graphic><a:graphicData uri=\"urn:example\"><wps:wsp><wps:txbx>" + content +
            "</wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:anchor></w:drawing>",
            "<w:pict><v:shapetype/><v:shape style=\"position:absolute;mso-position-horizontal:absolute\"><v:textbox>" + content +
            "</v:textbox></v:shape></w:pict>") + "</w:r>";
    }

    private static CvExtractionResult Extract(string bodyXml, params (string Story, string PartXml)[] parts) =>
        PdfPigOpenXmlCvTextExtractor.Extract(DocxStoryFixture.Build(bodyXml, parts), CvFileKind.Docx, CancellationToken.None);

    private static int FlagCount(CvExtractionResult result) =>
        PersonnummerScanner.Scan(PersonnummerTextNormalizer.Normalize(
            result.ScanText, PersonnummerGapProfile.ExtractedDocumentText)).Count;
}
