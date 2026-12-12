import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { NextRequest } from "next/server";
import { decodeLoginFlow } from "@/lib/auth/login-flow";

vi.mock("@/lib/env", () => ({ env: { BACKEND_URL: "http://test-backend" } }));

vi.mock("next-intl/server", async () => {
  const { createTranslator } = await import("next-intl");
  const sv = (await import("../../../../../../../messages/sv")).default;
  return {
    getLocale: async () => "sv",
    getTranslations: async ({ namespace }: { locale: string; namespace: "pages" | "metadata" }) =>
      createTranslator({ locale: "sv", messages: sv, namespace }),
  };
});

import { GET, POST } from "./route";

const STATE = "k3Qm9xZ0aB1cD2eF3gH4iJ5kL6mN7oP8qR9sT0uV1wX";
const AUTHORIZE = `https://accounts.google.com/o/oauth2/v2/auth?client_id=x&state=${STATE}&code_challenge=c&code_challenge_method=S256`;
// `GitHubIdentityProvider.BuildAuthorizeUrl`'s shape. `ExternalLoginMirrorWireContractTests` binds the endpoint to
// the adapter's own.
const GITHUB_AUTHORIZE = `https://github.com/login/oauth/authorize?client_id=x&redirect_uri=https%3A%2F%2Fjobbliggaren.se%2Fapi%2Fauth%2Foauth%2Fgithub%2Fcallback&scope=user%3Aemail&prompt=select_account&state=${STATE}&code_challenge=c&code_challenge_method=S256`;
// `LinkedInIdentityProvider.BuildAuthorizeUrl`'s shape: no PKCE and no nonce. The same wire test binds the endpoint.
const LINKEDIN_AUTHORIZE = `https://www.linkedin.com/oauth/v2/authorization?response_type=code&client_id=x&redirect_uri=https%3A%2F%2Fjobbliggaren.se%2Fapi%2Fauth%2Foauth%2Flinkedin%2Fcallback&scope=openid%20email&state=${STATE}`;

const FORM = "application/x-www-form-urlencoded";

type StartInit = {
  provider?: string;
  /** The form's fields, or a raw body. Bytes carry no media type of their own. */
  body?: Record<string, string> | string | Uint8Array<ArrayBuffer>;
  headers?: Record<string, string | null>;
};

/** The request a browser sends when the row's form on `/logga-in` is submitted. */
function start({ provider = "google", body = {}, headers = {} }: StartInit = {}) {
  const merged: Record<string, string | null> = {
    host: "localhost",
    origin: "http://localhost",
    "content-type": FORM,
    "x-forwarded-for": "203.0.113.9",
    ...headers,
  };
  const request = new NextRequest(`http://localhost/api/auth/oauth/${provider}/start`, {
    method: "POST",
    headers: Object.fromEntries(Object.entries(merged).filter((entry): entry is [string, string] => entry[1] !== null)),
    body: typeof body === "string" || ArrayBuffer.isView(body) ? body : new URLSearchParams(body).toString(),
  });
  return POST(request, { params: Promise.resolve({ provider }) });
}

function get(headers: Record<string, string> = {}, query = "") {
  return GET(new NextRequest(`http://localhost/api/auth/oauth/google/start${query}`, { headers }));
}

function backendAnswers(status: number, body: unknown) {
  const fetchMock = vi.fn<typeof fetch>(async () =>
    new Response(typeof body === "string" ? body : JSON.stringify(body), {
      status,
      headers: { "Content-Type": status >= 400 ? "application/problem+json" : "application/json" },
    })
  );
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

function setCookie(response: Response, name: string): string | undefined {
  return response.headers.getSetCookie().find((c) => c.startsWith(`${name}=`));
}

function noticeOf(response: Response) {
  const raw = setCookie(response, "__Host-jobbliggaren_login");
  return raw ? decodeLoginFlow(raw.split(";")[0]!.split("=").slice(1).join("=")) : null;
}

/** Where the document sends the browser: its refresh and its link, which must be one address. */
async function targetsOf(response: Response): Promise<{ refresh: string | null; link: string | null }> {
  const doc = new DOMParser().parseFromString(await response.text(), "text/html");
  const refresh = doc.querySelector('meta[http-equiv="refresh"]')?.getAttribute("content") ?? null;
  return {
    refresh: refresh?.startsWith("0;url=") ? refresh.slice("0;url=".length) : null,
    link: doc.querySelector("a[href]")?.getAttribute("href") ?? null,
  };
}

function expectBackToLoginPage(response: Response): void {
  expect(response.status).toBe(303);
  expect(response.headers.get("location")).toBe("/logga-in");
  expect(response.headers.get("cache-control")).toBe("no-store");
  expect(setCookie(response, "__Host-jobbliggaren_oauth")).toBeUndefined();
}

beforeEach(() => vi.unstubAllGlobals());
afterEach(() => vi.unstubAllGlobals());

describe("the external login start", () => {
  it("answers a document that sends the browser to Google, and binds it to the flow with a Lax state cookie", async () => {
    backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

    const response = await start({ body: { next: "/cv" } });

    expect(response.status).toBe(200);
    expect(response.headers.get("location")).toBeNull();
    expect(response.headers.get("content-type")).toBe("text/html; charset=utf-8");
    expect(response.headers.get("cache-control")).toBe("no-store");
    expect(await targetsOf(response)).toEqual({ refresh: AUTHORIZE, link: AUTHORIZE });
    const cookie = setCookie(response, "__Host-jobbliggaren_oauth") ?? "";
    expect(cookie.startsWith(`__Host-jobbliggaren_oauth=${STATE};`)).toBe(true);
    expect(cookie).toMatch(/Max-Age=600/);
    expect(cookie).toMatch(/Path=\//);
    expect(cookie).toMatch(/HttpOnly/);
    expect(cookie).toMatch(/Secure/);
    expect(cookie).toMatch(/SameSite=lax/i);
    expect(cookie).not.toMatch(/Domain=/i);
  });

  it("names the provider in the document, in the page's language", async () => {
    backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

    const doc = new DOMParser().parseFromString(await (await start()).text(), "text/html");

    expect(doc.documentElement.getAttribute("lang")).toBe("sv");
    expect(doc.title).toBe("Logga in med Google | Jobbliggaren");
    expect(doc.querySelector("h1")?.textContent).toBe("Logga in med Google");
    expect(doc.querySelector("a[href]")?.textContent).toBe("Fortsätt");
    expect(doc.querySelector('meta[name="referrer"]')?.getAttribute("content")).toBe("no-referrer");
  });

  it("relays the guarded path and the client's address to the api, once", async () => {
    const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

    await start({ body: { next: "/ansokningar/abc-123" } });

    expect(fetchMock).toHaveBeenCalledOnce();
    const [url, init] = fetchMock.mock.calls[0]!;
    expect(url).toBe("http://test-backend/api/v1/auth/oauth/google/start");
    expect(init?.method).toBe("POST");
    expect(JSON.parse(String(init?.body))).toEqual({ next: "/ansokningar/abc-123" });
    expect((init?.headers as Record<string, string>)["x-forwarded-for"]).toBe("203.0.113.9");
  });

  it.each([
    ["no path", {}, ""],
    ["an empty path", { next: "" }, ""],
    ["a protocol-relative path", { next: "//evil.example" }, "/oversikt"],
    ["a path with a tab", { next: "/\t/evil.example" }, "/oversikt"],
    ["a path too long for the flow cookie", { next: `/cv?q=${"a".repeat(600)}` }, ""],
  ])("never relays an unguarded path (%s)", async (_, body, relayed) => {
    const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

    await start({ body });

    expect(JSON.parse(String(fetchMock.mock.calls[0]![1]?.body))).toEqual({ next: relayed });
  });

  it("reads the path from the form, never from the address", async () => {
    const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });
    const request = new NextRequest("http://localhost/api/auth/oauth/google/start?next=%2Fcv", {
      method: "POST",
      headers: { host: "localhost", origin: "http://localhost", "content-type": FORM },
      body: "",
    });

    await POST(request, { params: Promise.resolve({ provider: "google" }) });

    expect(JSON.parse(String(fetchMock.mock.calls[0]![1]?.body))).toEqual({ next: "" });
  });

  describe("a request that is not the row's form", () => {
    it.each([
      ["no Origin", null],
      ["a null Origin, as a form on a no-referrer page sends", "null"],
      ["another site", "https://evil.example"],
      ["this host on another scheme", "https://localhost"],
      ["this host on another port", "http://localhost:3000"],
    ])("is refused without a request or a cookie (%s)", async (_, origin) => {
      const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

      const response = await start({ headers: { origin } });

      expect(response.status).toBe(403);
      expect(response.headers.get("cache-control")).toBe("no-store");
      expect(fetchMock).not.toHaveBeenCalled();
      expect(response.headers.getSetCookie()).toEqual([]);
    });

    it("is refused from another origin even for a provider it does not know", async () => {
      const response = await start({ provider: "evil", headers: { origin: "https://evil.example" } });

      expect(response.status).toBe(403);
    });

    it.each([
      ["json", "application/json", JSON.stringify({ next: "/cv" })],
      ["multipart", "multipart/form-data; boundary=x", "--x--"],
      ["plain text", "text/plain", "next=/cv"],
      ["no media type", null, new TextEncoder().encode("next=%2Fcv")],
    ])("is refused when its body is %s", async (_, contentType, body) => {
      const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

      const response = await start({ headers: { "content-type": contentType }, body });

      expect(response.status).toBe(400);
      expect(response.headers.get("cache-control")).toBe("no-store");
      expect(fetchMock).not.toHaveBeenCalled();
      expect(response.headers.getSetCookie()).toEqual([]);
    });

    it("takes the media type whatever its case and parameters", async () => {
      const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

      const response = await start({
        headers: { "content-type": "Application/X-WWW-Form-Urlencoded; charset=UTF-8" },
        body: { next: "/cv" },
      });

      expect(response.status).toBe(200);
      expect(JSON.parse(String(fetchMock.mock.calls[0]![1]?.body))).toEqual({ next: "/cv" });
    });

    it("is refused when its body is larger than the row's form can be", async () => {
      const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

      const response = await start({ body: `next=%2Fcv&pad=${"a".repeat(8 * 1024)}` });

      expect(response.status).toBe(400);
      expect(fetchMock).not.toHaveBeenCalled();
    });

    it("takes a body of exactly the cap", async () => {
      const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });
      const prefix = "next=%2Fcv&pad=";

      const response = await start({ body: prefix + "a".repeat(8 * 1024 - prefix.length) });

      expect(response.status).toBe(200);
      expect(fetchMock).toHaveBeenCalledOnce();
    });
  });

  it.each(["..", "../challenge", "google/../x", "github/../google", "GOOGLE", "GitHub", "evil", "LinkedIn", "LINKEDIN", "linkedin/../google"])(
    "sends the segment %j back to the login page without a request or a cookie",
    async (provider) => {
      const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

      const response = await start({ provider });

      expect(fetchMock).not.toHaveBeenCalled();
      expectBackToLoginPage(response);
      expect(response.headers.getSetCookie()).toEqual([]);
    }
  );

  it.each([
    ["an unregistered provider", 404, { title: "Auth.ExternalProviderUnknown" }],
    ["a refused path", 400, { title: "validation" }],
    ["the visitor's own rate limit", 429, {}],
    ["an unavailable api", 503, {}],
    ["a body that is not json", 200, "<html>"],
    ["an answer with another member", 200, { authorizeUrl: AUTHORIZE, state: STATE, verifier: "x" }],
    // Declared unreachable, the next three: the api builds the request from its one authorization endpoint
    // (GoogleIdentityProvider.AuthorizationEndpoint) and the state it minted, and it answers the spent start
    // budget with 503 alone (AuthEndpoints.ToErrorResult). Only safe degradation is asserted.
    ["the spent start budget's title on another status", 500, { title: "Auth.ExternalLoginStartsExhausted" }],
    ["an authorization request to another host", 200, { authorizeUrl: AUTHORIZE.replace("accounts.google.com", "evil.example"), state: STATE }],
    ["an authorization request for another state", 200, { authorizeUrl: AUTHORIZE, state: `${STATE.slice(0, -1)}Y` }],
  ])("sends the browser back with a not-completed notice and no state cookie on %s", async (_, status, body) => {
    backendAnswers(status, body);

    const response = await start();

    expectBackToLoginPage(response);
    expect(noticeOf(response)).toEqual({ phase: "notice", notice: "externalNotCompleted", provider: "google" });
  });

  // `AuthEndpoints.ToErrorResult` maps `Auth.ExternalLoginStartsExhausted` to a 503 problem with that title.
  it.each(["google", "linkedin", "github"] as const)(
    "tells the visitor that %s is unavailable for now when every start of the window is spent",
    async (provider) => {
      backendAnswers(503, { title: "Auth.ExternalLoginStartsExhausted", status: 503 });

      const response = await start({ provider });

      expectBackToLoginPage(response);
      expect(noticeOf(response)).toEqual({ phase: "notice", notice: "externalUnavailable", provider });
    }
  );

  it("sends the browser to GitHub's own endpoint through GitHub's own api route, with the same state cookie", async () => {
    const fetchMock = backendAnswers(200, { authorizeUrl: GITHUB_AUTHORIZE, state: STATE });

    const response = await start({ provider: "github", body: { next: "/cv" } });

    const [url, init] = fetchMock.mock.calls[0]!;
    expect(url).toBe("http://test-backend/api/v1/auth/oauth/github/start");
    expect(JSON.parse(String(init?.body))).toEqual({ next: "/cv" });
    expect(response.status).toBe(200);
    expect(await targetsOf(response)).toEqual({ refresh: GITHUB_AUTHORIZE, link: GITHUB_AUTHORIZE });
    const cookie = setCookie(response, "__Host-jobbliggaren_oauth") ?? "";
    expect(cookie.startsWith(`__Host-jobbliggaren_oauth=${STATE};`)).toBe(true);
    expect(cookie).toMatch(/Max-Age=600/);
    expect(cookie).toMatch(/SameSite=lax/i);
  });

  it("sends the browser to LinkedIn's own endpoint through LinkedIn's own api route, with the same state cookie", async () => {
    const fetchMock = backendAnswers(200, { authorizeUrl: LINKEDIN_AUTHORIZE, state: STATE });

    const response = await start({ provider: "linkedin", body: { next: "/cv" } });

    const [url, init] = fetchMock.mock.calls[0]!;
    expect(url).toBe("http://test-backend/api/v1/auth/oauth/linkedin/start");
    expect(JSON.parse(String(init?.body))).toEqual({ next: "/cv" });
    expect(response.status).toBe(200);
    expect(await targetsOf(response)).toEqual({ refresh: LINKEDIN_AUTHORIZE, link: LINKEDIN_AUTHORIZE });
    const cookie = setCookie(response, "__Host-jobbliggaren_oauth") ?? "";
    expect(cookie.startsWith(`__Host-jobbliggaren_oauth=${STATE};`)).toBe(true);
    expect(cookie).toMatch(/Max-Age=600/);
    expect(cookie).toMatch(/SameSite=lax/i);
  });

  // Declared unreachable: the api builds each provider's authorization request from that adapter's own endpoint
  // (`GoogleIdentityProvider` / `GitHubIdentityProvider` / `LinkedInIdentityProvider`). Only safe degradation is
  // asserted: a start answers only its own provider's endpoint, never any known one.
  it.each([
    ["a GitHub start answered with Google's endpoint", "github", AUTHORIZE],
    ["a Google start answered with GitHub's endpoint", "google", GITHUB_AUTHORIZE],
    ["a LinkedIn start answered with Google's endpoint", "linkedin", AUTHORIZE],
    ["a GitHub start answered with LinkedIn's endpoint", "github", LINKEDIN_AUTHORIZE],
  ] as const)("sends the browser back with its own provider's notice and no state cookie on %s", async (_, provider, authorizeUrl) => {
    backendAnswers(200, { authorizeUrl, state: STATE });

    const response = await start({ provider });

    expectBackToLoginPage(response);
    expect(noticeOf(response)).toEqual({ phase: "notice", notice: "externalNotCompleted", provider });
  });

  // Reachable while the api and web images name different hosts: an api image from before #2229 answers a LinkedIn
  // start with the api host while this web names the www host. The start then fails closed with LinkedIn's own
  // notice and no state cookie (ADR 0142 Amendment (24)).
  it("sends the browser back with LinkedIn's notice and no state cookie on a LinkedIn start answered with the api host", async () => {
    backendAnswers(200, { authorizeUrl: LINKEDIN_AUTHORIZE.replace("www.linkedin.com", "api.linkedin.com"), state: STATE });

    const response = await start({ provider: "linkedin" });

    expectBackToLoginPage(response);
    expect(noticeOf(response)).toEqual({ phase: "notice", notice: "externalNotCompleted", provider: "linkedin" });
  });

  it("sends the browser back with a notice when the api cannot be reached", async () => {
    vi.stubGlobal("fetch", vi.fn(async () => Promise.reject(new TypeError("fetch failed"))));

    const response = await start();

    expectBackToLoginPage(response);
    expect(noticeOf(response)).toEqual({ phase: "notice", notice: "externalNotCompleted", provider: "google" });
  });
});

// #2397: whatever reads the login page follows its links, and a followed link must start nothing.
describe("a GET of the external login start", () => {
  it.each([
    ["a client that sends no Fetch Metadata", {}],
    ["a browser's own top-level navigation", { "sec-fetch-site": "none", "sec-fetch-mode": "navigate", "sec-fetch-dest": "document" }],
    ["a link on this site", { "sec-fetch-site": "same-origin", "sec-fetch-mode": "navigate", "sec-fetch-dest": "document" }],
    ["a link on another site", { "sec-fetch-site": "cross-site", "sec-fetch-mode": "navigate", "sec-fetch-dest": "document" }],
    ["a request that names this site as its origin", { host: "localhost", origin: "http://localhost" }],
  ])("mints nothing and sends the browser to the login page (%s)", (_, headers) => {
    const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

    const response = get(headers, "?next=%2Fcv");

    expect(fetchMock).not.toHaveBeenCalled();
    expect(response.status).toBe(303);
    expect(response.headers.get("location")).toBe("/logga-in");
    expect(response.headers.get("cache-control")).toBe("no-store");
    expect(response.headers.getSetCookie()).toEqual([]);
  });

  it.each([
    ["Next-Router-Prefetch", { "next-router-prefetch": "1" }],
    ["Sec-Purpose", { "sec-purpose": "prefetch;prerender" }],
    ["Purpose", { purpose: "prefetch" }],
    ["an image on another page", { "sec-fetch-mode": "no-cors", "sec-fetch-dest": "image" }],
    ["a frame", { "sec-fetch-mode": "navigate", "sec-fetch-dest": "iframe" }],
    ["a fetch", { "sec-fetch-mode": "cors", "sec-fetch-dest": "empty" }],
  ])("mints nothing and answers no page to a request that is not a navigation (%s)", (_, headers) => {
    const fetchMock = backendAnswers(200, { authorizeUrl: AUTHORIZE, state: STATE });

    const response = get(headers);

    expect(fetchMock).not.toHaveBeenCalled();
    expect(response.status).toBe(204);
    expect(response.headers.get("cache-control")).toBe("no-store");
    expect(response.headers.getSetCookie()).toEqual([]);
  });
});
