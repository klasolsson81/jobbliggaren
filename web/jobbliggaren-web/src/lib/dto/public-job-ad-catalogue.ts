import { z } from "zod";
import { pagedResultWithTotalPages } from "./_helpers";
import { publicJobAdListRowSchema } from "./public-job-ad-list-row";
import { publicJobAdOptionsSchema } from "./public-job-ad-options";

/**
 * One page of the public catalogue (`GET /api/v1/public/job-ads/catalogue`, ADR 0176) and what the visitor can filter it
 * on (#2394): the five keys of `PagedResult<T>`, no stamp, and the options. `totalPages` is 0 on a list without an ad.
 */
export const publicJobAdCataloguePageSchema = z
  .object({
    rows: pagedResultWithTotalPages(publicJobAdListRowSchema).strict(),
    options: publicJobAdOptionsSchema,
  })
  .strict();
export type PublicJobAdCataloguePage = z.infer<typeof publicJobAdCataloguePageSchema>;
