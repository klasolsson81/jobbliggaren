import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, fireEvent, render, screen, within } from "@testing-library/react";
import type { ActionResult } from "@/lib/actions/_action-result";
import type { NotificationFeed } from "@/lib/dto/notification-feed";
import { NOTIFICATION_FEED_POLL_MS } from "@/lib/hooks/use-notification-feed";

// #2402, F6: "Rensa alla" takes every notification the bell lists out of the bell, after an inline confirm that replaces
// the action row while the list stays in view. The confirm button's click is the only thing that sends (security V39).
// Nothing is deleted, and nothing in the copy says so (V44).

const actions = vi.hoisted(() => ({
  dismissAll: vi.fn(),
  markAll: vi.fn(),
  markRead: vi.fn(),
  dismiss: vi.fn(),
}));
vi.mock("@/lib/actions/notification-feed", () => ({
  dismissAllNotificationsAction: actions.dismissAll,
  markAllNotificationsReadAction: actions.markAll,
  markNotificationReadAction: actions.markRead,
  dismissNotificationAction: actions.dismiss,
  updateNotificationFeedAction: vi.fn(),
  updateNotificationFeedNonTopMatchesAction: vi.fn(),
}));
vi.mock("@/lib/actions/me", () => ({
  updateNotificationFeedMatchesAction: vi.fn(),
  updateNotificationFeedFollowedAdsAction: vi.fn(),
  updateNotificationFeedCriterionAdsAction: vi.fn(),
}));
import { NotificationFeedProvider } from "./notification-feed-provider";
import { NotificationsBell } from "./notifications-bell";

const NOW = new Date("2026-10-11T10:00:00Z");
const MATCH_TOKEN = "2026-10-11T07:14:03.123456+00:00";
const SETTINGS = {
  enabled: true,
  matches: true,
  nonTopMatches: true,
  followedCompanyAds: true,
  companyWatchCriterionAds: true,
} as const;

const QUESTION = "Rensa alla notiser?";
const CONSEQUENCE = "De tas bort här och kan inte tas tillbaka. Annonserna och matchningarna påverkas inte.";
const FAILED = "Alla notiser kunde inte tas bort. Försök igen.";
const TOO_MANY = "För många försök. Vänta en stund och försök igen.";

/** Match with a token, FollowedCompanyAd and CompanyWatchCriterionAd without one; both rows read, so only the clear shows. */
function listed(unread = false): NotificationFeed {
  return {
    items: [
      {
        kind: "Match",
        jobAdId: "00000000-0000-4000-8000-000000000001",
        title: "Utvecklare",
        companyName: "Match AB",
        occurredAt: MATCH_TOKEN,
        isUnread: unread,
        grade: "Top",
      },
      {
        kind: "FollowedCompanyAd",
        jobAdId: "00000000-0000-4000-8000-000000000002",
        title: "Testare",
        companyName: "Följt AB",
        occurredAt: "2026-10-10T15:32:00+00:00",
        isUnread: false,
        grade: null,
      },
    ],
    sources: [
      { kind: "Match", unreadCount: unread ? 1 : 0, acknowledgedThrough: MATCH_TOKEN },
      { kind: "FollowedCompanyAd", unreadCount: 0, acknowledgedThrough: null },
      { kind: "CompanyWatchCriterionAd", unreadCount: 0, acknowledgedThrough: null },
    ],
    settings: SETTINGS,
  };
}

const cleared: NotificationFeed = {
  items: [],
  sources: [
    { kind: "Match", unreadCount: 0, acknowledgedThrough: null },
    { kind: "FollowedCompanyAd", unreadCount: 0, acknowledgedThrough: null },
    { kind: "CompanyWatchCriterionAd", unreadCount: 0, acknowledgedThrough: null },
  ],
  settings: SETTINGS,
};

const ok = (body: NotificationFeed) => Promise.resolve(Response.json(body));
let fetchMock: ReturnType<typeof vi.fn>;

async function settle() {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(0);
  });
}

async function renderBell(first: NotificationFeed = listed()) {
  fetchMock.mockReturnValue(ok(first));
  render(
    <NotificationFeedProvider>
      <NotificationsBell />
    </NotificationFeedProvider>,
  );
  await settle();
}

function openPanel() {
  fireEvent.click(screen.getByRole("button", { name: /^Notiser/ }));
  return screen.getByRole("dialog", { name: "Notiser" });
}

function clearTrigger(dialog: HTMLElement) {
  const row = dialog.querySelector<HTMLElement>(".jp-notif__head > .jp-notif__actions");
  if (row === null) throw new Error("No action row.");
  return within(row).getByRole("button", { name: "Rensa alla" });
}

function confirmGroup(dialog: HTMLElement) {
  return within(dialog).getByRole("group", { name: QUESTION });
}

function confirmButton(dialog: HTMLElement) {
  return within(confirmGroup(dialog)).getByRole("button", { name: /^(Rensa alla|Rensar…)$/ });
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

describe("where Rensa alla shows", () => {
  it("shows with read rows alone, without Markera alla som lästa", async () => {
    await renderBell(listed(false));
    const dialog = openPanel();

    expect(clearTrigger(dialog)).toBeInTheDocument();
    expect(within(dialog).queryByRole("button", { name: "Markera alla som lästa" })).toBeNull();
  });

  it("never shows with an empty list, before the first answer, or after a failed one", async () => {
    await renderBell(cleared);
    expect(within(openPanel()).queryByRole("button", { name: "Rensa alla" })).toBeNull();
  });

  it.each([
    ["loading", () => new Promise<Response>(() => {})],
    ["failed", () => Promise.resolve(new Response(null, { status: 502 }))],
  ])("never shows while %s", async (_state, answer) => {
    fetchMock.mockImplementation(answer);
    render(
      <NotificationFeedProvider>
        <NotificationsBell />
      </NotificationFeedProvider>,
    );
    await settle();

    expect(within(openPanel()).queryByRole("button", { name: "Rensa alla" })).toBeNull();
  });
});

describe("the confirm", () => {
  it("replaces the action row with the question, which takes focus, while the list stays in view", async () => {
    await renderBell(listed(true));
    const dialog = openPanel();

    fireEvent.click(clearTrigger(dialog));

    const group = confirmGroup(dialog);
    expect(within(group).getByText(QUESTION)).toHaveFocus();
    expect(group).toHaveAccessibleDescription(CONSEQUENCE);
    expect(confirmButton(dialog)).toHaveAccessibleDescription(CONSEQUENCE);
    expect(confirmButton(dialog)).toHaveClass("jp-btn--danger");
    expect(within(group).getByRole("button", { name: "Avbryt" })).toBeInTheDocument();
    expect(dialog.querySelector(".jp-notif__head > .jp-notif__actions")).toBeNull();
    expect(within(dialog).queryByRole("button", { name: "Markera alla som lästa" })).toBeNull();
    expect(within(dialog).getByRole("link", { name: "Utvecklare" })).toBeInTheDocument();
    // V44: nothing says anything is deleted.
    expect(dialog).not.toHaveTextContent(/radera|permanent/i);
    // V39: opening the confirm sends nothing.
    expect(actions.dismissAll).not.toHaveBeenCalled();
  });

  it.each([
    ["Avbryt", (dialog: HTMLElement) => fireEvent.click(within(confirmGroup(dialog)).getByRole("button", { name: "Avbryt" }))],
    ["Escape", (dialog: HTMLElement) => fireEvent.keyDown(within(dialog).getByText(QUESTION), { key: "Escape" })],
  ])("%s closes the confirm, keeps the panel open and gives focus back to Rensa alla, sending nothing", async (_way, cancel) => {
    await renderBell();
    const dialog = openPanel();
    fireEvent.click(clearTrigger(dialog));

    cancel(dialog);
    await settle();

    expect(screen.getByRole("dialog", { name: "Notiser" })).toBe(dialog);
    expect(within(dialog).queryByRole("group", { name: QUESTION })).toBeNull();
    expect(clearTrigger(dialog)).toHaveFocus();
    expect(actions.dismissAll).not.toHaveBeenCalled();
  });

  it("a second Escape, with the confirm closed, closes the panel", async () => {
    await renderBell();
    const dialog = openPanel();
    fireEvent.click(clearTrigger(dialog));
    fireEvent.keyDown(within(dialog).getByText(QUESTION), { key: "Escape" });
    await settle();

    fireEvent.keyDown(clearTrigger(dialog), { key: "Escape" });

    expect(screen.queryByRole("dialog")).toBeNull();
  });

  // V39: no render, effect, timer, key or poll sends; only the confirm button's click.
  it("sends nothing on a key, a poll or time passing, and once on the confirm button's click", async () => {
    await renderBell();
    const dialog = openPanel();
    fireEvent.click(clearTrigger(dialog));
    fireEvent.keyDown(confirmButton(dialog), { key: "Enter" });
    fireEvent.keyDown(confirmButton(dialog), { key: " " });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(NOTIFICATION_FEED_POLL_MS);
    });
    expect(actions.dismissAll).not.toHaveBeenCalled();

    fireEvent.click(confirmButton(dialog));
    await settle();

    expect(actions.dismissAll).toHaveBeenCalledTimes(1);
  });
});

describe("clearing", () => {
  it("sends one bound per listed source, its token or null", async () => {
    await renderBell();
    const dialog = openPanel();
    fireEvent.click(clearTrigger(dialog));
    fireEvent.click(confirmButton(dialog));
    await settle();

    expect(actions.dismissAll).toHaveBeenCalledExactlyOnceWith({
      match: MATCH_TOKEN,
      followedCompanyAd: null,
      companyWatchCriterionAd: null,
    });
  });

  it("keeps Rensar… and the rows until the new state has been read, and takes no second click", async () => {
    const clear = held();
    actions.dismissAll.mockReturnValue(clear.promise);
    await renderBell();
    const dialog = openPanel();
    fireEvent.click(clearTrigger(dialog));
    const button = confirmButton(dialog);
    const restWidthHolder = button.querySelector(".jp-notif__swap");

    fireEvent.click(button);
    await settle();
    expect(button).toHaveAccessibleName("Rensar…");
    expect(button).toHaveAttribute("aria-disabled", "true");
    // The width is kept: the label not shown holds its place, hidden from the accessibility tree.
    expect(button.querySelector(".jp-notif__swap [aria-hidden='true']")).toHaveTextContent("Rensa alla");
    expect(button.querySelector(".jp-notif__swap")).toBe(restWidthHolder);
    expect(within(confirmGroup(dialog)).getByRole("button", { name: "Avbryt" })).toHaveAttribute("aria-disabled", "true");
    fireEvent.click(button);
    expect(actions.dismissAll).toHaveBeenCalledTimes(1);

    const reread = new Promise<Response>(() => {});
    fetchMock.mockReturnValue(reread);
    await act(async () => clear.settle({ success: true }));
    expect(button).toHaveAccessibleName("Rensar…");
    expect(within(dialog).getByRole("link", { name: "Utvecklare" })).toBeInTheDocument();
  });

  it("moves focus to the heading before the rows go, then says the notifications are removed", async () => {
    await renderBell();
    const dialog = openPanel();
    fireEvent.click(clearTrigger(dialog));
    fetchMock.mockReturnValue(ok(cleared));

    fireEvent.click(confirmButton(dialog));
    await settle();

    expect(within(dialog).getByText("Notiser", { selector: ".jp-notif__title" })).toHaveFocus();
    expect(within(dialog).getByText("Du har inga notiser.")).toBeInTheDocument();
    expect(within(dialog).queryByRole("group", { name: QUESTION })).toBeNull();
    expect(within(dialog).queryByRole("button", { name: "Rensa alla" })).toBeNull();
    const regions = screen.getAllByRole("status");
    expect(regions.some((region) => region.textContent === "Notiserna är borttagna.")).toBe(true);
  });

  it.each([
    ["a failure", FAILED],
    ["a 429", TOO_MANY],
  ])("after %s, reads again, says so as an alert and gives focus to Rensa alla", async (_case, error) => {
    actions.dismissAll.mockResolvedValue({ success: false, error });
    await renderBell();
    const dialog = openPanel();
    fireEvent.click(clearTrigger(dialog));
    const reads = fetchMock.mock.calls.length;

    fireEvent.click(confirmButton(dialog));
    await settle();

    expect(fetchMock.mock.calls.length).toBe(reads + 1);
    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(error);
    expect(alert).toHaveClass("jp-notif__notice");
    expect(clearTrigger(dialog)).toHaveFocus();
    expect(within(dialog).queryByRole("group", { name: QUESTION })).toBeNull();
  });

  it("forgets an open confirm and a failed clear when the panel closes", async () => {
    actions.dismissAll.mockResolvedValue({ success: false, error: FAILED });
    await renderBell();
    let dialog = openPanel();
    fireEvent.click(clearTrigger(dialog));
    fireEvent.click(confirmButton(dialog));
    await settle();
    fireEvent.click(clearTrigger(dialog));

    fireEvent.click(screen.getByRole("button", { name: /^Notiser/ }));
    dialog = openPanel();

    expect(within(dialog).queryByRole("group", { name: QUESTION })).toBeNull();
    expect(within(dialog).queryByRole("alert")).toBeNull();
  });
});
