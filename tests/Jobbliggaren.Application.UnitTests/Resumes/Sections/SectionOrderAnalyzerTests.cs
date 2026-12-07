using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Sections;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Review.CvReviewFixtures;

namespace Jobbliggaren.Application.UnitTests.Resumes.Sections;

/// <summary>
/// Fas 4b 8b.4b (ADR 0108) — <see cref="SectionOrderAnalyzer"/>, the ONE definition of "what is this
/// CV's section order and does it deviate" that BOTH engines read (B1 judges against it,
/// <c>SectionReorderTransform</c> proposes against it).
///
/// <para><b>Why this file exists.</b> The first draft had no tests of its own — it was exercised
/// only indirectly, through two consumers, over a handful of whole-line fixtures. That is exactly
/// how its worst defect hid: it re-implemented heading DETECTION as "normalise the whole line, look
/// it up", which is only HALF of what the segmenter recognises (it also parses the INLINE form,
/// "Kompetenser: C#, PostgreSQL" — #421). A CV writing a section inline had that
/// section parsed and invisible to the order — so a genuinely deviating CV came back "in
/// recommended order" and the transform stayed silent. The analyzer now runs the segmenter's own
/// detector, and the first test below is the one that would have caught it.</para>
/// </summary>
public class SectionOrderAnalyzerTests
{
    private static SectionOrderAssessment Analyze(string rawText) =>
        SectionOrderAnalyzer.Analyze(rawText, RealParsingLexicon(), RealCvConventionsProvider().GetConventions());

    // ===============================================================
    // (a) The detector is SHARED — the inline form is not a second dialect
    // ===============================================================

    [Fact]
    public void Analyze_ShouldObserveAnInlineHeading_ExactlyAsTheSegmenterDoes()
    {
        // "Kompetenser: C#, SQL" IS a section to the segmenter (#421, boundary-gated, typed-only).
        // An analyzer that only matched whole lines would not see it — and the CV below, which
        // genuinely puts Kompetenser before Arbetslivserfarenhet, would have been reported as
        // correctly ordered. This test is the reason the detector is shared.
        var order = Analyze("Kompetenser: C#, SQL\n\nArbetslivserfarenhet\nBackend-utvecklare 2021–2024");

        order.Observed.Select(o => o.TypedKind)
            .ShouldBe([ParsedSectionKind.Skills, ParsedSectionKind.Experience]);
        order.Deviates.ShouldBeTrue("Kompetenser står före Arbetslivserfarenhet — det avviker.");
    }

    [Fact]
    public void Analyze_ShouldNotObserveAProseLineThatMerelyStartsWithAHeadingWord()
    {
        // The mirror of the test above, and the reason the segmenter gates the inline split on a
        // section boundary: "Erfarenhet: över 10 år inom IT." sitting directly under a heading, with
        // no entries below it, is that heading's CONTENT, not a new section. An analyzer that
        // hijacked it would invent structure the user did not write (ADR 0071).
        var order = Analyze("Profil\nErfarenhet: över 10 år inom IT.");

        order.Observed.Count.ShouldBe(1);
        order.Observed[0].TypedKind.ShouldBe(ParsedSectionKind.Profile);
    }

    // #2345 (ADR 0195): the readings of what follows a heading live in the shared detector, so the
    // analyzer sees the sections the segmenter reads on the same text.
    [Fact]
    public void Analyze_ShouldObserveAnInlineExperienceHeadingOverTwoEntries_AsTheSegmenterReadsIt()
    {
        const string cv = "Profil\nErfaren testledare.\nErfarenhet: Testledare — Kund Ett AB 2020 – 2023\n"
            + "Testare — Kund Två AB 2017 – 2020";

        var order = Analyze(cv);

        order.Observed.Select(o => o.TypedKind).ShouldBe([ParsedSectionKind.Profile, ParsedSectionKind.Experience]);
        CvParsingLexiconFixture.Segmenter().Segment(cv).Content.Experience.Count.ShouldBe(2);
    }

    [Fact]
    public void Analyze_ShouldNotObserveAColonLabelInsideAJob_AsTheSegmenterKeepsItInTheJob()
    {
        const string cv = "Arbetslivserfarenhet\nTestledare — Kund Ett AB 2020 – 2023\nUppdrag:\n"
            + "- Testade en påhittad tjänst.\nTestare — Kund Två AB 2017 – 2020";

        var order = Analyze(cv);

        order.Observed.ShouldHaveSingleItem().TypedKind.ShouldBe(ParsedSectionKind.Experience);
        var content = CvParsingLexiconFixture.Segmenter().Segment(cv).Content;
        content.Experience.Count.ShouldBe(2);
        content.Sections.ShouldBeEmpty();
    }

    // ===============================================================
    // (b) The dedupe guard — without it, a repeated heading fabricates a reorder
    // ===============================================================

    [Fact]
    public void Analyze_ShouldCountOnlyTheFirstPosition_WhenATypedHeadingRepeats()
    {
        // The segmenter CONCATENATES two blocks under the same typed heading — they are one section.
        // Counting both would give ranks [2, 3, 2], whose stable sort is NOT the observed order, so
        // a perfectly ordered CV would earn a phantom Warn and a phantom reorder proposal.
        var order = Analyze(
            "Arbetslivserfarenhet\nDev, Acme\nUtbildning\nKTH\nArbetslivserfarenhet\nDev, Initech");

        order.Observed.Count.ShouldBe(2);
        order.Deviates.ShouldBeFalse("En upprepad rubrik är EN sektion — ingen spöklik omordning.");
    }

    [Fact]
    public void Analyze_ShouldKeepTwoFreeSectionsThatShareAnId_BecauseTheSegmenterKeepsThemToo()
    {
        // #815: two same-id free sections stay TWO sections in the parse. The evidence quotes the
        // user a list of her own headings — silently collapsing one of them would make that list a
        // lie about her own document.
        var order = Analyze("Arbetslivserfarenhet\nDev\nProjekt\nA\nEgna projekt\nB");

        order.ObservedHeadings.ShouldBe("Arbetslivserfarenhet, Projekt, Egna projekt");
    }

    // ===============================================================
    // (c) Stability + the free-section rank arm
    // ===============================================================

    [Fact]
    public void Analyze_ShouldSortUnnamedSectionsAfterTheNamedOnes_KeepingTheirObservedOrder()
    {
        // The rubric's trailing "→ Övrigt" is the STABILITY of the sort, not a data field.
        var order = Analyze("Projekt\nA\nReferenser\nB\nArbetslivserfarenhet\nDev");

        order.RecommendedHeadings.ShouldBe("Arbetslivserfarenhet, Projekt, Referenser");
    }

    [Fact]
    public void Analyze_ShouldRankAFreeSectionTheConventionNAMES_NotJustTypedOnes()
    {
        // RankOf's free-section arm is DEAD against the shipped asset (which orders only typed ids),
        // so nothing proved it works. Driven with a SYNTHETIC convention that orders `projekt`
        // between experience and education — the same seam the cross-asset pin already uses.
        // Mutation: `return int.MaxValue` straight away in the free arm → this test goes red.
        var conventions = new CvConventions("test",
        [
            new CvSectionOrderEntry("experience", ParsedSectionKind.Experience),
            new CvSectionOrderEntry("projekt", TypedKind: null),
            new CvSectionOrderEntry("education", ParsedSectionKind.Education),
        ],
        ["Arial"],
        new HashSet<string>(StringComparer.Ordinal) { "experience", "education" });

        var order = SectionOrderAnalyzer.Analyze(
            "Utbildning\nKTH\nProjekt\nJobbliggaren\nArbetslivserfarenhet\nDev",
            RealParsingLexicon(), conventions);

        order.RecommendedHeadings.ShouldBe("Arbetslivserfarenhet, Projekt, Utbildning",
            "Projekt är NAMNGIVEN i konventionen och ska rankas där, inte skjutas sist som en okänd.");
    }

    // ===============================================================
    // (d) OrderObserved — "we did not look" is not "it is correct"
    // ===============================================================

    [Theory]
    [InlineData("")]
    [InlineData("   \n\n  ")]
    [InlineData("En text helt utan igenkännbara rubriker")]
    [InlineData("Arbetslivserfarenhet\nBackend-utvecklare 2021–2024")]
    public void Analyze_ShouldReportTheOrderAsUnobserved_WhenFewerThanTwoSectionsAreRecognised(string rawText)
    {
        var order = Analyze(rawText);

        order.OrderObserved.ShouldBeFalse();
        order.Deviates.ShouldBeFalse(
            "Färre än två sektioner KAN inte stå i fel ordning — men det är inte samma sak som att "
            + "ordningen är rätt, och OrderObserved är det som bär skillnaden.");
    }

    [Fact]
    public void Analyze_ShouldReportTheOrderAsObserved_WhenTwoSectionsAreRecognised()
    {
        // The mirror. Without it, "OrderObserved is false" would be indistinguishable from
        // "OrderObserved is never true".
        Analyze("Arbetslivserfarenhet\nDev\nUtbildning\nKTH").OrderObserved.ShouldBeTrue();
    }

    // ===============================================================
    // (e) Text-shape edges — the forms real extraction actually emits
    // ===============================================================

    [Fact]
    public void Analyze_ShouldReadCrLfText_IdenticallyToLfText()
    {
        // PdfPig/OpenXml extraction emits CRLF on Windows. Split('\n') leaves a trailing '\r' on
        // every line, and only the lexicon's normaliser (Trim) saves us — so pin it, because the
        // next person to "tidy" the normaliser will not know this depended on it.
        const string body = "Utbildning\nKTH\nArbetslivserfarenhet\nDev";

        var lf = Analyze(body);
        var crlf = Analyze(body.Replace("\n", "\r\n", StringComparison.Ordinal));

        crlf.ObservedHeadings.ShouldBe(lf.ObservedHeadings);
        crlf.ObservedHeadings.ShouldBe("Utbildning, Arbetslivserfarenhet",
            "Ingen '\\r' får läcka in i den citerade rubriken.");
        crlf.Deviates.ShouldBeTrue();
    }

    // #2365 (ADR 0195 D8 and D9): the analyzer splits on '\n' only, so a CRLF text hands the list
    // readings lines that end in '\r'.
    [Fact]
    public void Analyze_ShouldObserveTheListHeadingsOfCrLfText_AsItDoesOfLfText()
    {
        const string body = "Erfarenhet\nTestledare — Kund Ett AB 2020 – 2023\nTestare — Kund Två AB 2017 – 2020\n"
            + "Kompetenser: C#, .NET\nLedde teamets testarbete.\n"
            + "Utbildning\nCivilingenjör — Exempeluniversitetet 2012 – 2017\n● SPRÅK\nSvenska";

        var lf = Analyze(body);
        var crlf = Analyze(body.Replace("\n", "\r\n", StringComparison.Ordinal));

        crlf.ObservedHeadings.ShouldBe(lf.ObservedHeadings);
        lf.ObservedHeadings.ShouldBe("Erfarenhet, Utbildning, ● SPRÅK");
    }

    [Fact]
    public void Analyze_ShouldQuoteTheHeadingWithoutItsTrailingColon()
    {
        // "Kompetenser:" on its own line is a heading. The evidence shows the user her own words —
        // but not a dangling colon in the middle of a comma-separated list.
        Analyze("Kompetenser:\nC#\nArbetslivserfarenhet\nDev")
            .ObservedHeadings.ShouldBe("Kompetenser, Arbetslivserfarenhet");
    }

    [Fact]
    public void Analyze_ShouldPreserveTheUsersOwnCasing_InTheCitedHeadings()
    {
        // The engine cites her words, it does not invent vocabulary (and it does not silently
        // normalise them either — that is D6's job, and only as a PROPOSAL).
        Analyze("UTBILDNING\nKTH\nArbetslivserfarenhet\nDev")
            .ObservedHeadings.ShouldBe("UTBILDNING, Arbetslivserfarenhet");
    }

    [Fact]
    public void Analyze_ShouldIgnoreAPunctuationOnlyLine()
    {
        Analyze("...\n---\nArbetslivserfarenhet\nDev\nUtbildning\nKTH")
            .Observed.Count.ShouldBe(2);
    }

    // ===============================================================
    // (e) #890 — the core LEAD-IN, the measure behind B1's Fail arm
    // ===============================================================
    //
    // The measure lives here and the THRESHOLD does not: this analyzer is shared with
    // SectionReorderTransform, and the improvement engine has no business holding a review threshold.

    [Theory]
    // Recommended order — the reader meets Kontakt first.
    [InlineData("Kontakt\nanna@x.se\nArbetslivserfarenhet\nDev\nUtbildning\nKTH", 0)]
    // Healthcare CV: Legitimation and Körkort are free sections, and they change NOTHING here, because
    // the measure is position and Kontakt is still first. Under the retired displacement measure this
    // CV Failed.
    [InlineData("Kontakt\nanna@x.se\nLegitimation\nSocialstyrelsen\nKompetenser\nC#\nKörkort\nB\n"
        + "Arbetslivserfarenhet\nDev\nUtbildning\nKTH", 0)]
    // Sidebar CV: Profil, Kompetenser and Språk linearise ahead of Kontakt — the longest lead-in that
    // must still not Fail, i.e. the calibration boundary the shipped threshold of 4 sits above.
    [InlineData("Profil\nErfaren\nKompetenser\nC#\nSpråk\nSvenska\nKontakt\nanna@x.se\n"
        + "Arbetslivserfarenhet\nDev\nUtbildning\nKTH", 3)]
    // Contact last, behind four sections.
    [InlineData("Profil\nErfaren\nKompetenser\nC#\nSpråk\nSvenska\nIntressen\nLöpning\n"
        + "Arbetslivserfarenhet\nDev\nUtbildning\nKTH\nKontakt\nanna@x.se", 4)]
    public void Analyze_ShouldCountTheSectionsBeforeTheFirstCoreSection(string rawText, int expected) =>
        Analyze(rawText).CoreLeadIn.ShouldNotBeNull().Count.ShouldBe(expected);

    [Fact]
    public void Analyze_ShouldRefuseToMeasure_WhenACoreSectionWasNotObserved()
    {
        // THE VALIDITY PRECONDITION. Without a Kontakt heading the contact block is unheaded — the
        // common Swedish top-of-page form — so an unlocated core section may sit at position 0 and a
        // lead-in can only OVER-count. The measure refuses rather than over-claim, and the refusal is
        // a null the rule reads, never a zero it could mistake for "nothing precedes the core".
        Analyze("Profil\nErfaren\nKompetenser\nC#\nArbetslivserfarenhet\nDev\nUtbildning\nKTH")
            .CoreLeadIn.ShouldBeNull();
    }

    [Fact]
    public void Analyze_ShouldCarryThePrecedingHeadings_SoTheVerdictCanCiteThem()
    {
        // A count on its own is an opaque number attached to a judgement (§5). The rule needs the
        // user's OWN headings to name what stands ahead of her first core section.
        var leadIn = Analyze(
                "Intressen\nLöpning\nKompetenser\nC#\nKontakt\nanna@x.se\n"
                + "Arbetslivserfarenhet\nDev\nUtbildning\nKTH")
            .CoreLeadIn.ShouldNotBeNull();

        leadIn.Heading.ShouldBe("Kontakt");
        leadIn.PrecedingHeadings.ShouldBe("Intressen, Kompetenser");
        leadIn.Count.ShouldBe(2);
    }

    [Fact]
    public void Analyze_ShouldNameTheFirstCoreSection_NotTheDeepestOne()
    {
        // Three core sections are present; the measure is about the FIRST one the reader meets.
        // Naming the deepest instead would report a number the user cannot act on — she cannot move a
        // section above one that is already above it.
        var leadIn = Analyze(
                "Kompetenser\nC#\nArbetslivserfarenhet\nDev\nUtbildning\nKTH\nKontakt\nanna@x.se")
            .CoreLeadIn.ShouldNotBeNull();

        leadIn.Heading.ShouldBe("Arbetslivserfarenhet");
        leadIn.Count.ShouldBe(1);
    }
}
