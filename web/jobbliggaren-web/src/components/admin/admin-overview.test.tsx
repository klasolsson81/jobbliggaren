import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import {
  ADMIN_OVERVIEW_UNAVAILABLE,
  type AdminOverviewRegions,
  type AdminTrendDay,
} from "@/lib/admin/view-models";
import { serverRegion, toServerReading } from "@/lib/admin/host-observation";
import { servicesRegion, toServicesReading } from "@/lib/admin/service-observation";
import { emailAllowanceFixture } from "@/test/fixtures/admin-overview";
import { AdminOverview } from "./admin-overview";

const TREND: ReadonlyArray<AdminTrendDay> = Array.from({ length: 90 }, (_, index) => ({
  date: new Date(Date.UTC(2026, 6, 7 + index)).toISOString().slice(0, 10),
  newAccounts: index === 80 ? 4 : index % 10 === 0 ? 1 : 0,
  logins: 5 + (index % 4),
}));

const LOADED: AdminOverviewRegions = {
  newAccounts: { kind: "loaded", data: { today: 1, yesterday: 2, last7Days: 5, last30Days: 9 } },
  totals: { kind: "loaded", data: { total: 1234, suspended: 1, pendingDeletion: 2 } },
  active: { kind: "loaded", data: { last30Days: 9, today: 4, last7Days: 7 } },
  logins: { kind: "loaded", data: { today: 8, yesterday: 7, failed: 2, locked: 0 } },
  trend: { kind: "loaded", data: TREND },
  services: servicesRegion(toServicesReading({
    staleAfterSeconds: 120,
    workerAliveWithinSeconds: 120,
    importOverdueAfterSeconds: 1500,
    companyRegisterOverdueAfterSeconds: 691_200,
    backgroundJobs: { state: "Alive", sampledAt: "2026-10-04T05:00:00Z", heartbeatAt: "2026-10-04T04:59:50Z" },
    volatileStore: { state: "Unreachable", sampledAt: "2026-10-04T05:00:00Z" },
    jobImport: { state: "Recorded", sampledAt: "2026-10-04T05:00:00Z", lastRunAt: "2026-10-04T04:50:00Z", errors: 0 },
    companyRegister: { state: "Off", sampledAt: null, lastRunAt: null, outcome: null },
    companyRegisterKey: { state: "NotWatched", expiresAt: null },
  })),
  server: serverRegion(toServerReading({
    staleAfterSeconds: 120,
    cpu: { state: "Available", sampledAt: "2026-10-04T05:00:00Z", value: { percent: 23.4, windowSeconds: 30 } },
    memory: { state: "Available", sampledAt: "2026-10-04T05:00:00Z", value: { percent: 61.1, usedBytes: 5_244_620_800, totalBytes: 8_589_934_592 } },
    disk: { state: "Available", sampledAt: "2026-10-04T05:00:00Z", value: { percent: 38, freeBytes: 133_143_986_176, totalBytes: 214_748_364_800 } },
  })),
  backup: {
    kind: "loaded",
    data: {
      lastSuccess: { state: "recorded", completedAt: "2026-10-04T01:30:00Z", overdue: false },
      timer: { state: "scheduled", nextRunAt: "2026-10-05T01:30:00Z" },
    },
  },
  email: { kind: "loaded", data: emailAllowanceFixture() },
  attention: { kind: "loaded", data: [{ kind: "failedJobs", count: 1 }, { kind: "pendingDeletions", count: 2 }] },
  events: {
    kind: "loaded",
    data: [{ id: "e1", occurredAt: "2026-10-04T04:58:00Z", kind: "accountCreated", subject: "konto.i@example.test" }],
  },
};

const card = (name: string) => screen.getByRole("region", { name });

describe("AdminOverview with its regions loaded (ADR 0150 D1/D2)", () => {
  it("shows each count with its unit and the counts behind it", () => {
    render(<AdminOverview regions={LOADED} />);

    expect(card("Nya användare")).toHaveTextContent("1idag2 igår · 5 senaste 7 dygnen · 9 senaste 30 dygnen");
    expect(card("Användare totalt")).toHaveTextContent("1 234konton1 suspenderat · 2 under radering");
    expect(card("Aktiva användare")).toHaveTextContent("9senaste 30 dygnen4 idag · 7 senaste 7 dygnen");
    expect(card("Inloggningar")).toHaveTextContent("8idag7 igår · 2 misslyckade försök · 0 låsta konton");
  });

  it("shows the services as observations in rows, and reads each server reading as text", () => {
    render(<AdminOverview regions={LOADED} />);

    const services = card("Tjänster");
    expect(within(services).getAllByRole("term").map((term) => term.textContent)).toEqual([
      "Worker", "Tillfälligt lager", "Annonsimport", "Företagsregistret",
    ]);
    expect(services).toHaveTextContent("WorkerSenaste livstecken 2026-10-04 06:59");
    expect(within(services).getByText("Svarar inte")).toHaveClass("jp-admin-warning");
    expect(services).toHaveTextContent("AnnonsimportSenaste körning 2026-10-04 06:50");
    expect(within(services).queryByRole("listitem")).toBeNull();
    expect(within(services).getByRole("link", { name: "Loggar" })).toHaveAttribute("href", "/admin/loggar");
    const server = card("Server");
    expect(within(server).getByText("CPU").nextElementSibling).toHaveTextContent("23,4 %");
    expect(within(server).queryByText("Kommer snart")).toBeNull();
    expect(card("Backup")).toHaveTextContent("Senaste lyckade körning2026-10-04 03:30");
    expect(card("Backup")).toHaveTextContent("Nästa planerade körning2026-10-05 03:30");
    expect(within(card("Backup")).getAllByText("Saknar verifierad datakälla")).toHaveLength(2);
  });

  it("leads the e-post card with the month's sends against the free allowance, and no delivery line", () => {
    render(<AdminOverview regions={LOADED} />);

    const email = card("E-post");
    expect(email).toHaveTextContent("1 301av 300 gratis i oktober 2026Beräknad kostnad 3,49 kr inkl. moms");
    expect(email).not.toHaveTextContent(/misslyckade|utan mottagare|senaste 24 tim/);
    expect(within(email).queryByRole("list")).toBeNull();
    expect(email.querySelector(".jp-admin-danger, .jp-admin-warning")).toBeNull();
  });

  it("raises the attention edge only while something needs attention, and links each item to its page", () => {
    const { unmount } = render(<AdminOverview regions={LOADED} basePath="/admin/forhandsvisning" />);
    const attention = card("Kräver uppmärksamhet");
    expect(attention).toHaveAttribute("data-state", "raised");
    expect(within(attention).getByRole("link", { name: "1 bakgrundsjobb har misslyckats" })).toHaveAttribute(
      "href",
      "/admin/forhandsvisning/jobb",
    );
    expect(within(attention).getByRole("link", { name: "2 konton väntar på radering" })).toHaveAttribute(
      "href",
      "/admin/forhandsvisning/anvandare",
    );
    unmount();

    render(<AdminOverview regions={{ ...LOADED, attention: { kind: "empty" } }} />);
    expect(card("Kräver uppmärksamhet")).toHaveAttribute("data-state", "clear");
    expect(card("Kräver uppmärksamhet")).toHaveTextContent("Inget kräver uppmärksamhet just nu.");
  });

  it("links a failed-sends item to the e-post page's 24 tim view (#1981 PR 2)", () => {
    render(<AdminOverview
      regions={{ ...LOADED, attention: { kind: "loaded", data: [{ kind: "failedEmails", count: 2 }] } }}
      basePath="/admin/forhandsvisning"
    />);

    expect(within(card("Kräver uppmärksamhet")).getByRole("link", { name: "2 utskick har misslyckats de senaste 24 timmarna" }))
      .toHaveAttribute("href", "/admin/forhandsvisning/e-post?period=h24");
  });

  it("lists recent events with a label for their kind", () => {
    render(<AdminOverview regions={LOADED} />);

    expect(within(card("Senaste händelser")).getByRole("listitem")).toHaveTextContent(
      "2026-10-04 06:58Nytt kontokonto.i@example.test",
    );
  });

  it("carries the trend in a sentence, on each series' own scale, and switches its period", async () => {
    render(<AdminOverview regions={LOADED} />);

    const trend = card("Nya användare och inloggningar");
    expect(within(trend).getByText(/de senaste 30 dygnen/)).toHaveTextContent(
      "6 nya användare och 193 inloggningar de senaste 30 dygnen. Flest nya användare på en dag: 4, den 25 september. Flest inloggningar på en dag: 8.",
    );
    expect(trend.querySelector("svg")).toHaveAttribute("aria-hidden", "true");

    await userEvent.click(within(trend).getByRole("radio", { name: "7 dagar" }));
    expect(within(trend).getByText(/de senaste 7 dygnen/)).toBeInTheDocument();
  });
});

describe("AdminOverview in its other states", () => {
  it("shows a failure in each card, announces it once and keeps every number unknown", () => {
    const failed = Object.fromEntries(
      Object.keys(ADMIN_OVERVIEW_UNAVAILABLE).map((key) => [key, { kind: "failed" }]),
    ) as unknown as AdminOverviewRegions;
    render(<AdminOverview regions={failed} />);

    expect(screen.getAllByRole("alert")).toHaveLength(1);
    expect(screen.getByRole("alert")).toHaveTextContent("Uppgifterna kunde inte hämtas. Försök igen om en stund.");
    expect(card("Nya användare")).toHaveTextContent("Uppgifterna kunde inte hämtas.");
    expect(within(card("Nya användare")).getByText("–")).toBeInTheDocument();
    expect(card("Kräver uppmärksamhet")).toHaveAttribute("data-state", "unknown");
  });

  it("shows loading in each card and announces it once", () => {
    const loading = Object.fromEntries(
      Object.keys(ADMIN_OVERVIEW_UNAVAILABLE).map((key) => [key, { kind: "loading" }]),
    ) as unknown as AdminOverviewRegions;
    render(<AdminOverview regions={loading} />);

    expect(screen.getAllByRole("status")).toHaveLength(1);
    expect(screen.getByRole("status")).toHaveTextContent("Hämtar uppgifter…");
    expect(card("Tjänster")).toHaveTextContent("Hämtar uppgifter…");
  });
});
