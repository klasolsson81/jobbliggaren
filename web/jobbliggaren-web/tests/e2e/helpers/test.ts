import { test as base, expect, type Page } from "@playwright/test";

/**
 * The `test` every spec here starts from: a navigation is finished when the page holds ONE copy of
 * its content.
 *
 * React streams a finished Suspense boundary (every route with a `loading.tsx`) into a
 * `<div hidden id="S:n">` last in `<body>`, and moves it into place in a batch that waits up to about
 * 300 ms after the first paint. That can be after `load`. If hydration re-renders the boundary in
 * the meantime, the content is in `#main` AND in the hidden container until the batch runs, and a
 * page-wide `locator`, `getByText` or `getByLabel` fails with "strict mode violation: resolved to 2
 * elements". `getByRole` never saw it, because a `hidden` subtree is not in the accessibility tree.
 *
 * At `load` the whole response is parsed, so no new container can arrive: waiting for the last one to
 * go is exact, not a delay. A container that never goes fails the navigation, and that would be a
 * product bug.
 */
export async function waitForStreamedContent(page: Page): Promise<void> {
  await expect(
    page.locator('[id^="S:"]'),
    "React must have moved every streamed Suspense boundary into place",
  ).toHaveCount(0);
}

/**
 * Makes the page's own navigation methods wait for the streamed content. A call that names its
 * `waitUntil` asks for an earlier moment than `load` and gets exactly that.
 */
export function settleNavigations(page: Page): Page {
  const goto = page.goto.bind(page);
  const reload = page.reload.bind(page);
  const goBack = page.goBack.bind(page);
  const waitForURL = page.waitForURL.bind(page);

  async function settled<T>(navigation: Promise<T>, waitUntil: string | undefined): Promise<T> {
    const result = await navigation;
    if (waitUntil === undefined) await waitForStreamedContent(page);
    return result;
  }

  page.goto = (url, options) => settled(goto(url, options), options?.waitUntil);
  page.reload = (options) => settled(reload(options), options?.waitUntil);
  page.goBack = (options) => settled(goBack(options), options?.waitUntil);
  page.waitForURL = (url, options) => settled(waitForURL(url, options), options?.waitUntil);
  return page;
}

export const test = base.extend({
  // `provide`, not `use`: see helpers/session.ts.
  page: async ({ page }, provide) => {
    await provide(settleNavigations(page));
  },
});
