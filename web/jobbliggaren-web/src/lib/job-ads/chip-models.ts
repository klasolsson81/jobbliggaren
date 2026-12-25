import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import {
  activeLensValues,
  LENS_AXES,
  LENS_GROUPS,
  LENS_VALUE_AXES,
  normalizeParked,
  parkedLensValues,
  type JobbParkedState,
  type JobbUrlState,
  type LensAxis,
  type LensGroupId,
  type LensValueAxis,
} from "./search-params";
import { excludedTermOf } from "./search-text-grammar";

/**
 * The /jobb chip panel's model (#2366) and the hero field's label resolver.
 *
 * q-orden renderas som EN chip PER ORD (architect F1): q har ingen
 * fras-semantik på wire — `websearch_to_tsquery` AND:ar ociterade ord som
 * lexem (ADR 0062). Per-ord-chips är den wire-ärliga renderingen, och ger
 * per-ord-borttagning (Klas-spec: allt blir taggar).
 */

export type DimensionAxis =
  | "occupationGroup"
  // #2199 — the Yrke dimension's finer granularity; removed like any other axis.
  | "occupationName"
  | "region"
  | "municipality"
  // Klass 2 (2026-06-13) — anställningsform + omfattning. removeChipFromState
  // är generisk över DimensionAxis (state[chip.axis]) — JobbUrlState bär nu
  // dessa nycklar, så borttagning fungerar utan en egen gren.
  | "employmentType"
  | "worktimeExtent";
export type ChipAxis = DimensionAxis | "q";

export interface SearchChip {
  axis: ChipAxis;
  /** conceptId för dimension-chips; själva ordet för q-chips. */
  value: string;
  label: string;
  /** #2143 — the bare term of an excluded q-word (`-deltid` → `deltid`); absent otherwise. */
  excludedTerm?: string;
}

export type ConceptLabelResolver = (
  axis: DimensionAxis,
  conceptId: string,
) => string;

/** q → ord-lista (whitespace-separerad; tomma segment bort). */
export function splitQWords(q: string): string[] {
  return q.split(/[\s,]+/).filter((w) => w.length > 0);
}

/**
 * One chip per q word. Dedupe case-insensitivt (code-reviewer Minor 1 E2h): en extern URL
 * kan bära dubblett-ord ("?q=volvo Volvo") — utan dedupe blir det duplicerade React-keys.
 * removeChipFromState tar bort ALLA ci-förekomster så chip-× alltid speglar renderingen.
 */
function buildQChips(q: string): SearchChip[] {
  const chips: SearchChip[] = [];
  const seen = new Set<string>();
  for (const word of splitQWords(q)) {
    const key = word.toLowerCase();
    if (seen.has(key)) continue;
    seen.add(key);
    const excludedTerm = excludedTermOf(word);
    chips.push(
      excludedTerm === null
        ? { axis: "q", value: word, label: word }
        : { axis: "q", value: word, label: word, excludedTerm },
    );
  }
  return chips;
}

/**
 * Tar bort EN chip ur staten. Dimension: filtrera bort conceptId. q: ta bort första
 * case-insensitiva ord-förekomsten och joina om (kanonisk form — backend-
 * parsern kollapsar whitespace ändå).
 */
export function removeChipFromState(
  state: JobbUrlState,
  chip: SearchChip,
): JobbUrlState {
  if (chip.axis === "q") {
    const key = chip.value.toLowerCase();
    const words = splitQWords(state.q).filter(
      (w) => w.toLowerCase() !== key,
    );
    const nextQ = words.join(" ");
    if (nextQ === state.q) return state;
    return { ...state, q: nextQ };
  }
  return {
    ...state,
    [chip.axis]: state[chip.axis].filter((v) => v !== chip.value),
  };
}

/**
 * De locale-beroende orden resolvern behöver, injicerade som all annan copy i
 * huset (jfr `RecentSearchLabelCopy`) — funktionen förblir ren och testbar
 * utan översättare, och bär ingen egen svenska.
 */
export interface TaxonomyLabelCopy {
  /**
   * Locale-namnet för ett kodat taxonomi-id (anställningsform/omfattning).
   * Registerdata — ort, län, yrkesgrupp — är egennamn och faller igenom till
   * `fallback`, som är etiketten backend redan skickat.
   */
  readonly coded: (conceptId: string, fallback: string) => string;
  /** Vad ett id utanför trädet renderar som, t.ex. "Okänd kod (X)". */
  readonly unknownCode: (conceptId: string) => string;
}

/** The tree's own names by concept id. Occupation names are not in the tree (`lib/dto/taxonomy.ts`). */
export function taxonomyNames(taxonomy: TaxonomyTree | null): ReadonlyMap<string, string> {
  const names = new Map<string, string>();
  for (const { conceptId, label } of [
    ...(taxonomy?.regions ?? []).flatMap((region) => [region, ...region.municipalities]),
    ...(taxonomy?.occupationFields ?? []).flatMap((field) => [field, ...field.occupationGroups]),
    ...(taxonomy?.employmentTypes ?? []),
    ...(taxonomy?.worktimeExtents ?? []),
  ])
    names.set(conceptId, label);
  return names;
}

/** `state` without the concept ids `hasName` refuses, active and set aside alike. */
export function withNamedValues(state: JobbUrlState, hasName: (conceptId: string) => boolean): JobbUrlState {
  const parked = normalizeParked(state, state.parked);
  return {
    ...state,
    region: state.region.filter(hasName),
    municipality: state.municipality.filter(hasName),
    occupationGroup: state.occupationGroup.filter(hasName),
    occupationName: state.occupationName.filter(hasName),
    employmentType: state.employmentType.filter(hasName),
    worktimeExtent: state.worktimeExtent.filter(hasName),
    parked: {
      ...parked,
      region: parked.region.filter(hasName),
      municipality: parked.municipality.filter(hasName),
      occupationGroup: parked.occupationGroup.filter(hasName),
      occupationName: parked.occupationName.filter(hasName),
      employmentType: parked.employmentType.filter(hasName),
    },
  };
}

/**
 * Label-resolver ur FE-taxonomy-trädet. Okänt id (stale URL/snapshot)
 * → `copy.unknownCode` — samma graceful-fallback som ADR 0043 Beslut B,
 * aldrig throw.
 */
export function buildTaxonomyLabelResolver(
  taxonomy: TaxonomyTree | null,
  copy: TaxonomyLabelCopy,
): ConceptLabelResolver {
  const map = new Map<string, string>();
  for (const r of taxonomy?.regions ?? []) {
    map.set(r.conceptId, r.label);
    for (const m of r.municipalities) map.set(m.conceptId, m.label);
  }
  for (const f of taxonomy?.occupationFields ?? []) {
    map.set(f.conceptId, f.label);
    for (const g of f.occupationGroups) map.set(g.conceptId, g.label);
  }
  // Klass 2 — platta listor (anställningsform/omfattning).
  //
  // Till skillnad från ort och yrke ovan är de här allmänsubstantiv, inte
  // egennamn, så de passerar `copy.coded` (#1537). Källetiketten skickas med som
  // fallback — den är svaret för varje id katalogen inte känner.
  for (const e of taxonomy?.employmentTypes ?? []) {
    map.set(e.conceptId, copy.coded(e.conceptId, e.label));
  }
  for (const w of taxonomy?.worktimeExtents ?? []) {
    map.set(w.conceptId, copy.coded(w.conceptId, w.label));
  }
  return (_axis, conceptId) => map.get(conceptId) ?? copy.unknownCode(conceptId);
}

/**
 * #2366 — one value of a lens group in the /jobb chip panel. `pressed` is the value's own toggle
 * state: in a narrowed group the active values are pressed; in the all-state "Alla" is pressed and
 * no value is, since nothing is narrowed.
 */
export interface LensChip {
  axis: LensValueAxis;
  value: string;
  label: string;
  pressed: boolean;
}

/** #2366 — a value shown without a control: the only value of its group, or Omfattning's. */
export interface StaticChip {
  axis: DimensionAxis | "remote";
  value: string;
  label: string;
}

export type ChipGroupId = LensGroupId | "omfattning" | "sokord";

/** #2366 — one row of the chip panel. */
export type ChipGroup =
  | {
      kind: "lens";
      id: LensGroupId;
      /** Active and parked values together: what "Alla" restores. */
      allCount: number;
      allPressed: boolean;
      chips: LensChip[];
    }
  | { kind: "static"; id: LensGroupId | "omfattning"; chips: StaticChip[] }
  | { kind: "removable"; id: "sokord"; chips: SearchChip[] };

/**
 * #2366 — for a value with a wider value in its own dimension, that value: a municipality's
 * region, an occupation name's group. Read from the labels response; a value missing from it has
 * none known.
 */
export type ConceptParents = Readonly<Record<string, string>>;

/** #2366 — no wider value known, the state before a labels read answers. */
export const NO_PARENTS: ConceptParents = {};

/**
 * #2366 — the parked values left once those an active value covers are dropped. A parked
 * municipality whose region is active, or a parked name whose group is active, is listed anyway,
 * so a chip calling it set aside would be false. The same rule as `toggleWholeRegion`.
 */
export function pruneCoveredParked(
  state: Pick<JobbUrlState, LensAxis>,
  parked: JobbParkedState,
  parents: ConceptParents,
): JobbParkedState {
  // Distans has no wider value and is carried as it is.
  const out: Record<LensAxis, ReadonlyArray<string>> & { remote: boolean } = { ...parked };
  for (const axes of Object.values(LENS_GROUPS)) {
    const active = new Set<string>(axes.flatMap((axis) => state[axis]));
    for (const axis of axes) {
      out[axis] = parked[axis].filter((value) => {
        const parent = parents[value];
        return parent === undefined || !active.has(parent);
      });
    }
  }
  return out;
}

/** The wider values the page read, and those the taxonomy tree knows, which also cover a value picked since. */
export function withTaxonomyParents(parents: ConceptParents, taxonomy: TaxonomyTree | null): ConceptParents {
  const known: Record<string, string> = { ...parents };
  for (const region of taxonomy?.regions ?? [])
    for (const municipality of region.municipalities) known[municipality.conceptId] = region.conceptId;
  return known;
}

/** #2366 — what a lens click hit: the group's "Alla" chip or one of its values. */
export type LensTarget =
  | { kind: "all" }
  | { kind: "value"; axis: LensValueAxis; value: string };

const LENS_GROUP_ORDER: ReadonlyArray<LensGroupId> = ["ort", "yrke", "anstallning"];

const SV_COLLATOR = new Intl.Collator("sv");

/**
 * #2366 — the chip panel's rows, in the order Ort, Yrke, Anställning, Omfattning, Sökord. A lens
 * group lists its active and parked values in axis order and then by label, so a lens click never
 * moves a chip: the panel keys each chip by axis and value, and a chip that keeps its place keeps
 * its DOM node and its focus. Distans is Ort's last axis, so it follows the places. A group with
 * one value has nothing to narrow and renders it static.
 */
export function buildChipGroups(
  state: JobbUrlState,
  resolveLabel: ConceptLabelResolver,
  remoteLabel: string,
  parents: ConceptParents = {},
): ChipGroup[] {
  const parked = pruneCoveredParked(state, normalizeParked(state, state.parked), parents);
  const groups: ChipGroup[] = [];
  for (const id of LENS_GROUP_ORDER) {
    const axes: ReadonlyArray<LensValueAxis> = LENS_VALUE_AXES[id];
    const values = axes.flatMap((axis) => {
      const activeValues = activeLensValues(state, axis);
      const active = new Set(activeValues);
      return [...new Set([...activeValues, ...parkedLensValues(parked, axis)])]
        .map((value) => ({
          axis,
          value,
          label: axis === "remote" ? remoteLabel : resolveLabel(axis, value),
          active: active.has(value),
        }))
        .sort(
          (a, b) =>
            SV_COLLATOR.compare(a.label, b.label) || a.value.localeCompare(b.value),
        );
    });
    if (values.length === 0) continue;
    if (values.length === 1) {
      groups.push({
        kind: "static",
        id,
        chips: values.map(({ axis, value, label }) => ({ axis, value, label })),
      });
      continue;
    }
    const allPressed = values.every((v) => v.active);
    groups.push({
      kind: "lens",
      id,
      allCount: values.length,
      allPressed,
      chips: values.map(({ axis, value, label, active }) => ({
        axis,
        value,
        label,
        pressed: !allPressed && active,
      })),
    });
  }
  if (state.worktimeExtent.length > 0) {
    groups.push({
      kind: "static",
      id: "omfattning",
      chips: state.worktimeExtent.map((value) => ({
        axis: "worktimeExtent",
        value,
        label: resolveLabel("worktimeExtent", value),
      })),
    });
  }
  const qChips = buildQChips(state.q);
  if (qChips.length > 0) groups.push({ kind: "removable", id: "sokord", chips: qChips });
  return groups;
}

/**
 * #2366 — the state after a lens click, or `null` when the click changes nothing. In the
 * all-state a value click keeps only that value active and parks the rest of its group; in a
 * narrowed group a pressed value is parked and a parked one comes back; a group left with no
 * active value returns to "Alla", as does the "Alla" chip. Other groups are untouched. The
 * result's parked values are normalised like every other writer's, and a parked value an active
 * value covers is dropped ({@link pruneCoveredParked}), so "Alla" does not bring it back.
 */
export function applyLensClick(
  state: JobbUrlState,
  groupId: LensGroupId,
  target: LensTarget,
  parents: ConceptParents = {},
): JobbUrlState | null {
  const axes: ReadonlyArray<LensValueAxis> = LENS_VALUE_AXES[groupId];
  // A hand-edited URL can repeat a value (`?municipality=a.a`), which the chips show once.
  const active = Object.fromEntries(
    axes.map((axis) => [axis, [...new Set(activeLensValues(state, axis))]]),
  ) as Record<LensValueAxis, string[]>;
  const parkedState = pruneCoveredParked(state, normalizeParked(state, state.parked), parents);
  const parked = Object.fromEntries(
    axes.map((axis) => [axis, parkedLensValues(parkedState, axis)]),
  ) as Record<LensValueAxis, ReadonlyArray<string>>;
  const allState = axes.every((axis) => parked[axis].length === 0);
  const nextActive: Partial<Record<LensValueAxis, ReadonlyArray<string>>> = {};
  const nextParked: Partial<Record<LensValueAxis, ReadonlyArray<string>>> = {};
  const restoreAll = () => {
    for (const axis of axes) {
      nextActive[axis] = [...active[axis], ...parked[axis]];
      nextParked[axis] = [];
    }
  };

  if (target.kind === "all") {
    if (allState) return null;
    restoreAll();
  } else {
    const { axis, value } = target;
    if (!axes.includes(axis)) return null;
    const isActive = active[axis].includes(value);
    if (!isActive && !parked[axis].includes(value)) return null;
    if (allState) {
      const valueCount = axes.reduce((n, a) => n + active[a].length, 0);
      if (valueCount < 2) return null;
      for (const a of axes) {
        nextActive[a] = a === axis ? [value] : [];
        nextParked[a] = active[a].filter((v) => a !== axis || v !== value);
      }
    } else if (isActive) {
      const activeLeft = axes.reduce((n, a) => n + active[a].length, 0) - 1;
      if (activeLeft === 0) {
        restoreAll();
      } else {
        nextActive[axis] = active[axis].filter((v) => v !== value);
        nextParked[axis] = [...parked[axis], value];
      }
    } else {
      nextActive[axis] = [...active[axis], value];
      nextParked[axis] = parked[axis].filter((v) => v !== value);
    }
  }

  const next = withLensValues(state, nextActive);
  return {
    ...next,
    parked: pruneCoveredParked(
      next,
      normalizeParked(next, withLensValues(parkedState, nextParked)),
      parents,
    ),
  };
}

/**
 * #2395 — `base` with the given lens value-axes replaced: a concept-id axis takes the list, and
 * Distans is on when its list holds a value. Writes an active state and a parked state alike.
 */
function withLensValues<T extends Pick<JobbUrlState, LensAxis | "remote">>(
  base: T,
  values: Partial<Record<LensValueAxis, ReadonlyArray<string>>>,
): T {
  const out: Pick<JobbUrlState, LensAxis | "remote"> = { ...base };
  for (const axis of Object.keys(values) as LensValueAxis[]) {
    const list = values[axis] ?? [];
    if (axis === "remote") out.remote = list.length > 0;
    else out[axis] = list;
  }
  return { ...base, ...out };
}

/**
 * #2366 — whether `next` differs from `prev` only by lens moves: within each lens group the same
 * values, active and parked together, and every other part of the search unchanged. A value may
 * also have gone because an active wider value in `next` covers it ({@link pruneCoveredParked}):
 * a lens click drops it, and no popover can remove a value its active parent covers. A lens click
 * is view-state over one search and is never stored (senior-cto-advisor, 2026-12-01), so the hero
 * field leaves its saved-or-not state alone for it.
 */
export function isLensMove(
  prev: JobbUrlState,
  next: JobbUrlState,
  parents: ConceptParents = {},
): boolean {
  const sameSet = (a: ReadonlyArray<string>, b: ReadonlyArray<string>) => {
    const left = new Set(a);
    const right = new Set(b);
    return left.size === right.size && [...left].every((v) => right.has(v));
  };
  const prevParked = normalizeParked(prev, prev.parked);
  const nextParked = normalizeParked(next, next.parked);
  // Distans is an Ort value (#2395), so a click that moves only Distans is a lens move too.
  const groups: ReadonlyArray<ReadonlyArray<LensValueAxis>> = Object.values(LENS_VALUE_AXES);
  const valuesOf = (state: JobbUrlState, parked: JobbParkedState, axis: LensValueAxis) => [
    ...activeLensValues(state, axis),
    ...parkedLensValues(parked, axis),
  ];
  const lensValuesKept = groups.every((axes) => {
    const nextActive = new Set<string>(axes.flatMap((axis) => activeLensValues(next, axis)));
    const nextValues = new Set<string>(axes.flatMap((axis) => valuesOf(next, nextParked, axis)));
    const covered = (value: string) => {
      const parent = parents[value];
      return parent !== undefined && nextActive.has(parent);
    };
    const prevKept = axes
      .flatMap((axis) => valuesOf(prev, prevParked, axis))
      .filter((value) => nextValues.has(value) || !covered(value));
    return sameSet(prevKept, [...nextValues]);
  });
  const activeMoved = groups.some((axes) =>
    axes.some((axis) => !sameSet(activeLensValues(prev, axis), activeLensValues(next, axis))),
  );
  return (
    lensValuesKept &&
    activeMoved &&
    prev.q === next.q &&
    prev.junior === next.junior &&
    sameSet(prev.worktimeExtent, next.worktimeExtent) &&
    sameSet(prev.matchGrades, next.matchGrades) &&
    sameSet(prev.employer ?? [], next.employer ?? [])
  );
}

/**
 * #2366 — the concept ids the chip panel names: every active value on the six concept-id axes and
 * every parked value, once each. The page resolves them in one labels read. A parked Distans is
 * no concept id and is named by the panel's own copy.
 */
export function chipConceptIds(state: JobbUrlState): string[] {
  const parked = state.parked;
  return [
    ...new Set([
      ...state.region,
      ...state.municipality,
      ...state.occupationGroup,
      ...state.occupationName,
      ...state.employmentType,
      ...state.worktimeExtent,
      ...(parked === undefined ? [] : LENS_AXES.flatMap((axis) => parked[axis])),
    ]),
  ];
}
