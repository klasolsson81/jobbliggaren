import { z } from "zod";
import { CONCEPT_ID_PATTERN } from "./job-ads";

/**
 * One option on one axis of a public list (#2297, #2394): a taxonomy concept, its name and the list's ads behind it. A
 * chosen value that no ad carries comes back with a count of 0. Strict: `PublicJuniorItJobAdsBoundaryTests` holds these
 * keys and the options' equal to the API's.
 */
export const publicJobAdOptionSchema = z
  .object({
    conceptId: z.string().regex(CONCEPT_ID_PATTERN),
    name: z.string(),
    count: z.number().int().nonnegative(),
  })
  .strict();
export type PublicJobAdOption = z.infer<typeof publicJobAdOptionSchema>;

/** The options of the five valued axes, each counted under the other axes, and the number of distans ads. */
export const publicJobAdOptionsSchema = z
  .object({
    municipalities: z.array(publicJobAdOptionSchema),
    regions: z.array(publicJobAdOptionSchema),
    occupationGroups: z.array(publicJobAdOptionSchema),
    employmentTypes: z.array(publicJobAdOptionSchema),
    worktimeExtents: z.array(publicJobAdOptionSchema),
    remote: z.number().int().nonnegative(),
  })
  .strict();
export type PublicJobAdOptions = z.infer<typeof publicJobAdOptionsSchema>;
