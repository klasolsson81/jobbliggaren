import { describe, it, expect, vi, beforeEach } from "vitest";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ComponentProps } from "react";
import type { ActionResult } from "@/lib/actions/_action-result";
import type { NoticeSettings } from "@/lib/onboarding/welcome-notices";
import type { TaxonomyOccupationField } from "@/lib/dto/taxonomy";

/**
 * #2404 / ADR 0198 — the welcome guide's Notiser step: the consent switch and its bound text, the
 * draft that only "Spara matchning" writes, the order of the writes and where they stop, the lock
 * while they run, the Granska mirror, the alert for a partial save, and the Done links.
 *
 * Its own file because it mocks the step's five server actions with a shared call log, which the
 * other two suites do not need.
 */

const { calls, prefsMock, noticeMocks, countMock } = vi.hoisted(() => {
  const calls: string[] = [];
  const logged = (name: string) =>
    vi.fn(async (input: unknown): Promise<{ success: true } | { success: false; error: string }> => {
      calls.push(`${name} ${JSON.stringify(input)}`);
      return { success: true };
    });
  return {
    calls,
    prefsMock: logged("preferences"),
    noticeMocks: {
      updateNotificationConsentAction: logged("consent"),
      updateNotificationMailAction: logged("mail"),
      updateTopMatchMailAction: logged("topMatch"),
      updateMatchSummaryMailAction: logged("summary"),
      updateDigestCadenceAction: logged("cadence"),
    },
    countMock: vi.fn(),
  };
});
vi.mock("@/lib/actions/match-preferences", () => ({
  updateMatchPreferencesAction: prefsMock,
  suggestOccupationsFromCvAction: vi.fn(async () => ({ kind: "noCv" })),
  suggestOccupationsFromParsedResumeAction: vi.fn(async () => ({ kind: "noCv" })),
  searchSkillsAction: vi.fn(async () => ({ success: true, options: [] })),
  suggestSkillsFromParsedResumeAction: vi.fn(async () => ({ kind: "noCv" })),
}));
vi.mock("@/lib/actions/me", () => noticeMocks);
vi.mock("@/lib/hooks/use-draft-match-count", () => ({
  useDraftMatchCount: () => countMock(),
}));
vi.mock("next/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), refresh: vi.fn(), prefetch: vi.fn(), back: vi.fn() }),
  useSearchParams: () => new URLSearchParams(),
  usePathname: () => "/",
}));

import { MatchSetupRailModal } from "./match-setup-rail-modal";

/** Row 7 of ADR 0144 D4, as `legally-bound-copy.test.ts` pins it. */
const ROW_7_SV =
  "Slår du på det samtycker du till att vi matchar nya annonser mot din profil och mejlar dig toppmatchningar direkt och starka i en sammanfattning. Bra matchningar visas bara i appen. Du kan stänga av det när som helst.";
const ROW_8_START = "Nya annonser från företag du följer visas alltid i appen.";

/** A new user as the backend projects one: no consent, every pause at its default "on". */
const NEW_USER: NoticeSettings = {
  matchConsent: false,
  mail: true,
  topMatchMail: true,
  summaryMail: true,
  cadence: "Weekly",
};

const occupationFields: ReadonlyArray<TaxonomyOccupationField> = [
  {
    conceptId: "field_data",
    label: "Data/IT",
    occupationGroups: [{ conceptId: "grp_backend", label: "Backendutvecklare" }],
  },
];

type Props = ComponentProps<typeof MatchSetupRailModal>;

function props(overrides: Partial<Props> = {}): Props {
  return {
    open: true,
    onOpenChange: vi.fn(),
    occupationFields,
    regions: [],
    employmentTypes: [],
    persistedOccupationGroups: ["grp_backend"],
    persistedRegions: [],
    persistedMunicipalities: [],
    persistedRemote: false,
    persistedEmploymentTypes: [],
    persistedSkills: [],
    persistedOccupationExperience: [],
    importCvHref: "/cv/importera",
    persistedNotices: { settings: NEW_USER, followMailConsent: false },
    onLeave: vi.fn(),
    ...overrides,
  };
}

function renderModal(overrides: Partial<Props> = {}) {
  const all = props(overrides);
  const view = render(<MatchSetupRailModal {...all} />);
  return { ...view, props: all };
}

function railItem(label: string): HTMLElement {
  const item = screen
    .getAllByRole("button")
    .find((b) => b.classList.contains("jp-wizard__railitem") && b.textContent?.includes(label));
  if (!item) throw new Error(`no rail item ${label}`);
  return item;
}

const consentSwitch = () => screen.getByRole("switch", { name: "Matcha nya annonser åt mig" });
const mailSwitch = () => screen.queryByRole("switch", { name: "Få e-postnotiser" });
const topSwitch = () => screen.queryByRole("switch", { name: "Toppmatchningar via e-post" });
const summarySwitch = () => screen.queryByRole("switch", { name: "Sammanfattning via e-post" });
const cadenceGroup = () => screen.queryByRole("radiogroup", { name: "Hur ofta" });
const saveButton = () => screen.getByRole("button", { name: /^(Spara matchning|Sparar…)$/ });

async function save(user: ReturnType<typeof userEvent.setup>) {
  await user.click(railItem("Granska"));
  await user.click(saveButton());
}

function noticeChips(): string[] {
  const group = screen.getByRole("region", { name: "NOTISER" });
  return within(group)
    .getAllByRole("listitem")
    .map((item) => item.textContent ?? "");
}

beforeEach(() => {
  calls.length = 0;
  prefsMock.mockClear();
  for (const mock of Object.values(noticeMocks)) mock.mockClear();
  countMock.mockReturnValue({ count: 42, loading: false });
});

describe("Notiser — the step", () => {
  it("sits sixth of seven, before Granska, with no intro", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    expect(screen.getByRole("heading", { name: "Notiser" })).toBeInTheDocument();
    expect(screen.getByText(/STEG 6 AV 7/)).toBeInTheDocument();
    expect(screen.getByRole("dialog")).not.toHaveAttribute("aria-describedby");
    await user.click(screen.getByRole("button", { name: "Nästa" }));
    expect(screen.getByRole("heading", { name: "Granska och spara" })).toBeInTheDocument();
  });

  it("starts the consent off for a new user and shows nothing else until it is on", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    expect(consentSwitch()).toHaveAttribute("aria-checked", "false");
    expect(mailSwitch()).toBeNull();
    expect(topSwitch()).toBeNull();
    expect(cadenceGroup()).toBeNull();
    expect(screen.queryByText(ROW_8_START, { exact: false })).toBeNull();
  });

  it("describes the consent switch with row 7, word for word, off and on", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    expect(consentSwitch()).toHaveAccessibleDescription(ROW_7_SV);
    await user.click(consentSwitch());
    expect(consentSwitch()).toHaveAttribute("aria-checked", "true");
    expect(consentSwitch()).toHaveAccessibleDescription(ROW_7_SV);
  });

  it("shows the master off once the consent is on, and the types with their saved values when the master is on", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    expect(mailSwitch()).toHaveAttribute("aria-checked", "false");
    expect(topSwitch()).toBeNull();
    await user.click(mailSwitch()!);
    expect(topSwitch()).toHaveAttribute("aria-checked", "true");
    expect(summarySwitch()).toHaveAttribute("aria-checked", "true");
    expect(within(cadenceGroup()!).getByRole("radio", { name: "Veckovis" })).toHaveAttribute(
      "aria-checked",
      "true",
    );
    await user.click(summarySwitch()!);
    expect(cadenceGroup()).toBeNull();
    // Switching the master on never switched the consent: it was already on, by its own switch.
    expect(consentSwitch()).toHaveAttribute("aria-checked", "true");
  });

  it("keeps focus on the switch that hid other rows", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await user.click(mailSwitch()!);
    await user.click(consentSwitch());
    expect(mailSwitch()).toBeNull();
    expect(consentSwitch()).toHaveFocus();
  });

  it("names its state in the rail: not filled in, off, on without and with e-mail", async () => {
    const user = userEvent.setup();
    renderModal();
    expect(railItem("Notiser")).toHaveTextContent("Ej ifyllt");
    await user.click(railItem("Granska"));
    expect(railItem("Notiser")).toHaveTextContent("Av");
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    expect(railItem("Notiser")).toHaveTextContent("På, utan e-post");
    await user.click(mailSwitch()!);
    expect(railItem("Notiser")).toHaveTextContent("På, med e-post");
  });
});

describe("Notiser — what a save writes", () => {
  it("writes nothing from the step when it was never touched", async () => {
    const user = userEvent.setup();
    renderModal();
    await save(user);
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls).toHaveLength(1);
    expect(calls[0]).toMatch(/^preferences /);
  });

  it("writes nothing at all when the guide is closed after the consent was switched on", async () => {
    const user = userEvent.setup();
    const { props: given } = renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await user.keyboard("{Escape}");
    expect(given.onOpenChange).toHaveBeenCalledWith(false);
    expect(calls).toEqual([]);
  });

  it("writes nothing for a consent switched on and off again, and Hoppa över keeps the draft", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await user.click(consentSwitch());
    await user.click(screen.getByRole("button", { name: "Hoppa över det här steget" }));
    await user.click(saveButton());
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls).toHaveLength(1);
  });

  it("writes the preferences, the master the step showed, and the consent last", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await save(user);
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls.slice(1)).toEqual(['mail {"enabled":false}', 'consent {"enabled":true}']);
    expect(calls[0]).toMatch(/^preferences /);
  });

  it("writes in the order pauses → cadence → consent", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await user.click(mailSwitch()!);
    await user.click(topSwitch()!);
    await user.click(within(cadenceGroup()!).getByRole("radio", { name: "Dagligen" }));
    await save(user);
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls.slice(1)).toEqual([
      'topMatch {"enabled":false}',
      'cadence {"cadence":"Daily"}',
      'consent {"enabled":true}',
    ]);
  });

  it("never calls the consent action from the master or the type switches", async () => {
    const user = userEvent.setup();
    renderModal({
      persistedNotices: { settings: { ...NEW_USER, matchConsent: true }, followMailConsent: false },
    });
    await user.click(railItem("Notiser"));
    await user.click(mailSwitch()!);
    await user.click(mailSwitch()!);
    await user.click(topSwitch()!);
    await user.click(summarySwitch()!);
    await save(user);
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(noticeMocks.updateNotificationConsentAction).not.toHaveBeenCalled();
    expect(calls.slice(1)).toEqual(['topMatch {"enabled":false}', 'summary {"enabled":false}']);
  });

  it("writes no consent for a consenting user who resumes the guide and leaves the switch alone", async () => {
    const user = userEvent.setup();
    renderModal({
      initialStep: 1,
      persistedNotices: { settings: { ...NEW_USER, matchConsent: true }, followMailConsent: false },
    });
    await user.click(railItem("Notiser"));
    expect(consentSwitch()).toHaveAttribute("aria-checked", "true");
    expect(mailSwitch()).toHaveAttribute("aria-checked", "true");
    await save(user);
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls).toHaveLength(1);
  });

  it("shows the saved master when row 8 is on, and never writes it while it is untouched", async () => {
    const user = userEvent.setup();
    renderModal({ persistedNotices: { settings: NEW_USER, followMailConsent: true } });
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    expect(mailSwitch()).toHaveAttribute("aria-checked", "true");
    await save(user);
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls.slice(1)).toEqual(['consent {"enabled":true}']);
    expect(noticeMocks.updateNotificationMailAction).not.toHaveBeenCalled();
  });

  it("diffs against the snapshot read at opening, never a later read", async () => {
    const user = userEvent.setup();
    const consenting = { settings: { ...NEW_USER, matchConsent: true }, followMailConsent: false };
    const view = renderModal({ persistedNotices: consenting });
    // Another tab withdrew the consent, and a revalidated read reaches the open guide.
    view.rerender(
      <MatchSetupRailModal
        {...props({ persistedNotices: { settings: NEW_USER, followMailConsent: false } })}
      />,
    );
    await save(user);
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(noticeMocks.updateNotificationConsentAction).not.toHaveBeenCalled();
  });

  it("runs no notice write after a refused preferences write", async () => {
    const user = userEvent.setup();
    prefsMock.mockResolvedValueOnce({ success: false, error: "Önskemålen kunde inte sparas." });
    renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await save(user);
    expect(await screen.findByRole("alert")).toHaveTextContent("Önskemålen kunde inte sparas.");
    for (const mock of Object.values(noticeMocks)) expect(mock).not.toHaveBeenCalled();
  });
});

describe("Notiser — a refused notice write", () => {
  const REFUSAL = "För många försök. Vänta en stund och försök igen.";

  function refuseCadenceOnce() {
    noticeMocks.updateDigestCadenceAction.mockImplementationOnce(async (input: unknown) => {
      calls.push(`cadence ${JSON.stringify(input)}`);
      return { success: false, error: REFUSAL };
    });
  }

  async function chooseTopOffDailyAndConsent(user: ReturnType<typeof userEvent.setup>) {
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await user.click(mailSwitch()!);
    await user.click(topSwitch()!);
    await user.click(within(cadenceGroup()!).getByRole("radio", { name: "Dagligen" }));
  }

  it("stops before the consent, stays on Granska and says what is saved, why, and where", async () => {
    const user = userEvent.setup();
    refuseCadenceOnce();
    const { props: given } = renderModal();
    await chooseTopOffDailyAndConsent(user);
    await save(user);

    const alert = await screen.findByRole("alert");
    expect(calls.slice(1)).toEqual(['topMatch {"enabled":false}', 'cadence {"cadence":"Daily"}']);
    expect(noticeMocks.updateNotificationConsentAction).not.toHaveBeenCalled();
    expect(alert).toHaveTextContent(
      `Dina önskemål är sparade, men inte valen under Notiser. ${REFUSAL} Du kan också göra valen under Notiser på Mina sidor.`,
    );
    expect(alert).not.toHaveTextContent("Matchningen är sparad");
    const link = within(alert).getByRole("link", { name: "Notiser på Mina sidor" });
    expect(link).toHaveAttribute("href", "/mina-sidor/notiser");
    expect(screen.getByRole("heading", { name: "Granska och spara" })).toBeInTheDocument();
    expect(railItem("Granska")).toHaveTextContent("Återstår");
    expect(saveButton()).toHaveFocus();
    await waitFor(() => expect(saveButton()).not.toHaveAttribute("aria-disabled"));

    await user.click(link);
    expect(given.onLeave).toHaveBeenCalledWith("/mina-sidor/notiser");
  });

  it("retries only what was not confirmed, and never resends unchanged preferences", async () => {
    const user = userEvent.setup();
    refuseCadenceOnce();
    renderModal();
    await chooseTopOffDailyAndConsent(user);
    await save(user);
    await screen.findByRole("alert");
    calls.length = 0;

    await user.click(saveButton());
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(prefsMock).toHaveBeenCalledTimes(1);
    expect(calls).toEqual(['cadence {"cadence":"Daily"}', 'consent {"enabled":true}']);
  });

  it("tells a user whose withdrawal was refused where withdrawal works", async () => {
    const user = userEvent.setup();
    noticeMocks.updateNotificationConsentAction.mockResolvedValueOnce({
      success: false,
      error: "Ändringen kunde inte sparas. Försök igen.",
    });
    renderModal({
      persistedNotices: { settings: { ...NEW_USER, matchConsent: true }, followMailConsent: false },
    });
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Ändringen kunde inte sparas. Försök igen.");
    expect(within(alert).getByRole("link", { name: "Notiser på Mina sidor" })).toHaveAttribute(
      "href",
      "/mina-sidor/notiser",
    );
  });
});

describe("Notiser — the lock while the save runs", () => {
  it("ignores closing and navigation, keeps focus on the busy primary button, and still reaches Done", async () => {
    const user = userEvent.setup();
    let release: (result: ActionResult) => void = () => undefined;
    prefsMock.mockImplementationOnce((input: unknown) => {
      calls.push(`preferences ${JSON.stringify(input)}`);
      return new Promise<ActionResult>((resolve) => (release = resolve));
    });
    const { props: given } = renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await save(user);

    const busy = screen.getByRole("button", { name: "Sparar…" });
    expect(busy).toHaveAttribute("aria-disabled", "true");
    expect(busy).not.toBeDisabled();
    expect(busy).toHaveFocus();

    await user.keyboard("{Escape}");
    await user.click(railItem("Yrken"));
    await user.click(screen.getByRole("button", { name: "Tillbaka" }));
    await user.click(screen.getAllByRole("button", { name: "Ändra" })[0]!);
    for (const close of screen.getAllByRole("button", { name: "Stäng" })) await user.click(close);
    expect(given.onOpenChange).not.toHaveBeenCalled();
    expect(screen.getByRole("heading", { name: "Granska och spara" })).toBeInTheDocument();
    expect(railItem("Yrken")).toHaveAttribute("aria-disabled", "true");

    await act(async () => release({ success: true }));
    await screen.findByRole("heading", { name: "Dina val är sparade" });
    expect(calls.slice(1)).toEqual(['mail {"enabled":false}', 'consent {"enabled":true}']);
  });
});

describe("Notiser — the Granska mirror", () => {
  it("shows the consent alone while it is off", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Granska"));
    expect(noticeChips()).toEqual(["Matcha nya annonser åt mig: Av"]);
  });

  it("shows one chip per control the step shows, in its order", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem("Notiser"));
    await user.click(consentSwitch());
    await user.click(railItem("Granska"));
    expect(noticeChips()).toEqual(["Matcha nya annonser åt mig: På", "Få e-postnotiser: Av"]);

    await user.click(railItem("Notiser"));
    await user.click(mailSwitch()!);
    await user.click(railItem("Granska"));
    expect(noticeChips()).toEqual([
      "Matcha nya annonser åt mig: På",
      "Få e-postnotiser: På",
      "Toppmatchningar via e-post: På",
      "Sammanfattning via e-post: På",
      "Hur ofta: Veckovis",
    ]);

    await user.click(screen.getAllByRole("button", { name: "Ändra" })[4]!);
    await user.click(summarySwitch()!);
    await user.click(screen.getByRole("button", { name: "Nästa" }));
    expect(noticeChips()).toEqual([
      "Matcha nya annonser åt mig: På",
      "Få e-postnotiser: På",
      "Toppmatchningar via e-post: På",
      "Sammanfattning via e-post: Av",
    ]);
  });
});

describe("Notiser — Done", () => {
  async function reachDone(user: ReturnType<typeof userEvent.setup>) {
    await save(user);
    await screen.findByRole("heading", { name: "Dina val är sparade" });
  }

  it("names both places the choices are changed, each a link", async () => {
    const user = userEvent.setup();
    renderModal();
    await reachDone(user);
    expect(screen.getByRole("dialog")).toHaveAccessibleDescription(
      "Nya matchningar dyker upp under Jobb och räknas på Översikt. Du ändrar dina val när som helst under Matchning och Notiser på Mina sidor.",
    );
    expect(screen.getByRole("link", { name: "Matchning" })).toHaveAttribute("href", "/mina-sidor");
    expect(screen.getByRole("link", { name: "Notiser" })).toHaveAttribute(
      "href",
      "/mina-sidor/notiser",
    );
  });

  it("leaves through onLeave on an ordinary click, and never on a modifier click", async () => {
    const user = userEvent.setup();
    const { props: given } = renderModal();
    await reachDone(user);
    fireEvent.click(screen.getByRole("link", { name: "Notiser" }), { ctrlKey: true });
    expect(given.onLeave).not.toHaveBeenCalled();
    await user.click(screen.getByRole("link", { name: "Matchning" }));
    expect(given.onLeave).toHaveBeenCalledWith("/mina-sidor");
    expect(given.onOpenChange).not.toHaveBeenCalled();
  });
});
