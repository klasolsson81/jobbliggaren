import { z } from "zod";
import { isValidId } from "@/lib/validation/guid";
import { readableInstantSchema } from "./_helpers";

/**
 * One row of the public lists, `/lediga-jobb` (ADR 0176 F5) and `/junior` (ADR 0186): seven members and no other (#2513).
 * Strict on purpose, unlike the job page's schema: a member the backend adds is a decision for ADR 0166 D10 trigger 10,
 * so it must stop the page rather than slip into it unread. `PublicJobAdCatalogueBoundaryTests` holds these keys equal
 * to `PublicJobAdListRowDto`, so a drift fails a build and never a production page.
 */
export const publicJobAdListRowSchema = z
  .object({
    id: z.string().refine(isValidId),
    title: z.string(),
    companyName: z.string(),
    municipalityName: z.string().nullable(),
    regionName: z.string().nullable(),
    publishedAt: readableInstantSchema,
    expiresAt: readableInstantSchema.nullable(),
  })
  .strict();
export type PublicJobAdListRow = z.infer<typeof publicJobAdListRowSchema>;
