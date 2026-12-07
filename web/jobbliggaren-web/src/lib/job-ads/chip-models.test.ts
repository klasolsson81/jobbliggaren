import { describe, it, expect } from "vitest";
import {
  applyLensClick,
  buildChipGroups,
  buildTaxonomyLabelResolver,
  chipConceptIds,
  isLensMove,
  pruneCoveredParked,
  removeChipFromState,
  splitQWords,
  type ChipGroup,
  type LensTarget,
} from "./chip-models";
import {
  EMPTY_PARKED,
  LENS_VALUE_AXES,
  activeLensValues,
  buildJobbHref,
  normalizeParked,
  parkedLensValues,
  parseParkedParams,
  type JobbParkedState,
  type JobbUrlState,
  type LensGroupId,
  type LensValueAxis,
} from "./search-params";
import { DISTANS_CHIP_ID } from "./ort-selection";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";

const taxonomy: TaxonomyTree = {
  // ADR 0043-amendment 2026-06-13 (Klass 2) — anställningsform + omfattning.
  employmentTypes: [{ conceptId: "et_vikariat", label: "Vikariat" }],
  worktimeExtents: [{ conceptId: "wt_heltid", label: "Heltid" }],
  regions: [
    {
      conceptId: "CifL_Rzy_Mku",
      label: "Stockholms län",
      municipalities: [{ conceptId: "zHxw_uJZ_NNh", label: "Solna" }],
    },
  ],
  occupationFields: [
    {
      conceptId: "apaJ_2ja_LuF",
      label: "Data/IT",
      occupationGroups: [
        { conceptId: "MVqp_eS8_kDZ", label: "Systemutvecklare" },
      ],
    },
  ],
};

const state: JobbUrlState = {
  q: "volvo lastbil",
  occupationGroup: ["MVqp_eS8_kDZ"],
  occupationName: [],
  region: ["CifL_Rzy_Mku"],
  municipality: ["zHxw_uJZ_NNh"],
  remote: false,
  junior: false,
  employmentType: ["et_vikariat"],
  worktimeExtent: ["wt_heltid"],
  matchGrades: [],
  sortBy: "PublishedAtDesc",
};

// Kopian resolvern behöver. `coded` speglar vad den riktiga gör för ett id UTANFÖR den
// kodade mängden — fixturens id:n är påhittade, så de faller till källetiketten — och
// `unknownCode` speglar `ui.toolbar.unknownCode` i sv-katalogen ordagrant.
const labelCopy = {
  coded: (_conceptId: string, fallback: string) => fallback,
  unknownCode: (code: string) => `Okänd kod (${code})`,
};

const resolve = buildTaxonomyLabelResolver(taxonomy, labelCopy);

// `jobads.dimensions.distans` in the sv catalogue.
const DISTANS = "Distans";

const sokord = (q: string) =>
  buildChipGroups({ ...state, q }, resolve, DISTANS).find((g) => g.id === "sokord")?.chips;

describe("removeChipFromState", () => {
  it("dimension-chip: filtrerar bort conceptId ur rätt axel", () => {
    const next = removeChipFromState(state, {
      axis: "municipality",
      value: "zHxw_uJZ_NNh",
      label: "Solna",
    });
    expect(next.municipality).toEqual([]);
    expect(next.region).toEqual(["CifL_Rzy_Mku"]);
    expect(next.q).toBe("volvo lastbil");
  });

  it("Klass 2 — employmentType-chip filtreras bort ur rätt axel (generisk väg)", () => {
    const next = removeChipFromState(state, {
      axis: "employmentType",
      value: "et_vikariat",
      label: "Vikariat",
    });
    expect(next.employmentType).toEqual([]);
    expect(next.worktimeExtent).toEqual(["wt_heltid"]);
  });

  it("Klass 2 — worktimeExtent-chip filtreras bort ur rätt axel", () => {
    const next = removeChipFromState(state, {
      axis: "worktimeExtent",
      value: "wt_heltid",
      label: "Heltid",
    });
    expect(next.worktimeExtent).toEqual([]);
    expect(next.employmentType).toEqual(["et_vikariat"]);
  });

  it("#2143: ett uteslutet q-ord bär sitt rena ord; ett vanligt gör det inte", () => {
    expect(sokord("volvo -deltid")).toEqual([
      { axis: "q", value: "volvo", label: "volvo" },
      { axis: "q", value: "-deltid", label: "-deltid", excludedTerm: "deltid" },
    ]);
  });

  it("#2143: ett komma-limmat minus-ord i en URL-q blir en uteslutning, som servern läser det", () => {
    expect(sokord("systemutvecklare,-deltid")).toEqual([
      { axis: "q", value: "systemutvecklare", label: "systemutvecklare" },
      { axis: "q", value: "-deltid", label: "-deltid", excludedTerm: "deltid" },
    ]);
  });

  it("ett ord en extern URL upprepar i annan skiftläge är en chip (E2h Minor 1)", () => {
    expect(sokord("volvo Volvo")).toEqual([{ axis: "q", value: "volvo", label: "volvo" }]);
  });

  it("q-chip: tar bort ordet (case-insensitivt) och joinar om", () => {
    const next = removeChipFromState(state, {
      axis: "q",
      value: "VOLVO",
      label: "VOLVO",
    });
    expect(next.q).toBe("lastbil");
  });

  it("q-chip för ord som inte finns → oförändrad state", () => {
    const next = removeChipFromState(state, {
      axis: "q",
      value: "saknas",
      label: "saknas",
    });
    expect(next).toBe(state);
  });
});

describe("buildTaxonomyLabelResolver Klass 2", () => {
  it("resolverar employmentTypes + worktimeExtents ur trädet", () => {
    expect(resolve("employmentType", "et_vikariat")).toBe("Vikariat");
    expect(resolve("worktimeExtent", "wt_heltid")).toBe("Heltid");
  });

  it("okänt Klass-2-id → 'Okänd kod' (graceful, ADR 0043)", () => {
    expect(resolve("employmentType", "STALE")).toBe("Okänd kod (STALE)");
  });

  it("klass 2 går genom copy.coded — ort och yrke gör det inte (#1537)", () => {
    // Muterar kopian i stället för att assertera på copyns retur: det som ska mätas är
    // VILKA id resolvern skickar dit, inte vad översättaren svarar.
    const seen: string[] = [];
    const spy = buildTaxonomyLabelResolver(taxonomy, {
      coded: (conceptId, fallback) => {
        seen.push(conceptId);
        return `EN(${fallback})`;
      },
      unknownCode: labelCopy.unknownCode,
    });

    expect(spy("employmentType", "et_vikariat")).toBe("EN(Vikariat)");
    expect(spy("worktimeExtent", "wt_heltid")).toBe("EN(Heltid)");
    // Ort och yrkesgrupp är egennamnsdata och passerar oöversatta.
    expect(spy("region", "CifL_Rzy_Mku")).toBe("Stockholms län");
    expect(seen).toEqual(["et_vikariat", "wt_heltid"]);
  });
});

describe("splitQWords", () => {
  it("whitespace-splittar och slänger tomma segment", () => {
    expect(splitQWords("  volvo   lastbil ")).toEqual(["volvo", "lastbil"]);
    expect(splitQWords("")).toEqual([]);
  });
});

describe("the occupation-name axis (#2199)", () => {
  const withName: JobbUrlState = { ...state, occupationName: ["z5AM_ayf_WcL"] };
  const names = (_axis: string, id: string) =>
    id === "z5AM_ayf_WcL" ? "Projektledare, IT" : resolve("region", id);

  it("the name shares the Yrke row with the group, after it", () => {
    const yrke = buildChipGroups(withName, names, DISTANS).find((g) => g.id === "yrke");
    expect(yrke?.chips.map((c) => [c.axis, c.value])).toEqual([
      ["occupationGroup", "MVqp_eS8_kDZ"],
      ["occupationName", "z5AM_ayf_WcL"],
    ]);
  });

  it("removing the name touches only the name axis", () => {
    expect(
      removeChipFromState(withName, {
        axis: "occupationName",
        value: "z5AM_ayf_WcL",
        label: "Projektledare, IT",
      }),
    ).toEqual(state);
  });
});

// #2366 — the chip panel's model. Ids are invented; the labels make the Swedish collation visible
// (Ö sorts after Z in Swedish, next to O in English).
const LENS_LABELS: Record<string, string> = {
  r1: "Västra Götalands län",
  r2: "Hallands län",
  m1: "Öckerö",
  m2: "Ale",
  m3: "Zinkgruvan",
  g1: "Systemutvecklare",
  g2: "Lärare",
  n1: "Backend-utvecklare",
  e1: "Vikariat",
  e2: "Tillsvidare",
  w1: "Heltid",
};
const lensLabel = (_axis: string, id: string) => LENS_LABELS[id] ?? `Okänd kod (${id})`;

function lensState(
  active: Partial<Pick<JobbUrlState, "region" | "municipality" | "remote" | "occupationGroup" | "occupationName" | "employmentType" | "worktimeExtent" | "q">>,
  parked: Partial<JobbParkedState> = {},
): JobbUrlState {
  return {
    q: "",
    occupationGroup: [],
    occupationName: [],
    region: [],
    municipality: [],
    remote: false,
    junior: false,
    employmentType: [],
    worktimeExtent: [],
    matchGrades: [],
    sortBy: "PublishedAtDesc",
    ...active,
    parked: { ...EMPTY_PARKED, ...parked },
  };
}

const lensGroup = (groups: ChipGroup[], id: string) => groups.find((g) => g.id === id);

describe("buildChipGroups (#2366)", () => {
  it("an all-state group: Alla pressed, no value pressed, values in Swedish label order", () => {
    const groups = buildChipGroups(lensState({ municipality: ["m1", "m2", "m3"] }), lensLabel, DISTANS);
    expect(lensGroup(groups, "ort")).toEqual({
      kind: "lens",
      id: "ort",
      allCount: 3,
      allPressed: true,
      chips: [
        { axis: "municipality", value: "m2", label: "Ale", pressed: false },
        { axis: "municipality", value: "m3", label: "Zinkgruvan", pressed: false },
        { axis: "municipality", value: "m1", label: "Öckerö", pressed: false },
      ],
    });
  });

  it("a narrowed group: exactly the active values pressed, in the same order as the all-state", () => {
    const all = buildChipGroups(lensState({ municipality: ["m1", "m2", "m3"] }), lensLabel, DISTANS);
    const narrowed = buildChipGroups(
      lensState({ municipality: ["m3"] }, { municipality: ["m1", "m2"] }),
      lensLabel,
      DISTANS,
    );
    const ort = lensGroup(narrowed, "ort");
    expect(ort).toMatchObject({ kind: "lens", allCount: 3, allPressed: false });
    expect(ort?.kind === "lens" && ort.chips.map((c) => [c.value, c.pressed])).toEqual([
      ["m2", false],
      ["m3", true],
      ["m1", false],
    ]);
    const order = (g: ChipGroup | undefined) => g?.chips.map((c) => c.value);
    expect(order(ort)).toEqual(order(lensGroup(all, "ort")));
  });

  it("Ort spans both axes: regions first, then municipalities, each by label", () => {
    const groups = buildChipGroups(
      lensState({ region: ["r1", "r2"], municipality: ["m1"] }),
      lensLabel,
      DISTANS,
    );
    expect(lensGroup(groups, "ort")?.chips.map((c) => c.value)).toEqual(["r2", "r1", "m1"]);
  });

  it("a group with one value has nothing to narrow, so its chip is static", () => {
    const groups = buildChipGroups(lensState({ occupationGroup: ["g1"] }), lensLabel, DISTANS);
    expect(lensGroup(groups, "yrke")).toEqual({
      kind: "static",
      id: "yrke",
      chips: [{ axis: "occupationGroup", value: "g1", label: "Systemutvecklare" }],
    });
  });

  it("rows come in the order Ort, Yrke, Anställning, Omfattning, Sökord; empty ones are left out", () => {
    const groups = buildChipGroups(
      lensState({
        q: "java -deltid",
        worktimeExtent: ["w1"],
        employmentType: ["e1", "e2"],
        municipality: ["m2"],
      }),
      lensLabel,
      DISTANS,
    );
    expect(groups.map((g) => [g.id, g.kind])).toEqual([
      ["ort", "static"],
      ["anstallning", "lens"],
      ["omfattning", "static"],
      ["sokord", "removable"],
    ]);
    expect(lensGroup(groups, "sokord")?.chips).toEqual([
      { axis: "q", value: "java", label: "java" },
      { axis: "q", value: "-deltid", label: "-deltid", excludedTerm: "deltid" },
    ]);
  });

  it("reads parked values through the one normaliser: an active value or an empty group parks nothing", () => {
    const groups = buildChipGroups(
      lensState(
        { municipality: ["m1", "m2"] },
        { municipality: ["m1"], occupationGroup: ["g1"] },
      ),
      lensLabel,
      DISTANS,
    );
    expect(lensGroup(groups, "ort")).toMatchObject({ allCount: 2, allPressed: true });
    expect(lensGroup(groups, "yrke")).toBeUndefined();
  });

  it("a value a hand-edited URL repeats is one chip", () => {
    const groups = buildChipGroups(lensState({ municipality: ["m1", "m1"] }), lensLabel, DISTANS);
    expect(lensGroup(groups, "ort")).toMatchObject({ kind: "static", chips: [{ value: "m1" }] });
  });

  it("no state, no rows", () => {
    expect(buildChipGroups(lensState({}), lensLabel, DISTANS)).toEqual([]);
  });
});

describe("applyLensClick (#2366)", () => {
  type Row = {
    name: string;
    from: JobbUrlState;
    group: LensGroupId;
    target: LensTarget;
    to: JobbUrlState | null;
  };
  const value = (axis: Extract<LensTarget, { kind: "value" }>["axis"], v: string): LensTarget => ({
    kind: "value",
    axis,
    value: v,
  });
  const all: LensTarget = { kind: "all" };

  const rows: Row[] = [
    {
      name: "a value in the all-state keeps only it and parks the rest",
      from: lensState({ municipality: ["m1", "m2", "m3"] }),
      group: "ort",
      target: value("municipality", "m2"),
      to: lensState({ municipality: ["m2"] }, { municipality: ["m1", "m3"] }),
    },
    {
      name: "across Ort's two axes the other axis is parked whole",
      from: lensState({ region: ["r1"], municipality: ["m1", "m2"] }),
      group: "ort",
      target: value("municipality", "m1"),
      to: lensState({ municipality: ["m1"] }, { region: ["r1"], municipality: ["m2"] }),
    },
    {
      name: "a parked value comes back",
      from: lensState({ municipality: ["m2"] }, { municipality: ["m1", "m3"] }),
      group: "ort",
      target: value("municipality", "m1"),
      to: lensState({ municipality: ["m2", "m1"] }, { municipality: ["m3"] }),
    },
    {
      name: "the last parked value coming back is the all-state",
      from: lensState({ municipality: ["m2", "m1"] }, { municipality: ["m3"] }),
      group: "ort",
      target: value("municipality", "m3"),
      to: lensState({ municipality: ["m2", "m1", "m3"] }),
    },
    {
      name: "a pressed value is parked while another stays active",
      from: lensState({ municipality: ["m1", "m2"] }, { municipality: ["m3"] }),
      group: "ort",
      target: value("municipality", "m1"),
      to: lensState({ municipality: ["m2"] }, { municipality: ["m3", "m1"] }),
    },
    {
      name: "an empty active set returns to Alla",
      from: lensState({ municipality: ["m2"] }, { municipality: ["m1", "m3"] }),
      group: "ort",
      target: value("municipality", "m2"),
      to: lensState({ municipality: ["m2", "m1", "m3"] }),
    },
    {
      name: "Alla restores every value of a narrowed group, on both axes",
      from: lensState({ municipality: ["m1"] }, { region: ["r1"], municipality: ["m2"] }),
      group: "ort",
      target: all,
      to: lensState({ region: ["r1"], municipality: ["m1", "m2"] }),
    },
    {
      name: "Alla in the all-state changes nothing",
      from: lensState({ municipality: ["m1", "m2"] }),
      group: "ort",
      target: all,
      to: null,
    },
    {
      name: "the only value of a group has nothing to narrow",
      from: lensState({ employmentType: ["e1"] }),
      group: "anstallning",
      target: value("employmentType", "e1"),
      to: null,
    },
    {
      name: "a value the group does not hold changes nothing",
      from: lensState({ municipality: ["m1", "m2"] }),
      group: "ort",
      target: value("municipality", "m3"),
      to: null,
    },
    {
      name: "an axis outside the group changes nothing",
      from: lensState({ municipality: ["m1", "m2"], occupationGroup: ["g1", "g2"] }),
      group: "ort",
      target: value("occupationGroup", "g1"),
      to: null,
    },
    {
      name: "a click in one group leaves another group's parked values alone",
      from: lensState(
        { municipality: ["m1", "m2"], occupationGroup: ["g1"] },
        { occupationGroup: ["g2"] },
      ),
      group: "ort",
      target: value("municipality", "m1"),
      to: lensState(
        { municipality: ["m1"], occupationGroup: ["g1"] },
        { municipality: ["m2"], occupationGroup: ["g2"] },
      ),
    },
    {
      name: "a value a hand-edited URL repeats counts once, so alone it has nothing to narrow",
      from: lensState({ municipality: ["m1", "m1"] }),
      group: "ort",
      target: value("municipality", "m1"),
      to: null,
    },
    {
      name: "a repeated value is narrowed to once and never parked against itself",
      from: lensState({ municipality: ["m1", "m1", "m2"] }),
      group: "ort",
      target: value("municipality", "m1"),
      to: lensState({ municipality: ["m1"] }, { municipality: ["m2"] }),
    },
    {
      name: "Anställning narrows like the others",
      from: lensState({ employmentType: ["e1", "e2"] }),
      group: "anstallning",
      target: value("employmentType", "e2"),
      to: lensState({ employmentType: ["e2"] }, { employmentType: ["e1"] }),
    },
    {
      name: "a Yrke click leaves an active Distans active",
      from: lensState({ municipality: ["m1"], remote: true, occupationGroup: ["g1", "g2"] }),
      group: "yrke",
      target: value("occupationGroup", "g1"),
      to: lensState(
        { municipality: ["m1"], remote: true, occupationGroup: ["g1"] },
        { occupationGroup: ["g2"] },
      ),
    },
    {
      name: "a Yrke click leaves a set-aside Distans set aside",
      from: lensState({ municipality: ["m1"], occupationGroup: ["g1", "g2"] }, { remote: true }),
      group: "yrke",
      target: value("occupationGroup", "g1"),
      to: lensState(
        { municipality: ["m1"], occupationGroup: ["g1"] },
        { remote: true, occupationGroup: ["g2"] },
      ),
    },
  ];

  it.each(rows)("$name", ({ from, group, target, to }) => {
    expect(applyLensClick(from, group, target)).toEqual(to);
  });

  it("leaves every other field of the state as it was", () => {
    const from: JobbUrlState = {
      ...lensState({ municipality: ["m1", "m2"], q: "java", worktimeExtent: ["w1"] }),
      junior: true,
      employer: ["5560000000"],
      matchGrades: ["Strong"],
      sortBy: "ExpiresAtAsc",
      pageSize: "50",
    };
    const next = applyLensClick(from, "ort", value("municipality", "m1"));
    expect(next).toEqual({
      ...from,
      municipality: ["m1"],
      parked: { ...EMPTY_PARKED, municipality: ["m2"] },
    });
  });

  it("the narrowed state reaches the URL as the active axis plus its parked key", () => {
    const next = applyLensClick(
      lensState({ municipality: ["m1", "m2"] }),
      "ort",
      value("municipality", "m1"),
    );
    expect(next && buildJobbHref(next)).toBe("/jobb?municipality=m1&parkedMunicipality=m2");
  });
});

describe("applyLensClick over click sequences (#2366)", () => {
  // A small seeded generator, so a failure names a reproducible sequence.
  function random(seed: number) {
    let t = seed;
    return () => {
      t = (t + 0x6d2b79f5) | 0;
      let r = Math.imul(t ^ (t >>> 15), 1 | t);
      r = (r + Math.imul(r ^ (r >>> 7), 61 | r)) ^ r;
      return ((r ^ (r >>> 14)) >>> 0) / 4294967296;
    };
  }
  const groupIds = Object.keys(LENS_VALUE_AXES) as LensGroupId[];
  const axesOf = (id: LensGroupId): ReadonlyArray<LensValueAxis> => LENS_VALUE_AXES[id];
  const valuesOf = (s: JobbUrlState, id: LensGroupId) =>
    axesOf(id).flatMap((axis) =>
      [
        ...activeLensValues(s, axis),
        ...parkedLensValues(s.parked ?? EMPTY_PARKED, axis),
      ].map((v) => ({ axis, v })),
    );
  const union = (s: JobbUrlState, id: LensGroupId) =>
    valuesOf(s, id)
      .map(({ v }) => v)
      .sort();
  const chipOrder = (s: JobbUrlState) =>
    buildChipGroups(s, lensLabel, DISTANS).map((g) => [g.id, g.chips.map((c) => `${c.axis}:${c.value}`)]);

  it.each([1, 2, 3, 4, 5])("seed %i: a group never gains or loses a value, and stays normalised", (seed) => {
    const next = random(seed);
    let state = lensState({
      region: ["r1"],
      municipality: ["m1", "m2", "m3"],
      remote: true,
      occupationGroup: ["g1", "g2"],
      occupationName: ["n1"],
      employmentType: ["e1", "e2"],
    });
    const unions = Object.fromEntries(groupIds.map((id) => [id, union(state, id)]));
    const order = chipOrder(state);
    for (let step = 0; step < 200; step++) {
      const id = groupIds[Math.floor(next() * groupIds.length)]!;
      const values = valuesOf(state, id);
      const pick = Math.floor(next() * (values.length + 1));
      const target: LensTarget =
        pick === values.length
          ? { kind: "all" }
          : { kind: "value", axis: values[pick]!.axis, value: values[pick]!.v };
      const prev = state;
      const clicked = applyLensClick(state, id, target);
      // #2395 — every click that changes the state is a lens move, Distans's included.
      if (clicked !== null) expect(isLensMove(prev, clicked)).toBe(true);
      state = clicked ?? state;

      const parked = state.parked ?? EMPTY_PARKED;
      expect(normalizeParked(state, parked)).toEqual(parked);
      expect(state.remote && parked.remote).toBe(false);
      for (const gid of groupIds) {
        expect(union(state, gid)).toEqual(unions[gid]);
        const hasActive = axesOf(gid).some((axis) => activeLensValues(state, axis).length > 0);
        const hasParked = axesOf(gid).some((axis) => parkedLensValues(parked, axis).length > 0);
        expect(hasParked && !hasActive).toBe(false);
      }
      if (target.kind === "all") {
        expect(axesOf(id).every((axis) => parkedLensValues(parked, axis).length === 0)).toBe(true);
      }
      // A lens click never moves a chip, so each keeps its DOM node and its focus.
      expect(chipOrder(state)).toEqual(order);
      // The URL carries the parked state whole, Distans included.
      const query = new URLSearchParams(buildJobbHref(state).split("?")[1] ?? "");
      expect(parseParkedParams(Object.fromEntries(query), state)).toEqual(parked);
    }
  });
});

describe("Distans is a value of the Ort row (#2395)", () => {
  const distans = (pressed: boolean) => ({
    axis: "remote",
    value: DISTANS_CHIP_ID,
    label: DISTANS,
    pressed,
  });

  it("counts in Alla and comes after the places", () => {
    const state = lensState({ municipality: ["m1", "m2"], remote: true });
    expect(lensGroup(buildChipGroups(state, lensLabel, DISTANS), "ort")).toEqual({
      kind: "lens",
      id: "ort",
      allCount: 3,
      allPressed: true,
      chips: [
        { axis: "municipality", value: "m2", label: "Ale", pressed: false },
        { axis: "municipality", value: "m1", label: "Öckerö", pressed: false },
        distans(false),
      ],
    });
  });

  it("one place and Distans can be narrowed", () => {
    const state = lensState({ municipality: ["m1"], remote: true });
    expect(lensGroup(buildChipGroups(state, lensLabel, DISTANS), "ort")).toMatchObject({
      kind: "lens",
      allCount: 2,
    });
  });

  it("Distans alone has nothing to narrow, so its chip is static", () => {
    expect(buildChipGroups(lensState({ remote: true }), lensLabel, DISTANS)).toEqual([
      {
        kind: "static",
        id: "ort",
        chips: [{ axis: "remote", value: DISTANS_CHIP_ID, label: DISTANS }],
      },
    ]);
  });

  it("a set-aside Distans shows unpressed in a narrowed row", () => {
    const state = lensState({ municipality: ["m1"] }, { municipality: ["m2"], remote: true });
    const ort = lensGroup(buildChipGroups(state, lensLabel, DISTANS), "ort");
    expect(ort).toMatchObject({ kind: "lens", allCount: 3, allPressed: false });
    expect(ort?.chips.at(-1)).toEqual(distans(false));
  });

  it("no other row carries it", () => {
    const state = lensState({ occupationGroup: ["g1", "g2"], remote: true });
    const yrke = lensGroup(buildChipGroups(state, lensLabel, DISTANS), "yrke");
    expect(yrke?.chips.map((c) => c.axis)).toEqual(["occupationGroup", "occupationGroup"]);
  });

  const toDistans: LensTarget = { kind: "value", axis: "remote", value: DISTANS_CHIP_ID };
  const toPlace = (value: string): LensTarget => ({ kind: "value", axis: "municipality", value });
  const rows: { name: string; from: JobbUrlState; target: LensTarget; to: JobbUrlState | null }[] = [
    {
      name: "a place in the all-state sets Distans aside with the other places",
      from: lensState({ municipality: ["m1", "m2"], remote: true }),
      target: toPlace("m1"),
      to: lensState({ municipality: ["m1"] }, { municipality: ["m2"], remote: true }),
    },
    {
      name: "Distans in the all-state keeps only Distans and sets the places aside",
      from: lensState({ municipality: ["m1", "m2"], remote: true }),
      target: toDistans,
      to: lensState({ remote: true }, { municipality: ["m1", "m2"] }),
    },
    {
      name: "a place comes back beside Distans",
      from: lensState({ remote: true }, { municipality: ["m1", "m2"] }),
      target: toPlace("m1"),
      to: lensState({ municipality: ["m1"], remote: true }, { municipality: ["m2"] }),
    },
    {
      name: "a set-aside Distans comes back beside a place",
      from: lensState({ municipality: ["m1"] }, { municipality: ["m2"], remote: true }),
      target: toDistans,
      to: lensState({ municipality: ["m1"], remote: true }, { municipality: ["m2"] }),
    },
    {
      name: "a pressed Distans is set aside while a place stays active",
      from: lensState({ municipality: ["m1"], remote: true }, { municipality: ["m2"] }),
      target: toDistans,
      to: lensState({ municipality: ["m1"] }, { municipality: ["m2"], remote: true }),
    },
    {
      name: "Distans as the only active value returns the row to Alla",
      from: lensState({ remote: true }, { municipality: ["m1", "m2"] }),
      target: toDistans,
      to: lensState({ municipality: ["m1", "m2"], remote: true }),
    },
    {
      name: "Alla brings a set-aside Distans back",
      from: lensState({ municipality: ["m1"] }, { municipality: ["m2"], remote: true }),
      target: { kind: "all" },
      to: lensState({ municipality: ["m1", "m2"], remote: true }),
    },
    {
      name: "Distans alone has nothing to narrow",
      from: lensState({ remote: true }),
      target: toDistans,
      to: null,
    },
    {
      name: "Distans is no value of another group",
      from: lensState({ occupationGroup: ["g1", "g2"], remote: true }),
      target: toDistans,
      to: null,
    },
  ];

  it.each(rows)("$name", ({ from, target, to }) => {
    const group = from.occupationGroup.length > 0 ? "yrke" : "ort";
    expect(applyLensClick(from, group, target)).toEqual(to);
  });

  it("the URL says which: a narrowed place drops distans and parks it", () => {
    const from = lensState({ municipality: ["m1", "m2"], remote: true });
    const place = applyLensClick(from, "ort", toPlace("m1"));
    expect(place && buildJobbHref(place)).toBe(
      "/jobb?municipality=m1&parkedMunicipality=m2&parkedDistans=on",
    );
    const remoteOnly = applyLensClick(from, "ort", toDistans);
    expect(remoteOnly && buildJobbHref(remoteOnly)).toBe("/jobb?distans=on&parkedMunicipality=m1.m2");
  });

  it("the labels read never sees Distans or a flag", () => {
    const state = lensState({ municipality: ["m1"] }, { municipality: ["m2"], remote: true });
    expect(chipConceptIds(state)).toEqual(["m1", "m2"]);
  });
});

describe("a parked value an active value covers (#2366, senior-cto-advisor ruling 2)", () => {
  const parents = { m1: "r1", m2: "r2", n1: "g1" };

  it("the Ort popover picks the whole region of a parked municipality: the municipality is no longer set aside", () => {
    // Narrowed to m2 with m1 parked, then the popover adds m1's region r1; the popover's own writer
    // keeps parked values it does not know are covered.
    const state = lensState({ municipality: ["m2"], region: ["r1"] }, { municipality: ["m1"] });
    expect(lensGroup(buildChipGroups(state, lensLabel, DISTANS, parents), "ort")).toMatchObject({
      allCount: 2,
      allPressed: true,
    });
    const next = applyLensClick(state, "ort", { kind: "value", axis: "region", value: "r1" }, parents);
    expect(next?.parked?.municipality).toEqual(["m2"]);
    expect(next?.region).toEqual(["r1"]);
  });

  it("a lens click on a group, from an all-state holding the group and one of its own names, parks no name", () => {
    const state = lensState({ occupationGroup: ["g1"], occupationName: ["n1"] });
    const next = applyLensClick(
      state,
      "yrke",
      { kind: "value", axis: "occupationGroup", value: "g1" },
      parents,
    );
    expect(next).toEqual(lensState({ occupationGroup: ["g1"] }));
  });

  it("the same all-state narrowed to the name parks the group, which covers nothing then", () => {
    const state = lensState({ occupationGroup: ["g1"], occupationName: ["n1"] });
    const next = applyLensClick(
      state,
      "yrke",
      { kind: "value", axis: "occupationName", value: "n1" },
      parents,
    );
    expect(next).toEqual(lensState({ occupationName: ["n1"] }, { occupationGroup: ["g1"] }));
  });

  it("drops only covered values: a parked parent, or a child of an inactive parent, stays", () => {
    const state = lensState({ municipality: ["m1"] }, { region: ["r1"], municipality: ["m2"] });
    expect(pruneCoveredParked(state, state.parked!, parents)).toEqual(state.parked);
  });

  it("a value whose parent is unknown is kept, as before the labels named parents", () => {
    const state = lensState({ region: ["r1"] }, { municipality: ["m9"] });
    expect(pruneCoveredParked(state, state.parked!, parents).municipality).toEqual(["m9"]);
  });
});

describe("isLensMove (#2366)", () => {
  const all = lensState({ municipality: ["m1", "m2"], q: "java" });

  it("a lens click is one", () => {
    const next = applyLensClick(all, "ort", { kind: "value", axis: "municipality", value: "m1" })!;
    expect(isLensMove(all, next)).toBe(true);
    expect(isLensMove(next, applyLensClick(next, "ort", { kind: "all" })!)).toBe(true);
  });

  it("a value added or removed is not", () => {
    expect(isLensMove(all, lensState({ municipality: ["m1"], q: "java" }))).toBe(false);
    expect(isLensMove(all, lensState({ municipality: ["m1", "m2", "m3"], q: "java" }))).toBe(false);
    // #2395 — Distans is an Ort value, so turning it on adds one.
    expect(isLensMove(all, { ...all, remote: true })).toBe(false);
  });

  it("a change outside the lens groups is not, even with a lens move beside it", () => {
    const next = applyLensClick(all, "ort", { kind: "value", axis: "municipality", value: "m1" })!;
    expect(isLensMove(all, { ...next, q: "kotlin" })).toBe(false);
    expect(isLensMove(all, { ...next, junior: true })).toBe(false);
  });

  // #2395 — the hero leaves "Spara sökningen" alone for it, as for any lens click.
  it("a click that moves only Distans is one", () => {
    const from = lensState({ municipality: ["m1"], remote: true }, { municipality: ["m2"] });
    const next = applyLensClick(from, "ort", {
      kind: "value",
      axis: "remote",
      value: DISTANS_CHIP_ID,
    })!;
    expect(next.municipality).toEqual(from.municipality);
    expect(isLensMove(from, next)).toBe(true);
    expect(isLensMove(next, from)).toBe(true);
  });

  // code-reviewer Major 1 (PR #2372): a lens click that drops a covered value is still one.
  it("a lens click that drops a value its active wider value covers is one, given the parents", () => {
    const from = lensState({ occupationGroup: ["g1"], occupationName: ["n1"] });
    const next = applyLensClick(
      from,
      "yrke",
      { kind: "value", axis: "occupationGroup", value: "g1" },
      { n1: "g1" },
    )!;
    expect(isLensMove(from, next, { n1: "g1" })).toBe(true);
    expect(isLensMove(from, next)).toBe(false);
  });

  it("a value gone with no active wider value is not, even given the parents", () => {
    const from = lensState({ occupationGroup: ["g1", "g2"], occupationName: ["n1"] });
    const next = lensState({ occupationGroup: ["g2"] }, { occupationGroup: ["g1"] });
    expect(isLensMove(from, next, { n1: "g1" })).toBe(false);
  });

  it("no change at all, or a sort change, is not", () => {
    expect(isLensMove(all, all)).toBe(false);
    expect(isLensMove(all, { ...all, sortBy: "ExpiresAtAsc" })).toBe(false);
  });
});
