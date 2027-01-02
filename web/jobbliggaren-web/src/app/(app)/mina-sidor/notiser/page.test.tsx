import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { createTranslator } from "next-intl";
import svPages from "../../../../../messages/sv/pages.json";
import svSettings from "../../../../../messages/sv/settings.json";
import type { ApiResult } from "@/lib/dto/_helpers";
import type { JobSeekerProfileDto } from "@/lib/types/me";
import MinaSidorNotiserPage from "./page";

const getServerSession = vi.fn();
const getMyProfile = vi.fn<() => Promise<ApiResult<JobSeekerProfileDto>>>();

vi.mock("next-intl/server", () => ({
  getTranslations: async (namespace?: "pages" | "settings") =>
    createTranslator({
      locale: "sv",
      messages: { pages: svPages, settings: svSettings },
      namespace,
    }),
}));
vi.mock("@/lib/auth/session", () => ({
  getServerSession: () => getServerSession(),
}));
vi.mock("@/lib/api/me", () => ({ getMyProfile: () => getMyProfile() }));
vi.mock("@/lib/actions/me", () => ({
  updateMailChoicesAction: vi.fn(),
  updateDigestCadenceAction: vi.fn(),
}));
vi.mock("next/navigation", () => ({
  redirect: (url: string) => {
    throw new Error(`NEXT_REDIRECT:${url}`);
  },
}));

/** Each mail's switch, and the profile field it is read from. */
const MAILS = [
  ["Toppmatchningar direkt", "topMatchMailEnabled"],
  ["Toppmatchningar", "topMatchReportMailEnabled"],
  ["Starka matchningar", "strongMatchReportMailEnabled"],
  ["Bra matchningar", "goodMatchReportMailEnabled"],
  ["Företag du följer", "followedCompanyNotificationsEnabled"],
  ["Branschbevakningar", "criterionAdMailConsentEnabled"],
] as const;

/** A new account unless told otherwise: every consent off. */
function profile(saved: Partial<JobSeekerProfileDto> = {}): JobSeekerProfileDto {
  return {
    id: "profile-1",
    language: "sv",
    backgroundMatchNotificationsEnabled: false,
    digestCadence: "Weekly",
    topMatchMailEnabled: false,
    topMatchReportMailEnabled: false,
    strongMatchReportMailEnabled: false,
    goodMatchReportMailEnabled: false,
    followedCompanyNotificationsEnabled: false,
    criterionAdMailConsentEnabled: false,
    juniorQuickLinkEnabled: true,
    createdAt: "2026-05-01T08:00:00Z",
    hasStatedDesiredOccupation: false,
    preferredOccupationGroups: [],
    preferredRegions: [],
    preferredMunicipalities: [],
    preferredRemote: false,
    preferredEmploymentTypes: [],
    preferredSkills: [],
    preferredOccupationExperience: [],
    ...saved,
  };
}

async function renderPage() {
  render(await MinaSidorNotiserPage());
}

/** The E-postnotiser card: the section its heading opens. */
function emailCard(): HTMLElement {
  const card = screen.getByRole("heading", { level: 2, name: "E-postnotiser" }).closest("section");
  if (card === null) throw new Error("The E-postnotiser heading is not inside a section.");
  return card;
}

function expectNotiserCurrent() {
  const nav = screen.getByRole("navigation", { name: "Mina sidor" });
  expect(nav.querySelector('[aria-current="page"]')).toHaveTextContent("E-postnotiser");
}

// The notification mails' settings link lands on this page (ADR 0144 row 14). Since #2402 it is E-postnotiser: row 7
// is given and withdrawn on Matchning. Since ADR 0217 it holds one switch per mail, all of them always shown.
describe("MinaSidorNotiserPage (/mina-sidor/notiser)", () => {
  beforeEach(() => {
    getServerSession.mockReset();
    getMyProfile.mockReset();
    getServerSession.mockResolvedValue({ email: "klas@example.se", roles: [] });
  });

  it("is titled E-postnotiser in its heading and its menu", async () => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile() });
    await renderPage();

    expect(screen.getByRole("heading", { level: 2, name: "E-postnotiser" })).toBeInTheDocument();
    expectNotiserCurrent();
  });

  it("shows a new account every mail, off, under the text that covers the watch", async () => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile() });
    await renderPage();

    const switches = within(emailCard()).getAllByRole("switch");
    expect(switches).toEqual(MAILS.map(([name]) => screen.getByRole("switch", { name })));
    for (const control of switches) expect(control).toHaveAttribute("aria-checked", "false");
    expect(switches[0]).toHaveAccessibleDescription(/samtycker du också till att vi matchar nya annonser/);
  });

  // A value read into the wrong switch would show a mail as off while it is sent, or on while it is not.
  it.each(MAILS)("shows %s from its own saved value alone", async (name, field) => {
    getMyProfile.mockResolvedValue({
      kind: "ok",
      data: profile({ backgroundMatchNotificationsEnabled: true, [field]: true }),
    });
    await renderPage();

    for (const [other] of MAILS)
      expect(screen.getByRole("switch", { name: other })).toHaveAttribute("aria-checked", String(other === name));
  });

  it("reads the watch from the match consent, shows no switch for it and names where it is turned off", async () => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile({ backgroundMatchNotificationsEnabled: true }) });
    await renderPage();

    const card = within(emailCard());
    expect(card.queryByRole("switch", { name: "Bevaka nya annonser åt mig" })).not.toBeInTheDocument();
    expect(card.getAllByRole("switch")[0]).toHaveAccessibleDescription(/Vi bevakar nya annonser åt dig\./);
    expect(card.getByRole("link", { name: "Matchning" })).toHaveAttribute("href", "/mina-sidor");
  });

  it.each([
    ["Daily", "Dagligen"],
    ["Weekly", "Veckovis"],
  ] as const)("shows the saved cadence %s", async (digestCadence, label) => {
    getMyProfile.mockResolvedValue({
      kind: "ok",
      data: profile({ followedCompanyNotificationsEnabled: true, digestCadence }),
    });
    await renderPage();

    expect(screen.getByRole("radio", { name: label })).toHaveAttribute("aria-checked", "true");
  });

  it.each([
    [
      "rateLimited",
      { kind: "rateLimited", retryAfterSeconds: 30 } as const,
      /för många förfrågningar på kort tid/,
    ],
    ["error", { kind: "error" } as const, /kunde inte läsas in just nu/],
  ])("says so in the E-postnotiser card when the profile result is %s", async (_kind, result, message) => {
    getMyProfile.mockResolvedValue(result);
    await renderPage();

    expect(screen.getByRole("heading", { level: 2, name: "E-postnotiser" })).toBeInTheDocument();
    expect(screen.getByText(message)).toBeInTheDocument();
    expect(screen.queryByRole("switch")).not.toBeInTheDocument();
    expectNotiserCurrent();
    expect(screen.getByRole("button", { name: "Logga ut" })).toBeInTheDocument();
  });

  it("sends a session the backend no longer knows to the login page", async () => {
    getMyProfile.mockResolvedValue({ kind: "unauthorized" });
    await expect(MinaSidorNotiserPage()).rejects.toThrow("NEXT_REDIRECT:/logga-in");
  });
});
