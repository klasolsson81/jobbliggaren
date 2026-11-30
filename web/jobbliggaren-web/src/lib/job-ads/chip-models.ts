import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import {
  LENS_GROUPS,
  normalizeParked,
  type JobbParkedState,
  type JobbUrlState,
  type LensAxis,
  type LensGroupId,
} from "./search-params";
import { excludedTermOf } from "./search-text-grammar";

/**
 * Delad chip-modell + borttagnings-helpers (Fas E2h, architect F6 +
 * E2d-CTO F4-mandatet — SPOT). Konsumeras av BÅDE results-toolbarens
 * filter-chips och hero-sökfältets in-field-chips: × i fältet och × i
 * toolbaren är SAMMA state-operation, två renderingar. Label-källorna
 * skiljer (toolbar: server-resolverade labels per ADR 0043; fältet:
 * taxonomy-trädet) → injicerad resolver, inte två deriveringar.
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
 * Bygger chip-listan ur URL-staten (E2g-principen — chips DERIVERAS, ingen
 * egen lista). Ordning: region → municipality → occupationGroup (geografin
 * samlad, E2b-architect-dom) → occupationName (#2199, same dimension) →
 * employmentType → worktimeExtent (Klass 2) → q-ord sist.
 */
export function buildChipModels(
  state: JobbUrlState,
  resolveLabel: ConceptLabelResolver,
  opts?: { includeQ?: boolean },
): SearchChip[] {
  const chips: SearchChip[] = [
    ...state.region.map<SearchChip>((id) => ({
      axis: "region",
      value: id,
      label: resolveLabel("region", id),
    })),
    ...state.municipality.map<SearchChip>((id) => ({
      axis: "municipality",
      value: id,
      label: resolveLabel("municipality", id),
    })),
    ...state.occupationGroup.map<SearchChip>((id) => ({
      axis: "occupationGroup",
      value: id,
      label: resolveLabel("occupationGroup", id),
    })),
    ...state.occupationName.map<SearchChip>((id) => ({
      axis: "occupationName",
      value: id,
      label: resolveLabel("occupationName", id),
    })),
    ...state.employmentType.map<SearchChip>((id) => ({
      axis: "employmentType",
      value: id,
      label: resolveLabel("employmentType", id),
    })),
    ...state.worktimeExtent.map<SearchChip>((id) => ({
      axis: "worktimeExtent",
      value: id,
      label: resolveLabel("worktimeExtent", id),
    })),
  ];
  if (opts?.includeQ) chips.push(...buildQChips(state.q));
  return chips;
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
 * Tar bort EN chip ur staten — samma operation oavsett rendering (fält/
 * toolbar). Dimension: filtrera bort conceptId. q: ta bort första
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

/**
 * Label-resolver ur FE-taxonomy-trädet (fält-sidan; toolbaren injicerar
 * sina server-resolverade labels i stället). Okänt id (stale URL/snapshot)
 * → `copy.unknownCode` — samma graceful-fallback som ADR 0043 Beslut B/
 * toolbaren, aldrig throw.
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
  // Klass 2 — platta listor (anställningsform/omfattning). Fält-sidans resolver;
  // toolbaren injicerar i stället sina server-resolverade labels
  // (/taxonomy/labels är kind-agnostisk sedan PR-1).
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
  axis: LensAxis;
  value: string;
  label: string;
  pressed: boolean;
}

/** #2366 — a value shown without a control: the only value of its group, or Omfattning's. */
export interface StaticChip {
  axis: DimensionAxis;
  value: string;
  label: string;
}

export type ChipGroupId = LensGroupId | "omfattning" | "sokord";

/**
 * #2366 — one row of the chip panel. `remote` marks the Ort row's Distans element: the backend
 * unions Distans into the place predicate, so a narrowed Ort row that left it out would misstate
 * the list. It is no lens value: never a button, never parked, not counted in "Alla".
 */
export type ChipGroup =
  | {
      kind: "lens";
      id: LensGroupId;
      /** Active and parked values together: what "Alla" restores. */
      allCount: number;
      allPressed: boolean;
      chips: LensChip[];
      remote?: true;
    }
  | { kind: "static"; id: LensGroupId | "omfattning"; chips: StaticChip[]; remote?: true }
  | { kind: "removable"; id: "sokord"; chips: SearchChip[] };

/**
 * #2366 — for a value with a wider value in its own dimension, that value: a municipality's
 * region, an occupation name's group. Read from the labels response; a value missing from it has
 * none known.
 */
export type ConceptParents = Readonly<Record<string, string>>;

/**
 * #2366 — the parked values left once those an active value covers are dropped. A parked
 * municipality whose region is active, or a parked name whose group is active, is listed anyway,
 * so a chip calling it set aside would be false. The same rule as `toggleWholeRegion`.
 */
export function pruneCoveredParked(
  state: JobbUrlState,
  parked: JobbParkedState,
  parents: ConceptParents,
): JobbParkedState {
  const out: Record<LensAxis, ReadonlyArray<string>> = { ...parked };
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

/** #2366 — what a lens click hit: the group's "Alla" chip or one of its values. */
export type LensTarget =
  | { kind: "all" }
  | { kind: "value"; axis: LensAxis; value: string };

const LENS_GROUP_ORDER: ReadonlyArray<LensGroupId> = ["ort", "yrke", "anstallning"];

const SV_COLLATOR = new Intl.Collator("sv");

/**
 * #2366 — the chip panel's rows, in the order Ort, Yrke, Anställning, Omfattning, Sökord. A lens
 * group lists its active and parked values in axis order and then by label, so a lens click never
 * moves a chip: the panel keys each chip by axis and value, and a chip that keeps its place keeps
 * its DOM node and its focus. A group with one value has nothing to narrow and renders it static.
 */
export function buildChipGroups(
  state: JobbUrlState,
  resolveLabel: ConceptLabelResolver,
  parents: ConceptParents = {},
): ChipGroup[] {
  const parked = pruneCoveredParked(state, normalizeParked(state, state.parked), parents);
  const groups: ChipGroup[] = [];
  for (const id of LENS_GROUP_ORDER) {
    const remote = id === "ort" && state.remote ? ({ remote: true } as const) : {};
    const values = LENS_GROUPS[id].flatMap((axis) => {
      const active = new Set(state[axis]);
      return [...new Set([...state[axis], ...parked[axis]])]
        .map((value) => ({
          axis,
          value,
          label: resolveLabel(axis, value),
          active: active.has(value),
        }))
        .sort(
          (a, b) =>
            SV_COLLATOR.compare(a.label, b.label) || a.value.localeCompare(b.value),
        );
    });
    if (values.length < 2) {
      if (values.length === 0 && !("remote" in remote)) continue;
      groups.push({
        kind: "static",
        id,
        chips: values.map(({ axis, value, label }) => ({ axis, value, label })),
        ...remote,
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
      ...remote,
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
  const axes: ReadonlyArray<LensAxis> = LENS_GROUPS[groupId];
  // A hand-edited URL can repeat a value (`?municipality=a.a`), which the chips show once.
  const active = Object.fromEntries(
    axes.map((axis) => [axis, [...new Set(state[axis])]]),
  ) as Record<LensAxis, string[]>;
  const parked = pruneCoveredParked(state, normalizeParked(state, state.parked), parents);
  const allState = axes.every((axis) => parked[axis].length === 0);
  const nextActive: Partial<Record<LensAxis, ReadonlyArray<string>>> = {};
  const nextParked: Partial<Record<LensAxis, ReadonlyArray<string>>> = {};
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

  const next: JobbUrlState = { ...state, ...nextActive };
  return {
    ...next,
    parked: pruneCoveredParked(next, normalizeParked(next, { ...parked, ...nextParked }), parents),
  };
}

/**
 * #2366 — whether `next` differs from `prev` only by lens moves: within each lens group the same
 * values, active and parked together, and every other part of the search unchanged. A lens click
 * is view-state over one search and is never stored (senior-cto-advisor, 2026-12-01), so the
 * hero field leaves its saved-or-not state alone for it.
 */
export function isLensMove(prev: JobbUrlState, next: JobbUrlState): boolean {
  const sameSet = (a: ReadonlyArray<string>, b: ReadonlyArray<string>) => {
    const left = new Set(a);
    const right = new Set(b);
    return left.size === right.size && [...left].every((v) => right.has(v));
  };
  const prevParked = normalizeParked(prev, prev.parked);
  const nextParked = normalizeParked(next, next.parked);
  const lensValuesKept = Object.values(LENS_GROUPS).every((axes) =>
    sameSet(
      axes.flatMap((axis) => [...prev[axis], ...prevParked[axis]]),
      axes.flatMap((axis) => [...next[axis], ...nextParked[axis]]),
    ),
  );
  const activeMoved = Object.values(LENS_GROUPS).some((axes) =>
    axes.some((axis) => !sameSet(prev[axis], next[axis])),
  );
  return (
    lensValuesKept &&
    activeMoved &&
    prev.q === next.q &&
    prev.remote === next.remote &&
    prev.junior === next.junior &&
    sameSet(prev.worktimeExtent, next.worktimeExtent) &&
    sameSet(prev.matchGrades, next.matchGrades) &&
    sameSet(prev.employer ?? [], next.employer ?? [])
  );
}

/**
 * #2366 — the concept ids the chip panel names: every active value on the six concept-id axes and
 * every parked value, once each. The page resolves them in one labels read.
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
      ...(parked === undefined ? [] : Object.values(parked).flat()),
    ]),
  ];
}
