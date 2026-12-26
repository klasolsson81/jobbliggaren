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
  const logged = (name: string) =>
    vi.fn(async (input: { enabled: boolean }) => {
      calls.push(`${name} ${input.enabled}`);
      return refuse.has(name)
        ? { success: false, error: "För många försök. Vänta en stund och försök igen." }
        : { success: true };
    });
  return {
    calls,
    refuse,
    noticeMocks: {
      updateNotificationConsentAction: logged("matching"),
      updateNotificationMailConsentAction: logged("mail"),
      updateTopMatchMailAction: vi.fn(),
      updateMatchSummaryMailAction: vi.fn(),
      updateDigestCadenceAction: vi.fn(),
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
function read(consents: { matching: boolean; mail: boolean }): MatchSetupData {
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
      backgroundMatchNotificationsEnabled: consents.matching,
      notificationMailConsentEnabled: consents.mail,
      topMatchMailEnabled: true,
      matchSummaryMailEnabled: true,
      digestCadence: "Weekly",
      followedCompanyNotificationsEnabled: false,
      criterionAdMailConsentEnabled: false,
    }),
    resumeStep: 0,
  };
}

const NEITHER = { matching: false, mail: false };

beforeEach(() => {
  calls.length = 0;
  refuse.clear();
});

describe("MatchSetupLauncher — a consent withdrawn in another tab while the guide is open", () => {
  it.each([
    { untouched: "matching", opened: { matching: true, mail: false }, granted: "mail", control: "Få e-postnotiser" },
    { untouched: "mail", opened: { matching: false, mail: true }, granted: "matching", control: "Bevaka nya annonser åt mig" },
  ])("never grants $untouched again from the open guide", async ({ opened, granted, control }) => {
    const user = userEvent.setup();
    const view = render(<MatchSetupLauncher request="resume" data={read(opened)} />);
    const rail = (label: string) => screen.getByRole("button", { name: new RegExp(`^${label}`) });

    await user.click(rail("Bevakning och e-post"));
    await user.click(screen.getByRole("switch", { name: control }));
    await user.click(rail("Granska"));
    refuse.add(granted);
    await user.click(screen.getByRole("button", { name: "Spara dina val" }));
    await screen.findByRole("alert");
    expect(calls).toEqual(["preferences", `${granted} true`]);

    // The untouched consent is withdrawn on Mina sidor in another tab, and this save's
    // revalidation brings that read to the open guide.
    view.rerender(<MatchSetupLauncher request="resume" data={read(NEITHER)} />);
    calls.length = 0;
    refuse.clear();
    await user.click(screen.getByRole("button", { name: "Spara dina val" }));
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls).toEqual([`${granted} true`]);
  });
});
