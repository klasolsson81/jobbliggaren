import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page } from "@playwright/test";
import { ADS, CHIP_PLACES } from "./fixtures";
import { APP_ORIGIN, SESSION_COOKIE, SESSION_ID, startHarness, type Harness } from "./servers";

/**
 * #2366 — the /jobb chip panel in a real browser: a lens click keeps the pressed chip's own DOM node and its focus
 * through the navigation it starts, "Alla" restores the row, and the set-aside chips survive opening and closing an
 * ad and moving to page 2. Run with `pnpm exec playwright test -c playwright.job-modal.config.ts`.
 *
 * With VISUAL_SHOTS_DIR set, the panel's states are also saved as screenshots for the design verdict.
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

const { goteborg, molndal, partille } = CHIP_PLACES;
const THREE_PLACES = `/jobb?municipality=${goteborg.conceptId}.${molndal.conceptId}.${partille.conceptId}`;

const panel = (page: Page) => page.getByRole("group", { name: "Aktiva sökord och filter" });
const ortRow = (page: Page) => panel(page).getByRole("group", { name: "Ort", exact: true });
const results = (page: Page) => page.locator("#main section[aria-labelledby='jobb-results-title']");

async function shot(page: Page, name: string) {
  const dir = process.env.VISUAL_SHOTS_DIR;
  if (!dir) return;
  mkdirSync(dir, { recursive: true });
  await results(page).screenshot({ path: join(dir, `${name}.png`) });
}

/** The results have loaded once the page's own region has announced the count. */
async function loaded(page: Page) {
  await expect(results(page).getByRole("status")).toContainText("träffar");
}

test("a lens click keeps the same focused node through the navigation, and Alla restores the row", async ({ page }) => {
  await page.goto(THREE_PLACES);
  await loaded(page);
  const alla = ortRow(page).getByRole("button", { name: "Alla 3" });
  await expect(alla).toHaveAttribute("aria-pressed", "true");
  await shot(page, "chip-panel-all-state");

  const molndalChip = ortRow(page).getByRole("button", { name: molndal.label });
  await molndalChip.focus();
  const node = await molndalChip.elementHandle();
  await page.keyboard.press("Enter");
  await page.waitForURL(/parkedMunicipality=/);
  await loaded(page);

  await expect(molndalChip).toHaveAttribute("aria-pressed", "true");
  await expect(alla).toHaveAttribute("aria-pressed", "false");
  expect(await node!.evaluate((el) => el.isConnected && el === document.activeElement)).toBe(true);
  expect(new URL(page.url()).searchParams.get("municipality")).toBe(molndal.conceptId);
  await shot(page, "chip-panel-narrowed-focused");

  await alla.click();
  await page.waitForURL((url) => !url.search.includes("parked"));
  await loaded(page);
  await expect(alla).toHaveAttribute("aria-pressed", "true");
  expect(new URL(page.url()).searchParams.get("municipality")?.split(".").sort()).toEqual(
    [goteborg.conceptId, molndal.conceptId, partille.conceptId].sort(),
  );
});

test("opening and closing an ad keeps the set-aside chips", async ({ page }) => {
  await page.goto(THREE_PLACES);
  await loaded(page);
  await ortRow(page).getByRole("button", { name: molndal.label }).click();
  await page.waitForURL(/parkedMunicipality=/);
  await loaded(page);
  const narrowed = page.url();

  await page.locator(`a[href^="/jobb/${ADS.open.id}"]`).filter({ hasText: ADS.open.title }).click();
  const modal = page.getByRole("dialog", { name: ADS.open.title });
  await expect(modal).toContainText("Öppna annonsen");
  await modal.getByRole("button", { name: "Stäng" }).click();

  await expect(page).toHaveURL(narrowed);
  await expect(ortRow(page).getByRole("button", { name: molndal.label })).toHaveAttribute("aria-pressed", "true");
});

test("page 2 keeps the set-aside chips", async ({ page }) => {
  harness.listTotalCount = 45;
  await page.goto(THREE_PLACES);
  await loaded(page);
  await ortRow(page).getByRole("button", { name: molndal.label }).click();
  await page.waitForURL(/parkedMunicipality=/);
  await loaded(page);

  await page.getByRole("link", { name: "Nästa" }).click();
  await page.waitForURL(/page=2/);

  const url = new URL(page.url());
  expect(url.searchParams.get("parkedMunicipality")?.split(".").sort()).toEqual(
    [goteborg.conceptId, partille.conceptId].sort(),
  );
  await expect(ortRow(page).getByRole("button", { name: molndal.label })).toHaveAttribute("aria-pressed", "true");
});

test("Distans is an Ort value: a place click sets it aside, and its own click brings it back", async ({ page }) => {
  await page.goto(`/jobb?municipality=${goteborg.conceptId}.${molndal.conceptId}&distans=on`);
  await loaded(page);
  await expect(ortRow(page).getByRole("button", { name: "Alla 3" })).toHaveAttribute("aria-pressed", "true");
  const distans = ortRow(page).getByRole("button", { name: "Distans" });
  const node = await distans.elementHandle();

  await ortRow(page).getByRole("button", { name: goteborg.label }).click();
  await page.waitForURL(/parkedDistans=on/);
  await loaded(page);
  const narrowed = new URL(page.url()).searchParams;
  expect(narrowed.get("municipality")).toBe(goteborg.conceptId);
  expect(narrowed.get("distans")).toBeNull();
  expect(narrowed.get("parkedMunicipality")).toBe(molndal.conceptId);
  await expect(distans).toHaveAttribute("aria-pressed", "false");
  await shot(page, "chip-panel-distans-set-aside");

  await distans.focus();
  await page.keyboard.press("Enter");
  await page.waitForURL((url) => url.searchParams.get("distans") === "on");
  await loaded(page);
  const withDistans = new URL(page.url()).searchParams;
  expect(withDistans.get("municipality")).toBe(goteborg.conceptId);
  expect(withDistans.get("parkedDistans")).toBeNull();
  await expect(distans).toHaveAttribute("aria-pressed", "true");
  expect(await node!.evaluate((el) => el.isConnected && el === document.activeElement)).toBe(true);
});

test("every row the panel can show, for the design verdict", async ({ page }) => {
  test.skip(!process.env.VISUAL_SHOTS_DIR, "screenshots only");
  const every =
    `/jobb?municipality=${goteborg.conceptId}.${molndal.conceptId}&parkedMunicipality=${partille.conceptId}` +
    "&distans=on&occupationGroup=DJh5_yyF_hEM&employmentType=PFZr_Syz_cUq&worktimeExtent=6YE1_gAC_R2G" +
    "&employer=5560000001&matchGrades=Strong.Good&q=java%20-deltid";
  for (const [width, height] of [
    [1280, 800],
    [3440, 1440],
    [375, 812],
  ] as const) {
    await page.setViewportSize({ width, height });
    await page.goto(every);
    await loaded(page);
    await shot(page, `chip-panel-every-row-${width}`);
  }
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.goto(every);
  await loaded(page);
  await ortRow(page).getByRole("button", { name: goteborg.label }).focus();
  await page.keyboard.press("Shift+Tab");
  await page.keyboard.press("Tab");
  await shot(page, "chip-panel-focus-ring-1280");
});
