using System.Text;
using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Application.KnowledgeBank.Abstractions;
using Jobbliggaren.Application.Resumes.Improvement.Abstractions;
using Jobbliggaren.Application.Resumes.Improvement.Queries.SuggestCvImprovements;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Improvement;
using Jobbliggaren.Infrastructure.Resumes.Improvement.Transforms;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using NSubstitute;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Improvement.CvImprovementFixtures;

namespace Jobbliggaren.Application.UnitTests.Resumes.Improvement;

/// <summary>
/// Fas 4 STEG 10 (F4-10, ADR 0071/0074) Phase A — the deterministic CV-build/improve engine.
/// NO AI/LLM: every proposed change is a rule over the parsed CV + the versioned knowledge
/// bank, carrying the KB-resolved replacement and its provenance (CLAUDE.md §5: "applying a
/// CV change without an explicit propose-and-approve diff" and "synthesising prose the user
/// did not write" are forbidden — the engine diagnoses and structures, never invents). NO
/// QuestPDF: Phase A is the BCL-only engine + contracts; the IDocument renderer is Phase B.
///
/// Golden expectations come from the REAL committed assets via the real loaders
/// (<c>cliche-list.sv.v2.json</c> / <c>verb-mapping.sv.v1.json</c> / <c>rubric.v2.0.0.json</c>), so
/// the <c>After</c>-text can never drift from the data the engine actually reads. The cliché
/// drop-in arm is driven via a fake <c>IClicheLexicon</c> because today's real asset carries no
/// genuine drop-in (#495 — advisory guidance is never applied verbatim).
///
/// The internal sealed <see cref="CvImprovementEngine"/> is constructed directly
/// (Infrastructure exposes internals to this assembly, parity CvReviewEngineTests). The
/// engine takes (IClicheLexicon, IVerbMapper, IRubricProvider, ITextAnalyzer,
/// ICvConventionsProvider, CvParsingLexiconData) — NO AppDbContext, NO ILogger (architect-bound
/// surface). The last two arrived with Fas 4b 8b.4b: the section-order asset the B1 transform
/// proposes against, and the lexicon the D6 + B1 transforms RECOGNISE headings through.
///
/// Coverage map (each success + each failure/edge case per CLAUDE.md §7) — all 10
/// <see cref="ProposedChangeKind"/> members (FrameRewrite is minted outside the engine, by
/// <c>ProposedChange.FromFrame</c> on the preview path):
///   - per transform: a CV that TRIGGERS it → the emitted ProposedChange (Kind, evidence
///     channel, Before==quote, After==exact KB value, Provenance arm + Key, rationale source);
///   - per transform: a CV that does NOT trigger it → zero changes (honest, no fabricated edit);
///   - PhotoStrip → ALWAYS zero changes in v1 (the signal is absent from a text-only parse —
///     an honest "not assessed v1", never fabricated);
///   - SectionReorder → LIVE from 8b.4b (§9). It was inert while no machine-readable recommended
///     order existed and hardcoding one in C# was forbidden (§5); cv-conventions.v1.json is that
///     source. The test that pinned its silence was replaced, not deleted quietly — see §9;
///   - determinism (same input twice → identical ordered output);
///   - version stamping + profile echo;
///   - language dispatch (Swedish + English both wired for WeakVerb);
///   - review null vs supplied → CriterionId null vs populated.
/// </summary>
public class CvImprovementEngineTests
{
    private static CvImprovementEngine NewEngine() =>
        new(RealClicheLexicon(), RealVerbMapper(), RealRubricProvider(), Analyzer(),
            RealCvConventionsProvider(), RealParsingLexicon());

    private static async Task<CvImprovementResult> SuggestAsync(
        ParsedResume resume,
        CvReviewResult? review = null,
        RenderProfile profile = RenderProfile.Ats) =>
        await NewEngine().SuggestAsync(resume, review, profile, TestContext.Current.CancellationToken);

    // ===============================================================
    // 0. Result envelope — version stamped, profile echoed (no opaque total)
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldStampKnowledgeBankVersionsAndProfile_WhenCalled()
    {
        var result = await SuggestAsync(Resume(), profile: RenderProfile.Ats);

        result.ClicheListVersion.ShouldBe(RealClicheList().Version);
        result.VerbMappingVersion.ShouldBe(RealVerbMapping().Version);
        result.RubricVersion.ShouldBe(RealRubric().Version);
        result.Profile.ShouldBe(RenderProfile.Ats);
    }

    [Fact]
    public async Task SuggestAsync_ShouldEchoVisualProfile_WhenProfileIsVisual()
    {
        var result = await SuggestAsync(Resume(), profile: RenderProfile.Visual);

        result.Profile.ShouldBe(RenderProfile.Visual);
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeNothing_WhenCvIsAlreadyClean()
    {
        // The default fixture CV is clean (no clichés, strong verbs, normalized dates,
        // standard headings, no personnummer/GPA). A clean CV yields ZERO changes — the
        // engine never fabricates an edit (CLAUDE.md §5).
        var result = await SuggestAsync(Resume());

        result.Changes.ShouldBeEmpty(
            "Ett redan rent CV ska ge noll föreslagna ändringar (ingen fabricerad redigering).");
    }

    // ===============================================================
    // 1. ClicheReplacement (A7) — KnowledgeBank arm, drop-in ONLY (#495/#496)
    // ===============================================================

    // A substitute IClicheLexicon serving a single synthetic entry, so the drop-in emit path is
    // covered even though today's REAL asset carries no genuine drop-in (#495 — the advisory
    // Guidance must never be applied verbatim). The engine reads the lexicon through the port, so
    // a fake list is the honest way to drive the drop-in arm without inventing an asset drop-in.
    private static IClicheLexicon FakeLexicon(
        string phrase, string? dropIn, ClicheKind kind = ClicheKind.Cliche) =>
        FakeLexiconFrom(new ClicheEntry(phrase, kind, "Tom passion-signal", "Var konkret", dropIn));

    private static IClicheLexicon FakeLexiconFrom(params ClicheEntry[] entries)
    {
        var lexicon = Substitute.For<IClicheLexicon>();
        lexicon.GetClicheList(Arg.Any<ResumeLanguage>()).Returns(new ClicheList("test-cliche", entries, "cliche-list"));
        return lexicon;
    }

    private static async Task<CvImprovementResult> SuggestWithAsync(
        IClicheLexicon lexicon, ParsedResume resume, CvReviewResult? review = null) =>
        await new CvImprovementEngine(lexicon, RealVerbMapper(), RealRubricProvider(), Analyzer(),
                RealCvConventionsProvider(), RealParsingLexicon())
            .SuggestAsync(resume, review, RenderProfile.Ats, TestContext.Current.CancellationToken);

    [Fact]
    public async Task SuggestAsync_ShouldProposeNoClicheReplacement_FromTodaysRealAsset()
    {
        // #495: today's committed asset carries ZERO genuine drop-ins (every alternative is
        // advisory Guidance that may embed illustrative numbers / a meta-instruction). A CV FULL of
        // real clichés must therefore yield NO ClicheReplacement — the F4-9 A7 review flags them,
        // the improve engine synthesises nothing.
        var clicheProfile = string.Join(". ", RealClicheList().Entries.Take(4).Select(e => e.Phrase)) + ".";
        var resume = Resume(profile: clicheProfile);

        Of(await SuggestAsync(resume), ProposedChangeKind.ClicheReplacement).ShouldBeEmpty(
            "Utan äkta drop-in i assetet föreslår motorn ingen klyscha-ersättning (#495).");
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeClicheReplacement_WhenTheEntryCarriesAGenuineDropIn()
    {
        // The drop-in emit path (driven via a fake lexicon): a phrase WITH a genuine same-meaning
        // drop-in proposes it verbatim, with the KB provenance + the Why as rationale.
        const string dropIn = "Byggde betalplattform som sänkte kostnaden med 30 procent";
        var lexicon = FakeLexicon("Brinner för", dropIn);
        var resume = Resume(profile: "Brinner för kvalitet och samarbete.");

        var change = Single(await SuggestWithAsync(lexicon, resume), ProposedChangeKind.ClicheReplacement);

        change.Kind.ShouldBe(ProposedChangeKind.ClicheReplacement);
        change.Category.ShouldBe(RubricCategory.Content);
        change.Evidence.ShouldBeOfType<TextSpanEvidence>(
            "A7-klyscha citerar CV-spannet (TextSpanEvidence).");
        change.Replacement.ShouldNotBeNull();
        change.Replacement!.Before.ShouldBe("Brinner för",
            "Before ska vara den ordagrant citerade klyschan.");
        change.Replacement.Before.ShouldBe(((TextSpanEvidence)change.Evidence).Span.Quote,
            "Before måste vara EXAKT det citerade spannets Quote (propose-and-approve-kontraktet).");
        change.Replacement.After.ShouldBe(dropIn,
            "After ska vara EXAKT entryns DropInReplacement (ingen syntes).");
        change.Operation.ShouldBeNull("En KB-ersättning bär ingen StructuralOperation.");

        var kb = change.Provenance.ShouldBeOfType<KnowledgeBankProvenance>();
        kb.Source.ShouldBe("cliche-list");
        kb.Version.ShouldBe("test-cliche");
        kb.Key.ShouldBe("Brinner för", "Provenance.Key ska peka på källfrasen i kunskapsbanken.");
        change.Rationale.ShouldBe("Tom passion-signal",
            "Rationale ska komma från KB-entryns Why-fält (ingen påhittad motivering).");
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeClicheReplacement_WhenTheMatchedEntryHasNoDropIn()
    {
        // A cliché that matches but has NO drop-in (dropIn == null) is flagged by A7, never
        // rewritten (#495) — the improve engine proposes nothing for it.
        var lexicon = FakeLexicon("Brinner för", dropIn: null);
        var resume = Resume(profile: "Brinner för kvalitet och samarbete.");

        Of(await SuggestWithAsync(lexicon, resume), ProposedChangeKind.ClicheReplacement).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeClicheReplacement_WhenProfileHasNoCliche()
    {
        var lexicon = FakeLexicon("Brinner för", dropIn: "Byggde X");
        var resume = Resume(profile:
            "Backend-utvecklare med 8 års erfarenhet av betalsystem. Migrerade 3 plattformar 2024.");

        Of(await SuggestWithAsync(lexicon, resume), ProposedChangeKind.ClicheReplacement).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuggestAsync_ShouldMatchClicheDropInOnAWordBoundary_NotMidWord()
    {
        // #496: "Social" must not splice mid-word inside "sociala medier" (which produced a
        // "…al medier" corruption); only a standalone occurrence proposes.
        var lexicon = FakeLexicon("Social", dropIn: "Höll 12 kundpresentationer 2024");

        Of(await SuggestWithAsync(lexicon, Resume(profile: "Ansvarade för sociala medier-strategin.")),
            ProposedChangeKind.ClicheReplacement).ShouldBeEmpty(
            "Klyschan 'Social' ska inte matcha inuti 'sociala' (#496).");

        Single(await SuggestWithAsync(lexicon, Resume(profile: "Social och trevlig i teamet.")),
            ProposedChangeKind.ClicheReplacement)
            .Replacement!.Before.ShouldBe("Social", "En fristående förekomst ska matchas ordagrant.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeEveryOccurrenceOfAClicheDropIn_Deterministically()
    {
        // #496: every word-bounded occurrence is proposed, left to right — not just the first.
        var lexicon = FakeLexicon("Self-starter", dropIn: "Initierade pilotprojekt Y på 4 månader");
        var resume = Resume(profile: "Self-starter i grunden. Alltid en self-starter i nya team.");

        Of(await SuggestWithAsync(lexicon, resume), ProposedChangeKind.ClicheReplacement).Count
            .ShouldBe(2, "Båda förekomsterna av klyschan ska föreslås deterministiskt (#496).");
    }

    // ===============================================================
    // 2. WeakVerbUpgrade (A2/C3) — KnowledgeBank arm, TextSpan, NLP path
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldProposeWeakVerbUpgrade_WhenBulletStartsWithAWeakVerb()
    {
        // Use a REAL weak verb + its EXACT SuggestedStrong from verb-mapping.sv.v1.json.
        var mapping = RealVerbMapping().WeakVerbs[0]; // "var ansvarig för" → "ansvarade för"
        var resume = Resume(experience:
        [
            Experience(bullets: [$"{Capitalize(mapping.Weak)} ett område utan tydligt resultat."]),
        ]);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);

        change.Category.ShouldBeOneOf(RubricCategory.Content, RubricCategory.Language);
        change.Evidence.ShouldBeOfType<TextSpanEvidence>(
            "A2/C3-svagt-verb citerar bullet-spannet (TextSpanEvidence).");
        change.Replacement.ShouldNotBeNull();
        change.Replacement!.After.ShouldBe(mapping.SuggestedStrong,
            "After ska vara EXAKT SuggestedStrong ur verb-mapping.sv.v1.json (ingen syntes).");

        var kb = change.Provenance.ShouldBeOfType<KnowledgeBankProvenance>();
        kb.Version.ShouldBe(RealVerbMapping().Version);
        kb.Key.ShouldBe(mapping.Weak);
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeWeakVerbUpgrade_PastALeadGlyph_AndKeepTheGlyphOutsideTheSpan()
    {
        var mapping = RealVerbMapping().WeakVerbs[0]; // "var ansvarig för" → "ansvarade för"
        var resume = Resume(experience:
        [
            Experience(bullets: [$"• {Capitalize(mapping.Weak)} ett område utan tydligt resultat."]),
        ]);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);

        change.Replacement!.Before.ShouldBe(Capitalize(mapping.Weak));
        change.Evidence.ShouldBeOfType<TextSpanEvidence>().Span.Quote.ShouldBe(change.Replacement.Before);
    }

    // ADR 0191 D4: an English CV's proposal comes from the English list and cites it by name.
    [Fact]
    public async Task SuggestAsync_ShouldProposeFromTheEnglishList_AndCiteIt_OnAnEnglishCv()
    {
        var resume = Resume(
            experience: [Experience(bullets: ["Was responsible for the release calendar of the web shop."])],
            detectedLanguage: ResumeLanguage.En);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);

        change.Replacement!.After.ShouldBe("managed");
        var kb = change.Provenance.ShouldBeOfType<KnowledgeBankProvenance>();
        kb.Source.ShouldBe("verb-mapping.en");
        kb.Key.ShouldBe("was responsible for");
    }

    [Fact]
    public async Task SuggestAsync_ShouldNeverFlagCitedEvidenceAsAnExcerpt_OnAnyProposedChange()
    {
        // #1062 B2 carried TextSpan.IsExcerpt across ImprovementEvidenceRedactor's fork 3B in
        // parity with the review side, and that carry is LATENT: no improve-side producer sets
        // the flag — ReviewText.SpanExcerpt is its only home and this engine never calls it.
        //
        // CLAUDE.md §5 `Tests:` therefore forbids the obvious test. "The redactor preserves the
        // flag" would be a production fact asserted off a state no path in src/ produces, with
        // no actor to name. What §5 prescribes instead, for a shape production does not emit,
        // is a pin that the CURRENT writer does not emit it. This is that pin — and it is what
        // makes the carried flag honest rather than untestable: the day an improve-side excerpt
        // producer lands, this goes red and the parity assertion becomes writable on a
        // producible premise.
        var mapping = RealVerbMapping().WeakVerbs[0];
        var resume = Resume(experience:
        [
            Experience(bullets: [$"{Capitalize(mapping.Weak)} ett område utan tydligt resultat."]),
        ]);

        var result = await SuggestAsync(resume);

        var spans = result.Changes
            .Select(c => c.Evidence)
            .OfType<TextSpanEvidence>()
            .ToList();
        spans.ShouldNotBeEmpty("fixture guard: with no TextSpan at all the loop below measures nothing.");
        spans.ShouldAllBe(s => s.Span.IsExcerpt == false,
            "the improve side has no excerpt producer — the flag must not arise here by accident.");
    }

    [Fact]
    public async Task ToDto_ShouldNeverFlagStructuralEvidenceAsAnExcerpt_OnTheImproveSurface()
    {
        // Parity with CvReviewDtoMapper_ShouldNeverFlagStructuralEvidenceAsAnExcerpt. A structural
        // observation is a fact the engine states, not a quote it shortened — it has no "rest of
        // the sentence" for a marker to point at, on EITHER surface.
        //
        // This is the fourth of `CitedEvidenceDto`'s construction sites, and the only one that had
        // no pin. Unlike its TextSpan neighbour — which is legitimately unpinnable, since no
        // improve-side excerpt producer exists — this one IS producible: PersonnummerStripTransform
        // emits StructuralEvidence today. `IsExcerpt: false` → `true` there survived every suite.
        // The asymmetry mattered because it undercut the stated reason for making the shared record
        // compiler-forced in the first place: that the two surfaces drift (#1062 B2).
        var flagged = PersonnummerScanOutcome.FromMatches(
            PersonnummerScanner.Scan("Personnummer 811218-9876 i CV."));

        var dto = (await SuggestAsync(Resume(personnummer: flagged))).ToDto();

        var structural = dto.Changes
            .Select(c => c.Evidence)
            .Where(e => e.Kind == "Structural")
            .ToList();
        structural.ShouldNotBeEmpty(
            "fixture guard: with no structural change the loop below measures nothing.");
        structural.ShouldAllBe(e => e.IsExcerpt == false);
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeWeakVerbUpgrade_WhenBulletStartsWithAStrongVerb()
    {
        var strong = RealVerbMapping().StrongVerbGroups[0].Verbs[0]; // "ledde"
        var resume = Resume(experience:
        [
            Experience(bullets: [$"{Capitalize(strong)} teamet om 8 personer med tydligt resultat 2024."]),
        ]);

        Of(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeWeakVerbUpgrade_WhenTheWeakVerbIsNotDropInSafe()
    {
        // #494: an unsafe weak verb ("var med och" → "genomförde" = double finite verb; "deltog i"
        // → "genomförde" = role-overreach ADR 0071 forbids inventing) must NOT get a literal KB
        // replacement. The F4-9 A2 review verdict still FLAGS the weak opener; the improve engine
        // proposes NO rewrite for it.
        var notSafe = RealVerbMapping().WeakVerbs.First(w => !w.DropInSafe); // "var med och"
        var resume = Resume(experience:
        [
            Experience(bullets: [$"{Capitalize(notSafe.Weak)} ett projekt utan tydligt resultat."]),
        ]);

        Of(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade).ShouldBeEmpty(
            "Ett icke-drop-in-säkert svagt verb får ingen literal ersättning (#494, ADR 0071 no-synthesis).");
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeWeakVerbUpgrade_ForTheSecondDropInSafeVerb()
    {
        // Coverage of the second drop-in-safe pair: "hade hand om" → "ansvarade för" (same
        // valency). The transform proposes it with the verbatim KB After.
        var safe = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "hade hand om");
        var resume = Resume(experience:
        [
            Experience(bullets: [$"{Capitalize(safe.Weak)} budget och personal."]),
        ]);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);
        change.Replacement!.After.ShouldBe(safe.SuggestedStrong,
            "After ska vara EXAKT SuggestedStrong ur verb-mapping (ingen syntes).");
    }

    [Fact]
    public async Task SuggestAsync_ShouldAlignBeforeWithTheVerbatimOpener_WhenBulletHasLeadingWhitespace()
    {
        // Regression guard on the load-bearing per-line Trim: ReviewText.DescriptionBullets trims each
        // description line BEFORE the transform slices bullet[..Weak.Length], so the cited Before
        // equals the verbatim opener even when the line carries leading whitespace. (The #494 audit
        // called the naive slice a misalignment; it is NOT one while the trim stands — this red-flags
        // any future edit that drops the trim and lets leading whitespace mis-cite the user's span.)
        // #534: the whitespace lives on the DESCRIPTION line, not the header.
        var safe = RealVerbMapping().WeakVerbs[0]; // "var ansvarig för" (drop-in-safe)
        var resume = Resume(experience:
        [
            Experience(bullets: [$"   {Capitalize(safe.Weak)} ett område."]),
        ]);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);
        change.Replacement!.Before.ShouldBe(Capitalize(safe.Weak),
            "Before ska vara det verbatim inledande verbet (trimmat), inte en felriktad slice (#494).");
        var span = change.Evidence.ShouldBeOfType<TextSpanEvidence>();
        span.Span.Quote.ShouldBe(change.Replacement.Before);
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeWeakVerbUpgradeExactlyForDropInSafeVerbs_ForEveryWeakVerbInTheAsset()
    {
        // #494 full behaviour spec: iterate EVERY weak verb in the real asset and assert the
        // transform proposes a literal replacement IFF the pair is drop-in-safe — and that After
        // is the verbatim KB SuggestedStrong (no synthesis). Asset-driven (no hardcoded list) so
        // it tracks the data in lock-step with the drift-guard.
        foreach (var w in RealVerbMapping().WeakVerbs)
        {
            var resume = Resume(experience:
            [
                Experience(bullets: [$"{Capitalize(w.Weak)} verksamheten under 2024."]),
            ]);

            var changes = Of(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);

            if (w.DropInSafe)
            {
                var change = changes.ShouldHaveSingleItem();
                change.Replacement!.After.ShouldBe(w.SuggestedStrong,
                    $"'{w.Weak}' är drop-in-säkert → After ska vara EXAKT SuggestedStrong (verbatim KB).");
            }
            else
            {
                changes.ShouldBeEmpty(
                    $"'{w.Weak}' är INTE drop-in-säkert → ingen literal ersättning (#494, ADR 0071).");
            }
        }
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeOnlyForTheDropInSafeBullets_WhenACvMixesSafeAndUnsafeWeakOpeners()
    {
        // #494 per-bullet selectivity in ONE realistic CV: safe + unsafe + safe experience rows.
        // Only the two safe rows get a proposal; the unsafe one contributes zero; the two emitted
        // changes carry DISTINCT stable targetIds; every After is a verbatim drop-in-safe KB value.
        var safeA = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "var ansvarig för");
        var unsafeB = RealVerbMapping().WeakVerbs.First(w => !w.DropInSafe); // "var med och"
        var safeC = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "hade hand om");
        var safeAfters = RealVerbMapping().WeakVerbs
            .Where(w => w.DropInSafe).Select(w => w.SuggestedStrong).ToHashSet();

        var resume = Resume(experience:
        [
            Experience(bullets: [$"{Capitalize(safeA.Weak)} ett affärsområde."]),
            Experience(bullets: [$"{Capitalize(unsafeB.Weak)} ett projekt."]),
            Experience(bullets: [$"{Capitalize(safeC.Weak)} budget och personal."]),
        ]);

        var changes = Of(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);

        changes.Count.ShouldBe(2, "Bara de två drop-in-säkra raderna föreslås.");
        changes.Select(c => c.TargetId).Distinct().Count().ShouldBe(2,
            "Varje föreslagen ändring bär ett unikt stabilt targetId.");
        changes.ShouldAllBe(c => safeAfters.Contains(c.Replacement!.After),
            "Ingen syntes — varje After är ett verbatim drop-in-säkert KB-värde.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeWeakVerbUpgrade_WhenADescriptionBulletOpensWithAWeakVerb_ThoughTheTitleDoesNot()
    {
        // #534 (improve-side analog of the review-side #487): on a REAL parsed CV the entry's
        // RawText opens with the title/organisation HEADER, not a description verb. The transform
        // must score the DESCRIPTION bullets (ReviewText.DescriptionBullets), so a weak opener in a
        // bullet is caught even though the header ("Backend-utvecklare — Acme AB") is not a weak
        // verb. Pre-#534 the transform read the whole block and matched the TITLE, so weak-verb
        // rewrites never fired in production. This is the load-bearing regression proof.
        var safe = RealVerbMapping().WeakVerbs[0]; // "var ansvarig för" → "ansvarade för" (drop-in-safe)
        var resume = Resume(experience:
        [
            Experience(
                title: "Backend-utvecklare",
                organization: "Acme AB",
                bullets: [$"{Capitalize(safe.Weak)} ett affärsområde."]),
        ]);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);
        change.Replacement!.Before.ShouldBe(Capitalize(safe.Weak),
            "Before ska vara det verbatim inledande verbet i BESKRIVNINGSraden, inte titelraden (#534).");
        change.Replacement!.After.ShouldBe(safe.SuggestedStrong,
            "After ska vara EXAKT SuggestedStrong ur verb-mapping (ingen syntes).");
        change.Evidence.ShouldBeOfType<TextSpanEvidence>().Span.Quote.ShouldBe(change.Replacement.Before);
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeWeakVerbUpgrade_WhenOnlyTheTitleLineOpensWithAWeakVerb()
    {
        // #534: the header line (title/organisation) is NOT a scored bullet. A weak-verb-shaped
        // TITLE must never be rewritten — only description bullets are scored. Pre-#534 the
        // transform read the whole block and WOULD have proposed a rewrite of the title (a false
        // positive on a job title that happens to open with a weak-verb phrase).
        var safe = RealVerbMapping().WeakVerbs[0]; // "var ansvarig för"
        var resume = Resume(experience:
        [
            Experience(
                title: $"{Capitalize(safe.Weak)} verksamheten",
                organization: "Acme AB",
                bullets: ["Ledde teamet om 8 personer och ökade konverteringen med 23 procent."]),
        ]);

        Of(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade).ShouldBeEmpty(
            "Titelraden får aldrig poängsättas som en bulletöppnare (#534).");
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeAnUpgradePerDescriptionBullet_WhenOneExperienceHasTwoWeakOpeners()
    {
        // #534: an experience with several description bullets is scored PER bullet. Two drop-in-safe
        // weak openers in one entry yield two proposals with distinct, stable targetIds (a single
        // running index across all bullets of all experiences).
        var safeA = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "var ansvarig för");
        var safeC = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "hade hand om");
        var resume = Resume(experience:
        [
            Experience(
                title: "Projektledare",
                organization: "Acme AB",
                bullets:
                [
                    $"{Capitalize(safeA.Weak)} ett affärsområde.",
                    $"{Capitalize(safeC.Weak)} budget och personal.",
                ]),
        ]);

        var changes = Of(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);
        changes.Count.ShouldBe(2, "Varje beskrivningsrad med ett svagt inledande verb ger ett förslag (#534).");
        changes.Select(c => c.TargetId).ShouldBe(["weakverb:0", "weakverb:1"],
            "Varje förslag bär ett unikt stabilt targetId — löpande index från 0 över alla bullets.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeWeakVerbUpgrade_WhenTheEntryHasNoDescriptionBullets()
    {
        // #534: an experience with only a header/period line (no description bullets) yields nothing
        // to score — even if the TITLE is shaped like a weak verb. Guards the empty-DescriptionBullets
        // loop boundary directly.
        var safe = RealVerbMapping().WeakVerbs[0]; // "var ansvarig för"
        var resume = Resume(experience:
        [
            Experience(title: $"{Capitalize(safe.Weak)} verksamheten", organization: "Acme AB", bullets: []),
        ]);

        Of(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade).ShouldBeEmpty(
            "En post utan beskrivningsrader ger inget förslag, oavsett titelns form (#534).");
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeExactlyOneUpgradeForTheBullet_WhenBothTitleAndBulletOpenWithAWeakVerb()
    {
        // #534: even when the TITLE also opens with a (different) weak verb, only the DESCRIPTION
        // bullet is scored — the header never ADDS a proposal. Distinct verbs on the two lines make
        // the assertion unambiguous: exactly one change, citing the bullet's opener, not the title's.
        var titleVerb = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "hade hand om");
        var bulletVerb = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "var ansvarig för");
        var resume = Resume(experience:
        [
            Experience(
                title: $"{Capitalize(titleVerb.Weak)} verksamheten",
                organization: "Acme AB",
                bullets: [$"{Capitalize(bulletVerb.Weak)} ett affärsområde."]),
        ]);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);
        change.Replacement!.Before.ShouldBe(Capitalize(bulletVerb.Weak),
            "Endast beskrivningsradens öppnare citeras — titelraden adderar aldrig ett förslag (#534).");
    }

    [Fact]
    public async Task SuggestAsync_ShouldRunTheTargetIdIndexAcrossExperiences_WhenSeveralEntriesHaveWeakOpeners()
    {
        // #534: the running index spans ALL bullets of ALL experiences, so targetIds stay unique and
        // continuous across entry boundaries (not reset per experience).
        var safeA = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "var ansvarig för");
        var safeC = RealVerbMapping().WeakVerbs.First(w => w.DropInSafe && w.Weak == "hade hand om");
        var resume = Resume(experience:
        [
            Experience(title: "Projektledare", bullets: [$"{Capitalize(safeA.Weak)} ett affärsområde."]),
            Experience(title: "Teamledare", bullets: [$"{Capitalize(safeC.Weak)} budget och personal."]),
        ]);

        var changes = Of(await SuggestAsync(resume), ProposedChangeKind.WeakVerbUpgrade);
        changes.Select(c => c.TargetId).ShouldBe(["weakverb:0", "weakverb:1"],
            "Index löper över alla erfarenheter — inte per post (#534).");
    }

    // ===============================================================
    // 3. DateNormalization (B6) — Structural arm ReformatDate, TextSpan on period
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldProposeDateNormalization_WhenPeriodFormatIsInconsistent()
    {
        // Mixed/non-canonical period formats trigger a ReformatDate structural transform.
        //
        // THE FIXTURE MOVED (#1060 road 3), and it took two attempts, which is worth recording
        // because the first attempt made the very error it cited.
        //
        // This test read "jan 2022 - juni 2024" — a period NO path in src/ could produce at the
        // time, since ExtractPeriod never extracted a month name, so the premise was one production
        // could not create (CLAUDE.md §5, Tests). Road 3 made the segmenter emit that exact shape
        // AND taught PeriodParser to read it, so it became both producible and canonical and stopped
        // triggering the transform.
        //
        // The first replacement was "våren 2022 till hösten 2024" — free text the parser refuses.
        // MEASURED: it stores Period = NULL. It carries no [-–—], so DateRange never matches it, and
        // Period is only ever a trimmed DateRange match, a bare year, or null. So that swap moved
        // the fixture OFF a value that had just become producible ONTO one that never can be — the
        // same §5 violation, in a new string, in a comment citing §5 as its reason.
        //
        // "13/2020 – 2024" is producible AND refused, measured both ways: DateRange matches it whole
        // (\d{2}/\d{4} – \d{4}, month validated only structurally), and PeriodParser declines on
        // `month is < 1 or > 12`. That structural-vs-semantic gap IS this transform's live
        // population, and it is a documented axis of DatePatterns rather than an accident.
        var resume = Resume(experience:
        [
            Experience(period: "13/2020 – 2024",
                rawText: "Backend-utvecklare 13/2020 – 2024"),
        ]);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.DateNormalization);

        change.Kind.ShouldBe(ProposedChangeKind.DateNormalization);
        change.Category.ShouldBe(RubricCategory.Structure);
        change.Evidence.ShouldBeOfType<TextSpanEvidence>(
            "DateNormalization citerar periodspannet i CV-texten (TextSpanEvidence).");
        change.Operation.ShouldNotBeNull();
        change.Operation!.Kind.ShouldBe(StructuralTransformKind.ReformatDate);

        var prov = change.Provenance.ShouldBeOfType<StructuralTransformProvenance>();
        prov.Transform.ShouldBe(StructuralTransformKind.ReformatDate);
    }

    [Theory]
    [InlineData("jan 2020 – dec 2024")]
    [InlineData("jan 2020 – nuvarande")]
    [InlineData("2020 – 2024 (heltid)")]
    // "2020/01 – 2024/12" and "2008/09 – 2011/12" are deliberately ABSENT from this theory as of
    // round 6: they are silent for a DIFFERENT reason than the rows above (nothing is stored to
    // flag, rather than a stored value the parser reads), so this theory's own name and failure
    // message — "is a format the date model reads" — would be false of them. Pinned in their own
    // correctly-named theory below, SuggestAsync_ShouldNotProposeDateNormalization_ForTheSlashFormTheModelNoLongerReads.
    public async Task SuggestAsync_ShouldNotProposeDateNormalization_ForAFormTheDateModelNowReads(
        string dateLine)
    {
        // (S3) obligation 4 (#1060 road 3) — pinned because "it does not happen" is exactly the
        // class of claim this lane has twice watched decay, not because anyone expects it to break.
        //
        // WHAT THIS ALMOST BECAME. The widening's first attempt moved DatePatterns without
        // PeriodParser, so the segmenter began storing periods this transform's guard
        // (!PeriodParser.TryParse) then flagged — a ProposedChange emitted where none was emitted
        // before, on BOTH the asymmetric and the symmetric population. Under the shared-grammar fix
        // the guard returns true, the loop continues, and nothing is proposed at all: not the new
        // change, and not a suppressed version of it.
        //
        // The fixture goes through the REAL segmenter rather than Experience(period: …), because the
        // whole question is what the transform does with what ExtractPeriod actually STORES — and a
        // hand-built period is how the two fixtures above came to rest on a string production could
        // not produce (CLAUDE.md §5, Tests).
        var cv = $"""
            Anna Andersson
            anna@example.com

            Arbetslivserfarenhet
            Systemutvecklare
            Acme AB
            {dateLine}
            Ökade konverteringen med 23 procent.
            """;

        var result = await SuggestAsync(Review.CvReviewFixtures.ResumeFromCvText(cv));

        result.Changes.ShouldNotContain(c => c.Kind == ProposedChangeKind.DateNormalization,
            $"[{dateLine}] is a format the date model reads, so there is nothing to standardise. " +
            "The transform's definition of non-standard is 'our parser cannot read this' — widening " +
            "the parser must make it quieter, never noisier.");
    }

    [Theory]
    [InlineData("2020/01 – 2024/12")]
    [InlineData("2008/09 – 2011/12")]
    public async Task SuggestAsync_ShouldNotProposeDateNormalization_ForTheSlashFormTheModelNoLongerReads(
        string dateLine)
    {
        // THE OTHER SILENCE, and it needs its own theory because it is a DIFFERENT property than
        // "a format the date model reads" — these two are, as of round 5 (decision D′), a format
        // the model does NOT read at all. "2020/01 – 2024/12" was briefly IN the sibling theory
        // above (Klas-direktiv 2026-08-03: recognised-but-undated, so the transform fired on it)
        // and moved here in round 6 once the mismatch between the sibling's own name/message and
        // what these two rows actually measure was found. "2008/09 – 2011/12" is the läsår
        // collision, same mechanism: a valid-month slash pair is unmodelled just as completely as
        // an invalid-month one (decision D′ removed the branch, not narrowed it).
        //
        // DateRange no longer matches the slash point on either endpoint, so the segmenter stores
        // no Period at all for this line (three-line layout) and the transform's own guard —
        // `string.IsNullOrWhiteSpace(period)` — skips it before the PeriodParser check is even
        // reached. Silent, not because the parser declines a stored value, but because nothing is
        // stored to flag (ADR 0136).
        var cv = $"""
            Anna Andersson
            anna@example.com

            Arbetslivserfarenhet
            Systemutvecklare
            Acme AB
            {dateLine}
            Ökade konverteringen med 23 procent.
            """;

        var result = await SuggestAsync(Review.CvReviewFixtures.ResumeFromCvText(cv));

        result.Changes.ShouldNotContain(c => c.Kind == ProposedChangeKind.DateNormalization,
            $"[{dateLine}] stores no Period at all, so there is nothing to flag — a different " +
            "silence than a format the parser can read.");
    }

    [Theory]
    [InlineData("2020/01 – 2024/12")]
    [InlineData("2008/09 – 2011/12")]
    public async Task SuggestAsync_ShouldNotProposeDateNormalization_ForTheSlashFormOnTheFirstLineLayout(
        string dateLine)
    {
        // THE OTHER LAYOUT decision D′'s obligation 8 names. Until ADR 0136 it was silent for a
        // DIFFERENT reason than the three-line case above: the date row IS Lines[0] here, so
        // ExtractPeriod's Year() fallback stored the LEADING bare year ("2020" / "2008") — a value
        // that DOES parse — and the transform's guard exited on `PeriodParser.TryParse` returning
        // true rather than on the "nothing stored" branch. ADR 0136's veto suppresses that fallback
        // (the bare year was a zero-length span claimed for a multi-year tenure), so BOTH layouts
        // now take the `IsNullOrWhiteSpace(period)` branch. The layout coverage stays: the two
        // reached the same silence by different paths once, and a single-layout test could not have
        // told them apart when they did.
        var cv = $"""
            Anna Andersson
            anna@example.com

            Arbetslivserfarenhet
            {dateLine}
            Acme AB
            Ökade konverteringen med 23 procent.
            """;

        var result = await SuggestAsync(Review.CvReviewFixtures.ResumeFromCvText(cv));

        result.Changes.ShouldNotContain(c => c.Kind == ProposedChangeKind.DateNormalization,
            $"[{dateLine}] stores no Period on this layout either, so there is nothing to flag — " +
            "and nothing that could tell the user to rewrite a correct läsår as MM/ÅÅÅÅ.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeDateNormalization_WhenPeriodsAreAlreadyCanonical()
    {
        var resume = Resume(experience:
        [
            Experience(period: "01/2022 – 06/2024", rawText: "Backend-utvecklare 01/2022 – 06/2024"),
        ]);

        Of(await SuggestAsync(resume), ProposedChangeKind.DateNormalization).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeDateNormalization_WhenPeriodIsIsoYearMonthRange()
    {
        // #420 harm 2: an ISO 8601 YYYY-MM range is canonical and machine-readable — the segmenter
        // itself extracts it. B6 must NOT emit a false "icke-standard datumformat" ReformatDate flag
        // on a date the engine already parsed (CLAUDE.md §5: a propose-and-approve flag must not
        // mis-report correct data).
        var resume = Resume(experience:
        [
            Experience(period: "2020-06 – 2024-03", rawText: "Sjuksköterska 2020-06 – 2024-03"),
        ]);

        Of(await SuggestAsync(resume), ProposedChangeKind.DateNormalization).ShouldBeEmpty();
    }

    // ===============================================================
    // 4. GpaStrip — Structural arm RemoveGpa, TextSpan evidence
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldProposeGpaStrip_WhenEducationCitesAGpa()
    {
        var resume = Resume(education:
        [
            Education(rawText: "KTH, Civilingenjör, 2016–2021, GPA 4.0/5.0"),
        ]);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.GpaStrip);

        change.Kind.ShouldBe(ProposedChangeKind.GpaStrip);
        change.Evidence.ShouldBeOfType<TextSpanEvidence>(
            "GpaStrip citerar GPA-spannet i utbildningstexten (TextSpanEvidence).");
        change.Operation.ShouldNotBeNull();
        change.Operation!.Kind.ShouldBe(StructuralTransformKind.RemoveGpa);

        var prov = change.Provenance.ShouldBeOfType<StructuralTransformProvenance>();
        prov.Transform.ShouldBe(StructuralTransformKind.RemoveGpa);
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeGpaStrip_WhenEducationHasNoGpa()
    {
        var resume = Resume(education: [Education(rawText: "KTH, Civilingenjör, 2016–2021")]);

        Of(await SuggestAsync(resume), ProposedChangeKind.GpaStrip).ShouldBeEmpty();
    }

    // ===============================================================
    // 5. AtsSanitization — ATS-profile-only; StripNonStandardChars; never strips åäö
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldProposeAtsSanitization_WhenRawTextHasNonStandardChars()
    {
        // Non-standard glyphs (bullet ornaments / smart symbols) that an ATS parser mangles.
        var resume = Resume(rawText: "Anna Andersson\n★ Ledde teamet ▪ drev projekt → 2024.");

        var change = Single(
            await SuggestAsync(resume, profile: RenderProfile.Ats),
            ProposedChangeKind.AtsSanitization);

        change.Kind.ShouldBe(ProposedChangeKind.AtsSanitization);
        change.Category.ShouldBe(RubricCategory.AtsParsability);
        change.Evidence.ShouldBeOfType<TextSpanEvidence>();
        change.Operation.ShouldNotBeNull();
        change.Operation!.Kind.ShouldBe(StructuralTransformKind.StripNonStandardChars);

        var prov = change.Provenance.ShouldBeOfType<StructuralTransformProvenance>();
        prov.Transform.ShouldBe(StructuralTransformKind.StripNonStandardChars);
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotStripSwedishLetters_WhenSanitizingForAts()
    {
        // åäö (and ÅÄÖ) are valid CV content, NOT "non-standard" — sanitization must never
        // touch them (honest: it removes ornaments, never the user's words, CLAUDE.md §5).
        var resume = Resume(rawText: "Förändrade arbetssättet på avdelningen för kärnverksamheten.");

        var changes = Of(await SuggestAsync(resume, profile: RenderProfile.Ats),
            ProposedChangeKind.AtsSanitization);

        changes.ShouldBeEmpty(
            "Sanering får aldrig flagga åäö som icke-standard — det är giltigt CV-innehåll.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeAtsSanitization_WhenProfileIsVisual()
    {
        // AtsSanitization is an ATS-profile-only concern; the Visual profile never emits it.
        var resume = Resume(rawText: "Anna Andersson\n★ Ledde teamet ▪ drev projekt → 2024.");

        Of(await SuggestAsync(resume, profile: RenderProfile.Visual),
            ProposedChangeKind.AtsSanitization).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuggestAsync_ShouldDetectAstralPlaneEmoji_WhenSanitizingForAts()
    {
        // Emoji are among the most ATS-hostile glyphs and live in the ASTRAL planes (surrogate
        // PAIRS in UTF-16). A per-char scan saw each half as a lone Surrogate and missed every
        // emoji; the rune-based scan detects the whole glyph (#478 Low). The emoji is the ONLY
        // non-standard char here, so pre-fix this yielded ZERO changes (Single would throw).
        const string emoji = "\U0001F600"; // GRINNING FACE, U+1F600 — 2 UTF-16 code units
        var resume = Resume(rawText: $"Anna Andersson\nLedde teamet {emoji} och drev projekt 2024.");

        var change = Single(
            await SuggestAsync(resume, profile: RenderProfile.Ats),
            ProposedChangeKind.AtsSanitization);

        var span = change.Evidence.ShouldBeOfType<TextSpanEvidence>().Span;
        span.Quote.ShouldBe(emoji, "the cited quote is the WHOLE valid rune, never a split surrogate.");
        span.Length.ShouldBe(2);
        char.IsHighSurrogate(span.Quote[0]).ShouldBeTrue();
        span.Start.ShouldBeGreaterThanOrEqualTo(0);
    }

    // ── #478 Low 4 augmentation: astral-plane edge cases beyond the base emoji case ──
    // The rune-based scan must cite the EXACT UTF-16 offset (offset != 0), track its own
    // variable width per rune, count every offending glyph, handle a private-use astral
    // codepoint, keep BMP↔astral widths straight, and never throw on ill-formed UTF-16.

    [Fact]
    public async Task SuggestAsync_ShouldCiteTheExactUtf16Offset_WhenTheAstralEmojiIsMidText()
    {
        // The base test only asserts Start >= 0. This pins the EXACT offset: an astral glyph sitting
        // AFTER multi-byte Swedish letters must be cited at its true UTF-16 index (found here by an
        // independent IndexOf oracle), and Substring(Start, Length) must round-trip back to the whole
        // rune. Pre-fix the per-char scan never flagged the emoji at all (0 changes → Single throws).
        const string emoji = "\U0001F4A1"; // ELECTRIC LIGHT BULB, U+1F4A1 — 2 UTF-16 code units
        var resume = Resume(rawText: $"Förändrade kärnverksamheten på avdelningen {emoji} under 2024.");
        var expectedStart = resume.RawText.IndexOf(emoji, StringComparison.Ordinal);

        var span = Single(
            await SuggestAsync(resume, profile: RenderProfile.Ats),
            ProposedChangeKind.AtsSanitization)
            .Evidence.ShouldBeOfType<TextSpanEvidence>().Span;

        span.Start.ShouldBe(expectedStart,
            "the offset must be the emoji's true UTF-16 index, not a fabricated 0 or a byte offset.");
        span.Start.ShouldBeGreaterThan(0, "the glyph is genuinely mid-text, not at position 0.");
        span.Length.ShouldBe(2);
        resume.RawText.Substring(span.Start, span.Length).ShouldBe(emoji,
            "Substring(Start, Length) must round-trip to the whole rune (offset+width line up with RawText).");
    }

    [Fact]
    public async Task SuggestAsync_ShouldCountEveryAstralGlyphAndCiteTheFirst_WhenSeveralArePresent()
    {
        // Two DISTINCT astral emoji separated by ASCII: the scan must count BOTH (the count rides in
        // the evidence note) and cite the FIRST one at its exact offset. Pre-fix the per-char scan saw
        // four lone surrogates, none in a symbol category → count 0 → 0 changes (Single throws).
        const string first = "\U0001F680"; // ROCKET, U+1F680
        const string second = "\U0001F4C8"; // CHART INCREASING, U+1F4C8
        var resume = Resume(rawText: $"Ledde teamet {first} och drev leveransen {second} till 2024.");
        var expectedStart = resume.RawText.IndexOf(first, StringComparison.Ordinal);

        var evidence = Single(
            await SuggestAsync(resume, profile: RenderProfile.Ats),
            ProposedChangeKind.AtsSanitization)
            .Evidence.ShouldBeOfType<TextSpanEvidence>();

        evidence.Span.Start.ShouldBe(expectedStart, "the FIRST offending rune is cited.");
        evidence.Span.Quote.ShouldBe(first, "the cited quote is the first whole rune, not the second.");
        evidence.Note.ShouldNotBeNull();
        // The count rides as the numeric prefix of the note ("2 icke-standardtecken …") — a
        // language-neutral count, not localized prose. Both astral glyphs must be counted.
        evidence.Note!.ShouldStartWith("2 ");
    }

    [Fact]
    public async Task SuggestAsync_ShouldDetectAnAstralPrivateUseGlyph_WhenSanitizingForAts()
    {
        // A Supplementary Private Use Area-A codepoint (U+F0000, category PrivateUse) is astral too:
        // it encodes as a surrogate pair, so the per-char scan missed it exactly like an emoji. The
        // rune-based scan classifies the WHOLE rune as PrivateUse → flagged, quote round-trips (len 2).
        const string pua = "\U000F0000"; // SUPPLEMENTARY PRIVATE USE AREA-A first codepoint
        var resume = Resume(rawText: $"Anna Andersson\nDrev projektet {pua} till leverans 2024.");
        var expectedStart = resume.RawText.IndexOf(pua, StringComparison.Ordinal);

        var span = Single(
            await SuggestAsync(resume, profile: RenderProfile.Ats),
            ProposedChangeKind.AtsSanitization)
            .Evidence.ShouldBeOfType<TextSpanEvidence>().Span;

        span.Start.ShouldBe(expectedStart);
        span.Length.ShouldBe(2, "an astral private-use codepoint is 2 UTF-16 code units.");
        resume.RawText.Substring(span.Start, span.Length).ShouldBe(pua);
    }

    [Fact]
    public async Task SuggestAsync_ShouldCiteTheFirstOffendingRuneWithItsOwnWidth_WhenABmpSymbolPrecedesAnAstralEmoji()
    {
        // A single-unit BMP symbol (★ U+2605, OtherSymbol) sits BEFORE an astral emoji. The first
        // offending rune is the ★ — cited with LENGTH 1 (its own UTF-16 width), NOT the emoji's 2 —
        // while the count still includes the astral glyph the per-char scan would have missed. This
        // pins that firstOffendingLength is the offending rune's real width, never a hardcoded 1-or-2.
        const string star = "★"; // BLACK STAR, U+2605 — 1 UTF-16 code unit, OtherSymbol
        const string emoji = "\U0001F600"; // GRINNING FACE, U+1F600 — 2 UTF-16 code units
        var resume = Resume(rawText: $"Meriter\n{star} Ledde teamet {emoji} med resultat 2024.");
        var expectedStart = resume.RawText.IndexOf(star, StringComparison.Ordinal);

        var evidence = Single(
            await SuggestAsync(resume, profile: RenderProfile.Ats),
            ProposedChangeKind.AtsSanitization)
            .Evidence.ShouldBeOfType<TextSpanEvidence>();

        evidence.Span.Start.ShouldBe(expectedStart, "the BMP star is the first offending rune.");
        evidence.Span.Quote.ShouldBe(star, "the first offending rune is the star, cited verbatim.");
        evidence.Span.Length.ShouldBe(1, "a BMP symbol is 1 UTF-16 unit — its own width, not the emoji's 2.");
        evidence.Note.ShouldNotBeNull();
        // The count must include the astral emoji the old per-char scan missed (star + emoji = 2).
        evidence.Note!.ShouldStartWith("2 ");
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotThrowAndKeepTheSpanInRange_WhenRawTextContainsALoneSurrogate()
    {
        // Robustness guard (NOT a red-vs-pre-fix case — the per-char scan also never threw here): an
        // ill-formed UTF-16 string carrying a LONE high surrogate must not crash the rune-based scan.
        // EnumerateRunes substitutes U+FFFD for the ill-formed unit, so the whole engine completes and
        // any emitted Ats span stays a valid, in-range slice of RawText (no out-of-range Substring).
        const string loneSurrogate = "\uD83D"; // high surrogate with no following low surrogate
        var resume = Resume(rawText: $"Anna Andersson\nLedde teamet {loneSurrogate} och drev projekt 2024.");

        // A crash in the rune-based scan would surface as a thrown exception here — reaching the
        // assertions below IS the no-crash proof (EnumerateRunes substitutes U+FFFD for the ill-formed unit).
        var result = await SuggestAsync(resume, profile: RenderProfile.Ats);

        foreach (var span in Of(result, ProposedChangeKind.AtsSanitization)
            .Select(c => c.Evidence).OfType<TextSpanEvidence>().Select(e => e.Span))
        {
            span.Start.ShouldBeInRange(0, resume.RawText.Length - span.Length);
            Should.NotThrow(() => resume.RawText.Substring(span.Start, span.Length),
                "any cited Ats span must be a valid, in-range slice of RawText.");
        }
    }

    // ===============================================================
    // 6. PersonnummerStrip (B4) — Structural RemovePersonnummer;
    //    StructuralEvidence with count only (never value/offset); Replacement null
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldProposePersonnummerStrip_WhenPersonnummerFlagged()
    {
        var flagged = PersonnummerScanOutcome.FromMatches(
            PersonnummerScanner.Scan("Personnummer 811218-9876 i CV."));
        var resume = Resume(personnummer: flagged);

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.PersonnummerStrip);

        change.Kind.ShouldBe(ProposedChangeKind.PersonnummerStrip);
        change.Category.ShouldBe(RubricCategory.Structure);
        change.Operation.ShouldNotBeNull();
        change.Operation!.Kind.ShouldBe(StructuralTransformKind.RemovePersonnummer);

        // A pure removal — no before/after replacement text (nothing to quote without
        // echoing the raw personnummer, Inv.1).
        change.Replacement.ShouldBeNull(
            "PersonnummerStrip är en ren borttagning — ingen ProposedReplacement.");

        // Evidence is the PII-safe count/structure, NEVER the raw value or an offset (Inv.1).
        var evidence = change.Evidence.ShouldBeOfType<StructuralEvidence>(
            "B4 citerar antalet strukturellt — aldrig råvärdet eller offset (Inv.1).");
        evidence.Observation.ShouldNotContain("811218-9876", Case.Sensitive,
            "Personnummer-evidensen får aldrig eka råvärdet.");

        change.Provenance.ShouldBeOfType<StructuralTransformProvenance>()
            .Transform.ShouldBe(StructuralTransformKind.RemovePersonnummer);
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposePersonnummerStrip_WhenNoPersonnummerFound()
    {
        Of(await SuggestAsync(Resume(personnummer: PersonnummerScanOutcome.None)),
            ProposedChangeKind.PersonnummerStrip).ShouldBeEmpty();
    }

    // ===============================================================
    // 7. HeadingNormalization — Structural NormalizeHeadingCase
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldProposeHeadingNormalization_WhenAHeadingIsNonStandardCased()
    {
        // A non-standard-cased heading in the raw text (e.g. ALL-CAPS / lowercase).
        var resume = Resume(rawText: "ARBETSLIVSERFARENHET\nBackend-utvecklare, Acme AB, 2021–2024");

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.HeadingNormalization);

        change.Kind.ShouldBe(ProposedChangeKind.HeadingNormalization);
        change.Evidence.ShouldBeOfType<TextSpanEvidence>(
            "HeadingNormalization citerar rubrikspannet (TextSpanEvidence).");
        change.Operation.ShouldNotBeNull();
        change.Operation!.Kind.ShouldBe(StructuralTransformKind.NormalizeHeadingCase);

        change.Provenance.ShouldBeOfType<StructuralTransformProvenance>()
            .Transform.ShouldBe(StructuralTransformKind.NormalizeHeadingCase);
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeHeadingNormalization_WhenHeadingsAlreadyStandard()
    {
        var resume = Resume(rawText: "Arbetslivserfarenhet\nBackend-utvecklare, Acme AB, 2021–2024");

        Of(await SuggestAsync(resume), ProposedChangeKind.HeadingNormalization).ShouldBeEmpty();
    }

    // ===============================================================
    // 8. PhotoStrip — ALWAYS zero in v1 (signal absent from text-only parse)
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldNeverProposePhotoStrip_BecauseTheSignalIsAbsentInV1()
    {
        // The deterministic text-only parse cannot SEE a photo (no layout/image metadata in
        // ParsedResume v1). PhotoStrip must therefore yield ZERO changes — honest "not
        // assessed v1", never a fabricated edit against a signal that does not exist (§5).
        var withPhotoText = Resume(
            rawText: "Anna Andersson\nFoto bifogat\nBackend-utvecklare, Acme AB");

        Of(await SuggestAsync(withPhotoText), ProposedChangeKind.PhotoStrip).ShouldBeEmpty(
            "PhotoStrip är 'ej bedömt v1' — text-parsen ser ingen bild, ingen fabricerad ändring.");
    }

    // ===============================================================
    // 9. SectionReorder — LIVE from Fas 4b 8b.4b (cv-conventions.v1.json)
    //
    // These tests REPLACE `SuggestAsync_ShouldNeverProposeSectionReorder_
    // BecauseNoRecommendedOrderSourceExistsInV1`. That test was not deleted as tidying: it
    // asserted a PREMISE ("no machine-readable recommended order exists"), and 8b.4b makes the
    // premise false by shipping exactly that data source. Its own name said what would end it.
    // A test that pins the ABSENCE of a feature must die when the feature arrives — the honest
    // move is to replace it with tests that pin the behaviour it was standing in for, which is
    // what follows. (The old fixture — Utbildning before Arbetslivserfarenhet — is reused
    // verbatim in the first test below, now asserting the proposal it used to forbid.)
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldProposeSectionReorder_WhenEducationPrecedesExperience()
    {
        // The convention (cv-conventions.v1.json) orders experience BEFORE education. This is the
        // exact fixture the old "never proposes" test used.
        var oddOrder = Resume(
            rawText: "Utbildning\nKTH 2016–2021\nArbetslivserfarenhet\nBackend-utvecklare 2021–2024");

        var change = Single(await SuggestAsync(oddOrder), ProposedChangeKind.SectionReorder);

        change.Kind.ShouldBe(ProposedChangeKind.SectionReorder);
        change.TargetId.ShouldBe("sectionorder:0", "en CV har EN sektionsordning.");
        change.Operation.ShouldNotBeNull();
        change.Operation!.Kind.ShouldBe(StructuralTransformKind.ReorderSection);
        change.Operation.Target.ShouldBe("sektionsordning");
        change.Provenance.ShouldBeOfType<StructuralTransformProvenance>()
            .Transform.ShouldBe(StructuralTransformKind.ReorderSection);
    }

    [Fact]
    public async Task SuggestAsync_ShouldCiteBothOrders_WhenProposingASectionReorder()
    {
        // A reorder the user cannot read is an opaque verdict (§5: never an opaque number). The
        // evidence names the OBSERVED order and the RECOMMENDED order, in the user's OWN headings
        // — the engine invents no vocabulary.
        var oddOrder = Resume(
            rawText: "Utbildning\nKTH 2016–2021\nArbetslivserfarenhet\nBackend-utvecklare 2021–2024");

        var change = Single(await SuggestAsync(oddOrder), ProposedChangeKind.SectionReorder);

        var evidence = change.Evidence.ShouldBeOfType<StructuralEvidence>(
            "En omordning har inget textspann att citera — den är en strukturell observation.");

        evidence.Observation.ShouldBe(
            "Nuvarande ordning: Utbildning, Arbetslivserfarenhet. "
            + "Rekommenderad ordning: Arbetslivserfarenhet, Utbildning.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldCarryNoCvContent_WhenProposingASectionReorder()
    {
        // The payload is deliberately replacement-free (CTO Q2, 2026-07-14): the granule of a
        // reorder is the SECTION, not the character. A Before/After would put two full copies of
        // the CV on the wire to express an ordering.
        var oddOrder = Resume(
            rawText: "Utbildning\nKTH 2016–2021\nArbetslivserfarenhet\nBackend-utvecklare 2021–2024");

        var change = Single(await SuggestAsync(oddOrder), ProposedChangeKind.SectionReorder);

        change.Replacement.ShouldBeNull(
            "En omordning skriver ingen text — ingen Before/After, alltså inget CV-innehåll i payloaden.");

        var observation = change.Evidence.ShouldBeOfType<StructuralEvidence>().Observation;
        observation.ShouldNotContain("KTH", Case.Sensitive, "Evidensen bär rubriker, aldrig CV-innehåll.");
        observation.ShouldNotContain("Backend-utvecklare", Case.Sensitive);
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeSectionReorder_WhenTheCvAlreadyFollowsTheConvention()
    {
        // A proposal that fires on an ALREADY-CORRECT CV is a vacuous proposal.
        var inOrder = Resume(
            rawText: "Arbetslivserfarenhet\nBackend-utvecklare 2021–2024\nUtbildning\nKTH 2016–2021");

        Of(await SuggestAsync(inOrder), ProposedChangeKind.SectionReorder).ShouldBeEmpty(
            "Ordningen följer redan konventionen — det finns ingenting att föreslå.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeSectionReorder_WhenFewerThanTwoSectionsAreRecognised()
    {
        // One section cannot BE out of order. Proposing against a CV whose structure we cannot see
        // would be a verdict without evidence (ADR 0074 Invariant 2).
        var oneSection = Resume(rawText: "Arbetslivserfarenhet\nBackend-utvecklare 2021–2024");

        Of(await SuggestAsync(oneSection), ProposedChangeKind.SectionReorder).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuggestAsync_ShouldSortFreeSectionsAfterTheNamedOnes_KeepingTheirObservedRelativeOrder()
    {
        // The rubric's trailing "→ Övrigt" is the STABILITY of the sort, not a data field: sections
        // the convention does not name follow the named ones and keep the user's own relative order
        // among themselves. Here: Projekt and Referenser are both free, and Projekt was written
        // first, so it must still come first after the sort.
        var resume = Resume(
            rawText: "Projekt\nJobbliggaren\nReferenser\nLämnas på begäran\nArbetslivserfarenhet\nDev 2021–2024");

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.SectionReorder);

        change.Evidence.ShouldBeOfType<StructuralEvidence>().Observation.ShouldBe(
            "Nuvarande ordning: Projekt, Referenser, Arbetslivserfarenhet. "
            + "Rekommenderad ordning: Arbetslivserfarenhet, Projekt, Referenser.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeHeadingNormalization_ForALexiconSynonymTheRenderTableNeverKnew()
    {
        // The D6 FORK (fixed in 8b.4b). "ERFARENHET" is a lexicon synonym of `experience`, so the
        // D6 RULE always saw it — but the D6 TRANSFORM recognised headings through the RENDERER's
        // label table, which holds only "Arbetslivserfarenhet". Its case was therefore never
        // normalised. One criterion, two tables, and they disagreed. The transform now reads the
        // lexicon, which is the owner of recognition (ADR 0107 §3).
        var resume = Resume(rawText: "ERFARENHET\nBackend-utvecklare, Acme AB, 2021–2024");

        var change = Single(await SuggestAsync(resume), ProposedChangeKind.HeadingNormalization);

        change.Replacement.ShouldNotBeNull();
        change.Replacement!.Before.ShouldBe("ERFARENHET");
        change.Replacement.After.ShouldBe("Erfarenhet",
            "En REN versaliseringstransform av användarens egna ord — aldrig en synonym-remap "
            + "till 'Arbetslivserfarenhet' (det vore syntes).");
    }

    [Theory]
    [InlineData("PROJEKT", "Projekt")]
    [InlineData("LEGITIMATION OCH INTYG", "Legitimation och intyg")]
    [InlineData("körkort", "Körkort")]
    public async Task SuggestAsync_ShouldProposeHeadingNormalization_ForAFreeSectionHeading(
        string written, string expected)
    {
        // The OTHER half of the D6 fix, and the guarantee the first mutation round MISSED. 8b.4a's
        // free sections were never in the render table AT ALL — not even in the wrong case — so
        // they were invisible to this transform. The fix reads BOTH lexicon tables; deleting the
        // free-section arm (`&& !_lexicon.FreeSectionIdByHeading.ContainsKey(lexicalKey)`) left the
        // whole suite green, which means half of what commit 98e4492a claims was unproven.
        var change = Single(
            await SuggestAsync(Resume(rawText: $"{written}\nJobbliggaren, 2024")),
            ProposedChangeKind.HeadingNormalization);

        change.Replacement.ShouldNotBeNull();
        change.Replacement!.Before.ShouldBe(written);
        change.Replacement.After.ShouldBe(expected);
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeCanonicalDisplayForm_ForAnAcronymHeadingTheLexiconCarriesADisplayFormFor()
    {
        // #893 (STEG 5). What SuggestAsync_ShouldNotPropose..._ForACompoundHeadingLeadingWithAnAcronym
        // used to FORBID — a test whose own premise (an acronym compound is unnormalisable) this step
        // makes false. "it-kompetenser" is a lexicon synonym of `skills` whose canonical casing
        // ("IT-kompetenser") a pure NormalizeCase cannot recover ("It-kompetenser"). Lexicon v6 carries
        // that display form, so D6 now PROPOSES it — knowledge-bank-sourced (not a pure transform), the
        // After pinned to the resolved KB value, no structural operation. The user wrote it ALL-CAPS.
        var change = Single(
            await SuggestAsync(Resume(rawText: "IT-KOMPETENSER\nC#, PostgreSQL, Kubernetes")),
            ProposedChangeKind.HeadingNormalization);

        change.Replacement.ShouldNotBeNull();
        change.Replacement!.Before.ShouldBe("IT-KOMPETENSER");
        change.Replacement.After.ShouldBe("IT-kompetenser");
        change.Operation.ShouldBeNull("En KB-källad rubrikform bär ingen strukturell operation.");

        var provenance = change.Provenance.ShouldBeOfType<KnowledgeBankProvenance>();
        provenance.Source.ShouldBe("cv-parsing-lexicon");
        provenance.Key.ShouldBe("it-kompetenser");
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeHeadingNormalization_WhenAnAcronymHeadingIsAlreadyInItsDisplayForm()
    {
        // The no-op half: a heading already IN its canonical display form yields nothing — the engine
        // never fabricates a no-change edit. "IT-kompetenser" IS the v6 display form for it-kompetenser.
        Of(await SuggestAsync(Resume(rawText: "IT-kompetenser\nC#, PostgreSQL, Kubernetes")),
            ProposedChangeKind.HeadingNormalization).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuggestAsync_ShouldNotProposeHeadingNormalization_WhenTheDisplayFormHeadingIsCanonicalWithATrailingColon()
    {
        // #893 FINDING 1b (CTO in-block). ARM 1 fires only on a GENUINE casing difference, symmetric
        // with ARM 2, which preserves a trailing colon ("ERFARENHET:" → "Erfarenhet:"). "IT-kompetenser:"
        // is already canonically cased — only a colon differs — so proposing "IT-kompetenser" would strip
        // the colon under a "standardisera versaliseringen" rationale that is false. No proposal.
        Of(await SuggestAsync(Resume(rawText: "IT-kompetenser:\nC#, PostgreSQL, Kubernetes")),
            ProposedChangeKind.HeadingNormalization).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuggestAsync_ShouldProposeCanonicalDisplayForm_ForAnAcronymHeadingInWrongCaseEvenWithATrailingColon()
    {
        // The other half of 1b: a GENUINE casing difference DOES fire even with a trailing colon. The KB
        // arm snaps to the clean canonical value; the colon drops as a documented side effect — every
        // FromKnowledgeBank proposal replaces with the resolved KB value (the cliché/verb arms are alike).
        var change = Single(
            await SuggestAsync(Resume(rawText: "IT-KOMPETENSER:\nC#, PostgreSQL, Kubernetes")),
            ProposedChangeKind.HeadingNormalization);

        change.Replacement.ShouldNotBeNull();
        change.Replacement!.Before.ShouldBe("IT-KOMPETENSER:");
        change.Replacement.After.ShouldBe("IT-kompetenser");
    }

    // Lexicon v9 (#2365): the two hyphenated skills headings it adds carry their display form too.
    [Theory]
    [InlineData("IT-KUNSKAPER", "IT-kunskaper", "it-kunskaper")]
    [InlineData("It-kompetens", "IT-kompetens", "it-kompetens")]
    public async Task SuggestAsync_ShouldProposeCanonicalDisplayForm_ForTheAcronymHeadingsAddedInLexiconV9(
        string written, string expected, string key)
    {
        var change = Single(
            await SuggestAsync(Resume(rawText: $"{written}\nC#, PostgreSQL, Kubernetes")),
            ProposedChangeKind.HeadingNormalization);

        change.Replacement.ShouldNotBeNull();
        change.Replacement!.Before.ShouldBe(written);
        change.Replacement.After.ShouldBe(expected);
        change.Provenance.ShouldBeOfType<KnowledgeBankProvenance>().Key.ShouldBe(key);
    }

    [Theory]
    [InlineData("IT-kunskaper")]
    [InlineData("IT-kompetens")]
    public async Task SuggestAsync_ShouldNotProposeHeadingNormalization_WhenAV9AcronymHeadingIsAlreadyInItsDisplayForm(
        string written) =>
        Of(await SuggestAsync(Resume(rawText: $"{written}\nC#, PostgreSQL, Kubernetes")),
            ProposedChangeKind.HeadingNormalization).ShouldBeEmpty();

    [Fact]
    public void HeadingNormalization_StillDeclines_ForAHyphenatedSynonymThatCarriesNoDisplayForm()
    {
        // B3 (CTO #893). The display-form arm fixes it-kompetenser, but the hyphen guard must SURVIVE
        // as the honest-decline fallback for a FUTURE hyphenated synonym that has no display form yet —
        // otherwise the engine would silently degrade "PL-SQL" → "Pl-sql", a fresh instance of the very
        // bug #893 fixes. Driven over a SYNTHETIC lexicon (parity the loader's fail-loud tests), because
        // every hyphenated synonym in the real asset carries a display form, so
        // nothing in production reaches this arm.
        var lexicon = CvParsingLexiconLoader.LoadFrom(Json(
            """
            { "version": 9,
              "headings": { "skills": ["pl-sql"] },
              "languageHints": { "sv": ["och"] },
              "freeSections": { "projekt": ["projekt"] } }
            """));

        var changes = new HeadingNormalizationTransform(lexicon)
            .Propose(ImprovementContext("PL-SQL\nOracle, T-SQL"));

        changes.ShouldBeEmpty(
            "En bindestrecks-synonym utan display-form ska fortfarande avstå (NormalizeCase skulle " +
            "degradera 'PL-SQL' till 'Pl-sql') — bindestrecks-guarden är kvar som ärlig fallback.");
    }

    private static MemoryStream Json(string json) => new(Encoding.UTF8.GetBytes(json));

    // The minimal context a heading transform proposes against — it reads only RawText + CriterionIdFor;
    // the cliché/verb/analyzer inputs are real fixtures, unused by D6.
    private static CvImprovementContext ImprovementContext(string rawText) =>
        new(Resume(rawText: rawText), Review: null, RenderProfile.Ats, TextLanguage.Swedish,
            RealClicheList(), RealVerbMapping(), Analyzer());

    [Fact]
    public async Task SuggestAsync_ShouldProposeNothing_WhenTheCvIsCleanAndConventionallyOrdered()
    {
        // The shared "clean CV" fixture (§0) has rawText with ZERO recognisable headings, so it is
        // green on BOTH of 8b.4b's new axes by VACUITY — it cannot deviate in order, and it has no
        // heading to normalise. It is therefore not a regression net for them. This CV is clean AND
        // carries correctly-cased headings in the convention's order: it is the net that catches an
        // 8th transform that starts emitting.
        var clean = Resume(rawText:
            "Kontakt\nanna@example.se\n\nProfil\nErfaren backend-utvecklare.\n\n"
            + "Arbetslivserfarenhet\nBackend-utvecklare, Acme AB\n2021–2024\n"
            + "Ledde teamet om 8 personer och ökade konverteringen med 23 procent.\n\n"
            + "Utbildning\nKTH, Civilingenjör\n2016–2021");

        Of(await SuggestAsync(clean), ProposedChangeKind.SectionReorder).ShouldBeEmpty();
        Of(await SuggestAsync(clean), ProposedChangeKind.HeadingNormalization).ShouldBeEmpty();
    }

    // ===============================================================
    // 10. Determinism — same input twice → identical ordered output
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldBeDeterministic_WhenCalledTwiceOnTheSameInput()
    {
        // A CV that triggers several transforms; the proposal list (kinds + targetids +
        // order) must be byte-for-byte identical across runs (a rule engine is deterministic).
        var resume = Resume(
            profile: $"{RealClicheList().Entries[0].Phrase} kvalitet.",
            experience:
            [
                // The period is "13/2020 – 2024" rather than "jan 2022 - juni 2024" since #1060
                // road 3. This fixture exists to exercise SEVERAL transforms at once and compare two
                // runs byte-for-byte, so it needs a period the DateNormalization transform still
                // fires on. Month names are canonical now, so the old value silently dropped that
                // transform out of the comparison — determinism over a smaller set, and nothing
                // would have gone red (dotnet-architect R9, 2026-08-03). The bullet keeps its
                // month-name text: it is prose, and the weak-verb transform is what reads it.
                Experience(
                    period: "13/2020 – 2024",
                    bullets: [$"{Capitalize(RealVerbMapping().WeakVerbs[0].Weak)} ett område jan 2022 - juni 2024."]),
            ]);

        var first = await SuggestAsync(resume);
        var second = await SuggestAsync(resume);

        first.Changes.Select(c => (c.Kind, c.TargetId))
            .ShouldBe(second.Changes.Select(c => (c.Kind, c.TargetId)),
                "Samma input ska ge identisk ordnad utdata (deterministisk motor).");
    }

    // ===============================================================
    // 11. Language dispatch — English CV routes WeakVerb through the English NLP path
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldDispatchEnglishNlpPath_WhenCvIsEnglish()
    {
        // An English CV (DetectedLanguage.En) must analyse via TextLanguage.English without
        // throwing NotSupported (English is wired here per the TextLanguage contract). The
        // weak-verb transform still runs against the Swedish KB (the v1 verb map is Swedish),
        // so the assertion is on the dispatch NOT throwing, not on an English match.
        var resume = Resume(
            detectedLanguage: ResumeLanguage.En,
            profile: "Backend engineer with 8 years building payment platforms.",
            experience:
            [
                Experience(title: "Backend Engineer", organization: "Acme Inc",
                    period: "01/2022 – 06/2024",
                    bullets: ["Led a team of 8 and increased conversion by 23% in 2024."]),
            ]);

        var act = async () => await SuggestAsync(resume);

        await act.ShouldNotThrowAsync(
            "En engelsk CV ska dispatchas via TextLanguage.English, inte kasta NotSupported.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldDispatchSwedishNlpPath_WhenCvIsSwedish()
    {
        var resume = Resume(detectedLanguage: ResumeLanguage.Sv);

        var act = async () => await SuggestAsync(resume);

        await act.ShouldNotThrowAsync();
    }

    // ===============================================================
    // 12. CriterionId — null when review absent, populated when review supplied
    // ===============================================================

    [Fact]
    public async Task SuggestAsync_ShouldProposeWithNullCriterionId_WhenReviewIsNull()
    {
        // The engine still proposes without a prior review (it can detect a cliché on its own);
        // the change carries a null CriterionId because no review criterion is bound to it. Driven
        // via a fake lexicon carrying a drop-in (today's real asset has none — #495).
        var lexicon = FakeLexicon("Brinner för", dropIn: "Byggde X som gav Y");
        var resume = Resume(profile: "Brinner för kvalitet.");

        var change = Single(await SuggestWithAsync(lexicon, resume), ProposedChangeKind.ClicheReplacement);

        change.CriterionId.ShouldBeNull(
            "Utan föregående review är ingen kriterie-id bunden till ändringen.");
    }

    [Fact]
    public async Task SuggestAsync_ShouldPopulateCriterionId_WhenReviewSuppliesTheMatchingCriterion()
    {
        // A supplied review with an A7 FAIL (the cliché criterion) → the ClicheReplacement
        // change is bound to that criterion id (the propose step references the verdict).
        var lexicon = FakeLexicon("Brinner för", dropIn: "Byggde X som gav Y");
        var resume = Resume(profile: "Brinner för kvalitet.");

        var a7Fail = CvCriterionVerdict.Assessed(
            "A7", RubricCategory.Content, CriterionVerdict.Fail,
            [new TextSpanEvidence(new TextSpan(0, "Brinner för".Length, "Brinner för"), "klyscha")]);
        var review = new CvReviewResult(
            RealRubric().Version, RenderProfile.Ats,
            Categories: [],
            Verdicts: [a7Fail],
            CriticalFails: [],
            AssessedCount: 1,
            TotalCount: 1);

        var change = Single(await SuggestWithAsync(lexicon, resume, review), ProposedChangeKind.ClicheReplacement);

        change.CriterionId.ShouldBe("A7",
            "Med en review som flaggar A7 ska klyscha-ändringen bindas till A7.");
    }
}
