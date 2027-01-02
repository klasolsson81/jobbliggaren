using Jobbliggaren.QA.Corpus.Harness;
using Jobbliggaren.QA.Corpus.Layout;
using Jobbliggaren.QA.Corpus.Reporting;
using Shouldly;

namespace Jobbliggaren.QA.Corpus;

/// <summary>
/// PR K (#1060) — the layout fitness corpus. It authors CV documents as real PDF and DOCX
/// BYTES and drives each of them through the product's own chain: <c>CvFileSignature</c> →
/// <c>ImportResumeCommandHandler</c> (extract, personnummer scan, segment, <c>ParsedResume.Create</c>)
/// → <c>AutoPromoteParsedResumeCommandHandler</c> (five gates, DQ6 among them, the internal content
/// mapper, <c>Resume.CreateFromParsed</c>). No database server, no container, no network.
///
/// <para><b>The material difference from the existing corpus.</b> <c>CorpusGenerator</c> starts
/// DOWNSTREAM of the segmenter — it calls <c>ParsedResume.Create</c> with pre-built content and
/// never invokes the segmenter, a fact ADR 0109 §4 records. It therefore could never see the
/// defect that motivated this work. This suite starts UPSTREAM of the extractor, from bytes.</para>
///
/// <para><b>Observe-only</b> (CLAUDE.md §2.5, CTO R3). Not a CI gate. The assert rule is narrow
/// and deliberate:</para>
///
/// <para><i>A hard assert may only take as its subject (a) the bytes this corpus authored, read
/// through a NON-PRODUCTION reader, (b) the corpus's own declarations, or (c) its own emitter.
/// Everything the production chain produces — blank-line counts, heading detection, entry counts,
/// confidence, gate verdicts, promote booleans, content-loss deltas — is RECORDED, never
/// asserted.</i></para>
///
/// <para>That rule is what stops this suite from blocking its own remedy: asserting
/// <c>BlankLineCount == 0</c> would turn every PDF case red the day a boundary fix lands, on a
/// suite whose whole purpose is to measure that fix's effect. (PR E built one and withdrew it;
/// the rule matters exactly as much for the attempt that follows.)</para>
///
/// <para><b>The escape hatch, stated once so it can be cited.</b> An assert whose subject falls
/// outside (a)/(b)/(c) is permitted when it is ARGUED where it lives. The ones that do are
/// enumerated (a)-(e) beside the asserts themselves, and deliberately NOT counted here or in
/// <c>LayoutCorpusEmitterTests</c>, which carried the same count twice more. The list sits
/// directly above the code it describes, so a count beside it is pure redundancy: it went wrong
/// once already ("three" after a fourth landed), and every sweep for its remaining homes came
/// back with a different total than the one before. Deleting it is the only move that ends
/// that. The file reached the ADJACENT conclusion for the case count above — "a numeral beside
/// a catalog anyone can count needs no such archaeology" — and settled there for a digit because
/// that catalog lives in another file. This one does not: it lives beside the asserts themselves,
/// in <c>LayoutCorpus_FromBytes_EmitsReport</c>. One more assert lives in
/// <c>LayoutCorpusEmitterTests</c>, whose subject is
/// <c>AutoPromoteBlockReason</c>'s declared member set. The rule's exclusion is
/// <i>everything the production chain PRODUCES</i>; a declared type surface is not that, and no
/// parsing change can move it. No parsing OUTCOME is asserted anywhere.</para>
///
/// <para>The artifact is written BEFORE any assert runs, so even a breach leaves a complete,
/// readable report on disk.</para>
/// </summary>
public sealed class LayoutCorpusReportTests
{
    /// <summary>The commit this baseline's branch is BASED on — its merge-base, not a commit that
    /// can reproduce the file. Stated that way because the looser reading is false and was read as
    /// a defect: on any PR that changes the product, the baseline beside it carries rows the base
    /// commit cannot produce.
    /// What the string answers is "what was this measured AGAINST", which is the question a
    /// baseline diff asks. It has two homes — here and the committed baseline's own header — and
    /// nothing checks them against each other, so bump it DELIBERATELY when regenerating, never as
    /// a side effect. A stale value would make the provenance string F3 exists for untrustworthy.
    ///
    /// <para><b>It was stale, and the warning above is why that is worth writing down rather than
    /// quietly overwriting.</b> The value read <c>7a5496fe</c> (PR E's merge) while
    /// <c>git log -- baseline/layout-corpus-report.baseline.md</c> shows the file was last
    /// regenerated in <c>a72c77e7</c> (PR B). So the published numbers were post-B behaviour
    /// carrying a pre-B provenance string — a claim true of the run that first produced the file
    /// and false of the one that last wrote it. Corrected 2026-07-28 to this branch's base.</para>
    ///
    /// <para>Bumped to <c>b637b691</c> on 2026-08-03 (#1060 road 3, commit 1) — DELIBERATELY, in
    /// the same commit as the regeneration, because the ordering correction moves the product and
    /// the baseline beside it is re-emitted against that move. This is the second disjunct of the
    /// bump rule, not a side effect: the artefact WAS regenerated, so its provenance did move. The
    /// preceding PR (the predicate promotion) correctly did NOT bump, having regenerated
    /// nothing.</para>
    ///
    /// <para>Bumped to <c>af0f5864</c> on 2026-11-26 (#2249), in the same commit as the
    /// regeneration: entry boundaries read without blank lines move the product.</para>
    ///
    /// <para>Bumped to <c>8960f8d0</c> on 2026-11-29 (#2353), in the same commit as the
    /// regeneration.</para>
    ///
    /// <para>Bumped to <c>bf6d7859</c> on 2026-11-29 (#2347), in the same commit as the
    /// regeneration.</para>
    ///
    /// <para>Bumped to <c>bdad9353</c> by #2365's PR 1 (#2371, merged as <c>d93236624</c>), in the
    /// same commit as its regeneration; this line was not written then.</para>
    ///
    /// <para>Bumped to <c>d6dff3ee</c> on 2026-12-01 (#2357, commit 1), in the same commit as the
    /// regeneration that first publishes §2b, before any router exists in the tree.</para>
    ///
    /// <para>Bumped to <c>dcfc7f80</c> on 2026-12-06 (#2365 PR 2), in the same commit as the
    /// regeneration that adds the seven skills-heading arms.</para>
    ///
    /// <para>Bumped to <c>dd383058</c> on 2026-12-25 (#2420), in the same commit as the regeneration.</para>
    ///
    /// <para>Bumped to <c>51bff4c6</c> on 2026-12-25 (#2349), in the same commit as the regeneration
    /// that adds the drawn-marker arm.</para>
    ///
    /// <para>Bumped to <c>dd6145c6</c> on 2026-12-25 (#2358), in the same commit as the regeneration that
    /// adds the two education arms.</para>
    ///
    /// <para>Bumped to <c>c361605e</c> on 2026-12-26 (#2356), in the same commit as the regeneration that
    /// adds the two profile-link arms.</para>
    /// <para>Bumped to <c>541e38b3</c> on 2026-12-26 (#2465), in the same commit as the regeneration that adds
    /// the Word list arm.</para>
    ///
    /// <para>Bumped to <c>bdc7ab8d</c> on 2026-12-27 (#2574), in the same commit as the regeneration that
    /// adds the five middle-dot arms.</para>
    ///
    /// <para>Bumped to <c>a199958b</c> on 2026-12-28 (#2556), in the same commit as the regeneration that
    /// saves six arms with no complete job or no complete education: rows 35, 36 and 50–53.</para>
    /// </summary>
    private const string BaseCommit = "a199958b";

    [Fact]
    public async Task LayoutCorpus_FromBytes_EmitsReport()
    {
        var ct = TestContext.Current.CancellationToken;

        var observations = new List<LayoutCaseObservation>();
        foreach (var layoutCase in LayoutCaseCatalog.All)
            observations.Add(await LayoutChainRunner.RunAsync(layoutCase, ct));

        var markdown = LayoutCorpusReport.Build(new LayoutCorpusReportData(
            BaseCommit, observations, CvChainProbe.SubstitutedPorts,
            LayoutCaseCatalog.ValidateModelSymmetry()));

        await WriteArtifactAsync(markdown, ct);

        // ── Instrument asserts only, from here down. Failure means the FIXTURE or the EMITTER is
        // broken; none of these can be reddened by a change to the product's parsing behaviour.

        // The asserts below that ARE reachable by production behaviour are listed here, each
        // with its own argument. Stated plainly rather than claimed away, because an earlier
        // revision of this comment said "none of these can be reddened by a change to the
        // product" and that was simply false. It carries NO COUNT any more: the count went wrong
        // once ("three" after a fourth landed) and stale once ("four", correct when written and
        // stale the moment (e) landed — it then SHIPPED stale in two homes across a commit
        // boundary before a sweep found them), and a list sitting directly above the asserts it
        // describes needs no numeral to be checkable.
        //
        //   (a) crash-safety — the probe catches everything the real extractor, segmenter and both
        //       handlers throw, so a throw anywhere in the chain reddens this suite. That is
        //       correct: a corpus that swallows a product crash is not measuring anything.
        //   (b) kind resolution — the subject is production Domain (CvFileSignature). Correct for
        //       the same reason: a case never fed to the handler as the kind it claims measures
        //       nothing.
        //   (c) marker visibility — argued at its own assert below.
        //   (d) ladder well-formedness — argued at its own assert below. NEW 2026-07-28: it used
        //       to be unreachable by construction and is not any more.
        //   (e) block-detail readability — argued at its own assert below (#1060 D3(β) PR 2).
        //
        // Every OTHER production output (blank lines, entry counts, confidence, WHICH gate blocked,
        // promote booleans, the content-loss delta) is recorded, never asserted. Note the narrowing
        // in that list: the ladder's SHAPE is now asserted while the VERDICT it renders still is
        // not — "gate verdicts" unqualified stopped being true when (d) landed.
        var crashed = observations.Where(o => o.CrashedWithExceptionType is not null).ToList();
        crashed.ShouldBeEmpty(
            "INSTRUMENT: a case threw. Types: "
            + string.Join(", ", crashed.Select(o => $"{o.Case.Id}={o.CrashedWithExceptionType}")));

        var badBytes = observations.Where(o => o.ByteProofFailure is not null).ToList();
        badBytes.ShouldBeEmpty(
            "INSTRUMENT: a case's authored bytes do not have the form it claims. "
            + string.Join(" | ", badBytes.Select(o => o.ByteProofFailure)));

        var badFixture = observations.Where(o => o.FixtureProblems.Count > 0).ToList();
        badFixture.ShouldBeEmpty(
            "INSTRUMENT: a model cannot carry the marker oracle. "
            + string.Join(" | ", badFixture.SelectMany(o => o.FixtureProblems)));

        LayoutCaseCatalog.ValidateModelSymmetry().ShouldBeEmpty(
            "INSTRUMENT: the English model is no longer structurally identical to the Swedish one, "
            + "so pin P5's non-difference claim is noise rather than a measurement.");

        // Production-touching assert (d), argued here. TWO causes, and the FIRST is the one a
        // reader will actually hit: the ladder has no arm for the block the handler returned, so
        // it cannot place it. That is reachable by a product change — a new
        // AutoPromoteBlockReason reddens this — and red is the right answer, because the
        // alternative is what shipped before: the artifact narrating an unmapped token as a
        // handler fault while §0 reported the instrument healthy. It does not block its own
        // remedy: the remedy is one arm in GateLadder, in this same suite.
        observations.Where(o => !GateLadder.IsWellFormed(o.Gates)).ShouldBeEmpty(
            "INSTRUMENT: a gate ladder is not well-formed. Either (1) it has no arm for the block "
            + "the handler returned — most likely a new AutoPromoteBlockReason — or (2) it reports "
            + "a rung as passed after one that was never evaluated, which is impossible.");

        observations.Where(o => !o.KindResolved).ShouldBeEmpty(
            "INSTRUMENT: a case's bytes failed CvFileSignature.TryResolve, so it was never fed to "
            + "the handler as the kind it claims to be.");

        // Production-touching assert (e), argued here. TWO causes, and only one of them is
        // production-reachable: (1) the handler renames or drops the {BlockDetail} placeholder,
        // (2) CvChainProbe's own reader breaks — its key constant, its exactly-one rule, or the
        // record it reads. Cause (2) is the reason this assert has to exist HERE: it lives
        // entirely inside this project and no test outside it can see it.
        //
        // It does not block its own remedy, which is the hatch's real test. No parsing, gate,
        // promote or content change can redden it — only the log CONTRACT can, and the remedy is
        // then one const in this suite or the placeholder restored, which is verbatim assert
        // (d)'s accepted argument.
        //
        // Why recording it was not enough, measured rather than argued: with the reader's key
        // misspelled, the suite stayed green while the artifact printed INSTRUMENT: unreadable on
        // five rows and the real code zero times. That degradation is honest and it is also
        // invisible to CI — the artifact is gitignored, only the baseline is tracked, and no test
        // compares them. "A human will notice if a human happens to regenerate and then happens
        // to read" is not a guard (CTO-bind 2026-08-01, Decision 1).
        //
        // THE OTHER DIRECTION, and it is no longer a forecast: #1060 β-1 was the day. The
        // docx-label-first rows promoted, and for the whole of β-1 and β-2 no case in the corpus
        // blocked on IncompleteContent and no row carried a Domain code.
        //
        // FROM #1060 β-3 UNTIL #2357 docx-irreducible-unattributed-experience blocked on
        // IncompleteContent and published Resume.ExperienceCompanyRequired. #2357 saves it with that
        // block kept as free text (§2b), and #2556 does the same for an entry that is the only one of
        // its kind (docx-lone-unattributed-experience, pdf-lone-degreeless-education-line). So no row
        // carries a Domain code again, and the propagation is held by the handler's own test
        // (Handle_LeftPending_EmitsTheBlockDetailPropertyTheCorpusReadsByName).
        //
        // WHAT A CODE-BEARING ROW DID AND DID NOT GIVE, because the distinction is the whole point of
        // this assert. It gave the Domain-code COLUMN a published cell that a regression in that
        // propagation would move. It did NOT re-arm THIS
        // assert, whose red condition is READABILITY (BlockDetailUnreadable).
        // There is exactly one LogLeftPending call site,
        // so a code-bearing row arms no second placeholder — a regression sending null or a
        // non-string in BlockDetail still yields matches.Count == 1, Unreadable false, and this
        // assert green. The earlier revision said a code-bearing row would fix "here"; it fixes
        // the column, one file over.
        //
        // §0's "none" still reads the same for "everything was readable" and "there was nothing to
        // read", and inventing a floor on how many cases must block would be the §2.5 ratchet this
        // suite may not make for itself. Accepted, and the emitter half stays pinned separately by
        // LayoutCorpusEmitterTests over synthetic observations.
        observations.Where(o => o.BlockDetailUnreadable).ShouldBeEmpty(
            "INSTRUMENT: a LeftPending was logged whose BlockDetail property this harness could "
            + "not read. Either the {BlockDetail} placeholder was renamed or removed in "
            + "AutoPromoteParsedResumeCommandHandler, or CvChainProbe's reader broke. The Domain-"
            + "code column is blind until one of the two is restored — it prints an instrument "
            + "marker rather than an em-dash, but nothing else in CI would have said so.");

        // Production-touching assert (c), argued here. It read "The ONE deliberate
        // production-touching assert" until 2026-08-01 — a FIFTH home of the count, eight lines
        // under (e) and twenty-four under (d), and "deliberate" distinguished nothing: all three
        // are equally deliberate and equally argued.
        //
        // A corpus that cannot see its own content must REFUSE TO REPORT rather than report loss:
        // without this, a renderer that silently dropped a job would print a zero delta as "no
        // loss", and a broken extractor would print a full delta as a finding. It stays an assert
        // because no plausible PR B/C/E change removes an authored employer name from the
        // EXTRACTED TEXT — a change that does is a genuine regression and red is the right answer.
        //
        // #2357 widened it to the §2b role keys on the same argument: a block with no employer is
        // traced by its role, and a role the extracted text does not carry would publish a fate for
        // text the corpus never saw.
        var invisible = observations
            .Where(o => o.Markers.Any(m => !m.InExtractedBytes)
                || o.BlockFates.Any(f => f.Fate == BlockFate.NotInExtractedText))
            .Select(o => $"{o.Case.Id} [{o.ExtractionStatus}]: "
                + string.Join(",", o.Markers.Where(m => !m.InExtractedBytes).Select(m => m.Marker)
                    .Concat(o.BlockFates.Where(f => f.Fate == BlockFate.NotInExtractedText).Select(f => f.Block.Key))
                    .Distinct(StringComparer.Ordinal)))
            .ToList();

        invisible.ShouldBeEmpty(
            "EXTRACTION: the corpus cannot see content it authored, so no row below it means "
            + "anything. Verify the extractor before reading any result. " + string.Join(" | ", invisible));
    }

    private static async Task WriteArtifactAsync(string markdown, CancellationToken ct)
    {
        // Deterministic path, no timestamp in the filename (parity CorpusFindingsReportTests):
        // walk up from bin/Debug/net10.0 to the project root, then artifacts/. Gitignored twice
        // (the `tests/Jobbliggaren.QA.Corpus/artifacts/` and bare `artifacts/` entries) — the EMITTER is the deliverable.
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "artifacts"));
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "layout-corpus-report.md"), markdown, ct);
    }
}
