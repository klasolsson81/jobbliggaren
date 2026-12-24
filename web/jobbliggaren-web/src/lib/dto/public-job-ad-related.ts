import { z } from "zod";
import { isValidId } from "@/lib/validation/guid";
import { readableInstantSchema } from "./_helpers";

/**
 * One row of the related ads: the public lists' row without the last application day, which the section does not show
 * (#2513). Six members and no other.
 */
export const publicJobAdSummarySchema = z
  .object({
    id: z.string().refine(isValidId),
    title: z.string(),
    companyName: z.string(),
    municipalityName: z.string().nullable(),
    regionName: z.string().nullable(),
    publishedAt: readableInstantSchema,
  })
  .strict();
export type PublicJobAdSummary = z.infer<typeof publicJobAdSummarySchema>;

/**
 * The related ads under a public job page (`GET /api/v1/public/job-ads/{id}/related`, ADR 0182): one member, `items`.
 * Strict at both levels: a member the backend adds is a decision for ADR 0166 D10 trigger 15, so it must drop the
 * section rather than slip into it unread. `PublicJobAdRelatedBoundaryTests` holds both to the API's types.
 */
export const publicJobAdRelatedSchema = z.object({ items: z.array(publicJobAdSummarySchema) }).strict();
export type PublicJobAdRelated = z.infer<typeof publicJobAdRelatedSchema>;
