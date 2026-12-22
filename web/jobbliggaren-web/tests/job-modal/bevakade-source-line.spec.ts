import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page } from "@playwright/test";
import { FOLLOWED_COMPANY, REGISTER_NAMED_COMPANY } from "./fixtures";
import { APP_ORIGIN, SESSION_COOKIE, SESSION_ID, startHarness, type Harness } from "./servers";

/**
 * `/foretag/bevakade` in a real browser, for the source line a name from SCB's register requires (#2411):
 * the line is on the page when a followed company's name is the register's, after the list and inside the
 * page column, and absent when every name comes from an ad and when nothing is followed.
 *
 * With VISUAL_SHOTS_DIR set, every state is also saved as a screenshot.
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

const SOURCE_LINE = "Källa: SCB, egen bearbetning.";

async function shot(page: Page, name: string) {
  const dir = process.env.VISUAL_SHOTS_DIR;
  if (!dir) return;
  mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: join(dir, `${name}.png`), fullPage: true });
}

async function openBevakade(page: Page) {
  await page.goto("/foretag/bevakade");
  await expect(page.getByRole("heading", { level: 1, name: "Bevakade företag" })).toBeVisible();
  await expect(page.locator(".jp-skeleton")).toHaveCount(0);
  await expect(page.locator('div[hidden][id^="S:"]')).toHaveCount(0);
}

const overflowX = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

for (const width of [1280, 1920, 3440]) {
  test(`a register-named company: the source line stands after the list, inside the column (${width})`, async ({ page }) => {
    harness.companyWatches = [FOLLOWED_COMPANY, REGISTER_NAMED_COMPANY];
    await page.setViewportSize({ width, height: 900 });
    await openBevakade(page);

    const list = page.getByRole("list", { name: "Bevakade företag" });
    const line = page.getByText(SOURCE_LINE, { exact: true });
    await expect(list.getByRole("heading", { name: REGISTER_NAMED_COMPANY.companyName })).toBeVisible();
    await expect(line).toHaveCount(1);
    await expect(line).toBeVisible();

    const listBox = (await list.boundingBox())!;
    const lineBox = (await line.boundingBox())!;
    expect(lineBox.y).toBeGreaterThanOrEqual(listBox.y + listBox.height);
    expect(lineBox.x).toBeGreaterThanOrEqual(listBox.x);
    expect(lineBox.x + lineBox.width).toBeLessThanOrEqual(listBox.x + listBox.width + 1);
    expect(await overflowX(page)).toBe(0);
    await shot(page, `bevakade-register-named-${width}-light`);
  });
}

test("a narrow screen: the source line wraps inside the page", async ({ page }) => {
  harness.companyWatches = [FOLLOWED_COMPANY, REGISTER_NAMED_COMPANY];
  await page.setViewportSize({ width: 375, height: 812 });
  await openBevakade(page);

  await expect(page.getByText(SOURCE_LINE, { exact: true })).toBeVisible();
  expect(await overflowX(page)).toBe(0);
  await shot(page, "bevakade-register-named-375-light");
});

test("every name comes from an ad: no source line", async ({ page }) => {
  harness.companyWatches = [FOLLOWED_COMPANY];
  await page.setViewportSize({ width: 1280, height: 900 });
  await openBevakade(page);

  await expect(page.getByRole("heading", { name: FOLLOWED_COMPANY.companyName })).toBeVisible();
  await expect(page.getByText(SOURCE_LINE, { exact: true })).toHaveCount(0);
  await shot(page, "bevakade-ad-named-only-1280-light");
});

test("nothing followed: the empty state carries no source line", async ({ page }) => {
  harness.companyWatches = [];
  await page.setViewportSize({ width: 1280, height: 900 });
  await openBevakade(page);

  await expect(page.getByText("Du bevakar inga företag än")).toBeVisible();
  await expect(page.getByText(SOURCE_LINE, { exact: true })).toHaveCount(0);
  await shot(page, "bevakade-empty-1280-light");
});
