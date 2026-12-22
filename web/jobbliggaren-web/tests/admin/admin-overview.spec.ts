import { chromium, expect, test, type BrowserContext, type Page } from "@playwright/test";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { tmpdir } from "node:os";
import { basename, dirname, join, resolve, win32 } from "node:path";
import { REGISTRATION_PERIOD } from "./fixtures";
import { APP_ORIGIN, SESSION_COOKIE, SESSION_ID, startHarness, type Harness } from "./servers";

let harness: Harness;
test.beforeAll(async () => { harness = await startHarness(); });
test.afterAll(async () => { await harness.stop(); });
test.beforeEach(async ({ context, page }) => {
  harness.reset();
  await page.setViewportSize({ width: 1280, height: 1000 });
  await context.addCookies([{ name: SESSION_COOKIE, value: SESSION_ID, url: APP_ORIGIN,
    secure: true, httpOnly: true, sameSite: "Strict" }]);
});
test.afterEach(() => expect(harness.misses).toEqual([]));

const card = (page: Page, name: string) => page.getByRole("region", { name, exact: true });
/** Alerts with content: Next's route announcer is an empty role=alert that is always there. */
const alerts = (page: Page) => page.getByRole("alert").filter({ hasText: /\S/ });
const cliRequire = createRequire(require.resolve("@lhci/cli/package.json"));
const axePath = createRequire(cliRequire.resolve("lighthouse")).resolve("axe-core/axe.min.js");
async function verify(page: Page, state: string, nativeZoom?: number) {
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  await page.getByRole("radiogroup").evaluateAll(async groups => {
    await Promise.all(groups.flatMap(group => group.getAnimations({ subtree: true })
      .map(animation => animation.finished.catch(() => undefined))));
  });
  await page.addScriptTag({ path: axePath });
  const violations = await page.evaluate(async () => {
    const engine = (window as unknown as { axe: { run: (target: Document, options: unknown) =>
      Promise<{ violations: { id: string; impact: string | null }[] }> } }).axe;
    return (await engine.run(document, { runOnly: { type: "tag",
      values: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"] } })).violations;
  });
  expect(violations, state).toEqual([]);
  const directory = process.env.ADMIN_OVERVIEW_SCREENSHOT_DIR;
  if (directory) {
    if (!win32.isAbsolute(directory) || !win32.resolve(directory).toLowerCase().startsWith("c:/tmp/".replaceAll("/", String.fromCharCode(92))))
      throw new Error("Overview screenshots require an absolute external C:/tmp directory");
    mkdirSync(directory, { recursive: true });
    const screenshotPath = join(directory, `${state}-${page.viewportSize()?.width}.png`);
    if (nativeZoom !== undefined) {
      const session = await page.context().newCDPSession(page);
      try {
        const { data } = await session.send("Page.captureScreenshot", {
          format: "png", fromSurface: true, captureBeyondViewport: false,
        });
        const png = Buffer.from(data, "base64");
        const width = png.readUInt32BE(16);
        const height = png.readUInt32BE(20);
        expect(width).toBe(page.viewportSize()?.width);
        expect(height).toBe(page.viewportSize()?.height);
        writeFileSync(screenshotPath, png);
        const layout = await page.evaluate(() => ({ pixelRatio: window.devicePixelRatio,
          innerWidth: window.innerWidth, scrollWidth: document.documentElement.scrollWidth }));
        writeFileSync(screenshotPath + ".json", JSON.stringify({
          capture: "chromium-native-viewport", nativeZoom, width, height, layout,
        }, null, 2));
      } finally { await session.detach(); }
    } else {
      await page.screenshot({ path: screenshotPath, fullPage: true, animations: "disabled" });
    }
  }
}

for (const width of [1280, 1920, 3440]) {
  test(`overview observed data and keyboard periods at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    await page.goto("/admin");
    await expect(card(page, "Användare totalt").getByRole("link", { name: "5", exact: true })).toBeVisible();
    await expect(card(page, "Aktiva användare")).toContainText("Kommer snart");
    await expect(card(page, "Inloggningar")).toContainText("Kommer snart");
    await expect(card(page, "Senaste händelser")).toContainText("Application.StatusTransitioned");
    await expect(card(page, "Kräver uppmärksamhet").getByRole("link", { name: "1 bakgrundsjobb har misslyckats" })).toBeVisible();
    await verify(page, "observed-30-days");
    const period = page.getByRole("radio", { name: "30 dagar", exact: true });
    await period.focus();
    await page.keyboard.press("ArrowLeft");
    await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toBeFocused();
    await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
    await verify(page, "observed");
  });
}

test("date drill-down preserves dates through search, status, sorting and clears explicitly", async ({ page }) => {
  await page.goto("/admin");
  const target = card(page, "Nya användare").getByRole("link", { name: /senaste 30 kalenderdagarna/i });
  const href = await target.getAttribute("href");
  expect(href).toMatch(/registeredFrom=.*registeredBefore=/);
  await target.click();
  await expect(page.getByRole("button", { name: "Rensa period" })).toBeVisible();
  await expect(page.getByRole("table", { name: "Konton" })).not.toContainText("konto.c@example.test");
  await page.getByRole("searchbox", { name: /Sök/ }).fill("konto");
  await expect.poll(() => harness.searches.length).toBeGreaterThan(1);
  const last = JSON.parse(harness.searches.at(-1) ?? "{}") as Record<string, unknown>;
  expect(last.registeredFrom).toBe(new URL(href ?? "", APP_ORIGIN).searchParams.get("registeredFrom"));
  expect(last.registeredBefore).toBe(new URL(href ?? "", APP_ORIGIN).searchParams.get("registeredBefore"));
  await page.getByRole("radio", { name: "Aktiva (2)", exact: true }).click();
  await expect.poll(() => JSON.parse(harness.searches.at(-1) ?? "{}").status).toBe("Active");
  await page.getByRole("button", { name: "Konto", exact: true }).click();
  await expect.poll(() => JSON.parse(harness.searches.at(-1) ?? "{}").sort).toBe("AddressAscending");
  const sorted = JSON.parse(harness.searches.at(-1) ?? "{}") as Record<string, unknown>;
  expect(sorted.registeredFrom).toBe(last.registeredFrom);
  expect(sorted.registeredBefore).toBe(last.registeredBefore);
  await page.getByRole("button", { name: "Rensa period" }).click();
  await expect(page).not.toHaveURL(/registeredFrom|registeredBefore/);
  await expect(page.getByRole("searchbox", { name: /Sök/ })).toHaveValue("konto");
  await expect(page.getByRole("radio", { name: "Aktiva (2)", exact: true })).toHaveAttribute("aria-checked", "true");
});

for (const [filter, query, selected] of [
  ["registration period", new URLSearchParams(REGISTRATION_PERIOD).toString(), "Alla (4)"],
  ["status=Suspended", "status=Suspended", "Avstängda (0)"],
]) {
  test(`header users navigation resets directory filters: ${filter}`, async ({ page }) => {
    await page.goto(`/admin/anvandare?${query}`);
    await expect(page.getByRole("radio", { name: selected, exact: true })).toHaveAttribute("aria-checked", "true");
    await expect(page.getByRole("table", { name: "Konton" })).not.toContainText("konto.c@example.test");
    await page.getByRole("link", { name: "Användare", exact: true }).click();
    await expect(page).toHaveURL(/\/admin\/anvandare$/);
    await expect(page.getByRole("button", { name: "Rensa period" })).toHaveCount(0);
    await expect(page.getByRole("table", { name: "Konton" })).toContainText("konto.c@example.test");
    await expect(page.getByRole("radio", { name: "Alla (5)", exact: true })).toHaveAttribute("aria-checked", "true");
  });
}

for (const width of [1280, 640]) {
  test(`overview drill links meet hit targets without overlap at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    for (const empty of [false, true]) {
      harness.overviewEmpty = empty;
      await page.goto("/admin");
      // `evaluateAll` does not wait, and the cards stream in after the load event (#2067).
      for (const name of ["Nya användare", "Användare totalt"])
        await expect(card(page, name).getByRole("link").first()).toBeVisible();
      await expect(card(page, "Kräver uppmärksamhet")).toContainText(empty ? "Inga misslyckade bakgrundsjobb." : "bakgrundsjobb har misslyckats");
      const targets = await card(page, "Nya användare").getByRole("link")
        .or(card(page, "Användare totalt").getByRole("link"))
        .or(card(page, "Kräver uppmärksamhet").getByRole("link")).evaluateAll(links => links.map(link => {
        const rect = link.getBoundingClientRect();
        return { text: link.textContent, x: rect.x, y: rect.y, width: rect.width, height: rect.height };
      }));
      // The failed-sends line is a link only while the provider counts failed sends (#1981 PR 2).
      expect(targets).toHaveLength(empty ? 9 : 12);
      const minimum = width <= 768 ? 44 : 32;
      for (const target of targets) {
        expect(target.width, target.text ?? "link width").toBeGreaterThanOrEqual(minimum);
        expect(target.height, target.text ?? "link height").toBeGreaterThanOrEqual(minimum);
      }
      for (let index = 0; index < targets.length; index++) for (const other of targets.slice(index + 1)) {
        const target = targets[index]!;
        const overlaps = target.x < other.x + other.width && other.x < target.x + target.width
          && target.y < other.y + other.height && other.y < target.y + target.height;
        expect(overlaps, `${target.text} / ${other.text}`).toBe(false);
      }
    }
  });
}

test("empty sources retain real zero counts and restricted attention statements", async ({ page }) => {
  harness.overviewEmpty = true;
  await page.goto("/admin");
  await expect(card(page, "Användare totalt").getByRole("link", { name: "0", exact: true })).toBeVisible();
  await expect(card(page, "Senaste händelser")).toContainText("Inga händelser än.");
  await expect(card(page, "Kräver uppmärksamhet")).toContainText("Inga misslyckade bakgrundsjobb.");
  await expect(card(page, "Kräver uppmärksamhet")).toHaveAttribute("data-state", "unknown");
  await verify(page, "empty");
});

test("partial failure keeps other observed sources usable", async ({ page }) => {
  harness.overviewReads.accounts = "error";
  await page.goto("/admin");
  await expect(card(page, "Användare totalt")).toContainText("Uppgifterna kunde inte hämtas");
  await expect(card(page, "Användare totalt").getByRole("link", { name: "0", exact: true })).toHaveCount(0);
  await expect(card(page, "Kräver uppmärksamhet")).toContainText("Väntande raderingar");
  await expect(card(page, "Senaste händelser")).toContainText("Application.StatusTransitioned");
  await verify(page, "partial-failure");
});

test("invalid sampling header is a source failure, never a fabricated zero", async ({ page }) => {
  harness.overviewSampledAt = "invalid";
  await page.goto("/admin");
  await expect(card(page, "Användare totalt")).toContainText("Uppgifterna kunde inte hämtas");
  await expect(card(page, "Användare totalt").getByRole("link", { name: "0", exact: true })).toHaveCount(0);
  await verify(page, "invalid-sampling-time");
});

test("old observations are marked", async ({ page }) => {
  harness.overviewSampledAt = new Date(Date.now() - 300_001).toISOString();
  await page.goto("/admin");
  await expect(card(page, "Användare totalt")).toContainText("äldre än fem minuter");
  await verify(page, "old-observation");
});

for (const width of [1280, 1920, 3440]) {
  test(`the Backup card shows the host's observation at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    await page.goto("/admin");
    const backup = card(page, "Backup");
    await expect(backup).toContainText("Senaste lyckade körning");
    await expect(backup).toContainText("för 10 timmar sedan");
    await expect(backup).toContainText("Nästa planerade körning");
    await expect(backup).toContainText("Uppgift från");
    await expect(backup.getByText("Saknar verifierad datakälla")).toHaveCount(2);
    await expect(backup.getByRole("term")).toHaveText(["Senaste lyckade körning", "Nästa planerade körning", "Extern kopia", "Behålls"]);
    await verify(page, "backup-observed");
  });
}

test("the Backup card tells the state the box is in until the backup is switched on, in the warning form and without an alarm", async ({ page }) => {
  harness.overviewBackup = "switchedOff";
  await page.goto("/admin");
  const backup = card(page, "Backup");
  await expect(backup.getByText("Ingen lyckad körning registrerad")).toHaveClass(/jp-admin-warning/);
  await expect(backup.getByText("Ingen körning planerad")).toHaveClass(/jp-admin-warning/);
  await expect(alerts(page)).toHaveCount(0);
  await verify(page, "backup-switched-off");
  await page.evaluate(() => { document.documentElement.dataset.theme = "dark"; });
  await verify(page, "backup-switched-off-dark");
});

test("the Backup card says that the host has not reported, which is neither a failure nor 'Kommer snart'", async ({ page }) => {
  harness.overviewBackup = "notObserved";
  await page.goto("/admin");
  const backup = card(page, "Backup");
  await expect(backup).toContainText("Servern har inte rapporterat ännu.");
  await expect(backup).not.toContainText("Kommer snart");
  await expect(backup).not.toContainText("kunde inte hämtas");
  await expect(alerts(page)).toHaveCount(0);
  await verify(page, "backup-awaiting");
});

test("a refused or unreadable host file is a failure of the Backup source only", async ({ page }) => {
  harness.overviewBackup = "failed";
  await page.goto("/admin");
  await expect(card(page, "Backup")).toContainText("Uppgifterna kunde inte hämtas");
  await expect(card(page, "Användare totalt").getByRole("link", { name: "5", exact: true })).toBeVisible();
  await verify(page, "backup-failed");
});

test("an old host sample keeps its own time and loses its age", async ({ page }) => {
  harness.overviewBackup = "old";
  await page.goto("/admin");
  const backup = card(page, "Backup");
  await expect(backup).toContainText("Uppgiften är äldre än fem minuter.");
  await expect(backup).not.toContainText("sedan");
  await verify(page, "backup-old");
});

test("a run older than twenty-six hours is marked, with its time", async ({ page }) => {
  harness.overviewBackup = "overdue";
  await page.goto("/admin");
  await expect(card(page, "Backup").getByText("Äldre än 26 timmar")).toHaveClass(/jp-admin-warning/);
  await verify(page, "backup-overdue");
  await page.evaluate(() => { document.documentElement.dataset.theme = "dark"; });
  await verify(page, "backup-overdue-dark");
});

test("an unknown timer is an unknown value, never a date", async ({ page }) => {
  harness.overviewBackup = "timerUnknown";
  await page.goto("/admin");
  await expect(page.getByText("Nästa planerade körning").locator("xpath=following-sibling::dd[1]")).toContainText("Uppgift saknas");
  await verify(page, "backup-timer-unknown");
});

for (const width of [1280, 1920, 3440]) {
  test(`the Server card shows the host's readings at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    await page.goto("/admin");
    const server = card(page, "Server");
    await expect(server).toContainText("CPU");
    await expect(server).toContainText("23,4 %");
    await expect(server).toContainText("Snitt över 30 s");
    await expect(server).toContainText("4,9 av 8,0 GiB");
    await expect(server).toContainText("124,0 GiB ledigt av 200,0 GiB");
    await expect(server).toContainText("Uppgift från");
    await expect(server).not.toContainText("Kommer snart");
    await expect(server).not.toContainText("äldre än");
    await verify(page, "server-measured");
  });
}

for (const width of [1280, 3440]) {
  test(`the Server card says which readings are not measured here, with the disk standing, at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    harness.overviewHost = "unmeasured";
    await page.goto("/admin");
    const server = card(page, "Server");
    await expect(server.getByText("Mäts inte i den här miljön")).toHaveCount(2);
    await expect(server).toContainText("38,0 %");
    await expect(server).toContainText("124,0 GiB ledigt av 200,0 GiB");
    await expect(server).not.toContainText("Kommer snart");
    await expect(alerts(page)).toHaveCount(0);
    await verify(page, "server-unmeasured");
  });
}

test("a first CPU window leaves memory and disk standing", async ({ page }) => {
  harness.overviewHost = "collecting";
  await page.goto("/admin");
  const server = card(page, "Server");
  await expect(server).toContainText("Mäter…");
  await expect(server).toContainText("61,1 %");
  await expect(server).toContainText("38,0 %");
  await verify(page, "server-collecting");
});

test("one failed reading is a failure of that reading only", async ({ page }) => {
  harness.overviewHost = "failedDisk";
  await page.goto("/admin");
  const server = card(page, "Server");
  await expect(server).toContainText("Mätningen misslyckades");
  await expect(server).toContainText("23,4 %");
  await expect(card(page, "Användare totalt").getByRole("link", { name: "5", exact: true })).toBeVisible();
  await verify(page, "server-failed-disk");
});

test("a real zero and a full meter are values, not unknowns", async ({ page }) => {
  harness.overviewHost = "idle";
  await page.goto("/admin");
  await expect(card(page, "Server")).toContainText("0,0 %");
  await verify(page, "server-idle");
  harness.overviewHost = "saturated";
  await page.goto("/admin");
  await expect(card(page, "Server")).toContainText("100,0 %");
  await expect(card(page, "Server")).toContainText("99,9 %");
  await verify(page, "server-saturated");
});

test("a reading the sampler has not renewed keeps its value and its time and is marked old", async ({ page }) => {
  harness.overviewHost = "stale";
  await page.goto("/admin");
  const server = card(page, "Server");
  await expect(server).toContainText("23,4 %");
  await expect(server).toContainText("Mätningen är äldre än 2 minuter.");
  await verify(page, "server-stale");
});

test("a failing host read is a failure of the Server card only", async ({ page }) => {
  harness.overviewReads.host = "error";
  await page.goto("/admin");
  await expect(card(page, "Server")).toContainText("Uppgifterna kunde inte hämtas");
  await expect(card(page, "Server").getByText("%")).toHaveCount(0);
  await expect(card(page, "Backup")).toContainText("Senaste lyckade körning");
  await expect(card(page, "Användare totalt").getByRole("link", { name: "5", exact: true })).toBeVisible();
  await verify(page, "server-failed");
});

test("a refresh keeps the last Server readings, marks the failure at once and announces it", async ({ page }) => {
  await page.clock.install();
  await page.goto("/admin");
  await expect(card(page, "Server")).toContainText("23,4 %");
  // Hydrated: the refresh timer exists only once the script of the page has run.
  await page.getByRole("radio", { name: "7 dagar", exact: true }).click();
  await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
  harness.overviewReads.host = "error";
  const response = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(61_000);
  await response;
  await expect(card(page, "Server")).toContainText("Uppdateringen misslyckades");
  await expect(card(page, "Server")).toContainText("23,4 %");
  await expect(page.getByRole("status").filter({ hasText: "Serverns mätvärden:" })).toContainText("Uppdateringen misslyckades");
  await verify(page, "server-retained-after-failure");
});

test("a refresh that finds the host source refused clears every privileged value", async ({ page }) => {
  await page.clock.install();
  await page.goto("/admin");
  await page.getByRole("radio", { name: "7 dagar", exact: true }).click();
  await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
  harness.overviewReads.host = "forbidden";
  const response = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(61_000);
  expect((await response).status()).toBe(403);
  await expect(page.getByRole("region", { name: "Server", exact: true })).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Användare totalt", exact: true })).toHaveCount(0);
  await verify(page, "server-refused");
});

/** The value of one of the Tjänster card's rows. */
const serviceRow = (page: Page, label: string) =>
  card(page, "Tjänster").locator("dt", { hasText: label }).locator("xpath=following-sibling::dd[1]");

for (const width of [1280, 1920, 3440, 390]) {
  test(`the Tjänster card states what it observed, without a health claim, at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    await page.goto("/admin");
    const services = card(page, "Tjänster");
    await expect(services.getByRole("term")).toHaveText(["Worker", "Tillfälligt lager", "Annonsimport", "Företagsregistret"]);
    await expect(serviceRow(page, "Worker")).toContainText(/^Senaste livstecken \d{4}-\d\d-\d\d\u00A0\d\d:\d\d \(för \d+ sekunder sedan\)$/);
    await expect(serviceRow(page, "Tillfälligt lager")).toHaveText("Svarar");
    await expect(serviceRow(page, "Annonsimport")).toContainText(/^Senaste körning \d{4}-\d\d-\d\d\u00A0\d\d:\d\d \(för \d+ minuter sedan\)$/);
    await expect(serviceRow(page, "Företagsregistret")).toHaveText("Synken är avstängd");
    await expect(services).toContainText("Uppgift från");
    await expect(services.locator(".jp-admin-warning")).toHaveCount(0);
    await expect(services).not.toContainText(/Fungerar|Kommer snart|0 fel|Platsbanken|JobTech/);
    await expect(services.getByRole("link", { name: "Loggar" })).toBeVisible();
    await verify(page, "services-observed");
  });
}

for (const [scenario, label, words] of [
  ["silent", "Worker", /^Inget livstecken sedan \d{4}-\d\d-\d\d\u00A0\d\d:\d\d$/],
  ["noServer", "Worker", "Inget livstecken registrerat"],
  ["unreachable", "Tillfälligt lager", "Svarar inte"],
  ["overdue", "Annonsimport", /^Senaste körning \d{4}-\d\d-\d\d\u00A0\d\d:\d\d, äldre än 25\u00A0minuter$/],
  ["noneRecorded", "Annonsimport", "Ingen körning registrerad"],
  ["errors", "Annonsimport", "3 fel i körningen"],
] as const) for (const width of [1280, 390]) {
  test(`the Tjänster card says ${scenario} in the warning form, with no alarm, at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    harness.overviewServices = scenario;
    await page.goto("/admin");
    await expect(serviceRow(page, label).locator(".jp-admin-warning")).toHaveText(words);
    await expect(card(page, "Tjänster").locator(".jp-admin-warning")).toHaveCount(1);
    await expect(alerts(page)).toHaveCount(0);
    await verify(page, `services-${scenario}`);
  });
}

const REGISTER = "Företagsregistret";
const RUN = String.raw`Senaste körning \d{4}-\d\d-\d\d\u00A0\d\d:\d\d`;
for (const [scenario, warnings] of [
  ["registerOn", []],
  ["registerRefused", ["Inga företag avregistrerades: en säkerhetsgräns stoppade det"]],
  ["registerOverdue", [new RegExp(`^${RUN}, äldre än 8\u00A0dygn$`), "SCB nekade nyckeln", /^SCB-nyckeln gick ut \d{4}-\d\d-\d\d$/]],
  ["registerNone", ["Ingen avslutad körning registrerad", "SCB-nyckelns slutdatum saknas"]],
  ["registerKeySoon", [/^SCB-nyckeln går ut \d{4}-\d\d-\d\d$/]],
] as const) for (const width of [1280, 390]) {
  test(`the register's row says ${scenario}, and the attention card repeats its warnings, at ${width}px (#2403)`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    harness.overviewEmpty = true;
    harness.overviewServices = scenario;
    await page.goto("/admin");
    const row = serviceRow(page, REGISTER);
    await expect(row.locator(".jp-admin-warning")).toHaveText([...warnings]);
    await expect(row).toContainText(scenario === "registerNone" ? "slutdatum saknas" : "SCB-nyckeln");
    await expect(card(page, "Kräver uppmärksamhet").getByRole("link").filter({ hasText: /^Företagsregistret: / }))
      .toHaveCount(warnings.length);
    await expect(alerts(page)).toHaveCount(0);
    await verify(page, `services-${scenario}`);
  });
}

test("the register's row at its longest, in the dark theme (#2403)", async ({ page }) => {
  harness.overviewServices = "registerOverdue";
  await page.goto("/admin");
  await expect(serviceRow(page, REGISTER).locator(".jp-admin-warning")).toHaveCount(3);
  await page.evaluate(() => { document.documentElement.dataset.theme = "dark"; });
  await verify(page, "services-registerOverdue-dark");
});

test("the Tjänster card with every row in need of attention, in both themes", async ({ page }) => {
  harness.overviewServices = "warnings";
  await page.goto("/admin");
  await expect(card(page, "Tjänster").locator(".jp-admin-warning")).toHaveText([
    /^Inget livstecken sedan /, "Svarar inte", /, äldre än 25\u00A0minuter$/, "2 fel i körningen",
  ]);
  await verify(page, "services-warnings");
  await page.evaluate(() => { document.documentElement.dataset.theme = "dark"; });
  await verify(page, "services-warnings-dark");
});

for (const width of [1280, 390]) {
  test(`a sampler that could judge nothing leaves four undetermined rows and no sample time at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    harness.overviewServices = "unknown";
    await page.goto("/admin");
    for (const label of ["Worker", "Tillfälligt lager", "Annonsimport", "Företagsregistret"])
      await expect(serviceRow(page, label)).toHaveText("– Kunde inte avgöras");
    await expect(card(page, "Tjänster")).not.toContainText("Uppgift från");
    await expect(card(page, "Tjänster").locator(".jp-admin-warning")).toHaveCount(0);
    await verify(page, "services-unknown");
  });
}

for (const width of [1280, 390]) {
  test(`a failing services read is a failure of the Tjänster card only at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    harness.overviewReads.services = "error";
    await page.goto("/admin");
    await expect(card(page, "Tjänster")).toContainText("Uppgifterna kunde inte hämtas");
    await expect(card(page, "Tjänster").getByText("–", { exact: true })).toHaveCount(4);
    await expect(card(page, "Server")).toContainText("23,4 %");
    await expect(card(page, "Användare totalt").getByRole("link", { name: "5", exact: true })).toBeVisible();
    await verify(page, "services-failed");
  });
}

test("a refresh keeps the last services rows within the limit and marks the failure, then withdraws them once older", async ({ page }) => {
  await page.clock.install();
  await page.goto("/admin");
  const services = card(page, "Tjänster");
  await expect(serviceRow(page, "Worker")).toContainText("sedan)");
  // Hydrated: the refresh timer exists only once the script of the page has run.
  await page.getByRole("radio", { name: "7 dagar", exact: true }).click();
  await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
  harness.overviewReads.services = "error";
  const first = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(61_000);
  await first;
  await expect(services).toContainText("Uppdateringen misslyckades. Senaste uppgiften visas.");
  await expect(page.getByRole("status").filter({ hasText: "Tjänster:" })).toContainText("Uppdateringen misslyckades");
  await verify(page, "services-retained-after-failure");
  const second = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(60_000);
  await second;
  await expect(services).toContainText("Uppgiften är äldre än 2 minuter.");
  await expect(services).toContainText("Uppgift från");
  for (const label of ["Worker", "Tillfälligt lager", "Annonsimport"])
    await expect(serviceRow(page, label)).toHaveText("– Kunde inte avgöras");
  await expect(services).not.toContainText(/Senaste livstecken|Senaste körning|Svarar/);
  // No row is left to show, so the card never says that the last data is shown: it says it could not be fetched.
  await expect(services).not.toContainText("Senaste uppgiften visas");
  await expect(services.getByText("Uppgifterna kunde inte hämtas. Försök igen om en stund.")).toBeVisible();
  const announced = page.getByRole("status").filter({ hasText: "Tjänster:" });
  await expect(announced).toContainText("Tjänster: Uppgifterna kunde inte hämtas. Försök igen om en stund. Uppgiften är äldre än 2 minuter.");
  // The attention card reads the rows as the card does: withdrawn, so undetermined there too.
  await expect(card(page, "Kräver uppmärksamhet")).toContainText("WorkerKunde inte avgöras");
  await verify(page, "services-retained-old");
});

test("an import run with errors raises the attention card's edge with its own line, in both themes (#2084)", async ({ page }) => {
  harness.overviewEmpty = true;
  harness.overviewServices = "errors";
  await page.goto("/admin");
  await expect(serviceRow(page, "Annonsimport").locator(".jp-admin-warning")).toHaveText("3 fel i körningen");
  const attention = card(page, "Kräver uppmärksamhet");
  // Nothing else needs attention here: no failed job, no pending deletion, a backup that ran.
  await expect(attention).toHaveAttribute("data-state", "raised");
  await expect(attention.getByRole("link", { name: "Annonsimport: 3 fel i körningen", exact: true }))
    .toHaveAttribute("href", "#admin-overview-services");
  await expect(alerts(page)).toHaveCount(0);
  await verify(page, "services-errors-attention");
  await page.evaluate(() => { document.documentElement.dataset.theme = "dark"; });
  await verify(page, "services-errors-attention-dark");
});

test("a refresh that finds the services source refused clears every privileged value", async ({ page }) => {
  await page.clock.install();
  await page.goto("/admin");
  await page.getByRole("radio", { name: "7 dagar", exact: true }).click();
  await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
  harness.overviewReads.services = "forbidden";
  const response = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(61_000);
  expect((await response).status()).toBe(403);
  await expect(page.getByRole("region", { name: "Tjänster", exact: true })).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Användare totalt", exact: true })).toHaveCount(0);
});

test("the attention card lists the box's present Backup state and links each line to the Backup card (#2084)", async ({ page }) => {
  harness.overviewBackup = "switchedOff";
  await page.goto("/admin");
  const attention = card(page, "Kräver uppmärksamhet");
  await expect(attention).toHaveAttribute("data-state", "raised");
  for (const name of ["Backup: Ingen lyckad körning registrerad", "Backup: Ingen körning planerad"])
    await expect(attention.getByRole("link", { name })).toHaveAttribute("href", "#admin-overview-backup");
  await expect(alerts(page)).toHaveCount(0);
  await verify(page, "attention-backup-off");
  await attention.getByRole("link", { name: "Backup: Ingen körning planerad" }).click();
  await expect(page).toHaveURL(/#admin-overview-backup$/);
  await expect(page.getByRole("heading", { level: 2, name: "Backup", exact: true })).toBeInViewport();
});

for (const width of [1280, 390]) {
  test(`the attention card names each service in need of attention and links it to the Tjänster card at ${width}px (#2084)`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    harness.overviewServices = "warnings";
    harness.overviewBackup = "switchedOff";
    await page.goto("/admin");
    const attention = card(page, "Kräver uppmärksamhet");
    await expect(attention).toHaveAttribute("data-state", "raised");
    const services = attention.getByRole("link").filter({ hasText: /^(Worker|Tillfälligt lager|Annonsimport): / });
    await expect(services).toHaveText([
      /^Worker: Inget livstecken sedan \d{4}-\d\d-\d\d\s\d\d:\d\d$/,
      "Tillfälligt lager: Svarar inte",
      /^Annonsimport: Senaste körning \d{4}-\d\d-\d\d\s\d\d:\d\d, äldre än 25\sminuter$/,
      "Annonsimport: 2 fel i körningen",
    ]);
    for (const link of await services.all()) {
      await expect(link).toHaveAttribute("href", "#admin-overview-services");
      // The link is a flex box: its words are one item, so a line with an unbroken instant flows as one sentence.
      expect(await link.evaluate((anchor) => anchor.childNodes.length)).toBe(1);
    }
    // Every line a hit target of its own, none on top of another.
    const targets = await attention.getByRole("link").evaluateAll(links => links.map(link => {
      const rect = link.getBoundingClientRect();
      return { text: link.textContent, x: rect.x, y: rect.y, width: rect.width, height: rect.height };
    }));
    const minimum = width <= 768 ? 44 : 32;
    for (const target of targets) expect(target.height, target.text ?? "link height").toBeGreaterThanOrEqual(minimum);
    for (let index = 0; index < targets.length; index++) for (const other of targets.slice(index + 1)) {
      const target = targets[index]!;
      expect(target.y + target.height <= other.y || other.y + other.height <= target.y, `${target.text} / ${other.text}`).toBe(true);
    }
    await expect(alerts(page)).toHaveCount(0);
    await verify(page, "attention-raised");
  });
}

test("the attention card says which host sources it could not read, and raises nothing for them (#2084)", async ({ page }) => {
  harness.overviewEmpty = true;
  harness.overviewReads.backup = "error";
  harness.overviewServices = "unknown";
  await page.goto("/admin");
  const attention = card(page, "Kräver uppmärksamhet");
  await expect(attention).toContainText("BackupUppgifterna kunde inte hämtas");
  for (const row of ["Worker", "Tillfälligt lager", "Annonsimport", "Företagsregistret"]) await expect(attention).toContainText(`${row}Kunde inte avgöras`);
  await expect(attention).toHaveAttribute("data-state", "unknown");
  await expect(attention).not.toContainText("Inget kräver uppmärksamhet");
  await verify(page, "attention-unread");
});

test("the hosts are asked only once an admin read has succeeded, and not at all when every first read refuses", async ({ page }) => {
  await page.goto("/admin");
  const overview = harness.requests.filter(route => route.includes("/overview/") || route.includes("/audit-log") || route.includes("/jobs/failed"));
  // Backup, Server and Tjänster are asked beside the slower reads, not after them: the order among the first six
  // requests is not the contract, only that none of them was the first and that all six were made.
  expect(overview.indexOf("GET /api/v1/admin/overview/backup")).toBeGreaterThanOrEqual(1);
  expect(overview.indexOf("GET /api/v1/admin/overview/host")).toBeGreaterThanOrEqual(1);
  expect(overview.indexOf("GET /api/v1/admin/overview/services")).toBeGreaterThanOrEqual(1);
  expect(overview).toHaveLength(6);

  harness.requests.length = 0;
  harness.mode = "unauthorized";
  await page.goto("/admin");
  expect(harness.requests).not.toContain("GET /api/v1/admin/overview/backup");
  expect(harness.requests).not.toContain("GET /api/v1/admin/overview/host");
  expect(harness.requests).not.toContain("GET /api/v1/admin/overview/services");
});

test("a refresh keeps the last Backup value, marks the failure at once and announces it", async ({ page }) => {
  await page.clock.install();
  await page.goto("/admin");
  await expect(card(page, "Backup")).toContainText("Senaste lyckade körning");
  // Hydrated: the refresh timer exists only once the page's script has run.
  await page.getByRole("radio", { name: "7 dagar", exact: true }).click();
  await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
  harness.overviewReads.backup = "error";
  const response = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(61_000);
  await response;
  await expect(card(page, "Backup")).toContainText("Uppdateringen misslyckades");
  await expect(card(page, "Backup")).toContainText("Nästa planerade körning");
  await expect(page.getByRole("status").filter({ hasText: "Backup:" })).toContainText("Uppdateringen misslyckades");
  await verify(page, "backup-retained-after-failure");
});

test("a refresh that finds the Backup source refused clears every privileged value", async ({ page }) => {
  await page.clock.install();
  await page.goto("/admin");
  await page.getByRole("radio", { name: "7 dagar", exact: true }).click();
  await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
  harness.overviewReads.backup = "forbidden";
  const response = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(61_000);
  expect((await response).status()).toBe(403);
  await expect(page.getByRole("region", { name: "Backup", exact: true })).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Användare totalt", exact: true })).toHaveCount(0);
  await verify(page, "backup-refused");
});

test("refresh retains good values on ordinary failure and projects data before the browser", async ({ page }) => {
  await page.clock.install();
  await page.goto("/admin");
  await page.getByRole("radio", { name: "7 dagar", exact: true }).click();
  await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
  harness.overviewReads.accounts = "error";
  const response = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(61_000);
  const refresh = await response;
  expect(refresh.headers()["cache-control"]).toBe("private, no-store");
  const body = await refresh.text();
  expect(body).not.toMatch(/192\.0\.2|userAgent|correlationId|userId|jobId|jobType|errorCategory/);
  await expect(card(page, "Användare totalt")).toContainText("Uppdateringen misslyckades");
  await expect(card(page, "Användare totalt").getByRole("link", { name: "5", exact: true })).toBeVisible();
  const announcement = page.getByRole("status").filter({ hasText: "Kontostatistik:" });
  await expect(announcement).toHaveAttribute("aria-live", "polite");
  await expect(announcement).toHaveAttribute("aria-atomic", "true");
  await expect(announcement).toContainText("Uppdateringen misslyckades");
  await verify(page, "retained-after-failure");
  harness.overviewReads.accounts = "ok";
  harness.overviewSampledAt = new Date().toISOString();
  const recovered = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
  await page.clock.runFor(60_000);
  await recovered;
  await expect(announcement).toContainText("Uppgifterna är aktuella.");
});

for (const width of [1280, 3440]) for (const mode of ["unauthorized", "forbidden"] as const) {
  test(`refresh ${mode} clears all privileged data at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1200 });
    await page.clock.install();
    await page.goto("/admin");
    await page.getByRole("radio", { name: "7 dagar", exact: true }).click();
    await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toHaveAttribute("aria-checked", "true");
    harness.overviewReads.audit = mode;
    const response = page.waitForResponse(answer => answer.url().endsWith("/api/admin/oversikt"));
    await page.clock.runFor(61_000);
    expect((await response).status()).toBe(mode === "unauthorized" ? 401 : 403);
    await expect(page.getByRole("region", { name: "Användare totalt", exact: true })).toHaveCount(0);
    await expect(page.getByRole("alert").filter({ hasText: /Du är inte inloggad längre|Din session saknar Admin-rollen/ })).toContainText(mode === "unauthorized" ? "Du är inte inloggad längre" : "Din session saknar Admin-rollen");
    await verify(page, mode);
  });
}

test("actual two-hundred-percent browser zoom keeps overview and drill-down usable", async () => {
  const temporaryRoot = resolve(tmpdir());
  const directory = mkdtempSync(join(temporaryRoot, "admin-overview-zoom-"));
  let zoomContext: BrowserContext | undefined;
  try {
    const extension = join(directory, "extension");
    mkdirSync(extension);
    writeFileSync(join(extension, "manifest.json"), JSON.stringify({
      manifest_version: 3, name: "Local admin zoom verification", version: "1.0",
      host_permissions: ["https://localhost/*"], background: { service_worker: "background.js" },
    }));
    writeFileSync(join(extension, "background.js"), "chrome.runtime.onInstalled.addListener(() => {});");
    zoomContext = await chromium.launchPersistentContext(join(directory, "profile"), {
      channel: "chromium", headless: true, ignoreHTTPSErrors: true, baseURL: APP_ORIGIN,
      viewport: { width: 1280, height: 1000 }, deviceScaleFactor: 1,
      args: [`--disable-extensions-except=${extension}`, `--load-extension=${extension}`],
    });
    await zoomContext.addCookies([{ name: SESSION_COOKIE, value: SESSION_ID, url: APP_ORIGIN,
      secure: true, httpOnly: true, sameSite: "Strict" }]);
    const worker = zoomContext.serviceWorkers()[0] ?? await zoomContext.waitForEvent("serviceworker");
    const page = zoomContext.pages()[0] ?? await zoomContext.newPage();
    await page.goto("/admin");
    const zoom = await worker.evaluate(async origin => {
      const tabs = (globalThis as unknown as { chrome: { tabs: {
        query: (options: { active: boolean; currentWindow: boolean }) => Promise<{ id?: number; url?: string }[]>;
        setZoom: (tabId: number, factor: number) => Promise<void>;
        getZoom: (tabId: number) => Promise<number>;
      } } }).chrome.tabs;
      const [tab] = await tabs.query({ active: true, currentWindow: true });
      if (typeof tab?.id !== "number" || !tab.url?.startsWith(origin + "/"))
        throw new Error("Zoom verification requires the local admin tab");
      await tabs.setZoom(tab.id, 2);
      return await tabs.getZoom(tab.id);
    }, APP_ORIGIN);
    expect(zoom).toBe(2);
    await expect.poll(() => page.evaluate(() => window.devicePixelRatio)).toBe(2);
    await expect.poll(() => page.evaluate(() => window.innerWidth)).toBe(640);
    await expect(card(page, "Användare totalt").getByRole("link", { name: "5", exact: true })).toBeVisible();
    await page.getByRole("radio", { name: "30 dagar", exact: true }).focus();
    await page.keyboard.press("ArrowLeft");
    await expect(page.getByRole("radio", { name: "7 dagar", exact: true })).toBeFocused();
    await page.getByRole("heading", { level: 1, name: "Översikt", exact: true }).scrollIntoViewIfNeeded();
    await verify(page, "actual-zoom-200-overview", zoom);
    await card(page, "Backup").scrollIntoViewIfNeeded();
    await verify(page, "actual-zoom-200-backup", zoom);
    await card(page, "Server").scrollIntoViewIfNeeded();
    await verify(page, "actual-zoom-200-server", zoom);
    await page.getByRole("radiogroup").scrollIntoViewIfNeeded();
    await verify(page, "actual-zoom-200-chart", zoom);
    await card(page, "Nya användare").getByRole("link", { name: /senaste 30 kalenderdagarna/i }).click();
    await expect(page.getByRole("table", { name: "Konton" })).toContainText("konto.b@example.test");
    await expect(page.getByRole("button", { name: "Rensa period" })).toBeVisible();
    await page.getByRole("heading", { level: 1, name: "Användare", exact: true }).scrollIntoViewIfNeeded();
    await verify(page, "actual-zoom-200-directory", zoom);
  } finally {
    try { await zoomContext?.close(); }
    finally {
      if (dirname(directory) !== temporaryRoot || !basename(directory).startsWith("admin-overview-zoom-"))
        throw new Error("Zoom cleanup target is outside its temporary root");
      rmSync(directory, { recursive: true, force: true, maxRetries: 3, retryDelay: 100 });
    }
  }
});

for (const width of [1280, 3440]) {
  test(`initial loading and source timeout at ${width}px`, async ({ page }) => {
    test.setTimeout(45_000);
    harness.overviewDelayMs = 11_000;
    await page.setViewportSize({ width, height: 1200 });
    const navigation = page.goto("/admin", { waitUntil: "commit" });
    await navigation;
    await expect(page.getByRole("status").filter({ hasText: "Hämtar" })).toBeVisible();
    await verify(page, "loading");
    await expect(card(page, "Användare totalt")).toContainText("Uppgifterna kunde inte hämtas", { timeout: 15_000 });
    await verify(page, "source-timeout");
  });
}
test("non-resting overview sections at 3440px", async ({ page }) => {
  await page.setViewportSize({ width: 3440, height: 1200 });
  harness.overviewEmpty = true;
  await page.goto("/admin");
  await expect(card(page, "Senaste händelser")).toContainText("Inga händelser än.");
  await verify(page, "empty");
  harness.reset();
  harness.overviewReads.accounts = "error";
  await page.goto("/admin");
  await expect(card(page, "Användare totalt")).toContainText("Uppgifterna kunde inte hämtas");
  await verify(page, "partial-failure");
});
test("invalid registration period offers a clear recovery", async ({ page }) => {
  await page.goto("/admin/anvandare?registeredFrom=invalid");
  await expect(page.getByRole("alert").filter({ hasText: "Filtret kunde inte läsas" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Rensa period", exact: true })).toBeVisible();
  await verify(page, "invalid-registration-period");
});

for (const width of [1024, 1280, 3440]) {
  test(`stored long audit event codes remain readable at ${width}px`, async ({ page }) => {
    harness.overviewLongEvent = true;
    await page.setViewportSize({ width, height: 1200 });
    await page.goto("/admin");
    await expect(card(page, "Senaste händelser")).toContainText("JobSeeker.FollowedCompanyNotificationConsentUpdated");
    await expect(card(page, "Senaste händelser")).toContainText("00000000-0000-4000-8000-000000000021");
    const references = await card(page, "Senaste händelser").locator("li > span").evaluateAll(items => items.map(item => {
      const rect = item.getBoundingClientRect();
      const lineHeight = Number.parseFloat(getComputedStyle(item).lineHeight);
      return { width: rect.width, lines: rect.height / lineHeight };
    }));
    for (const reference of references) {
      expect(reference.width).toBeGreaterThanOrEqual(120);
      expect(reference.lines).toBeLessThanOrEqual(4);
    }
    await verify(page, "long-stored-event");
  });
}

for (const width of [1280, 3440, 640]) {
  test("account runtime boundary keeps the frame and heading focus at " + width + "px", async ({ page }) => {
    await page.setViewportSize({ width, height: width === 640 ? 500 : 1200 });
    await page.goto("/admin/anvandare", { waitUntil: "networkidle" });
    // The browser's failed script request is the actor; the panel's lazy import rejects.
    const failedScripts: string[] = [];
    await page.route("**/_next/static/chunks/*.js", async route => {
      failedScripts.push(route.request().url());
      await route.abort("failed");
    });
    await page.getByRole("button", { name: "konto.e@example.test", exact: true }).click();
    const heading = page.getByRole("heading", { name: "Sidan kunde inte visas", exact: true });
    await expect(heading).toBeVisible();
    expect(failedScripts.length).toBeGreaterThan(0);
    await expect(heading).toBeFocused();
    await expect(page.getByRole("banner")).toBeVisible();
    await expect(page.getByRole("contentinfo")).toBeVisible();
    await page.keyboard.press("Tab");
    await expect(page.getByRole("button", { name: "Försök igen", exact: true })).toBeFocused();
    await page.unroute("**/_next/static/chunks/*.js");
    await verify(page, "account-runtime-error");
  });
}
