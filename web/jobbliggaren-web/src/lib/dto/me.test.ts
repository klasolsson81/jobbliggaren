import { describe, it, expect } from "vitest";
import { currentUserSchema, jobSeekerProfileSchema } from "./me";

describe("currentUserSchema", () => {
  const valid = {
    userId: "11111111-1111-1111-1111-111111111111",
    email: "user@example.com",
    roles: ["Admin"],
  };

  it("accepts valid CurrentUser", () => {
    expect(currentUserSchema.safeParse(valid).success).toBe(true);
  });

  it("accepts empty roles array", () => {
    expect(
      currentUserSchema.safeParse({ ...valid, roles: [] }).success
    ).toBe(true);
  });

  it("rejects when roles missing (TD-7 original Major 1 regression)", () => {
    const withoutRoles: Partial<typeof valid> = { ...valid };
    delete withoutRoles.roles;
    expect(currentUserSchema.safeParse(withoutRoles).success).toBe(false);
  });

  it("rejects roles as null", () => {
    expect(
      currentUserSchema.safeParse({ ...valid, roles: null }).success
    ).toBe(false);
  });

  it("rejects non-string entries in roles array", () => {
    expect(
      currentUserSchema.safeParse({ ...valid, roles: [1, 2] }).success
    ).toBe(false);
  });

  it("rejects when userId missing", () => {
    const withoutUserId: Partial<typeof valid> = { ...valid };
    delete withoutUserId.userId;
    expect(currentUserSchema.safeParse(withoutUserId).success).toBe(false);
  });
});

describe("jobSeekerProfileSchema", () => {
  const valid = {
    id: "22222222-2222-2222-2222-222222222222",
    language: "sv",
    // ADR 0080 Vag 4 PR-6 — background-match notification consent (opt-in,
    // default OFF) + digest cadence (wire enum `Daily`/`Weekly`).
    backgroundMatchNotificationsEnabled: false,
    digestCadence: "Weekly",
    followedCompanyNotificationsEnabled: false,
    // #2413 — the e-mail consent; ADR 0164 (#2107) — the Toppmatch and summary pauses, `true` = on.
    notificationMailConsentEnabled: true,
    criterionAdMailConsentEnabled: true,
    goodMatchReportMailEnabled: true,
    topMatchReportMailEnabled: true,
    topMatchMailEnabled: true,
    matchSummaryMailEnabled: true,
    periodicReportMailEnabled: true,
    juniorQuickLinkEnabled: true,
    createdAt: "2026-05-11T10:00:00Z",
    // F4-12 PR-B (ADR 0076) — matchnings-önskemål + härlett nudge-flagg.
    hasStatedDesiredOccupation: false,
    preferredOccupationGroups: [],
    preferredRegions: [],
    // Spår 3 PR-D — kommun-axeln (required, ej optional).
    preferredMunicipalities: [],
    preferredRemote: false,
    preferredEmploymentTypes: [],
    // STEG 3 / ADR 0079 — kompetens-axeln (required).
    preferredSkills: [],
    // exp-per-occ (ADR 0079-amendment PR-4) — per-occupation experience overlay.
    preferredOccupationExperience: [],
  };

  it("accepts valid profile", () => {
    expect(jobSeekerProfileSchema.safeParse(valid).success).toBe(true);
  });

  it("accepts a payload from a backend that still sends a display name, and drops it", () => {
    // The other direction of the skew B0 (#1816) made safe: an api older than #1741 PR B.
    for (const displayName of ["Anna", null]) {
      const result = jobSeekerProfileSchema.safeParse({ ...valid, displayName });
      expect(result.success).toBe(true);
      if (result.success) expect("displayName" in result.data).toBe(false);
    }
  });

  it("accepts a payload that still carries the general years, and drops them (#2516)", () => {
    for (const experienceYears of [5, null]) {
      const result = jobSeekerProfileSchema.safeParse({ ...valid, experienceYears });
      expect(result.success).toBe(true);
      if (result.success) expect("experienceYears" in result.data).toBe(false);
    }
  });

  it("accepts a per-occupation experience overlay (years int and null)", () => {
    // exp-per-occ PR-4: a sparse {conceptId, years}[] overlay; `years` may be a
    // stated integer (incl. 0) or null. 0 and null are both valid + distinct.
    const parsed = jobSeekerProfileSchema.safeParse({
      ...valid,
      preferredOccupationExperience: [
        { conceptId: "grp_backend", years: 5 },
        { conceptId: "grp_frontend", years: 0 },
        { conceptId: "grp_data", years: null },
      ],
    });
    expect(parsed.success).toBe(true);
  });

  it("defaults preferredOccupationExperience to [] when omitted (forward-compat)", () => {
    // exp-per-occ PR-4: tolerant `.default([])` so an older backend that omits
    // the field still parses (ADR 0020 §4 forward-compat).
    const withoutOverlay: Partial<typeof valid> = { ...valid };
    delete withoutOverlay.preferredOccupationExperience;
    const parsed = jobSeekerProfileSchema.safeParse(withoutOverlay);
    expect(parsed.success).toBe(true);
    if (parsed.success) {
      expect(parsed.data.preferredOccupationExperience).toEqual([]);
    }
  });

  it("rejects a per-occupation experience entry with a non-integer years", () => {
    expect(
      jobSeekerProfileSchema.safeParse({
        ...valid,
        preferredOccupationExperience: [{ conceptId: "grp_backend", years: 2.5 }],
      }).success
    ).toBe(false);
  });

  it("rejects when preferredSkills missing (kontraktsdrift)", () => {
    const withoutSkills: Partial<typeof valid> = { ...valid };
    delete withoutSkills.preferredSkills;
    expect(jobSeekerProfileSchema.safeParse(withoutSkills).success).toBe(false);
  });

  it("rejects when preferredMunicipalities missing (kontraktsdrift)", () => {
    const withoutMunicipalities: Partial<typeof valid> = { ...valid };
    delete withoutMunicipalities.preferredMunicipalities;
    expect(
      jobSeekerProfileSchema.safeParse(withoutMunicipalities).success
    ).toBe(false);
  });

  it("rejects when backgroundMatchNotificationsEnabled missing (kontraktsdrift, ADR 0080)", () => {
    const without: Partial<typeof valid> = { ...valid };
    delete without.backgroundMatchNotificationsEnabled;
    expect(jobSeekerProfileSchema.safeParse(without).success).toBe(false);
  });

  it("rejects when followedCompanyNotificationsEnabled missing (kontraktsdrift, bevakning F4)", () => {
    // Ett `undefined` skulle maskera kontraktsdrift OCH tyst rendera
    // samtyckes-kortet som avslaget — den farligaste defaulten för en
    // GDPR-flagga. Backend projicerar alltid fältet.
    const without: Partial<typeof valid> = { ...valid };
    delete without.followedCompanyNotificationsEnabled;
    expect(jobSeekerProfileSchema.safeParse(without).success).toBe(false);
  });

  // A missing pause must not read as "off": the card would then hide the mail switches of a user
  // whose mails are on.
  it.each([
    "topMatchMailEnabled",
    "matchSummaryMailEnabled",
  ] as const)(
    "rejects when %s is missing (contract drift, ADR 0164)",
    (key) => {
      const without: Partial<typeof valid> = { ...valid };
      delete without[key];
      expect(jobSeekerProfileSchema.safeParse(without).success).toBe(false);
    }
  );

  // #1665: during a release the page can meet a backend that has no report switch, and whose report is therefore on.
  it("reads the report as on when its switch is missing, and keeps it as sent", () => {
    const without: Partial<typeof valid> = { ...valid };
    delete without.periodicReportMailEnabled;
    expect(jobSeekerProfileSchema.parse(without).periodicReportMailEnabled).toBe(true);
    expect(jobSeekerProfileSchema.parse({ ...valid, periodicReportMailEnabled: false }).periodicReportMailEnabled).toBe(false);
    expect(jobSeekerProfileSchema.safeParse({ ...valid, periodicReportMailEnabled: null }).success).toBe(false);
  });

  // #2413, #1665: a consent the response does not carry is not given.
  describe.each([
    "notificationMailConsentEnabled",
    "criterionAdMailConsentEnabled",
    "goodMatchReportMailEnabled",
    "topMatchReportMailEnabled",
  ] as const)("%s", (consent) => {
    it("reads as not given when it is missing", () => {
      const without: Partial<typeof valid> = { ...valid };
      delete without[consent];
      const parsed = jobSeekerProfileSchema.safeParse(without);
      expect(parsed.success).toBe(true);
      expect(parsed.data?.[consent]).toBe(false);
    });

    it.each([true, false])("keeps %s as sent", (value) => {
      const parsed = jobSeekerProfileSchema.safeParse({ ...valid, [consent]: value });
      expect(parsed.data?.[consent]).toBe(value);
    });

    it.each(["true", 1, null])("rejects %o", (value) => {
      expect(jobSeekerProfileSchema.safeParse({ ...valid, [consent]: value }).success).toBe(false);
    });
  });

  it("accepts digestCadence Daily and Weekly (wire enum-värden)", () => {
    expect(
      jobSeekerProfileSchema.safeParse({ ...valid, digestCadence: "Daily" })
        .success
    ).toBe(true);
    expect(
      jobSeekerProfileSchema.safeParse({ ...valid, digestCadence: "Weekly" })
        .success
    ).toBe(true);
  });

  it("rejects an unknown digestCadence (strikt enum, ej svensk etikett/ordinal)", () => {
    // Svenska etiketter (Veckovis) och ordinaler (0/1) lever aldrig på wire.
    expect(
      jobSeekerProfileSchema.safeParse({ ...valid, digestCadence: "Veckovis" })
        .success
    ).toBe(false);
    expect(
      jobSeekerProfileSchema.safeParse({ ...valid, digestCadence: 1 }).success
    ).toBe(false);
  });

  // TD-115: emailNotifications/weeklySummary were retired from the profile schema
  // (they gated no email path). The schema is non-strict (ADR 0020 §4) so a leftover
  // key in a pre-TD-115 wire payload is simply ignored — no rejection test applies.

  it("rejects when createdAt missing", () => {
    const withoutCreatedAt: Partial<typeof valid> = { ...valid };
    delete withoutCreatedAt.createdAt;
    expect(jobSeekerProfileSchema.safeParse(withoutCreatedAt).success).toBe(
      false
    );
  });
});
