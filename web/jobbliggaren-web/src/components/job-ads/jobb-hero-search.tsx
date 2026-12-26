"use client";

import {
  useEffect,
  useId,
  useImperativeHandle,
  useMemo,
  useRef,
  useState,
  useSyncExternalStore,
} from "react";
import { useTranslations } from "next-intl";
import { Search, X } from "lucide-react";
import {
  Q_MAX_LENGTH,
  Q_MIN_LENGTH,
  type SuggestionDto,
} from "@/lib/dto/job-ads";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import {
  BARA_MATCHADE_PARAM,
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
  serializeJobbAxis,
  STATUS_ON_VALUE,
  type JobbUrlState,
} from "@/lib/job-ads/search-params";
import { captureRecentSearchAction } from "@/lib/actions/recent-searches";
import { composeSuggestionChip } from "@/lib/job-ads/chip-composition";
import { searchIdentity } from "@/lib/job-ads/search-identity";
import {
  buildTaxonomyLabelResolver,
  isLensMove,
  NO_PARENTS,
  pruneCoveredParked,
  withTaxonomyParents,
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
  beginsOneOf,
  buildLabelIndex,
  claimsCarriedBy,
  EMPTY_CLAIMS,
  enforceClaims,
  finishTyping,
  getTokenRange,
  hasUnfinishedTyping,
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
import { useJobbNavigation, type FieldTyping, type StoreAnswered } from "./jobb-navigation";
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
 * - **A choice in another control also searches what is unfinished in the field**
 *   (#2579), in the same navigation; the field then shows that search. With nothing
 *   unfinished the choice updates the text through the external-change sync: a surgical
 *   removal that keeps the order, otherwise a canonical re-serialisation.
 * - The field replaces the history entry; the other controls add one (ADR 0067 E2h, VAL 2).
 * - Before hydration and without JavaScript the same field is named `q` and holds
 *   `q`. Once hydrated it has no name, since submitting the mirrored text as q would
 *   filter twice; hidden inputs carry the real parameters.
 */

interface JobbHeroSearchProps {
  taxonomy: TaxonomyTree | null;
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
  taxonomy: readTaxonomy,
  parents: readParents = NO_PARENTS,
}: JobbHeroSearchProps) {
  // The last tree read stays in use while a read fails (page.tsx allows that): without the names, the next choice would
  // turn every kommun and yrkesgrupp in the text into a free word (#2579).
  const [lastTaxonomy, setLastTaxonomy] = useState(readTaxonomy);
  const taxonomy = readTaxonomy ?? lastTaxonomy;
  if (taxonomy !== lastTaxonomy) setLastTaxonomy(taxonomy);
  const parents = useMemo(() => withTaxonomyParents(readParents, taxonomy), [readParents, taxonomy]);
  const { state, isSaved, navigateExactly, fieldTypingRef, save } = useJobbNavigation();
  const { q, sortBy, pageSize } = state;
  const t = useTranslations("jobads.ui");
  const tEnum = useTranslations("jobads.enums");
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

  // The field's text starts as the canonical mirror of the URL the page loaded with,
  // so a recent search or a direct link shows its search.
  const [text, setText] = useState(() =>
    serializeSearchText(state, resolveLabel, labelIndex),
  );
  const [caret, setCaret] = useState<number | null>(null);
  // Both notices guard the same thing: navigating with a q the backend would reject
  // with 400, which would show the technical-error card while the user types.
  const [notice, setNotice] = useState<Notice>(null);
  const [announcement, setAnnouncement] = useState("");

  // The short inline answer after the user clicks save; the next edit clears it. `failed` is the line
  // that says a save did not go through (#2285). Whether the button shows at all is `isSaved`. `unstored` shows nothing:
  // the search the click submitted was not stored, and the backend has not said that it may be.
  const [saveReceipt, setSaveReceipt] = useState<
    "none" | "awaiting" | "retrying" | "shown" | "failed" | "unstored"
  >("none");
  const searchButtonRef = useRef<HTMLButtonElement>(null);
  // The search on screen, read when a save answers: an answer for a search the user has since left
  // changes nothing.
  const latestState = useRef<JobbUrlState>(state);
  useEffect(() => {
    latestState.current = state;
  }, [state]);
  // How many times the text was edited: "saved" is not said under a text changed since the click on save.
  const edits = useRef(0);

  // The text claims last applied: the base for the next delta. It starts from the
  // initial text, so the mirrored search is not committed again as new claims. It is
  // state, not a ref, because the render-time check below reads and writes it.
  const [prevClaims, setPrevClaims] = useState<ParsedClaims>(() =>
    parseSearchText(text, labelIndex, null),
  );

  // The search the text mirrors: this field's own last commit, or the last search it was synced to.
  // `state` moving to it is our own commit, so the text stays as typed; anything else came from
  // another control or the URL.
  const [mirrored, setMirrored] = useState<JobbUrlState>(state);
  const [prevState, setPrevState] = useState(state);
  const [prevParents, setPrevParents] = useState(parents);
  // #2199 PR 2b — offered only when the backend says this very search would be stored: a
  // personnummer or a religious occupation comes back `false`, and so does a search whose
  // results have not answered yet. No verdict, no action, and no copy explaining it.
  const isStorable = useIsSearchStorable(state);
  if (state !== prevState) {
    if (!sameUrlState(state, mirrored)) {
      // An external change (the chip panel, a filter, "clear all", a recent search, Back): sync the
      // text and reset the delta bookkeeping, caret, notice and announcement. Otherwise a stale
      // suggestion query could keep the list open, and an identical later announcement would not be
      // read out.
      const lensMove = isLensMove(prevState, state, { ...prevParents, ...parents });
      // Text still unfinished here is a search from elsewhere arriving, since a choice on the page finishes it
      // first; the arriving search is the whole search, so the text is replaced (#2579).
      // Distans is not text-representable: a lens click that moves only Distans keeps the text.
      const nextText = hasUnfinishedTyping(text, prevClaims, labelIndex)
        ? serializeSearchText(state, resolveLabel, labelIndex)
        : lensMove && sameUrlState({ ...prevState, remote: state.remote }, state)
          ? text
          : updateTextForStateChange(text, prevState, state, taxonomy, resolveLabel, labelIndex);
      setText(nextText);
      setPrevClaims(
        claimsCarriedBy(parseSearchText(nextText, labelIndex, null), state),
      );
      setNotice(null);
      setCaret(null);
      setAnnouncement("");
      setMirrored(state);
      setSaveReceipt("none");
    } else if (saveReceipt !== "none" && searchIdentity(state) !== searchIdentity(prevState)) {
      // The answer was for the search with the sort it had.
      setSaveReceipt("none");
      setAnnouncement("");
    }
    setPrevState(state);
    setPrevParents(parents);
  } else if (saveReceipt === "unstored" && isStorable && !isSaved) {
    setSaveReceipt("failed");
    setAnnouncement([...noticeAnnouncement(notice), t("heroSearch.saveFailed")].join(" "));
  }

  // #2579 — how another control's choice takes the unfinished text along. Without a dependency list, so that a click
  // right after a keystroke or a navigation reads this render's text and not an earlier one's.
  useImperativeHandle(fieldTypingRef, (): FieldTyping => ({
    finish(chosen, choice) {
      const finished = finishTyping(
        { text, applied: prevClaims },
        state,
        chosen,
        choice,
        taxonomy,
        resolveLabel,
        labelIndex,
      );
      if (finished === null) return { next: chosen, settle: () => {} };
      const next = withPrunedParked(finished.next);
      return {
        next,
        settle: () => {
          const nextNotice = noticeFor(finished.delta);
          setText(finished.text);
          setPrevClaims(finished.applied);
          setCaret(null);
          setNotice(nextNotice);
          setMirrored(next);
          setSaveReceipt("none");
          setAnnouncement(deltaAnnouncement(finished.delta, nextNotice));
        },
      };
    },
    beginsOneOf: (names, counted) => beginsOneOf(names, counted, text, prevClaims, labelIndex),
  }));

  // #2366 — the state kept as the next delta's base holds the set-aside chips as the URL
  // writer will write them. Without this, a word that empties a group would leave that
  // group's set-aside chips in the base, and a later word in the same group would bring
  // them back. A set-aside value an active wider value covers is dropped, as every writer does.
  function withPrunedParked(proposed: JobbUrlState): JobbUrlState {
    if (proposed.parked === undefined) return proposed;
    return {
      ...proposed,
      parked: pruneCoveredParked(proposed, normalizeParked(proposed, proposed.parked), parents),
    };
  }

  // `markCommit` marks a deliberate commit (Enter, the search button, a suggestion,
  // clearing), which stores the search; a live delta does not (#2285, ADR 0060). A search the
  // backend did not store offers "Spara sökningen" again. `answered` hears whether it was stored.
  function commit(proposed: JobbUrlState, announce: string, markCommit = false, answered?: StoreAnswered) {
    const next = withPrunedParked(proposed);
    setMirrored(next);
    if (saveReceipt !== "none") {
      setSaveReceipt("none");
      if (!announce) setAnnouncement("");
    }
    navigateExactly(next, "replace", markCommit ? captureRecentSearchAction : undefined, answered);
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

  function deltaAnnouncement(result: ClaimsDeltaResult, resultNotice: Notice): string {
    return [
      ...result.addedLabels.map(announceAdded),
      ...result.removedLabels.map((l) => t("heroSearch.announceRemoved", { label: l })),
      ...noticeAnnouncement(resultNotice),
    ].join(". ");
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
    const result = applyClaimsDelta(state, prevClaims, claims, taxonomy);
    setPrevClaims(result.appliedClaims);
    const nextNotice = noticeFor(result);
    setNotice(nextNotice);
    const announce = deltaAnnouncement(result, nextNotice);
    if (!sameUrlState(result.next, state)) {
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
    edits.current += 1;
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
    const delta = applyClaimsDelta(state, prevClaims, claims, taxonomy);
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
  function onSubmitText(answered?: StoreAnswered) {
    const { nextText: submitted } = dropDisplacedWords(text, null);
    const claims = parseSearchText(submitted, labelIndex, null);
    const result = applyClaimsDelta(state, prevClaims, claims, taxonomy);
    setPrevClaims(result.appliedClaims);
    const submitNotice = noticeFor(result);
    setNotice(submitNotice);
    commit(result.next, deltaAnnouncement(result, submitNotice), true, answered);
  }

  // The clear button removes the text and the filters the text claimed, but not filters
  // chosen in the popovers: a delta against empty claims removes exactly prevClaims.
  // It commits through commit(), so the returning props are recognised as our own and
  // the text is not re-serialised. It commits with intent.
  function onClear() {
    const delta = applyClaimsDelta(state, prevClaims, EMPTY_CLAIMS, taxonomy);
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

  const committedQ = q.trim();
  const committedParked = normalizeParked(state, state.parked);

  // The no-JS fallback's axis fields, serialised through the SAME writer the two
  // URL builders use so this producer cannot drift from them onto the repeated
  // form. Empty axes are dropped, so a native GET keeps writing a clean URL.
  const axisInputs: ReadonlyArray<readonly [string, string]> = (
    [
      ["occupationGroup", state.occupationGroup],
      ["occupationName", state.occupationName],
      ["region", state.region],
      ["municipality", state.municipality],
      ["employmentType", state.employmentType],
      ["worktimeExtent", state.worktimeExtent],
      ["matchGrades", state.matchGrades],
      ["employer", state.employer ?? []],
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
    state.occupationGroup.length > 0 ||
    state.occupationName.length > 0 ||
    state.region.length > 0 ||
    state.municipality.length > 0 ||
    state.remote ||
    state.employmentType.length > 0 ||
    state.worktimeExtent.length > 0 ||
    (state.employer ?? []).length > 0;

  // "Spara sökningen" shows when a savable search is not in Senaste sökningar already.
  // Clicking it stores the search on screen through the Server Action, with no navigation
  // (#2285), and hides the button.
  async function onSaveSearch() {
    // #2579 — the search the user reads in the field is the one to store, so text that changes the search is
    // submitted, which stores it, and the answer is told here too. This button unmounts then too, so focus moves
    // first. A word that a limit refuses changes nothing: the save below says how it went, and that the word is not
    // part of it.
    const typed = applyClaimsDelta(state, prevClaims, parseSearchText(text, labelIndex, null), taxonomy);
    const refused = noticeFor(typed);
    const editsAtClick = edits.current;
    if (!sameUrlState(typed.next, state)) {
      searchButtonRef.current?.focus();
      onSubmitText((searched, stored) => {
        if (searchIdentity(latestState.current) !== searchIdentity(searched)) return;
        if (stored && edits.current !== editsAtClick) return;
        setSaveReceipt(stored ? "shown" : "unstored");
        if (stored) setAnnouncement([...noticeAnnouncement(refused), t("heroSearch.saved")].join(" "));
      });
      return;
    }
    const unsaid = noticeText(refused) === noticeText(notice) ? [] : noticeAnnouncement(refused);
    setNotice(refused);
    // The confirmation is announced through the persistent live region below. A live
    // region mounted together with its content is not reliably announced by every
    // screen reader, so the visible confirmation is aria-hidden. #2199 PR 2b: both wait
    // for the answer, and focus moves to the search button, the control before this one,
    // since this one unmounts. A save that did not go through says so and offers the
    // button again.
    const saving = state;
    setSaveReceipt(saveReceipt === "failed" ? "retrying" : "awaiting");
    setAnnouncement("");
    searchButtonRef.current?.focus();
    const stored = await save(saving, captureRecentSearchAction);
    if (searchIdentity(latestState.current) !== searchIdentity(saving)) return;
    if (stored && edits.current !== editsAtClick) return;
    if (stored) {
      setSaveReceipt("shown");
      setAnnouncement([...unsaid, t("heroSearch.saved")].join(" "));
    } else {
      setSaveReceipt("failed");
      setAnnouncement([...unsaid, t("heroSearch.saveFailed")].join(" "));
    }
  }
  const showSaveAction =
    hydrated && hasSavableSearch && !isSaved && isStorable;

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
      {(hasSavableSearch || (saveReceipt !== "none" && saveReceipt !== "unstored")) && (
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
      {state.remote && (
        <input type="hidden" name={DISTANS_PARAM} value={DISTANS_ON_VALUE} />
      )}
      {/* #2395 — a set-aside Distans, a flag like Distans itself. */}
      {committedParked.remote && (
        <input type="hidden" name={PARKED_DISTANS_PARAM} value={DISTANS_ON_VALUE} />
      )}
      {/* #2261 — the junior flag, for the same reason: a native GET would drop `?junior=on`. */}
      {state.junior && (
        <input type="hidden" name={JUNIOR_PARAM} value={JUNIOR_ON_VALUE} />
      )}
      {/* The view toggles, flags as well: a native GET would switch them back. */}
      {state.matchningOff && (
        <input type="hidden" name={MATCHNING_PARAM} value={MATCHNING_OFF_VALUE} />
      )}
      {state.includeRelated && (
        <input type="hidden" name={RELATERADE_PARAM} value={RELATERADE_ON_VALUE} />
      )}
      {state.hideApplied && (
        <input type="hidden" name={DOLJ_ANSOKTA_PARAM} value={STATUS_ON_VALUE} />
      )}
      {state.onlyMatched && (
        <input type="hidden" name={BARA_MATCHADE_PARAM} value={STATUS_ON_VALUE} />
      )}
      {sortBy !== DEFAULT_SORT_BY && (
        <input type="hidden" name="sortBy" value={sortBy} />
      )}
      {pageSize && <input type="hidden" name="pageSize" value={pageSize} />}
    </form>
  );
}
