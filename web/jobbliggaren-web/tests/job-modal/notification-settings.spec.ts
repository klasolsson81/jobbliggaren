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
 * on a phone, the switches' values survive a reload, a refused write reverts and leaves focus on the switch that caused it (design-reviewer B2),
 * and the card never scrolls sideways at phone widths.
 *
 * #2402: the page is E-postnotiser. The bell's switches live in the bell, and row 7, the match consent, is
 * given and withdrawn on Matchning, first on that page (security V46).
 *
 * #2413: the e-mail switch is the e-mail consent, off for a new account. The match mails' group, with its passive
 * line naming where matching is turned off, shows only while e-mail and matching are both on; otherwise the only
 * words about matching on the page are the e-mail consent's own (V45).
 *
 * #1665: the top and the good matches in the report (rows 24 and 23), turned on by a first yes to e-mail and shown so
 * without a reload.
 * The Branschbevakning mail consent (row 22). With e-mail off the card shows the e-mail switch alone, and e-mail or the
 * report off ends the consents of rows 8 and 22 (ADR 0164).
 *
 * #2429: on a page still open after its session cookie is gone, a consent switch says so itself and writes nothing.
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
const MATCH = "Bevaka nya annonser åt mig";
const TOP = "Toppmatchningar direkt";
const REPORT = "Rapporten";
const STRONG = "Starka matchningar";
const TOP_IN_REPORT = "Toppmatchningar";
const GOOD = "Bra matchningar";
const FOLLOW = "Företag du följer";
const CRITERION = "Branschbevakningar";
const CADENCE = "Hur ofta";
const WHERE = "Du stänger av bevakningen av nya annonser under Matchning.";
const CONSENT_ROUTE = "PUT /api/v1/me/background-match-notification-consent";

const switchNamed = (page: Page, name: string) => page.getByRole("switch", { name, exact: true });
const refusal = (page: Page) =>
  page.getByRole("alert").filter({ hasText: "Ändringen kunde inte sparas. Försök igen." });
const MAIL_AND_ROW_22 = { notificationMailConsentEnabled: true, criterionAdMailConsentEnabled: true };
const signedOut = (page: Page) =>
  page.getByRole("alert").filter({ hasText: "Du är inte inloggad längre. Logga in och försök igen." });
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
  // The sticky header would otherwise stand over the card on a scrolled page.
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.screenshot({ path: join(dir, `${name}.png`), fullPage: true });
}

const ALL_ON: Partial<NotificationSettings> = {
  notificationMailConsentEnabled: true,
  backgroundMatchNotificationsEnabled: true,
  goodMatchReportMailEnabled: true,
  topMatchReportMailEnabled: true,
  followedCompanyNotificationsEnabled: true,
  criterionAdMailConsentEnabled: true,
};

const NO_WATCH_CONSENTS: Partial<NotificationSettings> = {
  followedCompanyNotificationsEnabled: false,
  criterionAdMailConsentEnabled: false,
};

const STATES: ReadonlyArray<{ name: string; settings: Partial<NotificationSettings> }> = [
  { name: "new-account", settings: {} },
  { name: "email-on-matching-off", settings: { notificationMailConsentEnabled: true } },
  { name: "all-on", settings: ALL_ON },
  { name: "report-off", settings: { ...ALL_ON, ...NO_WATCH_CONSENTS, periodicReportMailEnabled: false } },
  {
    name: "top-and-good-in-report-off",
    settings: { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true },
  },
  {
    name: "strong-matches-off",
    settings: {
      notificationMailConsentEnabled: true,
      backgroundMatchNotificationsEnabled: true,
      matchSummaryMailEnabled: false,
    },
  },
  { name: "email-off", settings: { ...ALL_ON, ...NO_WATCH_CONSENTS, notificationMailConsentEnabled: false } },
  { name: "branschbevakning-on", settings: MAIL_AND_ROW_22 },
];

for (const width of [1280, 1920, 3440, 375] as const) {
  for (const state of STATES) {
    test(`renders ${state.name} at ${width} px`, async ({ page }) => {
      await page.setViewportSize({ width, height: width === 375 ? 667 : 900 });
      await open(page, state.settings);
      const saved = { ...DEFAULT_NOTIFICATION_SETTINGS, ...state.settings };
      const mail = saved.notificationMailConsentEnabled;
      const match = saved.backgroundMatchNotificationsEnabled;
      const parts = mail && saved.periodicReportMailEnabled;

      await expect(switchNamed(page, MAIL)).toHaveAttribute("aria-checked", String(mail));
      await expect(switchNamed(page, TOP)).toHaveCount(mail && match ? 1 : 0);
      await expect(emailCard(page).getByText(WHERE, { exact: true })).toHaveCount(mail && match ? 1 : 0);
      await expect(switchNamed(page, REPORT)).toHaveCount(mail ? 1 : 0);
      await expect(switchNamed(page, STRONG)).toHaveCount(parts && match ? 1 : 0);
      await expect(switchNamed(page, TOP_IN_REPORT)).toHaveCount(parts && match ? 1 : 0);
      await expect(switchNamed(page, GOOD)).toHaveCount(parts && match ? 1 : 0);
      await expect(switchNamed(page, FOLLOW)).toHaveCount(parts ? 1 : 0);
      await expect(switchNamed(page, CRITERION)).toHaveCount(parts ? 1 : 0);
      await expect(page.getByRole("radiogroup", { name: CADENCE })).toHaveCount(parts ? 1 : 0);
      // Row 7 and the bell's switches are not on this page (#2402).
      await expect(switchNamed(page, MATCH)).toHaveCount(0);
      await expect(page.getByRole("switch", { name: /notis i appen/ })).toHaveCount(0);
      await expect(emailCard(page).getByRole("button")).toHaveCount(0);
      await shot(page, `${state.name}-${width}`);
    });
  }
}

test("the menu names the page E-postnotiser and marks it current at 900 px", async ({ page }) => {
  await page.setViewportSize({ width: 900, height: 900 });
  await open(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });

  const nav = page.getByRole("navigation", { name: "Mina sidor" });
  await expect(nav.locator('[aria-current="page"]')).toHaveText("E-postnotiser");
  await expect(page.getByRole("heading", { level: 2, name: "E-postnotiser" })).toBeVisible();
  await shot(page, "menu-900");
});

test("the e-mail switch is the first control and is in view on a phone without scrolling", async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 667 });
  await open(page, {
    notificationMailConsentEnabled: true,
    backgroundMatchNotificationsEnabled: true,
    followedCompanyNotificationsEnabled: true,
  });

  await expect(page.getByRole("switch").first()).toHaveAccessibleName(MAIL);
  expect(await page.evaluate(() => window.scrollY)).toBe(0);
  const box = await switchNamed(page, MAIL).boundingBox();
  expect(box).not.toBeNull();
  expect(box!.y + box!.height).toBeLessThanOrEqual(667);
});

for (const width of [320, 375] as const) {
  for (const mail of [true, false]) {
    test(`the page does not scroll sideways at ${width} px with e-mail ${mail ? "on" : "off"}`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      await open(page, {
        notificationMailConsentEnabled: mail,
        backgroundMatchNotificationsEnabled: true,
        followedCompanyNotificationsEnabled: mail,
        criterionAdMailConsentEnabled: mail,
      });

      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      expect(overflow).toBeLessThanOrEqual(0);
    });
  }
}

// ADR 0164 (#1665): each of the two switches ends the two consents under it, and says nothing about it.
for (const { what, above, file, route, body } of [
  { what: "e-mail", above: MAIL, file: "email", route: "notification-mail-consent", body: { textVersion: "3" } },
  { what: "the report", above: REPORT, file: "report", route: "periodic-report-mail", body: {} },
]) {
  test(`${what} off by keyboard ends the consents to the watches' mails, and on again shows both off, across a reload`, async ({ page }) => {
    await open(page, ALL_ON);

    await switchNamed(page, above).focus();
    await page.keyboard.press("Space");
    await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
    await expect(switchNamed(page, FOLLOW)).toHaveCount(0);
    await expect(emailCard(page).getByRole("button")).toHaveCount(0);
    await expect(switchNamed(page, above)).toBeFocused();
    expect(harness.notificationSettings).toMatchObject({
      ...ALL_ON,
      [above === MAIL ? "notificationMailConsentEnabled" : "periodicReportMailEnabled"]: false,
      followedCompanyNotificationsEnabled: false,
      criterionAdMailConsentEnabled: false,
    });
    await shot(page, `${file}-off-after-consents-1280`);
    await page.setViewportSize({ width: 375, height: 667 });
    await shot(page, `${file}-off-after-consents-375`);
    await page.setViewportSize({ width: 1280, height: 900 });

    await page.keyboard.press("Space");
    for (const name of [FOLLOW, CRITERION]) await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "false");
    for (const name of [TOP_IN_REPORT, STRONG, GOOD])
      await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "true");
    await expect.poll(() => harness.settingsWrites).toEqual([
      { route: `PUT /api/v1/me/${route}`, body: { enabled: false, ...body } },
      { route: `PUT /api/v1/me/${route}`, body: { enabled: true, ...body } },
    ]);
    await page.reload();
    for (const name of [FOLLOW, CRITERION]) await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "false");
    await shot(page, `${file}-on-again-1280`);
    await page.setViewportSize({ width: 375, height: 667 });
    await shot(page, `${file}-on-again-375`);
  });
}

// Turned off in another tab while this page still shows it on: the yes is refused, and its switch is gone from the page
// read again. Focus and the reason are at the switch that is off, and the reason goes with the next change.
for (const { above, file, off, why } of [
  { above: REPORT, file: "report", off: "periodicReportMailEnabled", why: "Ändringen sparades inte. Rapporten är av." },
  { above: MAIL, file: "email", off: "notificationMailConsentEnabled", why: "Ändringen sparades inte. E-postnotiser är av." },
] as const) {
  for (const name of [FOLLOW, CRITERION]) {
    test(`a yes to ${name} by keyboard, refused since ${above} is off elsewhere, moves focus to that switch and says why`, async ({ page }) => {
      await open(page, { ...ALL_ON, ...NO_WATCH_CONSENTS });
      const status = emailCard(page).getByRole("status");
      harness.notificationSettings = { ...harness.notificationSettings, [off]: false };

      // An alert is announced as soon as it is inserted, however soon it goes.
      await emailCard(page).evaluate((card) => {
        new MutationObserver(() => {
          if (card.querySelector('[role="alert"]')) card.setAttribute("data-alerted", "");
        }).observe(card, { subtree: true, childList: true });
      });

      await switchNamed(page, name).focus();
      await page.keyboard.press("Space");

      await expect(status.filter({ hasText: why })).toHaveCount(1);
      await expect(emailCard(page)).not.toHaveAttribute("data-alerted");
      await expect(switchNamed(page, name)).toHaveCount(0);
      await expect(switchNamed(page, above)).toBeFocused();
      await expect(switchNamed(page, above)).toHaveAttribute("aria-checked", "false");
      if (name === FOLLOW) {
        await shot(page, `${file}-refused-yes-1280`);
        await page.setViewportSize({ width: 375, height: 667 });
        await shot(page, `${file}-refused-yes-375`);
      }

      await page.keyboard.press("Space");
      await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
      await expect(page.getByText(why)).toHaveCount(0);
      await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "false");
    });
  }
}

// E-mail governs the report, so it is the reason when both are off.
test("a yes refused since both e-mail and the report are off elsewhere names e-mail", async ({ page }) => {
  await open(page, { ...ALL_ON, ...NO_WATCH_CONSENTS });
  harness.notificationSettings = {
    ...harness.notificationSettings, notificationMailConsentEnabled: false, periodicReportMailEnabled: false,
  };

  await switchNamed(page, FOLLOW).focus();
  await page.keyboard.press("Space");

  await expect(emailCard(page).getByText(/sparades inte/)).toHaveText("Ändringen sparades inte. E-postnotiser är av.");
  await expect(switchNamed(page, MAIL)).toBeFocused();
});

// Turned off in another tab and on again before the page was read: the row still stands and keeps the focus.
test("a yes refused with both on again when the page is read says only that it was not saved", async ({ page }) => {
  await open(page, { ...ALL_ON, ...NO_WATCH_CONSENTS });
  harness.refuseNextSettingsWrite = 409;

  await switchNamed(page, FOLLOW).focus();
  await page.keyboard.press("Space");

  await expect(emailCard(page).getByText(/sparades inte/)).toHaveText("Ändringen sparades inte.");
  await expect(switchNamed(page, FOLLOW)).toBeFocused();
  await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", "false");
  await shot(page, "both-on-refused-yes-1280");

  await page.keyboard.press("Space");
  await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", "true");
  await expect(emailCard(page).getByText(/sparades inte/)).toHaveCount(0);
});

// Klas, 2026-12-26: off, the report shows none of what it governs; on, its contents and how often it comes.
test("the report off and on again by keyboard keeps every choice, across a reload", async ({ page }) => {
  await open(page, { ...ALL_ON, ...NO_WATCH_CONSENTS, matchSummaryMailEnabled: false, digestCadence: "Daily" });

  await switchNamed(page, REPORT).focus();
  await page.keyboard.press("Space");
  await expect(emailCard(page).getByRole("switch")).toHaveCount(3);
  await expect(page.getByRole("radiogroup", { name: CADENCE })).toHaveCount(0);
  await expect(switchNamed(page, REPORT)).toBeFocused();
  await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
  await shot(page, "report-off-saved-1280");
  await page.reload();
  await expect(switchNamed(page, REPORT)).toHaveAttribute("aria-checked", "false");

  await switchNamed(page, REPORT).focus();
  await page.keyboard.press("Space");
  await expect(switchNamed(page, STRONG)).toHaveAttribute("aria-checked", "false");
  for (const name of [TOP_IN_REPORT, GOOD]) {
    await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "true");
  }
  await expect(page.getByRole("radio", { name: "Dagligen" })).toHaveAttribute("aria-checked", "true");
  await expect.poll(() => harness.settingsWrites).toEqual([
    { route: "PUT /api/v1/me/periodic-report-mail", body: { enabled: false } },
    { route: "PUT /api/v1/me/periodic-report-mail", body: { enabled: true } },
  ]);
});

test("the Branschbevakning consent writes only its own route, survives a reload", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true });

  await switchNamed(page, CRITERION).click();
  await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
  await page.reload();

  await expect(switchNamed(page, CRITERION)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", "false");
  expect(harness.settingsWrites).toEqual([
    { route: "PUT /api/v1/me/criterion-ad-mail-consent", body: { enabled: true } },
  ]);
});

const CHOICES_IN_THE_REPORT = [
  { grade: "good", name: GOOD, key: "goodMatchReportMailEnabled", route: "PUT /api/v1/me/good-match-report-mail" },
  { grade: "top", name: TOP_IN_REPORT, key: "topMatchReportMailEnabled", route: "PUT /api/v1/me/top-match-report-mail" },
] as const;

for (const { grade, name, key, route } of CHOICES_IN_THE_REPORT) {
  test(`a first yes to e-mail shows the ${grade} matches on without a reload, and turning them off lasts`, async ({ page }) => {
    await open(page, { backgroundMatchNotificationsEnabled: true });

    await switchNamed(page, MAIL).click();
    await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "true");
    await expect(switchNamed(page, MAIL)).toBeFocused();
    await shot(page, `first-yes-${grade}-1280`);

    await switchNamed(page, name).click();
    await expect.poll(() => harness.notificationSettings[key]).toBe(false);
    await switchNamed(page, MAIL).click();
    await expect.poll(() => harness.notificationSettings.notificationMailConsentEnabled).toBe(false);
    await switchNamed(page, MAIL).click();
    await expect.poll(() => harness.notificationSettings.notificationMailConsentEnabled).toBe(true);
    await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "false");
    await page.reload();
    await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "false");
    expect(harness.settingsWrites).toEqual([
      { route: "PUT /api/v1/me/notification-mail-consent", body: { enabled: true, textVersion: "3" } },
      { route, body: { enabled: false } },
      { route: "PUT /api/v1/me/notification-mail-consent", body: { enabled: false, textVersion: "3" } },
      { route: "PUT /api/v1/me/notification-mail-consent", body: { enabled: true, textVersion: "3" } },
    ]);
  });

  test(`the ${grade} matches are turned on by keyboard with the strong matches off, and a refusal is told under them`, async ({ page }) => {
    await open(page, {
      notificationMailConsentEnabled: true,
      backgroundMatchNotificationsEnabled: true,
      matchSummaryMailEnabled: false,
    });
    harness.refuseNextSettingsWrite = true;

    await switchNamed(page, name).focus();
    await page.keyboard.press("Space");
    await expect(refusal(page)).toBeVisible();
    await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "false");
    await expect(switchNamed(page, name)).toBeFocused();
    await shot(page, `${grade}-matches-refused-1280`);

    await page.keyboard.press("Space");
    await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
    await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", "true");
    await shot(page, `${grade}-matches-saved-strong-off-1280`);
  });
}

test("Toppmatch on with the strong matches off survives a reload, and its receipt shows", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });

  await switchNamed(page, STRONG).click();
  await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
  await shot(page, "receipt-1280");
  await page.reload();

  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, STRONG)).toHaveAttribute("aria-checked", "false");
  expect(harness.settingsWrites).toEqual([
    { route: "PUT /api/v1/me/match-summary-mail", body: { enabled: false } },
  ]);
});

test("a switch is busy while its own write is pending, and stays focused", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });
  harness.settingsWriteDelayMs = 1_500;

  await switchNamed(page, TOP).click();

  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-disabled", "true");
  await expect(switchNamed(page, TOP)).toBeFocused();
  await expect(switchNamed(page, STRONG)).not.toHaveAttribute("aria-disabled", "true");
  await shot(page, "pending-1280");
  await expect(switchNamed(page, TOP)).not.toHaveAttribute("aria-disabled", "true");
});

test("e-mail off and on again brings back the saved choices, across a reload", async ({ page }) => {
  await open(page, {
    notificationMailConsentEnabled: true,
    backgroundMatchNotificationsEnabled: true,
    matchSummaryMailEnabled: false,
  });

  await switchNamed(page, MAIL).click();
  await expect(switchNamed(page, TOP)).toHaveCount(0);
  await expect.poll(() => harness.notificationSettings.notificationMailConsentEnabled).toBe(false);
  await page.reload();
  await expect(switchNamed(page, MAIL)).toHaveAttribute("aria-checked", "false");

  await switchNamed(page, MAIL).click();
  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, STRONG)).toHaveAttribute("aria-checked", "false");
});

test("a refused save reverts the switch and says so under it", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });
  harness.refuseNextSettingsWrite = true;

  await switchNamed(page, TOP).click();

  await expect(refusal(page)).toBeVisible();
  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-checked", "true");
  await shot(page, "refused-1280");
});

test("a save refused with 429 says to wait", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, followedCompanyNotificationsEnabled: true });
  harness.refuseNextSettingsWrite = 429;

  await switchNamed(page, FOLLOW).click();

  await expect(page.getByRole("alert").filter({ hasText: "För många försök. Vänta en stund och försök igen." })).toBeVisible();
  await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", "true");
  await shot(page, "refused-429-1280");
});

for (const { enabled, width } of [
  { enabled: false, width: 1280 },
  { enabled: true, width: 375 },
]) {
  test(`with the session cookie gone, switching e-mail ${enabled ? "off" : "on"} says so under the switch at ${width} px`, async ({
    page,
    context,
  }) => {
    await page.setViewportSize({ width, height: width === 375 ? 667 : 900 });
    await open(page, { notificationMailConsentEnabled: enabled });
    await context.clearCookies({ name: SESSION_COOKIE });

    await switchNamed(page, MAIL).click();

    await expect(signedOut(page)).toBeVisible();
    await expect(switchNamed(page, MAIL)).toHaveAttribute("aria-checked", String(enabled));
    await expect(switchNamed(page, MAIL)).toBeFocused();
    await expect(page).toHaveURL(/\/mina-sidor\/notiser$/);
    expect(harness.settingsWrites).toEqual([]);
    await shot(page, `signed-out-email-${enabled ? "off" : "on"}-${width}`);

    await page.reload();
    await expect(page).toHaveURL(/\/logga-in\?next=%2Fmina-sidor%2Fnotiser$/);
  });
}

test("a refused e-mail-on that hides the focused switch leaves focus on the e-mail switch", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: false, backgroundMatchNotificationsEnabled: true });
  harness.refuseNextSettingsWrite = true;
  harness.settingsWriteDelayMs = 1_500;

  await switchNamed(page, MAIL).click();
  await switchNamed(page, TOP).focus();
  await expect(switchNamed(page, TOP)).toBeFocused();

  await expect(refusal(page)).toBeVisible();
  await expect(switchNamed(page, TOP)).toHaveCount(0);
  await expect(switchNamed(page, MAIL)).toBeFocused();
});

test("with the match consent off, only the e-mail consent's text speaks of matching (V45)", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, followedCompanyNotificationsEnabled: true });

  await expect(switchNamed(page, TOP)).toHaveCount(0);
  await expect(emailCard(page).getByText(/matchning/i)).toHaveCount(1);
  await expect(switchNamed(page, MAIL)).toHaveAccessibleDescription(/matchning/i);
  await expect(emailCard(page).getByRole("link")).toHaveCount(0);
  await shot(page, "consent-off-1280");
});

test("the line names Matchning, and its link leads to row 7 there", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });

  await expect(emailCard(page).getByText(WHERE, { exact: true })).toBeVisible();
  await expect(emailCard(page).getByRole("button")).toHaveCount(0);
  await emailCard(page).getByRole("link", { name: "Matchning" }).click();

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

for (const width of [1280, 375] as const) {
  for (const mail of [true, false]) {
    test(`captures the card in the dark theme at ${width} px with e-mail ${mail ? "on" : "off"}, on a background other than the light theme's`, async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await open(page, {
        notificationMailConsentEnabled: mail,
        backgroundMatchNotificationsEnabled: true,
        followedCompanyNotificationsEnabled: mail,
        criterionAdMailConsentEnabled: mail,
      });
      const card = emailCard(page);
      const background = () => card.evaluate((element) => getComputedStyle(element).backgroundColor);
      const light = await background();

      await page.evaluate(() => {
        document.documentElement.dataset.theme = "dark";
      });

      await expect.poll(background).not.toBe(light);
      // The menu fades between themes; a picture taken midway shows a contrast no user meets.
      await page.waitForTimeout(300);
      await shot(page, `dark-${mail ? "" : "email-off-"}${width}`);
    });
  }
}

// Row 7 on Matchning (#2402, security V46): its own group, first on the page, its own write.
test.describe("the match consent on Matchning", () => {
  for (const enabled of [false, true]) {
    test(`renders first on the page with the consent ${enabled ? "on" : "off"}`, async ({ page }) => {
      await openMatchning(page, { backgroundMatchNotificationsEnabled: enabled });

      await expect(page.getByRole("switch").first()).toHaveAccessibleName(MATCH);
      await expect(switchNamed(page, MATCH)).toHaveAttribute("aria-checked", String(enabled));
      await expect(page.getByRole("region", { name: "Bevakning av nya annonser" })).toBeVisible();
      await shot(page, `matchning-consent-${enabled ? "on" : "off"}-1280`);
    });
  }

  test("turning it off writes only its own route and takes the match mails off E-postnotiser", async ({ page }) => {
    await openMatchning(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });
    harness.settingsWriteDelayMs = 1_000;

    await switchNamed(page, MATCH).click();
    await expect(switchNamed(page, MATCH)).toHaveAttribute("aria-disabled", "true");
    await shot(page, "matchning-consent-pending-1280");
    await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
    expect(harness.settingsWrites).toEqual([{ route: CONSENT_ROUTE, body: { enabled: false } }]);

    await page.goto("/mina-sidor/notiser");
    await expect(switchNamed(page, MAIL)).toBeVisible();
    for (const name of [TOP, TOP_IN_REPORT, STRONG, GOOD]) await expect(switchNamed(page, name)).toHaveCount(0);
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

  test("with the session cookie gone, a change says so under the switch and writes nothing", async ({ page, context }) => {
    await openMatchning(page, { backgroundMatchNotificationsEnabled: true });
    await context.clearCookies({ name: SESSION_COOKIE });

    await switchNamed(page, MATCH).click();

    await expect(signedOut(page)).toBeVisible();
    await expect(switchNamed(page, MATCH)).toHaveAttribute("aria-checked", "true");
    expect(harness.settingsWrites).toEqual([]);
    await shot(page, "matchning-consent-signed-out-1280");
  });
});
