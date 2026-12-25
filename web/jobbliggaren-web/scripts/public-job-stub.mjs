/**
 * The stub backend of the public job page, its related ads, the sitemap's job parts and the public catalogue (ADR 0165,
 * ADR 0182, ADR 0174 and ADR 0176, SEO epic #2090). One stub, two readers:
 *
 * - `public-job-smoke.mjs` asserts the HTTP contract against it, and sets the modes below to reach every outcome.
 * - `lighthouse-server.mjs` serves the pages Lighthouse measures from it, in the default mode, so a measured page is
 *   the page the smoke asserts on.
 *
 * It answers the detail by id, so those cases are fixed: a listed ad, one with the employer's application page (#2214
 * PR 1b), an ended and an erased one (both 410), an unknown
 * one, the budget (429), an outage (500), and the two races where the render's read disagrees with the probe's. It
 * answers the sitemap's parts in a mode a check sets: the ids, an outage, the budget, its own 503, ids in the wrong case,
 * or an answer held past the web's timeout. It answers the catalogue's pages in a mode too: three pages of rows with
 * production's number of options on each axis (#2394), a kommun with no ad, an unknown or withheld value and a page past
 * the end (the API's 404), an empty catalogue, the budget, its own 503, an outage, or an answer held past the web's
 * timeout. It answers the related ads
 * in a mode too: five rows under the listed ad and none under the one without a kommun, the budget, an outage, a row
 * with a member beyond the six, or an answer held past the web's 2-second timeout. It answers the open junior IT list
 * (ADR 0186, #2297) in a mode too: three pages of rows with the box's number of options on each axis, filtered by
 * kommun, a known kommun with no ad, an unknown value (the API's 404), an empty list, the budget or an outage. It answers
 * the job market figures and their CSV files (#2485) in a mode too: realistic made-up figures, nothing computed (the API's
 * 503), or an outage. Any other path is a 401.
 */
import { readFileSync } from "node:fs";
import { createServer } from "node:http";

export const ID = {
  listed: "11111111-1111-4111-8111-111111111111",
  ended: "22222222-2222-4222-8222-222222222222",
  erased: "33333333-3333-4333-8333-333333333333",
  unknown: "44444444-4444-4444-8444-444444444444",
  budget: "55555555-5555-4555-8555-555555555555",
  outage: "66666666-6666-4666-8666-666666666666",
  raceOutage: "77777777-7777-4777-8777-777777777777",
  raceEnded: "88888888-8888-4888-8888-888888888888",
  /** Listed, but with no resolved kommun: no JobPosting, still indexable (ADR 0171). Nothing to quote either (ADR 0213). */
  listedNoKommun: "99999999-9999-4999-8999-999999999999",
  /** Listed, with the employer's application page as the backend's gate admitted it: the head ends with Ansök. Quotes requirements only. */
  listedApply: "12121212-1212-4212-8212-121212121212",
  /** Hex digits that have a case, for the upper-case redirect; no read is ever made for it. */
  hexCase: "abcdefab-abcd-4abc-8abc-abcdefabcdef",
};

/**
 * What the API's reader quotes from the stub ad (ADR 0213), invented here: one quote near the longest the API sends (320
 * characters), and one short. Each is an exact part of the description below, as on the wire.
 */
export const REQUIREMENT_QUOTES = {
  required: [
    "Du har svensk legitimation som sjuksköterska.",
    "Vi kräver att du har minst två års erfarenhet av att arbeta självständigt på en mottagning med många besök, att du är van vid att prioritera när flera patienter behöver hjälp samtidigt och att du dokumenterar ditt arbete så noggrant att en kollega kan ta över utan att behöva ställa några frågor till dig.",
    "B-körkort",
  ],
  merits: [
    "Det är meriterande om du har specialistutbildning till distriktssköterska.",
    "Erfarenhet av rådgivning per telefon är ett plus.",
  ],
};

export const AD = {
  id: ID.listed,
  title: "Sjuksköterska till vårdcentral",
  companyName: "Region Exempel",
  description: [
    "Om tjänsten",
    "Vi söker dig som vill arbeta med primärvård.",
    "Din profil",
    `${REQUIREMENT_QUOTES.required[0]} ${REQUIREMENT_QUOTES.required[1]}`,
    `- ${REQUIREMENT_QUOTES.required[2]}\n- Datorvana`,
    REQUIREMENT_QUOTES.merits.join(" "),
  ].join("\n\n"),
  url: "https://arbetsformedlingen.se/platsbanken/annonser/1",
  publishedAt: "2026-10-01T08:00:00+00:00",
  expiresAt: "2026-11-01T08:00:00+00:00",
  municipalityConceptId: "AvNB_uwa_6n6",
  municipalityName: "Stockholm",
  regionConceptId: "CifL_Rzy_Mku",
  regionName: "Stockholms län",
  occupationGroupConceptId: "Z8ci_bBE_tmx",
  occupationGroupName: "Grundutbildade sjuksköterskor",
  employmentTypeConceptId: "gro4_cWF_6D7", // Vikariat
  worktimeExtentConceptId: "6YE1_gAC_R2G", // Heltid
  applicationUrl: null,
  requirementQuotes: REQUIREMENT_QUOTES,
};

/** The application page `ID.listedApply` carries. */
export const APPLICATION_PAGE = "https://jobb.example.se/ansok/1";

const GONE_BODY = JSON.stringify({ title: "Annonsen är inte längre tillgänglig.", status: 410 });

/** Every request the stub saw, in order: { method, path, headers }. */
export const seen = [];
const hitsByAd = new Map();

/** The sitemap parts' ids, each in the part its first hex digit puts it in (0–7 → 1, 8–f → 2; ADR 0174). */
const LISTED_IDS = { 1: [ID.listed], 2: [ID.listedNoKommun] };
/** How the stub answers a sitemap part; a check sets it, and the checks reset it to "ok". */
export const listedIds = { mode: "ok" };

function answerListedIds(url, res, send) {
  const part = Number(url.searchParams.get("part"));
  const ids = LISTED_IDS[part] ?? [];
  switch (listedIds.mode) {
    case "ok":
      return send(200, JSON.stringify({ ids }));
    case "upperCase":
      // Today's API cannot send this (System.Text.Json writes a Guid in lower case); a later API release could.
      // An id with hex letters, so the upper-case form is a different string.
      return send(200, JSON.stringify({ ids: [ID.hexCase.toUpperCase()] }));
    case "budget":
      return send(429, "{}", { "retry-after": "9" });
    case "unavailable":
      return send(503, "", { "retry-after": "60" });
    case "timeout": {
      // Held past the web's 5-second timeout, so only the web's own clock can end the read.
      const held = setTimeout(() => {
        if (!res.destroyed) send(200, JSON.stringify({ ids }));
      }, 7_000);
      res.on("close", () => clearTimeout(held));
      return undefined;
    }
    default:
      return send(500, "{}");
  }
}

/** The catalogue's rows by page: 41 listed ads, so three pages, the last of them short. */
const CATALOGUE_TOTAL = 41;
export const catalogueRow = (n) => ({
  id: `aaaaaaaa-0000-4000-8000-${String(n).padStart(12, "0")}`,
  title: `Undersköterska ${n}`,
  companyName: "Kommun Exempel",
  municipalityName: n % 2 === 0 ? "Umeå" : null,
  regionName: "Västerbottens län",
  publishedAt: "2026-10-01T08:00:00+00:00",
  expiresAt: n % 4 === 0 ? null : "2026-12-10T22:59:59+00:00",
});
/**
 * The catalogue's options at production size, so a measured page carries the form real visitors load (#2394): every
 * kommun, län and occupation group the API can offer, by the names in the taxonomy file it is seeded from. The three
 * withheld groups are `OccupationGroupsWithoutPublicFilter`'s. The counts are made up, and no kommun but the first two
 * has a row here; Ödeshög carries none at all.
 */
const TAXONOMY = JSON.parse(
  readFileSync(new URL("../../../src/Jobbliggaren.Infrastructure/Taxonomy/taxonomy-snapshot.json", import.meta.url), "utf8").replace(/^\uFEFF/, "")
);
export const WITHHELD_GROUPS = ["sq3e_WVv_Fjd", "XW9L_tA9_WaX", "BWwk_fYX_S5B"];
const EMPTY_KOMMUN = "Ödeshög";
const counted = ({ conceptId, label }, i) => ({ conceptId, name: label, count: label === EMPTY_KOMMUN ? 0 : 1 + ((i * 37) % 900) });
const uniqueById = (concepts) => [...new Map(concepts.map((c) => [c.conceptId, c])).values()];
export const CATALOGUE_OPTIONS = {
  municipalities: uniqueById(TAXONOMY.regions.flatMap((r) => r.municipalities)).map(counted),
  regions: TAXONOMY.regions.map(counted),
  occupationGroups: uniqueById(TAXONOMY.occupationFields.flatMap((f) => f.occupationGroups))
    .filter((g) => !WITHHELD_GROUPS.includes(g.conceptId))
    .map(counted),
  employmentTypes: [
    ["PFZr_Syz_cUq", "Vanlig anställning"],
    ["kpPX_CNN_gDU", "Tillsvidareanställning (inkl. eventuell provanställning)"],
    ["1paU_aCR_nGn", "Behovsanställning"],
    ["sTu5_NBQ_udq", "Tidsbegränsad anställning"],
    ["Jh8f_q9J_pbJ", "Sommarjobb / feriejobb"],
    ["EBhX_Qm2_8eX", "Säsongsanställning"],
    ["gro4_cWF_6D7", "Vikariat"],
  ].map(([conceptId, label], i) => counted({ conceptId, label }, i)),
  worktimeExtents: [
    ["6YE1_gAC_R2G", "Heltid"],
    ["947z_JGS_Uk2", "Deltid"],
  ].map(([conceptId, label], i) => counted({ conceptId, label }, i)),
  remote: 710,
};
export const CATALOGUE_EMPTY_PLACE = CATALOGUE_OPTIONS.municipalities.find((m) => m.name === EMPTY_KOMMUN);
/** One value on every catalogue axis but kommun, which the checks choose themselves. */
export const CATALOGUE_AXIS_VALUES = {
  region: CATALOGUE_OPTIONS.regions[0].conceptId,
  occupationGroup: CATALOGUE_OPTIONS.occupationGroups[0].conceptId,
  employmentType: CATALOGUE_OPTIONS.employmentTypes[0].conceptId,
  worktimeExtent: CATALOGUE_OPTIONS.worktimeExtents[0].conceptId,
};
const NO_OPTIONS = { municipalities: [], regions: [], occupationGroups: [], employmentTypes: [], worktimeExtents: [], remote: 0 };
/** How the stub answers a catalogue page; a check sets it, and the checks reset it to "ok". */
export const catalogue = { mode: "ok" };

/** The API's NoSuchValue: a value its taxonomy does not know, or does not offer as a filter, is a 404 before any read. */
function namesUnknownValue(url, options) {
  return [
    ["municipality", options.municipalities],
    ["region", options.regions],
    ["occupationGroup", options.occupationGroups],
    ["employmentType", options.employmentTypes],
    ["worktimeExtent", options.worktimeExtents],
  ].some(([axis, values]) => {
    const chosen = url.searchParams.get(axis);
    return chosen !== null && !values.some((v) => v.conceptId === chosen);
  });
}

function answerCatalogue(url, res, send) {
  const page = Number(url.searchParams.get("page"));
  switch (catalogue.mode) {
    case "ok": {
      if (!Number.isInteger(page) || page < 1) return send(400, "{}");
      if (namesUnknownValue(url, CATALOGUE_OPTIONS)) return send(404, "");
      const total = url.searchParams.get("municipality") === CATALOGUE_EMPTY_PLACE.conceptId ? 0 : CATALOGUE_TOTAL;
      const pages = Math.ceil(total / 20);
      if (page > Math.max(1, pages)) return send(404, "");
      const from = (page - 1) * 20 + 1;
      const items = Array.from({ length: Math.min(20, total - from + 1) }, (_, i) => catalogueRow(from + i));
      return send(
        200,
        JSON.stringify({ rows: { items, totalCount: total, page, pageSize: 20, totalPages: pages }, options: CATALOGUE_OPTIONS })
      );
    }
    case "empty":
      return send(
        200,
        JSON.stringify({ rows: { items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 }, options: NO_OPTIONS })
      );
    case "budget":
      return send(429, "{}", { "retry-after": "9" });
    case "unavailable":
      return send(503, "", { "retry-after": "60" });
    case "timeout": {
      const held = setTimeout(() => {
        if (!res.destroyed) send(200, "{}");
      }, 7_000);
      res.on("close", () => clearTimeout(held));
      return undefined;
    }
    default:
      return send(500, "{}");
  }
}

/** The related rows under the listed ad: five employers, one row each, the last with no place (ADR 0182). */
export const relatedRow = (n) => ({
  id: `bbbbbbbb-0000-4000-8000-${String(n).padStart(12, "0")}`,
  title: `Distriktssköterska ${n}`,
  companyName: `Vårdgivare ${n} AB`,
  municipalityName: n < 3 ? "Stockholm" : n < 5 ? "Solna" : null,
  regionName: n < 5 ? "Stockholms län" : null,
  publishedAt: `2026-10-0${n}T08:00:00+00:00`,
});
/** How the stub answers the related ads; a check sets it, and the checks reset it to "ok". */
export const related = { mode: "ok" };

function answerRelated(id, res, send) {
  const items = id === ID.listed ? [1, 2, 3, 4, 5].map(relatedRow) : [];
  switch (related.mode) {
    case "ok":
      return id === ID.listed || id === ID.listedNoKommun || id === ID.listedApply
        ? send(200, JSON.stringify({ items }))
        : send(404, "{}");
    case "budget":
      return send(429, "{}", { "retry-after": "9" });
    case "tooWide":
      return send(200, JSON.stringify({ items: [{ ...relatedRow(1), description: "En text som aldrig får visas." }] }));
    case "timeout": {
      // Held past the web's 2-second timeout, so only the web's own clock can end the read.
      const held = setTimeout(() => {
        if (!res.destroyed) send(200, JSON.stringify({ items }));
      }, 7_000);
      res.on("close", () => clearTimeout(held));
      return undefined;
    }
    default:
      return send(500, "{}");
  }
}

/**
 * The junior IT list's kommuner and rows. Its rows are in the three named kommuner; the options carry the box's number of
 * values on each axis (its counts-only reading of 2026-12-06: 28 kommuner, 16 län, 2 distans ads, and the field's 12
 * groups, 5 employment types and 2 worktime extents), so a measured page renders the form at production size. 48 listed
 * ads in all, three pages: too few for the floor, so this list answers `floorHolds: false`.
 */
const OTHER_KOMMUNER = [
  "Malmö", "Uppsala", "Linköping", "Örebro", "Västerås", "Helsingborg", "Norrköping", "Jönköping", "Umeå", "Lund",
  "Borås", "Sundsvall", "Gävle", "Eskilstuna", "Södertälje", "Karlstad", "Täby", "Växjö", "Halmstad", "Luleå",
  "Trollhättan", "Kalmar", "Kristianstad", "Skövde", "Falun",
].map((name, i) => ({ conceptId: `stub_kommun_${String(i + 1).padStart(2, "0")}`, name, count: 1 }));
export const JUNIOR_PLACES = [
  { conceptId: "PVZL_BQT_XtL", name: "Göteborg", count: 9 },
  { conceptId: "AvNB_uwa_6n6", name: "Stockholm", count: 12 },
  { conceptId: "oYPt_yRA_Smm", name: "Östersund", count: 2 },
  ...OTHER_KOMMUNER,
];
/** The same kommuner at the floor's size: 128 listed ads, enough for a floor that holds (ADR 0166, the Amendment 2026-11-22). */
export const JUNIOR_PLACES_AT_FLOOR = [
  { conceptId: "PVZL_BQT_XtL", name: "Göteborg", count: 41 },
  { conceptId: "AvNB_uwa_6n6", name: "Stockholm", count: 60 },
  { conceptId: "oYPt_yRA_Smm", name: "Östersund", count: 2 },
  ...OTHER_KOMMUNER,
];
/** A kommun the taxonomy knows and no listed junior ad names: the API answers it with its options, counted 0. */
export const JUNIOR_EMPTY_PLACE = { conceptId: "stub_kommun_tom", name: "Ödeshög", count: 0 };
const option = (prefix) => (name, i) => ({ conceptId: `${prefix}_${String(i + 1).padStart(2, "0")}`, name, count: 3 + i });
/** One value on each other axis, as the stub's ids; the smoke chooses these. */
export const JUNIOR_AXIS_VALUES = {
  region: "stub_lan_01",
  occupationGroup: "stub_grupp_01",
  employmentType: "stub_form_01",
  worktimeExtent: "stub_omf_01",
};
/** The answer's options: the kommuner as given, and the box's number of values on every other axis. */
export const juniorOptions = (municipalities) => ({
  municipalities,
  regions: [
    "Stockholms län", "Västra Götalands län", "Skåne län", "Uppsala län", "Östergötlands län", "Jönköpings län",
    "Kronobergs län", "Kalmar län", "Hallands län", "Värmlands län", "Örebro län", "Västmanlands län", "Dalarnas län",
    "Gävleborgs län", "Västernorrlands län", "Västerbottens län",
  ].map(option("stub_lan")),
  occupationGroups: [
    "Mjukvaru- och systemutvecklare m.fl.", "Systemanalytiker och IT-arkitekter m.fl.",
    "Utvecklare inom spel och digitala media", "Systemtestare och testledare", "Supporttekniker, IT",
    "Drifttekniker, IT", "Nätverks- och systemtekniker m.fl.", "Systemadministratörer",
    "Informations- och IT-säkerhetsspecialister", "Databas- och nätverksadministratörer", "Webbutvecklare",
    "IT-konsulter inom affärssystem",
  ].map(option("stub_grupp")),
  employmentTypes: ["Vanlig anställning", "Behovsanställning", "Sommarjobb / feriejobb", "Säsongsanställning", "Provanställning"].map(
    option("stub_form")
  ),
  worktimeExtents: ["Heltid", "Deltid"].map(option("stub_omf")),
  remote: 2,
});
export const juniorRow = (n, place = JUNIOR_PLACES[n % 3]) => ({
  id: `cccccccc-0000-4000-8000-${String(n).padStart(12, "0")}`,
  title: `Junior utvecklare ${n}`,
  companyName: `IT-bolag ${n} AB`,
  municipalityName: place.name,
  regionName: null,
  publishedAt: "2026-11-10T08:00:00+00:00",
  expiresAt: n % 4 === 0 ? null : "2026-12-10T22:59:59+00:00",
});
/**
 * How the stub answers the junior IT list; a check sets it, and the checks reset it to "ok". "ok" is the small list, whose
 * floor fails; "atFloor" is the list at the floor's size, whose floor holds.
 */
export const junior = { mode: "ok" };

function answerJunior(url, send) {
  const page = Number(url.searchParams.get("page") ?? "1");
  const kommun = url.searchParams.get("municipality");
  switch (junior.mode) {
    case "ok":
    case "atFloor": {
      if (!Number.isInteger(page) || page < 1) return send(400, "{}");
      const known = junior.mode === "atFloor" ? JUNIOR_PLACES_AT_FLOOR : JUNIOR_PLACES;
      const places = kommun === JUNIOR_EMPTY_PLACE.conceptId ? [...known, JUNIOR_EMPTY_PLACE] : known;
      const options = juniorOptions(places);
      if (namesUnknownValue(url, options)) return send(404, "");
      const place = kommun === null ? null : places.find((p) => p.conceptId === kommun);
      const total = kommun === null ? places.reduce((sum, p) => sum + p.count, 0) : place.count;
      const pages = Math.max(1, Math.ceil(total / 20));
      if (page > pages) return send(404, "");
      const from = (page - 1) * 20 + 1;
      const items = Array.from({ length: Math.max(0, Math.min(20, total - from + 1)) }, (_, i) =>
        juniorRow(from + i, place ?? undefined)
      );
      return send(
        200,
        JSON.stringify({
          rows: { items, totalCount: total, page, pageSize: 20, totalPages: Math.ceil(total / 20) },
          options,
          floorHolds: junior.mode === "atFloor",
        })
      );
    }
    case "empty":
      return send(
        200,
        JSON.stringify({ rows: { items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 }, options: juniorOptions([]), floorHolds: false })
      );
    case "budget":
      return send(429, "{}", { "retry-after": "9" });
    default:
      return send(500, "{}");
  }
}

/**
 * The job market figures (#2485), made up at a realistic size: about 12 000 new ads a week, every län and ten groups in
 * each, by the taxonomy's names. Gotland shows the hidden states: a week under 10 and the larger week hidden with it, and
 * few occupations; Jämtland has no occupation to show. One group has no public filter, so its row carries no link.
 */
const exactCell = (value) => ({ state: "exact", value });
const isoDay = (start, days) => new Date(Date.parse(start) + days * 86_400_000).toISOString().slice(0, 10);
const REGION_ADS = {
  "Stockholms län": 3150, "Västra Götalands län": 2080, "Skåne län": 1490, "Uppsala län": 520, "Östergötlands län": 540,
  "Jönköpings län": 430, "Kronobergs län": 260, "Kalmar län": 270, "Gotlands län": 60, "Blekinge län": 160,
  "Hallands län": 380, "Värmlands län": 310, "Örebro län": 360, "Västmanlands län": 330, "Dalarnas län": 350,
  "Gävleborgs län": 330, "Västernorrlands län": 280, "Jämtlands län": 170, "Västerbottens län": 340,
  "Norrbottens län": 370, "Södermanlands län": 300,
};
const WEEK_SHAPE = [1.02, 1.05, 1.04, 0.99, 0.93, 1.01, 1.06, 1.03, 1.0, 0.97, 0.9, 0.71];
const BIG_GROUPS = [
  "Grundutbildade sjuksköterskor", "Företagssäljare", "Städare", "Mjukvaru- och systemutvecklare m.fl.",
  "Undersköterskor, hemtjänst, hemsjukvård, äldreboende och habilitering", "Vårdbiträden", "Lager- och terminalpersonal",
  "Restaurang- och köksbiträden m.fl.", "Grundskollärare",
];
const ALL_GROUPS = uniqueById(TAXONOMY.occupationFields.flatMap((f) => f.occupationGroups));
const TOP_GROUPS = [
  ...BIG_GROUPS.map((label) => ALL_GROUPS.find((g) => g.label === label)).filter((g) => g !== undefined),
  ...ALL_GROUPS.filter((g) => !BIG_GROUPS.includes(g.label) && !WITHHELD_GROUPS.includes(g.conceptId)),
].slice(0, 9);
TOP_GROUPS.push(ALL_GROUPS.find((g) => g.conceptId === WITHHELD_GROUPS[0]));
const topGroups = (periodAds, howMany = 10) =>
  TOP_GROUPS.slice(0, howMany).map((group, i) => ({
    conceptId: group.conceptId,
    name: group.label,
    newAds: Math.max(10, Math.round(periodAds * (0.062 - i * 0.0045))),
    hasPublicFilter: !WITHHELD_GROUPS.includes(group.conceptId),
  }));
// The period is a fixed block of four weeks, so it can end before the newest week: here two weeks before.
const PERIOD_FIRST = 6;
const inPeriod = (values) => values.slice(PERIOD_FIRST, PERIOD_FIRST + 4).reduce((sum, value) => sum + value, 0);

function jobMarketInsights() {
  const weeks = WEEK_SHAPE.map((_, i) => ({
    isoYear: 2026,
    isoWeek: 40 + i,
    startDate: isoDay("2026-09-28", i * 7),
    endDate: isoDay("2026-09-28", i * 7 + 6),
  }));
  const counts = (size, seed) => WEEK_SHAPE.map((shape, i) => Math.round(size * shape * (1 + (((seed + i) * 7) % 11) / 100)));
  const unspecified = counts(210, 3);
  const national = [...unspecified];
  const regions = TAXONOMY.regions
    .filter(({ label }) => label in REGION_ADS)
    .sort((a, b) => a.label.localeCompare(b.label, "sv"))
    .map(({ conceptId, label }, seed) => {
      const weekly = counts(REGION_ADS[label], seed);
      weekly.forEach((value, i) => (national[i] += value));
      const cells = weekly.map(exactCell);
      if (label === "Gotlands län") {
        cells[11] = { state: "belowThreshold" };
        cells[10] = { state: "withheld" };
      }
      return {
        conceptId,
        name: label,
        weekly: cells,
        period: label === "Gotlands län" ? { state: "withheld" } : exactCell(inPeriod(weekly)),
        topOccupationGroups:
          label === "Jämtlands län" ? [] : topGroups(inPeriod(weekly), label === "Gotlands län" ? 3 : 10),
      };
    });
  // With one län under 10, another cell of the same week is hidden, or the sum would give it away.
  const unspecifiedCells = unspecified.map(exactCell);
  unspecifiedCells[11] = { state: "withheld" };
  const remote = national.map((value, i) => Math.round(value * (0.041 + ((i * 5) % 7) / 1000)));
  return {
    computedAt: "2026-12-24T03:40:12Z",
    weeks,
    period: { startDate: weeks[PERIOD_FIRST].startDate, endDate: weeks[PERIOD_FIRST + 3].endDate, weekCount: 4 },
    national: {
      weekly: national.map((value, i) => ({ newAds: exactCell(value), remoteAds: exactCell(remote[i]) })),
      period: { newAds: exactCell(inPeriod(national)), remoteAds: exactCell(inPeriod(remote)) },
      topOccupationGroups: topGroups(inPeriod(national)),
    },
    regions,
    unspecifiedRegion: { weekly: unspecifiedCells, period: { state: "withheld" } },
  };
}
export const INSIGHTS = jobMarketInsights();
/** Bytes a decoder would change: a BOM, CRLF line ends and a letter outside ASCII. */
export const INSIGHTS_CSV = Buffer.from("\uFEFFvecka;län;nya annonser\r\n2026-W51;Skåne län;1234\r\n", "utf8");
export const INSIGHTS_CSV_FIGURES = {
  "nya-annonser-per-vecka.csv": "new-ads-by-week",
  "nya-annonser-per-lan.csv": "new-ads-by-region-and-week",
  "nya-annonser-per-yrke.csv": "new-ads-by-region-and-occupation-group",
  "andel-distansjobb.csv": "remote-share-by-week",
};
/** How the stub answers the job market figures and their files, and with which; the checks reset the mode to "ok". */
export const insights = { mode: "ok", answer: INSIGHTS };

function answerInsights(url, res, send) {
  if (insights.mode === "unavailable") return send(503, "", { "retry-after": "60" });
  if (insights.mode !== "ok") return send(500, "{}");
  if (url.pathname === "/api/v1/insights/job-market") return send(200, JSON.stringify(insights.answer));
  const figure = url.pathname.slice("/api/v1/insights/job-market/csv/".length);
  if (!Object.values(INSIGHTS_CSV_FIGURES).includes(figure)) return send(404, "{}");
  return res.writeHead(200, { "content-type": "text/csv; charset=utf-8" }).end(INSIGHTS_CSV);
}

export function stubHandler(req, res) {
  seen.push({ method: req.method, path: req.url, headers: { ...req.headers } });

  const send = (status, body = "", headers = {}) =>
    res.writeHead(status, { "content-type": "application/json", "cache-control": "no-store", ...headers }).end(body);

  const url = new URL(req.url ?? "/", "http://stub");
  if (url.pathname === "/api/v1/public/job-ads/listed-ids") {
    return answerListedIds(url, res, send);
  }
  if (url.pathname === "/api/v1/public/job-ads/catalogue") {
    return answerCatalogue(url, res, send);
  }
  if (url.pathname === "/api/v1/public/job-ads/junior") {
    return answerJunior(url, send);
  }
  if (url.pathname.startsWith("/api/v1/insights/job-market")) {
    return answerInsights(url, res, send);
  }
  const relatedMatch = /^\/api\/v1\/public\/job-ads\/([0-9a-f-]{36})\/related$/.exec(url.pathname);
  if (relatedMatch !== null) {
    return answerRelated(relatedMatch[1], res, send);
  }

  const match = /^\/api\/v1\/public\/job-ads\/([0-9a-f-]{36})$/.exec(req.url ?? "");
  if (match === null) {
    res.writeHead(401, { "content-type": "application/json" }).end("{}");
    return;
  }

  const id = match[1];
  const hit = (hitsByAd.get(id) ?? 0) + 1;
  hitsByAd.set(id, hit);

  switch (id) {
    case ID.listed:
      return send(200, JSON.stringify(AD));
    case ID.listedNoKommun:
      return send(200, JSON.stringify({ ...AD, id, municipalityConceptId: null, municipalityName: null, requirementQuotes: null }));
    case ID.listedApply:
      return send(200, JSON.stringify({ ...AD, id, applicationUrl: APPLICATION_PAGE, requirementQuotes: { ...REQUIREMENT_QUOTES, merits: [] } }));
    case ID.ended:
    case ID.erased:
      return send(410, GONE_BODY);
    case ID.budget:
      return send(429, "{}", { "retry-after": "9" });
    case ID.outage:
      return send(500, "{}");
    case ID.raceOutage:
      return hit === 1 ? send(200, JSON.stringify({ ...AD, id })) : send(500, "{}");
    case ID.raceEnded:
      return hit === 1 ? send(200, JSON.stringify({ ...AD, id })) : send(410, GONE_BODY);
    default:
      return send(404, "{}");
  }
}

export function listen(server) {
  return new Promise((resolveListen) => server.listen(0, "127.0.0.1", () => resolveListen(server.address().port)));
}

export async function freePort() {
  const probe = createServer();
  const port = await listen(probe);
  await new Promise((done) => probe.close(done));
  return port;
}

/** Starts the stub on a free loopback port: `{ server, port }`. The caller closes `server`. */
export async function startStub() {
  const server = createServer(stubHandler);
  const port = await listen(server);
  return { server, port };
}
