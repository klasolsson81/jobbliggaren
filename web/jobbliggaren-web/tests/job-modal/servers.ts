import { execFileSync } from "node:child_process";
import { randomUUID } from "node:crypto";
import { mkdtempSync, readFileSync } from "node:fs";
import { createServer, request as forward, type IncomingMessage, type Server } from "node:http";
import { createServer as createTlsServer, type Server as TlsServer } from "node:https";
import { tmpdir } from "node:os";
import { join } from "node:path";
import {
  ALL_ADS,
  CRITERION_REFERENCE,
  DESCRIPTION,
  EXPIRES_AT,
  JUNIOR_IT_PAGE,
  MATCHES,
  PUBLISHED_AT,
  TAXONOMY,
  USER,
  criterionSiblingAnswers,
  matchDetail,
  newCriterionAdsAnswers,
  profile,
  type FixtureAnswer,
  type HarnessAd,
  type RecentSearchFixture,
} from "./fixtures";
import { hasQuickLinkRoom } from "../../src/lib/job-ads/quick-links";

/**
 * The servers around the app for the job modal's navigation harness (#1963): a fixture backend the
 * app's server components read, and a front proxy that serves the app over https, because the session
 * cookie is `__Host-` and the security headers ask for https. The browser only ever talks to the proxy.
 *
 * The backend answers what the flows' pages read, with state: marking an ad applied creates an
 * application, and what the user has stated decides the profile and every match detail together.
 * Anything else answers 404 and is recorded in `misses`, so a page that starts reading something new
 * shows up there rather than as a silent fallback.
 */
export const HARNESS_PORTS = { proxy: 3110, next: 3111, backend: 3112 } as const;

export const APP_ORIGIN = `https://localhost:${HARNESS_PORTS.proxy}`;
export const SESSION_COOKIE = "__Host-jobbliggaren_session";
export const SESSION_ID = "job-modal-harness-session";
export const SYNTHETIC_CV = "%PDF-1.4 synthetic navigation fixture";

/** The code that draws each answer of /adressbyte's completion (#1975); any other code is the one refusal. */
export const ADDRESS_CHANGE_CODES = {
  done: "111111",
  notYet: "222222",
  tooManyAttempts: "333333",
  unavailable: "444444",
  unknown: "555555",
} as const;

/** How the fixture backend answers the next feedback submission (#1979), one per answer the BFF maps. */
export type FeedbackAnswer =
  | "saved"
  | "empty"
  | "screenshot"
  | "closed"
  | "busy"
  | "tooLarge"
  | "rateLimited"
  | "unknown";

/** What a feedback submission carried to the backend: the payload as sent, and the image's shape. */
export type FeedbackReceipt = {
  readonly payload: Record<string, unknown>;
  readonly screenshot: { readonly bytes: number; readonly png: boolean; readonly width: number; readonly height: number } | null;
};

export type Navigation = {
  readonly path: string;
  readonly status: number;
  readonly site: string | null;
  readonly session: boolean;
};

export type Harness = {
  /** Whether the user has stated an occupation; decides the profile and every match detail. */
  occupationStated: boolean;
  jobAdReadGate: Promise<void> | null;
  /** Listed ads erased under Art. 17 after the list rendered: their detail answers 410. */
  readonly erasedAds: Set<string>;
  /** #2191 — the employer's application page per ad, served on the detail route only; none by default. */
  readonly applicationPages: Map<string, string>;
  /** Ads whose listed application answers 404 when it is read. */
  readonly unavailableApplications: Set<string>;
  /** Every backend path the app asked for that the fixtures do not answer. */
  readonly misses: string[];
  readonly requests: string[];
  /**
   * #2284 — every top-level document request the browser sent to the app, in order: the path, the answer's status, its
   * `Sec-Fetch-Site`, and whether it carried the session cookie, which is what a Strict-cookie hop measures.
   */
  readonly navigations: Navigation[];
  readonly syntheticUploadReceipts: readonly boolean[];
  rejectNextImport: boolean;
  /** #1979 — closed by default, so every other spec renders its pages without the feedback row. */
  readonly feedback: { open: boolean; answeredPages: string[]; answer: FeedbackAnswer };
  readonly feedbackReceipts: FeedbackReceipt[];
  /** #1666 — what the bell's feed answers; quiet by default, so every other spec renders a bell with no badge. */
  notificationFeed: unknown;
  /** #1666 — the bodies the /seen endpoints received, in order: matches, followed-company ads, and (#1663 PR 2) a criterion's new ads. */
  readonly seenReceipts: { route: string; body: Record<string, unknown> }[];
  /** #2107 — the notification settings the profile reports; each settings PUT writes its own value. */
  notificationSettings: NotificationSettings;
  /** #1665 — whether the user has turned the good or the top matches in the report off themself. */
  goodMatchesTurnedOff: boolean;
  topMatchesTurnedOff: boolean;
  /** #2402 — what reaches the bell; the feed answers it as `settings`, and each of the bell's PUTs writes its own value. */
  bellSettings: BellSettings;
  /** #2402 — the bodies "Rensa alla" sent, one per source, in order. */
  readonly clearReceipts: { route: string; body: Record<string, unknown> }[];
  /** #2402 — the next clear answers this status and clears nothing. */
  refuseNextClear: 429 | 500 | null;
  /** #2402 — how long a clear waits before it answers, so a test can act while it is pending. */
  clearDelayMs: number;
  /** #2402 — the feed read answers 500 while this is set, so the bell's error and stale states can be rendered. */
  refuseFeed: boolean;
  /** #2402 — how long the feed read waits before it answers, so the bell's loading state can be rendered. */
  feedDelayMs: number;
  /** #2107 — the next settings PUT answers 500 (#2402: or 429; #1665: or 409) and changes nothing. */
  refuseNextSettingsWrite: boolean | 409 | 429;
  /** #2107 — how long a settings PUT waits before it answers, so a test can act while it is pending. */
  settingsWriteDelayMs: number;
  /** #2107 — the settings PUTs received, in order. */
  readonly settingsWrites: { route: string; body: Record<string, unknown> }[];
  /** #2130 — the bell's read marks the backend received, in order: one row, or everything through a token. */
  readonly readReceipts: { route: string; body: Record<string, unknown> }[];
  /** #2130 — how long a read mark waits before it answers, so a test can act while it is pending. */
  readMarkDelayMs: number;
  /** #2130 — the next read mark answers 500 and marks nothing. */
  refuseNextReadMark: boolean;
  /** #1663 PR 2 — `GET /api/v1/me/company-watch-criteria`: none by default, so every other page renders without them. */
  criteria: unknown[];
  /** #1663 PR 2 — `GET /api/v1/me/company-watch-criteria/new-ad-counts`; an empty list by default. */
  criterionNewAdCounts: FixtureAnswer;
  /** #1663 PR 2 — `GET /api/v1/me/company-watch-criteria/{id}/new-ads`, per id; an id it lacks is a miss. */
  readonly criterionNewAds: Map<string, FixtureAnswer>;
  /** #1663 PR 2 — Översikt's Bevakade företag: the followed companies, and the new-ad count its follow pill shows. */
  companyWatches: unknown[];
  followedCompanyAdNewCount: number;
  /** ADR 0188 (#2265) — the recent searches; none by default, so every other page renders without them. */
  recentSearches: RecentSearchFixture[];
  /** ADR 0188 (#2265) — whether the junior quick link is on; the profile reports it and its PUT writes it. */
  juniorQuickLinkEnabled: boolean;
  /** ADR 0188 (#2265) — what the junior count answers; 0 by default, which keeps the junior link hidden. */
  juniorItCount: FixtureAnswer;
  /** ADR 0188 (#2265) — `GET /api/v1/me/profile` answers 500. */
  refuseProfileRead: boolean;
  /** ADR 0188 (#2265) — the next quick-link write answers this instead and changes nothing. */
  refuseNextQuickLinkWrite: FixtureAnswer | null;
  /** #2275 — how long a quick-link write waits before it answers, so a test can tick while one is pending. */
  quickLinkWriteDelayMs: number;
  /** ADR 0188 (#2265) — the quick-link writes received, in order. */
  readonly quickLinkWrites: { route: string; body: Record<string, unknown> }[];
  /**
   * #2285 — every request that would store a recent search, in order: a list read carrying `commit=true` (how a search
   * was stored before #2285) or the capture POST, with its body. A GET must never appear here.
   */
  readonly captures: { route: string; body: Record<string, unknown> | null }[];
  /** #2285 — what the capture POST answers for `stored`; true by default. */
  captureStored: boolean;
  /** #2285 — how long the capture POST holds its answer; 0 by default. */
  captureDelayMs: number;
  /** #2285 — whether the list answers that its search may be stored, which is what offers "Spara sökningen"; off by default. */
  listStorable: boolean;
  /** #2366 — the list's total, so a page 2 exists; null answers the fixture's own count. */
  listTotalCount: number | null;
  reset(): void;
  stop(): Promise<void>;
};

function taxonomyLabel(conceptId: string) {
  for (const region of TAXONOMY.regions) {
    if (region.conceptId === conceptId) return { conceptId, label: region.label, widerConceptId: null };
    const municipality = region.municipalities.find((m) => m.conceptId === conceptId);
    if (municipality) return { conceptId, label: municipality.label, widerConceptId: region.conceptId };
  }
  const flat = [
    ...TAXONOMY.occupationFields.flatMap((field) => field.occupationGroups),
    ...TAXONOMY.employmentTypes,
    ...TAXONOMY.worktimeExtents,
  ];
  return { conceptId, label: flat.find((c) => c.conceptId === conceptId)?.label ?? null, widerConceptId: null };
}

function listen(server: Server | TlsServer, port: number): Promise<void> {
  return new Promise((resolve) => server.listen(port, () => resolve()));
}

function close(server: Server | TlsServer): Promise<void> {
  return new Promise((resolve) => {
    server.closeAllConnections();
    server.close(() => resolve());
  });
}

function localhostCertificate(): { key: Buffer; cert: Buffer } {
  const dir = mkdtempSync(join(tmpdir(), "job-modal-"));
  const [key, cert] = [join(dir, "key.pem"), join(dir, "cert.pem")];
  execFileSync(
    "openssl",
    ["req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-subj", "/CN=localhost",
      "-addext", "subjectAltName=DNS:localhost", "-keyout", key, "-out", cert],
    { stdio: "ignore" }
  );
  return { key: readFileSync(key), cert: readFileSync(cert) };
}

// PNG's signature, then IHDR's width and height as big-endian 32-bit integers at bytes 16 and 20.
function screenshotShape(bytes: Uint8Array): NonNullable<FeedbackReceipt["screenshot"]> {
  const png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a].every((b, i) => bytes[i] === b);
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  return {
    bytes: bytes.byteLength,
    png,
    width: png && bytes.byteLength >= 24 ? view.getUint32(16) : 0,
    height: png && bytes.byteLength >= 24 ? view.getUint32(20) : 0,
  };
}

async function feedbackOf(request: IncomingMessage): Promise<FeedbackReceipt> {
  const chunks: Buffer[] = [];
  for await (const chunk of request) chunks.push(Buffer.from(chunk));
  const form = await new Response(Buffer.concat(chunks), {
    headers: { "Content-Type": request.headers["content-type"] ?? "" },
  }).formData();
  const shot = form.get("screenshot");
  return {
    payload: JSON.parse(String(form.get("payload"))) as Record<string, unknown>,
    screenshot: shot instanceof Blob ? screenshotShape(new Uint8Array(await shot.arrayBuffer())) : null,
  };
}

async function bodyOf(request: IncomingMessage): Promise<Record<string, unknown>> {
  const chunks: Buffer[] = [];
  for await (const chunk of request) chunks.push(chunk as Buffer);
  const text = Buffer.concat(chunks).toString("utf8");
  return text ? (JSON.parse(text) as Record<string, unknown>) : {};
}

const summary = (ad: HarnessAd) => ({
  id: ad.id,
  title: ad.title,
  companyName: ad.company,
  url: `https://example.test/annons/${ad.id.slice(-3)}`,
  source: "Platsbanken",
  status: "Active",
  publishedAt: PUBLISHED_AT,
  expiresAt: EXPIRES_AT,
  createdAt: PUBLISHED_AT,
});

const jobAdOf = (ad: HarnessAd) => {
  const { id, title, companyName, url, source, publishedAt, expiresAt, status } = summary(ad);
  return { jobAdId: id, title, company: companyName, url, source, publishedAt, expiresAt, status };
};

const application = (applicationId: string, ad: HarnessAd, withContacts = false) => ({
  id: applicationId,
  jobSeekerId: USER.userId,
  jobAdId: ad.id,
  status: "Submitted",
  createdAt: PUBLISHED_AT,
  updatedAt: PUBLISHED_AT,
  appliedAt: PUBLISHED_AT,
  jobAd: jobAdOf(ad),
  coverLetter: null,
  followUps: [],
  notes: [],
  statusChanges: [{ from: "Draft", to: "Submitted", changedAt: PUBLISHED_AT }],
  preservedAd: withContacts ? { jobAdId: ad.id, title: ad.title, company: ad.company, location: null, url: summary(ad).url, source: "Platsbanken", publishedAt: PUBLISHED_AT, expiresAt: EXPIRES_AT, description: DESCRIPTION, contacts: [{ name: "Testkontakt", role: "Rekryterare", email: "contact@example.test", phone: null, isDerived: false }], capturedAt: PUBLISHED_AT } : null,
});

/** #1666, #1663 — the bell with nothing to say: every source answers, nothing is unread. */
export const QUIET_NOTIFICATION_FEED = {
  items: [],
  sources: [
    { kind: "Match", unreadCount: 0, acknowledgedThrough: null },
    { kind: "FollowedCompanyAd", unreadCount: 0, acknowledgedThrough: null },
    { kind: "CompanyWatchCriterionAd", unreadCount: 0, acknowledgedThrough: null },
  ],
} as const;

/** #2107 — the values /mina-sidor/notiser reads from the profile. */
export type NotificationSettings = {
  notificationMailConsentEnabled: boolean;
  backgroundMatchNotificationsEnabled: boolean;
  topMatchMailEnabled: boolean;
  matchSummaryMailEnabled: boolean;
  periodicReportMailEnabled: boolean;
  goodMatchReportMailEnabled: boolean;
  topMatchReportMailEnabled: boolean;
  followedCompanyNotificationsEnabled: boolean;
  criterionAdMailConsentEnabled: boolean;
  digestCadence: "Daily" | "Weekly";
};

/** A new account: every consent off, both mail types on, the weekly cadence (#2413). */
export const DEFAULT_NOTIFICATION_SETTINGS: NotificationSettings = {
  notificationMailConsentEnabled: false,
  backgroundMatchNotificationsEnabled: false,
  topMatchMailEnabled: true,
  matchSummaryMailEnabled: true,
  periodicReportMailEnabled: true,
  goodMatchReportMailEnabled: false,
  topMatchReportMailEnabled: false,
  followedCompanyNotificationsEnabled: false,
  criterionAdMailConsentEnabled: false,
  digestCadence: "Weekly",
};

const SETTINGS_WRITES: Record<string, keyof NotificationSettings> = {
  "PUT /api/v1/me/notification-mail-consent": "notificationMailConsentEnabled",
  "PUT /api/v1/me/background-match-notification-consent": "backgroundMatchNotificationsEnabled",
  "PUT /api/v1/me/top-match-mail": "topMatchMailEnabled",
  "PUT /api/v1/me/match-summary-mail": "matchSummaryMailEnabled",
  "PUT /api/v1/me/periodic-report-mail": "periodicReportMailEnabled",
  "PUT /api/v1/me/good-match-report-mail": "goodMatchReportMailEnabled",
  "PUT /api/v1/me/top-match-report-mail": "topMatchReportMailEnabled",
  "PUT /api/v1/me/followed-company-notification-consent": "followedCompanyNotificationsEnabled",
  "PUT /api/v1/me/criterion-ad-mail-consent": "criterionAdMailConsentEnabled",
  "PUT /api/v1/me/digest-cadence": "digestCadence",
};

/**
 * #2402 — what reaches the bell, as stored. The feed answers `matches` and `nonTopMatches` as null while the match
 * consent is off, as the API does; the stored value comes back with the consent.
 */
export type BellSettings = {
  enabled: boolean;
  matches: boolean;
  nonTopMatches: boolean;
  followedCompanyAds: boolean;
  companyWatchCriterionAds: boolean;
};

/** A new account: the bell on, and every type and grade reaching it. */
export const DEFAULT_BELL_SETTINGS: BellSettings = {
  enabled: true,
  matches: true,
  nonTopMatches: true,
  followedCompanyAds: true,
  companyWatchCriterionAds: true,
};

const BELL_WRITES: Record<string, keyof BellSettings> = {
  "PUT /api/v1/me/notification-feed": "enabled",
  "PUT /api/v1/me/notification-feed/matches": "matches",
  "PUT /api/v1/me/notification-feed/non-top-matches": "nonTopMatches",
  "PUT /api/v1/me/notification-feed/followed-company-ads": "followedCompanyAds",
  "PUT /api/v1/me/notification-feed/company-watch-criterion-ads": "companyWatchCriterionAds",
};

/** #2402 — "Rensa alla": one source's notifications out of the bell, through a token or the source's whole list. */
const CLEAR_ROUTE = /^POST \/api\/v1\/me\/notification-feed\/(matches|followed-company-ads|company-watch-criterion-ads)\/dismiss$/;
const CLEAR_KINDS: Record<string, string> = {
  matches: "Match",
  "followed-company-ads": "FollowedCompanyAd",
  "company-watch-criterion-ads": "CompanyWatchCriterionAd",
};

type FeedFixtureItem = { kind: string; occurredAt: string; grade?: string | null; isUnread?: boolean };
type FeedFixtureSource = { kind: string; unreadCount: number | null; acknowledgedThrough: string | null };

/** The fixture as a feed, or null when a spec set something else, which is then answered as it stands. */
function asFeed(value: unknown): { items: FeedFixtureItem[]; sources: FeedFixtureSource[] } | null {
  if (typeof value !== "object" || value === null) return null;
  const { items, sources } = value as { items?: unknown; sources?: unknown };
  return Array.isArray(items) && Array.isArray(sources)
    ? { items: items as FeedFixtureItem[], sources: sources as FeedFixtureSource[] }
    : null;
}

/** #2130, #2151 — the bell's writes: one row read, everything of a source read through a token, and one row taken out with the X. */
const READ_MARK_ROUTES = [
  /^POST \/api\/v1\/me\/notification-feed\/(matches|followed-company-ads|company-watch-criterion-ads)\/[0-9a-f-]{36}\/read$/,
  /^POST \/api\/v1\/me\/notification-feed\/(matches|followed-company-ads|company-watch-criterion-ads)\/[0-9a-f-]{36}\/dismiss$/,
  /^POST \/api\/v1\/me\/notification-feed\/(matches|followed-company-ads|company-watch-criterion-ads)\/read$/,
];

export async function startHarness(informationFlows = false, applicationCopies = 0, ports: { proxy: number; next: number; backend: number } = HARNESS_PORTS): Promise<Harness> {
  const misses: string[] = [];
  const requests: string[] = [];
  const navigations: Navigation[] = [];
  const syntheticUploadReceipts: boolean[] = [];
  const feedbackReceipts: FeedbackReceipt[] = [];
  const seenReceipts: { route: string; body: Record<string, unknown> }[] = [];
  const settingsWrites: { route: string; body: Record<string, unknown> }[] = [];
  const readReceipts: { route: string; body: Record<string, unknown> }[] = [];
  const clearReceipts: { route: string; body: Record<string, unknown> }[] = [];
  const quickLinkWrites: { route: string; body: Record<string, unknown> }[] = [];
  const captures: { route: string; body: Record<string, unknown> | null }[] = [];
  const ads = [...ALL_ADS, ...Array.from({ length: applicationCopies }, (_, index) => ({
    ...ALL_ADS[1]!,
    id: `19860000-0000-4000-8000-${String(index + 1000).padStart(12, "0")}`,
    title: `Volume application ${index + 1}`,
    company: `Test company ${String(index + 1).padStart(3, "0")}`,
  }))];
  let applied = new Map<string, string>();
  let saved = new Set<string>();
  const criterionSiblings = criterionSiblingAnswers();

  const adById = (adId: string) => ads.find((ad) => ad.id === adId);

  /**
   * #2402 — the feed as the API answers it: the settings with the consent's nulls, nothing at all while the bell is off,
   * and a type that is off, or a grade "Bara Toppmatch" leaves out, not listed. A source whose consent is off is still
   * listed when the fixture lists it: which rows a spec shows is the fixture's to say.
   */
  const feedAnswer = () => {
    const stored = harness.bellSettings;
    const consent = harness.notificationSettings.backgroundMatchNotificationsEnabled;
    const settings = {
      enabled: stored.enabled,
      matches: consent ? stored.matches : null,
      nonTopMatches: consent ? stored.nonTopMatches : null,
      followedCompanyAds: stored.followedCompanyAds,
      companyWatchCriterionAds: stored.companyWatchCriterionAds,
    };
    const feed = asFeed(harness.notificationFeed);
    if (feed === null) return harness.notificationFeed;
    if (!stored.enabled) return { items: [], sources: [], settings };
    const off = new Set([
      ...(settings.matches === false ? ["Match"] : []),
      ...(stored.followedCompanyAds ? [] : ["FollowedCompanyAd"]),
      ...(stored.companyWatchCriterionAds ? [] : ["CompanyWatchCriterionAd"]),
    ]);
    const topOnly = settings.nonTopMatches === false;
    return {
      items: feed.items.filter(
        (item) => !off.has(item.kind) && !(topOnly && item.kind === "Match" && item.grade !== "Top"),
      ),
      sources: feed.sources.map((source) =>
        off.has(source.kind) ? { ...source, unreadCount: 0, acknowledgedThrough: null } : source,
      ),
      settings,
    };
  };

  /** #2402 — one source's rows out of the fixture, through the token or, with none, all of them; nothing is unread then. */
  const clearThrough = (kind: string, throughToken: string | null) => {
    const feed = asFeed(harness.notificationFeed);
    if (feed === null) return;
    harness.notificationFeed = {
      ...feed,
      items: feed.items.filter(
        (item) => item.kind !== kind || (throughToken !== null && item.occurredAt > throughToken),
      ),
      sources: feed.sources.map((source) =>
        source.kind === kind ? { ...source, unreadCount: 0, acknowledgedThrough: null } : source,
      ),
    };
  };

  const harness: Harness = {
    occupationStated: true,
    jobAdReadGate: null,
    erasedAds: new Set(),
    applicationPages: new Map(),
    unavailableApplications: new Set(),
    misses,
    requests,
    navigations,
    syntheticUploadReceipts,
    rejectNextImport: false,
    feedback: { open: false, answeredPages: [], answer: "saved" },
    feedbackReceipts,
    notificationFeed: QUIET_NOTIFICATION_FEED,
    seenReceipts,
    notificationSettings: { ...DEFAULT_NOTIFICATION_SETTINGS },
    goodMatchesTurnedOff: false,
    topMatchesTurnedOff: false,
    bellSettings: { ...DEFAULT_BELL_SETTINGS },
    clearReceipts,
    refuseNextClear: null,
    clearDelayMs: 0,
    refuseFeed: false,
    feedDelayMs: 0,
    refuseNextSettingsWrite: false,
    settingsWriteDelayMs: 0,
    settingsWrites,
    readReceipts,
    readMarkDelayMs: 0,
    refuseNextReadMark: false,
    criteria: [],
    criterionNewAdCounts: { status: 200, body: { items: [] } },
    criterionNewAds: newCriterionAdsAnswers(),
    companyWatches: [],
    followedCompanyAdNewCount: 0,
    recentSearches: [],
    juniorQuickLinkEnabled: true,
    juniorItCount: { status: 200, body: { count: 0 } },
    refuseProfileRead: false,
    refuseNextQuickLinkWrite: null,
    quickLinkWriteDelayMs: 0,
    quickLinkWrites,
    captures,
    captureStored: true,
    captureDelayMs: 0,
    listStorable: false,
    listTotalCount: null,
    reset() {
      captures.length = 0;
      harness.captureStored = true;
      harness.captureDelayMs = 0;
      harness.listStorable = false;
      harness.listTotalCount = null;
      harness.recentSearches = [];
      harness.juniorQuickLinkEnabled = true;
      harness.juniorItCount = { status: 200, body: { count: 0 } };
      harness.refuseProfileRead = false;
      harness.refuseNextQuickLinkWrite = null;
      harness.quickLinkWriteDelayMs = 0;
      quickLinkWrites.length = 0;
      harness.criteria = [];
      harness.criterionNewAdCounts = { status: 200, body: { items: [] } };
      harness.criterionNewAds.clear();
      for (const [criterion, answer] of newCriterionAdsAnswers()) harness.criterionNewAds.set(criterion, answer);
      harness.companyWatches = [];
      harness.followedCompanyAdNewCount = 0;
      misses.length = 0;
      requests.length = 0;
      navigations.length = 0;
      syntheticUploadReceipts.length = 0;
      feedbackReceipts.length = 0;
      seenReceipts.length = 0;
      settingsWrites.length = 0;
      readReceipts.length = 0;
      harness.readMarkDelayMs = 0;
      harness.refuseNextReadMark = false;
      harness.notificationSettings = { ...DEFAULT_NOTIFICATION_SETTINGS };
      harness.goodMatchesTurnedOff = false;
      harness.topMatchesTurnedOff = false;
      harness.bellSettings = { ...DEFAULT_BELL_SETTINGS };
      clearReceipts.length = 0;
      harness.refuseNextClear = null;
      harness.clearDelayMs = 0;
      harness.refuseFeed = false;
      harness.feedDelayMs = 0;
      harness.refuseNextSettingsWrite = false;
      harness.settingsWriteDelayMs = 0;
      harness.notificationFeed = QUIET_NOTIFICATION_FEED;
      harness.feedback.open = false;
      harness.feedback.answeredPages = [];
      harness.feedback.answer = "saved";
      harness.rejectNextImport = false;
      harness.occupationStated = true;
      harness.jobAdReadGate = null;
      harness.erasedAds.clear();
      harness.applicationPages.clear();
      harness.unavailableApplications.clear();
      applied = new Map(ads.filter((ad) => ad.appliedBeforeVisit).map((ad) => [ad.id, randomUUID()]));
      saved = new Set(ads.filter((ad) => ad.saved).map((ad) => ad.id));
    },
    async stop() {
      await Promise.all([close(proxy), close(backend)]);
    },
  };
  harness.reset();

  const backend = createServer(async (request, response) => {
    const json = (status: number, value?: unknown) => {
      response.writeHead(status, { "Content-Type": "application/json" });
      response.end(status === 204 ? "" : JSON.stringify(value ?? null));
    };
    const url = new URL(request.url ?? "/", `http://localhost:${ports.backend}`);
    const route = `${request.method} ${url.pathname}`;
    requests.push(route);
    if (route === "GET /api/v1/job-ads" && url.searchParams.get("commit") === "true")
      captures.push({ route: `${route}?commit=true`, body: null });
    const pathId = url.pathname.match(/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i)?.[0] ?? "";
    const ad = adById(pathId);

    if (informationFlows && route === "POST /api/v1/auth/challenge") {
      const body = await bodyOf(request);
      if (body.email === "invalid") return json(400);
      return json(202, { challengeId: "information-harness-challenge" });
    }
    if (informationFlows && route === "POST /api/v1/auth/challenge/verify") {
      await bodyOf(request);
      return json(200, { outcome: "consentRequired", grantToken: "information-harness-grant" });
    }
    // #1975 — /adressbyte's completion, answered by the code typed: each code is one of the route's answers.
    if (informationFlows && route === "POST /api/v1/auth/account-email-change/complete") {
      const { code } = await bodyOf(request);
      if (code === ADDRESS_CHANGE_CODES.done) return json(204);
      if (code === ADDRESS_CHANGE_CODES.notYet) {
        return json(409, { title: "Auth.AccountEmailChangeNotYet", status: 409, completableFrom: "2026-10-08T12:00:00+00:00" });
      }
      if (code === ADDRESS_CHANGE_CODES.tooManyAttempts) return json(429, { title: "Too Many Requests", status: 429 });
      if (code === ADDRESS_CHANGE_CODES.unavailable) return json(503, { title: "Auth.EmailDeliveryUnavailable", status: 503 });
      if (code === ADDRESS_CHANGE_CODES.unknown) return json(500, { status: 500 });
      return json(410, { title: "Auth.AccountEmailChangeUnusable", status: 410 });
    }
    if (informationFlows && route === "POST /api/v1/resumes/import") {
      const chunks: Buffer[] = [];
      for await (const chunk of request) chunks.push(Buffer.from(chunk));
      syntheticUploadReceipts.push(Buffer.concat(chunks).includes(Buffer.from(SYNTHETIC_CV)));
      if (harness.rejectNextImport) {
        harness.rejectNextImport = false;
        return json(503, { title: "Synthetic import unavailable", status: 503 });
      }
      return json(200, { parsedResumeId: "19860000-0000-4000-8000-000000000001", personnummer: { found: true, count: 1, kinds: ["Personnummer"] }, outcome: "LeftPending", resumeId: null, blockReason: "PersonnummerPresent" });
    }
    if (route === "POST /api/v1/me/feedback") {
      const receipt = await feedbackOf(request);
      feedbackReceipts.push(receipt);
      const problem = (status: number, title: string) => json(status, { title, status });
      switch (harness.feedback.answer) {
        case "saved":
          harness.feedback.answeredPages.push(String(receipt.payload.page));
          return json(201, { id: randomUUID(), replayed: false });
        case "empty":
          return problem(400, "Feedback.Empty");
        case "screenshot":
          return problem(400, "Feedback.ScreenshotInvalid");
        case "closed":
          return problem(404, "Feedback.Closed");
        case "busy":
          return problem(409, "Feedback.ScreenshotBusy");
        case "tooLarge":
          return problem(413, "Payload Too Large");
        case "rateLimited":
          response.writeHead(429, { "Content-Type": "application/json", "Retry-After": "540" });
          return response.end(JSON.stringify({ title: "Too Many Requests", status: 429 }));
        case "unknown":
          return problem(500, "Internal Server Error");
      }
    }
    // #1666 — the shell's bell polls its feed on every signed-in page.
    if (route === "GET /api/v1/me/notification-feed") {
      if (harness.feedDelayMs > 0) await new Promise((resolve) => setTimeout(resolve, harness.feedDelayMs));
      return harness.refuseFeed ? json(500, { title: "Internal Server Error", status: 500 }) : json(200, feedAnswer());
    }
    const cleared = CLEAR_ROUTE.exec(route);
    if (cleared) {
      const body = await bodyOf(request);
      clearReceipts.push({ route, body });
      // Decided on arrival, like the read marks.
      const refuse = harness.refuseNextClear;
      if (refuse !== null) harness.refuseNextClear = null;
      if (harness.clearDelayMs > 0) await new Promise((resolve) => setTimeout(resolve, harness.clearDelayMs));
      if (refuse === 429) {
        response.writeHead(429, { "Content-Type": "application/json", "Retry-After": "60" });
        return response.end(JSON.stringify({ title: "Too Many Requests", status: 429 }));
      }
      if (refuse === 500) return json(500, { title: "Internal Server Error", status: 500 });
      clearThrough(CLEAR_KINDS[cleared[1]!]!, typeof body.throughToken === "string" ? body.throughToken : null);
      return json(204);
    }
    const bellSetting = BELL_WRITES[route];
    if (bellSetting) {
      const body = await bodyOf(request);
      settingsWrites.push({ route, body });
      if (harness.settingsWriteDelayMs > 0)
        await new Promise((resolve) => setTimeout(resolve, harness.settingsWriteDelayMs));
      const refuseSettings = harness.refuseNextSettingsWrite;
      if (refuseSettings !== false) {
        harness.refuseNextSettingsWrite = false;
        if (refuseSettings === 429) {
          response.writeHead(429, { "Content-Type": "application/json", "Retry-After": "60" });
          return response.end(JSON.stringify({ title: "Too Many Requests", status: 429 }));
        }
        return json(500, { title: "Internal Server Error", status: 500 });
      }
      harness.bellSettings = { ...harness.bellSettings, [bellSetting]: body.enabled === true };
      return json(204);
    }
    if (route === "POST /api/v1/me/matches/seen" || route === "POST /api/v1/me/followed-company-ads/seen") {
      seenReceipts.push({ route, body: await bodyOf(request) });
      return json(204);
    }
    if (READ_MARK_ROUTES.some((pattern) => pattern.test(route))) {
      readReceipts.push({ route, body: await bodyOf(request) });
      // Decided on arrival: a request held from an earlier test must not spend a later test's refusal.
      const refuse = harness.refuseNextReadMark;
      if (refuse) harness.refuseNextReadMark = false;
      const hold = harness.readMarkDelayMs;
      if (hold > 0) await new Promise((resolve) => setTimeout(resolve, hold));
      return refuse ? json(500, { title: "Internal Server Error", status: 500 }) : json(204);
    }
    // #1663 PR 2 — the Branschbevakningar: Översikt's list and counts, and /nya's window and its seen write.
    const answer = async (fixture: FixtureAnswer) => {
      if (fixture.delayMs) await new Promise((resolve) => setTimeout(resolve, fixture.delayMs));
      response.writeHead(fixture.status, { "Content-Type": "application/json", ...fixture.headers });
      return response.end(fixture.status === 204 ? "" : JSON.stringify(fixture.body ?? null));
    };
    if (route === "GET /api/v1/me/company-watch-criteria") return json(200, harness.criteria);
    if (route === "GET /api/v1/me/company-watch-criteria/reference") return json(200, CRITERION_REFERENCE);
    if (route === "GET /api/v1/me/company-watch-criteria/new-ad-counts") return answer(harness.criterionNewAdCounts);
    const newAds = route === `GET /api/v1/me/company-watch-criteria/${pathId}/new-ads` && harness.criterionNewAds.get(pathId);
    if (newAds) return answer(newAds);
    if (route === `POST /api/v1/me/company-watch-criteria/${pathId}/new-ads/seen` && harness.criterionNewAds.has(pathId)) {
      seenReceipts.push({ route, body: await bodyOf(request) });
      return json(204);
    }
    const sibling = route.match(/^GET \/api\/v1\/me\/company-watch-criteria\/[0-9a-f-]{36}\/(companies|ad-count|ads)$/)?.[1];
    const siblingReads = sibling ? criterionSiblings.get(pathId) : undefined;
    // The pattern's group admits exactly the three keys.
    if (sibling && siblingReads) return json(200, siblingReads[sibling as keyof typeof siblingReads]);
    if (route === "GET /api/v1/me/company-watches") return json(200, harness.companyWatches);
    if (route === "GET /api/v1/me/followed-company-ads/new-count") return json(200, { count: harness.followedCompanyAdNewCount });
    if (route === "GET /api/v1/me/match-count") return json(200, { count: harness.occupationStated ? ads.length : 0 });
    // ADR 0188 (#2265) — the quick-link writes, refused past the cap as the API refuses them (`QuickLinkCap`).
    const quickLinkSearch = route.match(/^(PUT|DELETE) \/api\/v1\/me\/recent-searches\/([0-9a-f-]{36})\/quick-link$/);
    if (route === "PUT /api/v1/me/junior-quick-link" || quickLinkSearch) {
      const body = await bodyOf(request);
      quickLinkWrites.push({ route, body });
      if (harness.quickLinkWriteDelayMs > 0)
        await new Promise((resolve) => setTimeout(resolve, harness.quickLinkWriteDelayMs));
      const refusal = harness.refuseNextQuickLinkWrite;
      if (refusal) {
        harness.refuseNextQuickLinkWrite = null;
        return answer(refusal);
      }
      const marked = harness.recentSearches.filter((search) => search.isQuickLink).length;
      const room = hasQuickLinkRoom(harness.juniorQuickLinkEnabled, marked);
      const full = () => json(409, { title: "QuickLink.MaxTotal", status: 409 });
      if (!quickLinkSearch) {
        if (body.enabled === true && !harness.juniorQuickLinkEnabled && !room) return full();
        harness.juniorQuickLinkEnabled = body.enabled === true;
        return json(204);
      }
      const [, method, searchId] = quickLinkSearch;
      const search = harness.recentSearches.find((candidate) => candidate.id === searchId);
      if (!search) return json(404, { title: "RecentJobSearch.NotFound", status: 404 });
      if (method === "PUT" && !search.isQuickLink && !room) return full();
      harness.recentSearches = harness.recentSearches.map((candidate) =>
        candidate.id === searchId ? { ...candidate, isQuickLink: method === "PUT" } : candidate
      );
      return json(204);
    }
    const setting = SETTINGS_WRITES[route];
    if (setting) {
      const body = await bodyOf(request);
      settingsWrites.push({ route, body });
      if (harness.settingsWriteDelayMs > 0)
        await new Promise((resolve) => setTimeout(resolve, harness.settingsWriteDelayMs));
      const refuseSettings = harness.refuseNextSettingsWrite;
      if (refuseSettings !== false) {
        harness.refuseNextSettingsWrite = false;
        if (refuseSettings === 429) {
          response.writeHead(429, { "Content-Type": "application/json", "Retry-After": "60" });
          return response.end(JSON.stringify({ title: "Too Many Requests", status: 429 }));
        }
        if (refuseSettings === 409) return json(409, { title: "Conflict", status: 409 });
        return json(500, { title: "Internal Server Error", status: 500 });
      }
      const value = setting === "digestCadence" ? body.cadence : body.enabled;
      // #1665, as the API does it: a yes from "off" under the text that names the top and the good matches in the report
      // turns on each the user has not turned off.
      if (setting === "notificationMailConsentEnabled" && !harness.notificationSettings[setting] && value === true
        && body.textVersion === "3")
        harness.notificationSettings = {
          ...harness.notificationSettings,
          goodMatchReportMailEnabled: !harness.goodMatchesTurnedOff,
          topMatchReportMailEnabled: !harness.topMatchesTurnedOff,
        };
      // ADR 0164, as the API does it: e-mail or the report off withdraws the two consents that work only through the
      // report, and a yes to either is refused while one of them is off.
      const reportIsOff = !harness.notificationSettings.notificationMailConsentEnabled
        || !harness.notificationSettings.periodicReportMailEnabled;
      if ((setting === "followedCompanyNotificationsEnabled" || setting === "criterionAdMailConsentEnabled")
        && value === true && reportIsOff)
        return json(409, { title: "Conflict", status: 409 });
      if ((setting === "notificationMailConsentEnabled" || setting === "periodicReportMailEnabled") && value !== true)
        harness.notificationSettings = {
          ...harness.notificationSettings,
          followedCompanyNotificationsEnabled: false,
          criterionAdMailConsentEnabled: false,
        };
      if (setting === "goodMatchReportMailEnabled") harness.goodMatchesTurnedOff = value !== true;
      if (setting === "topMatchReportMailEnabled") harness.topMatchesTurnedOff = value !== true;
      harness.notificationSettings = { ...harness.notificationSettings, [setting]: value };
      return json(204);
    }
    switch (route) {
      case "GET /api/v1/me/feedback/prompt-state":
        return json(200, { open: harness.feedback.open, answeredPages: harness.feedback.answeredPages });
      case "GET /api/v1/auth/oauth/providers":
        return json(200, []);
      case "GET /api/v1/me":
        return json(200, USER);
      case "POST /api/v1/auth/refresh":
        return json(200, { rotated: false, sessionId: null });
      case "GET /api/v1/landing/stats":
        return json(200, { activeCount: 42000, newToday: 62, isStale: false, refreshedAt: PUBLISHED_AT });
      case "GET /api/v1/me/jobs/watermark":
        return json(200, { lastSeenJobsAt: PUBLISHED_AT });
      case "POST /api/v1/me/jobs/seen":
        return json(204);
      case "GET /api/v1/me/recent-searches":
        return json(200, harness.recentSearches);
      // The real API binds the web's body: RecentSearchesTests.Storing_the_webs_own_body_with_the_sort_by_name_stores_it.
      case "POST /api/v1/me/recent-searches": {
        captures.push({ route, body: await bodyOf(request) });
        if (harness.captureDelayMs > 0)
          await new Promise((resolve) => setTimeout(resolve, harness.captureDelayMs));
        return json(200, { stored: harness.captureStored });
      }
      case "GET /api/v1/job-ads/junior-it-count":
        return answer(harness.juniorItCount);
      case "GET /api/v1/public/job-ads/junior":
        return json(200, JUNIOR_IT_PAGE);
      case "GET /api/v1/job-ads/taxonomy":
        return json(200, TAXONOMY);
      case "GET /api/v1/job-ads/taxonomy/skills/labels":
        return json(200, []);
      case "GET /api/v1/job-ads/suggest":
        return json(200, []);
      case "GET /api/v1/me/profile":
        if (harness.refuseProfileRead) return json(500, { title: "Internal Server Error", status: 500 });
        return json(200, {
          ...profile(harness.occupationStated),
          ...harness.notificationSettings,
          juniorQuickLinkEnabled: harness.juniorQuickLinkEnabled,
        });
      case "GET /api/v1/job-ads": {
        const items = ads.map(summary);
        return json(200, {
          items,
          totalCount: harness.listTotalCount ?? items.length,
          page: Number(url.searchParams.get("page") ?? "1"),
          pageSize: Number(url.searchParams.get("pageSize") ?? "20"),
          isStorableAsRecentSearch: harness.listStorable,
        });
      }
      // #2366 — the chip panel's names and wider values, from the fixture taxonomy, as the API answers them.
      case "GET /api/v1/job-ads/taxonomy/labels":
        return json(200, url.searchParams.getAll("ids").map(taxonomyLabel));
      case "POST /api/v1/me/job-ad-match-tags": {
        const { jobAdIds = [] } = (await bodyOf(request)) as { jobAdIds?: string[] };
        const detail = matchDetail(harness.occupationStated);
        const entries = detail.grade
          ? Object.fromEntries(jobAdIds.filter(adById).map((adId) => [adId, {
              grade: detail.grade,
              ssykOverlap: detail.ssykOverlap.verdict,
              regionFit: detail.regionFit.verdict,
              employmentFit: detail.employmentFit.verdict,
            }]))
          : {};
        return json(200, { entries });
      }
      case "GET /api/v1/me/job-ad-status":
      case "POST /api/v1/me/job-ad-status": {
        const ids = request.method === "POST"
          ? (((await bodyOf(request)) as { jobAdIds?: string[] }).jobAdIds ?? [])
          : ads.map((a) => a.id);
        return json(200, { savedIds: ids.filter((i) => saved.has(i)), appliedIds: ids.filter((i) => applied.has(i)) });
      }
      case "POST /api/v1/me/company-watches/status": {
        const { jobAdIds = [] } = (await bodyOf(request)) as { jobAdIds?: string[] };
        return json(200, { statuses: jobAdIds.map((jobAdId) => ({ jobAdId, companyWatchId: null, followable: true })) });
      }
      case "POST /api/v1/me/application-history/counts":
        return json(200, { countsByJobAdId: {} });
      case "GET /api/v1/me/matches":
        return json(200, MATCHES);
      case "GET /api/v1/me/saved-job-ads":
        return json(200, [...saved].flatMap((adId) => {
          const savedAd = adById(adId);
          return savedAd ? [{ id: `5a7e0000${adId.slice(8)}`, jobAdId: adId, savedAt: PUBLISHED_AT, jobAd: jobAdOf(savedAd) }] : [];
        }));
      case "GET /api/v1/applications/pipeline":
        return json(200, [{
          status: "Submitted",
          count: applied.size,
          applications: [...applied].flatMap(([adId, applicationId]) => {
            const appliedAd = adById(adId);
            return appliedAd ? [{
              ...application(applicationId, appliedAd, informationFlows),
              lastStatusChangeAt: PUBLISHED_AT,
              lastFollowUpAt: null,
              attentionSignal: "None",
              hasPreservedAdText: informationFlows,
            }] : [];
          }),
        }]);
    }

    if (ad && route === `GET /api/v1/job-ads/${ad.id}`) {
      await harness.jobAdReadGate;
      if (harness.erasedAds.has(ad.id)) return json(410, { title: "Gone", status: 410 });
      return json(200, { ...summary(ad), description: informationFlows ? Array.from({ length: 24 }, () => DESCRIPTION).join("\n\n") : DESCRIPTION, contacts: informationFlows ? [{ name: "Testkontakt", role: "Rekryterare", email: "contact@example.test", phone: null, isDerived: false }] : [], applicationUrl: harness.applicationPages.get(ad.id) ?? null });
    }
    if (ad && route === `GET /api/v1/me/job-ad-match-tags/${ad.id}`)
      return json(200, matchDetail(harness.occupationStated));
    if (ad && route === `GET /api/v1/me/applications/has-applied/${ad.id}`)
      return json(200, { hasApplied: applied.has(ad.id) });
    if (ad && route === `POST /api/v1/applications/from-job-ad/${ad.id}`) {
      const applicationId = randomUUID();
      applied.set(ad.id, applicationId);
      return json(201, { id: applicationId });
    }
    if (ad && route === `POST /api/v1/me/company-watches/ad-hits/${ad.id}/seen`) return json(204);
    if (route === `GET /api/v1/applications/${pathId}`) {
      const owner = [...applied].find(([, applicationId]) => applicationId === pathId);
      const ownerAd = owner && adById(owner[0]);
      if (ownerAd && harness.unavailableApplications.has(ownerAd.id))
        return json(404, { title: "Not Found", status: 404 });
      if (ownerAd) return json(200, application(pathId, ownerAd, informationFlows));
    }

    misses.push(route);
    return json(404, { title: "No fixture", status: 404 });
  });

  const proxy = createTlsServer(localhostCertificate(), (request, response) => {
    const upstream = forward(
      { host: "127.0.0.1", port: ports.next, method: request.method, path: request.url, headers: request.headers },
      (answer) => {
        if (request.headers["sec-fetch-dest"] === "document") {
          navigations.push({
            path: request.url ?? "/",
            status: answer.statusCode ?? 0,
            site: typeof request.headers["sec-fetch-site"] === "string" ? request.headers["sec-fetch-site"] : null,
            session: (request.headers.cookie ?? "").split(/;\s*/).some((pair) => pair.startsWith(`${SESSION_COOKIE}=`)),
          });
        }
        response.writeHead(answer.statusCode ?? 502, answer.headers);
        answer.pipe(response);
      }
    );
    upstream.on("error", () => {
      response.writeHead(502);
      response.end();
    });
    request.pipe(upstream);
  });

  await Promise.all([listen(backend, ports.backend), listen(proxy, ports.proxy)]);
  return harness;
}
