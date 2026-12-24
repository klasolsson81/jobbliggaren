import { z } from "zod";
import { CONCEPT_ID_PATTERN } from "@/lib/dto/job-ads";
import { readableInstantSchema } from "./_helpers";

/**
 * The job market figures (`GET /api/v1/insights/job-market`, #2485). The API owns the privacy floor: a number under 10,
 * and a larger one that would give a small one away, arrive as a state without a value, and the page never works either
 * out. An answer that does not match, or whose week lists do not line up with `weeks`, is unreadable, so the page is an
 * outage and never a wrong number.
 */
const cellSchema = z.discriminatedUnion("state", [
  z.object({ state: z.literal("exact"), value: z.number().int().nonnegative() }).strict(),
  z.object({ state: z.literal("belowThreshold") }).strict(),
  z.object({ state: z.literal("withheld") }).strict(),
]);
export type InsightsCell = z.infer<typeof cellSchema>;

const weekSchema = z
  .object({
    isoYear: z.number().int(),
    isoWeek: z.number().int().min(1).max(53),
    startDate: z.iso.date(),
    endDate: z.iso.date(),
  })
  .strict();
export type InsightsWeek = z.infer<typeof weekSchema>;

const occupationGroupSchema = z
  .object({
    conceptId: z.string().regex(CONCEPT_ID_PATTERN),
    name: z.string().min(1),
    newAds: z.number().int().nonnegative(),
    hasPublicFilter: z.boolean(),
  })
  .strict();
export type InsightsOccupationGroup = z.infer<typeof occupationGroupSchema>;

const topGroupsSchema = z.array(occupationGroupSchema).max(10);
const adsSchema = z.object({ newAds: cellSchema, remoteAds: cellSchema }).strict();

const regionSchema = z
  .object({
    conceptId: z.string().regex(CONCEPT_ID_PATTERN),
    name: z.string().min(1),
    weekly: z.array(cellSchema),
    period: cellSchema,
    topOccupationGroups: topGroupsSchema,
  })
  .strict();
export type InsightsRegion = z.infer<typeof regionSchema>;

export const jobMarketInsightsSchema = z
  .object({
    computedAt: readableInstantSchema,
    weeks: z.array(weekSchema).min(2),
    period: z
      .object({ startDate: z.iso.date(), endDate: z.iso.date(), weekCount: z.number().int().positive() })
      .strict(),
    national: z
      .object({ weekly: z.array(adsSchema), period: adsSchema, topOccupationGroups: topGroupsSchema })
      .strict(),
    regions: z.array(regionSchema).min(1),
    unspecifiedRegion: z.object({ weekly: z.array(cellSchema), period: cellSchema }).strict(),
  })
  .strict()
  .refine(
    ({ weeks, period, national, regions, unspecifiedRegion }) =>
      period.weekCount <= weeks.length &&
      [national.weekly, unspecifiedRegion.weekly, ...regions.map((region) => region.weekly)].every(
        (weekly) => weekly.length === weeks.length
      ),
    { message: "the week lists do not line up with weeks" }
  );
export type JobMarketInsights = z.infer<typeof jobMarketInsightsSchema>;
