"use client";

import {
  useEffect,
  useId,
  useMemo,
  useRef,
  useState,
  useSyncExternalStore,
  useTransition,
} from "react";
import { useRouter } from "next/navigation";
import { useTranslations } from "next-intl";
import { Search, X } from "lucide-react";
import {
  Q_MAX_LENGTH,
  Q_MIN_LENGTH,
  type JobAdSortBy,
  type SuggestionDto,
} from "@/lib/dto/job-ads";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import {
  BARA_MATCHADE_PARAM,
  buildJobbHref,
  DEFAULT_SORT_BY,
  DISTANS_ON_VALUE,
  DISTANS_PARAM,
  DOLJ_ANSOKTA_PARAM,
  JUNIOR_ON_VALUE,
  JUNIOR_PARAM,
  LENS_AXES,
  MATCHNING_OFF_VALUE,
  MATCHNING_PARAM,
  normalizeParked,
  PARKED_DISTANS_PARAM,
  PARKED_PARAM,
  RELATERADE_ON_VALUE,
  RELATERADE_PARAM,
  sameParked,
  serializeJobbAxis,
  STATUS_ON_VALUE,
  type JobbParkedState,
  type JobbUrlState,
} from "@/lib/job-ads/search-params";
import { captureRecentSearchAction } from "@/lib/actions/recent-searches";
import { composeSuggestionChip } from "@/lib/job-ads/chip-composition";
import {
  buildTaxonomyLabelResolver,
  isLensMove,
  NO_PARENTS,
  pruneCoveredParked,
  type ConceptParents,
} from "@/lib/job-ads/chip-models";
import {
  classifyWord,
  excludedTermOf,
  Q_MAX_EXCLUDED_TERMS,
} from "@/lib/job-ads/search-text-grammar";
import { codedTaxonomyName } from "@/lib/i18n/coded-taxonomy";
import {
  applyClaimsDelta,
  buildLabelIndex,
  claimsCarriedBy,
  EMPTY_CLAIMS,
  enforceClaims,
  getTokenRange,
  isTextRepresentable,
  parseSearchText,
  sameUrlState,
  serializeSearchText,
  updateTextForStateChange,
  type ClaimsDeltaResult,
  type ParsedClaims,
  withoutDisplacedWorktimeWords,
} from "@/lib/job-ads/tokenize";
import { JobAdTypeahead } from "./job-ad-typeahead";
import { useIsSearchStorable } from "./search-storability";

/**
 * The hero search field, which mirrors the current search as text.
 *
 * The field's text is the user's buffer and the URL is the source of truth. The
 * invariant is parse(text) ⊆ state: the state may hold more than the text, because
 * labels that cannot be written as text appear only in the filter row under the
 * results. That row mirrors everything; the field is best effort.
 *
 * - **Typing applies a delta at commit points** (a separator key, Enter or the
 *   search button, picking a suggestion): the difference between the previous and
 *   the new text claims is applied to the state, so filters the text never claimed
 *   are left alone. The word under the caret is still being typed, so deleting
 *   inside a word does not drop its filter on every keystroke.
 * - **Text is never removed by tagging.** Removing a chip in the filter row updates
 *   the text through the external-change sync: a surgical removal that keeps the
 *   order, otherwise a canonical re-serialisation.
 * - Navigation uses `router.replace` with `{ scroll: false }`; the toolbar pushes.
 * - Before hydration and without JavaScript the same field is named `q` and holds
 *   `q`. Once hydrated it has no name, since submitting the mirrored text as q would
 *   filter twice; hidden inputs carry the real parameters.
 */

interface JobbHeroSearchProps {
  taxonomy: TaxonomyTree | null;
  q: string;
  occupationGroup: ReadonlyArray<string>;
  region: ReadonlyArray<string>;
  municipality: ReadonlyArray<string>;
  employmentType: ReadonlyArray<string>;
  worktimeExtent: ReadonlyArray<string>;
  // The filters below are never written as text in the field, but every commit and
  // the no-JS form must carry them. Otherwise a commit from the field (Enter, the
  // search button, a suggestion, clearing, or a live delta while typing) would build
  // a URL without them and silently drop an active filter.
  occupationName: ReadonlyArray<string>;
  remote: boolean;
  /** `?junior=on` (#2261). */
  junior: boolean;
  matchGrades: ReadonlyArray<string>;
  employer: ReadonlyArray<string>;
  // The view toggles set in the filter row. Required, so a caller cannot leave one out and
  // have the next word switch it back.
  matchningOff: boolean;
  includeRelated: boolean;
  hideApplied: boolean;
  onlyMatched: boolean;
  sortBy: JobAdSortBy;
  pageSize?: string;
  /**
   * #2366 — the chip panel's set-aside values. Never text in the field, but carried by every
   * commit, or typing after narrowing a group would erase the set-aside chips.
   */
  parked?: JobbParkedState;
  /** #2366 — each chip value's wider value, from the page's labels read (ADR 0043). */
  parents?: ConceptParents;
}

const emptySubscribe = () => () => {};

/**
 * The help line's notice, one at a time:
 * - `limit`: the search text is full (Q_MAX_LENGTH), so further words are not committed.
 * - `excludeLimit`: the search already excludes Q_MAX_EXCLUDED_TERMS words (#2143).
 * - `tooShort`: the combined search text is shorter than Q_MIN_LENGTH and is not used
 *   in the search; the filters still apply, as in the backend's SearchQueryParser.
 */
type Notice =
  | { kind: "limit" }
  | { kind: "excludeLimit" }
  | { kind: "tooShort"; word: string }
  | null;

export function JobbHeroSearch({
  taxonomy,
  q,
  occupationGroup,
  occupationName,
  region,
  municipality,
  remote,
  junior,
  employmentType,
  worktimeExtent,
  matchGrades,
  employer,
  matchningOff,
  includeRelated,
  hideApplied,
  onlyMatched,
  sortBy,
  pageSize,
  parked,
  parents = NO_PARENTS,
}: JobbHeroSearchProps) {
  const router = useRouter();
  const t = useTranslations("jobads.ui");
  const tEnum = useTranslations("jobads.enums");
  const [, startTransition] = useTransition();
  const helpId = useId();
  const noticeId = useId();

  const hydrated = useSyncExternalStore(
    emptySubscribe,
    () => true,
    () => false,
  );

  // #2148 — the reader's name for heltid, deltid, vikariat … is indexed beside the source
  // label, so what the field writes back parses to the same filter in every locale.
  const labelIndex = useMemo(
    () =>
      buildLabelIndex(taxonomy, (conceptId, fallback) =>
        codedTaxonomyName(tEnum, conceptId, fallback),
      ),
    [taxonomy, tEnum],
  );
  const resolveLabel = useMemo(
    () =>
      buildTaxonomyLabelResolver(taxonomy, {
        coded: (conceptId, fallback) => codedTaxonomyName(tEnum, conceptId, fallback),
        unknownCode: (code) => t("toolbar.unknownCode", { code }),
      }),
    [taxonomy, t, tEnum],
  );

  const base = useMemo<JobbUrlState>(
    () => ({
      q,
      occupationGroup: [...occupationGroup],
      occupationName: [...occupationName],
      region: [...region],
      municipality: [...municipality],
      remote,
      junior,
      employmentType: [...employmentType],
      worktimeExtent: [...worktimeExtent],
      matchGrades: [...matchGrades],
      employer,
      matchningOff,
      includeRelated,
      hideApplied,
      onlyMatched,
      sortBy,
      pageSize,
      parked,
    }),
    [
      q,
      occupationGroup,
      occupationName,
      region,
      municipality,
      remote,
      junior,
      employmentType,
      worktimeExtent,
      matchGrades,
      employer,
      matchningOff,
      includeRelated,
      hideApplied,
      onlyMatched,
      sortBy,
      pageSize,
      parked,
    ],
  );

  // The field's text starts as the canonical mirror of the URL the page loaded with,
  // so a recent search or a direct link shows its search.
  const [text, setText] = useState(() =>
    serializeSearchText(base, resolveLabel, labelIndex),
  );
  const [caret, setCaret] = useState<number | null>(null);
  // Both notices guard the same thing: navigating with a q the backend would reject
  // with 400, which would show the technical-error card while the user types.
  const [notice, setNotice] = useState<Notice>(null);
  const [announcement, setAnnouncement] = useState("");

  // Whether this search is saved in recent searches. It is true after a deliberate
  // commit (Enter, the search button, a suggestion, clearing) and false after a live
  // delta. commit() sets it, and an external change sets it to true, since navigating
  // to a recent search means it is already saved. `saveReceipt` is the short inline
  // confirmation after the user clicks save; the next edit clears it.
  // A page loaded from a link starts unsaved, so a shared or bookmarked search can be saved by its
  // recipient. `failed` is the line that says a save did not go through (#2285).
  const [savedByIntent, setSavedByIntent] = useState(false);
  const [saveReceipt, setSaveReceipt] = useState<
    "none" | "awaiting" | "retrying" | "shown" | "failed"
  >("none");
  const searchButtonRef = useRef<HTMLButtonElement>(null);
  // #2285 — the search this component last committed, read when a capture answers: an answer for a
  // search the user has since left changes nothing on screen. Kept in step with `lastCommitted` below.
  const latestCommitRef = useRef<JobbUrlState>(base);

  // The text claims last applied: the base for the next delta. It starts from the
  // initial text, so the mirrored search is not committed again as new claims. It is
  // state, not a ref, because the render-time check below reads and writes it.
  const [prevClaims, setPrevClaims] = useState<ParsedClaims>(() =>
    parseSearchText(text, labelIndex, null),
  );

  // The working state: the URL state as this component knows it, including its own
  // commits still in flight. Deltas apply to this, not to a useOptimistic overlay,
  // which reverts to the stale base between transitions and would drop just-committed
  // filters from the next delta's base.
  const [lastCommitted, setLastCommitted] = useState<JobbUrlState>(base);
  // An external change (a recent search, the chip panel) moves it as well as a commit does.
  useEffect(() => {
    latestCommitRef.current = lastCommitted;
  }, [lastCommitted]);
  // Detects this component's own round trips. It must be a list: with two commits in
  // flight, a single value misclassified the first arriving props as an external
  // change and re-serialised the text mid-typing. A base matching any entry is our
  // own (the list is pruned up to the match and lastCommitted is left alone, since it
  // is ahead of base until the list empties); anything else is external.
  const [recentCommits, setRecentCommits] = useState<JobbUrlState[]>([]);
  const [prevBase, setPrevBase] = useState(base);
  const [prevParents, setPrevParents] = useState(parents);
  if (base !== prevBase) {
    const hitIndex = recentCommits.findIndex((s) => sameUrlState(base, s));
    const adoptViewState = (ownCommitsPending: boolean) => {
      // sameUrlState ignores sort, page size, the view toggles and the set-aside chips (#2366),
      // so they are taken from the base here. Otherwise an external sort change with unchanged
      // filters would leave a stale sortBy in the delta base, and the next text commit would
      // silently revert it; the same holds for a toggle in the filter row and for a chip set
      // aside in the chip panel.
      const adoptParked =
        !ownCommitsPending && !sameParked(lastCommitted.parked, base.parked);
      if (
        lastCommitted.sortBy !== base.sortBy ||
        lastCommitted.pageSize !== base.pageSize ||
        lastCommitted.matchningOff !== base.matchningOff ||
        lastCommitted.includeRelated !== base.includeRelated ||
        lastCommitted.hideApplied !== base.hideApplied ||
        lastCommitted.onlyMatched !== base.onlyMatched ||
        adoptParked
      )
        setLastCommitted({
          ...lastCommitted,
          sortBy: base.sortBy,
          pageSize: base.pageSize,
          matchningOff: base.matchningOff,
          includeRelated: base.includeRelated,
          hideApplied: base.hideApplied,
          onlyMatched: base.onlyMatched,
          ...(adoptParked ? { parked: base.parked } : {}),
        });
    };
    if (hitIndex >= 0) {
      // Our own commit has arrived: the text stays as it is. A later commit with the same filters
      // as this base replaced the URL with itself, so no props will ever answer it; it is pruned
      // rather than left to block the view state below (#2366, code-reviewer Minor 7).
      const pending = recentCommits.slice(hitIndex + 1).filter((s) => !sameUrlState(base, s));
      setRecentCommits(pending);
      adoptViewState(pending.length > 0);
    } else if (sameUrlState(base, lastCommitted)) {
      // The filters match what was last committed; only a parameter outside the
      // state changed. The text already mirrors this state, so it is not re-synced.
      // This keeps the re-render after a stored search (#2285) from
      // re-serialising the user's text. The comparison
      // is against lastCommitted, not prevBase: prevBase can be stale, and a real
      // external "clear all" must not be mistaken for a no-op.
      adoptViewState(recentCommits.length > 0);
    } else {
      // An external change (the chip panel, "clear all", a recent search): sync the text and reset the delta bookkeeping, caret, notice and
      // announcement. Otherwise a stale suggestion query could keep the list open,
      // and an identical later announcement would not be read out.
      const lensMove = isLensMove(prevBase, base, { ...prevParents, ...parents });
      // Distans is not text-representable: a lens click that moves only Distans keeps the text.
      const nextText =
        lensMove && sameUrlState({ ...prevBase, remote: base.remote }, base)
          ? text
          : updateTextForStateChange(text, prevBase, base, resolveLabel, labelIndex);
      setText(nextText);
      setPrevClaims(
        claimsCarriedBy(parseSearchText(nextText, labelIndex, null), base),
      );
      setNotice(null);
      setCaret(null);
      setAnnouncement("");
      setLastCommitted(base);
      setRecentCommits([]);
      // State that came from the URL counts as saved: a recent search already is. A lens click in
      // the chip panel is view-state over the same search and stores nothing, so it leaves the
      // saved-or-not state as it was (#2366, ADR 0060).
      if (!lensMove) setSavedByIntent(true);
      setSaveReceipt("none");
    }
    setPrevBase(base);
    setPrevParents(parents);
  }

  // `markCommit` marks a deliberate commit (Enter, the search button, a suggestion,
  // clearing), which stores the search; a live delta does not (#2285, ADR 0060). The
  // navigation goes first and the Server Action after it, so Next queues the action behind
  // the navigation and the results are not held up by the store. A search the backend did
  // not store, while it is still the one on screen, offers "Spara sökningen" again.
  function commit(proposed: JobbUrlState, announce: string, markCommit = false) {
    // #2366 — the state kept as the next delta's base holds the set-aside chips as the URL
    // writer will write them. Without this, a word that empties a group would leave that
    // group's set-aside chips in the base, and a later word in the same group would bring
    // them back. A set-aside value an active wider value covers is dropped, as every writer does.
    const next: JobbUrlState =
      proposed.parked === undefined
        ? proposed
        : {
            ...proposed,
            parked: pruneCoveredParked(
              proposed,
              normalizeParked(proposed, proposed.parked),
              parents,
            ),
          };
    setLastCommitted(next);
    setRecentCommits((prev) => [...prev, next].slice(-10));
    setSavedByIntent(markCommit);
    if (saveReceipt !== "none") {
      setSaveReceipt("none");
      if (!announce) setAnnouncement("");
    }
    startTransition(() => {
      router.replace(buildJobbHref(next), { scroll: false });
    });
    if (markCommit) {
      void captureRecentSearchAction(next)
        .catch(() => ({ stored: false }))
        .then(({ stored }) => {
          if (!stored && sameUrlState(latestCommitRef.current, next)) setSavedByIntent(false);
        });
    }
    if (announce) setAnnouncement(announce);
  }

  // The one place that decides which notice wins. `limit` outranks `tooShort`: at the
  // limit the user loses typed text, while a short word is merely not used.
  function noticeFor(result: ClaimsDeltaResult): Notice {
    if (result.rejectedQ.length > 0) return { kind: "limit" };
    if (result.rejectedExcluded.length > 0) return { kind: "excludeLimit" };
    const tooShort = result.tooShortQ[0];
    if (tooShort !== undefined) return { kind: "tooShort", word: tooShort };
    return null;
  }

  // Notices are announced through the component's single live region. The help line
  // is therefore not a role="status" of its own, which would read the whole help text
  // aloud again every time a notice cleared.
  function noticeText(next: Notice): string | null {
    if (next?.kind === "limit")
      return t("heroSearch.limitNotice", { max: Q_MAX_LENGTH });
    if (next?.kind === "excludeLimit")
      return t("heroSearch.excludeLimitNotice", { max: Q_MAX_EXCLUDED_TERMS });
    if (next?.kind === "tooShort")
      return t("heroSearch.minNotice", {
        min: Q_MIN_LENGTH,
        word: next.word,
      });
    return null;
  }

  function noticeAnnouncement(next: Notice): string[] {
    const text = noticeText(next);
    return text ? [text] : [];
  }

  // #2143 — an excluded word is announced by its bare term: a screen reader at its default
  // punctuation level would read "-deltid" as "deltid", the same as adding the word.
  function announceAdded(label: string): string {
    const excludedTerm = excludedTermOf(label);
    return excludedTerm === null
      ? t("heroSearch.announceAdded", { label })
      : t("heroSearch.announceExcluded", { label: excludedTerm });
  }

  // Omfattning is a radio, so a later omfattning word displaces an earlier one (#2148): the
  // earlier word is removed from the text, since a word that no longer means anything must not
  // stay in the field. Anything removed puts the caret at the end, where the user is typing.
  function dropDisplacedWords(
    typedText: string,
    typedCaret: number | null,
  ): { nextText: string; caretIndex: number | null } {
    const nextText = withoutDisplacedWorktimeWords(typedText, labelIndex, typedCaret);
    if (nextText === typedText) return { nextText, caretIndex: typedCaret };
    setText(nextText);
    setCaret(null);
    return { nextText, caretIndex: null };
  }

  // Parse the text, diff it against the previous claims, and apply the difference.
  function runDelta(typedText: string, typedCaret: number | null) {
    const { nextText, caretIndex } = dropDisplacedWords(typedText, typedCaret);
    const claims = parseSearchText(nextText, labelIndex, caretIndex);
    const result = applyClaimsDelta(lastCommitted, prevClaims, claims, taxonomy);
    setPrevClaims(result.appliedClaims);
    const nextNotice = noticeFor(result);
    setNotice(nextNotice);
    const announce = [
      ...result.addedLabels.map(announceAdded),
      ...result.removedLabels.map((l) =>
        t("heroSearch.announceRemoved", { label: l }),
      ),
      ...noticeAnnouncement(nextNotice),
    ].join(". ");
    if (!sameUrlState(result.next, lastCommitted)) {
      commit(result.next, announce);
    } else if (announce) {
      // Nothing to commit (for example a one-letter word), but the notice must still
      // reach a screen reader.
      setAnnouncement(announce);
    }
  }

  // #1787 — the server-rendered field shows `q` and is the same element once hydrated.
  // React keeps what was typed into it, but the first hydrated render would write `text`
  // over it. So it is adopted verbatim, with the claims the field showed as delta base:
  // Sök applies exactly that edit and leaves the URL's other filters alone.
  function adoptTypedText(typed: string) {
    setText(typed);
    setCaret(null);
    setPrevClaims(parseSearchText(q, labelIndex, null));
  }

  function adoptTextTypedBeforeHydration(input: HTMLInputElement | null) {
    if (!hydrated && input !== null && input.value !== q)
      adoptTypedText(input.value);
  }

  function onFieldChange(nextText: string, caretIndex: number | null) {
    setText(nextText);
    setCaret(caretIndex);
    // Any edit makes a "saved" confirmation stale, from the first keystroke.
    if (saveReceipt !== "none") setSaveReceipt("none");
    // The too-short notice describes the last attempted search, so any edit makes it
    // stale. A word in progress is not a commit point, so without this the notice could
    // stay while the field showed more characters, or while the field was empty and had
    // no clear button to dismiss it. If the text is still too short, the next commit
    // sets the notice again.
    if (notice?.kind === "tooShort") {
      setNotice(null);
      // Clear the announcement too. Otherwise the next too-short attempt produces an
      // identical string, the live region does not change, and a screen reader hears
      // nothing (WCAG 4.1.3). Pressing search twice on the same short word without an
      // edit stays silent on purpose: nothing new has happened.
      setAnnouncement("");
    }
    // A commit point is a separator just before the caret: a word was just finished.
    // Deleting alone is not committed per keystroke; the delta lands at the next
    // commit point or Enter.
    const justTyped = caretIndex !== null ? nextText[caretIndex - 1] : null;
    if (justTyped === " " || justTyped === ",")
      runDelta(nextText, caretIndex);
  }

  // A suggestion picked by click, Tab or arrow keys and Enter. Its label is written
  // into the text only if parsing would find it again (isTextRepresentable for a
  // filter; a title must contain no taxonomy words); otherwise the text would claim
  // a filter the state does not have. The state goes through the delta path, then the
  // pick itself is composed in (so a label that cannot be inserted still reaches the
  // state), and enforceClaims runs last so that composing cannot drop a filter the
  // text claims.
  function onSelectSuggestion(suggestion: SuggestionDto) {
    const range =
      caret !== null
        ? getTokenRange(text, caret)
        : getTokenRange(text, text.length);
    const insertable =
      suggestion.kind === "Title"
        ? parseSearchText(suggestion.label, labelIndex, null).matches
            .length === 0
        : // An employer is never written into the field: if it were, "Volvo" typed as
          // free text would claim an `?employer=` the user never chose. The employer
          // filter is set only through composeSuggestionChip and removed through the
          // chip panel. It is checked explicitly rather than relying on employers
          // having no conceptId.
          suggestion.kind !== "Employer" &&
          suggestion.conceptId !== null &&
          isTextRepresentable(
            suggestion.label,
            { kind: suggestion.kind, conceptId: suggestion.conceptId },
            labelIndex,
          );
    const insert = insertable ? `${suggestion.label} ` : "";
    const composedText = range
      ? text.slice(0, range.start) + insert + text.slice(range.end)
      : text + (text.length > 0 && !/[ ,]$/.test(text) ? " " : "") + insert;
    const { nextText } = dropDisplacedWords(composedText, null);

    const claims = parseSearchText(nextText, labelIndex, null);
    const delta = applyClaimsDelta(lastCommitted, prevClaims, claims, taxonomy);
    const withSelection = enforceClaims(
      composeSuggestionChip(suggestion, delta.next, taxonomy),
      delta.appliedClaims,
      taxonomy,
    );

    setText(nextText);
    setCaret(null);
    setPrevClaims(delta.appliedClaims);
    // composeSuggestionChip can append a title word to q after applyClaimsDelta has
    // applied the minimum-length rule, so a one-letter title suggestion could commit
    // `?q=C` without a notice. The server-side clamp in page.tsx still prevents a 400.
    const selectNotice = noticeFor(delta);
    setNotice(selectNotice);
    // A pick always commits with intent, so the search is saved, even when it does not
    // change the filters (picking an applied suggestion again means "run it again").
    commit(
      withSelection,
      [
        t("heroSearch.announceAdded", { label: suggestion.label }),
        ...noticeAnnouncement(selectNotice),
      ].join(". "),
      true,
    );
  }

  // Search or Enter without a highlighted suggestion: the whole text is final, including
  // the word in progress. It always commits with intent, even when the
  // filters are unchanged, because searching again should move the search to the top of
  // the recent list.
  function onSubmitText() {
    const { nextText: submitted } = dropDisplacedWords(text, null);
    const claims = parseSearchText(submitted, labelIndex, null);
    const result = applyClaimsDelta(lastCommitted, prevClaims, claims, taxonomy);
    setPrevClaims(result.appliedClaims);
    const submitNotice = noticeFor(result);
    setNotice(submitNotice);
    commit(
      result.next,
      [
        ...result.addedLabels.map(announceAdded),
        ...result.removedLabels.map((l) =>
          t("heroSearch.announceRemoved", { label: l }),
        ),
        ...noticeAnnouncement(submitNotice),
      ].join(". "),
      true,
    );
  }

  // The clear button removes the text and the filters the text claimed, but not filters
  // chosen in the popovers: a delta against empty claims removes exactly prevClaims.
  // It commits through commit(), so the returning props are recognised as our own and
  // the text is not re-serialised. It commits with intent.
  function onClear() {
    const delta = applyClaimsDelta(lastCommitted, prevClaims, EMPTY_CLAIMS, taxonomy);
    setText("");
    setCaret(null);
    setPrevClaims(EMPTY_CLAIMS);
    setNotice(null);
    commit(delta.next, t("heroSearch.announceCleared"), true);
  }

  // Suggestions are for the word under the caret, not the whole search text. A word being
  // excluded asks for none: every suggestion would add what the user is taking away.
  const caretToken =
    caret !== null ? getTokenRange(text, caret) : null;
  const caretWord = caretToken
    ? text.slice(caretToken.start, caretToken.end)
    : "";
  const suggestQuery =
    classifyWord(caretWord).kind === "positive" ? caretWord : "";

  const committedQ = lastCommitted.q.trim();
  const committedParked = normalizeParked(lastCommitted, lastCommitted.parked);

  // The no-JS fallback's axis fields, serialised through the SAME writer the two
  // URL builders use so this producer cannot drift from them onto the repeated
  // form. Empty axes are dropped, so a native GET keeps writing a clean URL.
  const axisInputs: ReadonlyArray<readonly [string, string]> = (
    [
      ["occupationGroup", lastCommitted.occupationGroup],
      ["occupationName", lastCommitted.occupationName],
      ["region", lastCommitted.region],
      ["municipality", lastCommitted.municipality],
      ["employmentType", lastCommitted.employmentType],
      ["worktimeExtent", lastCommitted.worktimeExtent],
      ["matchGrades", lastCommitted.matchGrades],
      ["employer", lastCommitted.employer ?? []],
      // #2366 — the set-aside chips, last, as the URL builders write them.
      ...LENS_AXES.map(
        (axis) => [PARKED_PARAM[axis], committedParked[axis]] as const,
      ),
    ] as const
  )
    .map(([name, values]) => [name, serializeJobbAxis(values)] as const)
    .filter(([, joined]) => joined.length > 0);

  // The axes the backend can store. Not junior: a junior search is never stored (#2261), so
  // counting it would only reserve an empty line.
  const hasSavableSearch =
    committedQ.length > 0 ||
    lastCommitted.occupationGroup.length > 0 ||
    lastCommitted.occupationName.length > 0 ||
    lastCommitted.region.length > 0 ||
    lastCommitted.municipality.length > 0 ||
    lastCommitted.remote ||
    lastCommitted.employmentType.length > 0 ||
    lastCommitted.worktimeExtent.length > 0 ||
    (lastCommitted.employer ?? []).length > 0;

  // "Spara sökningen" shows when a savable search has not been committed with intent.
  // Clicking it stores the search on screen through the Server Action, with no navigation
  // (#2285), and hides the button.
  async function onSaveSearch() {
    // The confirmation is announced through the persistent live region below. A live
    // region mounted together with its content is not reliably announced by every
    // screen reader, so the visible confirmation is aria-hidden. #2199 PR 2b: both wait
    // for the answer, and focus moves to the search button, the control before this one,
    // since this one unmounts. A save that did not go through says so and offers the
    // button again.
    const saving = lastCommitted;
    setSavedByIntent(true);
    setSaveReceipt(saveReceipt === "failed" ? "retrying" : "awaiting");
    setAnnouncement("");
    searchButtonRef.current?.focus();
    const { stored } = await captureRecentSearchAction(saving).catch(() => ({ stored: false }));
    if (!sameUrlState(latestCommitRef.current, saving)) return;
    if (stored) {
      setSaveReceipt("shown");
      setAnnouncement(t("heroSearch.saved"));
    } else {
      setSavedByIntent(false);
      setSaveReceipt("failed");
      setAnnouncement(t("heroSearch.saveFailed"));
    }
  }
  // #2199 PR 2b — offered only when the backend says this very search would be stored: a
  // personnummer or a religious occupation comes back `false`, and so does a search whose
  // results have not answered yet. No verdict, no action, and no copy explaining it.
  const isStorable = useIsSearchStorable(lastCommitted);
  const showSaveAction =
    hydrated && hasSavableSearch && !savedByIntent && isStorable;

  return (
    <form
      action="/jobb"
      method="get"
      className="jp-hero__searchblock"
      onSubmit={(e) => {
        e.preventDefault();
        onSubmitText();
      }}
    >
      <label htmlFor="jobb-q" className="jp-hero__searchlabels">
        {t("heroSearch.fieldLabel")}
      </label>
      <div className="jp-hero__searchrow">
        {/* Pre-hydration/no-JS the field is named q, so a native GET carries what
            is typed as q (the backend parser is the SPOT and takes a raw string). */}
        <JobAdTypeahead
          id="jobb-q"
          name={hydrated ? undefined : "q"}
          value={hydrated ? text : q}
          inputRef={adoptTextTypedBeforeHydration}
          combobox={hydrated}
          suggestQuery={suggestQuery}
          onChange={hydrated ? onFieldChange : adoptTypedText}
          onSelect={onSelectSuggestion}
          selectOnTab
          wrapperClassName="jp-hero__searchfield"
          inputClassName="jp-hero__input"
          ariaDescribedBy={notice ? `${helpId} ${noticeId}` : helpId}
        />
        {/* Replaces the browser's own clear button (hidden in CSS), which cleared the
            text without committing a delta, so the filters survived. Shown only when
            there is text to clear. */}
        {hydrated && text.length > 0 && (
          <button
            type="button"
            className="jp-hero__clearbtn"
            onClick={onClear}
            aria-label={t("heroSearch.clearField")}
          >
            <X size={18} aria-hidden="true" />
          </button>
        )}
        <button ref={searchButtonRef} type="submit" className="jp-hero__searchbtn">
          <Search size={18} aria-hidden="true" /> {t("heroSearch.submit")}
        </button>
      </div>
      {/* The help text carries the instruction; the field has no placeholder. It is not
          a role="status": notices are announced through the component's single live
          region. A notice is added below the help text rather than replacing it, so the
          instruction stays visible and in the field's description when it is most
          needed. Both lines are in aria-describedby (GOV.UK's hint and message). */}
      <p id={helpId} className="jp-hero__searchhelp">
        {t("heroSearch.help")}
      </p>
      {noticeText(notice) !== null && (
        <p
          id={noticeId}
          className="jp-hero__searchhelp jp-hero__searchhelp--notice"
        >
          {noticeText(notice)}
        </p>
      )}

      {/* "Spara sökningen" is a button, not a link, since it does not navigate. After a
          click a short inline confirmation stays until the search changes. #2199 PR 2b: both
          sit in a slot of fixed height that exists whenever the search is savable, so the
          action arriving with the results, or never arriving, moves nothing below it
          (design-reviewer, 2b plan read). */}
      {(hasSavableSearch || saveReceipt !== "none") && (
        <div
          className={
            saveReceipt === "retrying"
              ? "jp-hero__searchsaveslot jp-hero__searchsaveslot--retry"
              : "jp-hero__searchsaveslot"
          }
        >
          {showSaveAction && (
            <button
              type="button"
              className="jp-hero__searchsaveaction"
              onClick={onSaveSearch}
            >
              {t("heroSearch.save")}
            </button>
          )}
          {saveReceipt === "shown" && (
            // Visual only: the live region below announces it.
            <p className="jp-hero__searchsaved" aria-hidden="true">
              {t("heroSearch.saved")}
            </p>
          )}
          {saveReceipt === "failed" && (
            // #2285 — a save that did not go through; the live region below announces it too.
            <p className="jp-hero__searchhelp jp-hero__searchhelp--notice" aria-hidden="true">
              {t("heroSearch.saveFailed")}
            </p>
          )}
        </div>
      )}

      {/* Announces added and removed filters. The visible feedback is in the filter
          row under the results, far from the field. */}
      <p role="status" aria-live="polite" className="sr-only">
        {announcement}
      </p>

      {/* The active filters as hidden inputs. After hydration the visible field has no
          name, so the committed free-text q travels in a hidden input instead. */}
      {hydrated && committedQ.length > 0 && (
        <input type="hidden" name="q" value={committedQ} />
      )}
      {/* ONE hidden input per axis, carrying the values joined — NOT one input
          per value.
          This form is the route's THIRD producer of these axes — after
          `buildJobbHref` and `buildPageHref`, the only two builders on this
          route — and the only one that cannot call a URL builder: a native GET serialises whatever shape
          these fields have. Emitting one input per value would make a no-JS
          submit write the REPEATED form, which is exactly the router-cache
          collision `serializeJobbAxis` exists to remove — and one producer still
          writing it is enough to put the defect back for everyone who submits
          this form (that is how it survived the first pass on `/foretag/sok`,
          code-reviewer #1134). Serialising through the shared writer is what
          keeps this producer from drifting from the two builders. */}
      {axisInputs.map(([name, joined]) => (
        <input key={name} type="hidden" name={name} value={joined} />
      ))}
      {/* Remote work is a flag with one value, not a joined id list, so it sits outside
          axisInputs. Without it a native GET before hydration would drop `?distans=on`. */}
      {lastCommitted.remote && (
        <input type="hidden" name={DISTANS_PARAM} value={DISTANS_ON_VALUE} />
      )}
      {/* #2395 — a set-aside Distans, a flag like Distans itself. */}
      {committedParked.remote && (
        <input type="hidden" name={PARKED_DISTANS_PARAM} value={DISTANS_ON_VALUE} />
      )}
      {/* #2261 — the junior flag, for the same reason: a native GET would drop `?junior=on`. */}
      {lastCommitted.junior && (
        <input type="hidden" name={JUNIOR_PARAM} value={JUNIOR_ON_VALUE} />
      )}
      {/* The view toggles, flags as well: a native GET would switch them back. */}
      {lastCommitted.matchningOff && (
        <input type="hidden" name={MATCHNING_PARAM} value={MATCHNING_OFF_VALUE} />
      )}
      {lastCommitted.includeRelated && (
        <input type="hidden" name={RELATERADE_PARAM} value={RELATERADE_ON_VALUE} />
      )}
      {lastCommitted.hideApplied && (
        <input type="hidden" name={DOLJ_ANSOKTA_PARAM} value={STATUS_ON_VALUE} />
      )}
      {lastCommitted.onlyMatched && (
        <input type="hidden" name={BARA_MATCHADE_PARAM} value={STATUS_ON_VALUE} />
      )}
      {sortBy !== DEFAULT_SORT_BY && (
        <input type="hidden" name="sortBy" value={sortBy} />
      )}
      {pageSize && <input type="hidden" name="pageSize" value={pageSize} />}
    </form>
  );
}
