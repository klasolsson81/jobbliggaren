import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page } from "@playwright/test";
import {
  APP_ORIGIN,
  DEFAULT_NOTIFICATION_SETTINGS,
  SESSION_COOKIE,
  SESSION_ID,
  startHarness,
  type Harness,
  type NotificationSettings,
} from "./servers";

/**
 * /mina-sidor/notiser in a real browser (#2107, ADR 0164): the e-mail switch comes first and is in view
 * on a phone, row 8 stays usable while e-mail is off (security-auditor V2), the switches' values survive
 * a reload, a refused write reverts and leaves focus on the switch that caused it (design-reviewer B2),
 * and the card never scrolls sideways at phone widths.
 *
 * #2402: the page is E-postnotiser. The bell's switches live in the bell, and row 7, the match consent, is
 * given and withdrawn on Matchning, first on that page (security V46). Here a passive line names where
 * matching is turned off, and only while the consent is on; with it off nothing here speaks of matching (V45).
 *
 * With VISUAL_SHOTS_DIR set, every state is also saved as a screenshot for the design verdict.
 */

let harness: Harness;

test.beforeAll(async () => {
  harness = await startHarness();
});

test.afterAll(async () => {
  await harness.stop();
});

test.beforeEach(async ({ context }) => {
  harness.reset();
  await context.addCookies([
    { name: SESSION_COOKIE, value: SESSION_ID, url: APP_ORIGIN, secure: true, httpOnly: true, sameSite: "Strict" },
  ]);
});

test.afterEach(() => {
  expect(harness.misses, "the page read a backend route the harness does not answer").toEqual([]);
});

const MAIL = "Få e-postnotiser";
const MATCH = "Matcha nya annonser åt mig";
const TOP = "Toppmatchningar via e-post";
const SUMMARY = "Sammanfattning via e-post";
const FOLLOW = "Nya annonser via e-post";
const PAUSED = "Skickas inte medan e-postnotiser är av.";
const CADENCE = "Hur ofta";
const WHERE = "Du stänger av matchningen under Matchning.";
const CONSENT_ROUTE = "PUT /api/v1/me/background-match-notification-consent";

const switchNamed = (page: Page, name: string) => page.getByRole("switch", { name, exact: true });
const refusal = (page: Page) =>
  page.getByRole("alert").filter({ hasText: "Ändringen kunde inte sparas. Försök igen." });
const emailCard = (page: Page) => page.locator("section.jp-card").filter({ has: switchNamed(page, MAIL) });

async function open(page: Page, settings: Partial<NotificationSettings>) {
  harness.notificationSettings = { ...DEFAULT_NOTIFICATION_SETTINGS, ...settings };
  await page.goto("/mina-sidor/notiser");
  await expect(switchNamed(page, MAIL)).toBeVisible();
}

async function openMatchning(page: Page, settings: Partial<NotificationSettings>) {
  harness.notificationSettings = { ...DEFAULT_NOTIFICATION_SETTINGS, ...settings };
  await page.goto("/mina-sidor");
  await expect(switchNamed(page, MATCH)).toBeVisible();
}

async function shot(page: Page, name: string) {
  const dir = process.env.VISUAL_SHOTS_DIR;
  if (!dir) return;
  mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: join(dir, `${name}.png`), fullPage: true });
}

const STATES: ReadonlyArray<{
  name: string;
  settings: Partial<NotificationSettings>;
  mailTypeSwitches: 0 | 1;
  cadence: boolean;
  paused: boolean;
}> = [
  { name: "new-account", settings: {}, mailTypeSwitches: 0, cadence: false, paused: false },
  {
    name: "all-on",
    settings: { backgroundMatchNotificationsEnabled: true, followedCompanyNotificationsEnabled: true },
    mailTypeSwitches: 1,
    cadence: true,
    paused: false,
  },
  {
    name: "toppmatch-on-summary-off",
    settings: { backgroundMatchNotificationsEnabled: true, matchSummaryMailEnabled: false },
    mailTypeSwitches: 1,
    cadence: false,
    paused: false,
  },
  {
    name: "cadence-via-follow-only",
    settings: { followedCompanyNotificationsEnabled: true },
    mailTypeSwitches: 0,
    cadence: true,
    paused: false,
  },
  {
    name: "email-off-with-saved-choices",
    settings: {
      notificationMailEnabled: false,
      backgroundMatchNotificationsEnabled: true,
      followedCompanyNotificationsEnabled: true,
      matchSummaryMailEnabled: false,
    },
    mailTypeSwitches: 0,
    cadence: false,
    paused: true,
  },
];

for (const width of [1280, 1920, 3440, 375] as const) {
  for (const state of STATES) {
    test(`renders ${state.name} at ${width} px`, async ({ page }) => {
      await page.setViewportSize({ width, height: width === 375 ? 667 : 900 });
      await open(page, state.settings);

      await expect(switchNamed(page, TOP)).toHaveCount(state.mailTypeSwitches);
      await expect(switchNamed(page, SUMMARY)).toHaveCount(state.mailTypeSwitches);
      // Row 7 and the bell's switches are not on this page (#2402).
      await expect(switchNamed(page, MATCH)).toHaveCount(0);
      await expect(page.getByRole("switch", { name: /notis i appen/ })).toHaveCount(0);
      await expect(emailCard(page).getByText(WHERE, { exact: true })).toHaveCount(
        state.settings.backgroundMatchNotificationsEnabled ? 1 : 0,
      );
      await expect(page.getByRole("radiogroup", { name: CADENCE })).toHaveCount(state.cadence ? 1 : 0);
      await expect(page.getByText(PAUSED, { exact: true })).toHaveCount(state.paused ? 1 : 0);
      await shot(page, `${state.name}-${width}`);
    });
  }
}

test("the menu names the page E-postnotiser and marks it current at 900 px", async ({ page }) => {
  await page.setViewportSize({ width: 900, height: 900 });
  await open(page, { backgroundMatchNotificationsEnabled: true });

  const nav = page.getByRole("navigation", { name: "Mina sidor" });
  await expect(nav.locator('[aria-current="page"]')).toHaveText("E-postnotiser");
  await expect(page.getByRole("heading", { level: 2, name: "E-postnotiser" })).toBeVisible();
  await shot(page, "menu-900");
});

test("the e-mail switch is the first control and is in view on a phone without scrolling", async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 667 });
  await open(page, { backgroundMatchNotificationsEnabled: true, followedCompanyNotificationsEnabled: true });

  await expect(page.getByRole("switch").first()).toHaveAccessibleName(MAIL);
  expect(await page.evaluate(() => window.scrollY)).toBe(0);
  const box = await switchNamed(page, MAIL).boundingBox();
  expect(box).not.toBeNull();
  expect(box!.y + box!.height).toBeLessThanOrEqual(667);
});

for (const width of [320, 375] as const) {
  test(`the page does not scroll sideways at ${width} px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 });
    await open(page, { backgroundMatchNotificationsEnabled: true, followedCompanyNotificationsEnabled: true });

    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    expect(overflow).toBeLessThanOrEqual(0);
  });
}

test("with e-mail off, row 8 stays usable and says it is not sent", async ({ page }) => {
  await open(page, {
    notificationMailEnabled: false,
    backgroundMatchNotificationsEnabled: true,
    followedCompanyNotificationsEnabled: true,
  });
  await shot(page, "email-off-row8-usable-1280");

  await expect(switchNamed(page, FOLLOW)).toBeEnabled();
  await expect(switchNamed(page, FOLLOW)).toHaveAccessibleDescription(new RegExp(`${PAUSED}$`));
  await expect(switchNamed(page, TOP)).toHaveCount(0);
  await expect(switchNamed(page, SUMMARY)).toHaveCount(0);
  await expect(emailCard(page).getByText(WHERE, { exact: true })).toBeVisible();

  await switchNamed(page, FOLLOW).click();
  await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", "false");
  await expect.poll(() => harness.notificationSettings.followedCompanyNotificationsEnabled).toBe(false);
  expect(harness.notificationSettings.notificationMailEnabled).toBe(false);
});

test("Toppmatch on with the summary off survives a reload, and its receipt shows", async ({ page }) => {
  await open(page, { backgroundMatchNotificationsEnabled: true });

  await switchNamed(page, SUMMARY).click();
  await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
  await shot(page, "receipt-1280");
  await page.reload();

  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, SUMMARY)).toHaveAttribute("aria-checked", "false");
  expect(harness.settingsWrites).toEqual([
    { route: "PUT /api/v1/me/match-summary-mail", body: { enabled: false } },
  ]);
});

test("a switch is locked while its own write is pending", async ({ page }) => {
  await open(page, { backgroundMatchNotificationsEnabled: true });
  harness.settingsWriteDelayMs = 1_500;

  await switchNamed(page, TOP).click();

  await expect(switchNamed(page, TOP)).toBeDisabled();
  await expect(switchNamed(page, SUMMARY)).toBeEnabled();
  await shot(page, "pending-1280");
  await expect(switchNamed(page, TOP)).toBeEnabled();
});

test("e-mail off and on again brings back the saved choices, across a reload", async ({ page }) => {
  await open(page, { backgroundMatchNotificationsEnabled: true, matchSummaryMailEnabled: false });

  await switchNamed(page, MAIL).click();
  await expect(switchNamed(page, TOP)).toHaveCount(0);
  await expect.poll(() => harness.notificationSettings.notificationMailEnabled).toBe(false);
  await page.reload();
  await expect(switchNamed(page, MAIL)).toHaveAttribute("aria-checked", "false");

  await switchNamed(page, MAIL).click();
  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, SUMMARY)).toHaveAttribute("aria-checked", "false");
});

test("a refused save reverts the switch and says so under it", async ({ page }) => {
  await open(page, { backgroundMatchNotificationsEnabled: true });
  harness.refuseNextSettingsWrite = true;

  await switchNamed(page, TOP).click();

  await expect(refusal(page)).toBeVisible();
  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-checked", "true");
  await shot(page, "refused-1280");
});

test("a save refused with 429 says to wait", async ({ page }) => {
  await open(page, { followedCompanyNotificationsEnabled: true });
  harness.refuseNextSettingsWrite = 429;

  await switchNamed(page, FOLLOW).click();

  await expect(page.getByRole("alert").filter({ hasText: "För många försök. Vänta en stund och försök igen." })).toBeVisible();
  await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", "true");
  await shot(page, "refused-429-1280");
});

test("a refused e-mail-on that hides the focused switch leaves focus on the e-mail switch", async ({ page }) => {
  await open(page, { notificationMailEnabled: false, backgroundMatchNotificationsEnabled: true });
  harness.refuseNextSettingsWrite = true;
  harness.settingsWriteDelayMs = 1_500;

  await switchNamed(page, MAIL).click();
  await switchNamed(page, TOP).focus();
  await expect(switchNamed(page, TOP)).toBeFocused();

  await expect(refusal(page)).toBeVisible();
  await expect(switchNamed(page, TOP)).toHaveCount(0);
  await expect(switchNamed(page, MAIL)).toBeFocused();
});

test("with the match consent off, the page says nothing about matching (V45)", async ({ page }) => {
  await open(page, { followedCompanyNotificationsEnabled: true });

  await expect(page.getByRole("region", { name: "Matchningar" })).toHaveCount(0);
  await expect(emailCard(page)).not.toContainText(/matchning/i);
  await expect(emailCard(page).getByRole("link")).toHaveCount(0);
  await shot(page, "consent-off-1280");
});

test("the line names Matchning, and its link leads to row 7 there", async ({ page }) => {
  await open(page, { backgroundMatchNotificationsEnabled: true });

  const group = page.getByRole("region", { name: "Matchningar" });
  await expect(group.getByText(WHERE, { exact: true })).toBeVisible();
  await expect(group.getByRole("button")).toHaveCount(0);
  await group.getByRole("link", { name: "Matchning" }).click();

  await expect(page).toHaveURL(/\/mina-sidor$/);
  await expect(switchNamed(page, MATCH)).toHaveAttribute("aria-checked", "true");
});

test("the page without the profile says so and shows no switch", async ({ page }) => {
  harness.refuseProfileRead = true;
  await page.goto("/mina-sidor/notiser");

  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await expect(page.getByRole("switch")).toHaveCount(0);
  await shot(page, "profile-unavailable-1280");
});

test("captures the card in the dark theme, with a background other than the light theme's", async ({ page }) => {
  await open(page, { backgroundMatchNotificationsEnabled: true, followedCompanyNotificationsEnabled: true });
  const card = emailCard(page);
  const background = () => card.evaluate((element) => getComputedStyle(element).backgroundColor);
  const light = await background();

  await page.evaluate(() => {
    document.documentElement.dataset.theme = "dark";
  });

  await expect.poll(background).not.toBe(light);
  await shot(page, "dark-1280");
});

// Row 7 on Matchning (#2402, security V46): its own group, first on the page, its own write.
test.describe("the match consent on Matchning", () => {
  for (const enabled of [false, true]) {
    test(`renders first on the page with the consent ${enabled ? "on" : "off"}`, async ({ page }) => {
      await openMatchning(page, { backgroundMatchNotificationsEnabled: enabled });

      await expect(page.getByRole("switch").first()).toHaveAccessibleName(MATCH);
      await expect(switchNamed(page, MATCH)).toHaveAttribute("aria-checked", String(enabled));
      await expect(page.getByRole("region", { name: "Matchning av nya annonser" })).toBeVisible();
      await shot(page, `matchning-consent-${enabled ? "on" : "off"}-1280`);
    });
  }

  test("turning it off writes only its own route and takes the Matchningar group off E-postnotiser", async ({ page }) => {
    await openMatchning(page, { backgroundMatchNotificationsEnabled: true });
    harness.settingsWriteDelayMs = 1_000;

    await switchNamed(page, MATCH).click();
    await expect(switchNamed(page, MATCH)).toBeDisabled();
    await shot(page, "matchning-consent-pending-1280");
    await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
    expect(harness.settingsWrites).toEqual([{ route: CONSENT_ROUTE, body: { enabled: false } }]);

    await page.goto("/mina-sidor/notiser");
    await expect(switchNamed(page, MAIL)).toBeVisible();
    await expect(page.getByRole("region", { name: "Matchningar" })).toHaveCount(0);
  });

  test("a refused change reverts and says so under it", async ({ page }) => {
    await openMatchning(page, { backgroundMatchNotificationsEnabled: false });
    harness.refuseNextSettingsWrite = true;

    await switchNamed(page, MATCH).click();

    await expect(refusal(page)).toBeVisible();
    await expect(switchNamed(page, MATCH)).toHaveAttribute("aria-checked", "false");
    expect(harness.notificationSettings.backgroundMatchNotificationsEnabled).toBe(false);
    await shot(page, "matchning-consent-refused-1280");
  });
});
