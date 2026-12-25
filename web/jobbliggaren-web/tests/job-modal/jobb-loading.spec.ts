import { expect, test, type Page } from "@playwright/test";
import { ADS, CHIP_PLACES, recentSearch } from "./fixtures";
import { interceptList, type ListAnswers } from "./list-answers";
import { APP_ORIGIN, SESSION_COOKIE, SESSION_ID, startHarness, type Harness } from "./servers";

/**
 * #2271 — /jobb stands still, in a real browser: the loading page (`loading.tsx`) has the hero and the toolbar where the
 * page puts them, a search on the page moves neither the row above the list nor the list, the sort select keeps the focus and
 * searches once for a run of arrow keys, and a page number past the last leads to the last page there is. Run with
 * `pnpm exec playwright test -c playwright.job-modal.config.ts`.
 */

let harness: Harness;
let list: ListAnswers;

test.beforeAll(async () => {
  harness = await startHarness();
  list = interceptList();
});

test.afterAll(async () => {
  list.stop();
  await harness.stop();
});

test.beforeEach(async ({ context }) => {
  harness.reset();
  list.reset();
  harness.listTotalCount = 45_852;
  await context.addCookies([
    { name: SESSION_COOKIE, value: SESSION_ID, url: APP_ORIGIN, secure: true, httpOnly: true, sameSite: "Strict" },
  ]);
});

test.afterEach(() => {
  expect(harness.misses, "the page read a backend route the harness does not answer").toEqual([]);
});

const { goteborg, molndal } = CHIP_PLACES;
const CHIPS = `/jobb?municipality=${goteborg.conceptId}.${molndal.conceptId}`;
const WIDTHS = [1280, 800, 390] as const;

const results = (page: Page) => page.locator("#main section[aria-labelledby='jobb-results-title']");
const sort = (page: Page) => page.locator("#jobb-sort");
const waitingRows = (page: Page) => page.locator("#main .jp-job-skeleton");
const ads = (page: Page) => page.locator("#main .jp-job");
/** Only the loading page has it. */
const reserve = (page: Page) => page.locator("#main .jp-hero__quicklinks-reserve");
const param = (page: Page, name: string) => new URL(page.url()).searchParams.get(name);

/** Signed in at `path`, with the list on screen, the page hydrated and nothing left to fetch. */
async function open(page: Page, path: string) {
  await page.goto(path);
  await expect(results(page).getByRole("status")).toContainText("träff");
  await page.waitForLoadState("networkidle");
}

/** Where the parts are, from the top of the document, in whole pixels. Only what is on screen counts: Next streams a hidden copy. */
function layout(page: Page) {
  return page.evaluate(() => {
    const box = (selector: string) => {
      const shown = [...document.querySelectorAll(selector)].find((element) => element.getClientRects().length > 0);
      if (!shown) return null;
      const { left, top, width, height } = shown.getBoundingClientRect();
      return [left, top + window.scrollY, width, height].map(Math.round);
    };
    return {
      band: box("#main section.jp-hero"),
      // The count's own width is its text's, so only where it stands.
      count: box("#main .jp-results-count")?.slice(0, 2),
      sort: box(".jp-sortfield__select"),
      list: box("#main .jp-jobs > li")?.slice(0, 3),
    };
  });
}

for (const width of WIDTHS)
  test(`the loading page has every part where the page puts it at ${width} px`, async ({ page }) => {
    harness.juniorItCount = { status: 200, body: { count: 152 }, delayMs: 1500 };
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/jobb", { waitUntil: "commit" });
    await expect(reserve(page)).toBeVisible();
    await page.evaluate(() => document.fonts.ready);
    const loading = await layout(page);
    await expect(reserve(page), "measured before the page came").toBeVisible();

    await expect(ads(page).first()).toBeVisible();
    await page.waitForLoadState("networkidle");
    expect(loading.list).toBeTruthy();
    expect(loading).toEqual(await layout(page));
  });

for (const width of WIDTHS)
  test(`a search on the page moves nothing at ${width} px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 });
    await open(page, CHIPS);
    const before = await layout(page);
    list.delayMs = 1000;

    await sort(page).selectOption("ExpiresAtAsc");
    await expect(waitingRows(page).first()).toBeVisible();
    expect(await layout(page), "while the list loads").toEqual(before);

    await expect(ads(page).first()).toBeVisible();
    expect(await layout(page), "with the new list").toEqual(before);
  });

test("the loading page's grey blocks do not answer the pointer", async ({ page }) => {
  harness.juniorItCount = { status: 200, body: { count: 152 }, delayMs: 2500 };
  await page.goto("/jobb", { waitUntil: "commit" });
  await expect(reserve(page)).toBeVisible();
  // The dark theme, where a control's hover colour is a light one.
  await page.evaluate(() => document.documentElement.setAttribute("data-theme", "dark"));
  for (const block of [".jp-hero-chip", ".jp-hero-pill"]) {
    const first = page.locator(`#main .jp-skeleton${block}`).filter({ visible: true }).first();
    const colors = () => first.evaluate((element) => [getComputedStyle(element).backgroundColor, getComputedStyle(element).borderColor]);
    const before = await colors();
    const box = await first.boundingBox();
    if (box === null) throw new Error(`${block} is not on screen`);
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
    await page.waitForTimeout(200);
    expect(await colors(), block).toEqual(before);
  }
  await expect(reserve(page), "read before the page came").toBeVisible();
});


// React waits 300 ms between two reveals, so a count in a boundary of its own would hold the ads back.
test("the count and the ads come together", async ({ page }) => {
  await open(page, "/jobb");
  Object.assign(list, { delayMs: 300, tagsDelayMs: 100 });
  const frames = page.evaluate(
    () =>
      new Promise<string[]>((resolve) => {
        const shown = (selector: string) =>
          [...document.querySelectorAll(selector)].some((element) => element.getClientRects().length > 0);
        const seen: string[] = [];
        const frame = () => {
          const now = `count ${shown(".jp-results-count:not(.jp-results-count--searching) b")}, ads ${shown("#main .jp-job")}`;
          if (seen.at(-1) !== now) seen.push(now);
          if (seen.length > 1 && now === seen[0]) resolve(seen);
          else requestAnimationFrame(frame);
        };
        frame();
      }),
  );
  await sort(page).selectOption("ExpiresAtAsc");
  expect(await frames).toEqual(["count true, ads true", "count false, ads false", "count true, ads true"]);
});

test("an order picked before the page is ready does not stay in the select without its list", async ({ page }) => {
  let release = () => {};
  const held = new Promise<void>((resolve) => (release = resolve));
  await page.route("**/_next/static/chunks/**/*.js*", async (route) => {
    await held;
    await route.continue();
  });
  await page.goto("/jobb", { waitUntil: "commit" });
  await expect(ads(page).first()).toBeVisible();
  await sort(page).selectOption("ExpiresAtAsc");
  release();
  await page.waitForLoadState("networkidle");
  await expect(sort(page)).toHaveValue("PublishedAtDesc");
  await expect(page).toHaveURL("/jobb");
});

// WCAG 1.4.4: text at 200 % on a phone.
test("with large text the searching sentence covers nothing above it", async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 900 });
  await open(page, CHIPS);
  await page.addStyleTag({ content: ".jp-results-count { font-size: 34px; line-height: 1.5; }" });
  list.delayMs = 1500;
  await sort(page).selectOption("ExpiresAtAsc");
  const sentence = page.locator(".jp-results-count--searching > p");
  await expect(sentence).toBeVisible();
  const [text, frame] = [await sentence.boundingBox(), await page.locator("#main .jp-results").boundingBox()];
  if (text === null || frame === null) throw new Error("the results are not on screen");
  expect(text.height, "the sentence takes two lines here").toBeGreaterThan(60);
  // 24 px of margin stand above the results.
  expect(text.y).toBeGreaterThan(frame.y - 24);
  await expect(ads(page).first()).toBeVisible();
});

test("arrow keys on the sort search once, for where they stop, and the focus stays", async ({ page }) => {
  await open(page, "/jobb");
  const history = await page.evaluate(() => window.history.length);
  await sort(page).focus();
  await page.keyboard.press("ArrowUp");
  await expect(sort(page), "the choice shows at once").toHaveValue("MatchDesc");
  await page.keyboard.press("ArrowDown");
  await page.keyboard.press("ArrowDown");
  await expect(sort(page)).toHaveValue("ExpiresAtAsc");

  await page.waitForURL(/sortBy=ExpiresAtAsc/);
  await page.waitForLoadState("networkidle");
  await expect(ads(page).first()).toBeVisible();
  await expect(sort(page)).toBeFocused();
  // Every search from the sort is stored, once its page has arrived.
  await expect.poll(() => harness.captures.length).toBeGreaterThan(0);
  expect(harness.captures.map(({ body }) => body), "one search").toEqual([
    expect.objectContaining({ sort: "ExpiresAtAsc" }),
  ]);
  expect(await page.evaluate(() => window.history.length)).toBe(history + 1);

  // The focus is where the next choice starts from.
  await page.keyboard.press("ArrowUp");
  await expect.poll(() => param(page, "sortBy")).toBeNull();
  await page.waitForLoadState("networkidle");
  await expect(sort(page)).toBeFocused();
});

test("the sort's list opened from the keyboard: Enter picks, and the focus stays", async ({ page }) => {
  await open(page, "/jobb");
  await sort(page).focus();
  await page.keyboard.press("Alt+ArrowDown");
  await page.keyboard.press("ArrowDown");
  await page.keyboard.press("Enter");

  await page.waitForURL(/sortBy=ExpiresAtAsc/);
  await page.waitForLoadState("networkidle");
  await expect(ads(page).first()).toBeVisible();
  await expect(sort(page)).toBeFocused();
  await expect(sort(page)).toHaveValue("ExpiresAtAsc");
});

// The change is still resting when the link is followed, and the link is what the user asked for last.
for (const link of ["an ad", "an ad from the keyboard", "a menu link"] as const)
  test(`an arrow key on the sort and then ${link}: the link wins, and the choice is stored once`, async ({ page }) => {
    // The other page arrives after the change would have rested.
    await page.route("**/ansokningar?_rsc=*", async (route) => {
      await new Promise((resolve) => setTimeout(resolve, 1500));
      await route.continue();
    });
    await open(page, "/jobb");
    const history = await page.evaluate(() => window.history.length);
    const ad = page.getByRole("link", { name: ADS.open.title });
    const menu = page.getByRole("banner").getByRole("link", { name: "Ansökningar" });
    await (link === "a menu link" ? menu : ad).hover();
    await sort(page).focus();
    await page.keyboard.press("ArrowDown");
    if (link === "an ad from the keyboard") {
      await page.keyboard.press("Tab");
      await page.keyboard.press("Enter");
    } else await page.mouse.down().then(() => page.mouse.up());

    const wanted = link === "a menu link" ? /\/ansokningar$/ : new RegExp(`/jobb/${ADS.open.id}`);
    await page.waitForURL(wanted);
    await page.waitForTimeout(1200);
    await page.waitForLoadState("networkidle");
    await expect(page).toHaveURL(wanted);
    if (link === "a menu link") await expect(page.getByRole("heading", { level: 1 })).toHaveText("Mina ansökningar");
    else await expect(page.getByRole("dialog", { name: ADS.open.title })).toContainText("Öppna annonsen");
    expect(await page.evaluate(() => window.history.length), "one step in the history").toBe(history + 1);
    await expect.poll(() => harness.captures.length).toBe(1);
  });

test("a page past the last leads to the last one, with the search kept, and Back leaves /jobb", async ({ page }) => {
  await page.goto("/ansokningar");
  await page.waitForLoadState("networkidle");
  harness.listTotalCount = 45;
  list.total = () => 45;
  const search = `${CHIPS}&q=utvecklare&sortBy=ExpiresAtAsc&doljAnsokta=on`;
  await page.goto(`${search}&page=99`);

  await expect.poll(() => param(page, "page")).toBe("3");
  await expect(ads(page).first()).toBeVisible();
  await page.waitForLoadState("networkidle");
  const [wanted, landed] = [new URL(search, APP_ORIGIN), new URL(page.url())];
  landed.searchParams.delete("page");
  expect(Object.fromEntries(landed.searchParams)).toEqual(Object.fromEntries(wanted.searchParams));
  await expect(page.getByText("Inga jobb hittades")).toHaveCount(0);
  await expect(results(page).getByRole("status")).toContainText("45 träffar");
  // The menu on the page before may fetch /jobb's first page ahead of a click.
  expect(list.pages.filter((asked) => asked !== 1)).toEqual([99, 3]);

  await page.goBack();
  await expect(page).toHaveURL(/\/ansokningar/);
});

// "Dölj ansökta" with 21 hits: applying to the last one, on page 2, leaves 20 and no page 2, while its ad is open.
test("an open ad stays open when its page of the list is gone, and closing it leads to the last page", async ({ page }) => {
  harness.listTotalCount = 21;
  list.total = () => harness.listTotalCount ?? 0;
  await open(page, "/jobb?doljAnsokta=on&page=2");
  await page.getByRole("link", { name: ADS.open.title }).click();
  const modal = page.getByRole("dialog", { name: ADS.open.title });
  await expect(modal).toContainText("Öppna annonsen");

  harness.listTotalCount = 20;
  const asked = list.pages.length;
  await modal.getByRole("button", { name: "Markera som ansökt" }).click();
  await expect.poll(() => list.pages.length, "the list under the ad is read again").toBeGreaterThan(asked);
  await page.waitForLoadState("networkidle");
  await page.waitForTimeout(500);
  await expect(modal.getByRole("link", { name: "Visa ansökan" })).toBeFocused();
  await expect(page).toHaveURL(new RegExp(`/jobb/${ADS.open.id}`));

  await modal.getByRole("button", { name: "Stäng" }).click();
  await expect(results(page).getByRole("status")).toContainText("20 träffar");
  await expect(ads(page).first()).toBeVisible();
  await page.waitForLoadState("networkidle");
  await expect(page).toHaveURL("/jobb?doljAnsokta=on");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  expect(list.pages.length, "no round in a circle").toBeLessThan(asked + 5);
});

test("a list that shrinks between the two reads ends on a page that exists", async ({ page }) => {
  list.total = () => (list.pages.length === 1 ? 45 : 25);
  await page.goto("/jobb?page=99");
  await expect.poll(() => param(page, "page")).toBe("2");
  await expect(ads(page).first()).toBeVisible();
  await page.waitForLoadState("networkidle");
  expect(list.pages).toEqual([99, 3, 2]);
});

test("a page number of a search with no hits stays, and says so", async ({ page }) => {
  list.total = () => 0;
  await page.goto("/jobb?page=99&q=utvecklare");
  await expect(results(page).getByText("Inga jobb hittades").first()).toBeVisible();
  await page.waitForLoadState("networkidle");
  expect(list.pages).toEqual([99]);
  expect(param(page, "page")).toBe("99");
});

for (const fail of [500, 429] as const)
  test(`a list that answers ${fail} takes the sort select away, and the next search brings it back`, async ({ page }) => {
    harness.recentSearches = [recentSearch(1, "utvecklare", true)];
    list.fail = fail;
    await page.goto("/jobb");
    await expect(waitingRows(page)).toHaveCount(0);
    await page.waitForLoadState("networkidle");
    await expect(sort(page)).toBeHidden();

    list.fail = false;
    await page.getByRole("navigation", { name: "Snabblänkar" }).getByRole("link", { name: "utvecklare" }).click();
    await expect(ads(page).first()).toBeVisible();
    await expect(sort(page)).toBeVisible();
  });
