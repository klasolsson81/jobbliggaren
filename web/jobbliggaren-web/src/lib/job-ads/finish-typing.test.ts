import { readFileSync } from "node:fs";
import { dirname, resolve as resolvePath } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { taxonomyTreeSchema } from "@/lib/dto/taxonomy";
import {
  applyLensClick,
  buildTaxonomyLabelResolver,
  removeChipFromState,
  withTaxonomyParents,
} from "./chip-models";
import { clearRegionColumn, toggleMunicipalityInRegion, toggleWholeRegion } from "./ort-selection";
import { EMPTY_PARKED, type JobbUrlState, type LensGroupId } from "./search-params";
import {
  beginsOneOf,
  buildLabelIndex,
  finishTyping,
  parseSearchText,
  serializeSearchText,
  updateTextForStateChange,
  type Choice,
} from "./tokenize";

/**
 * #2579 — a word half typed in the search field is searched together with the next choice in another control. Run on the
 * backend's own taxonomy, because which words are names, and which names begin alike, is what decides the result.
 */

const TAXONOMY_DIR = resolvePath(
  dirname(fileURLToPath(import.meta.url)),
  "../../../../../src/Jobbliggaren.Infrastructure/Taxonomy",
);
const readSource = (file: string): object => {
  const parsed: unknown = JSON.parse(readFileSync(resolvePath(TAXONOMY_DIR, file), "utf8"));
  if (parsed === null || typeof parsed !== "object") throw new Error(`${file} is not an object`);
  return parsed;
};
const taxonomy = taxonomyTreeSchema.parse({
  ...readSource("taxonomy-snapshot.json"),
  ...readSource("klass2-taxonomy.json"),
});
const index = buildLabelIndex(taxonomy);
const resolve = buildTaxonomyLabelResolver(taxonomy, {
  coded: (_conceptId, fallback) => fallback,
  unknownCode: (code) => `Okänd kod (${code})`,
});

function found<T>(value: T | undefined, name: string): T {
  if (value === undefined) throw new Error(`"${name}" is not in the taxonomy`);
  return value;
}
const regionNamed = (name: string) => found(taxonomy.regions.find((r) => r.label === name), name);
const regionOf = (name: string) =>
  found(taxonomy.regions.find((r) => r.municipalities.some((m) => m.label === name)), name);
const municipality = (name: string) =>
  found(regionOf(name).municipalities.find((m) => m.label === name), name).conceptId;
const region = (name: string) => regionNamed(name).conceptId;
const group = (name: string) =>
  found(taxonomy.occupationFields.flatMap((f) => f.occupationGroups).find((g) => g.label === name), name).conceptId;
const worktime = (name: string) => found(taxonomy.worktimeExtents.find((w) => w.label === name), name).conceptId;
const field = (name: string) => found(taxonomy.occupationFields.find((f) => f.label === name), name);

const VG = "Västra Götalands län";
const SOFTWARE = "Mjukvaru- och systemutvecklare m.fl.";

const EMPTY: JobbUrlState = {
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
  hideApplied: false,
  employer: [],
  sortBy: "PublishedAtDesc",
  parked: EMPTY_PARKED,
};
const search = (part: Partial<JobbUrlState>): JobbUrlState => ({ ...EMPTY, ...part });

/** A click in another control: the name or names it passes, and what it does to the search. */
interface Click {
  readonly name: Choice | undefined;
  readonly to: (shown: JobbUrlState) => JobbUrlState;
}
const kommun = (name: string): Click => ({
  name,
  to: (shown) => {
    const { conceptId, municipalities } = regionOf(name);
    const all = municipalities.map((m) => m.conceptId);
    return { ...shown, ...toggleMunicipalityInRegion(shown, municipality(name), conceptId, all) };
  },
});
const lan = (name: string): Click => ({
  name,
  to: (shown) => {
    const { conceptId, municipalities } = regionNamed(name);
    return { ...shown, ...toggleWholeRegion(shown, conceptId, municipalities.map((m) => m.conceptId)) };
  },
});
const yrkesgrupp = (name: string): Click => ({
  name,
  to: (shown) => ({ ...shown, occupationGroup: [...shown.occupationGroup, group(name)] }),
});
const removeWord = (word: string): Click => ({
  name: word,
  to: (shown) => removeChipFromState(shown, { axis: "q", value: word, label: word }),
});
const set = (part: Partial<JobbUrlState>, name?: string): Click => ({
  name,
  to: (shown) => ({ ...shown, ...part }),
});

/** "Välj alla yrkesgrupper" in a yrkesområde. */
const valjAlla = (name: string): Click => {
  const { label, occupationGroups } = field(name);
  const ids = occupationGroups.map((g) => g.conceptId);
  return {
    name: [label, ...occupationGroups.map((g) => g.label)],
    to: (shown) => ({ ...shown, occupationGroup: [...new Set([...shown.occupationGroup, ...ids])] }),
  };
};
/** "Alla" in a row of the chip panel, which holds `names`. */
const alla = (row: LensGroupId, ...names: string[]): Click => ({
  name: names,
  to: (shown) => applyLensClick(shown, row, { kind: "all" }, withTaxonomyParents({}, taxonomy)) ?? shown,
});
/** "Rensa" over the kommuner of one län. */
const rensaLan = (name: string): Click => ({
  name: undefined,
  to: (shown) => {
    const { conceptId, municipalities } = regionNamed(name);
    return { ...shown, ...clearRegionColumn(shown, conceptId, municipalities.map((m) => m.conceptId)) };
  },
});

/**
 * The field shows `searched`, or the text `said` when given; then its text is edited to `typed`, and `click` follows with no
 * commit point between.
 */
function finish(searched: Partial<JobbUrlState>, typed: string, click: Click, said?: string) {
  const shown = search(searched);
  const applied = parseSearchText(said ?? serializeSearchText(shown, resolve, index), index, null);
  return finishTyping(
    { text: typed, applied },
    shown,
    click.to(shown),
    click.name,
    taxonomy,
    resolve,
    index,
  );
}

interface Row {
  readonly searched?: Partial<JobbUrlState>;
  readonly typed: string;
  readonly click: Click;
  readonly text: string;
  readonly next: Partial<JobbUrlState>;
}
function expectRow({ searched = {}, typed, click, text, next }: Row) {
  const finished = finish(searched, typed, click);
  expect(finished?.text).toBe(text);
  expect(finished?.next).toEqual(search(next));
}

describe("a word that is only the beginning of the name clicked counts as the click", () => {
  const goteborg = { municipality: [municipality("Göteborg")] };

  it.each<[string, Row]>([
    ["göte", { typed: "göte", click: kommun("Göteborg"), text: "Göteborg", next: goteborg }],
    ["in capitals", { typed: "GÖTE", click: kommun("Göteborg"), text: "Göteborg", next: goteborg }],
    ["with a plus", { typed: "+göte", click: kommun("Göteborg"), text: "Göteborg", next: goteborg }],
    ["the whole name", { typed: "göteborg", click: kommun("Göteborg"), text: "göteborg", next: goteborg }],
    [
      "between other words",
      {
        typed: "java göte volvo",
        click: kommun("Göteborg"),
        text: "Göteborg java volvo",
        next: { ...goteborg, q: "java volvo" },
      },
    ],
    [
      "over two words, the first searched at its space",
      { searched: { q: "västra" }, typed: "västra göt", click: lan(VG), text: VG, next: { region: [region(VG)] } },
    ],
    [
      "over two words, the first a kommun searched at its space",
      {
        searched: { municipality: [municipality("Kalmar")] },
        typed: "kalmar lä",
        click: lan("Kalmar län"),
        text: "Kalmar län",
        next: { region: [region("Kalmar län")] },
      },
    ],
    [
      "over two words of a kommun",
      {
        searched: { q: "upplands" },
        typed: "upplands vä",
        click: kommun("Upplands Väsby"),
        text: "Upplands Väsby",
        next: { municipality: [municipality("Upplands Väsby")] },
      },
    ],
    [
      "a kommun with a hyphen, typed with a space",
      {
        searched: { q: "upplands" },
        typed: "upplands br",
        click: kommun("Upplands-Bro"),
        text: "Upplands-Bro",
        next: { municipality: [municipality("Upplands-Bro")] },
      },
    ],
    [
      "a yrkesgrupp with a comma, which the field cannot write",
      {
        searched: { q: "butikssäljare" },
        typed: "butikssäljare dag",
        click: yrkesgrupp("Butikssäljare, dagligvaror"),
        text: "",
        next: { occupationGroup: [group("Butikssäljare, dagligvaror")] },
      },
    ],
    ...["Butikssäljare, dagligvaror", "Butikssäljare, dag", "butikssäljare ,dag"].map((typed): [string, Row] => [
      `a yrkesgrupp written with its comma: "${typed}"`,
      {
        typed,
        click: yrkesgrupp("Butikssäljare, dagligvaror"),
        text: "",
        next: { occupationGroup: [group("Butikssäljare, dagligvaror")] },
      },
    ]),
    ...["ljus, ljud", "Ljus-, ljud", "ljus-, ljud- och"].map((typed): [string, Row] => [
      `a yrkesgrupp with a hyphen before its comma: "${typed}"`,
      {
        typed,
        click: yrkesgrupp("Ljus-, ljud- och scentekniker"),
        text: "",
        next: { occupationGroup: [group("Ljus-, ljud- och scentekniker")] },
      },
    ]),
    [
      "a yrkesgrupp with a comma, the first word searched at the comma, beside other words",
      {
        searched: { q: "volvo butikssäljare" },
        typed: "volvo butikssäljare, dag, göteborg",
        click: yrkesgrupp("Butikssäljare, dagligvaror"),
        text: "Göteborg volvo",
        next: {
          occupationGroup: [group("Butikssäljare, dagligvaror")],
          municipality: [municipality("Göteborg")],
          q: "volvo",
        },
      },
    ],
    [
      "an occupation name with a comma",
      {
        searched: { q: "undersköterska" },
        typed: "undersköterska hemtj",
        click: set({ occupationName: ["name_id"] }, "Undersköterska, hemtjänst, äldreboende och habilitering"),
        text: "",
        next: { occupationName: ["name_id"] },
      },
    ],
    ["Distans", { typed: "dist", click: set({ remote: true }, "Distans"), text: "", next: { remote: true } }],
    [
      "Distans, searched as a word and erased before",
      { searched: { q: "distans" }, typed: "", click: set({ remote: true }, "Distans"), text: "", next: { remote: true } },
    ],
    [
      "Distans, searched as a word and half erased before",
      {
        searched: { q: "distans" },
        typed: "dist",
        click: set({ remote: true }, "Distans"),
        text: "",
        next: { remote: true },
      },
    ],
    [
      "the junior filter",
      { typed: "junior", click: set({ junior: true }, "Juniora IT-jobb"), text: "", next: { junior: true } },
    ],
    [
      "an occupation name",
      {
        typed: "undersk",
        click: set({ occupationName: ["name_id"] }, "Undersköterska"),
        text: "",
        next: { occupationName: ["name_id"] },
      },
    ],
    [
      "an occupation name, searched as a word and erased before",
      {
        searched: { q: "receptionist" },
        typed: "",
        click: set({ occupationName: ["name_id"] }, "Receptionist"),
        text: "",
        next: { occupationName: ["name_id"] },
      },
    ],
    [
      "a word its × removes",
      { searched: { q: "java" }, typed: "jav", click: removeWord("java"), text: "", next: {} },
    ],
    [
      "a kommun its untick removes",
      { searched: goteborg, typed: "Göteb", click: kommun("Göteborg"), text: "", next: {} },
    ],
  ])("%s", (_name, row) => expectRow(row));
});

describe("any other word is searched too", () => {
  it.each<[string, Row]>([
    [
      "a word to leave out",
      {
        typed: "-göte",
        click: kommun("Göteborg"),
        text: "Göteborg -göte",
        next: { municipality: [municipality("Göteborg")], q: "-göte" },
      },
    ],
    [
      "the beginning of another name than the one clicked",
      {
        searched: { municipality: [municipality("Göteborg")] },
        typed: "Göteb",
        click: kommun("Malmö"),
        text: "Malmö Göteb",
        next: { municipality: [municipality("Malmö")], q: "Göteb" },
      },
    ],
    [
      "a word after a comma that the clicked name does not have",
      {
        typed: "upplands, br",
        click: kommun("Upplands-Bro"),
        text: "Upplands-Bro br",
        next: { municipality: [municipality("Upplands-Bro")], q: "br" },
      },
    ],
    [
      "a kommun, before a comma and the beginning of the name clicked",
      {
        searched: { municipality: [municipality("Göteborg")] },
        typed: "göteborg, mö",
        click: kommun("Mölndal"),
        text: "Göteborg Mölndal",
        next: { municipality: [municipality("Göteborg"), municipality("Mölndal")] },
      },
    ],
    [
      "a longer word than the one × removes",
      {
        searched: { q: "java" },
        typed: "javascript",
        click: removeWord("java"),
        text: "javascript",
        next: { q: "javascript" },
      },
    ],
    [
      "a name of its own that the clicked name begins with",
      {
        typed: "mark",
        click: kommun("Markaryd"),
        text: "Markaryd Mark",
        next: { municipality: [municipality("Markaryd"), municipality("Mark")] },
      },
    ],
  ])("%s", (_name, row) => expectRow(row));

  it("a word finished with a space is a search already, so nothing is unfinished", () => {
    const searched = search({ q: "göte" });
    const chosen = kommun("Göteborg").to(searched);
    expect(finish(searched, "göte ", kommun("Göteborg"))).toBeNull();
    expect(updateTextForStateChange("göte ", searched, chosen, taxonomy, resolve, index)).toBe("Göteborg göte");
  });
});

describe("a whole name in the text stays whole when the name clicked begins with the same word", () => {
  it("two kommuner", () =>
    expectRow({
      searched: { municipality: [municipality("Upplands Väsby")] },
      typed: "Upplands Väsby volvo",
      click: kommun("Upplands-Bro"),
      text: "Upplands Väsby Upplands-Bro volvo",
      next: { municipality: [municipality("Upplands Väsby"), municipality("Upplands-Bro")], q: "volvo" },
    }));

  it.each([
    ["Civilingenjörsyrken inom elektroteknik", "Civilingenjörsyrken inom maskinteknik"],
    ["Chefer inom handel", "Chefer inom äldreomsorg"],
    ["Övriga IT-specialister", "Övriga designer och formgivare"],
  ])("two yrkesgrupper: %s, then %s", (searched, clicked) =>
    expectRow({
      searched: { occupationGroup: [group(searched)] },
      typed: `${searched} volvo`,
      click: yrkesgrupp(clicked),
      text: `${searched} ${clicked} volvo`,
      next: { occupationGroup: [group(searched), group(clicked)], q: "volvo" },
    }),
  );

  it("a län not searched yet, which takes in its kommun", () =>
    expectRow({
      typed: "kalmar län",
      click: kommun("Kalmar"),
      text: "kalmar län",
      next: { region: [region("Kalmar län")] },
    }));
});

describe("the choice wins over the text", () => {
  const VOLVO = { q: "volvo" };
  const MALMO_SET_ASIDE = {
    municipality: [municipality("Göteborg")],
    parked: { ...EMPTY_PARKED, municipality: [municipality("Malmö")] },
  };
  const BOTH = { municipality: [municipality("Göteborg"), municipality("Malmö")] };

  it.each<[string, Row]>([
    [
      "Alla takes Heltid away though the text still says it",
      {
        searched: { worktimeExtent: [worktime("Heltid")] },
        typed: "Heltid volvo",
        click: set({ worktimeExtent: [] }),
        text: "volvo",
        next: VOLVO,
      },
    ],
    [
      "Deltid wins over a typed heltid",
      {
        typed: "heltid",
        click: set({ worktimeExtent: [worktime("Deltid")] }, "Deltid"),
        text: "Deltid",
        next: { worktimeExtent: [worktime("Deltid")] },
      },
    ],
    [
      "a typed kommun does not narrow the whole län ticked",
      {
        typed: "växjö",
        click: lan("Kronobergs län"),
        text: "Kronobergs län",
        next: { region: [region("Kronobergs län")] },
      },
    ],
    [
      "nor when its name begins the län's",
      {
        typed: "stockholm",
        click: lan("Stockholms län"),
        text: "Stockholms län",
        next: { region: [region("Stockholms län")] },
      },
    ],
    [
      "nor a whole län searched before, when something else is ticked",
      {
        searched: { region: [region(VG)] },
        typed: `${VG} göteborg`,
        click: kommun("Malmö"),
        text: `${VG} Malmö`,
        next: { region: [region(VG)], municipality: [municipality("Malmö")] },
      },
    ],
    [
      "but a län erased from the text gives way to the kommun typed instead",
      {
        searched: { region: [region("Stockholms län")] },
        typed: "solna",
        click: kommun("Malmö"),
        text: "Malmö Solna",
        next: { municipality: [municipality("Malmö"), municipality("Solna")] },
      },
    ],
    [
      "an emptied field takes away what it said, and nothing of the choice",
      {
        searched: { region: [region("Skåne län")], q: "java" },
        typed: "",
        click: kommun("Göteborg"),
        text: "Göteborg",
        next: { municipality: [municipality("Göteborg")] },
      },
    ],
    [
      "Alla in the chips keeps a kommun erased from the text",
      {
        searched: MALMO_SET_ASIDE,
        typed: "",
        click: alla("ort", "Göteborg", "Malmö"),
        text: "Göteborg Malmö",
        next: BOTH,
      },
    ],
    [
      "also when the beginning of it is left",
      {
        searched: MALMO_SET_ASIDE,
        typed: "göte",
        click: alla("ort", "Göteborg", "Malmö"),
        text: "Göteborg Malmö",
        next: BOTH,
      },
    ],
    [
      "and when it is Distans that was set aside",
      {
        searched: { municipality: [municipality("Göteborg")], parked: { ...EMPTY_PARKED, remote: true } },
        typed: "",
        click: alla("ort", "Distans", "Göteborg"),
        text: "Göteborg",
        next: { municipality: [municipality("Göteborg")], remote: true },
      },
    ],
    [
      "but a yrkesgrupp erased is not brought back by Alla in the place row",
      {
        searched: { ...MALMO_SET_ASIDE, occupationGroup: [group("Systemadministratörer")] },
        typed: "Göteborg",
        click: alla("ort", "Göteborg", "Malmö"),
        text: "Göteborg Malmö",
        next: BOTH,
      },
    ],
    [
      "and an erased kommun stays gone when another län is cleared",
      { searched: BOTH, typed: "Göteborg", click: rensaLan(VG), text: "", next: {} },
    ],
  ])("%s", (_name, row) => expectRow(row));

  it.each([
    ["", ""],
    ["python", "python"],
    ["system", ""],
  ])('a yrkesgrupp erased from the text is still in its whole yrkesområde, clicked after "%s"', (typed, q) => {
    const all = field("Data/IT").occupationGroups.map((g) => g.conceptId);
    const erased = group("Systemadministratörer");
    const finished = finish({ occupationGroup: [erased] }, typed, valjAlla("Data/IT"));
    expect(finished?.next).toEqual(search({ occupationGroup: [erased, ...all.filter((id) => id !== erased)], q }));
  });

  it("a beginning is read against every name of the click at once", () => {
    // Övriga ekonomer comes first in the yrkesområde, and alone it would take "övriga" and leave "jur" to be searched.
    const name = "Administration, ekonomi, juridik";
    const all = field(name).occupationGroups.map((g) => g.conceptId);
    expect(finish({}, "övriga jur", valjAlla(name))?.next).toEqual(search({ occupationGroup: all }));
  });

  it.each(["Administration, ekonomi, juridik", "administration, ekonomi, jur"])(
    'a yrkesområde with commas counts as "Välj alla" in it: "%s"',
    (typed) => {
      const name = "Administration, ekonomi, juridik";
      const all = field(name).occupationGroups.map((g) => g.conceptId);
      expect(finish({}, typed, valjAlla(name))?.next).toEqual(search({ occupationGroup: all }));
    },
  );

  it("a yrkesområde erased from the text is still in Alla, which names its yrkesgrupper", () => {
    const { occupationGroups } = field("Data/IT");
    const other = "Butikssäljare, dagligvaror";
    const active = occupationGroups.map((g) => g.conceptId);
    const finished = finish(
      { occupationGroup: active, parked: { ...EMPTY_PARKED, occupationGroup: [group(other)] } },
      "",
      alla("yrke", other, ...occupationGroups.map((g) => g.label)),
      "data/it",
    );
    expect(finished?.next).toEqual(search({ occupationGroup: [...active, group(other)] }));
  });

  it("a kommun unticked from a whole län stays out, though its name is typed", () => {
    const finished = finish({ region: [region(VG)] }, `${VG} göteborg`, kommun("Göteborg"));
    const others = regionNamed(VG).municipalities.map((m) => m.conceptId).filter((m) => m !== municipality("Göteborg"));
    expect(others).toHaveLength(48);
    expect(finished?.next).toEqual(search({ municipality: others }));
    const said = parseSearchText(finished?.text ?? "", index, null);
    expect(said.matches.map((m) => m.conceptId)).toEqual(others);
    expect(said.qWords).toEqual([]);
  });

  it("a lens click on a kommun erased from the text shows that kommun", () => {
    const [goteborg, malmo] = [municipality("Göteborg"), municipality("Malmö")];
    const finished = finish({ municipality: [goteborg, malmo] }, "Malmö", {
      name: "Göteborg",
      to: (shown) =>
        applyLensClick(
          shown,
          "ort",
          { kind: "value", axis: "municipality", value: goteborg },
          withTaxonomyParents({}, taxonomy),
        ) ?? shown,
    });
    expect(finished?.text).toBe("Göteborg");
    expect(finished?.next).toEqual(
      search({ municipality: [goteborg], parked: { ...EMPTY_PARKED, municipality: [malmo] } }),
    );
  });
});

describe("what the field shows afterwards", () => {
  const HIDE_APPLIED = set({ hideApplied: true });

  it.each<[string, Row]>([
    [
      "text that says the whole search is left as typed",
      {
        typed: "volvo göteborg",
        click: HIDE_APPLIED,
        text: "volvo göteborg",
        next: { municipality: [municipality("Göteborg")], q: "volvo", hideApplied: true },
      },
    ],
    [
      "also when it names a yrkesområde, which the search holds as its yrkesgrupper",
      {
        typed: "data/it volvo",
        click: HIDE_APPLIED,
        text: "data/it volvo",
        next: {
          occupationGroup: field("Data/IT").occupationGroups.map((g) => g.conceptId),
          q: "volvo",
          hideApplied: true,
        },
      },
    ],
  ])("%s", (_name, row) => expectRow(row));

  it("a word too short to search stays, and is reported", () => {
    const finished = finish({}, "x", kommun("Göteborg"));
    expect(finished?.text).toBe("Göteborg x");
    expect(finished?.next).toEqual(search({ municipality: [municipality("Göteborg")] }));
    expect(finished?.delta.tooShortQ).toEqual(["x"]);
    expect(finished?.applied.qWords).toEqual([]);
  });

  it("a word a limit refused stays, and is tried again", () => {
    const five = "-aa -bb -cc -dd -ee";
    const ticked = finish({ q: five }, `${five} -ff`, kommun("Göteborg"));
    expect(ticked?.text).toBe(`Göteborg ${five} -ff`);
    expect(ticked?.next.q).toBe(five);
    expect(ticked?.delta.rejectedExcluded).toEqual(["-ff"]);

    const freed = finish({ q: five }, `${five} -ff`, removeWord("-aa"));
    expect(freed?.text).toBe("-bb -cc -dd -ee -ff");
    expect(freed?.next.q).toBe("-bb -cc -dd -ee -ff");
  });

  it("nothing unfinished: the choice is left as it is", () => {
    expect(finish({ q: "java", municipality: [municipality("Göteborg")] }, "java göteborg", HIDE_APPLIED)).toBeNull();
  });
});

describe("updateTextForStateChange", () => {
  it("× on a word that is also part of a yrkesgrupp's name leaves the yrkesgrupp whole", () => {
    const prev = search({ occupationGroup: [group(SOFTWARE)], q: "systemutvecklare" });
    const text = serializeSearchText(prev, resolve, index);
    expect(text).toBe(`${SOFTWARE} systemutvecklare`);
    const next = removeWord("systemutvecklare").to(prev);
    expect(updateTextForStateChange(text, prev, next, taxonomy, resolve, index)).toBe(SOFTWARE);
  });

  it("a yrkesgrupp unticked inside a yrkesområde that the text names: the text names no more than the rest", () => {
    const all = field("Data/IT").occupationGroups.map((g) => g.conceptId);
    const rest = all.filter((id) => id !== group("Systemadministratörer"));
    const text = updateTextForStateChange(
      "data/it systemadministratörer",
      search({ occupationGroup: all }),
      search({ occupationGroup: rest }),
      taxonomy,
      resolve,
      index,
    );
    const said = parseSearchText(text, index, null);
    expect(said.matches).not.toEqual([]);
    expect(said.matches.filter((m) => m.kind !== "OccupationGroup" || !rest.includes(m.conceptId))).toEqual([]);
    expect(said.qWords).toEqual([]);
  });
});

/** Whether the numbers in the Ort menu can be right for every row. */
describe("beginsOneOf", () => {
  const places = taxonomy.regions.flatMap((r) => [r.label, ...r.municipalities.map((m) => m.label)]);
  const administration = field("Administration, ekonomi, juridik").occupationGroups.map((g) => g.conceptId);
  /** One more word is over the limit for a search text. */
  const FULL = `${"a".repeat(92)} västra`;

  /** As the menu asks it: with the search words that would be counted. */
  const begins = (searched: Partial<JobbUrlState>, typed: string) => {
    const shown = search(searched);
    const applied = parseSearchText(serializeSearchText(shown, resolve, index), index, null);
    const counted = finish(searched, typed, set({}))?.next ?? shown;
    return beginsOneOf(places, counted.q, typed, applied, index);
  };

  it.each<[string, Partial<JobbUrlState>, string, boolean]>([
    ["the beginning of a kommun", {}, "göte", true],
    ["the beginning of a kommun beside another word", {}, "volvo göte", true],
    ["the beginning of a län, its first word a kommun", { municipality: [municipality("Kalmar")] }, "kalmar lä", true],
    ["another word", {}, "volvo", false],
    ["a whole kommun, which is no free word", {}, "volvo göteborg", false],
    ["a beginning searched as a word already", { q: "göte" }, "göte volvo", false],
    ["a letter, too short to be searched", {}, "g", false],
    ["a searched word and one refused at the limit", { q: FULL }, `${FULL} göt`, true],
    [
      "another word, after a kommun that begins as another does",
      { municipality: [municipality("Upplands Väsby")] },
      "Upplands Väsby volvo",
      false,
    ],
    ["a whole län that begins with the name of its kommun", {}, "kalmar län", false],
  ])("%s", (_name, searched, typed, expected) => {
    expect(begins(searched, typed)).toBe(expected);
  });

  it("the rest of a name with a comma, its first word searched already", () => {
    const applied = parseSearchText("butikssäljare", index, null);
    const names = ["Butikssäljare, dagligvaror", "Butikssäljare, fackhandel"];
    const begins = (name: string, typed: string) =>
      beginsOneOf([name], "butikssäljare dag", `butikssäljare, ${typed}`, applied, index);
    expect(names.map((name) => begins(name, "dag"))).toEqual([true, false]);
  });

  it("a word after the names of a whole yrkesområde", () => {
    const searched = { occupationGroup: administration };
    const text = serializeSearchText(search(searched), resolve, index);
    expect(begins(searched, `${text} göte`)).toBe(true);
    expect(begins(searched, `${text} volvo`)).toBe(false);
  });
});
