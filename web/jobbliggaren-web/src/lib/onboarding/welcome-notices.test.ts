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
  type NoticeSettings,
  type SaveWrite,
} from "./welcome-notices";

/** A new user as the backend projects one: neither consent, both mail types on, weekly. */
const NEW_USER = persistedNoticesFromProfile({
  backgroundMatchNotificationsEnabled: false,
  notificationMailConsentEnabled: false,
  topMatchMailEnabled: true,
  periodicReportMailEnabled: true,
  digestCadence: "Weekly",
}).settings;

const PREFS = '{"skills":[]}';
const BOTH = [false, true] as const;

/** Every saved pair of consents (each reachable on Mina sidor) against every drafted pair. */
const MATRIX = BOTH.flatMap((savedM) =>
  BOTH.flatMap((savedE) => BOTH.flatMap((m) => BOTH.map((e) => ({ savedM, savedE, m, e })))),
);

function draft(overrides: Partial<NoticeSettings>): NoticeSettings {
  return { ...NEW_USER, ...overrides };
}

const isWithdrawal = (write: SaveWrite) =>
  (write.control === "matchConsent" || write.control === "mailConsent") && !write.value;
const isGrant = (write: SaveWrite) =>
  (write.control === "matchConsent" || write.control === "mailConsent") && write.value;

describe("persistedNoticesFromProfile", () => {
  it("maps each saved value to its own control", () => {
    expect(
      persistedNoticesFromProfile({
        backgroundMatchNotificationsEnabled: true,
        notificationMailConsentEnabled: false,
        topMatchMailEnabled: true,
        periodicReportMailEnabled: false,
        digestCadence: "Daily",
      }),
    ).toEqual({
      settings: {
        matchConsent: true,
        mailConsent: false,
        topMatchMail: true,
        reportMail: false,
        cadence: "Daily",
      },
    });
  });
});

describe("noticeVisibility", () => {
  it.each(MATRIX)("shows both consents whatever is drafted (draft M $m, E $e)", ({ m, e }) => {
    for (const reportMail of BOTH) {
      expect(noticeVisibility(draft({ matchConsent: m, mailConsent: e, reportMail }))).toEqual({
        matchConsent: true,
        mailConsent: true,
        topMatchMail: m && e,
        reportMail: m && e,
        cadence: m && e && reportMail,
      });
    }
  });
});

describe("planSave", () => {
  it.each(MATRIX)(
    "plans a consent only when it differs, withdrawals first and grants last (saved M $savedM E $savedE, draft M $m E $e)",
    ({ savedM, savedE, m, e }) => {
      const saved = draft({ matchConsent: savedM, mailConsent: savedE });
      const plan = planSave(
        { ...saved, matchConsent: m, mailConsent: e, topMatchMail: false },
        PREFS,
        openLedger(saved),
      );
      expect(plan.filter(isWithdrawal)).toEqual([
        ...(savedM && !m ? [{ control: "matchConsent", value: false }] : []),
        ...(savedE && !e ? [{ control: "mailConsent", value: false }] : []),
      ]);
      expect(plan.filter(isGrant)).toEqual([
        ...(!savedM && m ? [{ control: "matchConsent", value: true }] : []),
        ...(!savedE && e ? [{ control: "mailConsent", value: true }] : []),
      ]);
      const settings = [
        { control: "preferences", value: PREFS },
        // Hidden unless both consents are drafted on, and a hidden control is never planned.
        ...(m && e ? [{ control: "topMatchMail", value: false }] : []),
      ];
      expect(plan).toEqual([...plan.filter(isWithdrawal), ...settings, ...plan.filter(isGrant)]);
    },
  );

  it("writes settings in the step's order, after the preferences", () => {
    const plan = planSave(
      {
        matchConsent: true,
        mailConsent: true,
        topMatchMail: false,
        reportMail: true,
        cadence: "Daily",
      },
      PREFS,
      openLedger(draft({ reportMail: false })),
    );
    expect(plan.map((write) => write.control)).toEqual([
      "preferences",
      "topMatchMail",
      "reportMail",
      "cadence",
      "matchConsent",
      "mailConsent",
    ]);
  });

  it("has no write for row 8", () => {
    // @ts-expect-error row 8 is not a control the guide can write
    const row8: SaveWrite = { control: "followMailConsent", value: true };
    expect(NOTICE_CONTROLS).not.toContain(row8.control);
    expect(Object.keys(NEW_USER).sort()).toEqual([...NOTICE_CONTROLS].sort());
  });
});

/** Saved with both types off, so that a drafted type is a switch turned on. */
const CHAIN_CASES = MATRIX.map(({ savedM, savedE, m, e }) => {
  const saved = draft({
    matchConsent: savedM,
    mailConsent: savedE,
    topMatchMail: false,
    reportMail: false,
  });
  const drafted = draft({ matchConsent: m, mailConsent: e, cadence: "Daily" });
  return { name: `saved M ${savedM} E ${savedE}, draft M ${m} E ${e}`, saved, drafted };
});

describe("runSave", () => {
  it.each(CHAIN_CASES)(
    "attempts every withdrawal, and nothing else after an unconfirmed write ($name)",
    async ({ saved, drafted }) => {
      const plan = planSave(drafted, PREFS, openLedger(saved));
      for (const kind of ["refused", "threw"] as const) {
        for (const failing of plan) {
          const sent: SaveWrite[] = [];
          const run = await runSave(plan, async (write): Promise<ActionResult> => {
            sent.push(write);
            if (write !== failing) return { success: true };
            if (kind === "threw") throw new Error("network");
            return { success: false, error: "Nekad." };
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

// #1665: turning the report off withdraws two consents, so nothing that fails before it may hold it back.
it("sends the report's off before the settings, and also after a withdrawal that failed", async () => {
  const saved = draft({ matchConsent: true, mailConsent: true, topMatchMail: true, reportMail: true });
  const plan = planSave({ ...saved, topMatchMail: false, reportMail: false }, PREFS, openLedger(saved));
  expect(plan).toEqual([
    { control: "reportMail", value: false },
    { control: "preferences", value: PREFS },
    { control: "topMatchMail", value: false },
  ]);

  const run = await runSave(
    [{ control: "matchConsent", value: false }, ...plan],
    async (write): Promise<ActionResult> =>
      write.control === "matchConsent" ? { success: false, error: "Nekad." } : { success: true },
  );
  expect(run.map((outcome) => outcome.kind)).toEqual(["refused", "confirmed", "notSent", "notSent"]);
});

describe("the ledger after a save", () => {
  const consenting = draft({ matchConsent: true });
  const refuse = async (): Promise<ActionResult> => ({ success: false, error: "Nekad." });
  const accept = async (): Promise<ActionResult> => ({ success: true });
  const fail = async (): Promise<ActionResult> => {
    throw new Error("network");
  };

  it("plans nothing again after a save confirmed whole", async () => {
    const drafted = draft({ matchConsent: true, mailConsent: true, cadence: "Daily" });
    const ledger = openLedger(NEW_USER);
    const run = await runSave(planSave(drafted, PREFS, ledger), accept);
    expect(planSave(drafted, PREFS, settle(ledger, run))).toEqual([]);
  });

  it.each([
    ["refused", refuse],
    ["threw", fail],
  ] as const)(
    "writes a grant whose outcome is unknown (%s) as a withdrawal when the draft goes back to off",
    async (_kind, send) => {
      const ledger = settle(openLedger(NEW_USER), [
        ...(await runSave([{ control: "preferences", value: PREFS }], accept)),
        ...(await runSave([{ control: "matchConsent", value: true }], send)),
      ]);
      expect(planSave(NEW_USER, PREFS, ledger)).toEqual([{ control: "matchConsent", value: false }]);
      expect(planSave(NEW_USER, '{"changed":1}', ledger)[0]).toEqual({
        control: "matchConsent",
        value: false,
      });
    },
  );

  it.each([
    ["refused", refuse],
    ["threw", fail],
  ] as const)(
    "writes a withdrawal whose outcome is unknown (%s) as a grant when the draft goes back to on",
    async (_kind, send) => {
      const ledger = settle(
        openLedger(consenting),
        await runSave([{ control: "matchConsent", value: false }], send),
      );
      expect(planSave(consenting, PREFS, ledger)).toEqual([
        { control: "preferences", value: PREFS },
        { control: "matchConsent", value: true },
      ]);
    },
  );

  it("sends the preferences again when a later attempt on them was not confirmed", async () => {
    const first = settle(
      openLedger(NEW_USER),
      await runSave([{ control: "preferences", value: PREFS }], accept),
    );
    expect(planSave(NEW_USER, PREFS, first)).toEqual([]);
    const second = settle(
      first,
      await runSave([{ control: "preferences", value: '{"changed":1}' }], fail),
    );
    expect(planSave(NEW_USER, PREFS, second)).toEqual([{ control: "preferences", value: PREFS }]);
  });

  it("leaves a write that was never sent as it was", async () => {
    const drafted = draft({ matchConsent: true });
    const ledger = openLedger(NEW_USER);
    const run = await runSave(planSave(drafted, PREFS, ledger), refuse);
    expect(run.map((outcome) => outcome.kind)).toEqual(["refused", "notSent"]);
    // Back to off: the grant never left, so there is nothing to withdraw.
    expect(planSave(NEW_USER, PREFS, settle(ledger, run))).toEqual([
      { control: "preferences", value: PREFS },
    ]);
  });
});

describe("failureOf", () => {
  it("is null when every write is confirmed", async () => {
    const run = await runSave(planSave(draft({ mailConsent: true }), PREFS, openLedger(NEW_USER)), async () => ({
      success: true,
    }));
    expect(failureOf(run)).toBeNull();
  });

  it("names every unconfirmed write, sent or not, in Granska's order with the first refusal's text", async () => {
    const saved = draft({ matchConsent: true, topMatchMail: false, reportMail: false });
    const plan = planSave(draft({ mailConsent: true, matchConsent: false }), PREFS, openLedger(saved));
    const run = await runSave(plan, async (write) => ({
      success: false,
      error: `${write.control} nekades.`,
    }));
    expect(failureOf(run)).toEqual({
      error: "matchConsent nekades.",
      unconfirmed: ["preferences", "matchConsent", "mailConsent"],
    });
  });

  it("leaves out what is confirmed, and has no text of its own for a throw", async () => {
    const saved = draft({ matchConsent: true });
    const plan = planSave(NEW_USER, PREFS, openLedger(saved));
    const run = await runSave(plan, async (write) => {
      if (write.control === "preferences") throw new Error("network");
      return { success: true };
    });
    expect(failureOf(run)).toEqual({ error: null, unconfirmed: ["preferences"] });
  });
});
