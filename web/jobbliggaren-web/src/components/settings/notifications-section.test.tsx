import { describe, it, expect, vi, beforeEach } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ActionResult } from "@/lib/actions/_action-result";

// Server Actions never run in jsdom. The watch's own action stays mocked so a call to it fails the "no other write"
// assertions: this page never writes row 7 by itself.
const { mailMock, watchMock, cadenceMock } = vi.hoisted(() => ({
  mailMock: vi.fn(),
  watchMock: vi.fn(),
  cadenceMock: vi.fn(),
}));
vi.mock("@/lib/actions/me", () => ({
  updateMailChoicesAction: mailMock,
  updateNotificationConsentAction: watchMock,
  updateDigestCadenceAction: cadenceMock,
}));

import { NotificationsSection } from "./notifications-section";
import type { DigestCadence, MailName } from "@/lib/dto/me";

const CONSENT = "Slår du på ett mejl samtycker du till att få det. Du kan stänga av det när som helst.";
/** The text a match mail's yes covers the watch under. */
const WATCH_OFF =
  "Slår du på ett mejl om matchningar samtycker du också till att vi matchar nya annonser mot din profil, sparar dem som passar i Mina matchningar och visar dem under Notiser. Det fortsätter tills du stänger av bevakningen under Matchning. Då raderas listan direkt.";
const WATCH_ON = "Vi bevakar nya annonser åt dig. Du stänger av det under Matchning.";
const WATCH_IS_OFF = "Ändringen sparades inte, eftersom bevakningen är av. Läs texten överst och försök igen.";
const REPORT = "Rapporten";
const CADENCE = "Hur ofta";
const HINT = "Finns det något nytt kommer den varje natt eller natten till måndag.";
const SAVED = /^Sparat \d{2}:\d{2}$/;

/** What the page was read with. */
interface Stored {
  watch?: boolean;
  topDirect?: boolean;
  topInReport?: boolean;
  strongInReport?: boolean;
  goodInReport?: boolean;
  follow?: boolean;
  criterion?: boolean;
  cadence?: DigestCadence;
}

type MailKey = Exclude<keyof Stored, "watch" | "cadence">;

/** The six mails, in the card's order. `hint` is the switch's own line. */
const MAILS: ReadonlyArray<{ name: string; key: MailKey; mail: MailName; match: boolean; hint?: string }> = [
  { name: "Toppmatchningar direkt", key: "topDirect", mail: "topMatch", match: true, hint: "Ett mejl när en ny annons kommer in." },
  { name: "Toppmatchningar", key: "topInReport", mail: "topMatchInReport", match: true, hint: "Även de som mejlas direkt." },
  { name: "Starka matchningar", key: "strongInReport", mail: "strongMatchInReport", match: true },
  { name: "Bra matchningar", key: "goodInReport", mail: "goodMatchInReport", match: true },
  { name: "Företag du följer", key: "follow", mail: "followedCompany", match: false },
  { name: "Branschbevakningar", key: "criterion", mail: "criterionAds", match: false },
];
const MATCH_MAILS = MAILS.filter(({ match }) => match);
const IN_REPORT = MAILS.filter(({ key }) => key !== "topDirect");
const TOP = "Toppmatchningar direkt";
const STRONG = "Starka matchningar";
const GOOD = "Bra matchningar";
const FOLLOW = "Företag du följer";
const CRITERION = "Branschbevakningar";

/** What is stored once `key` is on: a match mail never stands without the watch (ADR 0217). */
function withMail(stored: Stored, key: MailKey): Stored {
  const match = MATCH_MAILS.some((mail) => mail.key === key);
  return { ...stored, [key]: true, watch: stored.watch === true || match };
}

function card(stored: Stored) {
  if (!stored.watch && MATCH_MAILS.some(({ key }) => stored[key]))
    throw new Error("No user has a mail about matches with the watch off.");
  return (
    <NotificationsSection
      watchOn={stored.watch ?? false}
      topDirect={stored.topDirect ?? false}
      topInReport={stored.topInReport ?? false}
      strongInReport={stored.strongInReport ?? false}
      goodInReport={stored.goodInReport ?? false}
      follow={stored.follow ?? false}
      criterion={stored.criterion ?? false}
      cadence={stored.cadence ?? "Weekly"}
    />
  );
}

/** Opens the page; `reread` is the page as the server renders it again after a write (`revalidatePath`). */
function renderCard(stored: Stored = {}) {
  const view = render(card(stored));
  return { ...view, reread: (next: Stored) => view.rerender(card(next)) };
}

const toggle = (name: string) => screen.getByRole("switch", { name });
const expectOn = (name: string, on: boolean) => expect(toggle(name)).toHaveAttribute("aria-checked", String(on));
const selector = () => screen.getByRole("radiogroup", { name: CADENCE });
const maybeSelector = () => screen.queryByRole("radiogroup", { name: CADENCE, hidden: true });
const radio = (name: string) => screen.getByRole("radio", { name });

/** The text about the watch at the top. It names Matchning as a link, so it is found by its whole text. */
function watchText(): string {
  const shown = [WATCH_OFF, WATCH_ON].filter(
    (text) => screen.queryByText((_content, element) => element?.tagName === "P" && element.textContent === text) !== null,
  );
  expect(shown).toHaveLength(1);
  return shown[0]!;
}

/** What describes a switch, under the text about the watch that is shown. */
function descriptionOf({ hint, match }: (typeof MAILS)[number], text: string): string {
  return [hint, CONSENT, match && text].filter(Boolean).join(" ");
}

/** The unit a control lives in: where its receipt or refusal must land (#1391). */
function unitOf(node: Element): HTMLElement {
  const unit = node.closest<HTMLElement>(".jp-settings-control");
  if (unit === null) throw new Error("The control has no unit.");
  return unit;
}

/** A promise the test settles by hand, so the pending state can be read. */
function held() {
  let settle!: (result: ActionResult) => void;
  const promise = new Promise<ActionResult>((resolve) => {
    settle = resolve;
  });
  return { promise, settle };
}

const NO = { success: false, error: "nej" } as const;

beforeEach(() => {
  for (const mock of [mailMock, watchMock, cadenceMock]) {
    mock.mockReset();
    mock.mockResolvedValue({ success: true });
  }
});

// Every set of saved values a user can have: 64 with the watch on, and with it off the two mails that need no watch.
const COMBINATIONS: ReadonlyArray<Required<Omit<Stored, "cadence">>> = Array.from({ length: 128 }, (_, n) => ({
  watch: (n & 1) !== 0,
  topDirect: (n & 2) !== 0,
  topInReport: (n & 4) !== 0,
  strongInReport: (n & 8) !== 0,
  goodInReport: (n & 16) !== 0,
  follow: (n & 32) !== 0,
  criterion: (n & 64) !== 0,
})).filter((stored) => stored.watch || !MATCH_MAILS.some(({ key }) => stored[key]));

describe("NotificationsSection — what renders at load", () => {
  it("meets a new account with all six switches off, in order, and no cadence", () => {
    renderCard();

    expect(screen.getByRole("heading", { level: 2, name: "E-postnotiser" })).toBeInTheDocument();
    expect(screen.getAllByRole("switch")).toEqual(MAILS.map(({ name }) => toggle(name)));
    for (const { name } of MAILS) expectOn(name, false);
    expect(maybeSelector()).not.toBeInTheDocument();
  });

  it.each(COMBINATIONS)(
    "watch $watch, top right away $topDirect, in the report: top $topInReport, strong $strongInReport, good $goodInReport, followed $follow, criterion $criterion",
    (stored) => {
      const { container } = renderCard(stored);
      const text = stored.watch ? WATCH_ON : WATCH_OFF;

      expect(watchText()).toBe(text);
      // None is hidden or locked by another, and none shows another's value.
      expect(screen.getAllByRole("switch")).toEqual(MAILS.map(({ name }) => toggle(name)));
      for (const mail of MAILS) {
        expectOn(mail.name, stored[mail.key]);
        expect(toggle(mail.name)).toBeEnabled();
        expect(toggle(mail.name)).not.toHaveAttribute("aria-disabled");
        expect(toggle(mail.name)).toHaveAccessibleDescription(descriptionOf(mail, text));
      }
      // The report alone has a cadence: the mail sent right away does not.
      expect(maybeSelector() !== null).toBe(IN_REPORT.some(({ key }) => stored[key]));
      expect(screen.queryAllByRole("button", { hidden: true })).toEqual([]);
      expect(screen.getByRole("link")).toHaveAttribute("href", "/mina-sidor");
      for (const node of container.querySelectorAll("[hidden], [aria-hidden='true'], [style]"))
        expect(node).toHaveClass("jp-togglerow__thumb");
    },
  );

  it("groups what the report contains, with how often it comes, under a heading and no switch of its own", () => {
    renderCard({ watch: true, strongInReport: true });

    const report = screen.getByRole("group", { name: REPORT });
    expect(screen.getByRole("heading", { level: 3, name: REPORT })).toBeInTheDocument();
    expect(report).toHaveAccessibleDescription("Nya annonser med titel och arbetsgivare, samlade i ett mejl.");
    expect(within(report).getAllByRole("switch")).toEqual(IN_REPORT.map(({ name }) => toggle(name)));
    expect(report).toContainElement(selector());
    expect(report).not.toContainElement(toggle(TOP));
  });
});

// Each text state, and what makes it. `grants`: whether a yes to a match mail given there also covers the watch.
const TEXT_STATES: ReadonlyArray<{ state: string; text: string; grants: boolean; open: () => void }> = [
  {
    state: "opened with the watch off",
    text: WATCH_OFF,
    grants: true,
    open: () => void renderCard(),
  },
  {
    state: "opened with the watch on",
    text: WATCH_ON,
    grants: false,
    open: () => void renderCard({ watch: true }),
  },
  {
    state: "opened with the watch off, and turned on since",
    text: WATCH_OFF,
    grants: true,
    open: () => renderCard().reread({ watch: true }),
  },
  {
    state: "opened with the watch on, and turned off elsewhere since",
    text: WATCH_OFF,
    grants: true,
    open: () => renderCard({ watch: true }).reread({}),
  },
  {
    state: "opened with the watch on, turned off elsewhere and on again",
    text: WATCH_ON,
    grants: false,
    open: () => {
      const { reread } = renderCard({ watch: true });
      reread({});
      reread({ watch: true });
    },
  },
];

describe.each(TEXT_STATES)("NotificationsSection — $state", ({ text, grants, open }) => {
  it("shows its text about the watch, and describes the four match mails with it and no other mail", () => {
    open();

    expect(watchText()).toBe(text);
    for (const mail of MAILS) expect(toggle(mail.name)).toHaveAccessibleDescription(descriptionOf(mail, text));
  });

  it.each(MAILS)("$name sends its own mail alone, and covers the watch only with a yes to a match mail", async ({ name, mail, match }) => {
    const user = userEvent.setup();
    open();

    await user.click(toggle(name));
    await waitFor(() => expectOn(name, true));
    await user.click(toggle(name));

    await waitFor(() => expect(mailMock).toHaveBeenCalledTimes(2));
    expect(mailMock.mock.calls).toStrictEqual([
      [{ mails: [mail], enabled: true, grantsWatch: match && grants }],
      [{ mails: [mail], enabled: false, grantsWatch: false }],
    ]);
    expect(watchMock).not.toHaveBeenCalled();
    expect(cadenceMock).not.toHaveBeenCalled();
  });
});

describe("NotificationsSection — the text about the watch during a visit", () => {
  it.each(MATCH_MAILS)("does not change under the press that turns $name on first, nor when it is saved", async ({ name, key }) => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    const { reread } = renderCard();

    await user.click(toggle(name));
    expect(watchText()).toBe(WATCH_OFF);
    await act(async () => {
      save.settle({ success: true });
      reread(withMail({}, key));
    });

    expect(watchText()).toBe(WATCH_OFF);
    expectOn(name, true);
    expect(within(unitOf(toggle(name))).getByText(SAVED)).toBeInTheDocument();
  });

  it("is the short one the next time the page is opened", () => {
    const { unmount, reread } = renderCard();
    reread(withMail({}, "strongInReport"));
    expect(watchText()).toBe(WATCH_OFF);

    unmount();
    renderCard(withMail({}, "strongInReport"));
    expect(watchText()).toBe(WATCH_ON);
  });

  it("the watch turned off elsewhere shows the match mails off, and leaves the other two and the cadence", () => {
    const others: Stored = { follow: true, criterion: true, cadence: "Daily" };
    const { reread } = renderCard({
      ...others, watch: true, topDirect: true, topInReport: true, strongInReport: true, goodInReport: true,
    });

    reread(others);

    for (const { name, match } of MAILS) expectOn(name, !match);
    expect(radio("Dagligen")).toHaveAttribute("aria-checked", "true");
    expect(watchText()).toBe(WATCH_OFF);
  });
});

// The page showed the watch as on, and another tab had turned it off: the API answers 409 and the page is read again.
describe("NotificationsSection — a yes refused because the watch is off", () => {
  it.each(MATCH_MAILS)("$name goes back, says why, and a new yes under the long text covers the watch", async ({ name, mail, key }) => {
    const first = held();
    mailMock.mockReturnValueOnce(first.promise);
    const user = userEvent.setup();
    const { reread } = renderCard({ watch: true });

    toggle(name).focus();
    await user.keyboard(" ");
    await act(async () => first.settle({ success: false, error: WATCH_IS_OFF, conflict: true }));
    reread({});

    expectOn(name, false);
    expect(within(unitOf(toggle(name))).getByRole("alert")).toHaveTextContent(WATCH_IS_OFF);
    expect(toggle(name)).toHaveAccessibleDescription(expect.stringContaining(`${WATCH_OFF} ${WATCH_IS_OFF}`));
    expect(toggle(name)).toHaveFocus();

    await user.keyboard(" ");
    reread(withMail({}, key));
    await waitFor(() => expectOn(name, true));
    expect(mailMock.mock.calls).toStrictEqual([
      [{ mails: [mail], enabled: true, grantsWatch: false }],
      [{ mails: [mail], enabled: true, grantsWatch: true }],
    ]);
    expect(screen.queryByText(WATCH_IS_OFF)).not.toBeInTheDocument();
  });
});

const BOTH_WAYS = MAILS.flatMap((mail) => [
  { ...mail, from: "off", opened: { watch: true } satisfies Stored, on: false },
  { ...mail, from: "on", opened: withMail({ watch: true }, mail.key), on: true },
]);

describe("NotificationsSection — one switch's write", () => {
  it.each(BOTH_WAYS)(
    "$name from $from: flips at once, is busy alone, keeps focus and puts the receipt under itself",
    async ({ name, opened, on }) => {
      const save = held();
      mailMock.mockReturnValue(save.promise);
      const user = userEvent.setup();
      renderCard(opened);
      const target = toggle(name);

      await user.click(target);
      await user.click(target);

      expect(mailMock).toHaveBeenCalledTimes(1);
      expectOn(name, !on);
      expect(target).toHaveAttribute("aria-disabled", "true");
      expect(target).toBeEnabled();
      expect(target).toHaveFocus();
      for (const other of screen.getAllByRole("switch").filter((candidate) => candidate !== target))
        expect(other).not.toHaveAttribute("aria-disabled");

      await act(async () => save.settle({ success: true }));
      expect(target).not.toHaveAttribute("aria-disabled");
      expect(target).toHaveFocus();
      expect(unitOf(screen.getByText(SAVED))).toBe(unitOf(target));
    },
  );

  // Art. 7(3): a change the server did not take must not look taken.
  it.each(BOTH_WAYS)("$name from $from: a refusal puts it back, and is told under it and in its description", async ({ name, opened, on, ...mail }) => {
    mailMock.mockResolvedValue(NO);
    const user = userEvent.setup();
    renderCard(opened);

    await user.click(toggle(name));

    const alert = await screen.findByRole("alert");
    expectOn(name, on);
    expect(alert).toHaveTextContent("nej");
    expect(unitOf(alert)).toBe(unitOf(toggle(name)));
    expect(toggle(name)).toHaveAccessibleDescription(`${descriptionOf({ name, ...mail }, WATCH_ON)} nej`);
    expect(screen.queryByText(SAVED)).not.toBeInTheDocument();
  });

  it("keeps another control's receipt while a new write is pending", async () => {
    const user = userEvent.setup();
    renderCard({ watch: true });
    await user.click(toggle(TOP));
    const receipt = await screen.findByText(SAVED);

    const save = held();
    mailMock.mockReturnValue(save.promise);
    await user.click(toggle(STRONG));

    expect(receipt).toHaveTextContent(SAVED);
    await act(async () => save.settle({ success: true }));
  });

  it("keeps a change that is being saved when the page is read again for another switch", async () => {
    const save = held();
    const user = userEvent.setup();
    const { reread } = renderCard({ watch: true });

    mailMock.mockReturnValueOnce(save.promise);
    await user.click(toggle(GOOD));
    await user.click(toggle(FOLLOW));
    reread({ watch: true, follow: true });

    expectOn(GOOD, true);
    await act(async () => save.settle({ success: true }));
    expectOn(GOOD, true);
  });

  // The watch was turned off on Matchning while a match mail's "off" was on its way: the refusal must not show it as on.
  it("goes back to what is stored now, not to what stood at the press", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    const { reread } = renderCard({ watch: true, strongInReport: true });

    await user.click(toggle(STRONG));
    reread({});
    await act(async () => save.settle(NO));

    expectOn(STRONG, false);
    expect(screen.getByRole("alert")).toHaveTextContent("nej");
  });
});

describe("NotificationsSection — how often the report comes", () => {
  it.each(IN_REPORT)("shows while $name alone is in the report, and goes with it", async ({ name, key }) => {
    const user = userEvent.setup();
    renderCard(withMail({ cadence: "Daily" }, key));
    expect(selector()).toHaveAccessibleDescription(HINT);

    await user.click(toggle(name));
    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    expect(toggle(name)).toHaveFocus();
    expect(await within(unitOf(toggle(name))).findByText(SAVED)).toBeInTheDocument();

    await user.click(toggle(name));
    await waitFor(() => expect(radio("Dagligen")).toHaveAttribute("aria-checked", "true"));
    expect(cadenceMock).not.toHaveBeenCalled();
  });

  it("does not show for the mail sent right away", async () => {
    const user = userEvent.setup();
    renderCard();

    await user.click(toggle(TOP));

    await screen.findByText(SAVED);
    expect(maybeSelector()).not.toBeInTheDocument();
  });

  it("goes again when the yes that showed it is refused", async () => {
    mailMock.mockResolvedValue(NO);
    const user = userEvent.setup();
    renderCard();

    await user.click(toggle(FOLLOW));

    await screen.findByRole("alert");
    expect(maybeSelector()).not.toBeInTheDocument();
  });

  it("sends exactly {cadence}, is busy alone, and puts the receipt under itself", async () => {
    const save = held();
    cadenceMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderCard({ follow: true });

    await user.click(radio("Dagligen"));

    expect(cadenceMock.mock.calls).toStrictEqual([[{ cadence: "Daily" }]]);
    expect(mailMock).not.toHaveBeenCalled();
    for (const option of within(selector()).getAllByRole("radio")) {
      expect(option).toHaveAttribute("aria-disabled", "true");
      expect(option).toBeEnabled();
    }
    expect(radio("Dagligen")).toHaveFocus();
    for (const { name } of MAILS) expect(toggle(name)).not.toHaveAttribute("aria-disabled");
    await act(async () => save.settle({ success: true }));
    expect(unitOf(screen.getByText(SAVED))).toBe(unitOf(selector()));
  });

  it("reverts a refused cadence, and adds the refusal to its description", async () => {
    cadenceMock.mockResolvedValue(NO);
    const user = userEvent.setup();
    renderCard({ follow: true });

    await user.click(radio("Dagligen"));

    const alert = await screen.findByRole("alert");
    expect(radio("Veckovis")).toHaveAttribute("aria-checked", "true");
    expect(unitOf(alert)).toBe(unitOf(selector()));
    expect(selector()).toHaveAccessibleDescription(`${HINT} nej`);
  });

  // Design M8.
  it.each([
    ["refusal", NO],
    ["receipt", { success: true } as const],
  ])("drops a %s that lands while it is hidden, then and after it returns", async (_kind, result) => {
    const save = held();
    cadenceMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderCard({ follow: true });

    await user.click(radio("Dagligen"));
    await user.click(toggle(FOLLOW));
    await waitFor(() => expect(maybeSelector()).not.toBeInTheDocument());
    await act(async () => save.settle(result));
    await user.click(toggle(FOLLOW));

    const unit = await waitFor(() => unitOf(selector()));
    expect(within(unit).queryByText("nej")).not.toBeInTheDocument();
    expect(within(unit).queryByText(SAVED)).not.toBeInTheDocument();
    expect(selector()).toHaveAccessibleDescription(HINT);
  });
});

// Design Blocker 3: focus never lands on <body>.
describe("NotificationsSection — focus", () => {
  it.each([
    ["saved", { success: true } as const],
    ["refused", NO],
  ])("returns from <body> to the switch once its write is %s", async (_outcome, result) => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderCard();

    await user.click(toggle(FOLLOW));
    document.documentElement.focus();
    expect(document.activeElement).toBe(document.body);
    await act(async () => save.settle(result));

    await waitFor(() => expect(toggle(FOLLOW)).toHaveFocus());
  });

  it("returns from <body> to the checked cadence option once its write settles", async () => {
    const save = held();
    cadenceMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderCard({ follow: true });

    await user.click(radio("Dagligen"));
    document.documentElement.focus();
    await act(async () => save.settle({ success: true }));

    await waitFor(() => expect(radio("Dagligen")).toHaveFocus());
  });

  it("goes to the switch whose refused yes takes the focused cadence away", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderCard();

    await user.click(toggle(CRITERION));
    const option = radio("Veckovis");
    option.focus();
    await act(async () => save.settle(NO));

    await waitFor(() => expect(option).not.toBeInTheDocument());
    await waitFor(() => expect(toggle(CRITERION)).toHaveFocus());
  });

  it("ends on the switch operated last when two writes overlap", async () => {
    const first = held();
    const second = held();
    mailMock.mockReturnValueOnce(first.promise).mockReturnValueOnce(second.promise);
    const user = userEvent.setup();
    renderCard();

    await user.click(toggle(STRONG));
    document.documentElement.focus();
    await user.click(toggle(FOLLOW));
    document.documentElement.focus();
    await act(async () => first.settle({ success: true }));
    await act(async () => second.settle({ success: true }));

    await waitFor(() => expect(toggle(FOLLOW)).toHaveFocus());
  });

  it("is left alone when the user has moved on", async () => {
    const save = held();
    mailMock.mockReturnValue(save.promise);
    const user = userEvent.setup();
    renderCard({ watch: true });

    await user.click(toggle(FOLLOW));
    toggle(TOP).focus();
    await act(async () => save.settle({ success: true }));

    expect(toggle(TOP)).toHaveFocus();
  });
});
