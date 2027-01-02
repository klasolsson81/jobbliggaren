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
 * /mina-sidor/notiser in a real browser (#1665, ADR 0217): six mails with one switch each, all of them always shown, and
 * how often the report comes while anything is in it. The first yes to a mail about matches turns the watch for new ads
 * on in the same act, and moves no row. The values survive a reload, a refused write reverts under its own switch, and
 * the card never scrolls sideways at phone widths.
 *
 * #2402: the page holds none of the bell's switches, and row 7, the watch, is given and withdrawn on Matchning, first on
 * that page (security V46). Withdrawn there, it ends the four mails about matches and no other.
 *
 * #2429: on a page still open after its session cookie is gone, a switch says so itself and writes nothing.
 *
 * #2404: the welcome guide's step writes the same mails, and the watch before them.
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

/** What Översikt and the guide read that the harness does not answer: no CV to propose from, and no live count. */
const GUIDE_READS = ["GET /api/v1/resumes", "GET /api/v1/resumes/parsed/proposal-source", "POST /api/v1/me/match-count-preview"];
let answeredWithout: ReadonlyArray<string> = [];

test.afterEach(() => {
  const misses = harness.misses.filter((route) => !answeredWithout.includes(route));
  answeredWithout = [];
  expect(misses, "the page read a backend route the harness does not answer").toEqual([]);
});

const MATCH = "Bevaka nya annonser åt mig";
const TOP = "Toppmatchningar direkt";
const STRONG = "Starka matchningar";
const FOLLOW = "Företag du följer";
const CADENCE = "Hur ofta";
const WATCH_OFF = /^Slår du på ett mejl om matchningar samtycker du också till .+ Då raderas listan direkt\.$/;
const WATCH_ON = "Vi bevakar nya annonser åt dig. Du stänger av det under Matchning.";
const WATCH_IS_OFF = "Ändringen sparades inte, eftersom bevakningen är av. Läs texten överst och försök igen.";
const SAVED = /^Sparat \d{2}:\d{2}$/;
const CONSENT_ROUTE = "PUT /api/v1/me/background-match-notification-consent";
const MAIL_ROUTE = "PATCH /api/v1/me/mail-choices";

/** The six switches in the card's order: the profile's field, and whether the mail is about matches. */
const MAILS = [
  { name: TOP, field: "topMatchMailEnabled", match: true },
  { name: "Toppmatchningar", field: "topMatchReportMailEnabled", match: true },
  { name: STRONG, field: "strongMatchReportMailEnabled", match: true },
  { name: "Bra matchningar", field: "goodMatchReportMailEnabled", match: true },
  { name: FOLLOW, field: "followedCompanyNotificationsEnabled", match: false },
  { name: "Branschbevakningar", field: "criterionAdMailConsentEnabled", match: false },
] as const;

const switchNamed = (page: Page, name: string) => page.getByRole("switch", { name, exact: true });
const refusal = (page: Page) =>
  page.getByRole("alert").filter({ hasText: "Ändringen kunde inte sparas. Försök igen." });
const signedOut = (page: Page) =>
  page.getByRole("alert").filter({ hasText: "Du är inte inloggad längre. Logga in och försök igen." });
const emailCard = (page: Page) => page.locator("section.jp-card").filter({ has: switchNamed(page, TOP) });
const cadence = (page: Page) => page.getByRole("radiogroup", { name: CADENCE });

/** Each switch's top edge, in the card's order, from the page's top: a row that moves is seen also after a scroll. */
const rows = (page: Page) =>
  emailCard(page)
    .getByRole("switch")
    .evaluateAll((switches) => switches.map((one) => Math.round(one.getBoundingClientRect().top + window.scrollY)));

const sideways = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

async function expectMails(page: Page, settings: NotificationSettings) {
  for (const { name, field } of MAILS)
    await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", String(settings[field]));
}

async function open(page: Page, settings: Partial<NotificationSettings>) {
  harness.notificationSettings = { ...DEFAULT_NOTIFICATION_SETTINGS, ...settings };
  await page.goto("/mina-sidor/notiser");
  await expect(switchNamed(page, TOP)).toBeVisible();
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

const WATCHING: Partial<NotificationSettings> = { backgroundMatchNotificationsEnabled: true };
const ALL_ON: Partial<NotificationSettings> = {
  ...WATCHING,
  topMatchMailEnabled: true,
  topMatchReportMailEnabled: true,
  strongMatchReportMailEnabled: true,
  goodMatchReportMailEnabled: true,
  followedCompanyNotificationsEnabled: true,
  criterionAdMailConsentEnabled: true,
};

const STATES: ReadonlyArray<{ name: string; settings: Partial<NotificationSettings>; report: boolean }> = [
  { name: "new-account", settings: {}, report: false },
  { name: "watch-on-no-mail", settings: WATCHING, report: false },
  { name: "only-followed-companies", settings: { followedCompanyNotificationsEnabled: true }, report: true },
  { name: "all-on", settings: ALL_ON, report: true },
];

for (const width of [1280, 1920, 3440, 375] as const) {
  for (const { name, settings, report } of STATES) {
    test(`renders ${name} at ${width} px`, async ({ page }) => {
      await page.setViewportSize({ width, height: width === 375 ? 667 : 900 });
      await open(page, settings);

      await expect(emailCard(page).getByRole("switch")).toHaveCount(MAILS.length);
      await expectMails(page, harness.notificationSettings);
      await expect(emailCard(page).getByText(WATCH_OFF)).toHaveCount(settings.backgroundMatchNotificationsEnabled ? 0 : 1);
      await expect(emailCard(page).getByText(WATCH_ON, { exact: true })).toHaveCount(
        settings.backgroundMatchNotificationsEnabled ? 1 : 0,
      );
      await expect(cadence(page)).toHaveCount(report ? 1 : 0);
      // Row 7 and the bell's switches are not on this page (#2402).
      await expect(switchNamed(page, MATCH)).toHaveCount(0);
      await expect(page.getByRole("switch", { name: /notis i appen/ })).toHaveCount(0);
      await expect(emailCard(page).getByRole("button")).toHaveCount(0);
      await shot(page, `${name}-${width}`);
    });
  }
}

for (const width of [1280, 375] as const) {
  for (const { name, settings } of STATES) {
    test(`captures ${name} in the dark theme at ${width} px, on a background other than the light theme's`, async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await open(page, settings);
      const card = emailCard(page);
      const background = () => card.evaluate((element) => getComputedStyle(element).backgroundColor);
      const light = await background();

      await page.evaluate(() => {
        document.documentElement.dataset.theme = "dark";
      });

      await expect.poll(background).not.toBe(light);
      // The menu fades between themes; a picture taken midway shows a contrast no user meets.
      await page.waitForTimeout(300);
      await shot(page, `dark-${name}-${width}`);
    });
  }
}

for (const width of [320, 375] as const) {
  for (const { name, settings } of STATES) {
    test(`the page does not scroll sideways at ${width} px with ${name}`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      await open(page, settings);

      expect(await sideways(page)).toBeLessThanOrEqual(0);
    });
  }
}

// The switches' press areas are 44 px there, so closer rows would take each other's presses.
test("the switches stand at least 44 px apart on a phone", async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 667 });
  for (const { name, settings } of STATES) {
    await open(page, settings);
    const tops = await rows(page);
    const gaps = tops.slice(1).map((top, i) => top - tops[i]!);
    expect(gaps).toHaveLength(MAILS.length - 1);
    expect(Math.min(...gaps), name).toBeGreaterThanOrEqual(44);
  }
});

test("the menu names the page E-postnotiser and marks it current at 900 px", async ({ page }) => {
  await page.setViewportSize({ width: 900, height: 900 });
  await open(page, WATCHING);

  const nav = page.getByRole("navigation", { name: "Mina sidor" });
  await expect(nav.locator('[aria-current="page"]')).toHaveText("E-postnotiser");
  await expect(page.getByRole("heading", { level: 2, name: "E-postnotiser" })).toBeVisible();
  await shot(page, "menu-900");
});

for (const width of [1280, 375] as const) {
  test(`the first yes, by keyboard, turns the watch on and moves no row at ${width} px, and both last`, async ({ page }) => {
    await page.setViewportSize({ width, height: width === 375 ? 667 : 900 });
    await open(page, {});
    harness.settingsWriteDelayMs = 1_000;
    const before = await rows(page);

    await switchNamed(page, STRONG).focus();
    await page.keyboard.press("Space");
    await expect(switchNamed(page, STRONG)).toHaveAttribute("aria-disabled", "true");
    await expect(cadence(page)).toBeVisible();
    expect(await rows(page)).toEqual(before);
    await shot(page, `first-yes-pending-${width}`);

    await expect(page.getByText(SAVED)).toBeVisible();
    await expect(switchNamed(page, STRONG)).not.toHaveAttribute("aria-disabled", "true");
    await expect(switchNamed(page, STRONG)).toBeFocused();
    // The receipt stands under the switch pressed, so the rows down to it are where they were.
    expect((await rows(page)).slice(0, 3)).toEqual(before.slice(0, 3));
    await expect(emailCard(page).getByText(WATCH_OFF)).toHaveCount(1);
    await shot(page, `first-yes-saved-${width}`);
    expect(harness.settingsWrites).toEqual([
      { route: MAIL_ROUTE, body: { strongMatchInReport: true, grantsWatch: true } },
    ]);

    const stored = { ...DEFAULT_NOTIFICATION_SETTINGS, ...WATCHING, strongMatchReportMailEnabled: true };
    expect(harness.notificationSettings).toEqual(stored);
    await page.reload();
    await expectMails(page, stored);
    await expect(emailCard(page).getByText(WATCH_ON, { exact: true })).toBeVisible();
  });
}

test("a mail that is not about matches turns on without the watch, and lasts", async ({ page }) => {
  await open(page, {});

  await switchNamed(page, FOLLOW).click();
  await expect(page.getByText(SAVED)).toBeVisible();
  await page.getByRole("radio", { name: "Dagligen" }).click();
  await expect.poll(() => harness.notificationSettings.digestCadence).toBe("Daily");

  expect(harness.settingsWrites).toEqual([
    { route: MAIL_ROUTE, body: { followedCompany: true, grantsWatch: false } },
    { route: "PUT /api/v1/me/digest-cadence", body: { cadence: "Daily" } },
  ]);
  expect(harness.notificationSettings.backgroundMatchNotificationsEnabled).toBe(false);
  await page.reload();
  await expectMails(page, { ...DEFAULT_NOTIFICATION_SETTINGS, followedCompanyNotificationsEnabled: true });
  await expect(page.getByRole("radio", { name: "Dagligen" })).toHaveAttribute("aria-checked", "true");
});

test("every mail turned off lasts, and leaves the watch on", async ({ page }) => {
  await open(page, ALL_ON);

  for (const { name, field } of MAILS) {
    await switchNamed(page, name).click();
    await expect.poll(() => harness.notificationSettings[field]).toBe(false);
  }

  await expect(cadence(page)).toHaveCount(0);
  await page.reload();
  await expectMails(page, DEFAULT_NOTIFICATION_SETTINGS);
  expect(harness.notificationSettings).toEqual({ ...DEFAULT_NOTIFICATION_SETTINGS, ...WATCHING });
});

// The watch was turned off in another tab while this page still shows it as on.
test("a yes refused because the watch is off says so, shows the text that covers it, and the next yes counts", async ({ page }) => {
  await open(page, WATCHING);
  harness.notificationSettings = { ...DEFAULT_NOTIFICATION_SETTINGS };

  await switchNamed(page, TOP).focus();
  await page.keyboard.press("Space");

  await expect(page.getByRole("alert").filter({ hasText: WATCH_IS_OFF })).toBeVisible();
  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-checked", "false");
  await expect(switchNamed(page, TOP)).toBeFocused();
  await expect(emailCard(page).getByText(WATCH_OFF)).toBeVisible();
  await shot(page, "watch-is-off-1280");
  await page.setViewportSize({ width: 375, height: 667 });
  await shot(page, "watch-is-off-375");

  await page.keyboard.press("Space");
  await expect(page.getByText(SAVED)).toBeVisible();
  await expect(page.getByText(WATCH_IS_OFF)).toHaveCount(0);
  expect(harness.settingsWrites).toEqual([
    { route: MAIL_ROUTE, body: { topMatch: true, grantsWatch: false } },
    { route: MAIL_ROUTE, body: { topMatch: true, grantsWatch: true } },
  ]);
  expect(harness.notificationSettings).toEqual({
    ...DEFAULT_NOTIFICATION_SETTINGS, ...WATCHING, topMatchMailEnabled: true,
  });
});

test("a refused save reverts the switch and says so under it", async ({ page }) => {
  await open(page, ALL_ON);
  harness.refuseNextSettingsWrite = true;

  await switchNamed(page, TOP).click();

  await expect(refusal(page)).toBeVisible();
  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, TOP)).toBeFocused();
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

test("a refused yes that takes the focused cadence away leaves focus on its switch", async ({ page }) => {
  await open(page, {});
  harness.refuseNextSettingsWrite = true;
  harness.settingsWriteDelayMs = 1_500;

  await switchNamed(page, FOLLOW).click();
  const weekly = page.getByRole("radio", { name: "Veckovis" });
  await weekly.focus();
  await expect(weekly).toBeFocused();

  await expect(refusal(page)).toBeVisible();
  await expect(cadence(page)).toHaveCount(0);
  await expect(switchNamed(page, FOLLOW)).toBeFocused();
});

for (const { enabled, width } of [
  { enabled: false, width: 1280 },
  { enabled: true, width: 375 },
]) {
  test(`with the session cookie gone, switching a mail ${enabled ? "off" : "on"} says so under the switch at ${width} px`, async ({
    page,
    context,
  }) => {
    await page.setViewportSize({ width, height: width === 375 ? 667 : 900 });
    await open(page, { followedCompanyNotificationsEnabled: enabled });
    await context.clearCookies({ name: SESSION_COOKIE });

    await switchNamed(page, FOLLOW).click();

    await expect(signedOut(page)).toBeVisible();
    await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", String(enabled));
    await expect(switchNamed(page, FOLLOW)).toBeFocused();
    await expect(page).toHaveURL(/\/mina-sidor\/notiser$/);
    expect(harness.settingsWrites).toEqual([]);
    await shot(page, `signed-out-mail-${enabled ? "off" : "on"}-${width}`);

    await page.reload();
    await expect(page).toHaveURL(/\/logga-in\?next=%2Fmina-sidor%2Fnotiser$/);
  });
}

test("the text about the watch leads to row 7 on Matchning", async ({ page }) => {
  await open(page, WATCHING);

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

  test("turning it off writes only its own route, and ends the mails about matches and no other", async ({ page }) => {
    await openMatchning(page, ALL_ON);
    harness.settingsWriteDelayMs = 1_000;

    await switchNamed(page, MATCH).click();
    await expect(switchNamed(page, MATCH)).toHaveAttribute("aria-disabled", "true");
    await shot(page, "matchning-consent-pending-1280");
    await expect(page.getByText(SAVED)).toBeVisible();
    expect(harness.settingsWrites).toEqual([{ route: CONSENT_ROUTE, body: { enabled: false } }]);

    await page.getByRole("navigation", { name: "Mina sidor" }).getByRole("link", { name: "E-postnotiser" }).click();
    await expect(switchNamed(page, TOP)).toBeVisible();
    for (const { name, match } of MAILS)
      await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", String(!match));
    await expect(emailCard(page).getByText(WATCH_OFF)).toBeVisible();
    await expect(cadence(page)).toBeVisible();
    await shot(page, "after-watch-off-1280");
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

// #2404, ADR 0217: the welcome guide asks for the watch and two mails, and writes them when the user saves.
test.describe("the welcome guide's step", () => {
  const STEP = "Bevakning och e-post";
  const GUIDE_REPORT = "Matchningar i rapporten";

  /** Opens the guide and walks to the step with the button every width has. */
  async function openStep(page: Page) {
    answeredWithout = GUIDE_READS;
    harness.occupationStated = false;
    await page.goto("/oversikt?matchsetup=1");
    const guide = page.getByRole("dialog");
    await guide.getByRole("button", { name: "Fortsätt", exact: true }).click();
    const heading = guide.getByRole("heading", { name: STEP, exact: true });
    for (let step = 1; step < 5; step++) await guide.getByRole("button", { name: "Nästa", exact: true }).click();
    await expect(heading).toBeVisible();
    return guide;
  }

  for (const width of [1280, 375] as const) {
    test(`a mail turns the watch on in view, and the watch off takes both mails, at ${width} px`, async ({ page }) => {
      await page.setViewportSize({ width, height: width === 375 ? 812 : 900 });
      await openStep(page);
      const names = [MATCH, TOP, GUIDE_REPORT];
      const expectValues = async (...values: boolean[]) => {
        for (const [i, name] of names.entries())
          await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", String(values[i]));
      };
      await expectValues(false, false, false);
      await shot(page, `guide-off-${width}`);

      await switchNamed(page, GUIDE_REPORT).click();
      await expectValues(true, false, true);
      await expect(cadence(page)).toBeVisible();
      await shot(page, `guide-report-on-${width}`);
      await switchNamed(page, TOP).click();
      await expectValues(true, true, true);

      await switchNamed(page, MATCH).click();
      await expectValues(false, false, false);
      await expect(cadence(page)).toHaveCount(0);
      expect(await sideways(page)).toBeLessThanOrEqual(0);
      expect(harness.settingsWrites).toEqual([]);
    });
  }

  test("saved, it turns the watch on before the mails, and E-postnotiser shows them", async ({ page }) => {
    const guide = await openStep(page);
    await switchNamed(page, TOP).click();
    await switchNamed(page, GUIDE_REPORT).click();
    await page.getByRole("radio", { name: "Dagligen" }).click();
    await guide.getByRole("button", { name: "Nästa", exact: true }).click();
    await expect(guide.getByRole("region", { name: "BEVAKNING OCH E-POST" }).getByRole("listitem")).toHaveText([
      `${MATCH}: På`, `${TOP}: På`, `${GUIDE_REPORT}: På`, `${CADENCE}: Dagligen`,
    ]);
    await shot(page, "guide-review-1280");

    await guide.getByRole("button", { name: "Spara dina val" }).click();
    await expect(guide.getByRole("heading", { name: "Dina val är sparade" })).toBeVisible();
    await shot(page, "guide-done-1280");
    expect(harness.settingsWrites).toEqual([
      { route: "PUT /api/v1/me/digest-cadence", body: { cadence: "Daily" } },
      { route: CONSENT_ROUTE, body: { enabled: true } },
      { route: MAIL_ROUTE, body: { topMatch: true, grantsWatch: true } },
      {
        route: MAIL_ROUTE,
        body: { topMatchInReport: true, strongMatchInReport: true, goodMatchInReport: true, grantsWatch: true },
      },
    ]);

    await guide.getByRole("link", { name: "E-postnotiser" }).click();
    await expect(page).toHaveURL(/\/mina-sidor\/notiser$/);
    for (const { name, match } of MAILS)
      await expect(switchNamed(page, name)).toHaveAttribute("aria-checked", String(match));
    await expect(page.getByRole("radio", { name: "Dagligen" })).toHaveAttribute("aria-checked", "true");
  });
});
