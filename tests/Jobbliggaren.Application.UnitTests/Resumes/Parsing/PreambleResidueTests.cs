using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #844 — the preamble carrier. A CV that opens with a summary but NO "Profil" heading had that
/// prose dropped from <see cref="ParsedResumeContent"/> entirely: it reached no field, no DTO, no
/// guide, and the review engine (which reads the STRUCTURED content, never RawText) then told its
/// author, as a hard A8 Fail, that "Profiltext saknas helt."
///
/// <para>The carrier asserts NOTHING about what the text is (ADR 0071 — the engine never invents a
/// section the user did not write). These tests pin exactly that: what is carried, what is
/// subtracted, and — most importantly — that prose is returned VERBATIM, never rewritten.</para>
/// </summary>
public class PreambleResidueTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    // ── The bug itself ──────────────────────────────────────────────────────────────

    private const string UnheadedSummaryCv =
        """
        Anna Andersson
        anna.andersson@example.com
        070-123 45 67
        Göteborg

        Erfaren backend-utvecklare med tio år i betalbranschen. Jag bygger driftsäkra
        tjänster i .NET och trivs närmast produktionen.

        Arbetslivserfarenhet
        Backend-utvecklare — Acme AB
        2021 - 2024
        Byggde betaltjänster i .NET.

        Utbildning
        Civilingenjör — KTH
        2016 - 2021
        """;

    [Fact]
    public void Segment_UnheadedSummary_IsCarriedInPreamble_NotDropped()
    {
        var content = _sut.Segment(UnheadedSummaryCv).Content;

        content.Preamble.ShouldNotBeNull();
        content.Preamble.ShouldContain("betalbranschen");
        content.Preamble.ShouldContain("driftsäkra");
    }

    [Fact]
    public void Segment_UnheadedSummary_IsNeverClassifiedAsProfile()
    {
        // The whole doctrine in one assertion: the engine DESCRIBES (carries the text), it does not
        // CLASSIFY (call it a Profil). Assigning it to Profile would mint a section identity out of
        // position + shape — the engine inventing a section the user did not write (ADR 0071), and
        // it would route an address block or OCR noise into A7/A9's prose corpus.
        _sut.Segment(UnheadedSummaryCv).Content.Profile.ShouldBeNull();
    }

    [Fact]
    public void Segment_UnheadedSummary_ContactIsStillFullyHarvested()
    {
        // The carrier must not cannibalise the contact fields: everything an extractor claims is
        // SUBTRACTED from the residue, which is what makes "we could not account for this" true.
        var contact = _sut.Segment(UnheadedSummaryCv).Content.Contact;

        contact.FullName.ShouldBe("Anna Andersson");
        contact.Email.ShouldBe("anna.andersson@example.com");
        contact.Phone.ShouldBe("070-123 45 67");
        contact.Location.ShouldBe("Göteborg");
    }

    [Fact]
    public void Segment_UnheadedSummary_PreambleCarriesNoContactMaterial()
    {
        var preamble = _sut.Segment(UnheadedSummaryCv).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.ShouldNotContain("Anna Andersson");
        preamble.ShouldNotContain("anna.andersson@example.com");
        preamble.ShouldNotContain("070-123 45 67");
        preamble.ShouldNotContain("Göteborg");
    }

    // ── The rail / sidebar CV: everything is consumed ───────────────────────────────
    //
    // A two-column PDF linearizes its contact rail onto ONE line. This is the shape that makes a
    // line-level subtraction useless (the whole rail would leak into the carrier) — and the shape
    // on which DetectName was, until #844, returning NULL: IsNameLike rejects any line matching
    // EmailRegex, so the raw rail line was thrown away wholesale.

    private const string RailCv =
        """
        Anna Andersson | anna.andersson@example.com | 070-123 45 67 | Göteborg

        Arbetslivserfarenhet
        Backend-utvecklare — Acme AB
        2021 - 2024
        Byggde betaltjänster i .NET.
        """;

    [Fact]
    public void Segment_RailContactLine_LeavesNoPreamble()
    {
        // Mutation target: make the subtraction consume NOTHING → the rail leaks into the carrier,
        // A8 goes NotAssessed for essentially every CV, and the honesty arm degenerates into noise.
        _sut.Segment(RailCv).Content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void Segment_RailContactLine_StillFindsTheName()
    {
        // A LIVE defect on main before #844: the rail line contains an e-mail, so IsNameLike
        // rejected it and FullName came back null on the most common two-column layout. The residue
        // runs BEFORE DetectName, so DetectName sees the surviving fragment "Anna Andersson".
        _sut.Segment(RailCv).Content.Contact.FullName.ShouldBe("Anna Andersson");
    }

    [Fact]
    public void Segment_RailContactLine_StillFindsTheCity()
    {
        // The other half of the same live defect: FromBareMunicipality required a WHOLE line to be a
        // kommun, so a rail CV lost the city too. It is fixed here BY NECESSITY, not as a bonus: the
        // subtraction CONSUMES the "Göteborg" fragment, so if rung 3 could not also read it
        // fragment-wise, the city would be claimed by the subtraction and harvested by nobody —
        // landing in no field at all, and making the carrier's contract false.
        _sut.Segment(RailCv).Content.Contact.Location.ShouldBe("Göteborg");
    }

    // ── Prose is returned VERBATIM — the engine never hands back text it rewrote ────

    [Fact]
    public void Segment_ProseLineContainingAnEmail_SurvivesWHOLE_EmailIncluded()
    {
        // The fragment is not WHOLLY consumed (an e-mail sits inside prose), so it is kept intact.
        // We never punch a hole in prose we keep — a partially-scrubbed sentence would be the engine
        // rewriting the user's words.
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com

            Kontakta mig gärna på anna@example.com om du vill veta mer om mina projekt.

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var preamble = _sut.Segment(cv).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.ShouldBe("Kontakta mig gärna på anna@example.com om du vill veta mer om mina projekt.");
    }

    [Fact]
    public void Segment_ProseWithCommas_KeepsItsOwnPunctuation()
    {
        // The line fragments on commas, but NO fragment is consumed, so the line comes back byte-for
        // byte — commas and all. A subtraction that rebuilt the line from its fragments would quietly
        // eat the user's punctuation.
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com

            Erfaren undersköterska, tio år i yrket, van vid natt.

            Arbetslivserfarenhet
            Undersköterska — Vårdcentralen
            2015 - 2024
            """;

        _sut.Segment(cv).Content.Preamble
            .ShouldBe("Erfaren undersköterska, tio år i yrket, van vid natt.");
    }

    [Fact]
    public void Segment_ProseLineEndingInASeparator_KeepsThatSeparator()
    {
        // A REAL defect this test was written to kill. A trailing comma produces one EMPTY fragment.
        // While empty fragments counted as "consumed", that flipped the any-consumed flag and sent the
        // line down the REBUILD path — which returned it WITHOUT the user's own comma:
        //
        //     in:  "Erfaren undersköterska, tio år i yrket,"
        //     out: "Erfaren undersköterska, tio år i yrket"
        //
        // The engine handing back text it silently rewrote is exactly what the carrier exists to
        // refuse (ADR 0109: it DESCRIBES, it does not edit). Empty fragments are neutral: a line whose
        // only "consumption" is empty glue has consumed nothing, and must come back byte-for-byte.
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com

            Erfaren undersköterska, tio år i yrket,

            Arbetslivserfarenhet
            Undersköterska — Vårdcentralen
            2015 - 2024
            """;

        _sut.Segment(cv).Content.Preamble
            .ShouldBe("Erfaren undersköterska, tio år i yrket,");
    }

    [Fact]
    public void Segment_PreambleOfOnlySeparators_CarriesNothing()
    {
        // A decorative rule line ("| | |", "•••") is glue and nothing else. It must not become a
        // "preamble" — that would push A8 to NotAssessed on a CV that has no summary at all, turning
        // the honesty arm into noise.
        const string cv =
            """
            Anna Andersson
            anna@example.com
            | | |

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        _sut.Segment(cv).Content.Preamble.ShouldBeNull();
    }

    // ── The label-prefix rule (FORM), and its narrow gate ───────────────────────────

    [Fact]
    public void Segment_LabelledContactLines_LeaveNoOrphanedLabel()
    {
        // "E-post: anna@x.se" — after the span is subtracted only the prefix "E-post:" remains, so
        // the whole fragment is glue. Without this rule the orphaned labels would be a FALSE
        // preamble on a very common CV shape, and A8 would go NotAssessed for no reason.
        const string cv =
            """
            Anna Andersson
            E-post: anna.andersson@example.com
            Telefon: 070-123 45 67

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        _sut.Segment(cv).Content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void Segment_ColonProseContainingAnEmail_IsKeptWHOLE_LabelIncluded()
    {
        // The narrowing that keeps the label rule from eating content: the prefix is glue ONLY when
        // NOTHING BUT the prefix survives the subtraction. Here "se ... för exempel" survives, so the
        // fragment is content and is kept whole — label included. Bias: unsure ⇒ KEEP.
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com

            Portfolio: se anna@example.com för exempel på mitt arbete.

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var preamble = _sut.Segment(cv).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.ShouldContain("Portfolio:");
        preamble.ShouldContain("för exempel på mitt arbete");
    }

    [Fact]
    public void Segment_ColonProseWithNoContactSpan_IsNeverTouched()
    {
        // The consumed-span gate: no contact span in the fragment ⇒ the label rule never fires, so a
        // prose line that merely contains a colon cannot be mistaken for an orphaned label.
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com

            Min styrka: att leda team genom förändring.

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        _sut.Segment(cv).Content.Preamble
            .ShouldBe("Min styrka: att leda team genom förändring.");
    }

    [Fact]
    public void Segment_ColonTerminatedLineWithNoContact_IsKept_NotSilentlyDeleted()
    {
        // The case the consumed-span gate ACTUALLY protects, and the one a weaker test missed: a
        // line that ENDS in a colon but holds no contact span at all — a heading the user wrote that
        // the lexicon does not know ("Mina styrkor:"). Without the gate, the label rule would see a
        // colon-terminated remainder, call the whole line glue, and DELETE it: the engine silently
        // discarding a line the user typed, which is #844's own defect in miniature.
        //
        // The gate is what makes "we only strip a label when a contact span proved the fragment was
        // contact material" true rather than merely intended.
        const string cv =
            """
            Anna Andersson
            anna@example.com

            Mina styrkor:
            Noggrann och trygg i stressade lägen.

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var preamble = _sut.Segment(cv).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.ShouldContain("Mina styrkor:");
        preamble.ShouldContain("Noggrann och trygg");
    }

    // ── Banners, and the honest-Fail case ──────────────────────────────────────────

    [Fact]
    public void Segment_CvBannerAbovethename_IsNotCarried()
    {
        // #428: "Curriculum Vitae" is document metadata, not content. It is a lexicon nameBanner and
        // therefore a subtraction term — carrying it would make the guide offer the user her own
        // document title as a candidate summary.
        const string cv =
            """
            Curriculum Vitae
            Anna Andersson
            anna@example.com

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        _sut.Segment(cv).Content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void Segment_CvWithNoSummaryAtAll_CarriesNothing_SoA8sFailStaysEarned()
    {
        // The arm that must NOT be withdrawn. When the preamble is fully accounted for, the absence
        // of a profile is genuinely OBSERVED, and A8's "Profiltext saknas helt." is earned. Deleting
        // this case would be a regression dressed as honesty.
        const string cv =
            """
            Anna Andersson
            anna@example.com
            070-123 45 67

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        _sut.Segment(cv).Content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void Segment_HeadedProfile_StillGoesToProfile_NotToPreamble()
    {
        // No regression on the normal shape: a CV that DOES head its summary is unaffected — the
        // text is a Profile section and the preamble is contact-only.
        const string cv =
            """
            Anna Andersson
            anna@example.com

            Profil
            Erfaren backend-utvecklare med fokus på betaltjänster.

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Profile.ShouldBe("Erfaren backend-utvecklare med fokus på betaltjänster.");
        content.Preamble.ShouldBeNull();
    }

    // ── The subtraction leaves the user's own text, not its debris ─────────────────

    [Fact]
    public void Segment_LineWhoseFIRSTItemIsConsumed_CarriesNoOrphanedGlue()
    {
        // The rail tests all consume the TAIL of a line and keep the head ("Anna Andersson | …").
        // Consume the HEAD instead and the glue reconstruction runs the other way: the surviving
        // fragment is preceded by a separator whose left-hand item no longer exists.
        //
        // That separator must NOT be emitted. It is not the user's text — it is a fragment of the
        // field we just removed, and Trim() cannot save us here (it strips whitespace, not "|"). A
        // carrier that opens with an orphaned pipe is the engine handing back debris from its own
        // subtraction, and the guide would offer her that debris as candidate summary text.
        // The consumed item leads the line — an e-mail, which is unambiguously contact material on any
        // line (a bare kommun is not: see Segment_CityOnANonContactLine_ReachesSOMEField_NeverVanishes).
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com | Erfaren undersköterska med tio års erfarenhet av natt.

            Arbetslivserfarenhet
            Undersköterska — Vårdcentralen
            2015 - 2024
            """;

        var preamble = _sut.Segment(cv).Content.Preamble;

        preamble.ShouldBe("Erfaren undersköterska med tio års erfarenhet av natt.");
    }

    [Fact]
    public void Segment_DigitRunTheSegmenterRefusesToCallAPhone_IsKept_NotSubtracted()
    {
        // THE sharing contract, stated as an observable: the residue subtracts EXACTLY what the
        // extractors recognise — no more. A pattern travels with its guard, so the residue's phone
        // arm re-applies IsPhoneShaped; drop that guard and the subtraction starts eating spans the
        // segmenter itself refuses to call a phone. (#2556: a personnummer and the end of an address are the
        // exception. PhoneNumberReader refuses them, and they are still subtracted.)
        //
        // This run is 20 digits — past E.164's 15 — so IsPhoneShaped rejects it and the segmenter
        // reports NO phone. If the residue ate it anyway, the line would reach no field at all: not
        // Phone (refused), not the carrier (subtracted). Text the user typed, silently gone — which
        // is #844's own defect, re-created inside #844's own fix.
        // The reference sits BELOW the contact block on purpose. Wedged BETWEEN the name and the
        // e-mail it would be inside the contact block and dropped by the position rule — a bound,
        // measured trade-off (see Segment_TaglineWedgedInsideTheContactBlock_IsDropped_AndCounted),
        // and a different guarantee from the one under test here. This test is about the SHARING
        // contract, so it puts the run where the position rule is not the variable.
        const string stampedReference = "0000 1234 5678 9012 3456";
        const string cv =
            $"""
            Anna Andersson
            anna.andersson@example.com

            {stampedReference}

            Arbetslivserfarenhet
            Undersköterska — Vårdcentralen
            2015 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        // The extractor's own verdict: this is not a phone.
        content.Contact.Phone.ShouldBeNull();

        // Therefore the subtraction may not claim it either.
        content.Preamble.ShouldNotBeNull();
        content.Preamble.ShouldContain(stampedReference);
    }

    [Fact]
    public void Segment_JobTitleAboveTheName_CarriesNeither_AndA8sFailStaysEarned()
    {
        // THE case that killed the name-guess design, and the reason the drop is positional.
        //
        // A very common layout puts the job title ABOVE the name. DetectName — which is not a
        // recogniser but the heuristic "first substantial line under 60 chars" — picks the TITLE. The
        // first design then deleted the title and CARRIED THE NAME: the carrier ends up holding the one
        // thing it must never hold, and the guide would offer the user her own name back as a candidate
        // summary.
        //
        // Position does what identity cannot: BOTH lines precede the e-mail, so both are inside the
        // contact block, both are dropped, and the carrier is empty — which is TRUE, because this CV
        // has no summary. A8's Fail is therefore earned, not guessed.
        const string cv =
            """
            Systemutvecklare
            Anna Andersson
            anna.andersson@example.com

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Preamble.ShouldBeNull();

        // #898 closed the ONE-TOKEN half of what this comment used to say out loud. Until then
        // DetectName still picked the TITLE on this layout — a pre-existing defect in the heuristic
        // ("first substantial line under 60 chars"), untouched by #844, pinned here as
        // ShouldBe("Systemutvecklare") so the layout could not look handled when only the carrier was.
        // The name question now has a real recogniser (ContactPatterns.TryPersonName):
        // "Systemutvecklare" is one token, so it is refused and the next line is recognised.
        //
        // And the same discipline applies to the half that is STILL open, so this comment does not
        // repeat the sin it was written to end: a TWO-token Title-Case title
        // ("Legitimerad Sjuksköterska") is shape-identical to a name and is still returned as one.
        // Pinned in Segment_TwoTokenJobTitleAboveTheName_StillReportsTheTitle_KnownResidual below.
        content.Contact.FullName.ShouldBe("Anna Andersson");
    }

    [Fact]
    public void Segment_TwoTokenJobTitleAboveTheName_StillReportsTheTitle_KnownResidual()
    {
        // The half of the job-title layout #898 did NOT close, pinned so the next person meets it as a
        // known residual rather than as a surprise — the standard this file set for itself before
        // #898 ("a test named for this layout must not quietly imply the layout is handled").
        //
        // "Legitimerad Sjuksköterska" is two capitalised tokens, no digit, no colon, no e-mail, under
        // the cap: formally identical to a name, and it wins because the preamble arm returns the
        // FIRST recognised candidate. Closing it would need a job-title lexicon (a different change
        // with a different risk profile) or refusing all two-token names (which is most names).
        //
        // The carrier half is unaffected and still correct: both lines precede the e-mail, so both are
        // inside the contact block and nothing is offered back to her as a summary.
        const string cv =
            """
            Legitimerad Sjuksköterska
            Anna Andersson
            anna.andersson@example.com

            Arbetslivserfarenhet
            Undersköterska — Vårdcentralen
            2015 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Contact.FullName.ShouldBe("Legitimerad Sjuksköterska");
        content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void Segment_CvBannerBelowTheContactBlock_IsSubtracted_NotCarried()
    {
        // The banner arm of IsConsumed — the line #898 rewrote — made observable. Every other banner
        // test puts the banner ABOVE the e-mail, where the POSITIONAL contact-block drop accounts for
        // it and the arm is dead weight in the test's eyes: disabling the arm entirely left all 17832
        // tests green (mutation-verified, test-writer 2026-07-25). Below the last consumed contact
        // line, only the arm can keep the document title out of the carrier the guide offers her back
        // as candidate summary text.
        const string cv =
            """
            Anna Andersson
            anna@example.com

            Curriculum Vitae
            Erfaren backend-utvecklare med tio år i betalbranschen.

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var preamble = _sut.Segment(cv).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.ShouldNotContain("Curriculum Vitae");
        preamble.ShouldContain("betalbranschen");
    }

    [Fact]
    public void Segment_SurnameFirstName_IsRefused_NotTruncated()
    {
        // An HONEST decline, pinned rather than hidden. NameCandidates yields FRAGMENTS (it must:
        // handing DetectName the rebuilt segment fabricated "Anna Andersson | linkedin.com/in/anna" as a
        // name). The comma is a separator, so "Andersson, Anna" splits into two one-token fragments.
        //
        // Before #898 the heuristic took the first of them and reported "Andersson" — half a name, in a
        // field labelled namn. The recogniser requires 2-4 tokens, so it refuses both fragments and the
        // name comes back NULL: the gap reaches the user through ParsedGapSummary.HasFullName,
        // ContactConfidence drops, and B3 warns. She fills it in (ADR 0040 propose-and-approve).
        //
        // Half an answer is worse than a declared gap, because a half answer is indistinguishable from
        // a whole one at the point of use. The same fragment split still makes
        // "Anna Andersson, Undersköterska" resolve to "Anna Andersson" rather than carrying the job
        // title into the name field — that half of the trade is unchanged.
        const string cv =
            """
            Andersson, Anna
            anna.andersson@example.com

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        _sut.Segment(cv).Content.Contact.FullName.ShouldBeNull();
    }

    // ── The accepted residual, made visible ────────────────────────────────────────

    [Fact]
    public void Segment_TaglineWedgedInsideTheContactBlock_IsDropped_AndCounted()
    {
        // THE COST OF THE POSITION RULE, pinned in the open rather than left as a footnote.
        //
        // The contact block runs to the last line a recogniser consumed anything on. A tagline wedged
        // BETWEEN the name and the e-mail is therefore inside it, and it is DROPPED. That is a real
        // discard of text the user wrote — the only one this engine makes — and it was accepted
        // deliberately: the alternative (drop by name-guess) deleted a job title on one common layout
        // and the first line of the user's summary on another, which is #844's own bug.
        //
        // It is bounded and it is COUNTED. A count is not an apology — it is what turns "rare, we
        // think" into a number we can read off production and act on. If this ever goes red because the
        // drop got wider, that is exactly the alarm it exists to raise.
        const string cv =
            """
            Anna Andersson
            Systemutvecklare med fokus på betalningar
            anna.andersson@example.com

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var result = _sut.Segment(cv);

        result.Content.Preamble.ShouldBeNull();

        var profile = result.Confidence.Sections.First(s => s.Kind == ParsedSectionKind.Profile);
        profile.Evidence.ShouldContain(e => e.Contains("as contact-block material"));

        // A COUNT — never the text. This evidence rides parse_confidence, which is NOT encrypted.
        string.Join(" ", profile.Evidence).ShouldNotContain("Systemutvecklare");
    }

    [Fact]
    public void Segment_RailLineCarryingBOTHContactAndSummary_KeepsTheSummary()
    {
        // #844's own bug, on #844's own motivating layout. A rail line can BOTH end the contact block
        // and carry the user's summary. A LINE-granular position rule drops that summary and A8 goes
        // straight back to "Profiltext saknas helt." — the exact false Fail this whole change exists to
        // kill, re-created inside its own fix. The contact block therefore ends at the last consumed
        // FRAGMENT, and text after it on the same line survives.
        const string cv =
            """
            Anna Andersson | anna.andersson@example.com | Göteborg | Erfaren undersköterska med tio år i yrket

            Arbetslivserfarenhet
            Undersköterska — Vårdcentralen
            2015 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Preamble.ShouldBe("Erfaren undersköterska med tio år i yrket");

        // And the contact fields are still harvested from the same line — the name is not fabricated
        // out of the rebuilt remainder.
        content.Contact.FullName.ShouldBe("Anna Andersson");
        content.Contact.Email.ShouldBe("anna.andersson@example.com");
        content.Contact.Location.ShouldBe("Göteborg");
    }

    [Fact]
    public void Segment_CityOnANonContactLine_ReachesSOMEField_NeverVanishes()
    {
        // THE CONTRACT, as an observable: the subtraction and the extractor must AGREE about what is
        // contact material. When they disagree, a city is CLAIMED BY THE SUBTRACTION AND HARVESTED BY
        // NOBODY — absent from Location, absent from the carrier, present in NO FIELD AT ALL. That is
        // the silent loss this entire change exists to end, and it would have been introduced by the
        // very gate written to prevent the employer's-city fabrication. One rule, two call sites.
        //
        // "Göteborg | Erfaren undersköterska…" carries no contact span, so the city is NOT read as her
        // home (honest-absent — we cannot know). It must therefore survive in the carrier, verbatim.
        const string cv =
            """
            Göteborg | Erfaren undersköterska med tio års erfarenhet av natt

            Arbetslivserfarenhet
            Undersköterska — Vårdcentralen
            2015 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        // Not asserted as her home — the line never identified itself as contact material.
        content.Contact.Location.ShouldBeNull();

        // But NOT thrown away either. It is carried, whole.
        content.Preamble.ShouldNotBeNull();
        content.Preamble.ShouldContain("Göteborg");
        content.Preamble.ShouldContain("Erfaren undersköterska");
    }

    // ── The subtraction and the extractor must AGREE — on ALL four arms ────────────
    //
    // The design claims "one rule, two call sites". It was true for the kommun arm and FALSE for the
    // other two: IsConsumed evaluated every arm FRAGMENT-wise while the extractor read labels and
    // postal codes LINE-wise. Sharing the PATTERN does not share the evaluation SCOPE — and the scope
    // is where they drift. Each test below is a city that reached NO FIELD AT ALL, or an e-mail that
    // reached the Ort field.

    [Fact]
    public void Segment_PostalCodeMidRail_ReachesTheLocationField_NotOblivion()
    {
        // PostalCodeCity is $-anchored, so on a rail line the city group cannot cross the "|" and a
        // whole-line read NEVER matches. The residue, evaluating per fragment, matched and CONSUMED it.
        // Result: Location null, Preamble null — the address existed in no field at all, and whether it
        // survived depended on where the user happened to put the city on her rail.
        const string cv =
            """
            Anna Andersson | 412 58 Göteborg | anna.andersson@example.com

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Contact.Location.ShouldBe("Göteborg");
        content.Contact.Email.ShouldBe("anna.andersson@example.com");
        content.Contact.FullName.ShouldBe("Anna Andersson");
    }

    [Fact]
    public void Segment_LabelledCityMidRail_DoesNotSwallowTheEmailIntoTheOrtField()
    {
        // TryLabelledValue splits on the FIRST colon of whatever it is handed. Handed the whole rail
        // line, "Ort: Göteborg | anna@x.se" yields the value "Göteborg | anna@x.se" — under the 40-char
        // cap, so it was stored VERBATIM as the person's Ort. Her e-mail address, in the city field.
        // (A live defect that predates #844; the fragment-wise read fixes it.)
        const string cv =
            """
            Ort: Göteborg | anna.andersson@example.com

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var location = _sut.Segment(cv).Content.Contact.Location;

        location.ShouldNotBeNull();
        location.ShouldBe("Göteborg");
        location.ShouldNotContain("@");
    }

    [Fact]
    public void Segment_LabelNotFirstOnTheRail_StillResolves()
    {
        // The other direction of the same defect: line-wise, the label parsed as "anna | ort", which
        // matches no known label — so the extractor found nothing while the subtraction consumed the
        // fragment anyway. Claimed by the subtraction, harvested by nobody.
        const string cv =
            """
            Anna Andersson | Ort: Göteborg | anna.andersson@example.com

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        _sut.Segment(cv).Content.Contact.Location.ShouldBe("Göteborg");
    }

    // ── A rule with two normalisers IS two rules ───────────────────────────────────
    //
    // Five separate defects in this PR had ONE root: the subtraction and the extractor asked the same
    // question with different normalisation. Every time the agreement was ASSERTED in a comment instead
    // of DERIVED from the form, it broke. Normalisation now travels INSIDE the recogniser
    // (ContactPatterns.TryLabelledValue / IsBarePlace), so a call site cannot forget it.

    [Fact]
    public void Segment_HyphenBulletedLabel_TheCityReachesTheLocationField()
    {
        // "- Ort: Göteborg" — an ASCII hyphen is what a PDF/OCR extractor most often emits for a sidebar
        // bullet. The subtraction trimmed the glue, read the label "ort" and CONSUMED the line; the
        // extractor did NOT trim, read the label "- ort", matched nothing, and returned null. The city
        // was claimed by one side and harvested by neither: it reached NO FIELD AT ALL.
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com
            - Ort: Göteborg

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        _sut.Segment(cv).Content.Contact.Location.ShouldBe("Göteborg");
    }

    [Fact]
    public void Segment_BulletedKommun_IsContactMaterial_SoA8sEarnedFailSurvives()
    {
        // "• Göteborg" — the bullet IS a separator, so a fragments.Count test called this a TWO-item
        // line, the bare-kommun arm declined to consume it, and the line survived into the carrier.
        // Preamble then went non-null on a CV with NO summary at all, and A8 WITHDREW an earned Fail —
        // the one arm the rule says must never be withdrawn ("a regression dressed as honesty").
        //
        // "Is this line one item?" is a question about SURVIVING fragments, never about separator glyphs.
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com
            • Göteborg

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Contact.Location.ShouldBe("Göteborg");
        content.Preamble.ShouldBeNull();
    }

    /// <summary>
    /// THE agreement, enumerated over the FORMS rather than the instances — which is the lesson this PR
    /// paid for seven times over.
    ///
    /// <para>The glyph sets do not coincide:</para>
    /// <list type="table">
    /// <item><c>-  *  –  —</c> are GLUE but not separators</item>
    /// <item><c>•  ·  |</c> are BOTH</item>
    /// <item><c>,  ;</c> are SEPARATORS but not glue</item>
    /// </list>
    ///
    /// <para>Every one of these lines is a bare kommun that a human reads as "Göteborg". The subtraction
    /// and the extractor must reach the SAME verdict on each — otherwise the city is claimed by one side
    /// and harvested by neither, and it reaches NO FIELD AT ALL. That "• Göteborg" once worked was a
    /// COINCIDENCE (the bullet sits in both sets); a trailing comma exposed it.</para>
    ///
    /// <para>#2347 adds the casing forms: a name in capitals is a place on a line written in capitals,
    /// on both sides, and it is harvested verbatim.</para>
    /// </summary>
    [Theory]
    [InlineData("Göteborg", "Göteborg")]        // plain
    [InlineData("• Göteborg", "Göteborg")]      // glue AND separator
    [InlineData("- Göteborg", "Göteborg")]      // glue only (what a PDF/OCR extractor emits for a bullet)
    [InlineData("* Göteborg", "Göteborg")]      // glue only
    [InlineData("Göteborg,", "Göteborg")]       // separator only, TRAILING — the form that broke the coincidence
    [InlineData("Göteborg;", "Göteborg")]       // separator only, trailing
    [InlineData("Göteborg |", "Göteborg")]      // both, trailing
    [InlineData("· Göteborg ·", "Göteborg")]    // both, on both ends
    [InlineData(", Göteborg", "Göteborg")]      // separator only, leading
    [InlineData("* - Göteborg", "Göteborg")]    // TWO glue runs split by a space — only equal under an IDEMPOTENT trim
    [InlineData("- - Göteborg", "Göteborg")]    // same, same glyph
    [InlineData("GÖTEBORG", "GÖTEBORG")]        // capitals, on a line written in capitals
    [InlineData("• GÖTEBORG", "GÖTEBORG")]      // capitals behind glue AND separator
    [InlineData("GÖTEBORG,", "GÖTEBORG")]       // capitals, trailing separator
    public void Segment_BareKommunInAnyGlueOrSeparatorForm_ReachesTheLocationField(string cityLine, string expected)
    {
        var cv =
            $"""
            Anna Andersson
            anna.andersson@example.com
            {cityLine}

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        // Claimed by the extractor …
        content.Contact.Location.ShouldBe(expected);

        // … and therefore consumed by the subtraction, so it is not ALSO sitting in the carrier. The
        // carrier being null here is what keeps A8's earned Fail alive on a CV with no summary.
        content.Preamble.ShouldBeNull();
    }

    // #2347 (R2, C-3 (c)): on a contact rail written in capitals, a place in capitals is harvested by
    // the extractor as the subtraction consumes it.
    [Fact]
    public void Segment_CapitalsPlaceOnARailWrittenInCapitals_ReachesTheLocationField()
    {
        const string cv =
            """
            TESTA TESTSSON | 070-000 00 00 | GÖTEBORG

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Contact.Location.ShouldBe("GÖTEBORG");
        content.Preamble.ShouldBeNull();
    }

    // #2347 (senior-cto-advisor 2026-11-29, R2 and C-3 (c)): the other half of the same agreement. A
    // name in lower case or in another mix of cases is no place, and a name in capitals inside mixed
    // text is an abbreviation, so NEITHER side reads a place: the extractor harvests nothing, the
    // subtraction consumes nothing, and the text is carried verbatim.
    [Theory]
    [InlineData("göteborg", "göteborg")]
    [InlineData("• göteborg", "• göteborg")]
    [InlineData("GöteBorg", "GöteBorg")]
    [InlineData("vi", "vi")]
    [InlineData("testa.testsson@example.com | GÖTEBORG", "GÖTEBORG")]
    public void Segment_PlaceNotWrittenAsTheListOrInCapitalsOnACapitalsLine_IsClaimedByNeitherSide(
        string line, string carried)
    {
        var cv =
            $"""
            Testa Testsson
            070-000 00 00
            {line}

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Contact.Location.ShouldBeNull();
        content.Preamble.ShouldBe(carried);
    }

    // #2347 (R2, C-3 (a), addendum 5): a name stacked over the preamble's first two lines below any
    // name banner, each a single word written capitalised or in capitals, is never a place, on either
    // side. The extractor reads the real Ort below it, and the subtraction consumes neither name line,
    // so both are dropped by position, counted. A word in lower case is no name word, and no place either.
    [Theory]
    [InlineData("ÅSA", "LINDQVIST", "Göteborg", 2)]
    [InlineData("Åsa", "Lindqvist", "Göteborg", 2)]
    [InlineData("LINDQVIST", "ÅSA", "Göteborg", 2)]
    [InlineData("LINDQVIST", "ÅSA|070-0000000", "Göteborg", 2)] // a single word that is also a rail
    [InlineData("ÅSA", "Lindqvist", "Göteborg", 2)]
    [InlineData("Åsa", "LINDQVIST", "Göteborg", 2)]
    [InlineData("Anna-Karin", "Lund", "Göteborg", 2)]
    public void Segment_StackedNameAboveTheContactLines_IsAPlaceOnNeitherSide(
        string first, string second, string expectedLocation, int droppedLines)
    {
        var cv =
            $"""
            {first}
            {second}
            asa.lindqvist@example.com
            Göteborg

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var result = _sut.Segment(cv);

        result.Content.Contact.Location.ShouldBe(expectedLocation);
        result.Content.Preamble.ShouldBeNull();
        result.Confidence.Sections.First(s => s.Kind == ParsedSectionKind.Profile).Evidence
            .ShouldContain($"text dropped from {droppedLines} line(s) as contact-block material");
    }

    // Addendum 5, Q-C: a banner above a stacked name is skipped, so its first word is never the Ort.
    [Theory]
    [InlineData("CURRICULUM VITAE")]
    [InlineData("Meritförteckning")]
    public void Segment_StackedNameBelowANameBanner_IsAPlaceOnNeitherSide(string banner)
    {
        var content = _sut.Segment(
            $"{banner}\nÅSA\nLINDQVIST\nasa.lindqvist@example.com\nGöteborg\n\nArbetslivserfarenhet\n"
            + "Utvecklare — Acme AB\n2021 - 2024").Content;

        content.Contact.Location.ShouldBe("Göteborg");
        content.Preamble.ShouldBeNull();
    }

    // Accepted and known (addendum 5): a name part in lower case is no name word, so the town in
    // capitals below it is read as the Ort.
    [Fact]
    public void Segment_LowerCaseNameWordAboveATownInCapitals_GivesThatTown_AcceptedAndKnown() =>
        _sut.Segment("anna\nLUND\nanna.lund@example.com\n\nArbetslivserfarenhet\nUtvecklare — Acme AB\n2021 - 2024")
            .Content.Contact.Location.ShouldBe("LUND");

    // Accepted and known (addendum 5, Q-B): a name part with an inner capital and no hyphen is no name
    // word either, so the town in capitals below it is read as the Ort.
    [Fact]
    public void Segment_NameWordWithAnInnerCapitalAboveATownInCapitals_GivesThatTown_AcceptedAndKnown() =>
        _sut.Segment("McKenzie\nLUND\nmckenzie.lund@example.com\n\nArbetslivserfarenhet\nUtvecklare — Acme AB\n2021 - 2024")
            .Content.Contact.Location.ShouldBe("LUND");

    // The case rule (R2): a name written in lower case is no stacked name and no place, so the Ort below
    // it is read and both name lines are dropped with the contact block.
    [Fact]
    public void Segment_NameInLowerCaseAboveTheContactLines_IsNoPlace_AndTheOrtBelowIsRead()
    {
        var result = _sut.Segment(
            "åsa\nlindqvist\nasa.lindqvist@example.com\nGöteborg\n\nArbetslivserfarenhet\nUtvecklare — Acme AB\n2021 - 2024");

        result.Content.Contact.Location.ShouldBe("Göteborg");
        result.Content.Preamble.ShouldBeNull();
        result.Confidence.Sections.First(s => s.Kind == ParsedSectionKind.Profile).Evidence
            .ShouldContain("text dropped from 2 line(s) as contact-block material");
    }

    [Fact]
    public void Segment_CityFollowedByCountry_IsClaimedByNeitherSide()
    {
        // The other side of the same predicate: "Göteborg, Sverige" is genuinely TWO items, so it is not
        // a bare kommun. Both sides must decline — the subtraction must not eat it, and the extractor
        // must not claim it. Honest-absent, and carried, rather than confidently-wrong.
        const string cv =
            """
            Anna Andersson

            Göteborg, Sverige

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        content.Contact.Location.ShouldBeNull();
        content.Preamble.ShouldNotBeNull();
        content.Preamble.ShouldContain("Göteborg, Sverige");
    }

    // ── The confidence block is NOT a PII channel ──────────────────────────────────

    [Fact]
    public void Segment_UnheadedSummary_ProfileEvidenceCitesACount_NeverTheCarriedText()
    {
        // #844 made the preamble an INPUT to ProfileConfidence for the first time — and
        // ParseConfidence is the one place in this aggregate that is NOT encrypted:
        // ParsedResumeConfiguration stores it as "Non-PII metadata — plain jsonb"
        // (parse_confidence), and GetParsedResumeMapper hands the evidence strings straight out
        // through SectionConfidenceDto to the API.
        //
        // So a single interpolated string here would write CV prose — from the most
        // personnummer-dense region of the document — into a plaintext column and an HTTP
        // response, past the encryption pipeline that exists precisely to stop that (ADR 0074
        // Invariant 3, CLAUDE.md §5). The COUNT is the entire firewall. Nothing else is stopping it.
        var result = _sut.Segment(UnheadedSummaryCv);
        var profile = result.Confidence.Sections.Single(s => s.Kind == ParsedSectionKind.Profile);

        // Positive control: there really IS carried text, so the assertions below are not vacuous.
        result.Content.Preamble.ShouldNotBeNull();
        result.Content.Preamble.ShouldContain("betalbranschen");

        // The level is literally true and stays NotFound — no heading was detected. Stretching it to
        // Degraded would corrupt that level's meaning ("heading matched, empty block").
        profile.Level.ShouldBe(SectionConfidenceLevel.NotFound);

        // The signal the user needs: SOMETHING was carried. Without it she is left believing her
        // summary simply was not there.
        profile.Evidence.ShouldContain(e => e.Contains("unclassified", StringComparison.Ordinal));

        // The firewall: not one word of her CV, anywhere in the confidence block.
        var allEvidence = string.Join(
            " ", result.Confidence.Sections.SelectMany(s => s.Evidence));

        allEvidence.ShouldNotContain("betalbranschen");
        allEvidence.ShouldNotContain("driftsäkra");
        allEvidence.ShouldNotContain("Anna Andersson");
        allEvidence.ShouldNotContain("anna.andersson@example.com");
    }

    // ── The pathological bound ─────────────────────────────────────────────────────

    [Fact]
    public void Segment_HeadinglessCv_TruncatesOnALineBoundary_NeverMidSentence()
    {
        // The cap is a REAL content loss (RawText is not exposed in ParsedResumeDetailDto), so what
        // survives it must at least be text the user recognises as her own. A hard cut at char 2000
        // ends mid-word, and the guide would then offer her a half-sentence as candidate summary
        // text — the engine handing back a string she never wrote.
        //
        // The existing cap test asserts only length <= MaxPreambleChars, which a hard cut satisfies
        // perfectly. The line-boundary rule is what makes the truncation honest, and it needs its
        // own pin.
        //
        // The line is deliberately over the name recogniser's 60-char cap (ContactPatterns
        // .MaxNameLength — the same cap the pre-#898 heuristic carried), so no line is claimed as the
        // name and every carried line must be a WHOLE source line.
        const string line = "Erfaren undersköterska med tio års erfarenhet av natt och trygg vård.";
        var giant = string.Join('\n', Enumerable.Repeat(line, 200));

        var preamble = _sut.Segment(giant).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.Length.ShouldBeLessThanOrEqualTo(PreambleResidue.MaxPreambleChars);
        preamble.Split('\n').ShouldAllBe(carried => carried == line);

        // AND the cap must be FILLED, not merely respected. Without a lower bound, "keep only the FIRST
        // line" — which throws away 96% of the carried text — satisfies every assertion above: each
        // carried line == line, one line, comfortably under the cap, not null. A truncation test in a PR
        // whose entire subject is silent content loss must be able to detect TOTAL content loss.
        preamble.Length.ShouldBeGreaterThan(PreambleResidue.MaxPreambleChars - line.Length - 1);
    }

    [Fact]
    public void Segment_HeadinglessCv_CarriesAtMostTheCap()
    {
        // A CV with NO headings has a preamble of the WHOLE document (PreambleLines takes
        // lines.Take(lines.Length)), which would duplicate the entire CV into the encrypted JSON
        // shadow. Truncation here is a REAL content loss — RawText is not exposed in the DTO — so the
        // bound exists to refuse to allocate for a pathological document, not because it is lossless.
        const string line = "Lorem ipsum dolor sit amet consectetur adipiscing elit sed do eiusmod.";
        var giant = string.Join('\n', Enumerable.Repeat(line, 200));

        var preamble = _sut.Segment(giant).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.ShouldStartWith(line);
        preamble.Length.ShouldBeLessThanOrEqualTo(PreambleResidue.MaxPreambleChars);

        // The cap must be FILLED, not merely respected — see the sibling test. "Not null and under the
        // cap" is satisfied by the empty string and by a single surviving line.
        preamble.Length.ShouldBeGreaterThan(PreambleResidue.MaxPreambleChars - line.Length - 1);
    }

    [Theory]
    [InlineData(1989, "811218-98765")]
    // Fullwidth digits: the scan reads \p{Nd}, not ASCII digits only.
    [InlineData(1989, "\uFF18\uFF11\uFF11\uFF12\uFF11\uFF18-\uFF19\uFF18\uFF17\uFF16\uFF15")]
    public void Segment_HeadinglessParagraphHardCut_NeverMintsAPersonnummerTheWholeTextLacks(
        int proseLength, string run)
    {
        // Premise: a DOCX paragraph with no line break and no text box in it is ONE extracted line, so a
        // headingless CV whose first paragraph passes the cap reaches the hard cut. The cap falls
        // inside a digit run the scan of the whole text rejects on its trailing-digit boundary. The
        // carried prefix must not hold a personnummer the scan of the whole text did not: the
        // promote-time guard reads the carrier, the import scan never did.
        AssertTheHardCutMintsNothing(proseLength, run);
    }

    // The scan strips some characters before it reads, so they do not end a digit run. The oracle is
    // the Domain normalizer itself, over every UTF-16 unit, never a list kept here: a character it
    // starts stripping joins these rows, in three places, with nothing to update.
    public static TheoryData<string, int> CharactersTheScanStrips()
    {
        var data = new TheoryData<string, int>();
        for (var codePoint = 0; codePoint <= char.MaxValue; codePoint++)
        {
            var c = (char)codePoint;
            if (char.IsSurrogate(c)
                || PersonnummerTextNormalizer.Normalize(
                    "1" + c + "1", PersonnummerGapProfile.ExtractedDocumentText) != "11")
                continue;
            data.Add("right after the cut", codePoint);
            data.Add("right before the cut", codePoint);
            data.Add("inside the run before the cut", codePoint);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(CharactersTheScanStrips))]
    public void Segment_HeadinglessParagraphHardCut_ReadsEveryCharacterTheScanStripsAsPartOfTheRun(
        string place, int codePoint)
    {
        var c = ((char)codePoint).ToString();
        var (proseLength, run) = place switch
        {
            "right after the cut" => (1989, "811218-9876" + c + "5"),
            "right before the cut" => (1988, "811218-9876" + c + "5"),
            _ => (1987, "811218-9876" + c + "54"),
        };

        AssertTheHardCutMintsNothing(proseLength, run);
    }

    [Fact]
    public void Segment_HeadinglessParagraphHardCut_NeverLeavesALoneHighSurrogate()
    {
        // The cap falls between the two halves of an astral character (an emoji in a CV header).
        var prose = Prose(1999);
        var cv = prose + "\uD83D\uDE00 och fler rader utan rubrik.";

        _sut.Segment(cv).Content.Preamble.ShouldBe(prose.TrimEnd());
    }

    [Fact]
    public void Segment_HeadinglessParagraphHardCut_CarriesTheHeadWhenOnlyAFormatCharacterFollowsIt()
    {
        // A digit at the cap and nothing after it but a character the scan strips: there is no digit
        // on the far side, so nothing is cut back, and nothing reads past the end of the text.
        var prose = Prose(1999);
        var cv = prose + "7\u200B";

        _sut.Segment(cv).Content.Preamble.ShouldBe(prose + "7");
    }

    [Fact]
    public void Segment_HeadinglessParagraphOfProsePastTheCap_CutsAtTheCap()
    {
        var cv = Prose(2100);

        _sut.Segment(cv).Content.Preamble.ShouldBe(cv[..PreambleResidue.MaxPreambleChars].TrimEnd());
    }

    [Fact]
    public void Segment_HeadinglessParagraphOfOnlyDigitsPastTheCap_CarriesAPrefixTheScanPasses()
    {
        // The digit run starts the text, so there is nowhere outside it to cut: the scan decides.
        var cv = new string('1', PreambleResidue.MaxPreambleChars + 1);

        var preamble = _sut.Segment(cv).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.ShouldNotBeEmpty();
        cv.ShouldStartWith(preamble);
        ScanCount(preamble).ShouldBe(0);
    }

    [Fact]
    public void Segment_HeadinglessParagraphOfTenDigitsDilutedPastTheCap_CarriesTheLongestPrefixTheScanPasses()
    {
        // Ten digits of a personnummer spread by characters the scan strips, the eleventh past the
        // cap: the whole text is an eleven-digit run to the scan, while the head alone would be the
        // personnummer. The run starts the text, so the scan decides what is carried.
        var filler = new string('\u200B', 200);
        var cv = string.Join(filler, "8112189876".Select(d => d.ToString()));
        cv += new string('\u200B', PreambleResidue.MaxPreambleChars - cv.Length) + "5 och fler rader.";

        ScanCount(cv).ShouldBe(0);

        var preamble = _sut.Segment(cv).Content.Preamble;

        preamble.ShouldNotBeNull();
        preamble.ShouldNotBeEmpty();
        cv.ShouldStartWith(preamble);
        ScanCount(preamble).ShouldBe(0);
        ScanCount(cv[..(preamble.Length + 1)]).ShouldBe(1);
    }

    private void AssertTheHardCutMintsNothing(int proseLength, string run)
    {
        var prose = Prose(proseLength);
        var cv = prose + run + " och fler rader utan rubrik.";

        ScanCount(cv).ShouldBe(0);

        var preamble = _sut.Segment(cv).Content.Preamble;

        preamble.ShouldNotBeNull();
        cv.ShouldStartWith(preamble);
        preamble.ShouldStartWith(prose);
        ScanCount(preamble).ShouldBe(0);
    }

    // Prose with no line break and no digit, ending in a space, of exactly `length` characters.
    private static string Prose(int length)
    {
        const string sentence = "Erfaren undersköterska med tio års erfarenhet av natt och trygg vård ";
        return string.Concat(Enumerable.Repeat(sentence, 40))[..(length - 1)] + " ";
    }

    private static int ScanCount(string text) =>
        PersonnummerScanner.Scan(
            PersonnummerTextNormalizer.Normalize(text, PersonnummerGapProfile.ExtractedDocumentText)).Count;

    // ── Back-compat: the artifact is an encrypted JSON shadow (ADR 0095 D-D) ───────

    [Fact]
    public void ParsedResumeContent_LegacyJsonWithoutPreambleKey_BindsToNull()
    {
        // Rows written before #844 simply have no "preamble" key. The additive trailing ctor
        // parameter takes its default. No migration, no backfill — and no guessing about what those
        // older parses carried above their first heading. Make Preamble a REQUIRED member and this
        // goes red, before a deserialization failure reaches a real user's stored CV.
        const string legacy =
            """
            {
              "contact": { "fullName": "Anna", "email": "a@example.com", "phone": null, "location": null },
              "profile": "Erfaren utvecklare.",
              "experience": [], "education": [], "skills": [], "languages": [], "sections": []
            }
            """;

        var content = System.Text.Json.JsonSerializer.Deserialize<ParsedResumeContent>(
            legacy, Jobbliggaren.Infrastructure.Security.EncryptedFieldRegistry.ContentJsonOptions);

        content.ShouldNotBeNull();
        content.Preamble.ShouldBeNull();
        content.Profile.ShouldBe("Erfaren utvecklare.");
    }

    // ══════════════════════════════════════════════════════════════════════════════════
    // RE-REVIEW (test-writer, Round 4) — THREE guarantees the suite does NOT pin.
    // All three are RED against a844d7ed. They need no mutation: they fail on the
    // UNMUTATED code, which is the strongest evidence a test can carry.
    // ══════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public void Segment_RailWithLinkedInBeforeTheLastContactField_DoesNotFabricateAName()
    {
        // NameCandidates' own docstring states the guarantee this test breaks:
        //
        //   "Handing it the rebuilt line fabricates a name: on 'Anna Andersson | anna@x.se | 070-… |
        //    Göteborg | linkedin.com/in/anna' the surviving text is two separate items, and joined back
        //    together they become the 'name' "Anna Andersson | linkedin.com/in/anna". Kept apart, the
        //    first name-like fragment is simply 'Anna Andersson'."
        //
        // The items are NOT kept apart. `Before` is itself a REBUILD — Rebuild(0, lastConsumed) joins
        // EVERY surviving fragment in the before-range back together with the original glue. The fix
        // only holds because the docstring's example happens to place LinkedIn AFTER the last consumed
        // fragment, which lands it in `After`.
        //
        // Move LinkedIn one slot left — before the phone and the city, which is at least as common a
        // rail ordering — and it falls INSIDE the before-range. `Before` rebuilds to exactly the
        // fabricated string the docstring promises is now impossible; the heuristic of the day
        // accepted it (no "@", no phone shape, under 60 chars) and wrote it to ParsedContact.FullName.
        //
        // #898 note: the recogniser that replaced the heuristic would ALSO refuse that rebuilt string
        // (it glues two items onto one line), so the defect now has two independent guards. The test
        // still earns its place: it pins the ATOMIC-fragment guarantee at its source, and a future
        // relaxation of the fragment rule must not silently re-open fabrication.
        //
        // The engine inventing a name the user never wrote is ADR 0071's one absolute prohibition, and
        // FullName is not an internal — it reaches the guide and B3's verdicts.
        //
        // ROOT CAUSE: NameCandidates must yield the surviving fragments ATOMICALLY. Two rebuilt joins
        // are not fragments; they are two smaller rebuilt lines, and a rebuilt line is what fabricates.
        const string cv =
            """
            Anna Andersson | anna.andersson@example.com | linkedin.com/in/anna | 070-123 45 67 | Göteborg

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var contact = _sut.Segment(cv).Content.Contact;

        // Observed on a844d7ed: "Anna Andersson | linkedin.com/in/anna"
        contact.FullName.ShouldBe("Anna Andersson");
    }

    [Fact]
    public void Segment_BulletedKommunInTheContactBlock_ReachesSOMEField_NeverVanishes()
    {
        // THE MUNICIPALITY AGREEMENT, BROKEN — the same defect the rung-3 gate was written to close,
        // surviving on a bulleted line. The subtraction and the extractor still DISAGREE, because the
        // "one rule, two call sites" is applied through TWO DIFFERENT NORMALIZERS:
        //
        //   PreambleResidue.IsConsumed →  IsMunicipality(InlineSeparators.TrimGlue(fragment))
        //   ContactLocationExtractor    →  IsMunicipality(line.Trim())          ← no TrimGlue
        //
        // TrimGlue strips a leading '-', '*', '–', '—' (and the separator glyphs). MunicipalityLexicon
        // only .Trim()s whitespace. So on "- Göteborg":
        //
        //   subtraction: fragments.Count == 1 (the ASCII hyphen is NOT in the separator pattern
        //                [\n,;•·|]) ⇒ isWholeLine ⇒ TrimGlue ⇒ "Göteborg" ⇒ CONSUMED.
        //   rung 3:      CarriesContactSpan("- Göteborg") is false ⇒ whole-line rule ⇒
        //                IsMunicipality("- Göteborg") ⇒ FALSE ⇒ not harvested.
        //
        // Observed on a844d7ed: Location = null AND Preamble = null. The city is CLAIMED BY THE
        // SUBTRACTION AND HARVESTED BY NOBODY — present in NO FIELD AT ALL. That is verbatim the
        // silent loss Segment_CityOnANonContactLine_ReachesSOMEField_NeverVanishes exists to forbid;
        // that test simply never exercised a line the two normalizers read differently.
        //
        // It compounds: the line is also flagged Consumed, so it EXTENDS the contact block and any
        // prose above it is dropped as contact-block material.
        //
        // Not exotic — a hyphen is what a PDF/OCR extractor most often emits for a sidebar bullet
        // (the glyphs that survive as '•' or '·' ARE separators and are handled; '-' is not).
        //
        // ROOT CAUSE: rung 3's whole-line arm must normalize with the same TrimGlue the subtraction
        // uses. Two call sites of one rule, two different notions of "the whole line".
        const string cv =
            """
            Anna Andersson
            anna.andersson@example.com
            - Göteborg

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var content = _sut.Segment(cv).Content;

        // The contract: the city reaches SOME field. It is contact material (a bare kommun on its own
        // line — the bullet is decoration), so Location is the field it should reach.
        content.Contact.Location.ShouldBe("Göteborg");
    }

    [Fact]
    public void Segment_OneLineDroppedWithTextOnBOTHSidesOfTheContact_IsCountedONCE()
    {
        // THE INSTRUMENT LIES — and it lies in the alarming direction, on the exact layout #844 is about.
        //
        // The position rule's accepted residual is justified, in the code's own words, by the fact that
        // it is MEASURED: "It is bounded and it is COUNTED. A count is not an apology — it is what turns
        // 'rare, we think' into a number we can read off production and act on."
        //
        // The count is not a count of LINES. ToText increments droppedLineCount once for a dropped
        // `Before` and AGAIN for a dropped `After` — so ONE dropped line whose contact span sits in the
        // MIDDLE (surviving text on both sides) reports as TWO. The evidence string then says
        // "text dropped from 2 line(s)" about a single source line.
        //
        // That number rides parse_confidence — an UNENCRYPTED column, read straight out to the API —
        // and it is the only instrument Klas has for deciding whether the residual stays acceptable.
        // An instrument that doubles its reading on the rail layout the whole issue is about is exactly
        // the "the guard/instrument reports its own defect" class this repo keeps paying for.
        //
        // ROOT CAUSE: droppedLineCount counts dropped SEGMENTS. Count the line once — e.g. a local
        // `dropped` flag per line, incremented at most once.
        const string cv =
            """
            Anna Andersson | anna.andersson@example.com | Trygg i stressade lägen
            070-123 45 67

            Arbetslivserfarenhet
            Utvecklare — Acme AB
            2021 - 2024
            """;

        var result = _sut.Segment(cv);
        var profile = result.Confidence.Sections.First(s => s.Kind == ParsedSectionKind.Profile);

        // Line 1 ("070-…") consumes, so line 0 is strictly INSIDE the contact block and is dropped
        // whole — Before ("Anna Andersson") and After ("Trygg i stressade lägen") alike. That is ONE
        // line. Observed on a844d7ed: the count reported 2 for one source line.
        profile.Evidence.ShouldContain("text dropped from 1 line(s) as contact-block material");
    }

    // #2356: a link the reader does not take ("testatestsson" can be a word) stays where the import puts any
    // other text. Before the rail's place that is inside the contact block, so it is dropped with the count.
    [Fact]
    public void Segment_AnUnreadProfileLinkBeforeTheRailsPlace_IsDroppedAndCounted()
    {
        const string cv =
            """
            Testa Testsson
            070-000 00 00 | testa@example.com | LinkedIn: testatestsson | Åkersberga

            Experience
            QA Engineer — Exempelbolaget AB
            2021 – 2024
            """;

        var result = _sut.Segment(cv);
        var profile = result.Confidence.Sections.First(s => s.Kind == ParsedSectionKind.Profile);

        result.Content.Contact.Links.ShouldBeEmpty();
        result.Content.Contact.Location.ShouldBe("Åkersberga");
        result.Content.Preamble.ShouldBeNull();
        profile.Evidence.ShouldContain("text dropped from 2 line(s) as contact-block material");
    }

    // A link that is read is stored, so it is no dropped text.
    [Fact]
    public void Segment_AReadProfileLinkBeforeTheRailsPlace_IsNotCountedAsDropped()
    {
        const string cv =
            """
            Testa Testsson
            070-000 00 00 | testa@example.com | LinkedIn: testa-testsson | Åkersberga

            Experience
            QA Engineer — Exempelbolaget AB
            2021 – 2024
            """;

        var result = _sut.Segment(cv);
        var profile = result.Confidence.Sections.First(s => s.Kind == ParsedSectionKind.Profile);

        result.Content.Contact.Links.ShouldBe(["LinkedIn: testa-testsson"]);
        profile.Evidence.ShouldContain("text dropped from 1 line(s) as contact-block material");
    }

    // ── #2347 (senior-cto-advisor 2026-11-29, R2 and C-3): the case rule and the stacked name ────────

    private const string ExperienceBody =
        "\nArbetslivserfarenhet\nTestledare — Kund Ett AB\n2020 – 2023\nLedde testarbetet.\n";

    // A name stacked in capitals above the contact lines was read as the Ort ("ÅSA"), and the real Ort
    // below it was never reached.
    [Fact]
    public void Segment_NameStackedInCapitalsAboveTheContactLines_TheOrtBelowIsTheLocation()
    {
        var content = _sut.Segment(
            "ÅSA\nLINDQVIST\nasa.lindqvist@example.com\n070-000 00 00\nGöteborg\n" + ExperienceBody).Content;

        content.Contact.Location.ShouldBe("Göteborg");
        content.Contact.FullName.ShouldBeNull();
        content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void Segment_StackedNameAndAKontaktSectionWithTheFullName_TheOrtBelowIsTheLocation()
    {
        var content = _sut.Segment(
            "ÅSA\nLINDQVIST\nasa.lindqvist@example.com\n070-000 00 00\nGöteborg\n" + ExperienceBody
            + "\nKontakt\nÅsa Lindqvist\n").Content;

        content.Contact.Location.ShouldBe("Göteborg");
        content.Contact.FullName.ShouldBe("Åsa Lindqvist");
    }

    // A lone "vi" in the contact block was read as the Ort. It is the word, so the Ort below it is read
    // instead, and "vi" is dropped with the contact block, counted.
    [Fact]
    public void Segment_LoneLowerCaseWordThatSCBListsCapitalised_IsNoOrt_AndTheOrtBelowIsRead()
    {
        var result = _sut.Segment(
            "Testa Testsson\ntesta.testsson@example.com\n070-000 00 00\nvi\nGöteborg\n" + ExperienceBody);

        result.Content.Contact.Location.ShouldBe("Göteborg");
        result.Content.Preamble.ShouldBeNull();
        result.Confidence.Sections.First(s => s.Kind == ParsedSectionKind.Profile).Evidence
            .ShouldContain("text dropped from 2 line(s) as contact-block material");
    }

    // With nothing below it, the lone "vi" gives no Ort at all and is carried for the user to see.
    [Fact]
    public void Segment_LoneLowerCaseWordThatSCBListsCapitalised_WithNoOrtBelow_GivesNoLocation()
    {
        var content = _sut.Segment(
            "Testa Testsson\ntesta.testsson@example.com\n070-000 00 00\nvi\n" + ExperienceBody).Content;

        content.Contact.Location.ShouldBeNull();
        content.Preamble.ShouldBe("vi");
    }

    [Fact]
    public void Segment_LowerCaseWordThatSCBListsCapitalisedOnTheRail_GivesNoLocation_AndIsCarried()
    {
        var content = _sut.Segment("Testa Testsson | testa.testsson@example.com | se\n" + ExperienceBody).Content;

        content.Contact.Location.ShouldBeNull();
        content.Contact.FullName.ShouldBe("Testa Testsson");
        content.Preamble.ShouldBe("se");
    }

    // Accepted and known (C-3 (b)): a single word above a one-word town in the same casing cannot be
    // told from a stacked name without a list of names, so the town gives no Ort. The rule errs toward
    // no Ort, which B3 reports, rather than a false one.
    [Fact]
    public void Segment_SingleWordAboveAOneWordTownInTheSameCasing_GivesNoLocation_AcceptedAndKnown()
    {
        var content = _sut.Segment("Testa\nGöteborg\ntesta.testsson@example.com\n" + ExperienceBody).Content;

        content.Contact.Location.ShouldBeNull();
    }

    // Accepted and known (C-3 (c)): a lone line in capitals equal to a short key in SCB's lists ("Se",
    // from "Hillsta och Se") is still a place.
    [Fact]
    public void Segment_LoneCapitalsLineEqualToAShortPlaceKey_IsTheLocation_AcceptedAndKnown()
    {
        var content = _sut.Segment("Testa Testsson\ntesta.testsson@example.com\nSE\n" + ExperienceBody).Content;

        content.Contact.Location.ShouldBe("SE");
        content.Preamble.ShouldBeNull();
    }

    // Accepted and known (R2): only the preamble's first two lines can be a stacked name. A name word on
    // a line of its own anywhere else, below them or in a Kontakt section, is still a place when it is one.
    [Theory]
    [InlineData("TESTA\nTESTSSON\nNORA\ntesta.testsson@example.com\n" + ExperienceBody)]
    [InlineData(ExperienceBody + "\nKontakt\nNORA\nTESTSSON\nnora.testsson@example.com\n")]
    public void Segment_NameWordOnALineOfItsOwnOutsideAStackedName_IsStillAPlace_AcceptedAndKnown(string cv) =>
        _sut.Segment(cv).Content.Contact.Location.ShouldBe("NORA");

    // The one function both sides ask, over the raw preamble: its first two non-blank lines below any
    // name banner, each a single word written capitalised or in capitals.
    [Theory]
    [InlineData("ÅSA|LINDQVIST", 0, 1)]
    [InlineData("Åsa|Lindqvist|Berg", 0, 1)]
    [InlineData(" |ÅSA| |LINDQVIST", 1, 3)]
    [InlineData("ÅSA|Lindqvist", 0, 1)]
    [InlineData("Anna-Karin|Lund", 0, 1)]
    [InlineData("CURRICULUM VITAE|ÅSA|LINDQVIST", 1, 2)]
    [InlineData("Meritförteckning| |Åsa|Lindqvist", 2, 3)]
    [InlineData("åsa|lindqvist", -1, -1)]
    [InlineData("anna|LUND", -1, -1)]
    [InlineData("McKenzie|DeVito", -1, -1)]
    [InlineData("Åsa Lindqvist|ÅSA|LINDQVIST", -1, -1)]
    [InlineData("ÅSA LINDQVIST|GÖTEBORG", -1, -1)]
    [InlineData("ÅSA", -1, -1)]
    [InlineData("0700000000|0701111111", -1, -1)]
    public void FindStackedName_ReadsTheFirstTwoNonBlankLinesBelowAnyBanner(string preamble, int first, int second)
    {
        var stacked = ContactPatterns.FindStackedName(preamble.Split('|'), CvParsingLexiconFixture.Load());

        (stacked.First, stacked.Second).ShouldBe((first, second));
    }

    [Fact]
    public void FindStackedName_OfAnEmptyPreamble_IsNone() =>
        ContactPatterns.FindStackedName([], CvParsingLexiconFixture.Load()).ShouldBe(ContactPatterns.StackedName.None);
}
