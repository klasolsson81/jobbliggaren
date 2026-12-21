import { describe, expect, it, vi } from "vitest";
import type { ActionResult } from "@/lib/actions/_action-result";
import {
  NOTICE_WRITE_ORDER,
  advanceBaseline,
  noticeVisibility,
  persistedNoticesFromProfile,
  planNoticeWrites,
  runNoticeWrites,
  seedNoticeDraft,
  type NoticeSettings,
  type NoticeWrite,
  type PersistedNotices,
} from "./welcome-notices";

/** A new user as the backend projects one: no consent, and every pause at its default "on". */
const NEW_USER: NoticeSettings = {
  matchConsent: false,
  mail: true,
  topMatchMail: true,
  summaryMail: true,
  cadence: "Weekly",
};

function persisted(
  settings: Partial<NoticeSettings> = {},
  followMailConsent = false,
): PersistedNotices {
  return { settings: { ...NEW_USER, ...settings }, followMailConsent };
}

describe("welcome-notices (#2404)", () => {
  it("writes every control, and in the order pauses → cadence → consent", () => {
    expect([...NOTICE_WRITE_ORDER].sort()).toEqual(Object.keys(NEW_USER).sort());
    expect(NOTICE_WRITE_ORDER).toEqual([
      "mail",
      "topMatchMail",
      "summaryMail",
      "cadence",
      "matchConsent",
    ]);
  });

  it("maps the profile's five settings and reads row 8 apart from them", () => {
    const notices = persistedNoticesFromProfile({
      backgroundMatchNotificationsEnabled: true,
      notificationMailConsentEnabled: false,
      topMatchMailEnabled: true,
      matchSummaryMailEnabled: false,
      digestCadence: "Daily",
      followedCompanyNotificationsEnabled: true,
    });
    expect(notices).toEqual({
      settings: {
        matchConsent: true,
        mail: false,
        topMatchMail: true,
        summaryMail: false,
        cadence: "Daily",
      },
      followMailConsent: true,
    });
  });

  describe("seedNoticeDraft", () => {
    it("starts a new user's master switch off and keeps every other saved value", () => {
      expect(seedNoticeDraft(persisted())).toEqual({ ...NEW_USER, mail: false });
    });

    it("never starts the consent on", () => {
      expect(seedNoticeDraft(persisted()).matchConsent).toBe(false);
      expect(seedNoticeDraft(persisted({}, true)).matchConsent).toBe(false);
    });

    it("shows the saved master once the match consent is saved", () => {
      expect(seedNoticeDraft(persisted({ matchConsent: true })).mail).toBe(true);
      expect(seedNoticeDraft(persisted({ matchConsent: true, mail: false })).mail).toBe(false);
    });

    it("shows the saved master when row 8 is on, since the master already pauses those mails", () => {
      expect(seedNoticeDraft(persisted({}, true)).mail).toBe(true);
    });
  });

  describe("noticeVisibility", () => {
    it("always shows the consent, the master only with it, the types with both, the cadence with the summary", () => {
      expect(noticeVisibility({ ...NEW_USER, mail: false })).toEqual({
        matchConsent: true,
        mail: false,
        topMatchMail: false,
        summaryMail: false,
        cadence: false,
      });
      expect(noticeVisibility({ ...NEW_USER, matchConsent: true, mail: false })).toEqual({
        matchConsent: true,
        mail: true,
        topMatchMail: false,
        summaryMail: false,
        cadence: false,
      });
      expect(noticeVisibility({ ...NEW_USER, matchConsent: true })).toEqual({
        matchConsent: true,
        mail: true,
        topMatchMail: true,
        summaryMail: true,
        cadence: true,
      });
      expect(
        noticeVisibility({ ...NEW_USER, matchConsent: true, summaryMail: false }).cadence,
      ).toBe(false);
    });
  });

  describe("planNoticeWrites", () => {
    it("plans nothing for a draft nobody touched", () => {
      for (const saved of [
        persisted(),
        persisted({ matchConsent: true }),
        persisted({ matchConsent: true, mail: false }, true),
        persisted({}, true),
      ]) {
        expect(planNoticeWrites(seedNoticeDraft(saved), saved.settings)).toEqual([]);
      }
    });

    it("plans the shown master off, then the consent, for a new user who only switches consent on", () => {
      const saved = persisted();
      const draft = { ...seedNoticeDraft(saved), matchConsent: true };
      expect(planNoticeWrites(draft, saved.settings)).toEqual([
        { control: "mail", value: false },
        { control: "matchConsent", value: true },
      ]);
    });

    it("plans nothing for a new user who switches consent on and off again", () => {
      const saved = persisted();
      const draft = { ...seedNoticeDraft(saved), matchConsent: false };
      expect(planNoticeWrites(draft, saved.settings)).toEqual([]);
    });

    it("never writes the master when row 8 is on and the master is untouched", () => {
      const saved = persisted({}, true);
      const draft = { ...seedNoticeDraft(saved), matchConsent: true };
      expect(planNoticeWrites(draft, saved.settings)).toEqual([
        { control: "matchConsent", value: true },
      ]);
    });

    it("writes only the controls that differ, in the write order", () => {
      const saved = persisted({ matchConsent: true });
      const draft: NoticeSettings = {
        matchConsent: true,
        mail: true,
        topMatchMail: false,
        summaryMail: true,
        cadence: "Daily",
      };
      expect(planNoticeWrites(draft, saved.settings)).toEqual([
        { control: "topMatchMail", value: false },
        { control: "cadence", value: "Daily" },
      ]);
    });

    it("writes every changed control in order, the consent last", () => {
      const baseline: NoticeSettings = {
        matchConsent: false,
        mail: false,
        topMatchMail: false,
        summaryMail: false,
        cadence: "Weekly",
      };
      const draft: NoticeSettings = {
        matchConsent: true,
        mail: true,
        topMatchMail: true,
        summaryMail: true,
        cadence: "Daily",
      };
      expect(planNoticeWrites(draft, baseline).map((write) => write.control)).toEqual([
        "mail",
        "topMatchMail",
        "summaryMail",
        "cadence",
        "matchConsent",
      ]);
    });

    it("never writes a hidden control, whatever its draft", () => {
      const baseline = { ...NEW_USER, matchConsent: true };
      const draft: NoticeSettings = {
        matchConsent: true,
        mail: false,
        topMatchMail: false,
        summaryMail: false,
        cadence: "Daily",
      };
      expect(planNoticeWrites(draft, baseline)).toEqual([{ control: "mail", value: false }]);
    });

    it("plans only the consent when the draft's consent is off", () => {
      const baseline: NoticeSettings = {
        matchConsent: true,
        mail: false,
        topMatchMail: false,
        summaryMail: false,
        cadence: "Daily",
      };
      const draft: NoticeSettings = { ...NEW_USER, matchConsent: false };
      expect(planNoticeWrites(draft, baseline)).toEqual([
        { control: "matchConsent", value: false },
      ]);
    });
  });

  describe("runNoticeWrites", () => {
    const plan: ReadonlyArray<NoticeWrite> = [
      { control: "mail", value: false },
      { control: "cadence", value: "Daily" },
      { control: "matchConsent", value: true },
    ];

    it("sends the plan in order and confirms every write", async () => {
      const send = vi.fn<(write: NoticeWrite) => Promise<ActionResult>>(async () => ({
        success: true,
      }));
      const run = await runNoticeWrites(plan, send);
      expect(send.mock.calls.map(([write]) => write)).toEqual(plan);
      expect(run).toEqual({ confirmed: plan, refused: null });
    });

    it("stops at the first refusal, so the consent is never sent after it", async () => {
      const send = vi.fn(async (write: NoticeWrite) =>
        write.control === "cadence"
          ? { success: false as const, error: "För många försök." }
          : { success: true as const },
      );
      const run = await runNoticeWrites(plan, send);
      expect(send).toHaveBeenCalledTimes(2);
      expect(run).toEqual({
        confirmed: [{ control: "mail", value: false }],
        refused: { write: { control: "cadence", value: "Daily" }, error: "För många försök." },
      });
    });
  });

  describe("advanceBaseline", () => {
    it("moves only the confirmed controls", () => {
      expect(
        advanceBaseline(NEW_USER, [
          { control: "mail", value: false },
          { control: "cadence", value: "Daily" },
        ]),
      ).toEqual({ ...NEW_USER, mail: false, cadence: "Daily" });
    });

    it("leaves a retry with only what was not confirmed", () => {
      const saved = persisted();
      const draft = { ...seedNoticeDraft(saved), matchConsent: true };
      const moved = advanceBaseline(saved.settings, [{ control: "mail", value: false }]);
      expect(planNoticeWrites(draft, moved)).toEqual([{ control: "matchConsent", value: true }]);
    });
  });
});
