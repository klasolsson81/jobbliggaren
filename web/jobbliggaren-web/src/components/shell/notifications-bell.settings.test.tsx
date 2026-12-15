import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, fireEvent, render, screen, within } from "@testing-library/react";
import type { ActionResult } from "@/lib/actions/_action-result";
import type { NotificationFeed, NotificationFeedSettings } from "@/lib/dto/notification-feed";
import { NOTIFICATION_FEED_POLL_MS } from "@/lib/hooks/use-notification-feed";

// #2402: the bell's own settings view (F1, F2, F3, F4) and its off states (F5). The view sets what reaches the bell,
// where the bell is: "Visa notiser", the group "Notiser om" with one switch per type, then "Bara Toppmatch". Every switch
// is a delivery choice, never a consent, and nothing in the view speaks of the consent (security V35, V36).

const actions = vi.hoisted(() => ({
  feed: vi.fn(),
  nonTop: vi.fn(),
  matches: vi.fn(),
  followed: vi.fn(),
  criterion: vi.fn(),
  dismissAll: vi.fn(),
  markAll: vi.fn(),
  markRead: vi.fn(),
  dismiss: vi.fn(),
}));
vi.mock("@/lib/actions/notification-feed", () => ({
  updateNotificationFeedAction: actions.feed,
  updateNotificationFeedNonTopMatchesAction: actions.nonTop,
  dismissAllNotificationsAction: actions.dismissAll,
  markAllNotificationsReadAction: actions.markAll,
  markNotificationReadAction: actions.markRead,
  dismissNotificationAction: actions.dismiss,
}));
vi.mock("@/lib/actions/me", () => ({
  updateNotificationFeedMatchesAction: actions.matches,
  updateNotificationFeedFollowedAdsAction: actions.followed,
  updateNotificationFeedCriterionAdsAction: actions.criterion,
}));
import { NotificationFeedProvider } from "./notification-feed-provider";
import { NotificationsBell } from "./notifications-bell";

const NOW = new Date("2026-10-11T10:00:00Z");
const TOKEN = "2026-10-11T07:14:03.123456+00:00";

const MASTER = "Visa notiser";
const MATCHES = "Notiser om Matchningar";
const FOLLOWED = "Notiser om Bevakade företag";
const CRITERION = "Notiser om Branschbevakningar";
const TOP_ONLY = "Bara Toppmatch";
const GEAR = "Inställningar för notiser";

const ON: NotificationFeedSettings = {
  enabled: true,
  matches: true,
  nonTopMatches: true,
  followedCompanyAds: true,
  companyWatchCriterionAds: true,
};

function feed(settings: NotificationFeedSettings = ON, unread = 1): NotificationFeed {
  return {
    items: [
      {
        kind: "Match",
        jobAdId: "00000000-0000-4000-8000-000000000001",
        title: "Utvecklare",
        companyName: "Match AB",
        occurredAt: TOKEN,
        isUnread: unread > 0,
        grade: "Top",
      },
    ],
    sources: [{ kind: "Match", unreadCount: unread, acknowledgedThrough: TOKEN }],
    settings,
  };
}

/** The answer of a bell that is off: the API lists nothing then. */
function offFeed(settings: NotificationFeedSettings): NotificationFeed {
  return { items: [], sources: [], settings };
}

const ok = (body: NotificationFeed) => Promise.resolve(Response.json(body));
let fetchMock: ReturnType<typeof vi.fn>;

async function settle() {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(0);
  });
}

async function renderBell(first: NotificationFeed = feed()) {
  fetchMock.mockReturnValue(ok(first));
  render(
    <NotificationFeedProvider>
      <NotificationsBell />
    </NotificationFeedProvider>,
  );
  await settle();
}

function trigger() {
  return screen.getByRole("button", { name: /^Notiser/ });
}

function openPanel() {
  fireEvent.click(trigger());
  return screen.getByRole("dialog", { name: "Notiser" });
}

function openSettings() {
  const dialog = openPanel();
  fireEvent.click(within(dialog).getByRole("button", { name: GEAR }));
  return screen.getByRole("dialog", { name: "Notiser" });
}

function toggle(name: string) {
  return screen.getByRole("switch", { name });
}

function maybeToggle(name: string) {
  return screen.queryByRole("switch", { name });
}

function held() {
  let settle!: (result: ActionResult) => void;
  const promise = new Promise<ActionResult>((resolve) => {
    settle = resolve;
  });
  return { promise, settle };
}

beforeEach(() => {
  vi.useFakeTimers();
  vi.setSystemTime(NOW);
  fetchMock = vi.fn();
  global.fetch = fetchMock as unknown as typeof fetch;
  for (const action of Object.values(actions)) {
    action.mockReset();
    action.mockResolvedValue({ success: true });
  }
  Object.defineProperty(document, "hidden", { configurable: true, value: false });
});

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe("the gear (F1)", () => {
  it("sits right of the heading, named and titled, once an answer carries the settings", async () => {
    await renderBell();
    const dialog = openPanel();

    const gear = within(dialog).getByRole("button", { name: GEAR });
    expect(gear).toHaveAttribute("title", GEAR);
    expect(gear.closest(".jp-notif__titlerow")).toContainElement(
      within(dialog).getByText("Notiser", { selector: ".jp-notif__title" }),
    );
  });

  it("is not there before the first answer", async () => {
    fetchMock.mockReturnValue(new Promise(() => {}));
    render(
      <NotificationFeedProvider>
        <NotificationsBell />
      </NotificationFeedProvider>,
    );
    await settle();

    expect(within(openPanel()).queryByRole("button", { name: GEAR })).toBeNull();
  });

  // ADR 0175 D9's reason: an API that does not send the settings yet gives today's bell, without the gear.
  it("is not there when the answer carries no settings, and the bell is today's", async () => {
    const { items, sources } = feed();
    await renderBell({ items, sources });
    const dialog = openPanel();

    expect(within(dialog).queryByRole("button", { name: GEAR })).toBeNull();
    expect(within(dialog).getByRole("link", { name: "Utvecklare" })).toBeInTheDocument();
    expect(trigger()).toHaveAccessibleName("Notiser, 1 oläst");
  });

  it("puts Markera alla som lästa before Rensa alla in one row under the count", async () => {
    await renderBell();
    const dialog = openPanel();

    const row = dialog.querySelector(".jp-notif__actions");
    expect(row).not.toBeNull();
    expect(within(row as HTMLElement).getAllByRole("button").map((b) => b.textContent)).toEqual([
      "Markera alla som lästa",
      "Rensa alla",
    ]);
  });
});

describe("the settings view (F2)", () => {
  it("opens on the gear with focus on its heading, in the same dialog, and Tillbaka gives focus back to the gear", async () => {
    await renderBell();
    const dialog = openSettings();

    expect(within(dialog).getByText("Inställningar")).toHaveFocus();
    expect(within(dialog).queryByRole("link", { name: "Utvecklare" })).toBeNull();

    fireEvent.click(within(dialog).getByRole("button", { name: "Tillbaka" }));

    expect(within(dialog).getByRole("button", { name: GEAR })).toHaveFocus();
    expect(within(dialog).getByRole("link", { name: "Utvecklare" })).toBeInTheDocument();
  });

  it("always opens the panel in the list view", async () => {
    await renderBell();
    openSettings();
    fireEvent.click(trigger());
    expect(screen.queryByRole("dialog")).toBeNull();

    const dialog = openPanel();
    expect(within(dialog).queryByRole("switch")).toBeNull();
    expect(within(dialog).getByRole("link", { name: "Utvecklare" })).toBeInTheDocument();
  });

  it("orders Visa notiser, the group Notiser om with its three types, then Bara Toppmatch", async () => {
    await renderBell(feed({ ...ON, nonTopMatches: false, companyWatchCriterionAds: false }));
    const dialog = openSettings();

    const group = within(dialog).getByRole("group", { name: "Notiser om" });
    expect(within(group).getAllByRole("switch").map((s) => [s.getAttribute("aria-checked")])).toEqual([
      ["true"],
      ["true"],
      ["false"],
    ]);
    expect(within(dialog).getAllByRole("switch")).toEqual([
      toggle(MASTER),
      toggle(MATCHES),
      toggle(FOLLOWED),
      toggle(CRITERION),
      toggle(TOP_ONLY),
    ]);
    expect(toggle(TOP_ONLY)).toHaveAttribute("aria-checked", "true");
    expect(toggle(TOP_ONLY)).toHaveAccessibleDescription("Notiser om Bra match och Stark match visas inte.");
  });

  // V35, V36: without the consent the view shows neither switch, and nothing anywhere names the consent.
  it("shows neither Matchningar nor Bara Toppmatch while matching is off, and no word about why", async () => {
    await renderBell(feed({ ...ON, matches: null, nonTopMatches: null }));
    const dialog = openSettings();

    expect(maybeToggle(MATCHES)).toBeNull();
    expect(maybeToggle(TOP_ONLY)).toBeNull();
    expect(within(dialog).queryByRole("link")).toBeNull();
    expect(dialog).not.toHaveTextContent(/samtyck|Matcha|Matchning\b|Matchningar/);
  });

  it.each([
    ["the view", { ...ON }],
    ["the view without matching", { ...ON, matches: null, nonTopMatches: null }],
  ])("names no consent and never the verb Matcha in %s", async (_name, settings) => {
    await renderBell(feed(settings));
    const dialog = openSettings();

    expect(dialog).not.toHaveTextContent(/samtyck/i);
    expect(dialog).not.toHaveTextContent(/Matcha\b/);
    expect(dialog).not.toHaveTextContent(/Matchning\b/);
  });

  it("hides Bara Toppmatch while Matchningar is off", async () => {
    await renderBell(feed({ ...ON, matches: false }));
    openSettings();

    expect(toggle(MATCHES)).toHaveAttribute("aria-checked", "false");
    expect(maybeToggle(TOP_ONLY)).toBeNull();
  });

  it("unmounts the group and Bara Toppmatch with Visa notiser off, and brings them back with their values", async () => {
    await renderBell(feed({ ...ON, nonTopMatches: false, followedCompanyAds: false }));
    const dialog = openSettings();

    fireEvent.click(toggle(MASTER));
    await settle();
    expect(actions.feed).toHaveBeenCalledExactlyOnceWith({ enabled: false });
    expect(within(dialog).queryByRole("group")).toBeNull();
    expect(maybeToggle(TOP_ONLY)).toBeNull();
    // A switch never changes the view (WCAG 3.2.2).
    expect(within(dialog).getByText("Inställningar")).toBeInTheDocument();

    fireEvent.click(toggle(MASTER));
    await settle();
    expect(toggle(FOLLOWED)).toHaveAttribute("aria-checked", "false");
    expect(toggle(TOP_ONLY)).toHaveAttribute("aria-checked", "true");
    for (const other of [actions.matches, actions.followed, actions.criterion, actions.nonTop]) {
      expect(other).not.toHaveBeenCalled();
    }
  });

  it.each([
    [MASTER, "feed", true],
    [MATCHES, "matches", true],
    [FOLLOWED, "followed", true],
    [CRITERION, "criterion", true],
  ] as const)("%s sends exactly its own {enabled} through its own action", async (name, key, initial) => {
    await renderBell();
    openSettings();

    fireEvent.click(toggle(name));
    await settle();

    expect(actions[key]).toHaveBeenCalledExactlyOnceWith({ enabled: !initial });
    for (const [other, action] of Object.entries(actions)) {
      if (other !== key) expect(action).not.toHaveBeenCalled();
    }
  });

  // Checked means only Toppmatch reaches the bell, so the write says Bra match and Stark match do not.
  it.each([
    [true, false],
    [false, true],
  ])("Bara Toppmatch with nonTopMatches %s sends {enabled: %s}", async (nonTopMatches, sent) => {
    await renderBell(feed({ ...ON, nonTopMatches }));
    openSettings();

    expect(toggle(TOP_ONLY)).toHaveAttribute("aria-checked", String(!nonTopMatches));
    fireEvent.click(toggle(TOP_ONLY));
    await settle();

    expect(actions.nonTop).toHaveBeenCalledExactlyOnceWith({ enabled: sent });
    expect(toggle(TOP_ONLY)).toHaveAttribute("aria-checked", String(nonTopMatches));
  });
});

describe("a switch while it saves (F3)", () => {
  it("is aria-disabled and never disabled, keeps focus and takes no second write", async () => {
    const save = held();
    actions.followed.mockReturnValue(save.promise);
    await renderBell();
    openSettings();

    const followed = toggle(FOLLOWED);
    followed.focus();
    fireEvent.click(followed);
    await settle();
    expect(followed).toHaveAttribute("aria-checked", "false");
    expect(followed).toHaveAttribute("aria-disabled", "true");
    expect(followed).not.toBeDisabled();
    expect(followed).toHaveFocus();

    fireEvent.click(followed);
    await settle();
    expect(actions.followed).toHaveBeenCalledTimes(1);
    // Every other switch stays free.
    expect(toggle(CRITERION)).not.toHaveAttribute("aria-disabled");

    await act(async () => save.settle({ success: true }));
    expect(followed).not.toHaveAttribute("aria-disabled");
    expect(followed).toHaveFocus();
  });
});

describe("saves (F4)", () => {
  it("confirms a save once, in a polite region of the view's own", async () => {
    await renderBell();
    const dialog = openSettings();
    const receipt = within(dialog).getByRole("status");
    expect(receipt).toHaveTextContent("");

    fireEvent.click(toggle(CRITERION));
    await settle();

    expect(receipt).toHaveTextContent("Sparat.");
    expect(receipt).toHaveClass("sr-only");
  });

  it("puts a refused value back and says so under its switch, in the bell's notice form", async () => {
    actions.matches.mockResolvedValue({ success: false, error: "För många försök. Vänta en stund och försök igen." });
    await renderBell();
    const dialog = openSettings();

    fireEvent.click(toggle(MATCHES));
    await settle();

    expect(toggle(MATCHES)).toHaveAttribute("aria-checked", "true");
    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent("För många försök. Vänta en stund och försök igen.");
    expect(alert).toHaveClass("jp-notif__notice");
    expect(toggle(MATCHES)).toHaveAccessibleDescription("För många försök. Vänta en stund och försök igen.");
    expect(alert.closest(".jp-notif__setting")).toContainElement(toggle(MATCHES));
    expect(within(dialog).getByRole("status")).toHaveTextContent("");
  });

  it("never lets a poll overwrite the values while the view is open", async () => {
    await renderBell();
    openSettings();
    fireEvent.click(toggle(FOLLOWED));
    await settle();
    expect(toggle(FOLLOWED)).toHaveAttribute("aria-checked", "false");

    // The poll brings values other than the view's: the user's own and the ones the view opened with stand.
    fetchMock.mockReturnValue(ok(feed({ ...ON, followedCompanyAds: true, companyWatchCriterionAds: false })));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(NOTIFICATION_FEED_POLL_MS);
    });

    expect(toggle(FOLLOWED)).toHaveAttribute("aria-checked", "false");
    expect(toggle(CRITERION)).toHaveAttribute("aria-checked", "true");
  });

  it("reads the feed again once when the view is left after a save, and not at all when nothing was saved", async () => {
    await renderBell();
    let dialog = openSettings();
    const reads = fetchMock.mock.calls.length;
    fireEvent.click(within(dialog).getByRole("button", { name: "Tillbaka" }));
    await settle();
    expect(fetchMock.mock.calls.length).toBe(reads);

    fireEvent.click(within(dialog).getByRole("button", { name: GEAR }));
    fireEvent.click(toggle(CRITERION));
    fireEvent.click(toggle(FOLLOWED));
    await settle();
    expect(fetchMock.mock.calls.length).toBe(reads);

    fireEvent.click(within(dialog).getByRole("button", { name: "Tillbaka" }));
    await settle();
    expect(fetchMock.mock.calls.length).toBe(reads + 1);

    dialog = screen.getByRole("dialog", { name: "Notiser" });
    fireEvent.click(within(dialog).getByRole("button", { name: GEAR }));
    fireEvent.click(within(dialog).getByRole("button", { name: "Tillbaka" }));
    await settle();
    expect(fetchMock.mock.calls.length).toBe(reads + 1);
  });

  it.each([
    ["Escape", () => fireEvent.keyDown(document, { key: "Escape" })],
    ["the bell", () => fireEvent.click(trigger())],
    ["a click outside", () => fireEvent.mouseDown(document.body)],
  ])("reads the feed again once when the panel closes by %s after a save", async (_way, close) => {
    await renderBell();
    openSettings();
    fireEvent.click(toggle(CRITERION));
    await settle();
    const reads = fetchMock.mock.calls.length;

    close();
    await settle();

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(fetchMock.mock.calls.length).toBe(reads + 1);
  });

  it("reads the feed again once when a save the panel was closed on is confirmed afterwards", async () => {
    const save = held();
    actions.criterion.mockReturnValue(save.promise);
    await renderBell();
    openSettings();
    fireEvent.click(toggle(CRITERION));
    await settle();
    const reads = fetchMock.mock.calls.length;

    fireEvent.keyDown(document, { key: "Escape" });
    await settle();
    expect(fetchMock.mock.calls.length).toBe(reads);

    await act(async () => save.settle({ success: true }));
    await settle();
    expect(fetchMock.mock.calls.length).toBe(reads + 1);
  });

  // A setting changes what counts, so the number the next read brings is not news.
  it("announces no increase that a saved setting brought", async () => {
    await renderBell(feed({ ...ON, followedCompanyAds: false }, 1));
    const live = screen.getAllByRole("status")[0]!;
    const dialog = openSettings();
    fireEvent.click(toggle(FOLLOWED));
    await settle();

    fetchMock.mockReturnValue(ok(feed(ON, 5)));
    fireEvent.click(within(dialog).getByRole("button", { name: "Tillbaka" }));
    await settle();
    expect(trigger()).toHaveAccessibleName("Notiser, 5 olästa");
    expect(live).toHaveTextContent("");

    // The read the setting brought is the new baseline: a later increase is news again.
    fetchMock.mockReturnValue(ok(feed(ON, 6)));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(NOTIFICATION_FEED_POLL_MS);
    });
    expect(live).toHaveTextContent("Du har 6 olästa notiser.");
  });
});

describe("the off states (F5)", () => {
  it("Visa notiser off: BellOff, no badge, and a panel that says so with no count and no actions", async () => {
    await renderBell({ ...feed(), settings: { ...ON, enabled: false } });

    expect(trigger()).toHaveAccessibleName("Notiser, avstängda");
    expect(trigger().querySelector(".lucide-bell-off")).not.toBeNull();
    expect(document.querySelector(".jp-notif-badge")).toBeNull();

    const dialog = openPanel();
    expect(within(dialog).getByText("Notiserna är avstängda.")).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: GEAR })).toBeInTheDocument();
    expect(dialog.querySelector(".jp-notif__count")).toBeNull();
    expect(dialog.querySelector(".jp-notif__actions")).toBeNull();
    expect(within(dialog).queryByRole("link")).toBeNull();
  });

  it.each([
    ["every type off", { ...ON, matches: false, followedCompanyAds: false, companyWatchCriterionAds: false }],
    ["every type the user can reach off", { ...ON, matches: null, nonTopMatches: null, followedCompanyAds: false, companyWatchCriterionAds: false }],
  ])("%s: BellOff and its own line", async (_name, settings) => {
    await renderBell(offFeed(settings));

    expect(trigger()).toHaveAccessibleName("Notiser, avstängda");
    expect(trigger().querySelector(".lucide-bell-off")).not.toBeNull();
    const dialog = openPanel();
    expect(within(dialog).getByText("Alla typer av notiser är avstängda.")).toBeInTheDocument();
    expect(dialog.querySelector(".jp-notif__actions")).toBeNull();
  });

  it("a user without matching with one other type on is not off", async () => {
    await renderBell(feed({ ...ON, matches: null, nonTopMatches: null, followedCompanyAds: false }));

    expect(trigger().querySelector(".lucide-bell-off")).toBeNull();
    expect(trigger()).toHaveAccessibleName("Notiser, 1 oläst");
  });

  it("keeps polling while off", async () => {
    await renderBell(offFeed({ ...ON, enabled: false }));
    const reads = fetchMock.mock.calls.length;

    await act(async () => {
      await vi.advanceTimersByTimeAsync(NOTIFICATION_FEED_POLL_MS);
    });

    expect(fetchMock.mock.calls.length).toBe(reads + 1);
  });

  it("goes off once Visa notiser is saved off and the view is left", async () => {
    await renderBell();
    const dialog = openSettings();
    fireEvent.click(toggle(MASTER));
    await settle();

    fetchMock.mockReturnValue(ok(offFeed({ ...ON, enabled: false })));
    fireEvent.click(within(dialog).getByRole("button", { name: "Tillbaka" }));
    await settle();

    expect(within(dialog).getByText("Notiserna är avstängda.")).toBeInTheDocument();
    expect(trigger()).toHaveAccessibleName("Notiser, avstängda");
  });
});
