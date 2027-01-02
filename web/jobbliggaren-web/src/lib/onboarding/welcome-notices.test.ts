import { describe, expect, it } from "vitest";
import type { ActionResult } from "@/lib/actions/_action-result";
import {
  NOTICE_CONTROLS,
  failureOf,
  noticeVisibility,
  openLedger,
  persistedNoticesFromProfile,
  planSave,
  runSave,
  settle,
  withNotice,
  type NoticeSettings,
  type SaveWrite,
} from "./welcome-notices";

type Profile = Parameters<typeof persistedNoticesFromProfile>[0];

/** A new user as the backend projects one: no consent at all, weekly. */
const NEW_PROFILE: Profile = {
  backgroundMatchNotificationsEnabled: false,
  topMatchMailEnabled: false,
  topMatchReportMailEnabled: false,
  strongMatchReportMailEnabled: false,
  goodMatchReportMailEnabled: false,
  digestCadence: "Weekly",
};
const NEW_USER = persistedNoticesFromProfile(NEW_PROFILE).settings;

const PREFS = '{"skills":[]}';
const MAILS = ["topMatchMail", "reportMail"] as const;
const CONSENTS = ["matchConsent", ...MAILS] as const;

function draft(overrides: Partial<NoticeSettings>): NoticeSettings {
  return { ...NEW_USER, ...overrides };
}

/** The five states that can be stored, and drafted: a mail about matches never stands without the watch (ADR 0217). */
const STATES: ReadonlyArray<NoticeSettings> = [
  draft({}),
  draft({ matchConsent: true }),
  draft({ matchConsent: true, topMatchMail: true }),
  draft({ matchConsent: true, reportMail: true }),
  draft({ matchConsent: true, topMatchMail: true, reportMail: true }),
];
const nameOf = (state: NoticeSettings) => CONSENTS.filter((control) => state[control]).join(" + ") || "nothing";

/** Every stored state against every drafted one. */
const MATRIX = STATES.flatMap((saved) =>
  STATES.map((drafted) => ({ name: `saved ${nameOf(saved)}, draft ${nameOf(drafted)}`, saved, drafted })),
);

const isConsent = (write: SaveWrite) => (CONSENTS as ReadonlyArray<string>).includes(write.control);
const isWithdrawal = (write: SaveWrite) => isConsent(write) && write.value === false;
const isGrant = (write: SaveWrite) => isConsent(write) && write.value === true;

const accept = async (): Promise<ActionResult> => ({ success: true });
const refuse = async (): Promise<ActionResult> => ({ success: false, error: "Nekad." });
const fail = async (): Promise<ActionResult> => {
  throw new Error("network");
};

describe("persistedNoticesFromProfile", () => {
  it("opens with everything off for a new user", () => {
    expect(NEW_USER).toEqual({ matchConsent: false, topMatchMail: false, reportMail: false, cadence: "Weekly" });
  });

  it("maps each saved value to its own control", () => {
    const on = { ...NEW_PROFILE, backgroundMatchNotificationsEnabled: true };
    expect(persistedNoticesFromProfile(on).settings).toEqual(draft({ matchConsent: true }));
    expect(persistedNoticesFromProfile({ ...on, topMatchMailEnabled: true, digestCadence: "Daily" }).settings).toEqual(
      draft({ matchConsent: true, topMatchMail: true, cadence: "Daily" }),
    );
  });

  it.each(["topMatchReportMailEnabled", "strongMatchReportMailEnabled", "goodMatchReportMailEnabled"] as const)(
    "shows the report as on when %s is the only grade in it",
    (grade) => {
      const saved = { ...NEW_PROFILE, backgroundMatchNotificationsEnabled: true, [grade]: true };
      expect(persistedNoticesFromProfile(saved).settings).toEqual(draft({ matchConsent: true, reportMail: true }));
    },
  );
});

describe("withNotice — what follows from a switch", () => {
  it.each(MAILS)("%s on turns the watch on, and leaves the other mail and the cadence", (mail) => {
    expect(withNotice(NEW_USER, mail, true)).toEqual(draft({ matchConsent: true, [mail]: true }));
  });

  it.each(MAILS)("%s off leaves the watch on", (mail) => {
    const both = draft({ matchConsent: true, topMatchMail: true, reportMail: true });
    expect(withNotice(both, mail, false)).toEqual({ ...both, [mail]: false });
  });

  it("the watch off takes both mails, and on again brings neither back", () => {
    const both = draft({ matchConsent: true, topMatchMail: true, reportMail: true, cadence: "Daily" });
    const off = withNotice(both, "matchConsent", false);
    expect(off).toEqual(draft({ cadence: "Daily" }));
    expect(withNotice(off, "matchConsent", true)).toEqual(draft({ matchConsent: true, cadence: "Daily" }));
  });

  it("the cadence moves nothing else", () => {
    for (const state of STATES) expect(withNotice(state, "cadence", "Daily")).toEqual({ ...state, cadence: "Daily" });
  });

  it("never reaches a mail without the watch, whichever switch is pressed from whichever state", () => {
    for (const state of STATES)
      for (const control of CONSENTS)
        for (const value of [true, false])
          expect(STATES).toContainEqual(withNotice(state, control, value));
  });
});

describe("noticeVisibility", () => {
  it.each(STATES)("shows all three switches, and the cadence with the report ($matchConsent, $topMatchMail, $reportMail)", (state) => {
    expect(noticeVisibility(state)).toEqual({
      matchConsent: true,
      topMatchMail: true,
      reportMail: true,
      cadence: state.reportMail,
    });
  });
});

describe("planSave", () => {
  it.each(MATRIX)("writes only what differs: withdrawals, then settings, then grants ($name)", ({ saved, drafted }) => {
    const changed = CONSENTS.filter((control) => saved[control] !== drafted[control]);
    const plan = planSave({ ...drafted, cadence: "Daily" }, PREFS, openLedger(saved));

    expect(plan).toEqual([
      ...changed.filter((control) => !drafted[control]).map((control) => ({ control, value: false })),
      { control: "preferences", value: PREFS },
      // Hidden while the report is off, and a hidden control is never planned.
      ...(drafted.reportMail ? [{ control: "cadence", value: "Daily" }] : []),
      ...changed.filter((control) => drafted[control]).map((control) => ({ control, value: true })),
    ]);
  });

  it.each(MATRIX)("sends no mail's yes before the watch is on ($name)", ({ saved, drafted }) => {
    const plan = planSave(drafted, PREFS, openLedger(saved));
    const firstMail = plan.findIndex((write) => isGrant(write) && write.control !== "matchConsent");
    if (firstMail === -1) return;
    const watch = plan.findIndex((write) => write.control === "matchConsent");
    if (saved.matchConsent) expect(watch).toBe(-1);
    else expect(watch).toBeLessThan(firstMail);
  });

  it("has no write for a mail the guide does not ask about", () => {
    // @ts-expect-error the followed companies' mail is not a control the guide can write
    const other: SaveWrite = { control: "followedCompany", value: true };
    expect(NOTICE_CONTROLS).not.toContain(other.control);
    expect(Object.keys(NEW_USER).sort()).toEqual([...NOTICE_CONTROLS].sort());
  });
});

describe("runSave", () => {
  it.each(MATRIX)(
    "attempts every withdrawal, and nothing else after an unconfirmed write ($name)",
    async ({ saved, drafted }) => {
      const plan = planSave({ ...drafted, cadence: "Daily" }, PREFS, openLedger(saved));
      for (const kind of ["refused", "threw"] as const) {
        for (const failing of plan) {
          const sent: SaveWrite[] = [];
          const run = await runSave(plan, async (write): Promise<ActionResult> => {
            sent.push(write);
            if (write !== failing) return { success: true };
            return kind === "threw" ? fail() : refuse();
          });
          const at = plan.indexOf(failing);
          expect(sent).toEqual(plan.filter((write, i) => i <= at || isWithdrawal(write)));
          expect(run.map((outcome) => outcome.write)).toEqual(plan);
          expect(run[at]!.kind).toBe(kind);
          expect(run.filter((outcome) => outcome.kind === "notSent").map((o) => o.write)).toEqual(
            plan.filter((write) => !sent.includes(write)),
          );
        }
      }
    },
  );
});

describe("the ledger after a save", () => {
  const everything = draft({ matchConsent: true, topMatchMail: true, reportMail: true, cadence: "Daily" });
  const watching = draft({ matchConsent: true });

  it("plans nothing again after a save confirmed whole", async () => {
    const ledger = openLedger(NEW_USER);
    const run = await runSave(planSave(everything, PREFS, ledger), accept);
    expect(planSave(everything, PREFS, settle(ledger, run))).toEqual([]);
  });

  it.each([
    ["refused", refuse],
    ["threw", fail],
  ] as const)("writes a yes whose outcome is unknown (%s) as a no when the draft goes back to off", async (_kind, send) => {
    for (const control of CONSENTS) {
      const opened = control === "matchConsent" ? NEW_USER : watching;
      const ledger = settle(openLedger(opened), [
        ...(await runSave([{ control: "preferences", value: PREFS }], accept)),
        ...(await runSave([{ control, value: true }], send)),
      ]);
      expect(planSave(opened, PREFS, ledger)).toEqual([{ control, value: false }]);
      expect(planSave(opened, '{"changed":1}', ledger)[0]).toEqual({ control, value: false });
    }
  });

  it.each([
    ["refused", refuse],
    ["threw", fail],
  ] as const)("writes a no whose outcome is unknown (%s) as a yes when the draft goes back to on", async (_kind, send) => {
    const ledger = settle(openLedger(watching), await runSave([{ control: "matchConsent", value: false }], send));
    expect(planSave(watching, PREFS, ledger)).toEqual([
      { control: "preferences", value: PREFS },
      { control: "matchConsent", value: true },
    ]);
  });

  it("sends the preferences again when a later attempt on them was not confirmed", async () => {
    const first = settle(openLedger(NEW_USER), await runSave([{ control: "preferences", value: PREFS }], accept));
    expect(planSave(NEW_USER, PREFS, first)).toEqual([]);
    const second = settle(first, await runSave([{ control: "preferences", value: '{"changed":1}' }], fail));
    expect(planSave(NEW_USER, PREFS, second)).toEqual([{ control: "preferences", value: PREFS }]);
  });

  it("leaves a write that was never sent as it was", async () => {
    const ledger = openLedger(NEW_USER);
    const run = await runSave(planSave(draft({ matchConsent: true, topMatchMail: true }), PREFS, ledger), refuse);
    expect(run.map((outcome) => outcome.kind)).toEqual(["refused", "notSent", "notSent"]);
    // Back to off: no yes ever left, so there is nothing to withdraw.
    expect(planSave(NEW_USER, PREFS, settle(ledger, run))).toEqual([{ control: "preferences", value: PREFS }]);
  });
});

describe("failureOf", () => {
  const watching = draft({ matchConsent: true });

  it("is null when every write is confirmed", async () => {
    expect(failureOf(await runSave(planSave(watching, PREFS, openLedger(NEW_USER)), accept))).toBeNull();
  });

  it("names every unconfirmed write, sent or not, in Granska's order with the first refusal's text", async () => {
    const saved = draft({ matchConsent: true, topMatchMail: true });
    const plan = planSave(draft({ matchConsent: true, reportMail: true, cadence: "Daily" }), PREFS, openLedger(saved));
    const run = await runSave(plan, async (write) => ({ success: false, error: `${write.control} nekades.` }));
    expect(failureOf(run)).toEqual({
      error: "topMatchMail nekades.",
      unconfirmed: ["preferences", "topMatchMail", "reportMail", "cadence"],
    });
  });

  it("leaves out what is confirmed, and has no text of its own for a throw", async () => {
    const plan = planSave(NEW_USER, PREFS, openLedger(watching));
    const run = await runSave(plan, async (write) => (write.control === "preferences" ? fail() : accept()));
    expect(failureOf(run)).toEqual({ error: null, unconfirmed: ["preferences"] });
  });
});
