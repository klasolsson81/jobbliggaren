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
 * #1665: the good matches in the report (row 23), turned on by a first yes to e-mail and shown so without a reload.
 * The Branschbevakning mail consent (row 22). With e-mail off the card shows the e-mail switch alone.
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
const TOP = "Toppmatchningar via e-post";
const SUMMARY = "Matchningar i rapporten";
const GOOD = "Bra matchningar i rapporten";
const FOLLOW = "Nya annonser via e-post";
const CRITERION = "Branschbevakningar via e-post";
const CADENCE = "Hur ofta";
const WITHDRAW_FOLLOW = "Stäng av mejl om företag du följer";
const WITHDRAW_CRITERION = "Stäng av mejl om branschbevakningar";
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
  await page.screenshot({ path: join(dir, `${name}.png`), fullPage: true });
}

const STATES: ReadonlyArray<{
  name: string;
  settings: Partial<NotificationSettings>;
  mailTypeSwitches: 0 | 1;
  follow: 0 | 1;
  criterion: 0 | 1;
  cadence: boolean;
}> = [
  { name: "new-account", settings: {}, mailTypeSwitches: 0, follow: 0, criterion: 0, cadence: false },
  {
    name: "email-on-matching-off",
    settings: { notificationMailConsentEnabled: true },
    mailTypeSwitches: 0,
    follow: 1,
    criterion: 1,
    cadence: false,
  },
  {
    name: "all-on",
    settings: {
      notificationMailConsentEnabled: true,
      backgroundMatchNotificationsEnabled: true,
      goodMatchReportMailEnabled: true,
      followedCompanyNotificationsEnabled: true,
      criterionAdMailConsentEnabled: true,
    },
    mailTypeSwitches: 1,
    follow: 1,
    criterion: 1,
    cadence: true,
  },
  {
    name: "good-matches-off",
    settings: { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true },
    mailTypeSwitches: 1,
    follow: 1,
    criterion: 1,
    cadence: true,
  },
  {
    name: "toppmatch-on-summary-off",
    settings: {
      notificationMailConsentEnabled: true,
      backgroundMatchNotificationsEnabled: true,
      matchSummaryMailEnabled: false,
    },
    mailTypeSwitches: 1,
    follow: 1,
    criterion: 1,
    cadence: false,
  },
  {
    name: "cadence-via-follow-only",
    settings: { notificationMailConsentEnabled: true, followedCompanyNotificationsEnabled: true },
    mailTypeSwitches: 0,
    follow: 1,
    criterion: 1,
    cadence: true,
  },
  {
    name: "email-off-with-saved-choices",
    settings: {
      notificationMailConsentEnabled: false,
      backgroundMatchNotificationsEnabled: true,
      followedCompanyNotificationsEnabled: true,
      criterionAdMailConsentEnabled: true,
    },
    mailTypeSwitches: 0,
    follow: 0,
    criterion: 0,
    cadence: false,
  },
  {
    name: "email-off-branschbevakning-on",
    settings: { criterionAdMailConsentEnabled: true },
    mailTypeSwitches: 0,
    follow: 0,
    criterion: 0,
    cadence: false,
  },
  {
    name: "email-off-follow-on",
    settings: { followedCompanyNotificationsEnabled: true },
    mailTypeSwitches: 0,
    follow: 0,
    criterion: 0,
    cadence: false,
  },
  {
    name: "branschbevakning-on",
    settings: MAIL_AND_ROW_22,
    mailTypeSwitches: 0,
    follow: 1,
    criterion: 1,
    cadence: true,
  },
];

for (const width of [1280, 1920, 3440, 375] as const) {
  for (const state of STATES) {
    test(`renders ${state.name} at ${width} px`, async ({ page }) => {
      await page.setViewportSize({ width, height: width === 375 ? 667 : 900 });
      await open(page, state.settings);

      await expect(switchNamed(page, MAIL)).toHaveAttribute(
        "aria-checked",
        String(state.settings.notificationMailConsentEnabled ?? false),
      );
      await expect(switchNamed(page, TOP)).toHaveCount(state.mailTypeSwitches);
      await expect(switchNamed(page, SUMMARY)).toHaveCount(state.mailTypeSwitches);
      await expect(switchNamed(page, GOOD)).toHaveCount(state.mailTypeSwitches);
      await expect(switchNamed(page, FOLLOW)).toHaveCount(state.follow);
      await expect(switchNamed(page, CRITERION)).toHaveCount(state.criterion);
      // Row 7 and the bell's switches are not on this page (#2402).
      await expect(switchNamed(page, MATCH)).toHaveCount(0);
      await expect(page.getByRole("switch", { name: /notis i appen/ })).toHaveCount(0);
      await expect(emailCard(page).getByText(WHERE, { exact: true })).toHaveCount(state.mailTypeSwitches);
      await expect(page.getByRole("radiogroup", { name: CADENCE })).toHaveCount(state.cadence ? 1 : 0);
      const { notificationMailConsentEnabled: mail, followedCompanyNotificationsEnabled, criterionAdMailConsentEnabled } =
        state.settings;
      for (const [name, on] of [
        [WITHDRAW_FOLLOW, followedCompanyNotificationsEnabled],
        [WITHDRAW_CRITERION, criterionAdMailConsentEnabled],
      ] as const) {
        await expect(emailCard(page).getByRole("button", { name })).toHaveCount(!mail && on ? 1 : 0);
      }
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
        followedCompanyNotificationsEnabled: true,
        criterionAdMailConsentEnabled: true,
      });

      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      expect(overflow).toBeLessThanOrEqual(0);
    });
  }
}

test("e-mail off by keyboard leaves the e-mail switch alone, focused, and withdraws nothing else", async ({ page }) => {
  await open(page, {
    notificationMailConsentEnabled: true,
    backgroundMatchNotificationsEnabled: true,
    followedCompanyNotificationsEnabled: true,
    criterionAdMailConsentEnabled: true,
  });

  await switchNamed(page, MAIL).focus();
  await page.keyboard.press("Space");

  await expect(emailCard(page).getByRole("switch")).toHaveCount(1);
  await expect(page.getByRole("radiogroup", { name: CADENCE })).toHaveCount(0);
  await expect(switchNamed(page, MAIL)).toBeFocused();
  await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
  await expect(switchNamed(page, MAIL)).toBeFocused();
  expect(harness.settingsWrites).toHaveLength(1);
  expect(harness.notificationSettings).toMatchObject({
    notificationMailConsentEnabled: false,
    followedCompanyNotificationsEnabled: true,
    criterionAdMailConsentEnabled: true,
  });

  await page.reload();
  await expect(emailCard(page).getByRole("switch")).toHaveCount(1);
  await switchNamed(page, MAIL).focus();
  await page.keyboard.press("Space");
  await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, CRITERION)).toHaveAttribute("aria-checked", "true");
});

test("each consent is withdrawn by keyboard while e-mail is off, and focus goes to the e-mail switch", async ({ page }) => {
  await open(page, { followedCompanyNotificationsEnabled: true, criterionAdMailConsentEnabled: true });

  for (const name of [WITHDRAW_FOLLOW, WITHDRAW_CRITERION]) {
    const button = emailCard(page).getByRole("button", { name });
    await button.focus();
    await page.keyboard.press("Enter");
    await expect(button).toHaveCount(0);
    await expect(switchNamed(page, MAIL)).toBeFocused();
  }

  expect(harness.settingsWrites).toEqual([
    { route: "PUT /api/v1/me/followed-company-notification-consent", body: { enabled: false } },
    { route: "PUT /api/v1/me/criterion-ad-mail-consent", body: { enabled: false } },
  ]);
  await page.reload();
  await expect(switchNamed(page, MAIL)).toHaveAttribute("aria-checked", "false");
  await expect(emailCard(page).getByRole("button")).toHaveCount(0);
});

test("a refused withdrawal keeps the line and says so under it", async ({ page }) => {
  await open(page, { criterionAdMailConsentEnabled: true });
  harness.refuseNextSettingsWrite = true;

  await emailCard(page).getByRole("button", { name: WITHDRAW_CRITERION }).click();

  await expect(refusal(page)).toBeVisible();
  await expect(emailCard(page).getByRole("button", { name: WITHDRAW_CRITERION })).toBeVisible();
  await shot(page, "withdraw-refused-1280");
});

test("the Branschbevakning consent writes only its own route, survives a reload and shows the cadence", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true });
  await expect(page.getByRole("radiogroup", { name: CADENCE })).toHaveCount(0);

  await switchNamed(page, CRITERION).click();
  await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
  await expect(page.getByRole("radiogroup", { name: CADENCE })).toBeVisible();
  await page.reload();

  await expect(switchNamed(page, CRITERION)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, FOLLOW)).toHaveAttribute("aria-checked", "false");
  expect(harness.settingsWrites).toEqual([
    { route: "PUT /api/v1/me/criterion-ad-mail-consent", body: { enabled: true } },
  ]);
});

test("a first yes to e-mail shows the good matches on without a reload, and turning them off lasts", async ({ page }) => {
  await open(page, { backgroundMatchNotificationsEnabled: true });

  await switchNamed(page, MAIL).click();
  await expect(switchNamed(page, GOOD)).toHaveAttribute("aria-checked", "true");
  await expect(switchNamed(page, MAIL)).toBeFocused();
  await shot(page, "first-yes-1280");

  await switchNamed(page, GOOD).click();
  await expect.poll(() => harness.notificationSettings.goodMatchReportMailEnabled).toBe(false);
  await switchNamed(page, MAIL).click();
  await expect.poll(() => harness.notificationSettings.notificationMailConsentEnabled).toBe(false);
  await switchNamed(page, MAIL).click();
  await expect.poll(() => harness.notificationSettings.notificationMailConsentEnabled).toBe(true);
  await expect(switchNamed(page, GOOD)).toHaveAttribute("aria-checked", "false");
  await page.reload();
  await expect(switchNamed(page, GOOD)).toHaveAttribute("aria-checked", "false");
  expect(harness.settingsWrites).toEqual([
    { route: "PUT /api/v1/me/notification-mail-consent", body: { enabled: true, textVersion: "2" } },
    { route: "PUT /api/v1/me/good-match-report-mail", body: { enabled: false } },
    { route: "PUT /api/v1/me/notification-mail-consent", body: { enabled: false, textVersion: "2" } },
    { route: "PUT /api/v1/me/notification-mail-consent", body: { enabled: true, textVersion: "2" } },
  ]);
});

test("the good matches are turned on by keyboard with the summary off, and a refusal is told under them", async ({ page }) => {
  await open(page, {
    notificationMailConsentEnabled: true,
    backgroundMatchNotificationsEnabled: true,
    matchSummaryMailEnabled: false,
  });
  harness.refuseNextSettingsWrite = true;

  await switchNamed(page, GOOD).focus();
  await page.keyboard.press("Space");
  await expect(refusal(page)).toBeVisible();
  await expect(switchNamed(page, GOOD)).toHaveAttribute("aria-checked", "false");
  await expect(switchNamed(page, GOOD)).toBeFocused();
  await shot(page, "good-matches-refused-1280");

  await page.keyboard.press("Space");
  await expect(page.getByText(/^Sparat \d{2}:\d{2}$/)).toBeVisible();
  await expect(switchNamed(page, GOOD)).toHaveAttribute("aria-checked", "true");
  await shot(page, "good-matches-saved-summary-off-1280");
});

test("Toppmatch on with the summary off survives a reload, and its receipt shows", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });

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

test("a switch is busy while its own write is pending, and stays focused", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });
  harness.settingsWriteDelayMs = 1_500;

  await switchNamed(page, TOP).click();

  await expect(switchNamed(page, TOP)).toHaveAttribute("aria-disabled", "true");
  await expect(switchNamed(page, TOP)).toBeFocused();
  await expect(switchNamed(page, SUMMARY)).not.toHaveAttribute("aria-disabled", "true");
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
  await expect(switchNamed(page, SUMMARY)).toHaveAttribute("aria-checked", "false");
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

  await expect(page.getByRole("region", { name: "Matchningar" })).toHaveCount(0);
  await expect(emailCard(page).getByText(/matchning/i)).toHaveCount(1);
  await expect(switchNamed(page, MAIL)).toHaveAccessibleDescription(/matchning/i);
  await expect(emailCard(page).getByRole("link")).toHaveCount(0);
  await shot(page, "consent-off-1280");
});

test("the line names Matchning, and its link leads to row 7 there", async ({ page }) => {
  await open(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });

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

for (const width of [1280, 375] as const) {
  for (const mail of [true, false]) {
    test(`captures the card in the dark theme at ${width} px with e-mail ${mail ? "on" : "off"}, on a background other than the light theme's`, async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await open(page, {
        notificationMailConsentEnabled: mail,
        backgroundMatchNotificationsEnabled: true,
        followedCompanyNotificationsEnabled: true,
        criterionAdMailConsentEnabled: true,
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

// The signed line is one string; the page must not split "e-postnotiser" after its hyphen.
for (const width of [1280, 375, 320] as const) {
  test(`"e-postnotiser" stands on one line in both consent lines at ${width} px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 });
    await open(page, { followedCompanyNotificationsEnabled: true, criterionAdMailConsentEnabled: true });

    const words = emailCard(page).getByText("e-postnotiser", { exact: true });
    await expect(words).toHaveCount(2);
    for (const word of await words.all()) {
      expect(await word.evaluate((element) => element.getClientRects().length)).toBe(1);
    }
  });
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

  test("turning it off writes only its own route and takes the Matchningar group off E-postnotiser", async ({ page }) => {
    await openMatchning(page, { notificationMailConsentEnabled: true, backgroundMatchNotificationsEnabled: true });
    harness.settingsWriteDelayMs = 1_000;

    await switchNamed(page, MATCH).click();
    await expect(switchNamed(page, MATCH)).toHaveAttribute("aria-disabled", "true");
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
