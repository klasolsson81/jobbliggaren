"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import { getTranslations } from "next-intl/server";
import {
  deleteSessionCookie,
  getServerSession,
  getSessionId,
  setSessionCookie,
} from "@/lib/auth/session";
import { authedFetch } from "@/lib/http/authed-fetch";
import { readProblemTitle } from "@/lib/http/problem";
import { AUTH_ERROR_CODES } from "@/lib/auth/auth-error-codes";
import { emailInputSchema } from "@/lib/auth/challenge-schemas";
import { comparableAddress } from "@/lib/auth/comparable-address";
import { writeLoginFlow } from "@/lib/auth/login-flow-cookie";
import { checkNewAddress, NEW_ADDRESS_REFUSAL_COPY } from "@/lib/auth/new-address";
import type { CodeProof, ReauthOutcome } from "@/lib/auth/reauth-action-state";
import { codeRefusalOutcome, verifyBoundCode } from "@/lib/auth/reauth-code";
import { MINA_SIDOR_HREF } from "@/lib/nav/mina-sidor-hrefs";
import { parseResponse, type ApiResult } from "@/lib/dto/_helpers";
import { boundChallengeSchema, reissuedSessionSchema } from "@/lib/dto/reauth";
import {
  type NotificationSettingResult,
  updateCriterionAdMailConsent,
  updateDigestCadence,
  updateFollowedCompanyNotificationConsent,
  updateGoodMatchReportMail,
  updateTopMatchReportMail,
  updateMatchSummaryMail,
  updatePeriodicReportMail,
  updateNotificationConsent,
  updateNotificationFeedCriterionAds,
  updateNotificationFeedFollowedAds,
  updateNotificationFeedMatches,
  updateNotificationMailConsent,
  updateTopMatchMail,
} from "@/lib/api/me";
import {
  codeProofSchema,
  deleteConfirmationSchema,
  makeUpdateMyProfileSchema,
  type UpdateMyProfileInput,
  makeUpdateNotificationConsentSchema,
  type UpdateNotificationConsentInput,
  makeUpdateFollowedCompanyNotificationConsentSchema,
  type UpdateFollowedCompanyNotificationConsentInput,
  makeUpdateDigestCadenceSchema,
  type UpdateDigestCadenceInput,
  makeUpdateNotificationMailConsentSchema,
  type UpdateNotificationMailConsentInput,
  makeUpdateCriterionAdMailConsentSchema,
  type UpdateCriterionAdMailConsentInput,
  makeUpdateGoodMatchReportMailSchema,
  type UpdateGoodMatchReportMailInput,
  makeUpdateTopMatchReportMailSchema,
  type UpdateTopMatchReportMailInput,
  makeUpdateTopMatchMailSchema,
  type UpdateTopMatchMailInput,
  makeUpdateMatchSummaryMailSchema,
  makeUpdatePeriodicReportMailSchema,
  type UpdateMatchSummaryMailInput,
  type UpdatePeriodicReportMailInput,
  makeUpdateNotificationFeedMatchesSchema,
  type UpdateNotificationFeedMatchesInput,
  makeUpdateNotificationFeedFollowedAdsSchema,
  type UpdateNotificationFeedFollowedAdsInput,
  makeUpdateNotificationFeedCriterionAdsSchema,
  type UpdateNotificationFeedCriterionAdsInput,
} from "./me-schemas";
import { mapActionError } from "./_action-error";
import type { ActionResult } from "./_action-result";

export async function updateMyProfileAction(
  input: UpdateMyProfileInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const te = await getTranslations("errors");
  const sessionId = await getSessionId();
  if (!sessionId)
    return { success: false, error: ts("account.errors.notLoggedIn") };

  const t = await getTranslations("validation");
  const parsed = makeUpdateMyProfileSchema(t).safeParse(input);
  if (!parsed.success) {
    return {
      success: false,
      error: parsed.error.issues[0]?.message ?? ts("account.errors.invalidInput"),
    };
  }

  try {
    const res = await authedFetch(sessionId, `/api/v1/me/profile`, {
      method: "PATCH",
      body: JSON.stringify(parsed.data),
    });

    if (!res.ok) {
      return {
        success: false,
        error: mapActionError(res, ts("account.errors.updateFailed"), te),
      };
    }
  } catch {
    return {
      success: false,
      error: ts("account.errors.network"),
    };
  }

  revalidatePath(MINA_SIDOR_HREF.konto);
  return { success: true };
}

/**
 * ADR 0080 Vag 4 PR-6 — saves the background-match notification consent. Thin
 * transport around the `updateNotificationConsent` BFF so the client island never
 * reaches the backend (the Bearer session stays server-side), the
 * `match-preferences` actions' shape: safeParse → BFF call → `ApiResult` →
 * `ActionResult` → `revalidatePath`.
 *
 * GDPR: switching it on is consent (Art. 6(1)(a)/7), switching it off withdraws it
 * (Art. 7(3)); the Domain owns the consent stamping. Carries only `{ enabled }` —
 * the digest cadence is `updateDigestCadenceAction`'s.
 */
export async function updateNotificationConsentAction(
  input: UpdateNotificationConsentInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateNotificationConsentSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updateNotificationConsent({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "backgroundMatch", [
    MINA_SIDOR_HREF.matchning,
    MINA_SIDOR_HREF.notiser,
  ]);
}

/**
 * Bevakning F4 (#803, CTO RF-12=12C) — sets consent for the followed-company
 * email digest. The canonical GDPR Art. 7(3) withdrawal surface for that
 * channel: opting in is consent (Art. 6(1)(a)/7), switching it off withdraws it.
 * The Domain owns the consent stamping; this action is pure transport.
 *
 * Carries only `{ enabled }` — the digest cadence is `updateDigestCadenceAction`'s.
 * After 7C the in-app follow-rail is unaffected by this flag (Art. 6(1)(b)
 * service); this gates the EMAIL channel only.
 */
export async function updateFollowedCompanyNotificationConsentAction(
  input: UpdateFollowedCompanyNotificationConsentInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed =
    makeUpdateFollowedCompanyNotificationConsentSchema(t).safeParse(input);
  if (!parsed.success) {
    return {
      success: false,
      error: ts("followedCompanyNotifications.errors.invalidInput"),
    };
  }

  const result = await updateFollowedCompanyNotificationConsent({
    enabled: parsed.data.enabled,
  });
  return notificationSettingOutcome(
    result, ts, "followedCompanyNotifications", [MINA_SIDOR_HREF.notiser], parsed.data.enabled,
  );
}

/**
 * ADR 0087 D2 — saves the digest cadence the two consents share and neither owns.
 * Carries only `{ cadence }`, never a consent value. Its failures read as the
 * background-match settings' copy, which names no purpose.
 */
export async function updateDigestCadenceAction(
  input: UpdateDigestCadenceInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateDigestCadenceSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updateDigestCadence({ cadence: parsed.data.cadence });
  return notificationSettingOutcome(result, ts, "backgroundMatch", [MINA_SIDOR_HREF.notiser]);
}

/**
 * #2413 — saves the e-mail consent, the channel every notification mail passes through. Switching it
 * on is consent (Art. 6(1)(a)/7), switching it off withdraws it (Art. 7(3)); the Domain owns the
 * consent stamping. Switching it off also withdraws the consents of rows 8 and 22 (ADR 0164); neither
 * direction writes row 7, the mail types or the cadence. Carries
 * `{ enabled }` and the version of the text the caller showed, never one filled in here: a yes under the
 * version the backend knows also turns the good matches on (#1665, ADR 0203).
 */
export async function updateNotificationMailConsentAction(
  input: UpdateNotificationMailConsentInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateNotificationMailConsentSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("notificationMailConsent.errors.invalidInput") };
  }

  const result = await updateNotificationMailConsent(parsed.data);
  return notificationSettingOutcome(result, ts, "notificationMailConsent", [MINA_SIDOR_HREF.notiser]);
}

/**
 * #1665 — saves the consent to new ads from the user's Branschbevakningar in the report. Switching it on is consent
 * (Art. 6(1)(a)/7), switching it off withdraws it (Art. 7(3)); the Domain owns the consent stamping. Carries only
 * `{ enabled }`.
 */
export async function updateCriterionAdMailConsentAction(
  input: UpdateCriterionAdMailConsentInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateCriterionAdMailConsentSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("criterionAdMailConsent.errors.invalidInput") };
  }

  const result = await updateCriterionAdMailConsent({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(
    result, ts, "criterionAdMailConsent", [MINA_SIDOR_HREF.notiser], parsed.data.enabled,
  );
}

/**
 * #1665 — whether the report lists the good matches, with title and employer. Switching it on is consent, switching it
 * off withdraws it; the Domain stamps both. Its failures read as the background-match copy, which names no purpose.
 */
export async function updateGoodMatchReportMailAction(
  input: UpdateGoodMatchReportMailInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateGoodMatchReportMailSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updateGoodMatchReportMail({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "backgroundMatch", [MINA_SIDOR_HREF.notiser]);
}

/**
 * #1665 — whether the report lists the top matches, with title and employer. Switching it on is consent, switching it
 * off withdraws it; the Domain stamps both. Its failures read as the background-match copy, which names no purpose.
 */
export async function updateTopMatchReportMailAction(
  input: UpdateTopMatchReportMailInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateTopMatchReportMailSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updateTopMatchReportMail({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "backgroundMatch", [MINA_SIDOR_HREF.notiser]);
}

/** ADR 0164 (#2107) — the Toppmatch mail on or off. Carries only `{ enabled }`. */
export async function updateTopMatchMailAction(
  input: UpdateTopMatchMailInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateTopMatchMailSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updateTopMatchMail({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "backgroundMatch", [MINA_SIDOR_HREF.notiser]);
}

/** ADR 0164 (#2107) — the summary mail on or off. Carries only `{ enabled }`. */
export async function updateMatchSummaryMailAction(
  input: UpdateMatchSummaryMailInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateMatchSummaryMailSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updateMatchSummaryMail({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "backgroundMatch", [MINA_SIDOR_HREF.notiser]);
}

/** #1665 — the periodic report on or off. Off also withdraws the consents of rows 8 and 22. Carries only `{ enabled }`. */
export async function updatePeriodicReportMailAction(
  input: UpdatePeriodicReportMailInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdatePeriodicReportMailSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updatePeriodicReportMail({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "backgroundMatch", [MINA_SIDOR_HREF.notiser]);
}

/**
 * ADR 0168 (#2130) — whether new matches reach the bell. A delivery choice, never a consent: neither
 * direction writes or withdraws one (security V3), and the field is the only one it carries. Its failures read
 * as the background-match copy, which names no purpose.
 */
export async function updateNotificationFeedMatchesAction(
  input: UpdateNotificationFeedMatchesInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateNotificationFeedMatchesSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updateNotificationFeedMatches({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "backgroundMatch", []);
}

/** ADR 0168 (#2130) — whether new ads from followed companies reach the bell. Same rule; the follow mail's consent is untouched. */
export async function updateNotificationFeedFollowedAdsAction(
  input: UpdateNotificationFeedFollowedAdsInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateNotificationFeedFollowedAdsSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("followedCompanyNotifications.errors.invalidInput") };
  }

  const result = await updateNotificationFeedFollowedAds({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "followedCompanyNotifications", []);
}

/**
 * ADR 0175 D8 (#1663) — whether new ads from Branschbevakningar reach the bell. Same rule; its failures read as the
 * background-match copy, which names no purpose.
 */
export async function updateNotificationFeedCriterionAdsAction(
  input: UpdateNotificationFeedCriterionAdsInput
): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const t = await getTranslations("validation");
  const parsed = makeUpdateNotificationFeedCriterionAdsSchema(t).safeParse(input);
  if (!parsed.success) {
    return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  }

  const result = await updateNotificationFeedCriterionAds({ enabled: parsed.data.enabled });
  return notificationSettingOutcome(result, ts, "backgroundMatch", []);
}

/**
 * `revalidate`: the pages that render the saved value. Row 7 renders on Matchning and decides what the e-mail page
 * shows; the bell's three switches render in the shell's bell, which reads the feed again itself, so they name none.
 * `watchConsentYes`: a yes to row 8 or 22, the one write that is refused because of another switch.
 */
function notificationSettingOutcome(
  result: NotificationSettingResult,
  ts: Awaited<ReturnType<typeof getTranslations<"settings">>>,
  copy: "backgroundMatch" | "followedCompanyNotifications" | "criterionAdMailConsent" | "notificationMailConsent",
  revalidate: ReadonlyArray<string>,
  watchConsentYes = false
): ActionResult {
  switch (result.kind) {
    case "ok":
      for (const path of revalidate) revalidatePath(path);
      return { success: true };
    case "unauthorized":
      return { success: false, error: ts(`${copy}.errors.notLoggedIn`) };
    case "rateLimited":
      return { success: false, error: ts(`${copy}.errors.tooManyAttempts`) };
    case "conflict":
      // The page is out of date: read again, it shows the switch that is off, which "try again" alone never would.
      for (const path of revalidate) revalidatePath(path);
      // The answer does not say which switch, and the one it was about may be on again: the card names what the page
      // read again shows.
      return watchConsentYes
        ? { success: false, error: ts("notices.notSaved"), conflict: true }
        : { success: false, error: ts(`${copy}.errors.saveFailed`) };
    default:
      return { success: false, error: ts(`${copy}.errors.saveFailed`) };
  }
}

/**
 * #1740 — deletes the account on a re-authentication code (ADR 0142 D5). The code is verified and the
 * account deleted in this one action, so the grant between them never leaves the server.
 *
 * The typed address is compared with the SESSION's address before anything is spent (#822: an address
 * the caller hands in is friction it can hand itself), in the one comparison form this side of the wire
 * uses (`comparableAddress`). Once the code is accepted it is spent, and the backend's answer falls in
 * one of three classes (security-auditor, #1740 Minor 3): a documented refusal says the account was not
 * deleted; a 5xx, a transport failure or any other 2xx may sit over a committed deletion and claims
 * nothing; a 204 is done.
 *
 * On 204 the login page's notice and the session's end travel in this one response, before the
 * redirect. The notice carries nothing but its name: the cookie outlives the account for up to two
 * minutes on a device that may be shared. `redirect` throws, so it stays outside every try.
 */
export async function deleteAccountAction(
  confirmEmail: string,
  proof: CodeProof
): Promise<Exclude<ReauthOutcome<never>, { kind: "refused" }>> {
  const ts = await getTranslations("settings");
  const tp = await getTranslations("pages");

  const code = codeProofSchema.safeParse(proof);
  if (!code.success) {
    return { ok: false, kind: "wrongCode", error: tp("auth.passwordless.code.malformedCode") };
  }
  const confirmation = deleteConfirmationSchema.safeParse(confirmEmail);
  const session = await getServerSession();
  if (!session) return { ok: false, kind: "notLoggedIn" };
  const expected = comparableAddress(session.email);
  // Fail closed: an absent expected address must never let "" === "" arm an irreversible action.
  if (
    !confirmation.success ||
    expected.length === 0 ||
    comparableAddress(confirmation.data) !== expected
  ) {
    return { ok: false, kind: "inputRefused", error: ts("account.delete.confirmMismatch") };
  }

  const sessionId = await getSessionId();
  if (!sessionId) return { ok: false, kind: "notLoggedIn" };

  const verified = await verifyBoundCode("reauth", sessionId, code.data);
  if (!verified.ok) {
    return codeRefusalOutcome(verified, {
      wrongCode: tp("auth.passwordless.code.wrongCode"),
      lastAttempt: tp("auth.passwordless.code.lastAttempt"),
      tooManyAttempts: tp("auth.passwordless.errors.tooManyAttempts"),
      unavailable: ts("account.reauth.verifyUnavailable"),
    });
  }

  let res: Response;
  try {
    res = await authedFetch(sessionId, "/api/v1/me/delete", {
      method: "POST",
      body: JSON.stringify({ reauthGrant: verified.grant }),
    });
  } catch {
    return { ok: false, kind: "outcomeUnknown", error: ts("account.delete.outcomeUnknown") };
  }
  if (res.status !== 204) {
    return res.status >= 400 && res.status < 500
      ? {
          ok: false,
          kind: "operationRefused",
          error: `${ts("account.delete.failed")} ${ts("account.reauth.codeSpent")}`,
          channel: "status",
        }
      : { ok: false, kind: "outcomeUnknown", error: ts("account.delete.outcomeUnknown") };
  }

  await writeLoginFlow({ phase: "notice", notice: "accountDeleted" });
  await deleteSessionCookie();
  redirect("/logga-in");
}

/**
 * #1740 — the REQUEST step of change-email by two codes (ADR 0142 D5). The re-authentication code is
 * verified and the change requested in this one action, so the grant between them never leaves the
 * server. The new address is checked the way the card checks it before anything is spent; what an
 * address is stays the backend's to say.
 *
 * Once the code is accepted it is spent, and every refusal after it says so. The address cannot change
 * at this step, so no answer here is an unknown outcome (design-reviewer, #1740): a 202 without a
 * readable id, a 5xx or a lost response all leave the address as it was. Among the 409s only the two
 * with copy of their own are compared; every other one, the shared cooldown among them, takes the
 * neutral copy, so no producer of a 409 can be told apart (security-auditor, #1740 S3).
 */
export async function requestEmailChangeAction(
  newEmail: string,
  proof: CodeProof
): Promise<ReauthOutcome<{ challengeId: string }>> {
  const ts = await getTranslations("settings");
  const tp = await getTranslations("pages");

  const code = codeProofSchema.safeParse(proof);
  if (!code.success) {
    return { ok: false, kind: "wrongCode", error: tp("auth.passwordless.code.malformedCode") };
  }
  const session = await getServerSession();
  if (!session) return { ok: false, kind: "notLoggedIn" };
  const address = checkNewAddress(typeof newEmail === "string" ? newEmail : "", session.email);
  if (!address.ok) {
    return { ok: false, kind: "inputRefused", error: ts(NEW_ADDRESS_REFUSAL_COPY[address.reason]) };
  }

  const sessionId = await getSessionId();
  if (!sessionId) return { ok: false, kind: "notLoggedIn" };

  const verified = await verifyBoundCode("reauth", sessionId, code.data);
  if (!verified.ok) {
    return codeRefusalOutcome(verified, {
      wrongCode: tp("auth.passwordless.code.wrongCode"),
      lastAttempt: tp("auth.passwordless.code.lastAttempt"),
      tooManyAttempts: tp("auth.passwordless.errors.tooManyAttempts"),
      unavailable: ts("account.reauth.verifyUnavailable"),
    });
  }

  const spent = (message: string) => `${message} ${ts("account.reauth.codeSpent")}`;
  const notDone = {
    ok: false,
    kind: "operationRefused",
    error: spent(ts("account.changeEmail.notDone")),
    channel: "status",
  } as const;

  let res: Response;
  try {
    res = await authedFetch(sessionId, "/api/v1/auth/change-email", {
      method: "POST",
      body: JSON.stringify({ reauthGrant: verified.grant, newEmail: address.address }),
    });
  } catch {
    return notDone;
  }

  if (res.status === 202) {
    try {
      const { challengeId } = await parseResponse(
        res,
        boundChallengeSchema,
        "POST /api/v1/auth/change-email"
      );
      return { ok: true, value: { challengeId } };
    } catch {
      return notDone;
    }
  }
  if (res.status === 409) {
    const title = await readProblemTitle(res);
    if (title === AUTH_ERROR_CODES.EmailTaken) {
      return {
        ok: false,
        kind: "operationRefused",
        error: spent(ts("account.errors.emailTaken")),
        channel: "field",
      };
    }
    if (title === AUTH_ERROR_CODES.ChangeEmailTargetBudgetExhausted) {
      return {
        ok: false,
        kind: "operationRefused",
        error: spent(ts("account.errors.changeEmailTargetBudget")),
        channel: "status",
        terminal: true,
      };
    }
    return {
      ok: false,
      kind: "operationRefused",
      error: spent(ts("account.errors.changeEmailCooldown")),
      channel: "status",
    };
  }
  if (res.status === 400) {
    return {
      ok: false,
      kind: "operationRefused",
      error: spent(ts("account.changeEmail.unusable")),
      channel: "field",
    };
  }
  if (res.status === 503 && (await readProblemTitle(res)) === AUTH_ERROR_CODES.EmailDeliveryUnavailable) {
    return { ok: false, kind: "refused", error: spent(ts("account.errors.emailDeliveryUnavailable")) };
  }
  return notDone;
}

/**
 * #1740 — the CONFIRM step of change-email: the code mailed to the NEW address is verified and the
 * change confirmed in this one action, so neither grant leaves the server. The address is the one the
 * request sent, verbatim: the grant binds it as spelled.
 *
 * Once the code is accepted it is spent, and the answer falls in one of four classes
 * (security-auditor, #1740 Minor 3): a documented refusal leaves the address unchanged; a 5xx, a
 * transport failure or a 200 that does not parse may sit over a committed change and claims nothing;
 * a parsed 200 is done and re-issues the device's session; 401 Auth.SessionUnavailable confirms the
 * committed change but requires a fresh login. The backend sets no cookie (ADR 0018).
 */
export async function confirmEmailChangeAction(
  newEmail: string,
  proof: CodeProof
): Promise<Exclude<ReauthOutcome<null | { requiresLogin: true }>, { kind: "refused" }>> {
  const ts = await getTranslations("settings");
  const tp = await getTranslations("pages");

  const code = codeProofSchema.safeParse(proof);
  if (!code.success) {
    return { ok: false, kind: "wrongCode", error: tp("auth.passwordless.code.malformedCode") };
  }
  const address = emailInputSchema.safeParse(newEmail);
  if (!address.success) {
    return { ok: false, kind: "inputRefused", error: ts("account.changeEmail.invalidEmail") };
  }

  const sessionId = await getSessionId();
  if (!sessionId) return { ok: false, kind: "notLoggedIn" };

  const verified = await verifyBoundCode("changeEmail", sessionId, code.data);
  if (!verified.ok) {
    return codeRefusalOutcome(verified, {
      wrongCode: ts("account.changeEmail.wrongCode"),
      lastAttempt: ts("account.changeEmail.lastAttempt"),
      tooManyAttempts: tp("auth.passwordless.errors.tooManyAttempts"),
      unavailable: ts("account.reauth.verifyUnavailable"),
    });
  }

  const spent = (message: string) => `${message} ${ts("account.reauth.codeSpent")}`;
  const unknown = {
    ok: false,
    kind: "outcomeUnknown",
    error: ts("account.changeEmail.outcomeUnknown"),
  } as const;

  let res: Response;
  try {
    res = await authedFetch(sessionId, "/api/v1/auth/change-email/confirm", {
      method: "POST",
      body: JSON.stringify({ changeEmailGrant: verified.grant, newEmail: address.data }),
    });
  } catch {
    return unknown;
  }

  if (res.status === 200) {
    let reissued: { sessionId: string; persistent: boolean };
    try {
      reissued = await parseResponse(
        res,
        reissuedSessionSchema,
        "POST /api/v1/auth/change-email/confirm"
      );
    } catch {
      return unknown;
    }
    await setSessionCookie(reissued.sessionId, reissued.persistent);
    return { ok: true, value: null };
  }
  if (res.status >= 400 && res.status < 500) {
    const title = res.status === 401 || res.status === 409 ? await readProblemTitle(res) : null;
    if (res.status === 401 && title === AUTH_ERROR_CODES.SessionUnavailable) {
      return { ok: true, value: { requiresLogin: true } };
    }
    if (title === AUTH_ERROR_CODES.EmailTaken) {
      return {
        ok: false,
        kind: "operationRefused",
        error: spent(ts("account.errors.emailTaken")),
        channel: "field",
      };
    }
    return {
      ok: false,
      kind: "operationRefused",
      error: spent(
        ts(
          title === AUTH_ERROR_CODES.EmailChangeIncomplete
            ? "account.changeEmail.incomplete"
            : "account.changeEmail.notDone"
        )
      ),
      channel: "status",
      terminal: true,
    };
  }
  return unknown;
}
