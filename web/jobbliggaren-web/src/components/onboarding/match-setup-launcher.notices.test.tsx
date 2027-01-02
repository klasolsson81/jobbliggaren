import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { persistedNoticesFromProfile } from "@/lib/onboarding/welcome-notices";

/**
 * #2404 / ADR 0204 — an open guide and a later server read, through the real launcher and the real
 * modal: a save revalidates the page, and the new read can carry a consent withdrawn in another tab.
 */

const { calls, refuse, noticeMocks } = vi.hoisted(() => {
  const calls: string[] = [];
  const refuse = new Set<string>();
  const logged = (line: (input: Record<string, unknown>) => string) =>
    vi.fn(async (input: unknown) => {
      const write = line(input as Record<string, unknown>);
      calls.push(write);
      return refuse.has(write)
        ? { success: false, error: "För många försök. Vänta en stund och försök igen." }
        : { success: true };
    });
  return {
    calls,
    refuse,
    noticeMocks: {
      updateNotificationConsentAction: logged(({ enabled }) => `watch ${enabled}`),
      updateMailChoicesAction: logged(({ mails, enabled }) => `${(mails as string[]).join("+")} ${enabled}`),
      updateDigestCadenceAction: logged(({ cadence }) => `cadence ${cadence}`),
    },
  };
});
vi.mock("@/lib/actions/me", () => noticeMocks);
vi.mock("@/lib/actions/match-preferences", () => ({
  updateMatchPreferencesAction: vi.fn(async () => {
    calls.push("preferences");
    return { success: true };
  }),
  suggestOccupationsFromCvAction: vi.fn(async () => ({ kind: "noCv" })),
  suggestOccupationsFromParsedResumeAction: vi.fn(async () => ({ kind: "noCv" })),
  searchSkillsAction: vi.fn(async () => ({ success: true, options: [] })),
  suggestSkillsFromParsedResumeAction: vi.fn(async () => ({ kind: "noCv" })),
}));
vi.mock("@/lib/onboarding/setup-welcome-actions", () => ({ markSetupWelcomeSeen: vi.fn() }));
vi.mock("@/lib/hooks/use-draft-match-count", () => ({
  useDraftMatchCount: () => ({ count: 42, loading: false }),
}));
vi.mock("next/navigation", async (importOriginal) => ({
  ...(await importOriginal<typeof import("next/navigation")>()),
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), refresh: vi.fn() }),
  useSearchParams: () => new URLSearchParams(),
  usePathname: () => "/oversikt",
}));

import { MatchSetupLauncher, type MatchSetupData } from "./match-setup-launcher";

/** What `oversikt/page.tsx` builds from a profile read with no occupation stated. */
function read(saved: { watch: boolean; report: boolean }): MatchSetupData {
  return {
    occupationFields: [],
    regions: [],
    employmentTypes: [],
    persistedOccupationGroups: [],
    persistedRegions: [],
    persistedMunicipalities: [],
    persistedRemote: false,
    persistedEmploymentTypes: [],
    persistedSkills: [],
    persistedSkillGroups: [],
    persistedOccupationExperience: [],
    importCvHref: "/cv/importera",
    cvProposalSource: null,
    persistedNotices: persistedNoticesFromProfile({
      backgroundMatchNotificationsEnabled: saved.watch,
      topMatchMailEnabled: false,
      topMatchReportMailEnabled: saved.report,
      strongMatchReportMailEnabled: saved.report,
      goodMatchReportMailEnabled: saved.report,
      digestCadence: "Weekly",
    }),
    resumeStep: 0,
  };
}

const NEITHER = { watch: false, report: false };

beforeEach(() => {
  calls.length = 0;
  refuse.clear();
});

describe("MatchSetupLauncher — a consent withdrawn in another tab while the guide is open", () => {
  const mailOn = (user: ReturnType<typeof userEvent.setup>) =>
    user.click(screen.getByRole("switch", { name: "Toppmatchningar direkt" }));
  const daily = (user: ReturnType<typeof userEvent.setup>) => user.click(screen.getByRole("radio", { name: "Dagligen" }));

  // The watch withdrawn on Matchning ends the report's matches with it. What the user did press is sent again, and a
  // yes to a mail covers the watch, as its text says; the report, which they did not press, is not turned on again.
  it.each([
    { changed: "the top matches' mail", opened: { watch: true, report: true }, press: mailOn, write: "topMatch true" },
    { changed: "the top matches' mail", opened: { watch: true, report: false }, press: mailOn, write: "topMatch true" },
    { changed: "how often", opened: { watch: true, report: true }, press: daily, write: "cadence Daily" },
  ])("sends only $changed again, never what was left alone (opened with $opened)", async ({ opened, press, write }) => {
    const user = userEvent.setup();
    const view = render(<MatchSetupLauncher request="resume" data={read(opened)} />);
    const rail = (label: string) => screen.getByRole("button", { name: new RegExp(`^${label}`) });

    await user.click(rail("Bevakning och e-post"));
    await press(user);
    await user.click(rail("Granska"));
    refuse.add(write);
    await user.click(screen.getByRole("button", { name: "Spara dina val" }));
    await screen.findByRole("alert");
    expect(calls).toEqual(["preferences", write]);

    // The untouched consents are withdrawn on Mina sidor in another tab, and this save's
    // revalidation brings that read to the open guide.
    view.rerender(<MatchSetupLauncher request="resume" data={read(NEITHER)} />);
    calls.length = 0;
    refuse.clear();
    await user.click(screen.getByRole("button", { name: "Spara dina val" }));
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls).toEqual([write]);
  });
});
