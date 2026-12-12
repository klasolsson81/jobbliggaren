import { NextResponse, type NextRequest } from "next/server";
import { getLocale, getTranslations } from "next-intl/server";
import { z } from "zod";
import { AUTH_ERROR_CODES } from "@/lib/auth/auth-error-codes";
import { buildContinuationDocument } from "@/lib/auth/continuation-document";
import {
  AUTHORIZATION_ENDPOINTS,
  toExternalProviderKey,
  type ExternalProviderKey,
} from "@/lib/auth/external-login";
import { setLoginFlow, setOAuthState } from "@/lib/auth/external-login-responses";
import { cookieSafeNext, type LoginFlowNotice } from "@/lib/auth/login-flow";
import { LOGIN_ENTRY_PATH } from "@/lib/auth/login-paths";
import { safeRedirectPath } from "@/lib/auth/safe-redirect";
import { env } from "@/lib/env";
import { isEmbedded, isPrefetch } from "@/lib/http/fetch-metadata";
import { pickForwardedHeaders } from "@/lib/http/forwarded-headers";
import { readProblemTitle } from "@/lib/http/problem";
import { isSameOriginRequest } from "@/lib/security/same-origin";

const ENTRY = LOGIN_ENTRY_PATH;

/** The row's form carries one field, a path of at most 512 characters, percent-encoded. */
const MAX_BODY_BYTES = 8 * 1024;

const startResponseSchema = z.strictObject({
  authorizeUrl: z.string(),
  state: z.string().regex(/^[A-Za-z0-9_-]{43}$/),
});

function refused(status: 400 | 403): NextResponse {
  return new NextResponse(null, { status, headers: { "Cache-Control": "no-store" } });
}

/** 303, so the browser fetches the login page with a GET. Relative, so it resolves against the origin it is on. */
function toLoginPage(): NextResponse {
  return new NextResponse(null, { status: 303, headers: { Location: ENTRY, "Cache-Control": "no-store" } });
}

function withNotice(notice: Extract<LoginFlowNotice, `external${string}`>, provider: ExternalProviderKey): NextResponse {
  const response = toLoginPage();
  setLoginFlow(response, { phase: "notice", notice, provider });
  return response;
}

/** The authorization request goes to the provider's one endpoint, and carries the state the cookie will. */
function isAuthorizationRequestFor(provider: ExternalProviderKey, authorizeUrl: string, state: string): boolean {
  try {
    const url = new URL(authorizeUrl);
    return `${url.origin}${url.pathname}` === AUTHORIZATION_ENDPOINTS[provider] && url.searchParams.get("state") === state;
  } catch {
    return false;
  }
}

/** The form's fields, or null for a body that is not the row's: another media type, or more than the cap. */
async function readForm(request: NextRequest): Promise<URLSearchParams | null> {
  const mediaType = (request.headers.get("content-type") ?? "").split(";")[0]!.trim().toLowerCase();
  if (mediaType !== "application/x-www-form-urlencoded") return null;
  if (request.body === null) return new URLSearchParams();

  const chunks: Uint8Array[] = [];
  let size = 0;
  const reader = request.body.getReader();
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    size += value.byteLength;
    if (size > MAX_BODY_BYTES) {
      await reader.cancel();
      return null;
    }
    chunks.push(value);
  }
  return new URLSearchParams(Buffer.concat(chunks).toString("utf8"));
}

/**
 * GET /api/auth/oauth/{provider}/start starts nothing: a flow is started by the row's form, and a link, a
 * crawler or a prefetch that reaches this address is not one.
 */
export function GET(request: NextRequest): NextResponse {
  if (isPrefetch(request.headers) || isEmbedded(request.headers)) {
    return new NextResponse(null, { status: 204, headers: { "Cache-Control": "no-store" } });
  }
  return toLoginPage();
}

/**
 * POST /api/auth/oauth/{provider}/start — where the "Fortsätt med Google" row's form posts (#1744, #2397,
 * ADR 0142 D8).
 *
 * It reads no account and writes nothing durable: the api mints a ten-minute flow, and this binds the
 * browser to it with the state cookie. A route handler gets none of Server Actions' Origin check, so it
 * makes its own before reading anything.
 *
 * It answers 200 with the continuation document, never a redirect: the CSP's `form-action 'self'` is
 * asked about every hop of a form's redirect chain, and a 200 ends the chain before the provider.
 */
export async function POST(
  request: NextRequest,
  { params }: { params: Promise<{ provider: string }> }
): Promise<NextResponse> {
  if (!isSameOriginRequest(request)) return refused(403);

  const provider = toExternalProviderKey((await params).provider);
  if (provider === null) return toLoginPage();

  const form = await readForm(request);
  if (form === null) return refused(400);

  // Guarded here and again where the target is used: a form anyone can build ends in a navigation.
  const rawNext = form.get("next");
  const next = rawNext ? cookieSafeNext(safeRedirectPath(rawNext)) : "";

  let res: Response;
  try {
    res = await fetch(`${env.BACKEND_URL}/api/v1/auth/oauth/${provider}/start`, {
      method: "POST",
      headers: { ...pickForwardedHeaders(request.headers), "Content-Type": "application/json" },
      body: JSON.stringify({ next }),
      cache: "no-store",
    });
  } catch {
    return withNotice("externalNotCompleted", provider);
  }
  // Only the spent start budget: a 429 is the visitor's own limit, which the code login shares.
  if (res.status === 503 && (await readProblemTitle(res)) === AUTH_ERROR_CODES.ExternalLoginStartsExhausted) {
    return withNotice("externalUnavailable", provider);
  }
  if (!res.ok) return withNotice("externalNotCompleted", provider);

  const parsed = startResponseSchema.safeParse(await res.json().catch(() => null));
  if (!parsed.success || !isAuthorizationRequestFor(provider, parsed.data.authorizeUrl, parsed.data.state)) {
    return withNotice("externalNotCompleted", provider);
  }

  const locale = await getLocale();
  const t = await getTranslations({ locale, namespace: "pages" });
  const titleTemplate = (await getTranslations({ locale, namespace: "metadata" }))("titleTemplate");
  const heading = t("auth.passwordless.external.title", {
    provider: t(`auth.passwordless.external.providerNames.${provider}`),
  });

  const response = new NextResponse(
    buildContinuationDocument({
      lang: locale,
      title: titleTemplate.replace("%s", heading),
      heading,
      continueLabel: t("auth.passwordless.external.continue"),
      target: parsed.data.authorizeUrl,
    }),
    { status: 200, headers: { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-store" } }
  );
  setOAuthState(response, parsed.data.state);
  return response;
}
