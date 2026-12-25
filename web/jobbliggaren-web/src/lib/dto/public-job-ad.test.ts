import { describe, expect, it } from "vitest";
import { publicJobAdDtoSchema } from "./public-job-ad";

const WIRE = {
  id: "0b0b0b0b-1111-4222-8333-444444444444",
  title: "Sjuksköterska",
  companyName: "Region Exempel",
  description: "Vi söker en sjuksköterska.",
  url: "https://arbetsformedlingen.se/platsbanken/annonser/1",
  publishedAt: "2026-10-01T08:00:00+00:00",
  expiresAt: "2026-11-01T08:00:00+00:00",
  municipalityConceptId: "m1",
  municipalityName: "Kommunen",
  regionConceptId: "r1",
  regionName: "Länet",
  occupationGroupConceptId: "o1",
  occupationGroupName: "Gruppen",
  employmentTypeConceptId: "e1",
  worktimeExtentConceptId: "w1",
  applicationUrl: "https://jobb.example.se/ansok/1",
  requirementQuotes: { required: ["Du har svensk legitimation."], merits: ["Körkort är meriterande."] },
};

describe("publicJobAdDtoSchema", () => {
  it("reads the fourteen members the page uses and strips the rest of the wire (the three unread concept ids among them)", () => {
    const parsed = publicJobAdDtoSchema.parse(WIRE);

    expect(Object.keys(WIRE)).toHaveLength(17);
    expect(Object.keys(parsed).sort()).toEqual(
      [
        "companyName",
        "description",
        "expiresAt",
        "id",
        "publishedAt",
        "title",
        "url",
        "applicationUrl",
        "municipalityName",
        "regionName",
        "occupationGroupName",
        "employmentTypeConceptId",
        "worktimeExtentConceptId",
        "requirementQuotes",
      ].sort()
    );
    for (const unread of ["occupationGroupConceptId", "municipalityConceptId", "regionConceptId"]) {
      expect(unread in parsed).toBe(false);
    }
  });

  it("accepts a null name (an id the snapshot does not know) and an employment id the catalogue does not know", () => {
    const parsed = publicJobAdDtoSchema.parse({
      ...WIRE,
      municipalityName: null,
      regionName: null,
      occupationGroupName: null,
      employmentTypeConceptId: "drifted_id",
      worktimeExtentConceptId: null,
    });
    expect(parsed.municipalityName).toBeNull();
    expect(parsed.occupationGroupName).toBeNull();
    expect(parsed.employmentTypeConceptId).toBe("drifted_id");
  });

  it("strips a member nobody asked for, so a field added to the wire later cannot reach the page", () => {
    const parsed = publicJobAdDtoSchema.parse({
      ...WIRE,
      contacts: [{ name: "Anna", email: "a@example.test" }],
      organizationNumber: "5560000000",
      rawPayload: "{}",
      extractedTerms: ["x"],
    });

    expect(JSON.stringify(parsed)).not.toMatch(/Anna|a@example|5560000000|rawPayload|extractedTerms|contacts/);
  });

  it("reads the occupation group's name as the wire sends it, and refuses one that is not a string", () => {
    expect(publicJobAdDtoSchema.parse(WIRE).occupationGroupName).toBe("Gruppen");
    expect(publicJobAdDtoSchema.safeParse({ ...WIRE, occupationGroupName: 7 }).success).toBe(false);
  });

  it("parses a wire without the occupation group's name, which then reads as undefined", () => {
    const { occupationGroupName: _omitted, ...withoutGroupName } = WIRE;

    const parsed = publicJobAdDtoSchema.parse(withoutGroupName);

    expect(parsed.occupationGroupName).toBeUndefined();
  });

  it("reads the requirement quotes as the wire sends them: both lists, one empty list, or null", () => {
    expect(publicJobAdDtoSchema.parse(WIRE).requirementQuotes).toEqual(WIRE.requirementQuotes);
    const oneList = { required: ["Du har svensk legitimation."], merits: [] };
    expect(publicJobAdDtoSchema.parse({ ...WIRE, requirementQuotes: oneList }).requirementQuotes).toEqual(oneList);
    expect(publicJobAdDtoSchema.parse({ ...WIRE, requirementQuotes: null }).requirementQuotes).toBeNull();
  });

  it("parses an older API's wire without the requirement quotes, which then read as no quotes", () => {
    const { requirementQuotes: _omitted, ...olderWire } = WIRE;

    expect(publicJobAdDtoSchema.parse(olderWire).requirementQuotes ?? null).toBeNull();
  });

  it.each([
    ["a string", "Du har svensk legitimation."],
    ["one bare list", ["Du har svensk legitimation."]],
    ["a missing list", { required: ["Du har svensk legitimation."] }],
    ["a null list", { required: ["Du har svensk legitimation."], merits: null }],
    ["a quote that is not a string", { required: ["Du har svensk legitimation.", 7], merits: [] }],
  ])("reads requirement quotes of another shape (%s) as null, and the rest of the ad as sent", (_label, requirementQuotes) => {
    const parsed = publicJobAdDtoSchema.parse({ ...WIRE, requirementQuotes });

    expect(parsed).toEqual({ ...publicJobAdDtoSchema.parse(WIRE), requirementQuotes: null });
  });

  it("strips a member added to the requirement quotes later", () => {
    const requirementQuotes = { ...WIRE.requirementQuotes, contact: "Anna" };

    expect(publicJobAdDtoSchema.parse({ ...WIRE, requirementQuotes }).requirementQuotes).toEqual(WIRE.requirementQuotes);
  });

  it("accepts an ad with no deadline", () => {
    expect(publicJobAdDtoSchema.parse({ ...WIRE, expiresAt: null }).expiresAt).toBeNull();
  });

  it.each(["javascript:alert(1)", "data:text/html,x", "vbscript:x", "//evil.test", "ftp://x.test"])(
    "refuses the url %s, which would end up in an href",
    (url) => {
      expect(publicJobAdDtoSchema.safeParse({ ...WIRE, url }).success).toBe(false);
    }
  );

  it("reads the application link as the wire sends it, a null as null, and a wire without it as undefined", () => {
    expect(publicJobAdDtoSchema.parse(WIRE).applicationUrl).toBe("https://jobb.example.se/ansok/1");
    expect(publicJobAdDtoSchema.parse({ ...WIRE, applicationUrl: null }).applicationUrl).toBeNull();
    const { applicationUrl: _omitted, ...withoutApplicationUrl } = WIRE;
    expect(publicJobAdDtoSchema.parse(withoutApplicationUrl).applicationUrl).toBeUndefined();
  });

  it.each(["", "javascript:alert(1)", "data:text/html,x", "//evil.test", "ftp://x.test", "mailto:a@example.test"])(
    "refuses the application link %s, which would end up in an href",
    (applicationUrl) => {
      expect(publicJobAdDtoSchema.safeParse({ ...WIRE, applicationUrl }).success).toBe(false);
    }
  );

  it.each([
    ["an id that is not a GUID", { id: "not-a-guid" }],
    ["a date that does not read", { publishedAt: "yesterday" }],
    ["a missing title", { title: undefined }],
    ["a missing description", { description: undefined }],
  ])("refuses %s", (_label, patch) => {
    expect(publicJobAdDtoSchema.safeParse({ ...WIRE, ...patch }).success).toBe(false);
  });
});
