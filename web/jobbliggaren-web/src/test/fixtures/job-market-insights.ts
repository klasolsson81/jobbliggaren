import type { InsightsCell, InsightsOccupationGroup, JobMarketInsights } from "@/lib/dto/job-market-insights";

export const exactly = (value: number): InsightsCell => ({ state: "exact", value });
export const BELOW: InsightsCell = { state: "belowThreshold" };
export const WITHHELD: InsightsCell = { state: "withheld" };

const WEEKS = 12;
const day = (offset: number) => new Date(Date.UTC(2026, 8, 28 + offset)).toISOString().slice(0, 10);
const weekly = (first: number, step: number) => Array.from({ length: WEEKS }, (_, i) => exactly(first + i * step));

export const NURSES: InsightsOccupationGroup = {
  conceptId: "Z8ci_bBE_tmx",
  name: "Grundutbildade sjuksköterskor",
  newAds: 2950,
  hasPublicFilter: true,
};
/** A group the open list does not offer as a filter. */
export const ASSISTANTS: InsightsOccupationGroup = {
  conceptId: "sq3e_WVv_Fjd",
  name: "Personliga assistenter",
  newAds: 1023,
  hasPublicFilter: false,
};

/** An answer in the contract's shape: weeks 40 to 51 of 2026, three län, the period weeks 46 to 49, and each of the three cell states. */
export function jobMarketInsightsFixture(): JobMarketInsights {
  return {
    computedAt: "2026-12-24T03:40:12Z",
    weeks: Array.from({ length: WEEKS }, (_, i) => ({
      isoYear: 2026,
      isoWeek: 40 + i,
      startDate: day(i * 7),
      endDate: day(i * 7 + 6),
    })),
    period: { startDate: "2026-11-09", endDate: "2026-12-06", weekCount: 4 },
    national: {
      weekly: Array.from({ length: WEEKS }, (_, i) => ({ newAds: exactly(13_100 - i * 100), remoteAds: exactly(600) })),
      period: { newAds: exactly(48_600), remoteAds: exactly(2_430) },
      topOccupationGroups: [NURSES, ASSISTANTS],
    },
    regions: [
      {
        conceptId: "K8iD_VQv_2BA",
        name: "Gotlands län",
        weekly: [...weekly(60, 1).slice(0, 10), WITHHELD, BELOW],
        period: WITHHELD,
        topOccupationGroups: [],
      },
      {
        conceptId: "CifL_Rzy_Mku",
        name: "Stockholms län",
        weekly: weekly(3000, 20),
        period: exactly(12_760),
        topOccupationGroups: [{ ...NURSES, newAds: 790 }, { ...ASSISTANTS, newAds: 274 }],
      },
      {
        conceptId: "CaRE_1nn_cSU",
        name: "Skåne län",
        weekly: weekly(1500, -10),
        period: exactly(5_620),
        topOccupationGroups: [{ ...NURSES, newAds: 348 }],
      },
    ],
    unspecifiedRegion: { weekly: [...weekly(200, 0).slice(0, 11), WITHHELD], period: exactly(800) },
  };
}
