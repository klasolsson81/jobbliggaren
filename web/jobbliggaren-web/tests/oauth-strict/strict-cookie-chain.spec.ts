import { test, expect, type Page } from "@playwright/test";
import {
  APP_ORIGIN,
  CALLBACK_PATH,
  PROBE_COOKIE,
  REFUSED_EXTERNAL_PATH,
  SESSION_ID,
  START_PATH,
  CONTROL_CONSENT_URL,
  startHarness,
  type Harness,
  type Recorded,
} from "./servers";

// The premise under ADR 0142 D8's continuation document, measured per engine (#1744): a Strict cookie
// set on a 3xx inside a cross-site chain is not sent on the next hop, and one set on a 200 document
// is sent on that document's own navigation. Branches (ii) and (iii) are the controls: without them a
// same-site harness would make (i) pass as a no-op.

const STATE_COOKIE = "__Host-jobbliggaren_oauth";
const SESSION_COOKIE = "__Host-jobbliggaren_session";
const FLOW_COOKIE = "__Host-jobbliggaren_login";

let harness: Harness;

test.beforeAll(async () => {
  harness = await startHarness();
});
test.afterAll(async () => {
  await harness.stop();
});
test.beforeEach(() => harness.reset());
test.afterEach(() => {
  expect(requestTo(REFUSED_EXTERNAL_PATH), "a redirect tried to leave the machine").toBeUndefined();
});

const requestTo = (path: string): Recorded | undefined => harness.requests.find((r) => r.path.startsWith(path));

function afterCallback(): Recorded[] {
  const at = harness.requests.findIndex((r) => r.path.startsWith(CALLBACK_PATH));
  return at < 0 ? [] : harness.requests.slice(at + 1);
}

/** From the login page to the provider's consent page, whose button carries `code` back. */
async function startWithGoogle(page: Page, code: string): Promise<void> {
  harness.code = code;
  await page.goto("/logga-in");
  await page.getByRole("button", { name: "Fortsätt med Google" }).click();
  await page.locator("#approve").waitFor();
}

const starts = (): Recorded[] => harness.requests.filter((r) => r.path.startsWith(START_PATH));

test("(i) the app's callback: the Strict session cookie rides the continuation hop", async ({ page }) => {
  await startWithGoogle(page, "signedIn");
  await page.locator("#approve").click();

  await expect.poll(() => afterCallback().length).toBeGreaterThan(0);
  const callback = requestTo(CALLBACK_PATH)!;
  expect(callback.cookies[STATE_COOKIE], "the Lax state cookie crossed the provider's hop").toBeDefined();
  expect(callback.setCookies.find((c) => c.startsWith(`${SESSION_COOKIE}=${SESSION_ID};`))).toMatch(
    /SameSite=Strict/i
  );
  const hop = afterCallback()[0]!;
  expect(hop.path).toBe("/oversikt");
  expect(hop.cookies[SESSION_COOKIE]).toBe(SESSION_ID);
});

test("(ii) control: in this harness a Strict cookie set on a 302 in the chain is NOT sent on the next hop", async ({
  page,
}) => {
  await page.goto(CONTROL_CONSENT_URL);
  await page.locator("#approve").click();

  await expect.poll(() => requestTo("/__control/landing")).toBeDefined();
  expect(requestTo("/__control/landing")!.cookies[PROBE_COOKIE]).toBeUndefined();
  // Stored all the same: the absence above is the hop's, not a refused cookie.
  harness.reset();
  await page.goto("/__control/landing");
  expect(requestTo("/__control/landing")!.cookies[PROBE_COOKIE]).toBe("1");
});

test("(iii) control: without the provider's hop the same 302 carries it, so the hop is the variable", async ({
  page,
}) => {
  await page.goto("/__control/same-site-page");
  await page.locator("#go").click();

  await expect.poll(() => requestTo("/__control/landing")).toBeDefined();
  expect(requestTo("/__control/landing")!.cookies[PROBE_COOKIE]).toBe("1");
});

test("(iv) mutant: a Strict state cookie never reaches the callback, which refuses", async ({ page, context }) => {
  harness.strictStateCookie = true;
  await startWithGoogle(page, "signedIn");
  expect((await context.cookies()).find((c) => c.name === STATE_COOKIE)?.sameSite).toBe("Strict");
  await page.locator("#approve").click();

  await expect.poll(() => afterCallback().length).toBeGreaterThan(0);
  expect(requestTo(CALLBACK_PATH)!.cookies[STATE_COOKIE]).toBeUndefined();
  expect(harness.callbacks).toEqual([]);
  expect(afterCallback()[0]!.path).toBe("/logga-in");
});

test("(v) consent: the Strict flow cookie rides the hop and the step renders", async ({ page }) => {
  await startWithGoogle(page, "consent");
  await page.locator("#approve").click();

  await expect(page.getByRole("heading", { level: 1, name: "Skapa ditt konto" })).toBeVisible();
  const hop = afterCallback()[0]!;
  expect(hop.path).toBe("/logga-in/villkor");
  expect(hop.cookies[FLOW_COOKIE]).toBeDefined();
});

test("(vi) nothing after the callback carries its code or state in a Referer, nor leaves the app", async ({
  page,
  context,
}) => {
  const elsewhere: string[] = [];
  let callbackSeen = false;
  context.on("request", (request) => {
    if (request.url().startsWith(`${APP_ORIGIN}${CALLBACK_PATH}`)) callbackSeen = true;
    else if (callbackSeen && !request.url().startsWith(APP_ORIGIN)) elsewhere.push(request.url());
  });
  await startWithGoogle(page, "signedIn");
  await page.locator("#approve").click();
  await expect.poll(() => afterCallback().length).toBeGreaterThan(0);
  await page.waitForLoadState("load");

  expect(afterCallback()[0]!.path).toBe("/oversikt");
  const state = requestTo(CALLBACK_PATH)!.cookies[STATE_COOKIE]!;
  for (const request of afterCallback()) {
    expect(request.referer ?? "", request.path).not.toContain("code=");
    expect(request.referer ?? "", request.path).not.toContain(state);
  }
  expect(elsewhere).toEqual([]);
});

test("(vii) refresh blocked: the link appears after the hold, and its click carries the Strict session", async ({
  page,
}) => {
  // #1746, DESIGN.md §11.6: the document holds its content invisible for two seconds. The actor in operation is a
  // browser that blocks the meta refresh (Firefox's accessibility.blockautorefresh); answering the refresh's
  // navigation with 204 is this test's mechanism, since a 204 leaves the document where it is.
  await page.route("**/oversikt", (route) => route.fulfill({ status: 204 }));
  await startWithGoogle(page, "signedIn");
  await page.locator("#approve").click();
  await page.waitForURL(`**${CALLBACK_PATH}**`);

  const link = page.getByRole("link", { name: "Fortsätt", exact: true });
  await expect(page.locator("main")).toBeHidden();
  await expect(link).toBeVisible({ timeout: 6_000 });
  expect(afterCallback().some((r) => r.path.startsWith("/oversikt"))).toBe(false);

  await page.unroute("**/oversikt");
  await link.click();
  await expect.poll(() => afterCallback().find((r) => r.path === "/oversikt")).toBeDefined();
  expect(afterCallback().find((r) => r.path === "/oversikt")!.cookies[SESSION_COOKIE]).toBe(SESSION_ID);
});

// #2397: the row is a form that posts to the start, and the start answers a document that sends the browser on.

test("(viii) the start: one form post, answered by a document, binds the browser before the provider", async ({
  page,
}) => {
  await startWithGoogle(page, "signedIn");

  expect(starts().map((r) => r.method)).toEqual(["POST"]);
  const state = /^__Host-jobbliggaren_oauth=([^;]+);/.exec(
    starts()[0]!.setCookies.find((c) => c.startsWith(`${STATE_COOKIE}=`)) ?? ""
  )?.[1];
  expect(state).toBeDefined();
  // The provider was handed the state the cookie carries, and nothing of the page the login began on.
  expect(new URL(page.url()).searchParams.get("state")).toBe(state);
  expect(await page.evaluate(() => document.referrer)).toBe("");

  await page.locator("#approve").click();
  await expect.poll(() => afterCallback().length).toBeGreaterThan(0);
  expect(requestTo(CALLBACK_PATH)!.cookies[STATE_COOKIE]).toBe(state);
});

test("(ix) back from the provider lands on the login page, never on the start's document or a resubmission", async ({
  page,
}) => {
  await startWithGoogle(page, "signedIn");
  const dialogs: string[] = [];
  page.on("dialog", (dialog) => {
    dialogs.push(dialog.type());
    void dialog.dismiss();
  });

  await page.goBack();

  await expect(page.getByRole("heading", { level: 1, name: "Logga in eller skapa konto" })).toBeVisible();
  expect(new URL(page.url()).pathname).toBe("/logga-in");
  expect(starts().map((r) => r.method)).toEqual(["POST"]);
  expect(dialogs).toEqual([]);
});

test("(x) refresh blocked on the start's document: the link appears after the hold and leads to the provider", async ({
  page,
}) => {
  // The actor in operation is a browser that blocks the meta refresh, as in (vii); a 204 leaves the document
  // where it is.
  await page.route("**/authorize**", (route) => route.fulfill({ status: 204 }));
  await page.goto("/logga-in");
  await page.getByRole("button", { name: "Fortsätt med Google" }).click();
  await page.waitForURL(`**${START_PATH}`);

  const link = page.getByRole("link", { name: "Fortsätt", exact: true });
  await expect(page.locator("main")).toBeHidden();
  await expect(link).toBeVisible({ timeout: 6_000 });

  await page.unroute("**/authorize**");
  await link.click();
  await page.locator("#approve").waitFor();
  expect(starts().map((r) => r.method)).toEqual(["POST"]);
});

test("(xi) a link to the start mints nothing in any engine: it lands on the login page with no state cookie", async ({
  page,
  context,
}) => {
  await page.goto(`${START_PATH}?next=%2Fcv`);

  await expect(page.getByRole("heading", { level: 1, name: "Logga in eller skapa konto" })).toBeVisible();
  expect(starts().map((r) => r.method)).toEqual(["GET"]);
  expect((await context.cookies()).find((c) => c.name === STATE_COOKIE)).toBeUndefined();
});
