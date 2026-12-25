import { describe, it, expect } from "vitest";
import {
  applyClaimsDelta,
  buildLabelIndex,
  claimsCarriedBy,
  EMPTY_CLAIMS,
  enforceClaims,
  getTokenRange,
  isTextRepresentable,
  parseSearchText,
  sameUrlState,
  serializeSearchText,
  updateTextForStateChange,
  withoutDisplacedWorktimeWords,
} from "./tokenize";
import { buildTaxonomyLabelResolver } from "./chip-models";
import type { JobbUrlState } from "./search-params";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";

const taxonomy: TaxonomyTree = {
  // ADR 0043-amendment 2026-06-13 (Klass 2) — required; not exercised here.
  employmentTypes: [],
  worktimeExtents: [],
  regions: [
    {
      conceptId: "CifL_Rzy_Mku",
      label: "Stockholms län",
      municipalities: [
        { conceptId: "AvNB_uwa_6n6", label: "Stockholm" },
        { conceptId: "zHxw_uJZ_NNh", label: "Solna" },
        { conceptId: "UPPL_vas_001", label: "Upplands Väsby" },
      ],
    },
    {
      conceptId: "oDpK_oQy_3Zc",
      label: "Västra Götalands län",
      municipalities: [{ conceptId: "PVZL_BQT_XtL", label: "Göteborg" }],
    },
  ],
  occupationFields: [
    {
      conceptId: "apaJ_2ja_LuF",
      label: "Data/IT",
      occupationGroups: [
        { conceptId: "MVqp_eS8_kDZ", label: "Systemutvecklare" },
        { conceptId: "Q5DF_juj_8do", label: "Mjukvaruarkitekt" },
        // Ambiguitets-fixture: yrkesgrupp som delar label med kommun.
        { conceptId: "AMBI_xxx_yyy", label: "Solna" },
      ],
    },
  ],
};

const index = buildLabelIndex(taxonomy);
// Kopian resolvern behöver. `coded` speglar vad den riktiga gör för ett id UTANFÖR den
// kodade mängden — fixturens id:n är påhittade, så de faller till källetiketten — och
// `unknownCode` speglar `ui.toolbar.unknownCode` i sv-katalogen ordagrant.
const labelCopy = {
  coded: (_conceptId: string, fallback: string) => fallback,
  unknownCode: (code: string) => `Okänd kod (${code})`,
};

const resolve = buildTaxonomyLabelResolver(taxonomy, labelCopy);

const empty: JobbUrlState = {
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
};

describe("parseSearchText (E2i C′)", () => {
  it("exakt unik label → dimension-anspråk; omatchat ord → q-ord", () => {
    const r = parseSearchText("göteborg volvo", index, null);
    expect(r.matches.map((m) => m.conceptId)).toEqual(["PVZL_BQT_XtL"]);
    expect(r.qWords).toEqual(["volvo"]);
  });

  it("greedy longest-match: flerords-label matchar ('Stockholms län')", () => {
    const r = parseSearchText("stockholms län volvo", index, null);
    expect(r.matches.map((m) => m.label)).toEqual(["Stockholms län"]);
    expect(r.qWords).toEqual(["volvo"]);
  });

  it("'Upplands Väsby' handskrivet matchar (VAL 2-bonusen)", () => {
    const r = parseSearchText("upplands väsby", index, null);
    expect(r.matches.map((m) => m.conceptId)).toEqual(["UPPL_vas_001"]);
    expect(r.qWords).toEqual([]);
  });

  it("ambiguitet (label på flera noder) → fritext, aldrig gissning", () => {
    const r = parseSearchText("solna", index, null);
    expect(r.matches).toEqual([]);
    expect(r.qWords).toEqual(["solna"]);
  });

  it("komma bryter n-gram: 'stockholms, län' matchar INTE flerords-labeln", () => {
    const r = parseSearchText("stockholms, län", index, null);
    expect(r.matches).toEqual([]);
    expect(r.qWords).toEqual(["stockholms", "län"]);
  });

  it("caret-ordet exkluderas och bryter n-gram-grannskap", () => {
    // Caret mitt i "göteb" (position 4) → ordet pågående, parsas ej.
    const r = parseSearchText("volvo göteb", index, 9);
    expect(r.qWords).toEqual(["volvo"]);
    expect(r.matches).toEqual([]);
  });

  it("caret efter avslutande mellanslag → allt parsas", () => {
    const r = parseSearchText("göteborg ", index, 9);
    expect(r.matches.map((m) => m.conceptId)).toEqual(["PVZL_BQT_XtL"]);
  });

  it("ledande + strippas; ett minus-ord blir ett uteslutet q-ord (#2143)", () => {
    const r = parseSearchText("+göteborg -deltid", index, null);
    expect(r.matches.map((m) => m.conceptId)).toEqual(["PVZL_BQT_XtL"]);
    expect(r.qWords).toEqual(["-deltid"]);
  });

  it("#2143: ett uteslutet ortnamn gör aldrig anspråk på orten", () => {
    const r = parseSearchText("systemutvecklare, göteborg -stockholm", index, null);
    expect(r.matches.map((m) => m.conceptId)).toEqual([
      "MVqp_eS8_kDZ",
      "PVZL_BQT_XtL",
    ]);
    expect(r.qWords).toEqual(["-stockholm"]);
  });

  it("#2143: ett uteslutet ord bryter n-gram-runnen åt båda håll", () => {
    // "-stockholms län": "län" är ett eget positivt ord, inte en del av länets label.
    const r = parseSearchText("-stockholms län", index, null);
    expect(r.matches).toEqual([]);
    expect(r.qWords).toEqual(["-stockholms", "län"]);
  });

  it("#2143: varje strecktyp och komma-limmat minus utesluter; kanonisk form är '-'", () => {
    const r = parseSearchText("lärare,−deltid –heltid +-sommar", index, null);
    expect(r.qWords).toEqual(["lärare", "-deltid", "-heltid", "-sommar"]);
  });

  it("#2143: bindestreck inne i ett ord utesluter inte", () => {
    const r = parseSearchText("e-handel Absolut-fjolljobb", index, null);
    expect(r.qWords).toEqual(["e-handel", "Absolut-fjolljobb"]);
  });

  it("#2143: all whitespace avgränsar, som på servern — inklistrat NBSP också", () => {
    const r = parseSearchText("lärare\u00a0-deltid", index, null);
    expect(r.qWords).toEqual(["lärare", "-deltid"]);
  });

  it("#2143: ett ensamt minus är en operator och skippas", () => {
    const r = parseSearchText("lärare - deltid", index, null);
    expect(r.qWords).toEqual(["lärare", "deltid"]);
  });

  it("dubbla avgränsare/tomma tokens skippas; q-ord ci-dedupe:as", () => {
    const r = parseSearchText("volvo,,  VOLVO  saab", index, null);
    expect(r.qWords).toEqual(["volvo", "saab"]);
  });
});

describe("getTokenRange", () => {
  it("hittar ordet under caret", () => {
    expect(getTokenRange("volvo göteb", 9)).toEqual({ start: 6, end: 11 });
  });
  it("null när caret står i avgränsar-rymd", () => {
    expect(getTokenRange("volvo  saab", 6)).toBeNull();
  });
});

describe("applyClaimsDelta (C′ regel 1 — delta, aldrig replace)", () => {
  it("nya anspråk adderas via composeSuggestionChip (per-län-norm ärvs)", () => {
    const claims = parseSearchText("göteborg volvo", index, null);
    const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);
    expect(r.next.municipality).toEqual(["PVZL_BQT_XtL"]);
    expect(r.next.q).toBe("volvo");
    expect(r.addedLabels).toEqual(["Göteborg", "volvo"]);
  });

  it("borttagna anspråk släpps — men POPOVER-valda dimensioner rörs inte (I1)", () => {
    const state: JobbUrlState = {
      ...empty,
      municipality: ["PVZL_BQT_XtL"],
      region: ["CifL_Rzy_Mku"], // popover-vald — texten gör inget anspråk
      q: "volvo",
    };
    const prev = parseSearchText("göteborg volvo", index, null);
    const next = parseSearchText("volvo", index, null);
    const r = applyClaimsDelta(state, prev, next, taxonomy);
    expect(r.next.municipality).toEqual([]);
    expect(r.next.region).toEqual(["CifL_Rzy_Mku"]); // orörd
    expect(r.next.q).toBe("volvo");
    expect(r.removedLabels).toEqual(["Göteborg"]);
  });

  it("OccupationField-anspråk materialiserar barn vid add och släpper dem vid remove", () => {
    const claims = parseSearchText("Data/IT", index, null);
    const added = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);
    expect(added.next.occupationGroup).toEqual([
      "MVqp_eS8_kDZ",
      "Q5DF_juj_8do",
      "AMBI_xxx_yyy",
    ]);
    const removed = applyClaimsDelta(
      added.next,
      claims,
      EMPTY_CLAIMS,
      taxonomy,
    );
    expect(removed.next.occupationGroup).toEqual([]);
  });

  it("I1-enforcement: region + egen kommun i texten → BÅDA i staten (normaliseringen viker, CTO BESLUT 2)", () => {
    const claims = parseSearchText(
      "västra götalands län göteborg",
      index,
      null,
    );
    const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);
    // Per-län-normaliseringen (kosmetik) får inte släcka text-claimat
    // helläns-val — unionen tål redundans.
    expect(r.next.region).toContain("oDpK_oQy_3Zc");
    expect(r.next.municipality).toContain("PVZL_BQT_XtL");
  });

  it("I1-enforcement: field-removal släpper INTE text-claimat barn (CTO BESLUT 2)", () => {
    const both = parseSearchText("Data/IT Systemutvecklare", index, null);
    const added = applyClaimsDelta(empty, EMPTY_CLAIMS, both, taxonomy);
    // Radera "Data/IT" ur texten — Systemutvecklare claimas fortfarande.
    const remaining = parseSearchText("Systemutvecklare", index, null);
    const r = applyClaimsDelta(added.next, both, remaining, taxonomy);
    expect(r.next.occupationGroup).toContain("MVqp_eS8_kDZ");
    expect(r.next.occupationGroup).not.toContain("Q5DF_juj_8do");
  });

  it("q-max-guard: ord som spränger taket vägras (rejectedQ) och ingår EJ i appliedClaims", () => {
    const state = { ...empty, q: "a".repeat(95) };
    const claims = parseSearchText("jättelångtord", index, null);
    const r = applyClaimsDelta(state, EMPTY_CLAIMS, claims, taxonomy);
    expect(r.rejectedQ).toEqual(["jättelångtord"]);
    expect(r.next.q).toBe("a".repeat(95));
    expect(r.appliedClaims.qWords).toEqual([]);
  });

  // #823 — q-min-regeln, spegelbilden av q-max ovan. Backend avvisar en söktext under 2
  // tecken (400 → teknisk-fel-kort), medan dess EGEN parser nollar en för kort residual
  // och kör vidare på dimensionerna. Klienten speglar parsern.
  describe("q-min-regeln (#823)", () => {
    it("enteckensord: q droppas, staten är oförändrad, ordet ingår EJ i appliedClaims", () => {
      const claims = parseSearchText("a", index, null);
      const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);

      expect(r.tooShortQ).toEqual(["a"]);
      expect(r.next.q).toBe("");
      // Ingenting att navigera till — heron ser sameUrlState och committar inte.
      expect(sameUrlState(r.next, empty)).toBe(true);
      // Avgörande för koherensen: prevClaims får ALDRIG göra anspråk på något staten
      // saknar, annars kan en framtida borttagning inte härledas.
      expect(r.appliedClaims.qWords).toEqual([]);
    });

    it("'i göteborg': dimensionen appliceras, residualen 'i' droppas — ingen återvändsgränd", () => {
      const claims = parseSearchText("i göteborg", index, null);
      const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);

      expect(r.next.municipality).toEqual(["PVZL_BQT_XtL"]);
      expect(r.next.q).toBe("");
      expect(r.tooShortQ).toEqual(["i"]);
    });

    it("'a bc' BEHÅLLS — regeln gäller hela q-strängen, aldrig per ord", () => {
      // Backend kräver minst 2 tecken på HELA Q, inte på varje ord. En per-ord-regel
      // hade tyst strypt en term servern accepterar — klienten får aldrig uppfinna en
      // strängare regel än den som faktiskt gäller.
      const claims = parseSearchText("a bc", index, null);
      const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);

      expect(r.next.q).toBe("a bc");
      expect(r.tooShortQ).toEqual([]);
      expect(r.appliedClaims.qWords).toEqual(["a", "bc"]);
    });

    it("REGRESSION: ett droppat ord kan appliceras IGEN när texten blir lång nog", () => {
      // Vakten för `appliedQ.length = 0`. Utan den nollningen bär prevClaims ett anspråk
      // ("i") som staten INTE har (q = ""). Nästa delta ser då "i" i prevQKeys, tar
      // add-loopens genväg ("finns redan"), och ordet återförs ALDRIG till q — det är tyst
      // förlorat för alltid. "i" + "java" är 6 tecken, alltså fullt giltigt för backend.
      //
      // (En första version av det här testet asserterade i stället att en chip-borttagning
      // överlever en tooShort-delta. Det testet var INERT: matchnings-borttagningen rörs
      // aldrig av q-bokföringen, så det gick grönt även med hela regeln bortplockad.
      // code-reviewer fångade det. Detta är sekvensen som faktiskt går sönder.)
      const afterI = applyClaimsDelta(
        empty,
        EMPTY_CLAIMS,
        parseSearchText("i", index, null),
        taxonomy,
      );
      expect(afterI.next.q).toBe("");
      expect(afterI.appliedClaims.qWords).toEqual([]);

      const afterJava = applyClaimsDelta(
        afterI.next,
        afterI.appliedClaims,
        parseSearchText("i java", index, null),
        taxonomy,
      );
      // BÅDA orden måste nå staten. Utan nollningen blir det bara "java".
      expect(afterJava.next.q).toBe("i java");
      expect(afterJava.tooShortQ).toEqual([]);
    });
  });

  describe("minus-ord (#2143)", () => {
    it("ett uteslutet ord läggs i q i formen -term", () => {
      const claims = parseSearchText("systemutvecklare -deltid", index, null);
      const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);

      expect(r.next.occupationGroup).toEqual(["MVqp_eS8_kDZ"]);
      expect(r.next.q).toBe("-deltid");
      expect(r.appliedClaims.qWords).toEqual(["-deltid"]);
    });

    it("minimilängden mäts på de positiva orden; uteslutna ord står kvar", () => {
      const claims = parseSearchText("a -deltid", index, null);
      const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);

      expect(r.next.q).toBe("-deltid");
      expect(r.tooShortQ).toEqual(["a"]);
      expect(r.appliedClaims.qWords).toEqual(["-deltid"]);
    });

    it("ett uteslutet ord under minimilängden används inte och rapporteras med sitt rena ord", () => {
      const claims = parseSearchText("lärare -d", index, null);
      const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);

      expect(r.next.q).toBe("lärare");
      expect(r.tooShortQ).toEqual(["d"]);
      expect(r.appliedClaims.qWords).toEqual(["lärare"]);
    });

    it("högst Q_MAX_EXCLUDED_TERMS uteslutna ord; nästa vägras och ingår EJ i appliedClaims", () => {
      const claims = parseSearchText("-aa -bb -cc -dd -ee -ff", index, null);
      const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, taxonomy);

      expect(r.next.q).toBe("-aa -bb -cc -dd -ee");
      expect(r.rejectedExcluded).toEqual(["-ff"]);
      expect(r.appliedClaims.qWords).not.toContain("-ff");
    });

    it("att radera ett uteslutet ord ur texten tar bort det ur q", () => {
      const first = parseSearchText("lärare -deltid", index, null);
      const added = applyClaimsDelta(empty, EMPTY_CLAIMS, first, taxonomy);
      const r = applyClaimsDelta(
        added.next,
        added.appliedClaims,
        parseSearchText("lärare", index, null),
        taxonomy,
      );

      expect(r.next.q).toBe("lärare");
      expect(r.removedLabels).toEqual(["-deltid"]);
    });
  });
});

describe("serializeSearchText + rundtripps-teoremet (C′ regel 4)", () => {
  it("kanonisk ordning region → kommun → yrkesgrupp → q-ord", () => {
    const state: JobbUrlState = {
      ...empty,
      region: ["oDpK_oQy_3Zc"],
      municipality: ["AvNB_uwa_6n6"],
      occupationGroup: ["MVqp_eS8_kDZ"],
      q: "volvo",
    };
    expect(serializeSearchText(state, resolve, index)).toBe(
      "Västra Götalands län Stockholm Systemutvecklare volvo",
    );
  });

  it("ambiguös label serialiseras INTE (lever enbart i filter-raden)", () => {
    const state: JobbUrlState = {
      ...empty,
      municipality: ["zHxw_uJZ_NNh"], // "Solna" — ambiguös mot yrkesgruppen
    };
    expect(serializeSearchText(state, resolve, index)).toBe("");
  });

  it("q-ord som unikt matchar en label serialiseras INTE (vore re-claim)", () => {
    const state = { ...empty, q: "göteborg volvo" };
    expect(serializeSearchText(state, resolve, index)).toBe("volvo");
  });

  it("rundtripps-teoremet: parse(serialize(s)) ⊆ s för representativa states", () => {
    const states: JobbUrlState[] = [
      { ...empty, region: ["CifL_Rzy_Mku"], q: "volvo lastbil" },
      { ...empty, municipality: ["PVZL_BQT_XtL", "UPPL_vas_001"] },
      {
        ...empty,
        occupationGroup: ["MVqp_eS8_kDZ", "Q5DF_juj_8do"],
        q: "remote",
      },
      { ...empty, region: ["CifL_Rzy_Mku", "oDpK_oQy_3Zc"] },
      { ...empty, municipality: ["zHxw_uJZ_NNh"], q: "solna göteborg" },
    ];
    for (const s of states) {
      const text = serializeSearchText(s, resolve, index);
      const parsed = parseSearchText(text, index, null);
      for (const m of parsed.matches) {
        const axis =
          m.kind === "Region"
            ? s.region
            : m.kind === "Municipality"
              ? s.municipality
              : s.occupationGroup;
        expect(axis).toContain(m.conceptId);
      }
      const qWords = s.q.toLowerCase().split(/\s+/).filter(Boolean);
      for (const w of parsed.qWords)
        expect(qWords).toContain(w.toLowerCase());
    }
  });
});

describe("claimsCarriedBy (#2143)", () => {
  it("släpper q-ord som staten inte bär — ett vägrat ord prövas igen vid nästa commit-punkt", () => {
    const claims = parseSearchText("göteborg -aa -ff", index, null);
    const carried = claimsCarriedBy(claims, { ...empty, municipality: ["PVZL_BQT_XtL"], q: "-aa" });
    expect(carried.qWords).toEqual(["-aa"]);
    // Matchningar vägras aldrig av en vakt och behålls som de parsades.
    expect(carried.matches.map((m) => m.conceptId)).toEqual(["PVZL_BQT_XtL"]);
  });
});

describe("isTextRepresentable", () => {
  it("unik label är representabel; ambiguös är det inte", () => {
    expect(
      isTextRepresentable(
        "Göteborg",
        { kind: "Municipality", conceptId: "PVZL_BQT_XtL" },
        index,
      ),
    ).toBe(true);
    expect(
      isTextRepresentable(
        "Solna",
        { kind: "Municipality", conceptId: "zHxw_uJZ_NNh" },
        index,
      ),
    ).toBe(false);
  });

  it("#2143: ett uteslutet ord i kanonisk form är representabelt; −-formen är det inte", () => {
    expect(isTextRepresentable("-deltid", null, index)).toBe(true);
    expect(isTextRepresentable("-göteborg", null, index)).toBe(true);
    expect(isTextRepresentable("−deltid", null, index)).toBe(false);
  });

  it("#2143: uteslutna ord rundtrippar genom serializeSearchText", () => {
    const state: JobbUrlState = {
      ...empty,
      municipality: ["PVZL_BQT_XtL"],
      q: "volvo -deltid",
    };
    expect(serializeSearchText(state, resolve, index)).toBe(
      "Göteborg volvo -deltid",
    );
  });

  it("label med komma är inte representabel", () => {
    expect(
      isTextRepresentable(
        "Berg, gruv och bygg",
        { kind: "OccupationGroup", conceptId: "X" },
        index,
      ),
    ).toBe(false);
  });
});

describe("updateTextForStateChange (C′ regel 2/3)", () => {
  it("ren borttagning → kirurgisk text-edit som bevarar ord-ordningen", () => {
    const prev: JobbUrlState = {
      ...empty,
      municipality: ["PVZL_BQT_XtL"],
      q: "volvo lastbil",
    };
    const next: JobbUrlState = { ...empty, q: "volvo lastbil" };
    expect(
      updateTextForStateChange(
        "volvo göteborg lastbil",
        prev,
        next,
        resolve,
        index,
      ),
    ).toBe("volvo lastbil");
  });

  it("borttagning av q-ord plockar ordet ur texten", () => {
    const prev: JobbUrlState = { ...empty, q: "volvo lastbil" };
    const next: JobbUrlState = { ...empty, q: "lastbil" };
    expect(
      updateTextForStateChange("volvo lastbil", prev, next, resolve, index),
    ).toBe("lastbil");
  });

  it("tillägg/extern navigering → full kanonisk serialize", () => {
    const prev = empty;
    const next: JobbUrlState = {
      ...empty,
      region: ["CifL_Rzy_Mku"],
      q: "sjuksköterska",
    };
    expect(
      updateTextForStateChange("gammal text", prev, next, resolve, index),
    ).toBe("Stockholms län sjuksköterska");
  });

  it("keepUnsearched keeps the words no search has carried, and only those", () => {
    const prev: JobbUrlState = { ...empty, q: "java" };
    const next: JobbUrlState = { ...prev, region: ["CifL_Rzy_Mku"] };
    const keep = { keepUnsearched: true };
    expect(updateTextForStateChange("java volvo", prev, next, resolve, index, keep)).toBe(
      "Stockholms län java volvo",
    );
    expect(updateTextForStateChange("java", prev, next, resolve, index, keep)).toBe("Stockholms län java");
    // The word the user removed by a chip in the same breath is not brought back.
    expect(
      updateTextForStateChange("java volvo", prev, { ...next, q: "" }, resolve, index, keep),
    ).toBe("Stockholms län volvo");
  });

  it("Rensa allt → tom text", () => {
    const prev: JobbUrlState = {
      ...empty,
      municipality: ["PVZL_BQT_XtL"],
      q: "volvo",
    };
    expect(
      updateTextForStateChange("göteborg volvo", prev, empty, resolve, index),
    ).toBe("");
  });
});

describe("sameUrlState #2072 (remote i komparatorn)", () => {
  it("olika remote ⇒ INTE samma filter-state", () => {
    expect(sameUrlState({ ...empty, remote: true }, { ...empty })).toBe(false);
  });

  it("samma remote ⇒ samma filter-state", () => {
    expect(
      sameUrlState({ ...empty, remote: true }, { ...empty, remote: true }),
    ).toBe(true);
  });
});

describe("the occupation-name axis in the text mirror (#2199)", () => {
  it("compares the names, so an external name pick is not taken for a no-op", () => {
    expect(
      sameUrlState({ ...empty, occupationName: ["z5AM_ayf_WcL"] }, { ...empty }),
    ).toBe(false);
    expect(
      sameUrlState({ ...empty }, { ...empty, occupationName: ["z5AM_ayf_WcL"] }),
    ).toBe(false);
    expect(
      sameUrlState(
        { ...empty, occupationName: ["z5AM_ayf_WcL"] },
        { ...empty, occupationName: ["z5AM_ayf_WcL"] },
      ),
    ).toBe(true);
  });

  it("never writes a name into the text", () => {
    expect(
      serializeSearchText(
        { ...empty, occupationName: ["z5AM_ayf_WcL"] },
        resolve,
        index,
      ),
    ).toBe("");
  });

  it("an added name re-serialises the text without the name", () => {
    const next: JobbUrlState = {
      ...empty,
      region: ["CifL_Rzy_Mku"],
      occupationName: ["z5AM_ayf_WcL"],
      q: "sjuksköterska",
    };
    expect(
      updateTextForStateChange(
        "sjuksköterska",
        { ...empty, region: ["CifL_Rzy_Mku"], q: "sjuksköterska" },
        next,
        resolve,
        index,
      ),
    ).toBe("Stockholms län sjuksköterska");
  });
});

describe("sameUrlState #2261 (junior in the comparator)", () => {
  // senior-cto-advisor: without it a stale storability verdict for the non-junior search offers
  // "Spara sökningen" for a junior search the gate refuses, and the hero's divergence detector
  // drops the toggle on the next text commit.
  it("a different junior flag is NOT the same filter state", () => {
    expect(sameUrlState({ ...empty, junior: true }, { ...empty })).toBe(false);
    expect(sameUrlState({ ...empty }, { ...empty, junior: true })).toBe(false);
  });

  it("the same junior flag is the same filter state", () => {
    expect(
      sameUrlState({ ...empty, junior: true }, { ...empty, junior: true }),
    ).toBe(true);
  });
});

describe("sameUrlState #2366 (set-aside chips are no part of the search)", () => {
  it("ignores parked values, which the hero adopts from the URL like sort", () => {
    const active = { ...empty, municipality: ["m1"] };
    expect(
      sameUrlState(active, {
        ...active,
        parked: {
          region: [],
          municipality: ["m2"],
          occupationGroup: [],
          occupationName: [],
          employmentType: [],
          remote: false,
        },
      }),
    ).toBe(true);
  });
});

describe("sameUrlState #454 PR-0 (employer i komparatorn)", () => {
  it("olika employer ⇒ INTE samma filter-state (extern divergens-detektorn)", () => {
    expect(
      sameUrlState({ ...empty, employer: ["5560125790"] }, { ...empty }),
    ).toBe(false);
    expect(
      sameUrlState(
        { ...empty, employer: ["5560125790"] },
        { ...empty, employer: ["5560000108"] },
      ),
    ).toBe(false);
  });

  it("samma employer (eller båda frånvarande) ⇒ samma filter-state", () => {
    expect(
      sameUrlState(
        { ...empty, employer: ["5560125790"] },
        { ...empty, employer: ["5560125790"] },
      ),
    ).toBe(true);
    // undefined och utelämnad är ekvivalenta (?? ""-normalisering).
    expect(sameUrlState({ ...empty, employer: [] }, { ...empty })).toBe(
      true,
    );
  });
});

describe("Klass 2-ord som filtertaggar (#2148)", () => {
  const klass2: TaxonomyTree = {
    ...taxonomy,
    employmentTypes: [
      { conceptId: "gro4_cWF_6D7", label: "Vikariat" },
      { conceptId: "kpPX_CNN_gDU", label: "Tillsvidareanställning (inkl. eventuell provanställning)" },
    ],
    worktimeExtents: [
      { conceptId: "6YE1_gAC_R2G", label: "Heltid" },
      { conceptId: "947z_JGS_Uk2", label: "Deltid" },
    ],
  };
  const idx = buildLabelIndex(klass2);
  const res = buildTaxonomyLabelResolver(klass2, labelCopy);

  it("ett ord lika med en omfattning är ett anspråk, inte ett q-ord", () => {
    const r = parseSearchText("Heltid lärare", idx, null);
    expect(r.matches).toEqual([
      { kind: "WorktimeExtent", conceptId: "6YE1_gAC_R2G", label: "Heltid" },
    ]);
    expect(r.qWords).toEqual(["lärare"]);
  });

  it("anställningsform och flerords-etikett matchar; 'vikariat' är anspråk", () => {
    expect(parseSearchText("vikariat", idx, null).matches[0]).toMatchObject({
      kind: "EmploymentType",
      conceptId: "gro4_cWF_6D7",
    });
    const long = parseSearchText(
      "tillsvidareanställning (inkl. eventuell provanställning)",
      idx,
      null,
    );
    expect(long.matches).toHaveLength(1);
    expect(long.qWords).toEqual([]);
  });

  it("ett minus-ord gör aldrig anspråk: -heltid förblir ett uteslutet q-ord (ADR 0167 D2)", () => {
    const r = parseSearchText("-heltid", idx, null);
    expect(r.matches).toEqual([]);
    expect(r.qWords).toEqual(["-heltid"]);
  });

  it("ett minus-ord bryter inte bort ett plus-ord: 'backend -göteborg heltid'", () => {
    const r = parseSearchText("backend -göteborg heltid", idx, null);
    expect(r.matches.map((m) => m.kind)).toEqual(["WorktimeExtent"]);
    expect(r.qWords).toEqual(["backend", "-göteborg"]);
  });

  it("locale-namnet indexeras bredvid källetiketten", () => {
    const en = buildLabelIndex(klass2, (id, fb) =>
      id === "6YE1_gAC_R2G" ? "Full-time" : fb,
    );
    expect(parseSearchText("full-time", en, null).matches[0]).toMatchObject({
      kind: "WorktimeExtent",
      conceptId: "6YE1_gAC_R2G",
    });
    expect(parseSearchText("heltid", en, null).matches).toHaveLength(1);
  });

  it("delta: ordet sätter axeln och annonseras; att radera ordet släpper den", () => {
    const add = applyClaimsDelta(
      empty,
      EMPTY_CLAIMS,
      parseSearchText("heltid", idx, null),
      klass2,
    );
    expect(add.next.worktimeExtent).toEqual(["6YE1_gAC_R2G"]);
    expect(add.next.q).toBe("");
    expect(add.addedLabels).toEqual(["Heltid"]);

    const drop = applyClaimsDelta(
      add.next,
      add.appliedClaims,
      EMPTY_CLAIMS,
      klass2,
    );
    expect(drop.next.worktimeExtent).toEqual([]);
    expect(drop.removedLabels).toEqual(["Heltid"]);
  });

  it("omfattning är en radio: ett textord ersätter en popover-vald omfattning, anställningsform läggs till", () => {
    const state: JobbUrlState = { ...empty, worktimeExtent: ["947z_JGS_Uk2"] };
    const r = applyClaimsDelta(
      state,
      EMPTY_CLAIMS,
      parseSearchText("heltid", idx, null),
      klass2,
    );
    expect(r.next.worktimeExtent).toEqual(["6YE1_gAC_R2G"]);
  });

  it("två omfattningsord: det SISTA gör anspråk, det tidigare blir aldrig ett q-ord (CTO #2148)", () => {
    const r = parseSearchText("heltid deltid", idx, null);
    expect(r.matches).toEqual([
      { kind: "WorktimeExtent", conceptId: "947z_JGS_Uk2", label: "Deltid" },
    ]);
    expect(r.qWords).toEqual([]);
    const both = parseSearchText("heltid vikariat", idx, null);
    expect(both.matches.map((m) => m.kind).sort()).toEqual(["EmploymentType", "WorktimeExtent"]);
  });

  it("I1 med två omfattningsord: staten bär exakt ett värde och appliedClaims lika många", () => {
    const claims = parseSearchText("heltid deltid", idx, null);
    const r = applyClaimsDelta(empty, EMPTY_CLAIMS, claims, klass2);
    expect(r.next.worktimeExtent).toEqual(["947z_JGS_Uk2"]);
    expect(r.appliedClaims.matches).toHaveLength(1);
  });

  it("withoutDisplacedWorktimeWords tar bort det undanträngda ordet och bevarar resten", () => {
    expect(withoutDisplacedWorktimeWords("deltid heltid ", idx, null)).toBe("heltid ");
    expect(withoutDisplacedWorktimeWords("volvo deltid, lärare heltid", idx, null)).toBe(
      "volvo lärare heltid",
    );
    expect(withoutDisplacedWorktimeWords("heltid vikariat", idx, null)).toBe("heltid vikariat");
    const text = "heltid lärare";
    expect(withoutDisplacedWorktimeWords(text, idx, null)).toBe(text);
  });

  it("Deltid skrivet i fältet efter panelens Heltid ersätter den (texten och staten)", () => {
    const state: JobbUrlState = { ...empty, worktimeExtent: ["6YE1_gAC_R2G"] };
    const text = withoutDisplacedWorktimeWords("Heltid deltid ", idx, null);
    expect(text).toBe("deltid ");
    const r = applyClaimsDelta(state, parseSearchText("Heltid", idx, null), parseSearchText(text, idx, null), klass2);
    expect(r.next.worktimeExtent).toEqual(["947z_JGS_Uk2"]);
  });

  it("enforceClaims återställer ett anspråk som staten tappat", () => {
    const claims = parseSearchText("vikariat", idx, null);
    expect(enforceClaims(empty, claims, klass2).employmentType).toEqual([
      "gro4_cWF_6D7",
    ]);
  });

  it("serialize + rundtripp: omfattning och anställningsform skrivs kanoniskt före q-orden", () => {
    const state: JobbUrlState = {
      ...empty,
      municipality: ["PVZL_BQT_XtL"],
      employmentType: ["gro4_cWF_6D7"],
      worktimeExtent: ["6YE1_gAC_R2G"],
      q: "volvo",
    };
    const text = serializeSearchText(state, res, idx);
    expect(text).toBe("Göteborg Vikariat Heltid volvo");
    const claims = parseSearchText(text, idx, null);
    expect(claims.matches.map((m) => m.conceptId).sort()).toEqual(
      ["6YE1_gAC_R2G", "PVZL_BQT_XtL", "gro4_cWF_6D7"].sort(),
    );
  });

  it("flerords-etiketter med skiljetecken rundtrippar och tas bort kirurgiskt", () => {
    const multi: TaxonomyTree = {
      ...klass2,
      employmentTypes: [
        ...klass2.employmentTypes,
        { conceptId: "Jh8f_q9J_pbJ", label: "Sommarjobb / feriejobb" },
      ],
    };
    const midx = buildLabelIndex(multi);
    const mres = buildTaxonomyLabelResolver(multi, labelCopy);
    const state: JobbUrlState = {
      ...empty,
      employmentType: ["Jh8f_q9J_pbJ", "kpPX_CNN_gDU"],
      q: "volvo",
    };
    const text = serializeSearchText(state, mres, midx);
    expect(text).toBe(
      "Sommarjobb / feriejobb Tillsvidareanställning (inkl. eventuell provanställning) volvo",
    );
    const claims = parseSearchText(text, midx, null);
    expect(claims.matches.map((m) => m.conceptId)).toEqual(["Jh8f_q9J_pbJ", "kpPX_CNN_gDU"]);
    expect(claims.qWords).toEqual(["volvo"]);

    const next: JobbUrlState = { ...state, employmentType: ["kpPX_CNN_gDU"] };
    expect(updateTextForStateChange(text, state, next, mres, midx)).toBe(
      "Tillsvidareanställning (inkl. eventuell provanställning) volvo",
    );
  });

  it("toolbar-× på Heltid tar bort ordet ur texten (I1)", () => {
    const prev: JobbUrlState = { ...empty, worktimeExtent: ["6YE1_gAC_R2G"], q: "volvo" };
    const next: JobbUrlState = { ...empty, q: "volvo" };
    expect(updateTextForStateChange("volvo heltid", prev, next, res, idx)).toBe("volvo");
  });
});
