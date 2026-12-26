import { describe, it, expect, vi, beforeEach } from "vitest";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ComponentProps } from "react";
import { UnrecognizedActionError } from "next/dist/client/components/unrecognized-action-error";
import enMessages from "../../../messages/en";
import svMessages from "../../../messages/sv";
import type { ActionResult } from "@/lib/actions/_action-result";
import type { TaxonomyOccupationField } from "@/lib/dto/taxonomy";
import { persistedNoticesFromProfile } from "@/lib/onboarding/welcome-notices";
import { reloadDocument } from "@/lib/stale-build/reload-document";

/**
 * #2404 / ADR 0204 — the welcome guide's matching and e-mail step: two consents with their bound
 * texts, the draft that only "Spara dina val" writes, the order of the writes and what stops them,
 * the lock while they run, the Granska mirror, the alert, and the links out.
 *
 * Its own file because it mocks the step's server actions with a shared call log, which the other
 * two suites do not need.
 */

const { calls, prefsMock, noticeMocks, countMock } = vi.hoisted(() => {
  const calls: string[] = [];
  const logged = (name: string) =>
    vi.fn(async (input: unknown): Promise<{ success: true } | { success: false; error: string }> => {
      calls.push(name === "preferences" ? name : `${name} ${JSON.stringify(Object.values(input as object)[0])}`);
      return { success: true };
    });
  return {
    calls,
    prefsMock: logged("preferences"),
    noticeMocks: {
      updateNotificationConsentAction: logged("matching"),
      updateNotificationMailConsentAction: logged("mail"),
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
vi.mock("@/lib/stale-build/reload-document", () => ({ reloadDocument: vi.fn() }));
vi.mock("next/navigation", async (importOriginal) => ({
  ...(await importOriginal<typeof import("next/navigation")>()),
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), refresh: vi.fn(), prefetch: vi.fn(), back: vi.fn() }),
  useSearchParams: () => new URLSearchParams(),
  usePathname: () => "/",
}));

import { MatchSetupRailModal } from "./match-setup-rail-modal";

/** Rows 7 and 21 of ADR 0144 D4, as `legally-bound-copy.test.ts` pins them. */
const ROW_7_SV =
  "Slår du på det samtycker du till att vi matchar nya annonser mot din profil, sparar dem som passar i listan Mina matchningar och visar dem under Notiser. Du kan stänga av det när som helst, och då raderas listan direkt. Antalet matchande annonser på Översikt påverkas inte.";
const ROW_21_SV =
  "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och starka och bra matchningar i en rapport, som också visar hur många bra matchningar och toppmatchningar du har fått, när bevakningen av nya annonser är på. Det gäller också nya annonser från företag du följer och från dina branschbevakningar om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst.";
const CHANGE_ELSEWHERE =
  "Du ändrar dina val när som helst under Matchning och E-postnotiser på Mina sidor.";
const TOO_MANY = "För många försök. Vänta en stund och försök igen.";
const SAVE_FAILED = "Ändringen kunde inte sparas. Försök igen.";
const NETWORK = "Kunde inte nå servern. Kontrollera din nätverksanslutning.";
const CADENCE_HINT =
  "Gäller rapporten, inte toppmatchningar. Finns det något nytt kommer den varje natt eller natten till måndag.";

type Profile = Parameters<typeof persistedNoticesFromProfile>[0];

/**
 * A new user as the backend projects one. Every other profile here is one its user has set on
 * Mina sidor before opening the guide.
 */
const NEW_USER: Profile = {
  backgroundMatchNotificationsEnabled: false,
  notificationMailConsentEnabled: false,
  topMatchMailEnabled: true,
  matchSummaryMailEnabled: true,
  digestCadence: "Weekly",
  followedCompanyNotificationsEnabled: false,
  criterionAdMailConsentEnabled: false,
};
const M_ON: Partial<Profile> = { backgroundMatchNotificationsEnabled: true };
const E_ON: Partial<Profile> = { notificationMailConsentEnabled: true };
const BOTH_ON: Partial<Profile> = { ...M_ON, ...E_ON };

const occupationFields: ReadonlyArray<TaxonomyOccupationField> = [
  {
    conceptId: "field_data",
    label: "Data/IT",
    occupationGroups: [{ conceptId: "grp_backend", label: "Backendutvecklare" }],
  },
];

type Props = ComponentProps<typeof MatchSetupRailModal>;
type User = ReturnType<typeof userEvent.setup>;

function renderModal(profile: Partial<Profile> = {}) {
  const given = {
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
    cvProposalSource: null,
    persistedNotices: persistedNoticesFromProfile({ ...NEW_USER, ...profile }),
    onLeave: vi.fn(),
  } satisfies Props;
  render(<MatchSetupRailModal {...given} />);
  return given;
}

const STEP = "Bevakning och e-post";

function railItem(label: string): HTMLElement {
  const item = screen
    .getAllByRole("button")
    .find((b) => b.classList.contains("jp-wizard__railitem") && b.textContent?.includes(label));
  if (!item) throw new Error(`no rail item ${label}`);
  return item;
}

const matchingSwitch = () => screen.getByRole("switch", { name: "Bevaka nya annonser åt mig" });
const mailSwitch = () => screen.getByRole("switch", { name: "Få e-postnotiser" });
const topSwitch = () => screen.getByRole("switch", { name: "Toppmatchningar via e-post" });
const summarySwitch = () => screen.getByRole("switch", { name: "Matchningar i rapporten" });
const cadenceGroup = () => screen.queryByRole("radiogroup", { name: "Hur ofta" });
const daily = () => within(cadenceGroup()!).getByRole("radio", { name: "Dagligen" });
const saveButton = () => screen.getByRole("button", { name: /^(Spara dina val|Sparar…)$/ });
const isOn = (control: HTMLElement) => control.getAttribute("aria-checked") === "true";

/** Opens the step and presses each control in turn. A control is looked up when it is pressed. */
async function choose(user: User, ...controls: ReadonlyArray<() => HTMLElement>) {
  await user.click(railItem(STEP));
  for (const control of controls) await user.click(control());
}

async function save(user: User) {
  await user.click(railItem("Granska"));
  await user.click(saveButton());
}

const done = () => screen.findByRole("heading", { name: "Dina val är sparade" });

function noticeChips(): string[] {
  const group = screen.getByRole("region", { name: "BEVAKNING OCH E-POST" });
  return within(group)
    .getAllByRole("listitem")
    .map((item) => item.textContent ?? "");
}

type NoticeMock = (typeof noticeMocks)[keyof typeof noticeMocks];

/** The action answers with a refusal, once, and the attempt is still in the log. */
function refuseOnce(mock: NoticeMock, error: string) {
  const accept = mock.getMockImplementation()!;
  mock.mockImplementationOnce(async (input: unknown) => {
    await accept(input);
    return { success: false, error };
  });
}

/** The action never answers: the request failed on its way. */
function throwOnce(mock: NoticeMock, cause: Error) {
  const accept = mock.getMockImplementation()!;
  mock.mockImplementationOnce(async (input: unknown) => {
    await accept(input);
    throw cause;
  });
}

function linkNames(within_: HTMLElement): string[] {
  return within(within_)
    .queryAllByRole("link")
    .map((link) => `${link.textContent} ${link.getAttribute("href")}`);
}
const BOTH_PAGES = ["Matchning /mina-sidor", "E-postnotiser /mina-sidor/notiser"];

beforeEach(() => {
  calls.length = 0;
  prefsMock.mockClear();
  for (const mock of Object.values(noticeMocks)) mock.mockClear();
  vi.mocked(reloadDocument).mockClear();
  sessionStorage.clear();
  countMock.mockReturnValue({ count: 42, loading: false });
});

describe("Bevakning och e-post — the step", () => {
  it("sits sixth of seven, before Granska, with no intro", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem(STEP));
    expect(screen.getByRole("heading", { name: STEP })).toBeInTheDocument();
    expect(screen.getByText(/STEG 6 AV 7/)).toBeInTheDocument();
    expect(screen.getByRole("dialog")).not.toHaveAttribute("aria-describedby");
    await user.click(screen.getByRole("button", { name: "Nästa" }));
    expect(screen.getByRole("heading", { name: "Granska och spara" })).toBeInTheDocument();
  });

  it("shows a new user both consents, both off, and nothing else", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem(STEP));
    expect(screen.getAllByRole("switch")).toEqual([matchingSwitch(), mailSwitch()]);
    expect(isOn(matchingSwitch())).toBe(false);
    expect(isOn(mailSwitch())).toBe(false);
    expect(cadenceGroup()).toBeNull();
  });

  it.each([
    ["matching", matchingSwitch, mailSwitch],
    ["e-mail", mailSwitch, matchingSwitch],
  ] as const)(
    "switching %s on or off never moves the other consent, and focus stays on the switch",
    async (_name, pressed, other) => {
      const user = userEvent.setup();
      renderModal();
      await choose(user, pressed);
      expect(isOn(pressed())).toBe(true);
      expect(isOn(other())).toBe(false);
      expect(screen.getAllByRole("switch")).toHaveLength(2);

      await user.click(other());
      expect(isOn(topSwitch())).toBe(true);
      expect(isOn(summarySwitch())).toBe(true);
      expect(cadenceGroup()).toBeInTheDocument();

      await user.click(pressed());
      expect(isOn(pressed())).toBe(false);
      expect(isOn(other())).toBe(true);
      expect(screen.getAllByRole("switch")).toHaveLength(2);
      expect(cadenceGroup()).toBeNull();
      expect(pressed()).toHaveFocus();
    },
  );

  it.each([
    ["both off", {}],
    ["matching on", M_ON],
    ["e-mail on", E_ON],
    ["both on", BOTH_ON],
  ] as const)("describes each consent with its whole bound text (%s)", async (_name, profile) => {
    const user = userEvent.setup();
    renderModal(profile);
    await user.click(railItem(STEP));
    expect(matchingSwitch()).toHaveAccessibleDescription(ROW_7_SV);
    expect(mailSwitch()).toHaveAccessibleDescription(ROW_21_SV);
  });

  it("hides the cadence while the summary is off", async () => {
    const user = userEvent.setup();
    renderModal(BOTH_ON);
    await choose(user, summarySwitch);
    expect(cadenceGroup()).toBeNull();
    expect(summarySwitch()).toHaveFocus();
  });

  it("says the cadence also paces the followed companies' mail only when that mail is on", async () => {
    const user = userEvent.setup();
    renderModal({ ...M_ON, followedCompanyNotificationsEnabled: true });
    await user.click(railItem(STEP));
    expect(screen.queryByText(CADENCE_HINT)).toBeNull();
    await user.click(mailSwitch());
    expect(cadenceGroup()).toHaveAccessibleDescription(CADENCE_HINT);
    await user.click(summarySwitch());
    expect(screen.queryByText(CADENCE_HINT)).toBeNull();
  });

  it("shows no such hint to a user without that mail", async () => {
    const user = userEvent.setup();
    renderModal(BOTH_ON);
    await user.click(railItem(STEP));
    expect(cadenceGroup()).toBeInTheDocument();
    expect(cadenceGroup()).not.toHaveAttribute("aria-describedby");
    expect(screen.queryByText(CADENCE_HINT)).toBeNull();
  });
});

describe("Bevakning och e-post — the rail and Granska mirror the step", () => {
  const M = "Bevaka nya annonser åt mig";
  const E = "Få e-postnotiser";
  const TYPES = ["Toppmatchningar via e-post", "Matchningar i rapporten"] as const;

  it.each([
    { profile: {}, meta: "Båda av", chips: [`${M}: Av`, `${E}: Av`] },
    { profile: M_ON, meta: "Bevakning på", chips: [`${M}: På`, `${E}: Av`] },
    { profile: E_ON, meta: "E-post på", chips: [`${M}: Av`, `${E}: På`] },
    {
      profile: BOTH_ON,
      meta: "Båda på",
      chips: [`${M}: På`, `${E}: På`, `${TYPES[0]}: På`, `${TYPES[1]}: På`, "Hur ofta: Veckovis"],
    },
    {
      profile: { ...BOTH_ON, topMatchMailEnabled: false, matchSummaryMailEnabled: false },
      meta: "Båda på",
      chips: [`${M}: På`, `${E}: På`, `${TYPES[0]}: Av`, `${TYPES[1]}: Av`],
    },
  ])("$meta: $chips", async ({ profile, meta, chips }) => {
    const user = userEvent.setup();
    renderModal(profile);
    await user.click(railItem("Granska"));
    expect(railItem(STEP)).toHaveTextContent(`${STEP}${meta}`);
    expect(noticeChips()).toEqual(chips);
    await save(user);
    expect(await done()).toBeInTheDocument();
    expect(screen.getByRole("dialog")).toHaveAccessibleDescription(
      `Annonser som matchar visas under Jobb och räknas på Översikt. ${CHANGE_ELSEWHERE}`,
    );
  });

  it("calls the step not filled in only until the user has passed it", async () => {
    const user = userEvent.setup();
    renderModal();
    expect(railItem(STEP)).toHaveTextContent("Ej ifyllt");
    await user.click(railItem("Granska"));
    expect(railItem(STEP)).toHaveTextContent("Båda av");
  });

  it("opens every step at its top, however far down the last one was scrolled", async () => {
    const user = userEvent.setup();
    renderModal(BOTH_ON);
    const body = () => document.querySelector<HTMLElement>(".jp-wizard__body")!;
    await user.click(railItem("Granska"));
    body().scrollTop = 134;
    await user.click(railItem(STEP));
    expect(body().scrollTop).toBe(0);
  });

  it("follows a change made through Ändra", async () => {
    const user = userEvent.setup();
    renderModal(BOTH_ON);
    await user.click(railItem("Granska"));
    const group = screen.getByRole("region", { name: "BEVAKNING OCH E-POST" });
    await user.click(within(group).getByRole("button", { name: /Ändra/ }));
    await user.click(daily());
    await user.click(screen.getByRole("button", { name: "Nästa" }));
    expect(noticeChips().at(-1)).toBe("Hur ofta: Dagligen");
  });
});

describe("Bevakning och e-post — what a save writes", () => {
  it.each([
    ["a new user", {}],
    ["a user with both on", BOTH_ON],
  ] as const)("writes nothing from the step for %s who leaves it alone", async (_name, profile) => {
    const user = userEvent.setup();
    renderModal(profile);
    await user.click(railItem(STEP));
    await save(user);
    await done();
    expect(calls).toEqual(["preferences"]);
  });

  it.each([
    ["on", {}],
    ["off", BOTH_ON],
  ] as const)("writes nothing at all when the guide is closed after both went %s", async (_to, profile) => {
    const user = userEvent.setup();
    const given = renderModal(profile);
    await choose(user, matchingSwitch, mailSwitch);
    await user.keyboard("{Escape}");
    expect(given.onOpenChange).toHaveBeenLastCalledWith(false);
    await user.click(screen.getByRole("button", { name: "Stäng" }));
    await user.click(railItem("Start"));
    await user.click(screen.getByRole("button", { name: "Gör det senare" }));
    expect(given.onOpenChange).toHaveBeenCalledTimes(3);
    expect(calls).toEqual([]);
  });

  it("writes nothing for a consent switched on and off again, and Hoppa över keeps the draft", async () => {
    const user = userEvent.setup();
    renderModal();
    await choose(user, matchingSwitch, matchingSwitch, mailSwitch);
    await user.click(screen.getByRole("button", { name: "Hoppa över det här steget" }));
    await user.click(saveButton());
    await done();
    expect(calls).toEqual(["preferences", "mail true"]);
  });

  it("writes only the matching consent for a user with e-mail on who switches matching on", async () => {
    const user = userEvent.setup();
    renderModal(E_ON);
    await choose(user, matchingSwitch);
    await save(user);
    await done();
    expect(calls).toEqual(["preferences", "matching true"]);
  });

  it.each([
    {
      name: "both granted, with a type and the cadence changed",
      profile: {},
      controls: [matchingSwitch, mailSwitch, topSwitch, daily],
      expected: ["preferences", "topMatch false", "cadence \"Daily\"", "matching true", "mail true"],
    },
    {
      name: "matching withdrawn and e-mail granted",
      profile: M_ON,
      controls: [matchingSwitch, mailSwitch],
      expected: ["matching false", "preferences", "mail true"],
    },
    {
      name: "e-mail withdrawn and matching granted",
      profile: E_ON,
      controls: [mailSwitch, matchingSwitch],
      expected: ["mail false", "preferences", "matching true"],
    },
    {
      name: "both withdrawn",
      profile: BOTH_ON,
      controls: [mailSwitch, matchingSwitch],
      expected: ["matching false", "mail false", "preferences"],
    },
    {
      name: "only the types changed, so neither consent is written",
      profile: BOTH_ON,
      controls: [topSwitch, summarySwitch],
      expected: ["preferences", "topMatch false", "summary false"],
    },
  ])("$name: $expected", async ({ profile, controls, expected }) => {
    const user = userEvent.setup();
    renderModal(profile);
    await choose(user, ...controls);
    await save(user);
    await done();
    expect(calls).toEqual(expected);
  });
});

// #1665: the backend decides from the version whether a yes covers the good matches in the report.
it.each([
  ["on", {}, true],
  ["off", E_ON, false],
] as const)("sends the version of the text the guide showed when e-mail is turned %s", async (_direction, profile, enabled) => {
  const user = userEvent.setup();
  renderModal(profile);
  await choose(user, mailSwitch);
  await save(user);

  await waitFor(() =>
    expect(noticeMocks.updateNotificationMailConsentAction.mock.calls).toStrictEqual([
      [{ enabled, textVersion: svMessages.settings.notificationMailConsent.textVersion }],
    ]),
  );
});

describe("Bevakning och e-post — a save that is not confirmed whole", () => {
  it.each([
    ["matching withdrawn, e-mail granted", M_ON, noticeMocks.updateNotificationConsentAction, "matching false", "dina önskemål, ”Bevaka nya annonser åt mig” och ”Få e-postnotiser”"],
    ["e-mail withdrawn, matching granted", E_ON, noticeMocks.updateNotificationMailConsentAction, "mail false", "dina önskemål, ”Bevaka nya annonser åt mig” och ”Få e-postnotiser”"],
  ] as const)("grants nothing after a refused withdrawal (%s)", async (_name, profile, mock, sent, listed) => {
    const user = userEvent.setup();
    refuseOnce(mock, SAVE_FAILED);
    renderModal(profile);
    await choose(user, matchingSwitch, mailSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual([sent]);
    expect(alert.textContent).toBe(`${SAVE_FAILED} Det här är inte sparat: ${listed}. ${CHANGE_ELSEWHERE}`);
  });

  it.each([
    ["is refused", refuseOnce, SAVE_FAILED],
    ["throws", (mock: NoticeMock) => throwOnce(mock, new TypeError("Failed to fetch")), NETWORK],
  ] as const)("attempts the second withdrawal when the first %s, and names only what is not saved", async (_name, fail, reason) => {
    const user = userEvent.setup();
    fail(noticeMocks.updateNotificationConsentAction, reason);
    renderModal(BOTH_ON);
    await choose(user, matchingSwitch, mailSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["matching false", "mail false"]);
    expect(alert.textContent).toBe(
      `${reason} Det här är inte sparat: dina önskemål och ”Bevaka nya annonser åt mig”. ${CHANGE_ELSEWHERE}`,
    );
    expect(linkNames(alert)).toEqual(BOTH_PAGES);
    expect(reloadDocument).not.toHaveBeenCalled();
  });

  it("refuses the preferences after a withdrawal: the withdrawal is saved, and the alert does not name it", async () => {
    const user = userEvent.setup();
    refuseOnce(prefsMock, TOO_MANY);
    renderModal(M_ON);
    await choose(user, matchingSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["matching false", "preferences"]);
    expect(alert.textContent).toBe(`${TOO_MANY} Det här är inte sparat: dina önskemål.`);
    expect(linkNames(alert)).toEqual([]);
  });

  it("names the grants that were never sent behind refused preferences", async () => {
    const user = userEvent.setup();
    refuseOnce(prefsMock, TOO_MANY);
    renderModal(M_ON);
    await choose(user, matchingSwitch, mailSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["matching false", "preferences"]);
    expect(alert.textContent).toBe(
      `${TOO_MANY} Det här är inte sparat: dina önskemål och ”Få e-postnotiser”. ${CHANGE_ELSEWHERE}`,
    );
    expect(linkNames(alert)).toEqual(BOTH_PAGES);
  });

  it("names e-mail alone when matching was granted and e-mail refused, and stays on Granska", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateNotificationMailConsentAction, TOO_MANY);
    const given = renderModal();
    await choose(user, matchingSwitch, mailSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["preferences", "matching true", "mail true"]);
    expect(alert.textContent).toBe(
      `${TOO_MANY} Det här är inte sparat: ”Få e-postnotiser”. ${CHANGE_ELSEWHERE}`,
    );
    expect(screen.getByRole("heading", { name: "Granska och spara" })).toBeInTheDocument();
    expect(railItem("Granska")).toHaveTextContent("Återstår");
    await waitFor(() => expect(saveButton()).not.toHaveAttribute("aria-disabled"));
    expect(saveButton()).toHaveFocus();

    await user.click(within(alert).getByRole("link", { name: "E-postnotiser" }));
    expect(given.onLeave).toHaveBeenCalledWith("/mina-sidor/notiser");
  });

  it("does not send e-mail when matching is refused, and names both", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateNotificationConsentAction, TOO_MANY);
    renderModal();
    await choose(user, matchingSwitch, mailSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["preferences", "matching true"]);
    expect(alert).toHaveTextContent(
      "Det här är inte sparat: ”Bevaka nya annonser åt mig” och ”Få e-postnotiser”.",
    );
  });

  it("lists everything, in Granska's order, when nothing could be saved", async () => {
    const user = userEvent.setup();
    refuseOnce(prefsMock, TOO_MANY);
    renderModal({ topMatchMailEnabled: false, matchSummaryMailEnabled: false });
    await choose(user, matchingSwitch, mailSwitch, topSwitch, summarySwitch, daily);
    await save(user);
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Det här är inte sparat: dina önskemål, ”Bevaka nya annonser åt mig”, ”Få e-postnotiser”, ”Toppmatchningar via e-post”, ”Matchningar i rapporten” och ”Hur ofta”.",
    );
    expect(calls).toEqual(["preferences"]);
  });

  it("retries only what was not confirmed", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateDigestCadenceAction, TOO_MANY);
    renderModal();
    await choose(user, matchingSwitch, mailSwitch, topSwitch, daily);
    await save(user);
    await screen.findByRole("alert");
    expect(calls).toEqual(["preferences", "topMatch false", 'cadence "Daily"']);
    calls.length = 0;

    await user.click(saveButton());
    await done();
    expect(calls).toEqual(['cadence "Daily"', "matching true", "mail true"]);
  });

  it("clears the alert when the user leaves Granska, and writes a refused consent as off when it is taken back", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateNotificationMailConsentAction, SAVE_FAILED);
    renderModal();
    await choose(user, mailSwitch);
    await save(user);
    await screen.findByRole("alert");
    calls.length = 0;

    await user.click(railItem(STEP));
    expect(screen.queryByRole("alert")).toBeNull();
    await user.click(mailSwitch());
    await user.click(railItem("Granska"));
    expect(screen.queryByRole("alert")).toBeNull();
    expect(railItem("Granska")).toHaveTextContent("Återstår");
    await user.click(saveButton());
    await done();
    expect(calls).toEqual(["mail false"]);
  });
});

// ADR 0148 D8: a page from a previous build. The action never ran, and the reload reads what is saved.
describe("Bevakning och e-post — a save from a stale build", () => {
  const stale = () => new UnrecognizedActionError('Server Action "00a89fc0" was not found on the server.');

  async function withdrawBothFromStalePage(user: User) {
    throwOnce(noticeMocks.updateNotificationConsentAction, stale());
    throwOnce(noticeMocks.updateNotificationMailConsentAction, stale());
    renderModal(BOTH_ON);
    await choose(user, matchingSwitch, mailSwitch);
    await save(user);
  }

  it("attempts both withdrawals, then reloads the page with no alert and no Klart", async () => {
    const user = userEvent.setup();
    await withdrawBothFromStalePage(user);
    await vi.waitFor(() => expect(reloadDocument).toHaveBeenCalledTimes(1));
    expect(calls).toEqual(["matching false", "mail false"]);
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.queryByRole("heading", { name: "Dina val är sparade" })).toBeNull();
  });

  it("names both and links their pages when the page may not reload again", async () => {
    const user = userEvent.setup();
    // The actor is the reload itself: `stampAndReload` left this stamp within the last minute.
    sessionStorage.setItem("jp-stale-build-reload-at", String(Date.now()));
    await withdrawBothFromStalePage(user);
    const alert = await screen.findByRole("alert");
    expect(reloadDocument).not.toHaveBeenCalled();
    expect(calls).toEqual(["matching false", "mail false"]);
    expect(alert.textContent).toBe(
      `${NETWORK} Det här är inte sparat: dina önskemål, ”Bevaka nya annonser åt mig” och ”Få e-postnotiser”. ${CHANGE_ELSEWHERE}`,
    );
    expect(linkNames(alert)).toEqual(BOTH_PAGES);
  });
});

describe("Bevakning och e-post — the lock while the save runs", () => {
  it("ignores closing and navigation, keeps focus on the busy primary button, and still reaches Klart", async () => {
    const user = userEvent.setup();
    let release: (result: ActionResult) => void = () => undefined;
    prefsMock.mockImplementationOnce(() => {
      calls.push("preferences");
      return new Promise<ActionResult>((resolve) => (release = resolve));
    });
    const given = renderModal();
    await choose(user, matchingSwitch);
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
    await done();
    expect(calls).toEqual(["preferences", "matching true"]);
  });
});

describe("Bevakning och e-post — the links out", () => {
  it("links both pages from Klart, and leaves through onLeave on an ordinary click only", async () => {
    const user = userEvent.setup();
    const given = renderModal();
    await save(user);
    await done();
    expect(linkNames(screen.getByRole("dialog"))).toEqual(BOTH_PAGES);

    fireEvent.click(screen.getByRole("link", { name: "E-postnotiser" }), { ctrlKey: true });
    expect(given.onLeave).not.toHaveBeenCalled();
    await user.click(screen.getByRole("link", { name: "Matchning" }));
    expect(given.onLeave).toHaveBeenCalledWith("/mina-sidor");
    expect(given.onOpenChange).not.toHaveBeenCalled();
  });

  it.each([
    ["sv", svMessages],
    ["en", enMessages],
  ])("names each page as the page names itself (%s)", (_locale, messages) => {
    const { matchning, notiser } = messages.pages.minaSidor.sections;
    expect(messages.matchsetup.changeElsewhere).toContain(`<matchning>${matchning}</matchning>`);
    expect(messages.matchsetup.changeElsewhere).toContain(`<notiser>${notiser}</notiser>`);
  });
});
