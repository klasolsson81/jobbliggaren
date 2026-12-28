using Jobbliggaren.QA.Corpus.Layout.Generation;

namespace Jobbliggaren.QA.Corpus.Layout;

/// <summary>
/// One authored CV document and everything the report needs to describe it HONESTLY.
///
/// <para><see cref="Mechanic"/> is the name that appears in the report, and it names a MECHANISM,
/// never a vendor. No genuine Canva, Word, InDesign, LaTeX or Europass export was run through the
/// extractor in any of this work, so a vendor-named case would assert something nobody measured.
/// <see cref="CtoClass"/> records which of the six CTO-named classes the case answers, and whether
/// it answers it fully or partially.</para>
///
/// <para><see cref="OneVariableStepFrom"/> is printed so no reader can mistake a two-variable
/// comparison for an isolation: the DOCX arms form a chain, and comparing the first to the last
/// moves both the blank-paragraph serialization AND the header-line order.</para>
///
/// <para><see cref="SpikeMeasuredExtractSegment"/> is per-SECTION provenance. The 2026-07-26 spike
/// measured extraction and segmentation only — it produced no gate verdict, no promote boolean and
/// no delta on a promoted CV. So it can vouch for the extraction columns of some rows and for
/// nothing else, and the report says exactly that rather than implying whole-row provenance.</para>
/// </summary>
public sealed record LayoutCase(
    string Id,
    string Mechanic,
    string CtoClass,
    string Container,
    string FileName,
    string ContentType,
    Func<CvModel, byte[]> Render,
    CvModel Model,
    Action<ByteProofContext> ProveBytes,
    string ByteProofDescription,
    bool SpikeMeasuredExtractSegment,
    string? OneVariableStepFrom = null,

    /// <summary>The project heading this case ACTUALLY renders, or null if it renders none.
    /// Pin P7 and the contamination sweep both measure against this rather than against a heading
    /// constant: an earlier revision measured every case against the UNKNOWN heading, so the
    /// paired control — which renders the KNOWN one — read "no" unconditionally and could not
    /// fall, and the contamination sweep reported a finding for a heading the document never
    /// contained.</summary>
    string? ProjectHeadingRendered = null,

    /// <summary>The list items this case writes long enough to wrap at the text edge, each as the one
    /// line the extraction joins it into, or null when the case wraps none.</summary>
    IReadOnlyList<string>? WrappedItems = null,

    /// <summary>The case's content stream holds a page's lines in another order than the page shows
    /// them, and the page admits one reading (#2365): the extraction reads it top to bottom. Declared
    /// per case before the run, from the reading-order predicate alone.</summary>
    bool ReadsInPageOrder = false);

/// <summary>The authored cases, ordered PDF then DOCX with controls adjacent to what they
/// control; the #2347 arms are appended after the DOCX arms, so every earlier row keeps its
/// number. The count is deliberately NOT written here: two revisions of this comment carried a
/// stale number (16 while 17 existed, then 19 while 20 existed), and a third revision replaced
/// them with a claim about where the count is emitted that was itself false. Count the list.</summary>
public static class LayoutCaseCatalog
{
    private const string Pdf = "application/pdf";
    private const string Docx =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    /// <summary>The synthetic Luhn-valid personnummer, taken from the corpus's OWN lexicon rather
    /// than re-declared here. That list is what every existing PII-leak sweep in this project
    /// enumerates (<c>GeneratorDeterminismTests</c>, <c>CvReviewCorpusStressTests</c>,
    /// <c>CvImprovementCorpusStressTests</c>); a private copy would sit outside every sweep written
    /// against it, now and in future. One home per value.</summary>
    private static readonly string SyntheticPersonnummer =
        Jobbliggaren.QA.Corpus.Generation.SwedishCorpusLexicon.FakePersonnummer[0];

    // The sidebar is 150 pt wide inside a 40 pt margin, so the column boundary sits near x = 200.
    private const double ColumnSplitX = 200;

    private static readonly string UnknownProjectHeading =
        CvModel.Swedish.Headings.UnknownProjects;

    private static readonly string KnownProjectHeading = CvModel.Swedish.Headings.KnownProjects;

    private static readonly CvModel PnrModel =
        CvModel.Swedish with { SyntheticPersonnummer = SyntheticPersonnummer };

    // #2353 (senior-cto-advisor 2026-11-29, ruling 3): every list item long enough to wrap at the
    // text edge, and every word after an item's first in lower case.
    private const string WrapTail =
        " together with the developers, the testers and the support team in both of the offices that run the service every week";

    private static readonly CvModel WrappingEnglish = CvModel.English with
    {
        Employments = [.. CvModel.English.Employments.Select(e => e with { Bullet = e.Bullet.TrimEnd('.') + WrapTail })],
    };

    private static readonly IReadOnlyList<string> WrappingItems =
        [.. WrappingEnglish.Employments.Select(e => e.Bullet.TrimEnd('.'))];

    // #2349: the same items with every word capitalised, so wherever the layout wraps one, the
    // continuation opens in upper case.
    private static readonly CvModel WrappingCapitalised = WrappingEnglish with
    {
        Employments =
        [
            .. WrappingEnglish.Employments.Select(e => e with
            {
                Bullet = string.Join(' ', e.Bullet.Split(' ').Select(w => char.ToUpperInvariant(w[0]) + w[1..])),
            }),
        ],
    };

    private static readonly IReadOnlyList<string> WrappingCapitalisedItems =
        [.. WrappingCapitalised.Employments.Select(e => e.Bullet.TrimEnd('.'))];

    // The nine separators SplitTitleOrganization tries, in its order (see the irreducible arm).
    private static readonly string[] HeaderSeparators =
        [" — ", " – ", " - ", ", ", " | ", " @ ", " at ", " på ", " hos "];

    // The formatted empty paragraph, which gives a blank line, in either serialization the SDK writes.
    private static bool HasBlankParagraphForm(string xml) =>
        xml.Contains("<w:pPr />", StringComparison.Ordinal) || xml.Contains("<w:pPr/>", StringComparison.Ordinal);

    // #2353 (ruling 1): no corpus institution carries an organisation form, so the first is replaced.
    private static readonly CvModel DegreelessEducation = CvModel.Swedish with
    {
        Educations =
        [
            new("Exempelskolan AB", "Yrkeshögskoleexamen, mjukvarutestning", "2005 - 2010"),
            .. CvModel.Swedish.Educations.Skip(1),
        ],
    };

    // #2357 (senior-cto-advisor R8): the two floor witnesses. Each keeps ONE entry of its kind, the one
    // the Domain cannot build, so a router may never move it: a CV whose only job or only education
    // would be moved is held back (bind 6; Klas 2026-12-01). The counts stay asymmetric (0/3 and 5/1).
    private static readonly CvModel LoneUnattributedExperience =
        CvModel.SwedishWithUnattributedExperience with { Employments = [] };

    private static readonly CvModel LoneDegreelessEducation =
        DegreelessEducation with { Educations = [DegreelessEducation.Educations[0]] };

    public static IReadOnlyList<LayoutCase> All { get; } =
    [
        new("pdf-sidebar-emitted-first",
            "two geometric columns, emitted column-sequentially (sidebar block before main block)",
            "(a) two-column/sidebar — answered",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SidebarEmittedFirst, CvModel.Swedish,
            p =>
            {
                p.RequireVerticalGutter(15);
                // #1060 PR E: the UNSPACED half of the pair with pdf-sidebar-spaced, per column
                // (see RequireAuthoredParagraphSpacing on why a merged baseline series lies here).
                p.RequireUniformLineSpacing(tolerancePoints: 2, splitX: ColumnSplitX);
            },
            "a vertical gutter of at least 15 pt exists (a single-column render cannot produce it), "
            + "AND within each column every inter-baseline gap is within 2 pt of every other "
            + "(uniform leading — no authored block spacing)",
            SpikeMeasuredExtractSegment: true,
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-interleaved-baseline-fusion",
            "row-interleaved two-column generator: sidebar and main cells share every baseline",
            "(a) two-column/sidebar — the only shape whose two-column-ness the extractor makes visible",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.InterleavedBaselineFusion, CvModel.Swedish,
            p => p.RequireSharedBaselines(ColumnSplitX, 8),
            "at least 8 baselines carry words from both columns",
            SpikeMeasuredExtractSegment: true),

        new("pdf-zero-xgap-concat",
            "right-aligned period cell abutting a left-aligned company cell, zero padding",
            "(a) two-column/sidebar — the negative-x-gap defect the CTO named as known-remaining",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.ZeroXGapConcat, CvModel.Swedish,
            p => p.RequireDigitLetterFusedWord(),
            "a word fuses two cells (a digit immediately followed by a letter)",
            SpikeMeasuredExtractSegment: true),

        new("pdf-single-column-sv",
            "single-column chronological, blocks in document order",
            "(b) single-column chronological — answered",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumn, CvModel.Swedish,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                // #1060 PR E: the UNSPACED half of the one-variable pair with
                // pdf-single-column-spaced. Declared, not assumed: without this the claim "this
                // document authors no paragraph spacing" was a property of the renderer that no
                // artifact recorded, which is exactly how the corpus came to be blind to spacing
                // in the first place. It is the exact negation of the spaced twin's proof, so the
                // two cannot both hold.
                p.RequireUniformLineSpacing(tolerancePoints: 2);
            },
            "no vertical gutter of 15 pt or more exists (not multi-column), AND every inter-baseline "
            + "gap is within 2 pt of every other (uniform leading — no authored block spacing)",
            SpikeMeasuredExtractSegment: true,
            ProjectHeadingRendered: UnknownProjectHeading),

        // #1060 PR E — the SPACED cases. Every case above authors uniform leading, which made the
        // corpus unable to separate "the extractor discards the paragraph boundary" from "the
        // document never carried one". These supply the missing control. A geometry-derived
        // boundary rule was built against them and WITHDRAWN when a later arm measured it turning
        // a promoting CV into a hard block, so nothing in the tree reads them today. They exist so
        // the NEXT attempt is measured rather than plausible (CTO-bind 2026-07-27 §A1.1 +
        // amendment 2).
        new("pdf-single-column-spaced",
            "single-column chronological, authored as blocks with paragraph spacing between them "
            + "(the way a word processor lays a CV out)",
            "(b) single-column chronological — the SPACED arm, which the class was missing",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumnSpaced, CvModel.Swedish,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireAuthoredParagraphSpacing(minCount: 8, minExtraPoints: 6);
            },
            "no vertical gutter of 15 pt or more exists (still one column), AND at least eight "
            + "inter-baseline gaps exceed the tightest by 6 pt or more (the authored block spacing)",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-single-column-intra-block-spaced",
            "single-column chronological, paragraph spacing between AND inside employments",
            "(b) single-column chronological — the arm that exhibits an intra-ENTRY paragraph gap",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumnIntraBlockSpaced, CvModel.Swedish,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireAuthoredParagraphSpacing(minCount: 8, minExtraPoints: 6);
                // The distinguishing claim, PROVED rather than authored: a gap sits between the
                // first employment's period line and its description line — INSIDE one entry.
                // Without this the case would differ from pdf-single-column-spaced only in the
                // renderer, and no artifact would record it.
                p.RequireGapBetweenLines("2026", "Ansvarig", minExtraPoints: 6);
            },
            "no vertical gutter of 15 pt or more exists (still one column), at least eight "
            + "inter-baseline gaps exceed the tightest by 6 pt or more, AND one of those gaps falls "
            + "INSIDE an employment (between its period line and its description line) — the "
            + "distinction no other case can make",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-spaced",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-single-column-intra-block-spaced-tight-list",
            "the same, with the skills list lengthened so bare leading is the page's MEDIAN gap",
            "(b) single-column chronological — the second knob, isolated from the first",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumnIntraBlockSpacedTightList,
            CvModel.Swedish,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireAuthoredParagraphSpacing(minCount: 8, minExtraPoints: 6);
                p.RequireGapBetweenLines("2026", "Ansvarig", minExtraPoints: 6);
            },
            "the same form as its predecessor, with a longer tightly-leaded list — so the two "
            + "knobs the withdrawn boundary rule failed on are separated into two measured rows "
            + "instead of asserted together in prose",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-intra-block-spaced",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-sidebar-spaced",
            "two geometric columns emitted column-sequentially, WITH paragraph spacing between "
            + "blocks — the shape the real CV in #1060 was measured to have",
            "(a) two-column/sidebar — the SPACED arm; carries a LIMIT, not a fix",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SidebarSpaced, CvModel.Swedish,
            p =>
            {
                p.RequireVerticalGutter(15);
                // splitX separates the sidebar (page margin 40 + width 150 = ends at 190) from the
                // main column (starts at 210). Passing it is REQUIRED here: merged into one
                // baseline series the two columns' interleaving makes the "tightest gap" an
                // inter-column offset rather than a line pitch, and the proof would hold on a
                // document carrying no block spacing at all — silently certifying this case's
                // whole claim.
                p.RequireAuthoredParagraphSpacing(minCount: 8, minExtraPoints: 6, splitX: ColumnSplitX);
            },
            "a vertical gutter of at least 15 pt exists (still two columns), AND at least eight "
            + "inter-baseline gaps exceed the tightest by 6 pt or more — so any failure to recover "
            + "entries here is NOT the document withholding the boundary",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-sidebar-emitted-first",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2353 — the layout of a real test user's CV, rebuilt over the corpus model: one-line and
        // two-line headers in one section, under list items that carry no glyph and no full stop.
        // Before #2353 no arm authored either the mixed layout or a "Company, City" employer line.
        new("pdf-mixed-header-layouts-indented-list",
            "one column, \"Role - Employer\" and \"Role\" / \"Employer, City\" headers in one section, "
            + "list items indented with no glyph and no full stop",
            "(b) single-column chronological — #2353: the test user's layout",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.MixedHeaderLayoutsIndentedList, CvModel.English,
            p =>
            {
                var twoLine = CvModel.English.Employments[QuestPdfCvRenderer.TwoLineHeaderEmployment];
                p.RequireNoVerticalGutter(15);
                p.RequireLine(twoLine.Role);
                p.RequireLine($"{twoLine.Marker}, {CvModel.English.City}");
                p.RequireIndentedLines(12, CvModel.English.Employments.Count);
                p.Require(p.PdfLines().All(l => !l.Text.StartsWith('•')), "found a bullet glyph in the text layer");
            },
            "one column; one employment headed by a role line over an \"Employer, City\" line; every "
            + "list item indented at least 12 pt and none led by a glyph",
            SpikeMeasuredExtractSegment: false,
            ProjectHeadingRendered: CvModel.English.Headings.UnknownProjects),

        new("pdf-mixed-header-layouts-glyph-list",
            "the indented-list arm with each list item led by a bullet glyph at the margin instead",
            "(b) single-column chronological — #2353: the glyph-led twin",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.MixedHeaderLayoutsGlyphList, CvModel.English,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireIndentedLines(12, 0);
                p.Require(
                    p.PdfLines().Count(l => l.Text.StartsWith("• ", StringComparison.Ordinal))
                        == CvModel.English.Employments.Count,
                    "expected every list item led by a bullet glyph in the text layer");
            },
            "one column; no line indented; every list item led by a bullet glyph",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-mixed-header-layouts-indented-list",
            ProjectHeadingRendered: CvModel.English.Headings.UnknownProjects),

        new("pdf-mixed-header-layouts-wrapped-list",
            "the indented-list arm with every list item long enough to wrap at the text edge, continuing "
            + "in lower case",
            "(b) single-column chronological — #2353: the test user's layout, wrapping",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.MixedHeaderLayoutsIndentedList, WrappingEnglish,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.Require(WrappingItems.All(item => p.PdfLines().All(l => l.Text.Trim() != item)),
                    "expected every declared list item to wrap in the unjoined text");
                p.Require(p.PdfLines().All(l => !l.Text.StartsWith('•')), "found a bullet glyph in the text layer");
            },
            "one column; every list item indented, wrapping at the text edge, its continuation in lower case",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-mixed-header-layouts-indented-list",
            ProjectHeadingRendered: WrappingEnglish.Headings.UnknownProjects,
            WrappedItems: WrappingItems),

        // #2353 (senior-cto-advisor 2026-11-27, point 4): an employer line with no role line above
        // it heads its entry with no title, so a CV in this shape stopped at the gate where it used to
        // save the company name as a job title. Since #2357 the save keeps that entry word for word under
        // the Experience heading instead (§2b). This arm measures both moves.
        new("pdf-roleless-employer-line",
            "single-column chronological whose first employment is headed by \"Employer, City\" alone, "
            + "with no role line",
            "(b) single-column chronological — #2353: the role-less employer line",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.RolelessEmployerLine, CvModel.Swedish,
            p =>
            {
                var first = CvModel.Swedish.Employments[0];
                p.RequireNoVerticalGutter(15);
                p.RequireLine($"{first.Marker}, {CvModel.Swedish.City}");
                p.Require(p.PdfLines().All(l => !l.Text.Contains(first.Role, StringComparison.Ordinal)),
                    "found the first employment's role line, which this arm omits");
            },
            "one column; the first employment's header is its \"Employer, City\" line and its role "
            + "line is absent",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2353 (senior-cto-advisor 2026-11-29, ruling 1): the education twin of the arm above.
        new("pdf-degreeless-education-line",
            "single-column chronological whose first education is headed by \"Institution AB, City\" "
            + "alone, with no degree line",
            "(b) single-column chronological — #2353: the degree-less education line",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.DegreelessEducationLine, DegreelessEducation,
            p =>
            {
                var first = DegreelessEducation.Educations[0];
                p.RequireNoVerticalGutter(15);
                p.RequireLine($"{first.Marker}, {DegreelessEducation.City}");
                p.Require(p.PdfLines().All(l => !l.Text.Contains(first.Degree, StringComparison.Ordinal)),
                    "found the first education's degree line, which this arm omits");
            },
            "one column; the first education's header is its \"Institution AB, City\" line and its degree "
            + "line is absent",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-single-column-en",
            "single-column chronological, English heading vocabulary (same renderer, same order)",
            "(e) English headings — answered as a RECOGNITION class, not a layout class",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumn, CvModel.English,
            p => p.RequireNoVerticalGutter(15),
            "no vertical gutter of 15 pt or more exists",
            SpikeMeasuredExtractSegment: true,
            ProjectHeadingRendered: CvModel.English.Headings.UnknownProjects),

        new("pdf-nonsequential-decorative",
            "decorative layered page: watermark text in the stream, identity block emitted LAST "
            + "while positioned at the page top",
            "(d) Canva-style — answered PARTIALLY, as a mechanic; no vendor export was measured",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.NonSequentialDecorative, CvModel.Swedish,
            p => p.RequireWordNearPageTop("Andersson", 0.25),
            "the identity block sits in the top quarter of the text area although it is emitted last",
            SpikeMeasuredExtractSegment: true,
            ProjectHeadingRendered: UnknownProjectHeading,
            ReadsInPageOrder: true),

        new("pdf-headingless",
            "no headings at all — the HONEST-FAILURE control",
            "(f) headingless — answered",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.Headingless, CvModel.Swedish,
            p => p.RequireNoVerticalGutter(15),
            "no vertical gutter of 15 pt or more exists",
            SpikeMeasuredExtractSegment: true),

        new("pdf-unknown-heading-after-profile",
            "a heading the lexicon does not know, placed IMMEDIATELY AFTER the profile block",
            "pin P7 — position is load-bearing",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.UnknownHeadingAfterProfile, CvModel.Swedish,
            p => p.RequireNoVerticalGutter(15),
            "no vertical gutter of 15 pt or more exists",
            SpikeMeasuredExtractSegment: true,
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-known-heading-after-profile",
            "the same slot with the KNOWN synonym — the paired control for P7",
            "pin P7 control",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.KnownHeadingAfterProfile, CvModel.Swedish,
            p => p.RequireNoVerticalGutter(15),
            "no vertical gutter of 15 pt or more exists",
            SpikeMeasuredExtractSegment: true,
            OneVariableStepFrom: "pdf-unknown-heading-after-profile",
            ProjectHeadingRendered: KnownProjectHeading),

        new("pdf-decorated-heading-glue",
            "a known heading defeated by decorative glue (a leading bullet)",
            "recognition axis — its falsifier is a SOURCE edit where P7's is a DATA edit",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.DecoratedHeadingGlue, CvModel.Swedish,
            p => p.RequireNoVerticalGutter(15),
            "no vertical gutter of 15 pt or more exists",
            SpikeMeasuredExtractSegment: false),

        new("pdf-two-page-seam",
            "a page break MID-EXPERIENCE — the only case touching the page-seam newline",
            "extraction axis — covers PdfPigOpenXmlCvTextExtractor.cs:118, half the cited defect",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.TwoPageSeam, CvModel.Swedish,
            p => p.Require(p.PdfPageCount() == 2, "expected exactly 2 physical pages"),
            "the document has exactly 2 physical pages",
            SpikeMeasuredExtractSegment: false),

        new("pdf-pnr-bearing",
            "single column carrying a synthetic personnummer in the contact block",
            "gate axis — a personnummer in the CV BODY, which blocks at the parse-level rung",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.PersonnummerBearing, PnrModel,
            p => p.RequireNoVerticalGutter(15),
            "no vertical gutter of 15 pt or more exists",
            SpikeMeasuredExtractSegment: false),

        new("docx-table-label-first-no-blanks",
            "Word table, period cell before role cell, no blank paragraphs",
            "(c) table-based Word template — answered as a CONTAINER fact; table-ness is invisible",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.TableLabelFirstNoBlanks, CvModel.Swedish,
            p =>
            {
                var xml = p.DocxDocumentXml();
                p.Require(xml.Contains("<w:tbl>", StringComparison.Ordinal), "expected a w:tbl element");
                p.Require(!xml.Contains("<w:p />", StringComparison.Ordinal)
                          && !xml.Contains("<w:p/>", StringComparison.Ordinal),
                    "expected no self-closing w:p (this arm authors no blank paragraphs)");
            },
            "the package contains a w:tbl and no self-closing w:p",
            SpikeMeasuredExtractSegment: true,
            ProjectHeadingRendered: UnknownProjectHeading),

        new("docx-flat-label-first-no-blanks",
            "identical content and order with NO table — the table-invisibility probe",
            "(c) table-based Word template — the twin that proves table-ness is invisible",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.FlatLabelFirstNoBlanks, CvModel.Swedish,
            p => p.Require(!p.DocxDocumentXml().Contains("<w:tbl>", StringComparison.Ordinal),
                "expected NO w:tbl element"),
            "the package contains no w:tbl",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-table-label-first-no-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("docx-table-label-first-with-blanks",
            "the same table body with formatted empty paragraphs added — isolates BLANK LINES",
            "(c) table-based Word template — one-variable step",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.TableLabelFirstWithBlanks, CvModel.Swedish,
            p =>
            {
                var xml = p.DocxDocumentXml();
                p.Require(xml.Contains("<w:pPr />", StringComparison.Ordinal)
                          || xml.Contains("<w:pPr/>", StringComparison.Ordinal),
                    "expected the formatted empty paragraph <w:p><w:pPr /></w:p>");
                p.Require(!xml.Contains("<w:p />", StringComparison.Ordinal)
                          && !xml.Contains("<w:p/>", StringComparison.Ordinal),
                    "found a SELF-CLOSING w:p, which raises no EndElement and therefore emits no "
                    + "newline — this arm would silently measure a fiction");
            },
            "blank paragraphs are formatted ones, <w:p><w:pPr /></w:p>, never the self-closing <w:p /> that Word writes for a plain one",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-table-label-first-no-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("docx-role-first-with-blanks",
            "blank paragraphs AND role-first header lines — the PROMOTE-level control",
            "(c) table-based Word template — the arm that exonerates the segmenter",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.RoleFirstWithBlanks, CvModel.Swedish,
            p =>
            {
                var xml = p.DocxDocumentXml();
                p.Require(xml.Contains("<w:pPr />", StringComparison.Ordinal)
                          || xml.Contains("<w:pPr/>", StringComparison.Ordinal),
                    "expected the formatted empty paragraph");
                p.Require(!xml.Contains("<w:p />", StringComparison.Ordinal)
                          && !xml.Contains("<w:p/>", StringComparison.Ordinal),
                    "found a self-closing w:p, which emits no newline");
            },
            "blank paragraphs are formatted ones, <w:p><w:pPr /></w:p>",
            SpikeMeasuredExtractSegment: true,
            OneVariableStepFrom: "docx-table-label-first-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        // The fourth cell of the useTable 2x2 (header order x blank separators). Every no-blanks
        // arm the corpus shipped was ALSO label-first, so "1 of 5 entries" and "null Title" were
        // confounded and no row could tell them apart. This arm holds the header order right and
        // removes the blank paragraphs, which separates them.
        new("docx-role-first-no-blanks",
            "role-first header lines with NO blank paragraphs — separates entry-boundary loss from header order",
            "(c) table-based Word template — the control that de-confounds the two no-blanks variables",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.RoleFirstNoBlanks, CvModel.Swedish,
            p =>
            {
                var xml = p.DocxDocumentXml();
                p.Require(xml.Contains("<w:tbl>", StringComparison.Ordinal), "expected a w:tbl element");
                p.Require(!xml.Contains("<w:pPr />", StringComparison.Ordinal)
                          && !xml.Contains("<w:pPr/>", StringComparison.Ordinal),
                    "found a formatted empty paragraph — this arm authors NO blank separators, and "
                    + "a blank line here would make it a duplicate of docx-role-first-with-blanks");
                p.Require(!xml.Contains("<w:p />", StringComparison.Ordinal)
                          && !xml.Contains("<w:p/>", StringComparison.Ordinal),
                    "expected no self-closing w:p (this arm authors no blank paragraphs)");
            },
            "the package contains a w:tbl, no blank-paragraph <w:pPr /> and no self-closing <w:p />",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-role-first-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #1060 beta-1's COST arm. Every other arm writes its field-bearing line role-before-
        // marker, so the shape where the two slots come out SWAPPED was invisible to every row.
        // beta-1 moved that population from an honest block to a promote, and an accepted cost that
        // is published nowhere is a laundered one. One variable: within-line order.
        new("docx-company-first-header",
            "the field-bearing line written COMPANY-first — the slots come out swapped where no vocabulary knows the employer or the role",
            "(c) table-based Word template — the arm that publishes beta-1's cost",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.CompanyFirstHeaderWithBlanks, CvModel.Swedish,
            p =>
            {
                var xml = p.DocxDocumentXml();
                p.Require(xml.Contains("<w:tbl>", StringComparison.Ordinal), "expected a w:tbl element");
                // The arm IS the inverted order, so the proof asserts the order itself rather than
                // the container. Without this the renderer could silently emit role-first and the
                // row would publish a reassuring verdict about a document it never rendered.
                p.Require(
                    xml.Contains("Klarna AB - Senior backend-utvecklare", StringComparison.Ordinal),
                    "expected the employment line written COMPANY-first");
                p.Require(
                    !xml.Contains("Senior backend-utvecklare - Klarna AB", StringComparison.Ordinal),
                    "found the role-first form — this arm would then duplicate docx-table-label-first-with-blanks");
                p.Require(
                    xml.Contains("Chalmers tekniska högskola - Civilingenjör", StringComparison.Ordinal),
                    "expected the education line written INSTITUTION-first (both parsers share one split)");
                // Pin the variable this arm HOLDS FIXED, not only the one it moves. It is a
                // one-variable step from docx-table-label-first-with-blanks, and that claim is
                // false the moment the blank separators go missing — the row would then differ on
                // two axes and its verdict would be unattributable.
                p.Require(xml.Contains("<w:pPr />", StringComparison.Ordinal)
                          || xml.Contains("<w:pPr/>", StringComparison.Ordinal),
                    "expected the formatted empty paragraph — this arm HOLDS blank separators fixed");
            },
            "the employment and education lines are written company/institution-first, in a w:tbl, "
            + "with the blank separators the one-variable step holds fixed",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-table-label-first-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #1060 D3(β-3). Until this arm, the corpus carried no block that is IRREDUCIBLY non-buildable:
        // every arm authors complete entries, and the three that once blocked did so because a
        // parser defect destroyed a field the document did carry (β-1 fixed it). This one is
        // different in kind — no upstream fix can BUILD this block, because the employer is
        // absent from the SOURCE.
        //
        // AND WHEN THE ARM WAS AUTHORED, THE PARSE DID NOT REFUSE IT. Measured, not predicted: it
        // was written expecting `Blocked` on Resume.ExperienceCompanyRequired, and it published
        // PromotedInflated instead. SplitTitleOrganization's fallback took Lines[1] as the
        // organization whenever Lines[0] carried no separator glyph — and on a block with no
        // employer, Lines[1] IS the period line. So the CV promoted with "2026 - 2026" as the
        // employer name: the engine did not drop a field, it ASSERTED one the source never made.
        // The fallback was original code, byte-identical since before β-1; it had no reader until
        // now because every other arm authors an employer, so Lines[0] always carries a separator.
        //
        // The refutation is recorded HERE rather than pointed at by commit, because this PR
        // squash-merges and no intermediate commit survives on main to point at. #1060 β-3 then
        // narrowed the fallback so a field-less line cannot BECOME a field, and this row reached
        // the refusal it was authored to measure. #2357 then saves the CV with this block kept word for
        // word under the Experience heading: the row publishes PromotedFaithful, which counts
        // employer-attributed blocks only, and its §2b row says where the block went.
        //
        // The segmenter behaviour is pinned by HeadingDrivenResumeSegmenterTests'
        // Segment_HeaderLineCarryingNoSeparator_* family — named here because this corpus is
        // observe-only and cannot fail on a regression by itself: its report is written to a
        // gitignored artifact and no test compares it to the committed baseline.
        //
        // It steps from the FAITHFUL control, not a lossy arm: stepping from a lossy one would
        // confound "the Domain refused this entry" with "the parser already lost that entry".
        new("docx-irreducible-unattributed-experience",
            "the clean promote control plus ONE experience block that names no employer",
            "(c) table-based Word template — the first arm whose block no upstream fix can build",
            "docx", "cv.docx", Docx,
            OpenXmlCvRenderer.RoleFirstWithBlanksAndUnattributedBlock, CvModel.SwedishWithUnattributedExperience,
            p =>
            {
                var xml = p.DocxDocumentXml();
                // The moved variable: the block IS in the document, in the arm's own header shape.
                p.Require(
                    xml.Contains("Frilansande systemutvecklare", StringComparison.Ordinal),
                    "expected the employer-less experience block to be rendered");
                // And its role line carries NO EMPLOYER. Stated as what this actually proves: the
                // renderer writes u.Role in its own w:t node (employments join as
                // $"{Role} - {Marker}" in ONE node), so the only way a separator can reach this
                // XML beside the freelance role is from inside the Role LITERAL. That is the
                // mutation this proof exists to catch — a fixture edit fusing an employer into the
                // role would turn the arm from irreducible into fused, and it would leave
                // Blocked while §0 still reported the instrument healthy.
                //
                // ALL NINE separators, not just " - ": SplitTitleOrganization tries " — " and
                // " – " BEFORE the hyphen, so covering only the hyphen would miss the two that
                // decide first. The table is duplicated in HeaderSeparators because the fixture cannot read the
                // segmenter's internal constant — that is a knowingly accepted copy of a lexicon,
                // not the corpus measuring its own constants: the copy is checked against
                // AUTHORED BYTES, and if it drifts the arm still fails loudly on the split.
                foreach (var separator in HeaderSeparators)
                {
                    p.Require(
                        !xml.Contains("Frilansande systemutvecklare" + separator, StringComparison.Ordinal),
                        $"found the separator '{separator}' after the freelance role — this arm's "
                        + "block must carry no employer at all, or it is a fused entry rather than "
                        + "an irreducible one");
                }
                // Variables HELD FIXED, so the one-variable claim is checkable rather than
                // asserted: role-first header order, a w:tbl, and the formatted empty paragraph.
                p.Require(xml.Contains("<w:tbl>", StringComparison.Ordinal), "expected a w:tbl element");
                p.Require(
                    xml.Contains("Senior backend-utvecklare - Klarna AB", StringComparison.Ordinal),
                    "expected the employment lines role-first, as the control renders them");
                p.Require(xml.Contains("<w:pPr />", StringComparison.Ordinal)
                          || xml.Contains("<w:pPr/>", StringComparison.Ordinal),
                    "expected the formatted empty paragraph — the step holds blank separators fixed");
            },
            "the employer-less block is present with no separator after its role, in a w:tbl, with "
            + "role-first employment lines and the blank separators the one-variable step holds fixed",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-role-first-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2347: an intro paragraph under the experience heading, separated from the entries by the
        // author's blank lines. One variable moved in the model; every axis held at the control's.
        new("docx-intro-above-entries-with-blanks",
            "the clean promote control plus ONE intro paragraph under the experience heading",
            "(c) table-based Word template — #2347: an intro above blank-separated entries",
            "docx", "cv.docx", Docx,
            OpenXmlCvRenderer.RoleFirstWithBlanksAndExperienceIntro, CvModel.SwedishWithExperienceIntro,
            p =>
            {
                var xml = p.DocxDocumentXml();
                var intro = CvModel.SwedishWithExperienceIntro.ExperienceIntro[0].Lines[0];
                p.Require(xml.Contains(intro, StringComparison.Ordinal), "expected the intro paragraph to be rendered");
                foreach (var separator in HeaderSeparators)
                {
                    p.Require(!intro.Contains(separator, StringComparison.Ordinal),
                        $"the intro carries the separator '{separator}', so it could read as a header");
                }

                p.Require(xml.Contains("<w:tbl>", StringComparison.Ordinal), "expected a w:tbl element");
                p.Require(xml.Contains("Senior backend-utvecklare - Klarna AB", StringComparison.Ordinal),
                    "expected the employment lines role-first, as the control renders them");
                p.Require(HasBlankParagraphForm(xml), "expected the formatted empty paragraph — the step holds blank separators fixed");
            },
            "the intro is present and carries no header separator, in a w:tbl, with role-first "
            + "employment lines and the blank separators the one-variable step holds fixed",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-role-first-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2347: each employment's bullet as a paragraph of its own, after a blank paragraph below
        // its period. One axis moved: the description paragraph.
        new("docx-description-paragraph-with-blanks",
            "the clean promote control with each bullet written as its own paragraph below its header block",
            "(c) table-based Word template — #2347: a description paragraph below its header block",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.RoleFirstWithBlanksAndDescriptionParagraph, CvModel.Swedish,
            p =>
            {
                var xml = p.DocxDocumentXml();
                foreach (var e in CvModel.Swedish.Employments)
                {
                    p.Require(
                        System.Text.RegularExpressions.Regex.IsMatch(xml,
                            System.Text.RegularExpressions.Regex.Escape(e.Period)
                            + "</w:t></w:r></w:p><w:p><w:pPr ?/></w:p><w:p><w:r><w:t>"
                            + System.Text.RegularExpressions.Regex.Escape(e.Bullet)),
                        $"expected one blank paragraph between the period '{e.Period}' and its bullet");
                }

                p.Require(xml.Contains("<w:tbl>", StringComparison.Ordinal), "expected a w:tbl element");
                p.Require(xml.Contains("Senior backend-utvecklare - Klarna AB", StringComparison.Ordinal),
                    "expected the employment lines role-first, as the control renders them");
            },
            "a blank paragraph sits between each period and its bullet, in a w:tbl, with role-first "
            + "employment lines",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-role-first-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2347 (the β-1 fallback): an undated block that names a role and one sentence and no
        // employer. One variable moved in the model; every axis held at the control's.
        new("docx-undated-roleonly-entry-with-blanks",
            "the clean promote control plus ONE undated block naming a role and a sentence and no employer",
            "(c) table-based Word template — #2347: a role over a sentence, with no employer and no period",
            "docx", "cv.docx", Docx,
            OpenXmlCvRenderer.RoleFirstWithBlanksAndUndatedRoleOnlyBlock, CvModel.SwedishWithUndatedRoleOnlyExperience,
            p =>
            {
                var xml = p.DocxDocumentXml();
                var block = CvModel.SwedishWithUndatedRoleOnlyExperience.UndatedRoleOnlyExperience[0];
                p.Require(xml.Contains(block.Role, StringComparison.Ordinal)
                          && xml.Contains(block.Description, StringComparison.Ordinal),
                    "expected the undated role-only block to be rendered");
                foreach (var separator in HeaderSeparators)
                {
                    p.Require(!block.Role.Contains(separator, StringComparison.Ordinal)
                              && !block.Description.Contains(separator, StringComparison.Ordinal),
                        $"the block carries the separator '{separator}', so it would not be employer-less");
                }

                p.Require(!block.Role.Any(char.IsDigit) && !block.Description.Any(char.IsDigit),
                    "the block carries a digit, so it could carry a period");
                p.Require(xml.Contains("<w:tbl>", StringComparison.Ordinal), "expected a w:tbl element");
                p.Require(xml.Contains("Senior backend-utvecklare - Klarna AB", StringComparison.Ordinal),
                    "expected the employment lines role-first, as the control renders them");
                p.Require(HasBlankParagraphForm(xml), "expected the formatted empty paragraph — the step holds blank separators fixed");
            },
            "the undated block is present with no separator and no digit, in a w:tbl, with role-first "
            + "employment lines and the blank separators the one-variable step holds fixed",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-role-first-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2345: the experience and education headings written inline at the start of each section's
        // first entry line, in PDF text, which carries no blank line.
        new("pdf-inline-section-headings",
            "single-column chronological with the experience and education headings written inline",
            "(b) single-column chronological — #2345: inline section headings",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.InlineSectionHeadings, CvModel.Swedish,
            p =>
            {
                var m = CvModel.Swedish;
                p.RequireNoVerticalGutter(15);
                p.RequireLine($"{m.Headings.Experience}: {m.Employments[0].Role} - {m.Employments[0].Marker}");
                p.RequireLine($"{m.Headings.Education}: {m.Educations[0].Degree} - {m.Educations[0].Marker}");
                p.Require(p.PdfLines().All(l => l.Text != m.Headings.Experience && l.Text != m.Headings.Education),
                    "found an experience or education heading on a line of its own");
            },
            "one column; the experience and education headings open their first entry line and have "
            + "no line of their own",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2365: one column with every line in a slot of its own, emitted in place and then with each
        // page's body lines before its section headings. Appended last, so every earlier row keeps
        // its number.
        new("pdf-single-column-slots",
            "single-column chronological, every line in a fixed-height slot, emitted in page order",
            "(b) single-column chronological — #2365: the control of the stream-order arm",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumnInSlots, CvModel.Swedish,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireUniformLineSpacing(tolerancePoints: 2);
            },
            "no vertical gutter of 15 pt or more exists, AND every inter-baseline gap is within 2 pt "
            + "of every other (one slot per line)",
            SpikeMeasuredExtractSegment: false,
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-headings-emitted-after-body",
            "the same slots, the section headings emitted after the page's body lines",
            "(b) single-column chronological — #2365: stream order differs from page order",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.HeadingsEmittedAfterBody, CvModel.Swedish,
            p =>
            {
                var m = CvModel.Swedish;
                p.RequireNoVerticalGutter(15);
                p.RequireEmittedAfterWhileAbove(m.Headings.Experience, m.Employments[0].Marker);
                p.RequireEmittedAfterWhileAbove(m.Headings.Skills, m.Skills[0]);
            },
            "one column; the experience and skills headings stand above the lines they head and "
            + "enter the content stream after them",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-slots",
            ProjectHeadingRendered: UnknownProjectHeading,
            ReadsInPageOrder: true),

        // #2357 (senior-cto-advisor R8): the experience floor's witness. Row 28's block with no
        // employment beside it, so it is the CV's only job. Blocked on Resume.ExperienceCompanyRequired
        // before any router and after one: routing it would leave no structured job (bind 6). It also
        // keeps a code-bearing row in the Domain-code column once the router saves rows 12, 13, 28, 31.
        new("docx-lone-unattributed-experience",
            "the irreducible arm's employer-less block as the CV's ONLY experience entry",
            "(c) table-based Word template — #2357: the floor, a lone job the Domain cannot build",
            "docx", "cv.docx", Docx,
            OpenXmlCvRenderer.RoleFirstWithBlanksAndUnattributedBlock, LoneUnattributedExperience,
            p =>
            {
                var xml = p.DocxDocumentXml();
                p.Require(
                    xml.Contains("Frilansande systemutvecklare", StringComparison.Ordinal),
                    "expected the employer-less experience block to be rendered");
                foreach (var separator in HeaderSeparators)
                {
                    p.Require(
                        !xml.Contains("Frilansande systemutvecklare" + separator, StringComparison.Ordinal),
                        $"found the separator '{separator}' after the freelance role — the block must "
                        + "carry no employer at all");
                }

                p.Require(
                    CvModel.Swedish.Employments.All(e => !xml.Contains(e.Marker, StringComparison.Ordinal)),
                    "found an employer in the document — this arm's only job is the employer-less block");
                p.Require(xml.Contains("<w:tbl>", StringComparison.Ordinal), "expected a w:tbl element");
            },
            "the employer-less block is the only entry under the experience heading, with no "
            + "separator after its role, in a w:tbl",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-irreducible-unattributed-experience",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2357 (senior-cto-advisor R8): the education floor's witness, Klas 2026-12-01 ("Håll tillbaka
        // CV:t (Rek.)"). Row 13's degree-less education as the CV's only one: Blocked on
        // Resume.EducationDegreeRequired before any router and after one.
        new("pdf-lone-degreeless-education-line",
            "single-column chronological whose ONLY education is headed by \"Institution AB, City\" "
            + "alone, with no degree line",
            "(b) single-column chronological — #2357: the floor, a lone education the Domain cannot build",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.DegreelessEducationLine, LoneDegreelessEducation,
            p =>
            {
                var only = LoneDegreelessEducation.Educations[0];
                p.RequireNoVerticalGutter(15);
                p.RequireLine($"{only.Marker}, {LoneDegreelessEducation.City}");
                p.Require(p.PdfLines().All(l => !l.Text.Contains(only.Degree, StringComparison.Ordinal)),
                    "found the education's degree line, which this arm omits");
                p.Require(
                    CvModel.Swedish.Educations.Skip(1)
                        .All(e => p.PdfLines().All(l => !l.Text.Contains(e.Marker, StringComparison.Ordinal))),
                    "found a second institution — this arm's only education is the degree-less one");
            },
            "one column; the only education's header is its \"Institution AB, City\" line and its "
            + "degree line is absent",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-degreeless-education-line",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2365 PR 2 (ADR 0195 D8 and D9): the skills heading written another way, one variable from
        // pdf-single-column-sv. Appended last, so every earlier row keeps its number.
        SkillsHeadingCase("pdf-skills-heading-lexicon-v9", "IT-KUNSKAPER", "a heading lexicon v9 adds"),
        SkillsHeadingCase("pdf-skills-heading-slash", "KOMPETENSER / SKILLS", "two headings joined by a slash"),
        SkillsHeadingCase("pdf-skills-heading-marked", "● KOMPETENSER", "a list mark in front of it"),
        SkillsHeadingCase("pdf-skills-heading-qualified", "Kompetenser (urval)", "a qualifier in a parenthesis after it"),
        SkillsHeadingCase("pdf-skills-heading-numbered", "3. Kompetenser", "a number in front of it"),
        SkillsHeadingCase("pdf-skills-heading-letter-spaced", "K O M P E T E N S E R", "letter spacing"),

        new("pdf-inline-skills-after-education",
            "single-column chronological with the skills on the line of their heading, after a colon, "
            + "directly below the last education",
            "(b) single-column chronological — #2365: an inline skills heading with no blank line above it",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.InlineSkillsAfterEducation, CvModel.Swedish,
            p =>
            {
                var m = CvModel.Swedish;
                p.RequireNoVerticalGutter(15);
                p.RequireUniformLineSpacing(tolerancePoints: 2);
                p.RequireLine(QuestPdfCvRenderer.InlineSkillsLine(m));
                p.Require(p.PdfLines().All(l => l.Text != m.Headings.Skills),
                    "found the skills heading on a line of its own");
            },
            "one column with uniform leading; the skills stand on the line of their heading and the "
            + "heading has no line of its own",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-mixed-header-layouts-drawn-marker-wrapped-list",
            "the wrapped-list arm with a marker drawn beside every list item and every item continuing "
            + "in upper case",
            "(b) single-column chronological — #2349: a browser's list, wrapping before a capital",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.MixedHeaderLayoutsDrawnMarkerList, WrappingCapitalised,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.Require(WrappingCapitalisedItems.All(item => p.PdfLines().All(l => l.Text.Trim() != item)),
                    "expected every declared list item to wrap in the unjoined text");
                p.Require(p.PdfLines().All(l => !l.Text.StartsWith('•')), "found a bullet glyph in the text layer");
                p.RequireSmallFilledShapes(WrappingCapitalisedItems.Count);
            },
            "one column; every list item indented with a small filled shape beside it and no glyph, wrapping "
            + "at the text edge, its continuation in upper case",
            SpikeMeasuredExtractSegment: false,
            ProjectHeadingRendered: WrappingCapitalised.Headings.UnknownProjects,
            WrappedItems: WrappingCapitalisedItems),

        // #2358: an education's own detail lines, and the same educations as a bulleted list.
        new("pdf-education-details",
            "single-column chronological with one sentence below the first and the last education",
            "(b) single-column chronological — #2358: an education with a detail line",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumn, CvModel.SwedishWithEducationDetails,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireUniformLineSpacing(tolerancePoints: 2);
                RequireEducationDetails(p);
            },
            "one column with uniform leading; each detail sentence stands on a line of its own",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("pdf-education-bulleted-list",
            "single-column chronological with the educations as a bulleted list, one dated item each",
            "(b) single-column chronological — #2358: educations written as a list",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.BulletedEducations, CvModel.SwedishWithEducationDetails,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireUniformLineSpacing(tolerancePoints: 2);
                RequireEducationDetails(p);
                foreach (var e in CvModel.SwedishWithEducationDetails.Educations)
                    p.RequireLine(QuestPdfCvRenderer.BulletedEducationLine(e));
            },
            "one column with uniform leading; every education is one bulleted line that ends in its period",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-education-details",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2356: profile links in the contact part, one on each side of the place.
        new("pdf-profile-links",
            "single-column chronological with the contact details on one row, a profile link in it and one below it",
            "(b) single-column chronological — #2356: profile links in the contact part",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumn, CvModel.SwedishWithProfileLinks,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireUniformLineSpacing(tolerancePoints: 2);
                foreach (var line in CvModel.SwedishWithProfileLinks.ContactLines)
                    p.RequireLine(line);
            },
            "one column with uniform leading; the contact row and the second link each stand on a line of their own",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading),

        new("docx-profile-links",
            "the promote-level Word control with the same contact part",
            "(c) table-based Word template — #2356: profile links in the contact part",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.RoleFirstWithBlanks, CvModel.SwedishWithProfileLinks,
            p =>
            {
                var xml = p.DocxDocumentXml();
                foreach (var line in CvModel.SwedishWithProfileLinks.ContactLines)
                    p.Require(xml.Contains($">{line}<", StringComparison.Ordinal), $"no paragraph holds '{line}'");
            },
            "the contact row and the second link are one paragraph each",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-role-first-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2465: each employment's text as a Word list item after a blank paragraph. Two things move from
        // docx-description-paragraph-with-blanks, the list and the full stop, so no one-variable step is declared.
        new("docx-word-list-with-blanks",
            "the clean promote control with each job's text as a Word list item, without a full stop, below its header block",
            "(c) table-based Word template — #2465: a Word list below its header block",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.RoleFirstWithBlanksAndWordList, CvModel.SwedishWithoutFullStops,
            p =>
            {
                var xml = p.DocxDocumentXml();
                foreach (var e in CvModel.SwedishWithoutFullStops.Employments)
                {
                    p.Require(
                        System.Text.RegularExpressions.Regex.IsMatch(xml,
                            System.Text.RegularExpressions.Regex.Escape(e.Period)
                            + "</w:t></w:r></w:p><w:p><w:pPr ?/></w:p>"
                            + "<w:p><w:pPr><w:numPr><w:ilvl w:val=\"0\" ?/><w:numId w:val=\"1\" ?/></w:numPr></w:pPr><w:r><w:t>"
                            + System.Text.RegularExpressions.Regex.Escape(e.Bullet) + "</w:t>"),
                        $"expected one blank paragraph between the period '{e.Period}' and its list item");
                }

                p.Require(!xml.Contains('•', StringComparison.Ordinal), "expected no list mark in the text");
            },
            "a blank paragraph sits between each period and its text, which is a Word list item with no mark "
            + "and no full stop",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: null,
            ProjectHeadingRendered: UnknownProjectHeading),

        // #2574: a middle dot between the two names of a header line, which is what the product's own
        // export writes, and the same dot where it glues two items of a list.
        new("pdf-single-column-middle-dot",
            "single-column chronological with a middle dot between role and employer",
            "(b) single-column chronological — #2574: the header separator the product's own export writes",
            "pdf", "cv.pdf", Pdf, QuestPdfCvRenderer.SingleColumnMiddleDot, CvModel.Swedish,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireUniformLineSpacing(tolerancePoints: 2);
                foreach (var line in DottedHeaders(CvModel.Swedish, companyFirst: false))
                    p.RequireLine(line);
            },
            "one column with uniform leading; every header line holds a middle dot between its two names",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading),

        MiddleDotWordCase("docx-role-first-middle-dot", "role-first header lines", OpenXmlCvRenderer.RoleFirstMiddleDotWithBlanks,
            "docx-role-first-with-blanks", companyFirst: false, blanks: true),
        MiddleDotWordCase("docx-role-first-middle-dot-no-blanks", "role-first header lines and no blank paragraphs",
            OpenXmlCvRenderer.RoleFirstMiddleDotNoBlanks, "docx-role-first-no-blanks", companyFirst: false, blanks: false),
        MiddleDotWordCase("docx-company-first-middle-dot", "company-first header lines", OpenXmlCvRenderer.CompanyFirstMiddleDotWithBlanks,
            "docx-company-first-header", companyFirst: true, blanks: true),

        new("docx-dotted-tools-paragraph",
            "each employment's text is two tools glued by a middle dot, set off by a blank paragraph",
            "(c) table-based Word template — #2574: a dotted line that is no header",
            "docx", "cv.docx", Docx, OpenXmlCvRenderer.RoleFirstWithBlanksAndDescriptionParagraph,
            CvModel.SwedishWithDottedToolLines,
            p =>
            {
                var xml = p.DocxDocumentXml();
                p.Require(HasBlankParagraphForm(xml), "expected Word's blank-paragraph form");
                foreach (var e in CvModel.SwedishWithDottedToolLines.Employments)
                {
                    p.Require(e.Bullet.Contains(" · ", StringComparison.Ordinal), "expected two tools with a middle dot");
                    p.Require(xml.Contains($"<w:t>{e.Bullet}</w:t>", StringComparison.Ordinal),
                        "expected the two tools in a paragraph of their own");
                }
            },
            "each employment's text is a paragraph of two tools with a middle dot between them, below a blank paragraph",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "docx-description-paragraph-with-blanks",
            ProjectHeadingRendered: UnknownProjectHeading),
    ];

    private static IEnumerable<string> DottedHeaders(CvModel m, bool companyFirst) =>
        m.Employments.Select(e => (Name: e.Role, e.Marker))
            .Concat(m.Educations.Select(e => (Name: e.Degree, e.Marker)))
            .Select(e => companyFirst ? $"{e.Marker} · {e.Name}" : $"{e.Name} · {e.Marker}");

    private static LayoutCase MiddleDotWordCase(
        string id, string written, Func<CvModel, byte[]> render, string stepFrom, bool companyFirst, bool blanks) =>
        new(id,
            $"{written}, with a middle dot between the two names",
            "(c) table-based Word template — #2574: the header separator the product's own export writes",
            "docx", "cv.docx", Docx, render, CvModel.Swedish,
            p =>
            {
                var xml = p.DocxDocumentXml();
                p.Require(HasBlankParagraphForm(xml) == blanks, "the blank paragraphs differ from the arm this one steps from");
                foreach (var line in DottedHeaders(CvModel.Swedish, companyFirst))
                    p.Require(xml.Contains($"<w:t>{line}</w:t>", StringComparison.Ordinal), "expected every header line with a middle dot");
            },
            $"every header line holds a middle dot between its two names, "
            + (blanks ? "with Word's blank paragraphs between the entries" : "and no blank paragraph stands anywhere"),
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: stepFrom,
            ProjectHeadingRendered: UnknownProjectHeading);

    private static void RequireEducationDetails(ByteProofContext p)
    {
        foreach (var detail in CvModel.SwedishWithEducationDetails.Educations.Select(e => e.Detail).OfType<string>())
            p.RequireLine(detail);
    }

    private static LayoutCase SkillsHeadingCase(string id, string heading, string written) =>
        new(id,
            $"single-column chronological with the skills heading written with {written} (\"{heading}\")",
            "(b) single-column chronological — #2365: a skills heading written another way",
            "pdf", "cv.pdf", Pdf, m => QuestPdfCvRenderer.SkillsHeadingWrittenAs(m, heading), CvModel.Swedish,
            p =>
            {
                p.RequireNoVerticalGutter(15);
                p.RequireUniformLineSpacing(tolerancePoints: 2);
                p.RequireLine(heading);
                p.Require(p.PdfLines().All(l => l.Text != CvModel.Swedish.Headings.Skills),
                    "found the model's own skills heading");
            },
            $"one column with uniform leading; the skills heading reads \"{heading}\" and the model's "
            + "own skills heading is absent",
            SpikeMeasuredExtractSegment: false,
            OneVariableStepFrom: "pdf-single-column-sv",
            ProjectHeadingRendered: UnknownProjectHeading);

    /// <summary>
    /// Pin P5 rests on the English model being structurally comparable to the Swedish one. This
    /// checks CARDINALITIES only — section set and section ORDER are guaranteed structurally
    /// instead, because both cases run the SAME renderer method
    /// (<c>QuestPdfCvRenderer.SingleColumn</c>) and a renderer emits its sections in one order.
    /// Stated precisely because a guard whose comment promises more than its code checks is a
    /// defect class this repo has already paid for.
    /// </summary>
    public static IReadOnlyList<string> ValidateModelSymmetry()
    {
        var sv = CvModel.Swedish;
        var en = CvModel.English;
        var problems = new List<string>();

        if (sv.GroundTruthEmployments != en.GroundTruthEmployments)
            problems.Add("employment counts differ between the Swedish and English models");
        if (sv.GroundTruthEducations != en.GroundTruthEducations)
            problems.Add("education counts differ between the Swedish and English models");
        if (sv.Skills.Count != en.Skills.Count)
            problems.Add("skill counts differ");
        if (sv.Languages.Count != en.Languages.Count)
            problems.Add("language counts differ");
        if (sv.ProfileLines.Count != en.ProfileLines.Count)
            problems.Add("profile line counts differ");
        if (sv.ProjectLines.Count != en.ProjectLines.Count)
            problems.Add("project line counts differ");

        return problems;
    }
}
