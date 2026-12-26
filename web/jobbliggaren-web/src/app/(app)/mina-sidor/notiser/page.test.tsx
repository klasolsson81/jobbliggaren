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
  updateNotificationMailConsentAction: vi.fn(),
  updateNotificationConsentAction: vi.fn(),
  updateTopMatchMailAction: vi.fn(),
  updateMatchSummaryMailAction: vi.fn(),
  updateFollowedCompanyNotificationConsentAction: vi.fn(),
  updateCriterionAdMailConsentAction: vi.fn(),
  updateDigestCadenceAction: vi.fn(),
}));
vi.mock("next/navigation", () => ({
  redirect: (url: string) => {
    throw new Error(`NEXT_REDIRECT:${url}`);
  },
}));

const MAIL = "Få e-postnotiser";
const MATCH = "Bevaka nya annonser åt mig";
const TOP = "Toppmatchningar via e-post";
const SUMMARY = "Matchningar i rapporten";
const GOOD = "Bra matchningar i rapporten";
const FOLLOW = "Nya annonser via e-post";
const CRITERION = "Branschbevakningar via e-post";

interface Saved {
  mail?: boolean;
  match?: boolean;
  top?: boolean;
  summary?: boolean;
  good?: boolean;
  follow?: boolean;
  criterion?: boolean;
}

function profile({
  mail = false,
  match = false,
  top = true,
  summary = true,
  good = false,
  follow = false,
  criterion = false,
}: Saved = {}): JobSeekerProfileDto {
  return {
    id: "profile-1",
    language: "sv",
    backgroundMatchNotificationsEnabled: match,
    digestCadence: "Weekly",
    followedCompanyNotificationsEnabled: follow,
    notificationMailConsentEnabled: mail,
    criterionAdMailConsentEnabled: criterion,
    topMatchMailEnabled: top,
    matchSummaryMailEnabled: summary,
    goodMatchReportMailEnabled: good,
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
// is given and withdrawn on Matchning. Since #2413 the page carries the e-mail consent, and the match mails render only
// while it and the matching consent are both on.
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

  it.each([true, false])("shows the saved followed-company consent (%s) on its own switch", async (follow) => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile({ mail: true, follow }) });
    await renderPage();

    expect(screen.getByRole("switch", { name: FOLLOW })).toHaveAttribute("aria-checked", String(follow));
  });

  // #1665: read from its own field, never from the summary beside it.
  it.each([true, false])("shows the saved choice of good matches (%s) on its own switch", async (good) => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile({ mail: true, match: true, summary: !good, good }) });
    await renderPage();

    expect(screen.getByRole("switch", { name: GOOD })).toHaveAttribute("aria-checked", String(good));
    expect(screen.getByRole("switch", { name: SUMMARY })).toHaveAttribute("aria-checked", String(!good));
  });

  // #1665: read from its own field, never from the followed-company consent beside it.
  it.each([true, false])("shows the saved Branschbevakning consent (%s) on its own switch, with its bound text", async (criterion) => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile({ mail: true, follow: !criterion, criterion }) });
    await renderPage();

    expect(screen.getByRole("switch", { name: CRITERION })).toHaveAttribute("aria-checked", String(criterion));
    expect(screen.getByRole("switch", { name: CRITERION })).toHaveAccessibleDescription(
      svSettings.criterionAdMailConsent.toggleDescription,
    );
  });

  it.each([true, false])("never renders the match consent's switch (match %s)", async (match) => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile({ mail: true, match }) });
    await renderPage();

    expect(screen.queryByRole("switch", { name: MATCH })).not.toBeInTheDocument();
  });

  // Each switch shows its own saved value: a value read into the wrong switch would show a mail
  // as off while it is sent, or on while it is not.
  it.each([
    [{ mail: true, match: true, top: true, summary: false }],
    [{ mail: true, match: true, top: false, summary: true }],
  ])("shows the saved e-mail, Toppmatch and summary values on their own switches (%o)", async (saved) => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile(saved) });
    await renderPage();

    expect(screen.getByRole("switch", { name: MAIL })).toHaveAttribute("aria-checked", "true");
    expect(screen.getByRole("switch", { name: TOP })).toHaveAttribute("aria-checked", String(saved.top));
    expect(screen.getByRole("switch", { name: SUMMARY })).toHaveAttribute("aria-checked", String(saved.summary));
  });

  // #2413: the e-mail consent's switch carries its bound text, from its one key, on and off.
  it.each([true, false])("describes the e-mail consent with its bound text (consent %s)", async (mail) => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile({ mail }) });
    await renderPage();

    const toggle = screen.getByRole("switch", { name: MAIL });
    expect(toggle).toHaveAttribute("aria-checked", String(mail));
    expect(toggle).toHaveAccessibleDescription(svSettings.notificationMailConsent.toggleDescription);
  });

  it("a new account meets the e-mail consent alone, off", async () => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile() });
    await renderPage();

    expect(within(emailCard()).getAllByRole("switch")).toEqual([screen.getByRole("switch", { name: MAIL })]);
    expect(screen.getByRole("switch", { name: MAIL })).toHaveAttribute("aria-checked", "false");
  });

  it("shows nothing about matching but the consent's own text while the match consent is off (V45)", async () => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile({ mail: true, match: false }) });
    await renderPage();

    // The menu beside the card links to Matchning; in the card only the e-mail consent's bound text names matching.
    const card = emailCard();
    expect(screen.queryByRole("region", { name: "Matchningar" })).not.toBeInTheDocument();
    expect(within(card).queryAllByText(/matchning/i)).toEqual([
      within(card).getByText(svSettings.notificationMailConsent.toggleDescription),
    ]);
    expect(within(card).queryByRole("link", { name: "Matchning" })).not.toBeInTheDocument();
  });

  it("names where matching is turned off while e-mail and the match consent are on", async () => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: profile({ mail: true, match: true }) });
    await renderPage();

    const group = screen.getByRole("region", { name: "Matchningar" });
    expect(emailCard()).toContainElement(group);
    expect(within(group).getByRole("link", { name: "Matchning" })).toHaveAttribute("href", "/mina-sidor");
  });

  it("shows the e-mail consent off: every other switch hidden", async () => {
    getMyProfile.mockResolvedValue({
      kind: "ok",
      data: profile({ mail: false, match: true, follow: true }),
    });
    await renderPage();

    expect(screen.getAllByRole("switch")).toEqual([screen.getByRole("switch", { name: MAIL })]);
    expect(screen.getByRole("switch", { name: MAIL })).toHaveAttribute("aria-checked", "false");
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
