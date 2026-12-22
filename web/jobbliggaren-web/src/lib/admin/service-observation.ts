import type { ServicesObservationDto } from "@/lib/dto/admin-services";
import type { JpFormatter } from "@/lib/i18n/format";
import { formatStaleLimit } from "./host-observation";
import type { AdminValueRegion } from "./view-models";

/**
 * The Tjänster card's rows as the page holds them (#1982, ADR 0150 D2). A row is what the API observed, with the
 * instant its source was sampled, or `unknown` when the API could not tell. No row says that a service works:
 * a Worker heartbeat shows a live process, a reachable store answers its check, and a recorded import run shows
 * that the job ran and was recorded. None of them is verified function, so none of them is worded as one.
 */
interface Sampled {
  readonly sampledAt: string;
}

type Unknown = { readonly kind: "unknown" };

export type AdminWorkerReading =
  | ({ readonly kind: "alive"; readonly heartbeatAt: string } & Sampled)
  | ({ readonly kind: "silent"; readonly heartbeatAt: string } & Sampled)
  | ({ readonly kind: "noServer" } & Sampled)
  | Unknown;

export type AdminVolatileStoreReading =
  | ({ readonly kind: "reachable" } & Sampled)
  | ({ readonly kind: "unreachable" } & Sampled)
  | Unknown;

export type AdminJobImportReading =
  | ({ readonly kind: "recorded"; readonly lastRunAt: string; readonly errors: number } & Sampled)
  | ({ readonly kind: "overdue"; readonly lastRunAt: string; readonly errors: number } & Sampled)
  | ({ readonly kind: "noneRecorded" } & Sampled)
  | Unknown;

/** How a completed register run fell short; a complete one says nothing of its ending. */
export type AdminRegisterShortfall = "keyRefused" | "rateLimited" | "incomplete" | "sweepWithheld";

/** `off` is the sync's switch, not an observation, so it carries no sample time and is never withdrawn as old. */
export type AdminCompanyRegisterReading =
  | { readonly kind: "off" }
  | ({ readonly kind: "recorded"; readonly lastRunAt: string; readonly shortfall: AdminRegisterShortfall | null } & Sampled)
  | ({ readonly kind: "overdue"; readonly lastRunAt: string; readonly shortfall: AdminRegisterShortfall | null } & Sampled)
  | ({ readonly kind: "noneRecorded" } & Sampled)
  | Unknown;

/** The SCB key's stated expiry (`yyyy-MM-dd`), judged by the API's date; `notWatched` while the sync is not on. */
export type AdminRegisterKeyReading =
  | { readonly kind: "notWatched" }
  | { readonly kind: "notStated" }
  | { readonly kind: "valid" | "expiresSoon" | "expired"; readonly expiresAt: string };

export interface AdminServicesReading {
  readonly backgroundJobs: AdminWorkerReading;
  readonly volatileStore: AdminVolatileStoreReading;
  readonly jobImport: AdminJobImportReading;
  readonly companyRegister: AdminCompanyRegisterReading;
  readonly companyRegisterKey: AdminRegisterKeyReading;
  /** The limit the API applied, so a row the page keeps is withdrawn by the same rule. */
  readonly staleAfterMs: number;
  /** The age past which the API calls the import overdue; the overdue row words it. */
  readonly importOverdueAfterSeconds: number;
  readonly companyRegisterOverdueAfterSeconds: number;
}

const UNKNOWN: Unknown = { kind: "unknown" };

// The schema gives each state exactly its fields. A row that reaches a mapper without them is unreachable through
// the schema; it is read as unknown, so the page never invents a time.
function worker({ state, sampledAt, heartbeatAt }: ServicesObservationDto["backgroundJobs"]): AdminWorkerReading {
  if (state === "Unknown" || sampledAt === null) return UNKNOWN;
  if (state === "NoServer") return { kind: "noServer", sampledAt };
  if (heartbeatAt === null) return UNKNOWN;
  return { kind: state === "Alive" ? "alive" : "silent", heartbeatAt, sampledAt };
}

function volatileStore({ state, sampledAt }: ServicesObservationDto["volatileStore"]): AdminVolatileStoreReading {
  if (state === "Unknown" || sampledAt === null) return UNKNOWN;
  return { kind: state === "Reachable" ? "reachable" : "unreachable", sampledAt };
}

function jobImport({ state, sampledAt, lastRunAt, errors }: ServicesObservationDto["jobImport"]): AdminJobImportReading {
  if (state === "Unknown" || sampledAt === null) return UNKNOWN;
  if (state === "NoneRecorded") return { kind: "noneRecorded", sampledAt };
  if (lastRunAt === null || errors === null) return UNKNOWN;
  return { kind: state === "Recorded" ? "recorded" : "overdue", lastRunAt, errors, sampledAt };
}

const SHORTFALLS = {
  Complete: null,
  KeyRefused: "keyRefused",
  RateLimited: "rateLimited",
  Incomplete: "incomplete",
  SweepWithheld: "sweepWithheld",
} as const satisfies Record<NonNullable<ServicesObservationDto["companyRegister"]["outcome"]>, AdminRegisterShortfall | null>;

function companyRegister(
  { state, sampledAt, lastRunAt, outcome }: ServicesObservationDto["companyRegister"],
): AdminCompanyRegisterReading {
  if (state === "Off") return { kind: "off" };
  if (state === "Unknown" || sampledAt === null) return UNKNOWN;
  if (state === "NoneRecorded") return { kind: "noneRecorded", sampledAt };
  if (lastRunAt === null || outcome === null) return UNKNOWN;
  return { kind: state === "Recorded" ? "recorded" : "overdue", lastRunAt, shortfall: SHORTFALLS[outcome], sampledAt };
}

const KEY_KINDS = { Valid: "valid", ExpiresSoon: "expiresSoon", Expired: "expired" } as const;

function companyRegisterKey({ state, expiresAt }: ServicesObservationDto["companyRegisterKey"]): AdminRegisterKeyReading {
  if (state === "NotWatched") return { kind: "notWatched" };
  if (state === "NotStated" || expiresAt === null) return { kind: "notStated" };
  return { kind: KEY_KINDS[state], expiresAt };
}

export function toServicesReading(dto: ServicesObservationDto): AdminServicesReading {
  return {
    backgroundJobs: worker(dto.backgroundJobs),
    volatileStore: volatileStore(dto.volatileStore),
    jobImport: jobImport(dto.jobImport),
    companyRegister: companyRegister(dto.companyRegister),
    companyRegisterKey: companyRegisterKey(dto.companyRegisterKey),
    staleAfterMs: dto.staleAfterSeconds * 1000,
    importOverdueAfterSeconds: dto.importOverdueAfterSeconds,
    companyRegisterOverdueAfterSeconds: dto.companyRegisterOverdueAfterSeconds,
  };
}

function sampledRows(services: AdminServicesReading): ReadonlyArray<Sampled> {
  return [services.backgroundJobs, services.volatileStore, services.jobImport, services.companyRegister]
    .flatMap((row) => (row.kind === "unknown" || row.kind === "off" ? [] : [row]));
}

/** True when the page holds `row` longer than the limit the API applied, judged by the row's own sample. */
function isOld(row: Sampled, staleAfterMs: number, now: number): boolean {
  return now - Date.parse(row.sampledAt) > staleAfterMs;
}

/**
 * The rows as they may be shown at `now`. A row the page has kept longer than the API's limit is withdrawn: it
 * becomes unknown, as the API itself would answer for a sample that old, and is never shown as an old verdict.
 * Each row is judged by its own sample, so a young row beside an old one keeps its verdict and its age.
 */
export function withdrawOldServiceRows(services: AdminServicesReading, now: number): AdminServicesReading {
  const old = (row: Sampled) => isOld(row, services.staleAfterMs, now);
  const { backgroundJobs: heartbeat, volatileStore: store, jobImport: run, companyRegister: register } = services;
  return {
    ...services,
    backgroundJobs: heartbeat.kind !== "unknown" && old(heartbeat) ? UNKNOWN : heartbeat,
    volatileStore: store.kind !== "unknown" && old(store) ? UNKNOWN : store,
    jobImport: run.kind !== "unknown" && old(run) ? UNKNOWN : run,
    companyRegister: register.kind !== "unknown" && register.kind !== "off" && old(register) ? UNKNOWN : register,
  };
}

/** The newest sample time among the rows that have one; null when every row is unknown. */
export function newestServiceSample(services: AdminServicesReading): string | null {
  const times = sampledRows(services).map((row) => row.sampledAt);
  return times.length === 0 ? null : times.reduce((a, b) => (Date.parse(a) >= Date.parse(b) ? a : b));
}

/** True when any row's own sample is older than the API's limit at `now`. */
export function hasOldServiceRow(services: AdminServicesReading, now: number): boolean {
  return sampledRows(services).some((row) => isOld(row, services.staleAfterMs, now));
}

/**
 * The Tjänster region at `now` (the preview has no clock and withdraws nothing). The newest sample time and whether
 * any row is old are read from the rows as the API sent them, before the old ones are withdrawn, so a card whose rows
 * have all been withdrawn still says when it was sampled and that the sample is old (ADR 0150 D2).
 */
export function servicesRegion(services: AdminServicesReading, now?: number): AdminValueRegion<AdminServicesReading> {
  const sampledAt = newestServiceSample(services);
  const clocked = now !== undefined && now > 0;
  return {
    kind: "loaded",
    data: clocked ? withdrawOldServiceRows(services, now) : services,
    ...(sampledAt ? { sampledAt } : {}),
    stale: clocked && hasOldServiceRow(services, now),
  };
}

/** The rows as the attention card may read them at `now`: the same withdrawal as the card's (`servicesRegion`). */
export function servicesAt(dto: ServicesObservationDto, now: number | undefined): AdminServicesReading {
  const services = toServicesReading(dto);
  return now !== undefined && now > 0 ? withdrawOldServiceRows(services, now) : services;
}

/** The register's limit as the card words it, in days and kept on one line ("8 dygn"). */
export function formatRegisterLimit(format: JpFormatter, seconds: number): string {
  return format.number(seconds / 86_400, {
    style: "unit", unit: "day", unitDisplay: "long", maximumFractionDigits: 1, roundingMode: "floor",
  }).replaceAll(" ", "\u00A0");
}

/** A limit as the card words it, with the number and its unit kept on one line ("25 minuter"). */
export function formatServiceLimit(format: JpFormatter, seconds: number): string {
  return formatStaleLimit(format, seconds).replaceAll(" ", "\u00A0");
}
