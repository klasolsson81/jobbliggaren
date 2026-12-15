import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Locator, type Page } from "@playwright/test";
import { ADS } from "./fixtures";
import { APP_ORIGIN, QUIET_NOTIFICATION_FEED, SESSION_COOKIE, SESSION_ID, startHarness, type Harness } from "./servers";

/**
 * The bell's own settings and "Rensa alla" (#2402) in a real browser. The gear opens a settings view in the same
 * dialog; its switches set what reaches the bell and the list is read again once when the view is left after a save.
 * "Rensa alla" asks first, inline, and then clears each listed source through its own token. Every state design
 * finding 12 names for the panel is rendered, at 1280 px and 375 px, and saved as a screenshot with VISUAL_SHOTS_DIR.
 */

let harness: Harness;

const MATCH_TOKEN = "2026-10-11T07:14:03.123456+00:00";
const FOLLOW_TOKEN = "2026-10-11T08:00:00.000001+00:00";

const FEED = {
  items: [
    {
      kind: "FollowedCompanyAd",
      jobAdId: ADS.saved.id,
      title: ADS.saved.title,
      companyName: ADS.saved.company,
      occurredAt: FOLLOW_TOKEN,
      isUnread: true,
      grade: null,
    },
    {
      kind: "Match",
      jobAdId: ADS.open.id,
      title: ADS.open.title,
      companyName: ADS.open.company,
      occurredAt: MATCH_TOKEN,
      isUnread: true,
      grade: "Top",
    },
    {
      kind: "Match",
      jobAdId: ADS.applied.id,
      title: ADS.applied.title,
      companyName: ADS.applied.company,
      occurredAt: "2026-10-11T06:00:00.000000+00:00",
      isUnread: false,
      grade: "Good",
    },
  ],
  sources: [
    { kind: "Match", unreadCount: 1, acknowledgedThrough: MATCH_TOKEN },
    { kind: "FollowedCompanyAd", unreadCount: 1, acknowledgedThrough: FOLLOW_TOKEN },
    { kind: "CompanyWatchCriterionAd", unreadCount: 0, acknowledgedThrough: null },
  ],
};

const GEAR = "Inställningar för notiser";
const QUESTION = "Rensa alla notiser?";

test.beforeAll(async () => {
  harness = await startHarness();
});

test.afterAll(async () => {
  await harness.stop();
});

test.beforeEach(async ({ context }) => {
  harness.reset();
  harness.notificationFeed = FEED;
  harness.notificationSettings = { ...harness.notificationSettings, backgroundMatchNotificationsEnabled: true };
  await context.addCookies([
    { name: SESSION_COOKIE, value: SESSION_ID, url: APP_ORIGIN, secure: true, httpOnly: true, sameSite: "Strict" },
  ]);
});

test.afterEach(() => {
  expect(harness.misses, "the pages read a backend route the harness does not answer").toEqual([]);
});

const panelOf = (page: Page) => page.getByRole("dialog", { name: "Notiser" });
const switchIn = (panel: Locator, name: string) => panel.getByRole("switch", { name, exact: true });

async function shot(page: Page, name: string) {
  const dir = process.env.VISUAL_SHOTS_DIR;
  if (!dir) return;
  mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: join(dir, `bell-${name}.png`) });
}

async function openPanel(page: Page, name: string | RegExp = /^Notiser/) {
  await page.getByRole("button", { name }).click();
  const panel = panelOf(page);
  await expect(panel).toBeVisible();
  return panel;
}

async function openSettings(page: Page) {
  const panel = await openPanel(page);
  await panel.getByRole("button", { name: GEAR }).click();
  await expect(panel.getByText("Inställningar", { exact: true })).toBeFocused();
  return panel;
}

/** Contrast between an element's text and its background, by WCAG's relative luminance. */
async function contrastOf(locator: Locator): Promise<number> {
  return locator.evaluate((element) => {
    const channels = (value: string) => (value.match(/\d+(\.\d+)?/g) ?? []).slice(0, 3).map(Number);
    const luminance = (value: string) => {
      const [r, g, b] = channels(value).map((channel) => {
        const c = channel / 255;
        return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
      });
      return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!;
    };
    // The background is the nearest one that is painted: a transparent element shows its ancestor's.
    let painted: Element | null = element;
    while (painted !== null && /^rgba\(.*,\s*0\)$|^transparent$/.test(getComputedStyle(painted).backgroundColor)) {
      painted = painted.parentElement;
    }
    const background = painted === null ? "rgb(255, 255, 255)" : getComputedStyle(painted).backgroundColor;
    const [light, dark] = [luminance(getComputedStyle(element).color), luminance(background)].sort((a, b) => b - a);
    return (light! + 0.05) / (dark! + 0.05);
  });
}

for (const width of [1280, 375] as const) {
  test.describe(`at ${width} px`, () => {
    test.beforeEach(async ({ page }) => {
      await page.setViewportSize({ width, height: width === 375 ? 812 : 900 });
    });

    test("the glyph: Bell, Bell with a count, Bell with an empty pill, BellOff", async ({ page }) => {
      harness.notificationFeed = QUIET_NOTIFICATION_FEED;
      await page.goto("/sparade");
      await expect(page.getByRole("button", { name: "Notiser", exact: true })).toBeVisible();
      await shot(page, `glyph-bell-${width}`);

      harness.notificationFeed = FEED;
      await page.reload();
      await expect(page.getByRole("button", { name: "Notiser, 2 olästa" })).toBeVisible();
      await expect(page.locator(".jp-notif-badge")).toHaveText("2");
      await shot(page, `glyph-count-${width}`);

      harness.notificationFeed = { ...FEED, sources: [{ ...FEED.sources[0]!, unreadCount: null }, ...FEED.sources.slice(1)] };
      await page.reload();
      await expect(page.locator(".jp-notif-badge--unknown")).toHaveCount(1);
      await shot(page, `glyph-unknown-${width}`);

      harness.bellSettings = { ...harness.bellSettings, enabled: false };
      await page.reload();
      await expect(page.getByRole("button", { name: "Notiser, avstängda" })).toBeVisible();
      await expect(page.locator(".jp-notif-badge")).toHaveCount(0);
      await shot(page, `glyph-off-${width}`);
    });

    test("the list: loading, failed with a retry, empty, and rows with the not-in-list line", async ({ page }) => {
      harness.feedDelayMs = 4_000;
      await page.goto("/sparade");
      let panel = await openPanel(page);
      await expect(panel.getByRole("list", { includeHidden: true })).toHaveAttribute("aria-busy", "true");
      await shot(page, `list-loading-${width}`);

      harness.feedDelayMs = 0;
      harness.refuseFeed = true;
      await page.reload();
      panel = await openPanel(page);
      await expect(panel.getByRole("button", { name: "Försök igen" })).toBeVisible();
      await shot(page, `list-failed-${width}`);

      harness.refuseFeed = false;
      harness.notificationFeed = QUIET_NOTIFICATION_FEED;
      await panel.getByRole("button", { name: "Försök igen" }).click();
      await expect(panel.getByText("Du har inga notiser.")).toBeVisible();
      await expect(panel.getByRole("button", { name: "Rensa alla" })).toHaveCount(0);
      await shot(page, `list-empty-${width}`);

      harness.notificationFeed = { ...FEED, sources: [{ ...FEED.sources[0]!, unreadCount: 4 }, ...FEED.sources.slice(1)] };
      await page.reload();
      panel = await openPanel(page, "Notiser, 5 olästa");
      await expect(panel.getByText("3 olästa visas inte i listan.")).toBeVisible();
      await shot(page, `list-not-in-list-${width}`);
    });

    test("the list: Markerar…, its refusal, and a list that could not be read again", async ({ page }) => {
      await page.goto("/sparade");
      const panel = await openPanel(page, "Notiser, 2 olästa");
      harness.readMarkDelayMs = 2_000;
      harness.refuseNextReadMark = true;

      await panel.getByRole("button", { name: "Markera alla som lästa" }).click();
      await expect(panel.getByRole("button", { name: "Markerar…" })).toHaveAttribute("aria-disabled", "true");
      await shot(page, `list-marking-${width}`);
      await expect(panel.getByRole("alert")).toBeVisible();
      await shot(page, `list-mark-failed-${width}`);

      harness.readMarkDelayMs = 0;
      harness.refuseFeed = true;
      await panel.getByRole("button", { name: "Markera alla som lästa" }).click();
      await expect(panel.getByText(/^Listan kunde inte uppdateras och är från kl\. \d{2}:\d{2}\.$/)).toBeVisible();
      await shot(page, `list-stale-${width}`);
    });

    test("the off states: Visa notiser off, and every type off", async ({ page }) => {
      harness.bellSettings = { ...harness.bellSettings, enabled: false };
      await page.goto("/sparade");
      let panel = await openPanel(page, "Notiser, avstängda");
      await expect(panel.getByText("Notiserna är avstängda.")).toBeVisible();
      await expect(panel.getByRole("button", { name: GEAR })).toBeVisible();
      await expect(panel.getByRole("button", { name: "Rensa alla" })).toHaveCount(0);
      await expect(panel.getByRole("link")).toHaveCount(0);
      await shot(page, `list-off-${width}`);

      harness.bellSettings = { enabled: true, matches: false, nonTopMatches: true, followedCompanyAds: false, companyWatchCriterionAds: false };
      await page.reload();
      panel = await openPanel(page, "Notiser, avstängda");
      await expect(panel.getByText("Alla typer av notiser är avstängda.")).toBeVisible();
      await shot(page, `list-all-types-off-${width}`);
    });

    test("Rensa alla: the confirm, Rensar…, and the cleared list", async ({ page }) => {
      await page.goto("/sparade");
      const panel = await openPanel(page, "Notiser, 2 olästa");
      await expect(panel.getByRole("button", { name: "Rensa alla" })).toBeVisible();

      await panel.getByRole("button", { name: "Rensa alla" }).click();
      const confirm = panel.getByRole("group", { name: QUESTION });
      await expect(confirm.getByText(QUESTION)).toBeFocused();
      await expect(panel.getByRole("link", { name: ADS.open.title })).toBeVisible();
      await expect(panel).not.toContainText(/radera|permanent/i);
      await shot(page, `clear-confirm-${width}`);
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      expect(overflow).toBeLessThanOrEqual(0);
      expect(harness.clearReceipts).toEqual([]);

      harness.clearDelayMs = 700;
      await confirm.getByRole("button", { name: "Rensa alla" }).click();
      await expect(confirm.getByRole("button", { name: "Rensar…" })).toHaveAttribute("aria-disabled", "true");
      await shot(page, `clear-clearing-${width}`);

      await expect(panel.getByText("Du har inga notiser.")).toBeVisible();
      await expect(panel.getByText("Notiser", { exact: true })).toBeFocused();
      await expect(page.locator(".jp-notif-badge")).toHaveCount(0);
      await shot(page, `clear-cleared-${width}`);
      expect(harness.clearReceipts).toEqual([
        { route: "POST /api/v1/me/notification-feed/matches/dismiss", body: { throughToken: MATCH_TOKEN } },
        { route: "POST /api/v1/me/notification-feed/followed-company-ads/dismiss", body: { throughToken: FOLLOW_TOKEN } },
        { route: "POST /api/v1/me/notification-feed/company-watch-criterion-ads/dismiss", body: { throughToken: null } },
      ]);
      expect(harness.readReceipts).toEqual([]);
    });

    test("Rensa alla: a failed clear and a 429", async ({ page }) => {
      await page.goto("/sparade");
      const panel = await openPanel(page, "Notiser, 2 olästa");

      harness.refuseNextClear = 500;
      await panel.getByRole("button", { name: "Rensa alla" }).click();
      await panel.getByRole("group", { name: QUESTION }).getByRole("button", { name: "Rensa alla" }).click();
      await expect(panel.getByRole("alert")).toHaveText("Alla notiser kunde inte tas bort. Försök igen.");
      await expect(panel.getByRole("button", { name: "Rensa alla" })).toBeFocused();
      await shot(page, `clear-failed-${width}`);

      harness.refuseNextClear = 429;
      await panel.getByRole("button", { name: "Rensa alla" }).click();
      await panel.getByRole("group", { name: QUESTION }).getByRole("button", { name: "Rensa alla" }).click();
      await expect(panel.getByRole("alert")).toHaveText("För många försök. Vänta en stund och försök igen.");
      await shot(page, `clear-429-${width}`);
    });

    test("settings: at rest, Matchningar off, the consent off, Visa notiser off", async ({ page }) => {
      await page.goto("/sparade");
      let panel = await openSettings(page);
      await expect(panel.getByRole("group", { name: "Notiser om" }).getByRole("switch")).toHaveCount(3);
      await expect(switchIn(panel, "Bara Toppmatch")).toHaveAttribute("aria-checked", "false");
      await shot(page, `settings-rest-${width}`);
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      expect(overflow).toBeLessThanOrEqual(0);

      harness.bellSettings = { ...harness.bellSettings, matches: false };
      await page.reload();
      panel = await openSettings(page);
      await expect(switchIn(panel, "Bara Toppmatch")).toHaveCount(0);
      await shot(page, `settings-matches-off-${width}`);

      harness.notificationSettings = { ...harness.notificationSettings, backgroundMatchNotificationsEnabled: false };
      await page.reload();
      panel = await openSettings(page);
      await expect(switchIn(panel, "Notiser om Matchningar")).toHaveCount(0);
      await expect(panel).not.toContainText(/samtyck|Matchning\b/);
      await shot(page, `settings-consent-off-${width}`);

      harness.bellSettings = { ...harness.bellSettings, enabled: false };
      await page.reload();
      panel = await openSettings(page);
      await expect(panel.getByRole("group")).toHaveCount(0);
      await shot(page, `settings-master-off-${width}`);
    });

    test("settings: a pending write and its refusals", async ({ page }) => {
      await page.goto("/sparade");
      const panel = await openSettings(page);
      const followed = switchIn(panel, "Notiser om Bevakade företag");
      harness.settingsWriteDelayMs = 1_500;

      await followed.click();
      await expect(followed).toHaveAttribute("aria-disabled", "true");
      await expect(followed).toBeFocused();
      await shot(page, `settings-pending-${width}`);
      await expect(followed).not.toHaveAttribute("aria-disabled");

      harness.settingsWriteDelayMs = 0;
      harness.refuseNextSettingsWrite = true;
      await switchIn(panel, "Notiser om Branschbevakningar").click();
      await expect(panel.getByRole("alert")).toHaveText("Ändringen kunde inte sparas. Försök igen.");
      await expect(switchIn(panel, "Notiser om Branschbevakningar")).toHaveAttribute("aria-checked", "true");
      await shot(page, `settings-refused-${width}`);

      harness.refuseNextSettingsWrite = 429;
      await switchIn(panel, "Bara Toppmatch").click();
      await expect(panel.getByRole("alert").filter({ hasText: "För många försök." })).toBeVisible();
      await shot(page, `settings-refused-429-${width}`);
    });
  });
}

test("the gear opens the view with focus on its heading, Tillbaka gives focus back to the gear", async ({ page }) => {
  await page.goto("/sparade");
  const panel = await openSettings(page);
  await expect(panel.getByRole("link")).toHaveCount(0);

  await panel.getByRole("button", { name: "Tillbaka" }).click();

  await expect(panel.getByRole("button", { name: GEAR })).toBeFocused();
  await expect(panel.getByRole("link", { name: ADS.open.title })).toBeVisible();
});

test("Bara Toppmatch writes its own route, and leaving the view reads the list again without the other grades", async ({ page }) => {
  await page.goto("/sparade");
  const panel = await openSettings(page);

  await switchIn(panel, "Bara Toppmatch").click();
  await expect(switchIn(panel, "Bara Toppmatch")).toHaveAttribute("aria-checked", "true");
  await expect.poll(() => harness.bellSettings.nonTopMatches).toBe(false);
  expect(harness.settingsWrites).toEqual([
    { route: "PUT /api/v1/me/notification-feed/non-top-matches", body: { enabled: false } },
  ]);

  await panel.getByRole("button", { name: "Tillbaka" }).click();

  await expect(panel.getByRole("link", { name: ADS.open.title })).toBeVisible();
  await expect(panel.getByRole("link", { name: ADS.applied.title })).toHaveCount(0);
});

test("Visa notiser off turns the bell off once the view is left, and on again brings the list back", async ({ page }) => {
  await page.goto("/sparade");
  const panel = await openSettings(page);

  await switchIn(panel, "Visa notiser").click();
  await expect.poll(() => harness.bellSettings.enabled).toBe(false);
  await panel.getByRole("button", { name: "Tillbaka" }).click();

  await expect(panel.getByText("Notiserna är avstängda.")).toBeVisible();
  await expect(page.getByRole("button", { name: "Notiser, avstängda" })).toBeVisible();

  await panel.getByRole("button", { name: GEAR }).click();
  await switchIn(panel, "Visa notiser").click();
  await expect.poll(() => harness.bellSettings.enabled).toBe(true);
  await page.keyboard.press("Escape");
  await expect(panelOf(page)).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Notiser, 2 olästa" })).toBeVisible();
  expect(harness.settingsWrites.map((write) => write.body)).toEqual([{ enabled: false }, { enabled: true }]);
});

test("Escape in the confirm cancels it and keeps the panel open; a second Escape closes it", async ({ page }) => {
  await page.goto("/sparade");
  const panel = await openPanel(page, "Notiser, 2 olästa");
  await panel.getByRole("button", { name: "Rensa alla" }).click();
  await expect(panel.getByRole("group", { name: QUESTION })).toBeVisible();

  await page.keyboard.press("Escape");

  await expect(panel.getByRole("group", { name: QUESTION })).toHaveCount(0);
  await expect(panel.getByRole("button", { name: "Rensa alla" })).toBeFocused();
  await page.keyboard.press("Escape");
  await expect(panelOf(page)).toHaveCount(0);
  expect(harness.clearReceipts).toEqual([]);
});

// Design finding 3, on the built CSS: the danger button keeps its contrast in the dark theme.
test("the confirm's danger button and the panel's text keep at least 4.5:1 in the dark theme", async ({ page }) => {
  await page.goto("/sparade");
  await page.evaluate(() => document.documentElement.setAttribute("data-theme", "dark"));
  await expect(page.locator("html")).toHaveAttribute("data-theme", "dark");
  const panel = await openPanel(page, "Notiser, 2 olästa");
  await panel.getByRole("button", { name: "Rensa alla" }).click();
  const confirm = panel.getByRole("group", { name: QUESTION });

  expect(await contrastOf(confirm.getByRole("button", { name: "Rensa alla" }))).toBeGreaterThanOrEqual(4.5);
  await shot(page, "clear-confirm-dark-1280");

  harness.refuseNextClear = 500;
  await confirm.getByRole("button", { name: "Rensa alla" }).click();
  await expect(panel.getByRole("alert")).toBeVisible();
  expect(await contrastOf(panel.getByRole("alert"))).toBeGreaterThanOrEqual(4.5);
  await shot(page, "clear-failed-dark-1280");

  await panel.getByRole("button", { name: GEAR }).click();
  await shot(page, "settings-dark-1280");
});
