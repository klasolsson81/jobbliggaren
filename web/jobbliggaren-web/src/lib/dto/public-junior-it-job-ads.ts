import { z } from "zod";
import { pagedResultWithTotalPages } from "./_helpers";
import { publicJobAdListRowSchema } from "./public-job-ad-list-row";
import { publicJobAdOptionsSchema } from "./public-job-ad-options";

/**
 * One page of the open junior IT list (`GET /api/v1/public/job-ads/junior`, ADR 0186), the options, and whether the whole list meets the floor for indexing (ADR 0166, the
 * Amendment 2026-11-22). The floor's outcome is required: an answer without it is unreadable, so the page is an outage
 * and never `index`.
 */
export const publicJuniorItJobAdsPageSchema = z
  .object({
    rows: pagedResultWithTotalPages(publicJobAdListRowSchema).strict(),
    options: publicJobAdOptionsSchema,
    floorHolds: z.boolean(),
  })
  .strict();
export type PublicJuniorItJobAdsPage = z.infer<typeof publicJuniorItJobAdsPageSchema>;
