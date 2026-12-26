import { describe, it, expect, vi, beforeEach, type Mock } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ActionResult } from "@/lib/actions/_action-result";

// Server Actions never run in jsdom: mock every one the section imports.
const { mailMock, consentMock, topMock, reportMock, strongMock, topInReportMock, goodMock, followConsentMock, criterionConsentMock, cadenceMock } = vi.hoisted(() => ({
  mailMock: vi.fn(),
  consentMock: vi.fn(),
  topMock: vi.fn(),
  reportMock: vi.fn(),
  strongMock: vi.fn(),
  topInReportMock: vi.fn(),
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
  updatePeriodicReportMailAction: reportMock,
  updateMatchSummaryMailAction: strongMock,
  updateGoodMatchReportMailAction: goodMock,
  updateTopMatchReportMailAction: topInReportMock,
  updateFollowedCompanyNotificationConsentAction: followConsentMock,
  updateCriterionAdMailConsentAction: criterionConsentMock,
  updateDigestCadenceAction: cadenceMock,
}));

import { NotificationsSection } from "./notifications-section";
import type { DigestCadence } from "@/lib/dto/me";

const MAIL = "Få e-postnotiser";
const MATCH = "Bevaka nya annonser åt mig";
const TOP = "Toppmatchningar direkt";
const REPORT = "Rapporten";
const STRONG = "Starka matchningar";
const TOP_IN_REPORT = "Toppmatchningar";
const GOOD = "Bra matchningar";
const FOLLOW = "Företag du följer";
const CRITERION = "Branschbevakningar";
const CADENCE = "Hur ofta";
const CONTENT = "Innehåll";
const SAVED = /^Sparat \d{2}:\d{2}$/;

// The e-mail consent's bound text, as security-auditor signed it (#2413, #1665).
const MAIL_CONSENT =
  "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och en rapport med toppmatchningar, starka matchningar och bra matchningar, när bevakningen av nya annonser är på. Rapporten kan också visa hur många andra matchningar du har fått. Samtycket gäller också nya annonser från företag du följer och från dina branschbevakningar om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst.";
// Row 8's bound text (ADR 0144 Decision 4).
const FOLLOW_CONSENT =
  "Nya annonser från företag du följer visas alltid i appen. Slår du på det samtycker du till att vi också mejlar dem till dig. Du kan dra tillbaka samtycket när som helst genom att stänga av det här.";
// The version the catalogue gives that text (#1665): sent with every write of the consent.
const TEXT_VERSION = "2";
// Row 24's bound text, and row 23's (#1665).
const TOP_IN_REPORT_TEXT =
  "Vi mejlar dig nya toppmatchningar med titel och arbetsgivare, även de du redan har fått direkt.";
const GOOD_TEXT =
  "Vi mejlar dig nya bra matchningar med titel och arbetsgivare.";
// Row 22's bound text (#1665).
const CRITERION_CONSENT =
  "Nya annonser från dina branschbevakningar visas i appen. Slår du på det samtycker du till att vi också mejlar dem till dig i rapporten, med annonsens titel och arbetsgivarens namn. Du får bara annonser som vi hittar efter att du har slagit på det. Du kan dra tillbaka samtycket när som helst genom att stänga av det här.";
// While e-mail or the report is off, a consent that is on is one line and a button (#1665), as security-auditor signed them.
const FOLLOW_LINE =
  "Du har sagt ja till mejl om nya annonser från företag du följer. De skickas inte medan e-postnotiser är av.";
const CRITERION_LINE =
  "Du har sagt ja till mejl om nya annonser från dina branschbevakningar. De skickas inte medan e-postnotiser är av.";
const FOLLOW_REPORT_LINE =
  "Du har sagt ja till mejl om nya annonser från företag du följer. De skickas inte medan rapporten är av.";
const CRITERION_REPORT_LINE =
  "Du har sagt ja till mejl om nya annonser från dina branschbevakningar. De skickas inte medan rapporten är av.";
const WITHDRAW_FOLLOW = "Stäng av mejl om företag du följer";
const WITHDRAW_CRITERION = "Stäng av mejl om branschbevakningar";
const TOP_TEXT = "Ett mejl när en ny annons kommer in.";
const REPORT_TEXT = "Nya annonser samlade i ett mejl.";
const WHERE = "Du stänger av bevakningen av nya annonser under Matchning.";
const HINT = "Finns det något nytt kommer den varje natt eller natten till måndag.";
const NOTHING_CHOSEN = "Välj minst en sak under Innehåll, annars skickas ingen rapport.";

interface Saved {
  /** The e-mail consent. */
  mail?: boolean;
  /** The match consent, read only on this page. */
  match?: boolean;
  top?: boolean;
  /** The whole report. */
  report?: boolean;
  /** The strong matches in it. */
  strong?: boolean;
  /** Row 24. */
  topInReport?: boolean;
  /** Row 23. */
  good?: boolean;
  /** Row 8. */
  follow?: boolean;
  /** Row 22. */
  criterion?: boolean;
  cadence?: DigestCadence;
}

/** Defaults to a new account: the e-mail consent, matching and rows 8, 22, 23 and 24 off; both mail types on; weekly. */
function renderSection(saved: Saved = {}) {
  const view = render(card(saved));
  /** The page as the server renders it again after a write (`revalidatePath`). */
  return { ...view, reread: (stored: Saved) => view.rerender(card(stored)) };
}

function card({
  mail = false,
  match = false,
  top = true,
  report = true,
  strong = true,
  topInReport = false,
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
      initialReportEnabled={report}
      initialStrongInReportEnabled={strong}
      initialTopInReportEnabled={topInReport}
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

/** The report's parts, under its switch. */
function contents() {
  return screen.getByRole("group", { name: CONTENT });
}

function maybeContents() {
  return screen.queryByRole("group", { name: CONTENT, hidden: true });
}

function selector() {
  return screen.getByRole("radiogroup", { name: CADENCE });
}

function maybeSelector() {
  return screen.queryByRole("radiogroup", { name: CADENCE, hidden: true });
}

/** The line under the e-mail consent, which names Matchning as a link inside its sentence. */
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

/** Design Blocker 4: nothing in the card is hidden while mounted, and no group stands without its content. */
function expectHiddenMeansUnmounted(container: HTMLElement) {
  const card = container.querySelector("section.jp-card");
  if (card === null) throw new Error("The card did not render.");
  for (const node of card.querySelectorAll("[hidden], [aria-hidden='true'], [style]")) {
    expect(node).toHaveClass("jp-togglerow__thumb");
  }
  for (const group of card.querySelectorAll('[role="group"]')) {
    expect(group.querySelector('[role="switch"]')).not.toBeNull();
  }
}

const ALL_MOCKS = [mailMock, consentMock, topMock, reportMock, strongMock, topInReportMock, goodMock, followConsentMock, criterionConsentMock, cadenceMock];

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
      toggle(MAIL), toggle(TOP), toggle(REPORT), toggle(TOP_IN_REPORT), toggle(STRONG), toggle(GOOD), toggle(FOLLOW),
      toggle(CRITERION),
    ]);
    expect(screen.queryAllByRole("button", { hidden: true })).toEqual([]);
    expect(screen.getAllByRole("link").map((link) => link.textContent)).toEqual(["Matchning"]);
  });
});

// Every combination of the nine saved values. The e-mail consent always renders; Toppmatchningar while e-mail and matching
// are on; Rapporten while e-mail is on; its contents and the cadence while both are, the three grades only with matching on.
// Rows 8 and 22 are a line with its button while they are on and their switches are not shown. Hidden means unmounted.
const COMBINATIONS = Array.from({ length: 512 }, (_, n) => ({
  mail: (n & 1) !== 0,
  match: (n & 2) !== 0,
  top: (n & 4) !== 0,
  strong: (n & 8) !== 0,
  follow: (n & 16) !== 0,
  criterion: (n & 32) !== 0,
  good: (n & 64) !== 0,
  report: (n & 128) !== 0,
  topInReport: (n & 256) !== 0,
}));

describe("NotificationsSection — what renders at load", () => {
  it.each(COMBINATIONS)(
    "mail $mail, match $match, top $top, report $report, top in it $topInReport, strong $strong, good $good, follow $follow, criterion $criterion",
    (saved) => {
      const { container } = renderSection(saved);

      expect(toggle(MAIL)).toHaveAttribute("aria-checked", String(saved.mail));
      expect(toggle(MAIL)).toBeEnabled();
      expect(toggle(MAIL)).not.toHaveAttribute("aria-disabled");
      expect(maybeToggle(MATCH)).not.toBeInTheDocument();

      const topShown = saved.mail && saved.match;
      expect(maybeToggle(TOP) !== null).toBe(topShown);
      expect(maybeWhereLine() !== null).toBe(topShown);
      expect(screen.queryByRole("link", { name: "Matchning", hidden: true }) !== null).toBe(topShown);
      // The consent's own bound text, without the line below it.
      expect(toggle(MAIL)).toHaveAccessibleDescription(MAIL_CONSENT);
      if (topShown) {
        expect(toggle(TOP)).toHaveAttribute("aria-checked", String(saved.top));
        expect(unitOf(toggle(MAIL))).not.toContainElement(maybeWhereLine());
        expect(unitOf(toggle(TOP))).not.toContainElement(maybeWhereLine());
      }

      expect(maybeToggle(REPORT) !== null).toBe(saved.mail);
      if (saved.mail) {
        expect(toggle(REPORT)).toHaveAttribute("aria-checked", String(saved.report));
        expect(toggle(REPORT)).toHaveAccessibleDescription(REPORT_TEXT);
      }

      const partsShown = saved.mail && saved.report;
      expect(maybeContents() !== null).toBe(partsShown);
      expect(maybeSelector() !== null).toBe(partsShown);

      for (const [name, value, shown, description] of [
        [TOP_IN_REPORT, saved.topInReport, partsShown && saved.match, TOP_IN_REPORT_TEXT],
        [STRONG, saved.strong, partsShown && saved.match, ""],
        [GOOD, saved.good, partsShown && saved.match, GOOD_TEXT],
        [FOLLOW, saved.follow, partsShown, FOLLOW_CONSENT],
        [CRITERION, saved.criterion, partsShown, CRITERION_CONSENT],
      ] as const) {
        expect(maybeToggle(name) !== null).toBe(shown);
        if (!shown) continue;
        expect(contents()).toContainElement(toggle(name));
        // No part waits for another.
        expect(toggle(name)).toHaveAttribute("aria-checked", String(value));
        expect(toggle(name)).toBeEnabled();
        expect(toggle(name)).not.toHaveAttribute("aria-disabled");
        expect(toggle(name)).toHaveAccessibleDescription(description);
      }

      for (const [value, mailLine, reportLine, button] of [
        [saved.follow, FOLLOW_LINE, FOLLOW_REPORT_LINE, WITHDRAW_FOLLOW],
        [saved.criterion, CRITERION_LINE, CRITERION_REPORT_LINE, WITHDRAW_CRITERION],
      ] as const) {
        expect(queryLine(mailLine) !== null).toBe(!saved.mail && value);
        expect(queryLine(reportLine) !== null).toBe(saved.mail && !saved.report && value);
        expect(maybeWithdraw(button) !== null).toBe(!partsShown && value);
      }
      expectHiddenMeansUnmounted(container);
    },
  );
});

describe("NotificationsSection — the states of the form", () => {
  // Klas, 2026-12-24 (ADR 0203's amendment): no switch stands beside an e-mail consent that is off.
  it.each([false, true])("1 to 3: e-mail off shows no other switch, group or link (every other choice %s)", (on) => {
    const { container } = renderSection({ mail: false, match: on, follow: on, criterion: on });

    expect(screen.getAllByRole("switch", { hidden: true })).toEqual([toggle(MAIL)]);
    expect(screen.queryAllByRole("button", { hidden: true })).toHaveLength(on ? 2 : 0);
    expect(container.querySelectorAll('[role="group"]')).toHaveLength(0);
    expect(maybeSelector()).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { hidden: true })).not.toBeInTheDocument();
  });

  // Design Major 6: with matching off, the only words about matching are the consent's own.
  it.each([false, true])("4: e-mail on with matching off says nothing else about matching (row 8 %s)", (follow) => {
    renderSection({ mail: true, match: false, follow });

    expect(screen.queryAllByText(/matchning/i)).toEqual([screen.getByText(MAIL_CONSENT)]);
    expect(screen.queryByRole("link", { hidden: true })).not.toBeInTheDocument();
    expect(within(contents()).getAllByRole("switch")).toEqual([toggle(FOLLOW), toggle(CRITERION)]);
    expect(selector()).toBeInTheDocument();
  });

  // Klas, 2026-12-26: two mails, one switch each, and everything about the report under its own.
  it("5: e-mail and matching on show Toppmatchningar, then Rapporten with its contents and how often it comes", () => {
    renderSection({ mail: true, match: true });

    const order = [
      toggle(MAIL), maybeWhereLine()!, toggle(TOP), toggle(REPORT), toggle(TOP_IN_REPORT), toggle(STRONG),
      toggle(GOOD), toggle(FOLLOW), toggle(CRITERION), selector(),
    ];
    for (let i = 1; i < order.length; i++) expect(precedes(order[i - 1]!, order[i]!)).toBe(true);
    expect(within(contents()).getAllByRole("switch")).toEqual([
      toggle(TOP_IN_REPORT), toggle(STRONG), toggle(GOOD), toggle(FOLLOW), toggle(CRITERION),
    ]);
    expect(contents()).not.toContainElement(selector());
    expect(toggle(TOP)).toHaveAttribute("aria-checked", "true");
    expect(toggle(TOP)).toHaveAccessibleDescription(TOP_TEXT);
    expect(toggle(REPORT)).toHaveAttribute("aria-checked", "true");
    expect(toggle(STRONG)).toHaveAttribute("aria-checked", "true");
    expect(toggle(FOLLOW)).toHaveAttribute("aria-checked", "false");
    expect(toggle(CRITERION)).toHaveAttribute("aria-checked", "false");
    expect(screen.getByRole("link", { name: "Matchning" })).toHaveAttribute("href", "/mina-sidor");
    expect(screen.getByRole("radio", { name: "Veckovis" })).toHaveAttribute("aria-checked", "true");
    expect(selector()).toHaveAccessibleDescription(HINT);
  });

  it("6: turning e-mail on mounts the rest after it, keeps focus on it and puts the receipt under it", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));

    expect(mailMock).toHaveBeenCalledWith(sent(MAIL, true));
    const order = [toggle(MAIL), toggle(TOP), toggle(REPORT), contents(), selector()];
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
    expect(maybeToggle(TOP)).not.toBeInTheDocument();
    expect(maybeToggle(REPORT)).not.toBeInTheDocument();
    expect(maybeContents()).not.toBeInTheDocument();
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
    renderSection({ mail: true, match: true, top: true, strong: false, follow: true, criterion: true, cadence: "Daily" });

    await user.click(toggle(MAIL));
    await waitFor(() => expect(mailMock).toHaveBeenCalledWith(sent(MAIL, false)));
    expect(maybeToggle(TOP)).not.toBeInTheDocument();
    expect(maybeToggle(STRONG)).not.toBeInTheDocument();
    expect(maybeToggle(FOLLOW)).not.toBeInTheDocument();
    expect(maybeToggle(CRITERION)).not.toBeInTheDocument();
    expect(maybeSelector()).not.toBeInTheDocument();

    await user.click(toggle(MAIL));
    await waitFor(() => expect(mailMock).toHaveBeenLastCalledWith(sent(MAIL, true)));
    expect(toggle(TOP)).toHaveAttribute("aria-checked", "true");
    expect(toggle(STRONG)).toHaveAttribute("aria-checked", "false");
    expect(toggle(FOLLOW)).toHaveAttribute("aria-checked", "true");
    expect(toggle(CRITERION)).toHaveAttribute("aria-checked", "true");
    expect(screen.getByRole("radio", { name: "Dagligen" })).toHaveAttribute("aria-checked", "true");
    expect(within(unitOf(toggle(TOP))).queryByText(SAVED)).not.toBeInTheDocument();
    for (const mock of ALL_MOCKS.filter((candidate) => candidate !== mailMock)) {
      expect(mock).not.toHaveBeenCalled();
    }
  });
});

// #1665: a first yes to e-mail under the text that names the top and the good matches in the report turns them on in the backend. The page is
// rendered again when that write is saved, and the switch follows what is stored, without a reload.
describe.each([
  ["good", GOOD, goodMock, "good"],
  ["top", TOP_IN_REPORT, topInReportMock, "topInReport"],
] as const)("NotificationsSection — the %s matches in the report follow what is stored", (_grade, name, mock, key) => {
  it("shows them on once the first yes to e-mail is saved, with no write of their own", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    const { reread } = renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));
    expect(toggle(name)).toHaveAttribute("aria-checked", "false");
    await act(async () => {
      save.settle({ success: true });
      reread({ mail: true, match: true, [key]: true });
    });

    expect(toggle(name)).toHaveAttribute("aria-checked", "true");
    expect(toggle(MAIL)).toHaveAttribute("aria-checked", "true");
    expect(toggle(MAIL)).toHaveFocus();
    expect(mock).not.toHaveBeenCalled();
  });

  it("keeps them off when the backend does, for a user who has turned them off", async () => {
    const user = userEvent.setup();
    const { reread } = renderSection({ mail: false, match: true });

    await user.click(toggle(MAIL));
    reread({ mail: true, match: true, [key]: false });

    expect(toggle(name)).toHaveAttribute("aria-checked", "false");
  });

  it("goes back to what is stored when their own write is refused after the yes to e-mail turned them on", async () => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    const { reread } = renderSection({ mail: true, match: true, [key]: false });

    await user.click(toggle(name));
    reread({ mail: true, match: true, [key]: true });
    await act(async () => save.settle({ success: false, error: "nej" }));

    expect(toggle(name)).toHaveAttribute("aria-checked", "true");
    expect(screen.getByRole("alert")).toHaveTextContent("nej");
  });

  it("keeps a change that is being saved when the page is rendered again for another write", async () => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    const { reread } = renderSection({ mail: true, match: true, top: true, [key]: false });

    await user.click(toggle(name));
    await user.click(toggle(TOP));
    reread({ mail: true, match: true, top: false, [key]: false });

    expect(toggle(name)).toHaveAttribute("aria-checked", "true");
    await act(async () => save.settle({ success: true }));
    expect(toggle(name)).toHaveAttribute("aria-checked", "true");
  });
});

// security-auditor, 2026-12-24 (GDPR Art. 7(3)): a consent is withdrawn in one act, without turning anything else on.
const LINES: ReadonlyArray<[string, Mock, Saved, string, string, string]> = [
  ["row 8, e-mail off", followConsentMock, { mail: false, follow: true }, FOLLOW_LINE, WITHDRAW_FOLLOW, FOLLOW],
  ["row 22, e-mail off", criterionConsentMock, { mail: false, criterion: true }, CRITERION_LINE, WITHDRAW_CRITERION, CRITERION],
  ["row 8, the report off", followConsentMock, { mail: true, report: false, follow: true }, FOLLOW_REPORT_LINE, WITHDRAW_FOLLOW, FOLLOW],
  ["row 22, the report off", criterionConsentMock, { mail: true, report: false, criterion: true }, CRITERION_REPORT_LINE, WITHDRAW_CRITERION, CRITERION],
];

/** The switch that hides the parts: the one a withdrawal leaves focus on, and the one that brings them back. */
const hidingSwitch = (saved: Saved) => toggle(saved.mail ? REPORT : MAIL);

describe("NotificationsSection — a consent that is on while its switch is not shown", () => {
  it.each(LINES)("%s is withdrawn from its line, by keyboard, with its own write alone", async (_row, mock, saved, line, button) => {
    const user = userEvent.setup();
    renderSection(saved);

    expect(getLine(line)).toBeVisible();
    if (!saved.mail) expect(within(getLine(line)).getByText("e-postnotiser")).toHaveClass("whitespace-nowrap");
    expect(maybeWithdraw(button)).toHaveTextContent(/^Stäng av$/);
    expect(maybeWithdraw(button)).toHaveAccessibleDescription(line);
    hidingSwitch(saved).focus();
    await user.tab();
    expect(maybeWithdraw(button)).toHaveFocus();
    await user.keyboard("{Enter}");

    await waitFor(() => expect(queryLine(line)).not.toBeInTheDocument());
    expect(mock.mock.calls).toStrictEqual([[{ enabled: false }]]);
    for (const other of ALL_MOCKS.filter((candidate) => candidate !== mock)) expect(other).not.toHaveBeenCalled();
    expect(hidingSwitch(saved)).toHaveAttribute("aria-checked", "false");
    expect(hidingSwitch(saved)).toHaveFocus();
  });

  it.each(LINES)("withdrawing %s leaves the other line", async (_row, mock, saved, line, button, name) => {
    const user = userEvent.setup();
    renderSection({ ...saved, follow: true, criterion: true });

    await user.click(maybeWithdraw(button)!);

    await waitFor(() => expect(queryLine(line)).not.toBeInTheDocument());
    const other = name === FOLLOW ? [CRITERION_LINE, CRITERION_REPORT_LINE] : [FOLLOW_LINE, FOLLOW_REPORT_LINE];
    expect(getLine(other[saved.mail ? 1 : 0]!)).toBeVisible();
    expect(mock).toHaveBeenCalledTimes(1);
  });

  it.each(LINES)("%s keeps its line, busy and focused, until the withdrawal is saved", async (_row, mock, saved, line, button) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection(saved);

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
    renderSection(saved);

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

  it.each(LINES)("%s: a withdrawal refused after the parts were hidden is told on the line", async (_row, mock, saved, line, button, name) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ ...saved, mail: true, report: true });

    await user.click(toggle(name));
    await user.click(hidingSwitch(saved));
    await act(async () => save.settle({ success: false, error: "nej" }));

    expect(getLine(line)).toBeVisible();
    expect(within(unitOf(getLine(line))).getByRole("alert")).toHaveTextContent("nej");
    expect(maybeWithdraw(button)).not.toHaveAttribute("aria-disabled");
  });

  it.each(LINES)("%s stays withdrawn when its switch is shown again", async (_row, _mock, saved, line, button, name) => {
    const user = userEvent.setup();
    renderSection(saved);

    await user.click(maybeWithdraw(button)!);
    await waitFor(() => expect(queryLine(line)).not.toBeInTheDocument());
    await user.click(hidingSwitch(saved));

    expect(toggle(name)).toHaveAttribute("aria-checked", "false");
    expect(within(unitOf(toggle(name))).queryByText(SAVED)).not.toBeInTheDocument();
  });
});

// Klas, 2026-12-26: off, the report shows none of what it governs. It is a pause, so everything under it is kept.
describe("NotificationsSection — the report's own switch", () => {
  const ALL: Saved = {
    mail: true, match: true, strong: false, topInReport: true, good: true, follow: true, criterion: true, cadence: "Daily",
  };

  it("off unmounts its contents and the cadence, and leaves Toppmatchningar", async () => {
    const user = userEvent.setup();
    const { container } = renderSection({ mail: true, match: true });

    await user.click(toggle(REPORT));

    await waitFor(() => expect(reportMock.mock.calls).toStrictEqual([[{ enabled: false }]]));
    expect(screen.getAllByRole("switch", { hidden: true })).toEqual([toggle(MAIL), toggle(TOP), toggle(REPORT)]);
    expect(maybeContents()).not.toBeInTheDocument();
    expect(maybeSelector()).not.toBeInTheDocument();
    expect(toggle(REPORT)).toHaveFocus();
    expect(await within(unitOf(toggle(REPORT))).findByText(SAVED)).toBeInTheDocument();
    expectHiddenMeansUnmounted(container);
  });

  it("off and on again brings back every saved value, with no other write", async () => {
    const user = userEvent.setup();
    renderSection(ALL);

    await user.click(toggle(REPORT));
    await waitFor(() => expect(reportMock).toHaveBeenCalledTimes(1));
    await user.click(toggle(REPORT));
    await waitFor(() => expect(reportMock).toHaveBeenLastCalledWith({ enabled: true }));

    expect(toggle(STRONG)).toHaveAttribute("aria-checked", "false");
    for (const name of [TOP_IN_REPORT, GOOD, FOLLOW, CRITERION]) expect(toggle(name)).toHaveAttribute("aria-checked", "true");
    expect(screen.getByRole("radio", { name: "Dagligen" })).toHaveAttribute("aria-checked", "true");
    for (const mock of ALL_MOCKS.filter((candidate) => candidate !== reportMock)) expect(mock).not.toHaveBeenCalled();
  });

  it("a refusal turns it back on, with its parts, and says so under it", async () => {
    reportMock.mockResolvedValue({ success: false, error: "nej" });
    const user = userEvent.setup();
    renderSection(ALL);

    await user.click(toggle(REPORT));

    await waitFor(() => expect(toggle(REPORT)).toHaveAttribute("aria-checked", "true"));
    expect(toggle(GOOD)).toHaveAttribute("aria-checked", "true");
    expect(within(unitOf(toggle(REPORT))).getByRole("alert")).toHaveTextContent("nej");
    expect(toggle(REPORT)).toHaveAccessibleDescription(`${REPORT_TEXT} nej`);
  });

  // Art. 7(3): the withdrawal waits for no other write.
  it("leaves the withdrawal of a consent free while its own write is pending", async () => {
    const save = held();
    reportMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection(ALL);

    await user.click(toggle(REPORT));
    expect(maybeWithdraw(WITHDRAW_FOLLOW)).not.toHaveAttribute("aria-disabled");
    await user.click(maybeWithdraw(WITHDRAW_FOLLOW)!);

    await waitFor(() => expect(followConsentMock.mock.calls).toStrictEqual([[{ enabled: false }]]));
    await act(async () => save.settle({ success: true }));
    expect(queryLine(FOLLOW_REPORT_LINE)).not.toBeInTheDocument();
    expect(getLine(CRITERION_REPORT_LINE)).toBeVisible();
  });
});

const SWITCHES: ReadonlyArray<[string, Mock, Saved]> = [
  [MAIL, mailMock, {}],
  [TOP, topMock, { mail: true, match: true }],
  [REPORT, reportMock, { mail: true }],
  [STRONG, strongMock, { mail: true, match: true }],
  [TOP_IN_REPORT, topInReportMock, { mail: true, match: true, strong: false }],
  [GOOD, goodMock, { mail: true, match: true, strong: false }],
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
    renderSection({ mail: true, match: true, top: false, strong: true });

    await user.click(toggle(MAIL));

    await waitFor(() => expect(toggle(MAIL)).toHaveAttribute("aria-checked", "true"));
    expect(toggle(TOP)).toHaveAttribute("aria-checked", "false");
    expect(toggle(STRONG)).toHaveAttribute("aria-checked", "true");
    expect(within(unitOf(toggle(MAIL))).getByRole("alert")).toHaveTextContent("nej");
  });
});

describe("NotificationsSection — where the withdrawal lines stand", () => {
  it("are in Rapporten's group while the report is off, and in groups of their own while e-mail is off", () => {
    const { reread } = renderSection({ mail: true, report: false, follow: true, criterion: true });
    const group = toggle(REPORT).closest(".jp-settings-group");
    expect(group).toContainElement(getLine(FOLLOW_REPORT_LINE));
    expect(group).toContainElement(getLine(CRITERION_REPORT_LINE));

    reread({ mail: false, report: false, follow: true, criterion: true });
    const groups = [FOLLOW_LINE, CRITERION_LINE].map((line) => getLine(line).closest(".jp-settings-group"));
    expect(new Set([...groups, toggle(MAIL).closest(".jp-settings-group")]).size).toBe(3);
  });
});

describe("NotificationsSection — the shared cadence", () => {
  // It is the report's, so it shows with the report, whatever the report contains.
  it.each([
    ["every part on", { mail: true, match: true, follow: true, criterion: true }, HINT],
    ["every part off", { mail: true, match: true, strong: false }, NOTHING_CHOSEN],
    ["matching off", { mail: true, match: false }, NOTHING_CHOSEN],
  ])("sends exactly {cadence} through its own action, with %s", async (_parts, saved, hint) => {
    const user = userEvent.setup();
    renderSection(saved);
    expect(selector()).toHaveAccessibleDescription(hint);

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));

    await waitFor(() => expect(cadenceMock).toHaveBeenCalledTimes(1));
    expect(cadenceMock.mock.calls[0]).toStrictEqual([{ cadence: "Daily" }]);
    for (const other of ALL_MOCKS.filter((candidate) => candidate !== cadenceMock)) {
      expect(other).not.toHaveBeenCalled();
    }
  });

  it.each([
    [STRONG, { strong: true }],
    [TOP_IN_REPORT, { topInReport: true }],
    [GOOD, { good: true }],
    [FOLLOW, { follow: true }],
    [CRITERION, { criterion: true }],
  ])("says when the report comes while %s alone is on, and that none is sent once it is off", async (name, on) => {
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, strong: false, ...on });
    expect(selector()).toHaveAccessibleDescription(HINT);
    expect(screen.queryByText(NOTHING_CHOSEN)).not.toBeInTheDocument();

    await user.click(toggle(name));

    await waitFor(() => expect(selector()).toHaveAccessibleDescription(NOTHING_CHOSEN));
    expect(screen.queryByText(HINT)).not.toBeInTheDocument();
  });

  it("counts no saved match choice while matching is off", () => {
    renderSection({ mail: true, match: false, strong: true, topInReport: true, good: true });

    expect(selector()).toHaveAccessibleDescription(NOTHING_CHOSEN);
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
    expect(selector()).toHaveAccessibleDescription(`${HINT} nej`);
  });

  it("keeps its value while hidden", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, cadence: "Daily" });

    await user.click(toggle(REPORT));
    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    await user.click(toggle(REPORT));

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
    [REPORT, reportMock],
    [STRONG, strongMock],
    [TOP_IN_REPORT, topInReportMock],
    [GOOD, goodMock],
    [FOLLOW, followConsentMock],
    [CRITERION, criterionConsentMock],
  ])("drops a refusal on %s that lands while e-mail is off, and keeps the reverted value", async (name, mock) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, top: true, strong: true, topInReport: true, good: true, follow: true, criterion: true });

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
    [REPORT, reportMock],
    [STRONG, strongMock],
    [TOP_IN_REPORT, topInReportMock],
    [GOOD, goodMock],
    [FOLLOW, followConsentMock],
    [CRITERION, criterionConsentMock],
  ])("drops a receipt on %s that lands while e-mail is off", async (name, mock) => {
    const save = held();
    mock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, top: true, strong: true, topInReport: true, good: true, follow: true, criterion: true });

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
    await user.click(toggle(REPORT));
    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    await act(async () => save.settle(result));
    expect(screen.queryByText("nej")).not.toBeInTheDocument();

    await user.click(toggle(REPORT));
    await waitFor(() => expect(reportMock).toHaveBeenCalledTimes(2));
    const cadenceUnit = unitOf(selector());
    expect(within(cadenceUnit).queryByText("nej")).not.toBeInTheDocument();
    expect(within(cadenceUnit).queryByText(SAVED)).not.toBeInTheDocument();
    expect(selector()).toHaveAccessibleDescription(HINT);
  });

  it("shows a cadence refusal that lands after the selector left and a refusal of Rapporten brought it back", async () => {
    const save = held();
    const off = held();
    cadenceMock.mockReturnValue(save.promise);
    reportMock.mockReturnValueOnce(off.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, follow: true });

    await user.click(screen.getByRole("radio", { name: "Dagligen" }));
    await user.click(toggle(REPORT));
    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    await act(async () => off.settle({ success: false, error: "nej till rapporten" }));
    await act(async () => save.settle({ success: false, error: "nej" }));

    expect(within(unitOf(selector())).getByRole("alert")).toHaveTextContent("nej");
    expect(selector()).toHaveAccessibleDescription(`${HINT} nej`);
    expect(screen.getByRole("radio", { name: "Veckovis" })).toHaveAttribute("aria-checked", "true");
  });

  // A refused "on" removes the selector it had shown; the cadence saved meanwhile keeps its value.
  it("drops the cadence receipt when a refused switch-on removes the selector again", async () => {
    const on = held();
    reportMock.mockReturnValueOnce(on.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, report: false });

    await user.click(toggle(REPORT));
    await user.click(screen.getByRole("radio", { name: "Dagligen" }));
    await within(unitOf(selector())).findByText(SAVED);
    await act(async () => on.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(toggle(REPORT)).toHaveAttribute("aria-checked", "false"));
    expect(maybeSelector()).not.toBeInTheDocument();

    await user.click(toggle(REPORT));
    await waitFor(() => expect(reportMock).toHaveBeenCalledTimes(2));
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
    for (const name of [MAIL, TOP, STRONG, FOLLOW]) expect(toggle(name)).not.toHaveAttribute("aria-disabled");
    await act(async () => save.settle({ success: true }));
  });

  it("keeps another control's receipt while a new write is pending", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, follow: true });
    await user.click(toggle(TOP));
    const topReceipt = await screen.findByText(SAVED);

    const save = held();
    strongMock.mockReturnValue(save.promise);
    await user.click(toggle(STRONG));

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

    expect(maybeToggle(TOP)).not.toBeInTheDocument();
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

  it.each([
    ["row 22", () => toggle(CRITERION)],
    ["the cadence", () => screen.getByRole("radio", { name: "Veckovis" })],
  ])("goes to Rapporten when its refused switch-on unmounts the focused %s", async (_control, focused) => {
    const save = held();
    reportMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, report: false });

    await user.click(toggle(REPORT));
    const control = focused();
    control.focus();
    await act(async () => save.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(control).not.toBeInTheDocument());
    await waitFor(() => expect(document.activeElement).toBe(toggle(REPORT)));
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
    toggle(STRONG).focus();
    await act(async () => grant.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(maybeToggle(STRONG)).not.toBeInTheDocument());
    await waitFor(() => expect(document.activeElement).toBe(toggle(MAIL)));
  });

  it("leaves focus alone when a removed control was not the one focused", async () => {
    const save = held();
    reportMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderSection({ mail: true, match: true, report: false });

    await user.click(toggle(REPORT));
    screen.getByRole("radio", { name: "Veckovis" }).focus();
    toggle(TOP).focus();
    await act(async () => save.settle({ success: false, error: "nej" }));

    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    expect(toggle(TOP)).toHaveFocus();
  });
});
