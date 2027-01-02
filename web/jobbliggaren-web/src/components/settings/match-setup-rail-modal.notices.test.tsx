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
 * #2404 / ADR 0204, ADR 0217 — the welcome guide's matching and e-mail step: the watch and two mails with their bound
 * texts, what follows from each switch, the draft that only "Spara dina val" writes, the order of the writes and what
 * stops them, the lock while they run, the Granska mirror, the alert, and the links out.
 *
 * Its own file because it mocks the step's server actions with a shared call log, which the other
 * two suites do not need.
 */

const { calls, prefsMock, noticeMocks, countMock } = vi.hoisted(() => {
  const calls: string[] = [];
  type Result = { success: true } | { success: false; error: string };
  const logged = (line: (input: Record<string, unknown>) => string) =>
    vi.fn(async (input: unknown): Promise<Result> => {
      calls.push(line(input as Record<string, unknown>));
      return { success: true };
    });
  return {
    calls,
    prefsMock: logged(() => "preferences"),
    noticeMocks: {
      updateNotificationConsentAction: logged(({ enabled }) => `watch ${enabled}`),
      // One action writes both mails, so the line names which.
      updateMailChoicesAction: logged(
        ({ mails, enabled }) => `${(mails as string[]).length === 1 ? "top" : "report"} ${enabled}`,
      ),
      updateDigestCadenceAction: logged(({ cadence }) => `cadence ${cadence}`),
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
  "Slår du på det samtycker du till att vi matchar nya annonser mot din profil, sparar dem som passar i listan Mina matchningar och visar dem under Notiser. Du kan stänga av det när som helst, och då raderas listan direkt och mejlen med matchningar stängs av. Antalet matchande annonser på Översikt påverkas inte.";
const ROW_21_SV =
  "Slår du på ett mejl samtycker du till att få det, och bevakningen slås på samtidigt. Du kan stänga av det när som helst.";
const TOP_HINT = "Ett mejl när en ny annons kommer in.";
const REPORT_HINT =
  "Nya matchningar samlade i ett mejl. Du väljer vad som ska vara med under E-postnotiser på Mina sidor.";
const WATCH = "Bevaka nya annonser åt mig";
const TOP = "Toppmatchningar direkt";
const REPORT = "Matchningar i rapporten";
const CHANGE_ELSEWHERE =
  "Du ändrar dina val när som helst under Matchning och E-postnotiser på Mina sidor.";
const TOO_MANY = "För många försök. Vänta en stund och försök igen.";
const SAVE_FAILED = "Ändringen kunde inte sparas. Försök igen.";
const NETWORK = "Kunde inte nå servern. Kontrollera din nätverksanslutning.";
const CADENCE_HINT =
  "Finns det något nytt kommer den varje natt eller natten till måndag.";

type Profile = Parameters<typeof persistedNoticesFromProfile>[0];

/** A new user as the backend projects one. Every other profile here is one its user has set on Mina sidor first. */
const NEW_USER: Profile = {
  backgroundMatchNotificationsEnabled: false,
  topMatchMailEnabled: false,
  topMatchReportMailEnabled: false,
  strongMatchReportMailEnabled: false,
  goodMatchReportMailEnabled: false,
  digestCadence: "Weekly",
};
/** A mail about matches never stands without the watch, so each of these has it. */
const WATCH_ON: Partial<Profile> = { backgroundMatchNotificationsEnabled: true };
const TOP_ON: Partial<Profile> = { ...WATCH_ON, topMatchMailEnabled: true };
const REPORT_ON: Partial<Profile> = {
  ...WATCH_ON,
  topMatchReportMailEnabled: true,
  strongMatchReportMailEnabled: true,
  goodMatchReportMailEnabled: true,
};
const ALL_ON: Partial<Profile> = { ...TOP_ON, ...REPORT_ON };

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

const watchSwitch = () => screen.getByRole("switch", { name: WATCH });
const topSwitch = () => screen.getByRole("switch", { name: TOP });
const reportSwitch = () => screen.getByRole("switch", { name: REPORT });
const cadenceGroup = () => screen.queryByRole("radiogroup", { name: "Hur ofta" });
const daily = () => within(cadenceGroup()!).getByRole("radio", { name: "Dagligen" });
const saveButton = () => screen.getByRole("button", { name: /^(Spara dina val|Sparar…)$/ });
/** The three switches' values, in the step's order: the watch, the top matches, the report. */
const values = () => screen.getAllByRole("switch").map((control) => control.getAttribute("aria-checked") === "true");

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

  it("shows a new user the watch and the two mails, all off, and no cadence", async () => {
    const user = userEvent.setup();
    renderModal();
    await user.click(railItem(STEP));
    expect(screen.getAllByRole("switch")).toEqual([watchSwitch(), topSwitch(), reportSwitch()]);
    expect(values()).toEqual([false, false, false]);
    expect(cadenceGroup()).toBeNull();
  });

  it.each([
    { name: "the watch on turns no mail on", profile: {}, press: watchSwitch, after: [true, false, false] },
    { name: "the top matches on turn the watch on", profile: {}, press: topSwitch, after: [true, true, false] },
    { name: "the report on turns the watch on", profile: {}, press: reportSwitch, after: [true, false, true] },
    { name: "the watch off takes both mails", profile: ALL_ON, press: watchSwitch, after: [false, false, false] },
    { name: "the top matches off leave the watch and the report", profile: ALL_ON, press: topSwitch, after: [true, false, true] },
    { name: "the report off leaves the watch and the top matches", profile: ALL_ON, press: reportSwitch, after: [true, true, false] },
  ])("$name, in view at once and with focus kept", async ({ profile, press, after }) => {
    const user = userEvent.setup();
    renderModal(profile);
    await choose(user, press);
    expect(values()).toEqual(after);
    expect(press()).toHaveFocus();
    // The cadence is the report's.
    expect(cadenceGroup() !== null).toBe(after[2]);
    expect(calls).toEqual([]);
  });

  it("brings neither mail back when the watch goes off and on again", async () => {
    const user = userEvent.setup();
    renderModal(ALL_ON);
    await choose(user, watchSwitch, watchSwitch);
    expect(values()).toEqual([true, false, false]);
  });

  it.each([
    ["all off", {}],
    ["the watch on", WATCH_ON],
    ["all on", ALL_ON],
  ] as const)("describes each switch with its whole bound text (%s)", async (_name, profile) => {
    const user = userEvent.setup();
    renderModal(profile);
    await user.click(railItem(STEP));
    expect(watchSwitch()).toHaveAccessibleDescription(ROW_7_SV);
    expect(topSwitch()).toHaveAccessibleDescription(`${TOP_HINT} ${ROW_21_SV}`);
    expect(reportSwitch()).toHaveAccessibleDescription(`${REPORT_HINT} ${ROW_21_SV}`);
  });

  it.each(["topMatchReportMailEnabled", "strongMatchReportMailEnabled", "goodMatchReportMailEnabled"] as const)(
    "shows the report as on for a user who has only %s in it",
    async (grade) => {
      const user = userEvent.setup();
      renderModal({ ...WATCH_ON, [grade]: true });
      await user.click(railItem(STEP));
      expect(values()).toEqual([true, false, true]);
    },
  );

  it("says when the report comes, while it is on", async () => {
    const user = userEvent.setup();
    renderModal();
    await choose(user, reportSwitch);
    expect(cadenceGroup()).toHaveAccessibleDescription(CADENCE_HINT);
    expect(cadenceGroup()!.closest(".jp-settings-parts")).not.toBeNull();
    await user.click(reportSwitch());
    expect(screen.queryByText(CADENCE_HINT)).toBeNull();
  });
});

describe("Bevakning och e-post — the rail and Granska mirror the step", () => {
  it.each([
    { state: "nothing", profile: {}, meta: "Båda av", chips: [`${WATCH}: Av`, `${TOP}: Av`, `${REPORT}: Av`] },
    { state: "the watch", profile: WATCH_ON, meta: "Bevakning på", chips: [`${WATCH}: På`, `${TOP}: Av`, `${REPORT}: Av`] },
    { state: "the top matches", profile: TOP_ON, meta: "Båda på", chips: [`${WATCH}: På`, `${TOP}: På`, `${REPORT}: Av`] },
    {
      state: "the report",
      profile: REPORT_ON,
      meta: "Båda på",
      chips: [`${WATCH}: På`, `${TOP}: Av`, `${REPORT}: På`, "Hur ofta: Veckovis"],
    },
    {
      state: "everything",
      profile: ALL_ON,
      meta: "Båda på",
      chips: [`${WATCH}: På`, `${TOP}: På`, `${REPORT}: På`, "Hur ofta: Veckovis"],
    },
  ])("with $state on: $meta", async ({ profile, meta, chips }) => {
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
    renderModal(ALL_ON);
    const body = () => document.querySelector<HTMLElement>(".jp-wizard__body")!;
    await user.click(railItem("Granska"));
    body().scrollTop = 134;
    await user.click(railItem(STEP));
    expect(body().scrollTop).toBe(0);
  });

  it("follows a change made through Ändra", async () => {
    const user = userEvent.setup();
    renderModal(ALL_ON);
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
    ["a user with everything on", ALL_ON],
  ] as const)("writes nothing from the step for %s who leaves it alone", async (_name, profile) => {
    const user = userEvent.setup();
    renderModal(profile);
    await user.click(railItem(STEP));
    await save(user);
    await done();
    expect(calls).toEqual(["preferences"]);
  });

  it.each([
    ["on", {}, [topSwitch, reportSwitch]],
    ["off", ALL_ON, [watchSwitch]],
  ] as const)("writes nothing at all when the guide is closed after all three went %s", async (_to, profile, controls) => {
    const user = userEvent.setup();
    const given = renderModal(profile);
    await choose(user, ...controls);
    await user.keyboard("{Escape}");
    expect(given.onOpenChange).toHaveBeenLastCalledWith(false);
    await user.click(screen.getByRole("button", { name: "Stäng" }));
    await user.click(railItem("Start"));
    await user.click(screen.getByRole("button", { name: "Gör det senare" }));
    expect(given.onOpenChange).toHaveBeenCalledTimes(3);
    expect(calls).toEqual([]);
  });

  it("writes nothing for a mail switched on and off again, and Hoppa över keeps the draft", async () => {
    const user = userEvent.setup();
    renderModal();
    // The mail turned the watch on, and off it leaves the watch on, in view.
    await choose(user, topSwitch, topSwitch);
    await user.click(screen.getByRole("button", { name: "Hoppa över det här steget" }));
    await user.click(saveButton());
    await done();
    expect(calls).toEqual(["preferences", "watch true"]);
  });

  it.each([
    { name: "the watch alone", profile: {}, controls: [watchSwitch], expected: ["preferences", "watch true"] },
    {
      name: "both mails and the cadence, for a new user: the watch before the mails",
      profile: {},
      controls: [reportSwitch, daily, topSwitch],
      expected: ["preferences", "cadence Daily", "watch true", "top true", "report true"],
    },
    { name: "a mail, with the watch already on", profile: WATCH_ON, controls: [topSwitch], expected: ["preferences", "top true"] },
    { name: "the watch withdrawn", profile: WATCH_ON, controls: [watchSwitch], expected: ["watch false", "preferences"] },
    {
      name: "the watch withdrawn with both mails",
      profile: ALL_ON,
      controls: [watchSwitch],
      expected: ["watch false", "top false", "report false", "preferences"],
    },
    {
      name: "one mail for the other",
      profile: TOP_ON,
      controls: [topSwitch, reportSwitch],
      expected: ["top false", "preferences", "report true"],
    },
    { name: "only the cadence", profile: REPORT_ON, controls: [daily], expected: ["preferences", "cadence Daily"] },
  ])("$name: $expected", async ({ profile, controls, expected }) => {
    const user = userEvent.setup();
    renderModal(profile);
    await choose(user, ...controls);
    await save(user);
    await done();
    expect(calls).toEqual(expected);
  });

  // The report is every grade of match, both ways. The watch's own text stands beside the mails, so a yes covers it.
  const GRADES = ["topMatchInReport", "strongMatchInReport", "goodMatchInReport"];
  it.each([
    ["the top matches on", {}, topSwitch, { mails: ["topMatch"], enabled: true, grantsWatch: true }],
    ["the top matches off", TOP_ON, topSwitch, { mails: ["topMatch"], enabled: false, grantsWatch: false }],
    ["the report on", {}, reportSwitch, { mails: GRADES, enabled: true, grantsWatch: true }],
    ["the report off", REPORT_ON, reportSwitch, { mails: GRADES, enabled: false, grantsWatch: false }],
  ] as const)("sends %s as one act", async (_name, profile, control, sent) => {
    const user = userEvent.setup();
    renderModal(profile);
    await choose(user, control);
    await save(user);
    await done();
    expect(noticeMocks.updateMailChoicesAction.mock.calls).toStrictEqual([[sent]]);
  });
});

describe("Bevakning och e-post — a save that is not confirmed whole", () => {
  const unsaved = (reason: string, listed: string) =>
    `${reason} Det här är inte sparat: ${listed}. ${CHANGE_ELSEWHERE}`;

  it("gives no yes after a refused withdrawal", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateMailChoicesAction, SAVE_FAILED);
    renderModal(TOP_ON);
    await choose(user, topSwitch, reportSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["top false"]);
    expect(alert.textContent).toBe(unsaved(SAVE_FAILED, `dina önskemål, ”${TOP}” och ”${REPORT}”`));
  });

  it.each([
    ["is refused", refuseOnce, SAVE_FAILED],
    ["throws", (mock: NoticeMock) => throwOnce(mock, new TypeError("Failed to fetch")), NETWORK],
  ] as const)("attempts every withdrawal when the first %s, and names only what is not saved", async (_name, failing, reason) => {
    const user = userEvent.setup();
    failing(noticeMocks.updateNotificationConsentAction, reason);
    renderModal(ALL_ON);
    await choose(user, watchSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["watch false", "top false", "report false"]);
    expect(alert.textContent).toBe(unsaved(reason, `dina önskemål och ”${WATCH}”`));
    expect(linkNames(alert)).toEqual(BOTH_PAGES);
    expect(reloadDocument).not.toHaveBeenCalled();
  });

  it("refuses the preferences after a withdrawal: the withdrawal is saved, and the alert does not name it", async () => {
    const user = userEvent.setup();
    refuseOnce(prefsMock, TOO_MANY);
    renderModal(WATCH_ON);
    await choose(user, watchSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["watch false", "preferences"]);
    expect(alert.textContent).toBe(`${TOO_MANY} Det här är inte sparat: dina önskemål.`);
    expect(linkNames(alert)).toEqual([]);
  });

  it("names the mail alone when the watch was saved and the mail refused, and stays on Granska", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateMailChoicesAction, TOO_MANY);
    const given = renderModal();
    await choose(user, topSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["preferences", "watch true", "top true"]);
    expect(alert.textContent).toBe(unsaved(TOO_MANY, `”${TOP}”`));
    expect(screen.getByRole("heading", { name: "Granska och spara" })).toBeInTheDocument();
    expect(railItem("Granska")).toHaveTextContent("Återstår");
    await waitFor(() => expect(saveButton()).not.toHaveAttribute("aria-disabled"));
    expect(saveButton()).toHaveFocus();

    await user.click(within(alert).getByRole("link", { name: "E-postnotiser" }));
    expect(given.onLeave).toHaveBeenCalledWith("/mina-sidor/notiser");
  });

  it("sends no mail's yes when the watch is refused, and names all three", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateNotificationConsentAction, TOO_MANY);
    renderModal();
    await choose(user, topSwitch, reportSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(calls).toEqual(["preferences", "watch true"]);
    expect(alert.textContent).toBe(unsaved(TOO_MANY, `”${WATCH}”, ”${TOP}” och ”${REPORT}”`));
  });

  it("lists everything, in Granska's order, when nothing could be saved", async () => {
    const user = userEvent.setup();
    refuseOnce(prefsMock, TOO_MANY);
    renderModal();
    await choose(user, reportSwitch, daily, topSwitch);
    await save(user);
    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toBe(
      unsaved(TOO_MANY, `dina önskemål, ”${WATCH}”, ”${TOP}”, ”${REPORT}” och ”Hur ofta”`),
    );
    expect(linkNames(alert)).toEqual(BOTH_PAGES);
    expect(calls).toEqual(["preferences"]);
  });

  it("retries only what was not confirmed", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateMailChoicesAction, TOO_MANY);
    renderModal();
    await choose(user, reportSwitch, daily, topSwitch);
    await save(user);
    await screen.findByRole("alert");
    expect(calls).toEqual(["preferences", "cadence Daily", "watch true", "top true"]);
    calls.length = 0;

    await user.click(saveButton());
    await done();
    expect(calls).toEqual(["top true", "report true"]);
  });

  it("clears the alert when the user leaves Granska, and writes a refused mail as off when it is taken back", async () => {
    const user = userEvent.setup();
    refuseOnce(noticeMocks.updateMailChoicesAction, SAVE_FAILED);
    renderModal(WATCH_ON);
    await choose(user, topSwitch);
    await save(user);
    await screen.findByRole("alert");
    calls.length = 0;

    await user.click(railItem(STEP));
    expect(screen.queryByRole("alert")).toBeNull();
    await user.click(topSwitch());
    await user.click(railItem("Granska"));
    expect(screen.queryByRole("alert")).toBeNull();
    expect(railItem("Granska")).toHaveTextContent("Återstår");
    await user.click(saveButton());
    await done();
    expect(calls).toEqual(["top false"]);
  });
});

// ADR 0148 D8: a page from a previous build. The action never ran, and the reload reads what is saved.
describe("Bevakning och e-post — a save from a stale build", () => {
  const stale = () => new UnrecognizedActionError('Server Action "00a89fc0" was not found on the server.');
  const WITHDRAWALS = ["watch false", "top false"];

  async function withdrawFromStalePage(user: User) {
    throwOnce(noticeMocks.updateNotificationConsentAction, stale());
    throwOnce(noticeMocks.updateMailChoicesAction, stale());
    renderModal(TOP_ON);
    await choose(user, watchSwitch);
    await save(user);
  }

  it("attempts every withdrawal, then reloads the page with no alert and no Klart", async () => {
    const user = userEvent.setup();
    await withdrawFromStalePage(user);
    await vi.waitFor(() => expect(reloadDocument).toHaveBeenCalledTimes(1));
    expect(calls).toEqual(WITHDRAWALS);
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.queryByRole("heading", { name: "Dina val är sparade" })).toBeNull();
  });

  it("names them and links their pages when the page may not reload again", async () => {
    const user = userEvent.setup();
    // The actor is the reload itself: `stampAndReload` left this stamp within the last minute.
    sessionStorage.setItem("jp-stale-build-reload-at", String(Date.now()));
    await withdrawFromStalePage(user);
    const alert = await screen.findByRole("alert");
    expect(reloadDocument).not.toHaveBeenCalled();
    expect(calls).toEqual(WITHDRAWALS);
    expect(alert.textContent).toBe(
      `${NETWORK} Det här är inte sparat: dina önskemål, ”${WATCH}” och ”${TOP}”. ${CHANGE_ELSEWHERE}`,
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
    await choose(user, watchSwitch);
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
    expect(calls).toEqual(["preferences", "watch true"]);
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
