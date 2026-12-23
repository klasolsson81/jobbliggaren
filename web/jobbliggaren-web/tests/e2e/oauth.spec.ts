import { expect } from "@playwright/test";
import { test } from "./helpers/test";

// #1744, #2397 (ADR 0142 D8). Needs an api that registers Google: e2e.yml gives it a fake client.

const AUTHORIZATION_ENDPOINT = "https://accounts.google.com/o/oauth2/v2/auth";
const START_PATH = "/api/auth/oauth/google/start";
const STATE_COOKIE = "__Host-jobbliggaren_oauth";

test.describe("Fortsätt med Google", () => {
  test("is a form's submit button, and its start binds this browser to the flow", async ({ page, context, baseURL }) => {
    // The start answers a document that sends the browser on to Google. It is taken here, before the
    // browser reads it, and answered with a stub, so no request reaches Google.
    let method = "";
    let origin: string | undefined;
    let status = 0;
    let document = "";
    await page.route(
      (url) => url.pathname === START_PATH,
      async (route) => {
        const request = route.request();
        const headers = await request.allHeaders();
        method = request.method();
        origin = headers["origin"];
        // The suite serves the production build over plain http, where the edge that terminates TLS in
        // operation is absent. The start compares the Origin against https, so the scheme is the edge's.
        const response = await route.fetch({
          headers: { ...headers, origin: (origin ?? "").replace(/^http:/, "https:") },
        });
        status = response.status();
        document = await response.text();
        await route.fulfill({ status: 200, contentType: "text/html", body: "<!doctype html><title>stub</title>" });
      }
    );

    await page.goto("/logga-in?next=%2Fcv");
    const google = page.getByRole("button", { name: "Fortsätt med Google" });
    expect(
      await google.evaluate((el) => {
        const form = el.closest("form");
        return {
          tag: el.tagName,
          type: el.getAttribute("type"),
          action: form?.getAttribute("action"),
          method: form?.getAttribute("method"),
          next: form?.querySelector<HTMLInputElement>('input[name="next"]')?.value,
        };
      })
    ).toEqual({ tag: "BUTTON", type: "submit", action: START_PATH, method: "post", next: "/cv" });
    // #2397: nothing on the page is a link to a start.
    expect(await page.locator('a[href*="/api/auth/oauth/"]').count()).toBe(0);

    await google.click();
    await expect.poll(() => document).not.toBe("");
    expect(method).toBe("POST");
    // The page is served with a referrer policy under which a form post carries its origin, never `null`.
    expect(origin).toBe(new URL(baseURL!).origin);
    expect(status).toBe(200);

    const refresh = /<meta http-equiv="refresh" content="0;url=([^"]+)">/.exec(document)?.[1] ?? "";
    const link = /<a href="([^"]+)"/.exec(document)?.[1] ?? "";
    expect(refresh).not.toBe("");
    expect(link).toBe(refresh);
    const authorization = new URL(refresh.replaceAll("&amp;", "&"));
    expect(`${authorization.origin}${authorization.pathname}`).toBe(AUTHORIZATION_ENDPOINT);
    expect(authorization.searchParams.get("response_type")).toBe("code");
    expect(authorization.searchParams.get("code_challenge_method")).toBe("S256");
    expect(authorization.searchParams.get("prompt")).toBe("select_account consent");
    expect(new URL(authorization.searchParams.get("redirect_uri") ?? "").pathname).toBe(
      "/api/auth/oauth/google/callback"
    );

    const cookie = (await context.cookies()).find((c) => c.name === STATE_COOKIE);
    expect(cookie).toMatchObject({
      value: authorization.searchParams.get("state"),
      httpOnly: true,
      secure: true,
      sameSite: "Lax",
      path: "/",
    });
    expect(cookie!.expires - Date.now() / 1000).toBeLessThanOrEqual(600);
    expect(cookie!.expires).toBeGreaterThan(Date.now() / 1000);
  });

  test("a link to the start mints nothing and lands on the login page", async ({ page, context }) => {
    const response = await page.goto(`${START_PATH}?next=%2Fcv`);

    expect(new URL(page.url()).pathname).toBe("/logga-in");
    expect(response?.request().redirectedFrom()?.url()).toContain(START_PATH);
    expect((await context.cookies()).find((c) => c.name === STATE_COOKIE)).toBeUndefined();
  });

  // Declared unreachable: no path in src answers a form with a redirect to the provider (the start answers
  // a document, `start/route.test.ts`). This asserts only that the page degrades safely if one appears.
  test("a form never reaches the provider through a redirect: the CSP refuses it", async ({ page }) => {
    const redirecting = "/__control/form-redirect";
    await page.route(
      (url) => url.pathname === redirecting,
      (route) => route.fulfill({ status: 302, headers: { location: AUTHORIZATION_ENDPOINT } })
    );
    await page.goto("/logga-in");
    const violated = page.evaluate(
      () =>
        new Promise<string>((resolve) => {
          document.addEventListener("securitypolicyviolation", (event) => resolve(event.violatedDirective), {
            once: true,
          });
        })
    );
    await page.evaluate((action) => {
      const form = document.createElement("form");
      form.method = "post";
      form.action = action;
      document.body.append(form);
      form.submit();
    }, redirecting);

    expect(await violated).toBe("form-action");
    expect(new URL(page.url()).pathname).toBe("/logga-in");
  });
});
