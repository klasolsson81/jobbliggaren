import { expect } from "@playwright/test";
import { test } from "./helpers/test";

// The DOM the failing CI traces show right after `load` (runs 51206288782 and 51199692320): React has
// rendered the boundary in #main, and the streamed copy still waits for its batch. The app reaches
// this state only when hydration wins a race, so the state is served here instead of raced for.
const STREAMED_PAGE = `<!doctype html><html><body>
  <main id="main"><p>Inga jobb hittades</p></main>
  <div hidden id="S:0"><p>Inga jobb hittades</p></div>
  <script>
    addEventListener("load", () => setTimeout(() => document.getElementById("S:0").remove(), 300));
  </script>
</body></html>`;

test.describe("navigation waits for streamed content", () => {
  test.beforeEach(async ({ page }) => {
    await page.route("**/streamed-content", (route) =>
      route.fulfill({ contentType: "text/html", body: STREAMED_PAGE })
    );
  });

  test("a page-wide locator finds one element after goto and reload", async ({ page }) => {
    await page.goto("/streamed-content");
    expect(await page.getByText("Inga jobb hittades").count()).toBe(1);

    await page.reload();
    expect(await page.getByText("Inga jobb hittades").count()).toBe(1);
  });

  test("a navigation that names an earlier moment is not held back", async ({ page }) => {
    await page.goto("/streamed-content", { waitUntil: "load" });
    expect(await page.getByText("Inga jobb hittades").count()).toBe(2);
  });
});
