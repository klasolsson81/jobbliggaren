import { describe, it, expect, vi, beforeEach, type Mock } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ActionResult } from "@/lib/actions/_action-result";

// Server Actions never run in jsdom: mock every one the section imports.
const { mailMock, consentMock, topMock, summaryMock, goodMock, followConsentMock, criterionConsentMock, cadenceMock } = vi.hoisted(() => ({
  mailMock: vi.fn(),
  consentMock: vi.fn(),
  topMock: vi.fn(),
  summaryMock: vi.fn(),
  goodMock: vi.fn(),
  followConsentMock: vi.fn(),
  criterionConsentMock: vi.fn(),
  cadenceMock: vi.fn(),
}));
// The match consent's action stays mocked so a call to it fails the "no other write" assertions: the e-mail page
// never writes row 7.
vi.mock("@/lib/actions/me", () => ({
  updateNotificationMailConsentAction: mailMock,
  updateNotificationConsentAction: consentMock,
  updateTopMatchMailAction: topMock,
  updateMatchSummaryMailAction: summaryMock,
  updateGoodMatchReportMailAction: goodMock,
  updateFollowedCompanyNotificationConsentAction: followConsentMock,
  updateCriterionAdMailConsentAction: criterionConsentMock,
  updateDigestCadenceAction: cadenceMock,
}));

import { NotificationsSection } from "./notifications-section";
import type { DigestCadence } from "@/lib/dto/me";

const MAIL = "Få e-postnotiser";
const MATCH = "Bevaka nya annonser åt mig";
const TOP = "Toppmatchningar via e-post";
const SUMMARY = "Matchningar i rapporten";
const GOOD = "Bra matchningar i rapporten";
const FOLLOW = "Nya annonser via e-post";
const CRITERION = "Branschbevakningar via e-post";
const CADENCE = "Hur ofta";
const MATCHES = "Matchningar";
const FOLLOWS = "Företag du följer";
const CRITERIA = "Branschbevakningar";
const SAVED = /^Sparat \d{2}:\d{2}$/;

// The e-mail consent's bound text, as security-auditor signed it (#2413, #1665).
const MAIL_CONSENT =
  "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och starka och bra matchningar i en rapport, som också visar hur många bra matchningar och toppmatchningar du har fått, när bevakningen av nya annonser är på. Det gäller också nya annonser från företag du följer och från dina branschbevakningar om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst.";
// Row 8's bound text (ADR 0144 Decision 4).
const FOLLOW_CONSENT =
  "Nya annonser från företag du följer visas alltid i appen. Slår du på det samtycker du till att vi också mejlar dem till dig. Du kan dra tillbaka samtycket när som helst genom att stänga av det här.";
// The version the catalogue gives that text (#1665): sent with every write of the consent.
const TEXT_VERSION = "2";
// Row 23's bound text (#1665).
const GOOD_CONSENT =
  "Nya bra matchningar i rapporten, med annonsens titel och arbetsgivarens namn. Slår du på det samtycker du till att vi mejlar dem till dig, och du får bara matchningar som vi sparar därefter. Du kan stänga av det när som helst.";
// Row 22's bound text (#1665).
const CRITERION_CONSENT =
  "Nya annonser från dina branschbevakningar visas i appen. Slår du på det samtycker du till att vi också mejlar dem till dig i rapporten, med annonsens titel och arbetsgivarens namn. Du får bara annonser som vi hittar efter att du har slagit på det. Du kan dra tillbaka samtycket när som helst genom att stänga av det här.";
// While e-mail is off, a consent that is on is one line and a button (#1665), as security-auditor signed them.
const FOLLOW_LINE =
  "Du har sagt ja till mejl om nya annonser från företag du följer. De skickas inte medan e-postnotiser är av.";
const CRITERION_LINE =
  "Du har sagt ja till mejl om nya annonser från dina branschbevakningar. De skickas inte medan e-postnotiser är av.";
const WITHDRAW_FOLLOW = "Stäng av mejl om företag du följer";
const WITHDRAW_CRITERION = "Stäng av mejl om branschbevakningar";
const TOP_TEXT = "Direkt när en ny annons kommer in.";
const SUMMARY_TEXT = "Nya starka matchningar samlade i rapporten.";
const WHERE = "Du stänger av bevakningen av nya annonser under Matchning.";
// The cadence hint follows the matching consent (design Minor 10).
const HINT_WITH_SUMMARY =
  "Gäller rapporten, inte toppmatchningar. Finns det något nytt kommer den varje natt eller natten till måndag.";
const HINT_FOLLOW_ONLY = "Gäller rapporten. Finns det något nytt kommer den varje natt eller natten till måndag.";

interface Saved {
  /** The e-mail consent. */
  mail?: boolean;
  /** The match consent, read only on this page. */
  match?: boolean;
  top?: boolean;
  summary?: boolean;
  /** Row 23. */
  good?: boolean;
  /** Row 8. */
  follow?: boolean;
  /** Row 22. */
  criterion?: boolean;
  cadence?: DigestCadence;
}

/** Defaults to a new account: the e-mail consent, matching and rows 8, 22 and 23 off; both mail types on; weekly. */
function renderSection(saved: Saved = {}) {
  const view = render(card(saved));
  /** The page as the server renders it again after a write (`revalidatePath`). */
  return { ...view, reread: (stored: Saved) => view.rerender(card(stored)) };
}

function card({
  mail = false,
  match = false,
  top = true,
  summary = true,
  good = false,
  follow = false,
  criterion = false,
  cadence = "Weekly",
}: Saved) {
  return (
    <NotificationsSection
      initialMailConsentEnabled={mail}
      matchConsent={match}
      initialTopMatchEnabled={top}
      initialSummaryEnabled={summary}
      initialGoodInReportEnabled={good}
      initialFollowEnabled={follow}
      initialCriterionEnabled={criterion}
      initialCadence={cadence}
    />
  );
}

/** What a switch sends: its value, and for the e-mail consent the version of the text it was given under. */
function sent(name: string, enabled: boolean) {
  return name === MAIL ? { enabled, textVersion: TEXT_VERSION } : { enabled };
}

function toggle(name: string) {
  return screen.getByRole("switch", { name });
}

/** Also finds a switch hidden from the accessibility tree, so "not in the document" means unmounted. */
function maybeToggle(name: string) {
  return screen.queryByRole("switch", { name, hidden: true });
}

/** The whole line, whose "e-postnotiser" stands in an element of its own. */
const isLine = (text: string) => (_: string, el: Element | null) => el?.tagName === "P" && el.textContent === text;
const queryLine = (text: string) => screen.queryByText(isLine(text));
const getLine = (text: string) => screen.getByText(isLine(text));

function maybeWithdraw(name: string) {
  return screen.queryByRole("button", { name, hidden: true });
}

function region(name: string) {
  return screen.getByRole("region", { name });
}

function maybeRegion(name: string) {
  return screen.queryByRole("region", { name, hidden: true });
}

function selector() {
  return screen.getByRole("radiogroup", { name: CADENCE });
}

function maybeSelector() {
  return screen.queryByRole("radiogroup", { name: CADENCE, hidden: true });
}

/** The Matchningar group's line, which names Matchning as a link inside its sentence. */
function maybeWhereLine() {
  return screen.queryByText((_content, element) => element?.tagName === "P" && element.textContent === WHERE);
}

/** The unit a control lives in: where its receipt or refusal must land (#1391). */
function unitOf(node: Element): HTMLElement {
  const unit = node.closest<HTMLElement>(".jp-settings-control");
  if (unit === null) throw new Error("The control has no unit.");
  return unit;
}

/** Whether `a` comes before `b` in document order. */
function precedes(a: Node, b: Node): boolean {
  return (a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0;
}

/** A promise the test settles by hand, so the pending state can be read. */
function held() {
  let settle!: (result: ActionResult) => void;
  const promise = new Promise<ActionResult>((resolve) => {
    settle = resolve;
  });
  return { promise, settle };
}

/** Design Blocker 4: nothing in the card is hidden while mounted, and no heading stands without its content. */
function expectHiddenMeansUnmounted(container: HTMLElement) {
  const card = container.querySelector("section.jp-card");
  if (card === null) throw new Error("The card did not render.");
  for (const node of card.querySelectorAll("[hidden], [aria-hidden='true'], [style]")) {
    expect(node).toHaveClass("jp-togglerow__thumb");
  }
  for (const heading of card.querySelectorAll("h3")) {
    expect(heading.closest("section")?.querySelector('[role="switch"]')).not.toBeNull();
  }
}

const ALL_MOCKS = [mailMock, consentMock, topMock, summaryMock, goodMock, followConsentMock, criterionConsentMock, cadenceMock];

beforeEach(() => {
  for (const mock of ALL_MOCKS) {
    mock.mockReset();
    mock.mockResolvedValue({ success: true });
  }
});

// Design Blocker 2: the e-mail consent always renders first, named "Få e-postnotiser" and described by its bound text.
describe("NotificationsSection — the e-mail consent", () => {
  it.each([true, false])("opens the card, described by its bound text alone (consent %s)", (mail) => {
    const { container } = renderSection({ mail });

    expect(screen.getByRole("heading", { level: 2, name: "E-postnotiser" })).toBeInTheDocument();
    expect(container.querySelector("button, input, select, textarea, a[href]")).toBe(toggle(MAIL));
    expect(toggle(MAIL)).toHaveAttribute("aria-checked", String(mail));
    expect(toggle(MAIL)).toHaveAccessibleDescription(MAIL_CONSENT);
    expect(screen.getByText(MAIL_CONSENT)).toBeVisible();
  });

  it.each([true, false])("keeps its description through a change and back (consent %s at load)", async (mail) => {
    const user = userEvent.setup();
    renderSection({ mail, match: true, follow: true });

    await user.click(toggle(MAIL));
    await waitFor(() => expect(mailMock).toHaveBeenCalledWith(sent(MAIL, !mail)));
    expect(toggle(MAIL)).toHaveAccessibleDescription(MAIL_CONSENT);

    await user.click(toggle(MAIL));
    await waitFor(() => expect(mailMock).toHaveBeenLastCalledWith(sent(MAIL, mail)));
    expect(toggle(MAIL)).toHaveAccessibleDescription(MAIL_CONSENT);
  });

  // #2402: the page is about e-mail alone. Row 7 lives on Matchning, the bell's switches in the bell.
  it.each([true, false])("holds no match consent and no bell switch (consent %s)", (mail) => {
    renderSection({ mail, match: true, follow: true, criterion: true });
    expect(maybeToggle(MATCH)).not.toBeInTheDocument();
    expect(screen.queryByRole("switch", { name: /notis i appen/, hidden: true })).not.toBeInTheDocument();
  });

  // Design Major 5: one control per meaning. Nothing beside the consent pauses or stops all mail.
  it("is the only control for e-mail as a whole: the card holds no other switch, button or link", () => {
    renderSection({ mail: true, match: true, follow: true });

    expect(screen.getAllByRole("switch")).toEqual([
      toggle(MAIL), toggle(TOP), toggle(SUMMARY), toggle(GOOD), toggle(FOLLOW), toggle(CRITERION),
    ]);
    expect(screen.queryAllByRole("button", { hidden: true })).toEqual([]);
    expect(screen.getAllByRole("link").map((link) => link.textContent)).toEqual(["Matchning"]);
  });
});

// Every combination of the seven saved values (design Major 7, Blocker 4). [1] always renders; [2] while E ∧ M; [3],
// rows 8 and 22, while E, and as a line with its button while a row is on and E is off; [4] while E ∧ ((M ∧ summary) ∨ row 8 ∨ row 22). Hidden means unmounted.
const COMBINATIONS = Array.from({ length: 128 }, (_, n) => ({
  mail: (n & 1) !== 0,
  match: (n & 2) !== 0,
  top: (n & 4) !== 0,
  summary: (n & 8) !== 0,
  follow: (n & 16) !== 0,
  criterion: (n & 32) !== 0,
  good: (n & 64) !== 0,
}));

describe("NotificationsSection — what renders at load", () => {
  it.each(COMBINATIONS)(
    "mail $mail, match $match, top $top, summary $summary, good $good, follow $follow, criterion $criterion",
    (saved) => {
      const { container } = renderSection(saved);

      expect(toggle(MAIL)).toHaveAttribute("aria-checked", String(saved.mail));
      expect(toggle(MAIL)).toBeEnabled();
      expect(toggle(MAIL)).not.toHaveAttribute("aria-disabled");
      expect(maybeToggle(MATCH)).not.toBeInTheDocument();

      const matchMails = saved.mail && saved.match;
      expect(maybeRegion(MATCHES) !== null).toBe(matchMails);
      expect(maybeToggle(TOP) !== null).toBe(matchMails);
      expect(maybeToggle(SUMMARY) !== null).toBe(matchMails);
      expect(maybeToggle(GOOD) !== null).toBe(matchMails);
      expect(maybeWhereLine() !== null).toBe(matchMails);
      expect(screen.queryByRole("link", { name: "Matchning", hidden: true }) !== null).toBe(matchMails);
      if (matchMails) {
        expect(toggle(TOP)).toHaveAttribute("aria-checked", String(saved.top));
        expect(toggle(SUMMARY)).toHaveAttribute("aria-checked", String(saved.summary));
        // Shown and free whatever the summary is (#1665).
        expect(toggle(GOOD)).toHaveAttribute("aria-checked", String(saved.good));
        expect(toggle(GOOD)).toBeEnabled();
        expect(toggle(GOOD)).not.toHaveAttribute("aria-disabled");
        expect(toggle(GOOD)).toHaveAccessibleDescription(GOOD_CONSENT);
      }

      for (const [name, group, value, line, withdraw] of [
        [FOLLOW, FOLLOWS, saved.follow, FOLLOW_LINE, WITHDRAW_FOLLOW],
        [CRITERION, CRITERIA, saved.criterion, CRITERION_LINE, WITHDRAW_CRITERION],
      ] as const) {
        expect(queryLine(line) !== null).toBe(!saved.mail && value);
        expect(maybeWithdraw(withdraw) !== null).toBe(!saved.mail && value);
        expect(maybeRegion(group) !== null).toBe(saved.mail);
        expect(maybeToggle(name) !== null).toBe(saved.mail);
        if (!saved.mail) continue;
        expect(region(group)).toContainElement(toggle(name));
        expect(toggle(name)).toHaveAttribute("aria-checked", String(value));
        expect(toggle(name)).toBeEnabled();
        expect(toggle(name)).toHaveAccessibleDescription(name === FOLLOW ? FOLLOW_CONSENT : CRITERION_CONSENT);
      }

      expect(maybeSelector() !== null).toBe(
        saved.mail && ((saved.match && saved.summary) || saved.follow || saved.criterion),
      );
      expectHiddenMeansUnmounted(container);
    },
  );
});

describe("NotificationsSection — the states of the form", () => {
  // Klas, 2026-12-24 (ADR 0203's amendment): no switch stands beside an e-mail consent that is off.
  it.each([false, true])("1 to 3: e-mail off shows no other switch, heading or link (every other choice %s)", (on) => {
    const { container } = renderSection({ mail: false, match: on, follow: on, criterion: on });

    expect(screen.getAllByRole("switch", { hidden: true })).toEqual([toggle(MAIL)]);
    expect(screen.queryAllByRole("button", { hidden: true })).toHaveLength(on ? 2 : 0);
    expect(container.querySelectorAll("h3")).toHaveLength(0);
    expect(maybeSelector()).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { hidden: true })).not.toBeInTheDocument();
  });

  // Design Major 6: with matching off, the only words about matching are the consent's own.
  it.each([false, true])("4: e-mail on with matching off says nothing else about matching (row 8 %s)", (follow) => {
    renderSection({ mail: true, match: false, follow });

    expect(maybeRegion(MATCHES)).not.toBeInTheDocument();
    expect(screen.queryAllByText(/matchning/i)).toEqual([screen.getByText(MAIL_CONSENT)]);
    expect(screen.queryByRole("link", { hidden: true })).not.toBeInTheDocument();
    expect(region(FOLLOWS)).toContainElement(toggle(FOLLOW));
    expect(maybeSelector() !== null).toBe(follow);
    if (follow) expect(selector()).toHaveAccessibleDescription(HINT_FOLLOW_ONLY);
  });

  it("5: e-mail and matching on show all five parts, in the form's order", () => {
    renderSection({ mail: true, match: true });

    const order = [toggle(MAIL), region(MATCHES), region(FOLLOWS), region(CRITERIA), selector()];
    for (let i = 1; i < order.length; i++) expect(precedes(order[i - 1]!, order[i]!)).toBe(true);
    expect(toggle(TOP)).toHaveAttribute("aria-checked", "true");
    expect(toggle(SUMMARY)).toHaveAttribute("aria-checked", "true");
    expect(toggle(FOLLOW)).toHaveAttribute("aria-checked", "false");
    expect(toggle(CRITERION)).toHaveAttribute("aria-checked", "false");
    expect(screen.getByRole("radio", { name: "Veckovis" })).toHaveAttribute("aria-checked", "true");
    expect(selector()).toHaveAccessibleDescription(HINT_WITH_SUMMARY);
  });

  it("5: the Matchningar group holds Toppmatch, the summary, the good matches, then the line naming where matching is turned off", () => {
    renderSection({ mail: true, match: true });

    const group = region(MATCHES);
    const line = maybeWhereLine();
    expect(line).not.toBeNull();
    expect(group).toContainElement(line);
    expect(precedes(toggle(TOP), toggle(SUMMARY))).toBe(true);
    expect(precedes(toggle(SUMMARY), toggle(GOOD))).toBe(true);
    expect(precedes(toggle(GOOD), line!)).toBe(true);
    expect(within(group).getByRole("link", { name: "Matchning" })).toHaveAttribute("href", "/mina-sidor");
    expect(toggle(TOP)).toHaveAccessibleDescription(TOP_TEXT);
    expect(toggle(SUMMARY)).toHaveAccessibleDescription(SUMMARY_TEXT);
  });

  it("6: turning e-mail on mounts the rest after it, keeps focus on it and puts the receipt under it", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));

    expect(mailMock).toHaveBeenCalledWith(sent(MAIL, true));
    const order = [toggle(MAIL), region(MATCHES), region(FOLLOWS), selector()];
    for (let i = 1; i < order.length; i++) expect(precedes(order[i - 1]!, order[i]!)).toBe(true);
    expect(document.activeElement).toBe(toggle(MAIL));

    await act(async () => save.settle({ success: true }));
    expect(document.activeElement).toBe(toggle(MAIL));
    expect(within(unitOf(toggle(MAIL))).getByText(SAVED)).toBeInTheDocument();
  });

  it("6: a refused grant puts e-mail back off, unmounts what it showed and says so under it", async () => {
    mailMock.mockResolvedValue({ success: false, error: "nej" });
    const user = userEvent.setup();
    renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));

    await waitFor(() => expect(toggle(MAIL)).toHaveAttribute("aria-checked", "false"));
    expect(maybeRegion(MATCHES)).not.toBeInTheDocument();
    expect(maybeRegion(FOLLOWS)).not.toBeInTheDocument();
    expect(maybeRegion(CRITERIA)).not.toBeInTheDocument();
    expect(maybeSelector()).not.toBeInTheDocument();
    expect(within(unitOf(toggle(MAIL))).getByRole("alert")).toHaveTextContent("nej");
    expect(toggle(MAIL)).toHaveAccessibleDescription(`${MAIL_CONSENT} nej`);
  });

  it("7: turning e-mail off by keyboard unmounts the rest, keeps focus on it and puts the receipt under it", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, follow: true, criterion: true });

    await user.tab();
    expect(toggle(MAIL)).toHaveFocus();
    await user.keyboard(" ");

    await waitFor(() => expect(mailMock).toHaveBeenCalledWith(sent(MAIL, false)));
    expect(screen.getAllByRole("switch", { hidden: true })).toEqual([toggle(MAIL)]);
    expect(maybeSelector()).not.toBeInTheDocument();
    expect(toggle(MAIL)).toHaveFocus();
    expect(await within(unitOf(toggle(MAIL))).findByText(SAVED)).toBeInTheDocument();
  });

  it("7: e-mail off and on again brings back every saved value, with no other write", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, top: true, summary: false, follow: true, criterion: true, cadence: "Daily" });

    await user.click(toggle(MAIL));
    await waitFor(() => expect(mailMock).toHaveBeenCalledWith(sent(MAIL, false)));
    expect(maybeToggle(TOP)).not.toBeInTheDocument();
    expect(maybeToggle(SUMMARY)).not.toBeInTheDocument();
    expect(maybeToggle(FOLLOW)).not.toBeInTheDocument();
    expect(maybeToggle(CRITERION)).not.toBeInTheDocument();
    expect(maybeSelector()).not.toBeInTheDocument();

    await user.click(toggle(MAIL));
    await waitFor(() => expect(mailMock).toHaveBeenLastCalledWith(sent(MAIL, true)));
    expect(toggle(TOP)).toHaveAttribute("aria-checked", "true");
    expect(toggle(SUMMARY)).toHaveAttribute("aria-checked", "false");
    expect(toggle(FOLLOW)).toHaveAttribute("aria-checked", "true");
    expect(toggle(CRITERION)).toHaveAttribute("aria-checked", "true");
    expect(screen.getByRole("radio", { name: "Dagligen" })).toHaveAttribute("aria-checked", "true");
    expect(within(unitOf(toggle(TOP))).queryByText(SAVED)).not.toBeInTheDocument();
    for (const mock of ALL_MOCKS.filter((candidate) => candidate !== mailMock)) {
      expect(mock).not.toHaveBeenCalled();
    }
  });
});

// #1665: a first yes to e-mail under the text that names the good matches turns them on in the backend. The page is
// rendered again when that write is saved, and the switch follows what is stored, without a reload.
describe("NotificationsSection — the good matches follow what is stored", () => {
  it("shows them on once the first yes to e-mail is saved, with no write of their own", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    const { reread } = renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));
    expect(toggle(GOOD)).toHaveAttribute("aria-checked", "false");
    await act(async () => {
      save.settle({ success: true });
      reread({ mail: true, match: true, good: true });
    });

    expect(toggle(GOOD)).toHaveAttribute("aria-checked", "true");
    expect(toggle(MAIL)).toHaveAttribute("aria-checked", "true");
    expect(toggle(MAIL)).toHaveFocus();
    expect(goodMock).not.toHaveBeenCalled();
  });

  it("keeps them off when the backend does, for a user who has turned them off", async () => {
    const user = userEvent.setup();
    const { reread } = renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));
    reread({ mail: true, match: true, good: false });

    expect(toggle(GOOD)).toHaveAttribute("aria-checked", "false");
  });

  it("goes back to what is stored when their own write is refused after the yes to e-mail turned them on", async () => {
    const save = held();
    goodMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    const { reread } = renderSection({ mail: true, match: true, good: false });

    await user.click(toggle(GOOD));
    reread({ mail: true, match: true, good: true });
    await act(async () => save.settle({ success: false, error: "nej" }));

    expect(toggle(GOOD)).toHaveAttribute("aria-checked", "true");
    expect(screen.getByRole("alert")).toHaveTextContent("nej");
  });

  it("keeps a change that is being saved when the page is rendered again for another write", async () => {
    const save = held();
    goodMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    const { reread } = renderSection({ mail: true, match: true, top: true, good: false });

    await user.click(toggle(GOOD));
    await user.click(toggle(TOP));
    reread({ mail: true, match: true, top: false, good: false });

    expect(toggle(GOOD)).toHaveAttribute("aria-checked", "true");
    await act(async () => save.settle({ success: true }));
    expect(toggle(GOOD)).toHaveAttribute("aria-checked", "true");
  });
});

// security-auditor, 2026-12-24 (GDPR Art. 7(3)): a consent is withdrawn in one act, without turning anything else on.
const LINES: ReadonlyArray<[string, Mock, Saved, string, string, string]> = [
  ["row 8", followConsentMock, { follow: true }, FOLLOW_LINE, WITHDRAW_FOLLOW, FOLLOW],
  ["row 22", criterionConsentMock, { criterion: true }, CRITERION_LINE, WITHDRAW_CRITERION, CRITERION],
];

describe("NotificationsSection — a consent that is on while e-mail is off", () => {
  it.each(LINES)("%s is withdrawn from its line, by keyboard, with its own write alone", async (_row, mock, saved, line, button) => {
    const user = userEvent.setup();
    renderSection({ mail: false, ...saved });

    expect(getLine(line)).toBeVisible();
    expect(within(getLine(line)).getByText("e-postnotiser")).toHaveClass("whitespace-nowrap");
    expect(maybeWithdraw(button)).toHaveTextContent(/^Stäng av$/);
    expect(maybeWithdraw(button)).toHaveAccessibleDescription(line);
    await user.tab();
    await user.tab();
    expect(maybeWithdraw(button)).toHaveFocus();
    await user.keyboard("{Enter}");

    await waitFor(() => expect(queryLine(line)).not.toBeInTheDocument());
    expect(mock.mock.calls).toStrictEqual([[{ enabled: false }]]);
    for (const other of ALL_MOCKS.filter((candidate) => candidate !== mock)) expect(other).not.toHaveBeenCalled();
    expect(toggle(MAIL)).toHaveAttribute("aria-checked", "false");
    expect(toggle(MAIL)).toHaveFocus();
  });

  it.each(LINES)("withdrawing %s leaves the other line", async (_row, mock, _saved, line, button) => {
    const user = userEvent.setup();
    renderSection({ mail: false, follow: true, criterion: true });

    await user.click(maybeWithdraw(button)!);

    await waitFor(() => expect(queryLine(line)).not.toBeInTheDocument());
    expect(getLine(line === FOLLOW_LINE ? CRITERION_LINE : FOLLOW_LINE)).toBeVisible();
    expect(mock).toHaveBeenCalledTimes(1);
  });

  it.each(LINES)("%s keeps its line, busy and focused, until the withdrawal is saved", async (_row, mock, saved, line, button) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: false, ...saved });

    await user.click(maybeWithdraw(button)!);
    await user.click(maybeWithdraw(button)!);

    expect(mock).toHaveBeenCalledTimes(1);
    expect(getLine(line)).toBeVisible();
    expect(maybeWithdraw(button)).toHaveAttribute("aria-disabled", "true");
    expect(maybeWithdraw(button)).toHaveFocus();
    await act(async () => save.settle({ success: true }));
    expect(queryLine(line)).not.toBeInTheDocument();
  });

  it.each(LINES)("%s says so under its line when the withdrawal is refused, and can be tried again", async (_row, mock, saved, line, button) => {
    mock.mockResolvedValueOnce({ success: false, error: "nej" });
    const user = userEvent.setup();
    renderSection({ mail: false, ...saved });

    await user.click(maybeWithdraw(button)!);

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("nej");
    expect(unitOf(alert)).toBe(unitOf(getLine(line)));
    expect(maybeWithdraw(button)).toHaveAccessibleDescription(`${line} nej`);
    expect(maybeWithdraw(button)).toHaveFocus();

    await user.click(maybeWithdraw(button)!);
    await waitFor(() => expect(queryLine(line)).not.toBeInTheDocument());
    expect(mock).toHaveBeenCalledTimes(2);
  });

  it.each(LINES)("%s: a withdrawal refused after e-mail went off is told on the line", async (_row, mock, saved, line, button, name) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, ...saved });

    await user.click(toggle(name));
    await user.click(toggle(MAIL));
    await act(async () => save.settle({ success: false, error: "nej" }));

    expect(getLine(line)).toBeVisible();
    expect(within(unitOf(getLine(line))).getByRole("alert")).toHaveTextContent("nej");
    expect(maybeWithdraw(button)).not.toHaveAttribute("aria-disabled");
  });

  it.each(LINES)("%s stays withdrawn when e-mail is turned on again", async (_row, _mock, saved, line, button, name) => {
    const user = userEvent.setup();
    renderSection({ mail: false, ...saved });

    await user.click(maybeWithdraw(button)!);
    await waitFor(() => expect(queryLine(line)).not.toBeInTheDocument());
    await user.click(toggle(MAIL));

    expect(toggle(name)).toHaveAttribute("aria-checked", "false");
    expect(within(unitOf(toggle(name))).queryByText(SAVED)).not.toBeInTheDocument();
  });
});

const SWITCHES: ReadonlyArray<[string, Mock, Saved]> = [
  [MAIL, mailMock, {}],
  [TOP, topMock, { mail: true, match: true }],
  [SUMMARY, summaryMock, { mail: true, match: true }],
  [GOOD, goodMock, { mail: true, match: true, summary: false }],
  [FOLLOW, followConsentMock, { mail: true }],
  [CRITERION, criterionConsentMock, { mail: true }],
];

describe("NotificationsSection — each switch writes its own value", () => {
  it.each(SWITCHES)("%s sends exactly its own value through its own action, both ways", async (name, mock, saved) => {
    const user = userEvent.setup();
    renderSection(saved);
    const initial = toggle(name).getAttribute("aria-checked") === "true";

    await user.click(toggle(name));
    await waitFor(() => expect(mock).toHaveBeenCalledTimes(1));
    expect(mock.mock.calls[0]).toStrictEqual([sent(name, !initial)]);

    await user.click(toggle(name));
    await waitFor(() => expect(mock).toHaveBeenCalledTimes(2));
    expect(mock.mock.calls[1]).toStrictEqual([sent(name, initial)]);

    for (const other of ALL_MOCKS.filter((candidate) => candidate !== mock)) {
      expect(other).not.toHaveBeenCalled();
    }
  });

  it.each(SWITCHES)("%s flips at once and puts its receipt in its own unit", async (name, mock, saved) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection(saved);
    const initial = toggle(name).getAttribute("aria-checked");

    await user.click(toggle(name));
    expect(toggle(name)).not.toHaveAttribute("aria-checked", initial ?? "");
    await act(async () => save.settle({ success: true }));

    const receipt = await screen.findByText(SAVED);
    expect(unitOf(receipt)).toBe(unitOf(toggle(name)));
  });

  // Art. 7(3) for the consents: a change the server did not take must not look taken.
  it.each(SWITCHES)("%s reverts a refused change, with the alert alone in its unit", async (name, mock, saved) => {
    mock.mockResolvedValue({ success: false, error: "nej" });
    const user = userEvent.setup();
    renderSection(saved);
    const initial = toggle(name).getAttribute("aria-checked");

    await user.click(toggle(name));

    await waitFor(() => expect(toggle(name)).toHaveAttribute("aria-checked", initial ?? ""));
    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent("nej");
    expect(unitOf(alert)).toBe(unitOf(toggle(name)));
    expect(screen.queryByText(SAVED)).not.toBeInTheDocument();
  });

  it("adds a refusal to row 8's description while it is shown", async () => {
    followConsentMock.mockResolvedValue({ success: false, error: "nej" });
    const user = userEvent.setup();
    renderSection({ mail: true });

    await user.click(toggle(FOLLOW));

    await waitFor(() => expect(toggle(FOLLOW)).toHaveAccessibleDescription(`${FOLLOW_CONSENT} nej`));
  });

  it("a refused withdrawal of e-mail brings the mail switches back with their values", async () => {
    mailMock.mockResolvedValue({ success: false, error: "nej" });
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, top: false, summary: true });

    await user.click(toggle(MAIL));

    await waitFor(() => expect(toggle(MAIL)).toHaveAttribute("aria-checked", "true"));
    expect(toggle(TOP)).toHaveAttribute("aria-checked", "false");
    expect(toggle(SUMMARY)).toHaveAttribute("aria-checked", "true");
    expect(within(unitOf(toggle(MAIL))).getByRole("alert")).toHaveTextContent("nej");
  });
});

describe("NotificationsSection — the shared cadence", () => {
  it.each([
    ["through the summary alone", { mail: true, match: true, summary: true, follow: false }],
    ["through the follow mail alone", { mail: true, match: false, follow: true }],
    ["through the Branschbevakning mail alone", { mail: true, match: false, criterion: true }],
  ])("sends exactly {cadence} through its own action %s", async (_route, saved) => {
    const user = userEvent.setup();
    renderSection(saved);

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));

    await waitFor(() => expect(cadenceMock).toHaveBeenCalledTimes(1));
    expect(cadenceMock.mock.calls[0]).toStrictEqual([{ cadence: "Daily" }]);
    for (const other of ALL_MOCKS.filter((candidate) => candidate !== cadenceMock)) {
      expect(other).not.toHaveBeenCalled();
    }
  });

  // Design Minor 10: the hint names the summary only while the page can show it.
  it.each([
    ["on", { mail: true, match: true, summary: true, follow: false }, HINT_WITH_SUMMARY],
    ["on, paced by row 8 alone", { mail: true, match: true, summary: false, follow: true }, HINT_WITH_SUMMARY],
    ["off", { mail: true, match: false, follow: true }, HINT_FOLLOW_ONLY],
  ])("with matching %s, the hint reads its variant and describes the selector", (_matching, saved, hint) => {
    renderSection(saved);

    expect(selector()).toHaveAccessibleDescription(hint);
    expect(screen.getByText(hint)).toBeVisible();
  });

  it("puts the receipt under the selector", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, follow: true });

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));

    const receipt = await screen.findByText(SAVED);
    expect(unitOf(receipt)).toBe(unitOf(selector()));
  });

  it("reverts a refused cadence and adds the refusal to the hint in its description", async () => {
    cadenceMock.mockResolvedValue({ success: false, error: "nej" });
    const user = userEvent.setup();
    renderSection({ mail: true, follow: true, cadence: "Weekly" });

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));

    await waitFor(() =>
      expect(screen.getByRole("radio", { name: "Veckovis" })).toHaveAttribute("aria-checked", "true"),
    );
    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent("nej");
    expect(unitOf(alert)).toBe(unitOf(selector()));
    expect(selector()).toHaveAccessibleDescription(`${HINT_FOLLOW_ONLY} nej`);
  });

  it("keeps its value while hidden", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, follow: true, cadence: "Daily" });

    await user.click(toggle(FOLLOW));
    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    await user.click(toggle(FOLLOW));

    await waitFor(() =>
      expect(screen.getByRole("radio", { name: "Dagligen" })).toHaveAttribute("aria-checked", "true"),
    );
    expect(cadenceMock).not.toHaveBeenCalled();
  });
});

// Design M8.
describe("NotificationsSection — an outcome that lands while its control is hidden", () => {
  it.each([
    [TOP, topMock],
    [SUMMARY, summaryMock],
    [GOOD, goodMock],
    [FOLLOW, followConsentMock],
    [CRITERION, criterionConsentMock],
  ])("drops a refusal on %s that lands while e-mail is off, and keeps the reverted value", async (name, mock) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, top: true, summary: true, good: true, follow: true, criterion: true });

    await user.click(toggle(name));
    await user.click(toggle(MAIL));
    await waitFor(() => expect(maybeToggle(name)).not.toBeInTheDocument());
    await act(async () => save.settle({ success: false, error: "nej" }));
    await user.click(toggle(MAIL));

    await waitFor(() => expect(toggle(name)).toBeInTheDocument());
    expect(toggle(name)).toHaveAttribute("aria-checked", "true");
    expect(within(unitOf(toggle(name))).queryByText("nej")).not.toBeInTheDocument();
    expect(toggle(name)).not.toHaveAccessibleDescription(/nej/);
  });

  it.each([
    [TOP, topMock],
    [SUMMARY, summaryMock],
    [GOOD, goodMock],
    [FOLLOW, followConsentMock],
    [CRITERION, criterionConsentMock],
  ])("drops a receipt on %s that lands while e-mail is off", async (name, mock) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, top: true, summary: true, good: true, follow: true, criterion: true });

    await user.click(toggle(name));
    await user.click(toggle(MAIL));
    await waitFor(() => expect(maybeToggle(name)).not.toBeInTheDocument());
    await act(async () => save.settle({ success: true }));
    await user.click(toggle(MAIL));

    await waitFor(() => expect(toggle(name)).toBeInTheDocument());
    expect(toggle(name)).toHaveAttribute("aria-checked", "false");
    expect(within(unitOf(toggle(name))).queryByText(SAVED)).not.toBeInTheDocument();
  });

  it.each([
    ["refusal", { success: false, error: "nej" } as const],
    ["receipt", { success: true } as const],
  ])("drops a cadence %s that lands after the selector unmounted, then and after it returns", async (_kind, result) => {
    const save = held();
    cadenceMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, follow: true });

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));
    await user.click(toggle(FOLLOW));
    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    await act(async () => save.settle(result));
    expect(screen.queryByText("nej")).not.toBeInTheDocument();

    await user.click(toggle(FOLLOW));
    await waitFor(() => expect(followConsentMock).toHaveBeenCalledTimes(2));
    const cadenceUnit = unitOf(selector());
    expect(within(cadenceUnit).queryByText("nej")).not.toBeInTheDocument();
    expect(within(cadenceUnit).queryByText(SAVED)).not.toBeInTheDocument();
    expect(selector()).toHaveAccessibleDescription(HINT_FOLLOW_ONLY);
  });

  it("shows a cadence refusal that lands after the selector left and came back through the summary", async () => {
    const save = held();
    cadenceMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, summary: false, follow: true });

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));
    await user.click(toggle(FOLLOW));
    await user.click(toggle(SUMMARY));
    await waitFor(() => expect(summaryMock).toHaveBeenCalledWith({ enabled: true }));
    await act(async () => save.settle({ success: false, error: "nej" }));

    expect(within(unitOf(selector())).getByRole("alert")).toHaveTextContent("nej");
    expect(selector()).toHaveAccessibleDescription(`${HINT_WITH_SUMMARY} nej`);
    expect(screen.getByRole("radio", { name: "Veckovis" })).toHaveAttribute("aria-checked", "true");
  });

  // A refused grant removes the selector it had shown; the cadence saved meanwhile keeps its value.
  it("drops the cadence receipt when a refused grant removes the selector again", async () => {
    const grant = held();
    followConsentMock.mockReturnValue(grant.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, summary: false });

    await user.click(toggle(FOLLOW));
    await user.click(screen.getByRole("radio", { name: "Dagligen" }));
    await within(unitOf(selector())).findByText(SAVED);
    await act(async () => grant.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(toggle(FOLLOW)).toHaveAttribute("aria-checked", "false"));
    expect(maybeSelector()).not.toBeInTheDocument();

    await user.click(toggle(SUMMARY));
    await waitFor(() => expect(summaryMock).toHaveBeenCalledTimes(1));
    expect(within(unitOf(selector())).queryByText(SAVED)).not.toBeInTheDocument();
    expect(screen.getByRole("radio", { name: "Dagligen" })).toHaveAttribute("aria-checked", "true");
  });
});

// Each control writes only its own value, so none waits for another. A control is busy while its own write is
// pending, and only then (security V2 for the consents), and it stays focusable (design Minor 12).
describe("NotificationsSection — each control is busy only with its own write", () => {
  it.each(SWITCHES)("%s is busy, focused and ignores clicks while its write is pending", async (name, mock, saved) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection(saved);
    const target = toggle(name);

    await user.click(target);
    const flipped = target.getAttribute("aria-checked");
    await user.click(target);

    expect(mock).toHaveBeenCalledTimes(1);
    expect(target).toHaveAttribute("aria-checked", flipped ?? "");
    expect(target).toHaveAttribute("aria-disabled", "true");
    expect(target).toBeEnabled();
    expect(document.activeElement).toBe(target);
    for (const other of screen.getAllByRole("switch").filter((s) => s !== target)) {
      expect(other).not.toHaveAttribute("aria-disabled");
    }

    await act(async () => save.settle({ success: true }));
    expect(target).not.toHaveAttribute("aria-disabled");
  });

  it("the selector's save marks its options busy and leaves them focusable, and every switch free", async () => {
    const save = held();
    cadenceMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, follow: true });

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));

    for (const radio of within(selector()).getAllByRole("radio")) {
      expect(radio).toHaveAttribute("aria-disabled", "true");
      expect(radio).toBeEnabled();
    }
    expect(document.activeElement).toBe(screen.getByRole("radio", { name: "Dagligen" }));
    for (const name of [MAIL, TOP, SUMMARY, FOLLOW]) expect(toggle(name)).not.toHaveAttribute("aria-disabled");
    await act(async () => save.settle({ success: true }));
  });

  it("keeps another control's receipt while a new write is pending", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, follow: true });
    await user.click(toggle(TOP));
    const topReceipt = await screen.findByText(SAVED);

    const save = held();
    summaryMock.mockReturnValue(save.promise);
    await user.click(toggle(SUMMARY));

    expect(topReceipt).toBeInTheDocument();
    expect(topReceipt).toHaveTextContent(SAVED);
    await act(async () => save.settle({ success: true }));
  });
});

// Design Blocker 3: focus never lands on <body>.
describe("NotificationsSection — focus", () => {
  it("stays on the e-mail consent through a reveal, which keeps it focusable while pending", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));

    expect(toggle(TOP)).toBeInTheDocument();
    expect(toggle(MAIL)).toBeEnabled();
    expect(document.activeElement).toBe(toggle(MAIL));
    await act(async () => save.settle({ success: true }));
    expect(document.activeElement).toBe(toggle(MAIL));
  });

  it.each([
    ["Toppmatch", () => toggle(TOP)],
    ["row 8", () => toggle(FOLLOW)],
    ["the cadence", () => screen.getByRole("radio", { name: "Veckovis" })],
  ])("goes to the e-mail consent when its refused grant unmounts the focused %s", async (_control, focused) => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));
    const control = focused();
    control.focus();
    expect(control).toHaveFocus();
    await act(async () => save.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(control).not.toBeInTheDocument());
    await waitFor(() => expect(document.activeElement).toBe(toggle(MAIL)));
    expect(document.activeElement).not.toBe(document.body);
  });

  it.each([
    ["saved", { success: true } as const],
    ["refused", { success: false, error: "nej" } as const],
  ])("stays on the e-mail consent when turning it off unmounts the rest, %s", async (_outcome, result) => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true });

    await user.click(toggle(MAIL));

    expect(maybeRegion(MATCHES)).not.toBeInTheDocument();
    expect(toggle(MAIL)).toBeEnabled();
    expect(document.activeElement).toBe(toggle(MAIL));
    await act(async () => save.settle(result));
    expect(document.activeElement).toBe(toggle(MAIL));
    expect(document.activeElement).not.toBe(document.body);
  });

  it.each([
    ["saved", { success: true } as const],
    ["refused", { success: false, error: "nej" } as const],
  ])("returns focus from <body> to the switch once its write is %s", async (_outcome, result) => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection();

    await user.click(toggle(MAIL));
    document.documentElement.focus();
    expect(document.activeElement).toBe(document.body);
    await act(async () => save.settle(result));

    await waitFor(() => expect(toggle(MAIL)).toHaveFocus());
  });

  it("returns focus from <body> to the checked cadence option once its write settles", async () => {
    const save = held();
    cadenceMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, follow: true });

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));
    document.documentElement.focus();
    await act(async () => save.settle({ success: true }));

    await waitFor(() => expect(screen.getByRole("radio", { name: "Dagligen" })).toHaveFocus());
  });

  it("ends on the switch operated last when two writes overlap", async () => {
    const mailSave = held();
    const followSave = held();
    mailMock.mockReturnValue(mailSave.promise);
    followConsentMock.mockReturnValue(followSave.promise);
    const user = userEvent.setup();
    renderSection();

    await user.click(toggle(MAIL));
    document.documentElement.focus();
    await user.click(toggle(FOLLOW));
    document.documentElement.focus();
    await act(async () => mailSave.settle({ success: true }));
    await act(async () => followSave.settle({ success: true }));

    await waitFor(() => expect(toggle(FOLLOW)).toHaveFocus());
  });

  it("leaves focus alone when the user has moved on", async () => {
    const save = held();
    followConsentMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true });

    await user.click(toggle(FOLLOW));
    const elsewhere = toggle(TOP);
    elsewhere.focus();
    await act(async () => save.settle({ success: true }));

    expect(elsewhere).toHaveFocus();
  });

  it("sends focus to row 8 when its refused grant unmounts the focused cadence", async () => {
    const save = held();
    followConsentMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, follow: false });

    await user.click(toggle(FOLLOW));
    screen.getByRole("radio", { name: "Veckovis" }).focus();
    await act(async () => save.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    await waitFor(() => expect(document.activeElement).toBe(toggle(FOLLOW)));
  });

  it("sends focus to the e-mail consent even after a write on the Toppmatch switch it removes", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));
    await user.click(toggle(TOP));
    await waitFor(() => expect(topMock).toHaveBeenCalledWith({ enabled: false }));
    await act(async () => save.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(maybeToggle(TOP)).not.toBeInTheDocument());
    await waitFor(() => expect(document.activeElement).toBe(toggle(MAIL)));
  });

  it("sends focus to the switch whose refusal removed the control, not the one written last", async () => {
    const grant = held();
    mailMock.mockReturnValue(grant.promise);
    const user = userEvent.setup();
    renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));
    await user.click(toggle(FOLLOW));
    await waitFor(() => expect(followConsentMock).toHaveBeenCalledWith({ enabled: true }));
    toggle(SUMMARY).focus();
    await act(async () => grant.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(maybeToggle(SUMMARY)).not.toBeInTheDocument());
    await waitFor(() => expect(document.activeElement).toBe(toggle(MAIL)));
  });

  it("leaves focus alone when a removed control was not the one focused", async () => {
    const save = held();
    followConsentMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, summary: false });

    await user.click(toggle(FOLLOW));
    screen.getByRole("radio", { name: "Veckovis" }).focus();
    toggle(TOP).focus();
    await act(async () => save.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    expect(toggle(TOP)).toHaveFocus();
  });
});
