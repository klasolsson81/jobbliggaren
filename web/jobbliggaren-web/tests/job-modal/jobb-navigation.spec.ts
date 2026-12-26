import { expect, test, type Page } from "@playwright/test";
import { ADS, CHIP_PLACES, recentSearch } from "./fixtures";
import { APP_ORIGIN, SESSION_COOKIE, SESSION_ID, startHarness, type Harness } from "./servers";

/**
 * #2373 and #2215 — the four controls that write /jobb's URL (the search field, the filter row, the chips
 * and the sort) used one after another in a real browser, against Next's own router. A choice made while
 * the page is still loading builds on the one before it, Back undoes both, the typed text stays, a sort
 * keeps the reading position, and storing a search holds nothing up. Run with
 * `pnpm exec playwright test -c playwright.job-modal.config.ts`.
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

// By role: a combobox once hydrated, and never the copy Next streams in hidden before it reveals the page.
const field = (page: Page) => page.getByRole("combobox", { name: /^Sök efter yrke/ });
const sort = (page: Page) => page.locator("#jobb-sort");
const hideApplied = (page: Page) => page.getByRole("switch", { name: "Dölj ansökta" });
const ortRow = (page: Page) =>
  page.getByRole("group", { name: "Aktiva sökord och filter" }).getByRole("group", { name: "Ort", exact: true });
const molndalChip = (page: Page) => ortRow(page).getByRole("button", { name: molndal.label });
const results = (page: Page) => page.locator("#main section[aria-labelledby='jobb-results-title']");
const param = (page: Page, name: string) => new URL(page.url()).searchParams.get(name);
const historyLength = (page: Page) => page.evaluate(() => history.length);

/** Signed in at `path`, with the list loaded, the page hydrated and nothing left to fetch. */
async function open(page: Page, path: string) {
  await page.goto(path);
  await expect(results(page).getByRole("status")).toContainText("träffar");
  await expect(field(page)).toBeVisible();
  await page.waitForLoadState("networkidle");
}

/** From here on the page takes 1.5 s to answer, so what follows happens while it loads. */
function slowPage() {
  harness.juniorItCount = { status: 200, body: { count: 152 }, delayMs: 1500 };
}

/** The last navigation has landed, with every request that follows it. */
async function settled(page: Page, from: string) {
  await expect.poll(() => page.url()).not.toBe(from);
  await page.waitForTimeout(500);
  await page.waitForLoadState("networkidle");
}

/** Adds volvo to the field's text. A space after it searches it. */
async function typeVolvo(page: Page, after: "" | " ") {
  await field(page).focus();
  await page.keyboard.press("End");
  await page.keyboard.type(` volvo${after}`, { delay: 30 });
}

/** One choice per control: how it is made, and what shows that it is still there. */
const CONTROLS = {
  "the field": {
    choose: (page: Page) => typeVolvo(page, " "),
    kept: async (page: Page) => {
      expect(param(page, "q")).toBe("volvo");
      await expect(field(page)).toHaveValue(/volvo/);
    },
  },
  "the filter row": {
    choose: (page: Page) => hideApplied(page).click(),
    kept: async (page: Page) => {
      expect(param(page, "doljAnsokta")).toBe("on");
      await expect(hideApplied(page)).toHaveAttribute("aria-checked", "true");
    },
  },
  "the chips": {
    choose: (page: Page) => molndalChip(page).click(),
    kept: async (page: Page) => {
      expect(param(page, "municipality")).toBe(molndal.conceptId);
      await expect(molndalChip(page)).toHaveAttribute("aria-pressed", "true");
    },
  },
  "the sort": {
    choose: (page: Page) => sort(page).selectOption("ExpiresAtAsc"),
    kept: async (page: Page) => {
      expect(param(page, "sortBy")).toBe("ExpiresAtAsc");
      await expect(sort(page)).toHaveValue("ExpiresAtAsc");
    },
  },
} as const;
type Control = keyof typeof CONTROLS;
const NAMES = Object.keys(CONTROLS) as Control[];

for (const first of NAMES)
  for (const second of NAMES.filter((name) => name !== first))
    test(`${first}, then ${second} while the page loads: both are kept, and Back undoes both`, async ({ page }) => {
      await open(page, THREE_PLACES);
      const start = page.url();
      slowPage();

      await CONTROLS[first].choose(page);
      await CONTROLS[second].choose(page);
      expect(page.url(), "the first choice must still be loading").toBe(start);
      const typed = await field(page).inputValue();
      await settled(page, start);

      await CONTROLS[first].kept(page);
      await CONTROLS[second].kept(page);
      await expect(field(page), "the text is as it was typed").toHaveValue(typed);

      await page.goBack();
      await expect(page).toHaveURL(start);
      await expect(ortRow(page).getByRole("button", { name: "Alla 3" })).toHaveAttribute("aria-pressed", "true");
      await expect(hideApplied(page)).toHaveAttribute("aria-checked", "false");
      await expect(sort(page)).toHaveValue("PublishedAtDesc");
      await expect(field(page)).not.toHaveValue(/volvo/);
    });

test("three controls in a row while the page loads: all three are kept", async ({ page }) => {
  await open(page, THREE_PLACES);
  const start = page.url();
  slowPage();

  await CONTROLS["the chips"].choose(page);
  await CONTROLS["the field"].choose(page);
  await CONTROLS["the sort"].choose(page);
  expect(page.url()).toBe(start);
  await settled(page, start);

  await CONTROLS["the chips"].kept(page);
  await CONTROLS["the field"].kept(page);
  await CONTROLS["the sort"].kept(page);
});

/** Opens the Ort popover at the region of the three places. */
async function openOrt(page: Page) {
  // The harness has no counts for the panel; without them it shows its rows alone.
  await page.route("**/api/jobb/facet-counts?*", (route) => route.fulfill({ status: 502, json: {} }));
  await page.getByRole("button", { name: /^Ort/ }).click();
  const ort = page.getByRole("dialog", { name: "Ort" });
  await ort.getByText("Västra Götalands län", { exact: true }).click();
  return ort;
}

// #2579 — a word still being typed is no search of its own, so it arrives with the choice in one navigation.
for (const control of ["the filter row", "the chips", "the sort"] as const)
  test(`an unfinished word, then ${control}: one navigation searches both, and Back undoes both`, async ({ page }) => {
    await open(page, THREE_PLACES);
    const start = page.url();
    const before = await historyLength(page);

    await typeVolvo(page, "");
    await CONTROLS[control].choose(page);
    await settled(page, start);
    await CONTROLS["the field"].kept(page);
    await CONTROLS[control].kept(page);
    expect(await historyLength(page)).toBe(before + 1);

    await page.goBack();
    await expect(page).toHaveURL(start);
    await expect(ortRow(page).getByRole("button", { name: "Alla 3" })).toHaveAttribute("aria-pressed", "true");
    await expect(field(page)).not.toHaveValue(/volvo/);
  });

for (const [typed, q, text] of [
  ["volvo", "volvo", "Göteborg volvo"],
  ["göte", null, "Göteborg"],
] as const)
  test(`"${typed}" unfinished, then Göteborg picked in the popover: the field says "${text}"`, async ({ page }) => {
    await open(page, "/jobb");
    const start = page.url();
    await field(page).focus();
    await page.keyboard.type(typed, { delay: 30 });
    const ort = await openOrt(page);
    expect(page.url(), "opening the popover searches nothing").toBe(start);

    await ort.getByText(goteborg.label, { exact: true }).click();
    await settled(page, start);
    expect(param(page, "municipality")).toBe(goteborg.conceptId);
    expect(param(page, "q")).toBe(q);
    await expect(field(page)).toHaveValue(text);
    await expect(ort, "the popover stays open").toBeVisible();
  });

test("a place picked in the popover has its name and its place in the row while the page loads", async ({ page }) => {
  await open(page, `/jobb?municipality=${partille.conceptId}`);
  const start = page.url();
  const ort = await openOrt(page);
  slowPage();

  await ort.getByText(molndal.label, { exact: true }).click();
  const chips = ortRow(page).getByRole("button");
  await expect(chips.first()).toHaveText("Alla 2");
  const loading = await ortRow(page).textContent();
  expect(page.url(), "the page must still be loading").toBe(start);
  expect(loading).toContain(`${molndal.label}${partille.label}`);

  await settled(page, start);
  expect(await ortRow(page).textContent()).toBe(loading);
});

test("taking the last word away leaves the sort by relevance to it", async ({ page }) => {
  await open(page, `/jobb?municipality=${goteborg.conceptId}&q=java&sortBy=Relevance`);
  const start = page.url();
  await page
    .getByRole("group", { name: "Aktiva sökord och filter" })
    .getByRole("button", { name: /^Ta bort.*java/ })
    .click();
  await settled(page, start);
  expect(page.url()).toBe(`${APP_ORIGIN}/jobb?municipality=${goteborg.conceptId}`);
  await expect(sort(page)).toHaveValue("PublishedAtDesc");
});

test("Back while a choice loads drops the choice, and the next one does not bring it back", async ({ page }) => {
  await open(page, "/jobb?q=volvo");
  await sort(page).selectOption("ExpiresAtAsc");
  await page.waitForURL(/sortBy=/);
  await page.waitForLoadState("networkidle");
  slowPage();

  await hideApplied(page).click();
  await page.goBack();
  await expect(page).toHaveURL(`${APP_ORIGIN}/jobb?q=volvo`);
  await page.waitForTimeout(2000);
  await page.waitForLoadState("networkidle");
  await expect(page).toHaveURL(`${APP_ORIGIN}/jobb?q=volvo`);
  await expect(hideApplied(page)).toHaveAttribute("aria-checked", "false");
  await expect(sort(page)).toHaveValue("PublishedAtDesc");

  const back = page.url();
  await sort(page).selectOption("Relevance");
  await settled(page, back);
  expect(param(page, "sortBy")).toBe("Relevance");
  expect(param(page, "doljAnsokta")).toBeNull();
});

// #2215 — measured there at 1280x720, scrollY 200.
test("a sort keeps the reading position", async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 720 });
  await open(page, THREE_PLACES);
  const start = page.url();
  await page.evaluate(() => window.scrollTo(0, 200));

  await sort(page).selectOption("ExpiresAtAsc");
  await settled(page, start);

  expect(await page.evaluate(() => window.scrollY)).toBe(200);
});

test("a slow store does not hold the results up, and the search is stored once", async ({ page }) => {
  await open(page, THREE_PLACES);
  harness.captureDelayMs = 4000;

  const asked = Date.now();
  await sort(page).selectOption("ExpiresAtAsc");
  await page.waitForURL(/sortBy=ExpiresAtAsc/, { timeout: 10_000 });
  await expect(page.getByText(ADS.open.title).first()).toBeVisible();
  expect(Date.now() - asked, "the list waited for the store").toBeLessThan(2500);

  await expect.poll(() => harness.captures.length).toBe(1);
  await page.waitForLoadState("networkidle");
  expect(harness.captures).toHaveLength(1);
});

test("a search left before its page arrived is still stored", async ({ page }) => {
  await open(page, THREE_PLACES);
  slowPage();
  await sort(page).selectOption("ExpiresAtAsc");
  await page.getByRole("link", { name: "Ansökningar" }).first().click();
  await page.waitForURL(/\/ansokningar/);

  await expect.poll(() => harness.captures.length).toBe(1);
  expect(harness.captures[0]?.body).toMatchObject({ municipality: expect.arrayContaining([molndal.conceptId]) });
});

// ADR 0067 E2h, VAL 2 — the field replaces: one search composed in it is one history entry, stored or not.
for (const stored of [true, false])
  test(`Enter adds no history entry when the search is ${stored ? "" : "not "}stored`, async ({ page }) => {
    harness.captureStored = stored;
    await open(page, THREE_PLACES);
    const before = await historyLength(page);

    await field(page).focus();
    await page.keyboard.press("End");
    await page.keyboard.type(" volvo", { delay: 30 });
    await page.keyboard.press("Enter");
    await page.waitForURL(/[?&]q=volvo/);
    await expect.poll(() => harness.captures.length).toBe(1);
    await page.waitForLoadState("networkidle");

    expect(await historyLength(page)).toBe(before);
  });

// The panel's link carries no search. The page under the ad keeps its own, also when a change made in the ad
// renders /jobb again.
for (const act of ["nothing", "a mark as applied"] as const)
  test(`a saved ad opened from the search panel closes to the same search, after ${act} in it`, async ({ page }) => {
    const search = `${THREE_PLACES}&sortBy=ExpiresAtAsc`;
    await open(page, search);

    await page.getByRole("button", { name: /^Sparade annonser/ }).click();
    await page.getByRole("dialog", { name: "Sparade annonser" }).getByRole("link", { name: ADS.saved.title }).click();
    const modal = page.getByRole("dialog", { name: ADS.saved.title });
    await expect(modal).toBeVisible();
    if (act === "a mark as applied") {
      await modal.getByRole("button", { name: "Markera som ansökt" }).click();
      await expect(modal.getByRole("button", { name: "Markera som ansökt" })).toHaveCount(0);
    }
    await page.waitForLoadState("networkidle");
    await expect(page.locator("#jobb-sort"), "the sort under the open ad").toHaveValue("ExpiresAtAsc");
    await modal.getByRole("button", { name: "Stäng" }).first().click();

    await expect(page).toHaveURL(`${APP_ORIGIN}${search}`);
    await expect(modal).toBeHidden();
    await page.waitForLoadState("networkidle");
    await expect(ortRow(page).getByRole("button", { name: "Alla 3" })).toBeVisible();
    await expect(sort(page)).toHaveValue("ExpiresAtAsc");
  });

// #2579 — the click searches the unfinished word, and the search is stored once the page has landed.
for (const [name, stored, storable, line] of [
  ["it is saved", true, true, "Sökningen är sparad i Senaste sökningar"],
  ["it is not saved", false, true, "Sökningen kunde inte sparas. Försök igen."],
  ["nothing, when the search may not be saved", false, false, null],
] as const)
  test(`Spara sökningen with an unfinished word says ${name}`, async ({ page }) => {
    harness.listStorable = true;
    harness.captureStored = stored;
    await open(page, "/jobb?q=utvecklare");
    const start = page.url();
    await typeVolvo(page, "");
    harness.listStorable = storable;
    await page.getByRole("button", { name: "Spara sökningen" }).click();
    await settled(page, start);

    expect(param(page, "q")).toBe("utvecklare volvo");
    expect(harness.captures.map(({ body }) => body?.q)).toEqual(["utvecklare volvo"]);
    const announced = page.locator("form.jp-hero__searchblock > p[role=status]");
    await expect(announced).toHaveText(line ?? "Lade till volvo");
    await expect(page.locator(".jp-hero__searchsaveslot > p")).toHaveText(line === null ? [] : [line]);
    await expect(page.getByRole("button", { name: "Spara sökningen" })).toHaveCount(!stored && storable ? 1 : 0);
  });

test("Spara sökningen follows what is stored, not how the search got on screen", async ({ page }) => {
  harness.listStorable = true;
  harness.recentSearches = [recentSearch(1, "utvecklare", false)];
  // The harness has no counts for the Ort panel; without them the panel shows its rows alone.
  await page.route("**/api/jobb/facet-counts?*", (route) => route.fulfill({ status: 502, json: {} }));
  const save = page.getByRole("button", { name: "Spara sökningen" });
  await open(page, "/jobb?q=utvecklare");
  await expect(save, "the search is in the list already").toHaveCount(0);

  // A filter pick stores nothing, so the narrower search can be saved.
  const start = page.url();
  await page.getByRole("button", { name: /^Ort/ }).click();
  const ort = page.getByRole("dialog", { name: "Ort" });
  await ort.getByText("Västra Götalands län", { exact: true }).click();
  await ort.getByText(molndal.label, { exact: true }).click();
  await settled(page, start);
  await page.keyboard.press("Escape");
  await expect(save).toBeVisible();
  expect(harness.captures).toEqual([]);

  // Back at the listed search, the button is gone again.
  await page.goBack();
  await expect(page).toHaveURL(start);
  await page.waitForLoadState("networkidle");
  await expect(save).toHaveCount(0);
});
