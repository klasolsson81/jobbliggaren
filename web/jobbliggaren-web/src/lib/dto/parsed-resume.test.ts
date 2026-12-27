import { describe, it, expect } from "vitest";
import {
  cvImprovementDtoSchema,
  proposedChangeKindSchema,
  structuralTransformKindSchema,
  changeProvenanceDtoSchema,
  parsedContentDtoSchema,
  parsedGapSummarySchema,
  parsedResumeDetailDtoSchema,
  autoPromoteBlockReasonSchema,
  pendingParsedResumeSummarySchema,
  cvReviewCategoryDtoSchema,
  citedEvidenceDtoSchema,
  cvCriterionVerdictDtoSchema,
  NOT_ASSESSED_KINDS,
  type ParsedGapSummary,
  type ProposedChangeDto,
} from "./parsed-resume";

/**
 * Drift-fail-loud-kontraktet för CV-förbättra-DTO:n (F4-10). De LÅSTA mängderna
 * (ändringstyp/transform/proveniens-kind/profil) är strikta `z.enum` så att ett
 * okänt backend-värde ger `safeParse → success:false` (→ `kind: "error"` i BFF:n,
 * → civil degradering i UI:t) i stället för att tyst rendera fel. Fixturerna
 * speglar backend-kontraktet i `Jobbliggaren.Application.Resumes.Improvement.*`
 * verbatim (enum-namnen korsar wire som .NET-namn).
 */

// En ersättnings-baserad ändring: replacement satt, operation null, KnowledgeBank-
// proveniens. evidence är ETT objekt (inte en array — skillnad mot granska-DTO:n).
const replacementChange: ProposedChangeDto = {
  targetId: "exp-0-line-2",
  kind: "ClicheReplacement",
  category: "Language",
  criterionId: "A7",
  evidence: {
    kind: "TextSpan",
    start: 12,
    length: 18,
    quote: "teamplayer med driv",
    note: "klyscha utan konkret stöd",
    observation: null,
    isExcerpt: false,
  },
  replacement: { before: "teamplayer med driv", after: "ledde ett team om fyra" },
  operation: null,
  rationale: "Konkretisera klyschan med en mätbar handling.",
  provenance: {
    kind: "KnowledgeBank",
    source: "cliche-bank",
    version: "1.2.0",
    key: "teamplayer",
    transform: null,
  },
};

// En operation-only ändring: operation satt, replacement null, StructuralTransform-
// proveniens. Strukturell evidens (observation, ingen citerbar textrad).
const operationChange: ProposedChangeDto = {
  targetId: "header-personnummer",
  kind: "PersonnummerStrip",
  category: "AtsParsability",
  criterionId: null,
  evidence: {
    kind: "Structural",
    start: null,
    length: null,
    quote: null,
    note: null,
    observation: "Ett personnummer hittades i sidhuvudet.",
    isExcerpt: false,
  },
  replacement: null,
  operation: { kind: "RemovePersonnummer", target: "header" },
  rationale: "Personnummer behövs inte i ett CV och bör tas bort.",
  provenance: {
    kind: "StructuralTransform",
    source: null,
    version: null,
    key: null,
    transform: "RemovePersonnummer",
  },
};

const fullFixture = {
  clicheListVersion: "cliche-1.2.0",
  verbMappingVersion: "verb-1.1.0",
  rubricVersion: "1.0.0",
  profile: "Ats",
  changes: [replacementChange, operationChange],
};

// Paritet med ProposedChangeKind.cs (alla 9, exakt namn).
const ALL_CHANGE_KINDS = [
  "ClicheReplacement",
  "WeakVerbUpgrade",
  "DateNormalization",
  "SectionReorder",
  "HeadingNormalization",
  "PersonnummerStrip",
  "PhotoStrip",
  "GpaStrip",
  "AtsSanitization",
] as const;

// Paritet med StructuralTransformKind.cs (alla 7, exakt namn).
const ALL_TRANSFORM_KINDS = [
  "ReformatDate",
  "NormalizeHeadingCase",
  "RemovePersonnummer",
  "RemovePhotoReference",
  "RemoveGpa",
  "StripNonStandardChars",
  "ReorderSection",
] as const;

describe("cvImprovementDtoSchema", () => {
  it("parsar en full fixtur som täcker BÅDE en ersättnings-ändring och en operation-only ändring", () => {
    const result = cvImprovementDtoSchema.safeParse(fullFixture);
    expect(result.success).toBe(true);
    if (result.success) {
      expect(result.data.changes).toHaveLength(2);
    }
  });

  it("accepterar ersättnings-ändring med replacement satt och operation null", () => {
    const result = cvImprovementDtoSchema.safeParse({
      ...fullFixture,
      changes: [replacementChange],
    });
    expect(result.success).toBe(true);
    if (result.success) {
      const change = result.data.changes[0];
      expect(change?.replacement).toEqual({
        before: "teamplayer med driv",
        after: "ledde ett team om fyra",
      });
      expect(change?.operation).toBeNull();
    }
  });

  it("accepterar operation-only ändring med operation satt och replacement null", () => {
    const result = cvImprovementDtoSchema.safeParse({
      ...fullFixture,
      changes: [operationChange],
    });
    expect(result.success).toBe(true);
    if (result.success) {
      const change = result.data.changes[0];
      expect(change?.operation).toEqual({
        kind: "RemovePersonnummer",
        target: "header",
      });
      expect(change?.replacement).toBeNull();
    }
  });

  it("modellerar evidence som ETT objekt (inte en array, till skillnad från granska-DTO:n)", () => {
    // En array-evidens (granska-formen) ska INTE accepteras här.
    const withArrayEvidence = {
      ...fullFixture,
      changes: [{ ...replacementChange, evidence: [replacementChange.evidence] }],
    };
    expect(cvImprovementDtoSchema.safeParse(withArrayEvidence).success).toBe(
      false,
    );
  });

  it("accepterar tom changes-array (inga förslag för profilen)", () => {
    const result = cvImprovementDtoSchema.safeParse({
      ...fullFixture,
      changes: [],
    });
    expect(result.success).toBe(true);
  });

  it("avvisar okänt ProposedChangeKind-värde (drift fail-loud)", () => {
    const drifted = {
      ...fullFixture,
      changes: [{ ...replacementChange, kind: "TeleportSection" }],
    };
    expect(cvImprovementDtoSchema.safeParse(drifted).success).toBe(false);
  });

  it("avvisar okänt RubricCategory-värde (drift fail-loud)", () => {
    const drifted = {
      ...fullFixture,
      changes: [{ ...replacementChange, category: "Charisma" }],
    };
    expect(cvImprovementDtoSchema.safeParse(drifted).success).toBe(false);
  });

  it("avvisar okänt profil-värde (case-sensitive Ats|Visual)", () => {
    expect(
      cvImprovementDtoSchema.safeParse({ ...fullFixture, profile: "ats" }).success,
    ).toBe(false);
  });

  it("avvisar saknat versions-fält (clicheListVersion)", () => {
    const { clicheListVersion: _omit, ...rest } = fullFixture;
    void _omit;
    expect(cvImprovementDtoSchema.safeParse(rest).success).toBe(false);
  });

  it("avvisar okänt StructuralOperation.kind-värde (drift fail-loud)", () => {
    const drifted = {
      ...fullFixture,
      changes: [
        {
          ...operationChange,
          operation: { kind: "BeamUpSection", target: "header" },
        },
      ],
    };
    expect(cvImprovementDtoSchema.safeParse(drifted).success).toBe(false);
  });

  it("avvisar okänd provenance.kind (varken KnowledgeBank eller StructuralTransform)", () => {
    const drifted = {
      ...fullFixture,
      changes: [
        {
          ...replacementChange,
          provenance: { ...replacementChange.provenance, kind: "OuijaBoard" },
        },
      ],
    };
    expect(cvImprovementDtoSchema.safeParse(drifted).success).toBe(false);
  });
});

describe("proposedChangeKindSchema (LÅST mängd, paritet ProposedChangeKind.cs)", () => {
  it.each(ALL_CHANGE_KINDS)("accepterar känd ändringstyp %s", (kind) => {
    expect(proposedChangeKindSchema.safeParse(kind).success).toBe(true);
  });

  it("täcker exakt 9 värden (ingen drift mot backend-enumet)", () => {
    expect(proposedChangeKindSchema.options).toHaveLength(9);
  });

  it("avvisar okänt värde", () => {
    expect(proposedChangeKindSchema.safeParse("ClicheRemoval").success).toBe(
      false,
    );
  });
});

describe("structuralTransformKindSchema (LÅST mängd, paritet StructuralTransformKind.cs)", () => {
  it.each(ALL_TRANSFORM_KINDS)("accepterar känd transform %s", (kind) => {
    expect(structuralTransformKindSchema.safeParse(kind).success).toBe(true);
  });

  it("täcker exakt 7 värden (ingen drift mot backend-enumet)", () => {
    expect(structuralTransformKindSchema.options).toHaveLength(7);
  });

  it("avvisar okänt värde", () => {
    expect(structuralTransformKindSchema.safeParse("RemoveEverything").success).toBe(
      false,
    );
  });
});

// Fas 4b PR-8 (CTO-bind Q5): de nio icke-PII närvaro-boolarna + hubb-kortets
// summering. `gaps: null` = ärligt "inte beräknat" (pre-PR-8-import) → kortet
// renderar utan mätare i stället för att gissa (§5).
const ALL_NINE_GAPS: ParsedGapSummary = {
  hasFullName: true,
  hasEmail: false,
  hasPhone: true,
  hasLocation: false,
  hasProfile: true,
  hasExperience: true,
  hasEducation: false,
  hasSkills: true,
  hasLanguages: false,
};

describe("parsedGapSummarySchema (nio närvaro-boolar)", () => {
  it("accepterar exakt de nio boolarna", () => {
    expect(parsedGapSummarySchema.safeParse(ALL_NINE_GAPS).success).toBe(true);
  });

  it("avvisar när en av de nio boolarna saknas", () => {
    const { hasLanguages: _omit, ...missingOne } = ALL_NINE_GAPS;
    void _omit;
    expect(parsedGapSummarySchema.safeParse(missingOne).success).toBe(false);
  });

  it("avvisar en icke-boolean-flagga", () => {
    expect(
      parsedGapSummarySchema.safeParse({ ...ALL_NINE_GAPS, hasSkills: "ja" })
        .success,
    ).toBe(false);
  });
});

describe("pendingParsedResumeSummarySchema", () => {
  const base = {
    id: "11111111-1111-1111-1111-111111111111",
    sourceFileName: "cv.pdf",
    uploadedAt: "2026-07-10T08:00:00Z",
  };

  it("accepterar gaps: null (pre-PR-8-import, ärligt 'inte beräknat')", () => {
    expect(
      pendingParsedResumeSummarySchema.safeParse({ ...base, gaps: null }).success,
    ).toBe(true);
  });

  it("accepterar helt UTELÄMNAD gaps-nyckel → success + gaps normaliseras till null (.nullish() deploy-skew-pin)", () => {
    // En äldre backend (deploy-skew) serialiserar inte gaps-nyckeln alls. `.nullish()`
    // + transform ska normalisera det utelämnade fältet till `null` — samma ärliga
    // "inte beräknat" som ett explicit null, aldrig ett hårt parse-fel som fäller kortet.
    const result = pendingParsedResumeSummarySchema.safeParse({ ...base });
    expect(result.success).toBe(true);
    if (result.success) {
      expect(result.data.gaps).toBeNull();
    }
  });

  it("accepterar gaps med alla nio boolarna", () => {
    expect(
      pendingParsedResumeSummarySchema.safeParse({ ...base, gaps: ALL_NINE_GAPS })
        .success,
    ).toBe(true);
  });

  it("avvisar gaps som saknar en boolean", () => {
    const { hasEducation: _omit, ...missingOne } = ALL_NINE_GAPS;
    void _omit;
    expect(
      pendingParsedResumeSummarySchema.safeParse({ ...base, gaps: missingOne })
        .success,
    ).toBe(false);
  });

  it.each(["Read", "PartlyRead", "NoText"])("keeps the reading %s", (reading) => {
    expect(pendingParsedResumeSummarySchema.parse({ ...base, reading }).reading).toBe(reading);
  });

  it.each([{}, { reading: null }, { reading: "SomethingNew" }])(
    "never says that the CV was read when the answer does not (%o)",
    (answer) => {
      expect(pendingParsedResumeSummarySchema.parse({ ...base, ...answer }).reading).toBe("PartlyRead");
    },
  );
});

describe("changeProvenanceDtoSchema", () => {
  it("accepterar KnowledgeBank-proveniens (source/version/key satt, transform null)", () => {
    expect(
      changeProvenanceDtoSchema.safeParse({
        kind: "KnowledgeBank",
        source: "cliche-bank",
        version: "1.2.0",
        key: "teamplayer",
        transform: null,
      }).success,
    ).toBe(true);
  });

  it("accepterar StructuralTransform-proveniens (transform satt, övriga null)", () => {
    expect(
      changeProvenanceDtoSchema.safeParse({
        kind: "StructuralTransform",
        source: null,
        version: null,
        key: null,
        transform: "RemovePersonnummer",
      }).success,
    ).toBe(true);
  });

  it("avvisar StructuralTransform-proveniens med okänt transform-värde", () => {
    expect(
      changeProvenanceDtoSchema.safeParse({
        kind: "StructuralTransform",
        source: null,
        version: null,
        key: null,
        transform: "Disintegrate",
      }).success,
    ).toBe(false);
  });
});

describe("parsedContentDtoSchema (preamble-fältet, #844/ADR 0109)", () => {
  // Minimal giltig parse-content (allt annat tomt/null) — vi varierar bara preambeln.
  const base = {
    contact: { fullName: null, email: null, phone: null, location: null },
    profile: null,
    experiences: [],
    educations: [],
    skills: [],
    languages: [],
    sections: [],
  };

  it("keeps an education's description, and accepts a response without the key (#2358)", () => {
    const education = { institution: "KTH", degree: "Examen", period: null, rawText: "raw" };
    const result = parsedContentDtoSchema.parse({
      ...base,
      preamble: null,
      educations: [{ ...education, description: "Examensarbete." }, education],
    });
    expect(result.educations.map((e) => e.description)).toEqual(["Examensarbete.", undefined]);
  });

  it("ytar preambeln verbatim när nyckeln finns (redan pnr-redigerad wire-sida)", () => {
    const result = parsedContentDtoSchema.safeParse({
      ...base,
      preamble: "Erfaren undersköterska med tio år i yrket.",
    });

    expect(result.success).toBe(true);
    if (result.success) {
      expect(result.data.preamble).toBe(
        "Erfaren undersköterska med tio år i yrket.",
      );
    }
  });

  it("accepterar preamble: null (residuen var helt tillskriven) → null", () => {
    const result = parsedContentDtoSchema.safeParse({ ...base, preamble: null });

    expect(result.success).toBe(true);
    if (result.success) expect(result.data.preamble).toBeNull();
  });

  it("accepterar helt UTELÄMNAD preamble-nyckel → success + null (.nullish() deploy-skew-pin)", () => {
    // En äldre backend, eller ett pre-#844-artefakt, serialiserar inte nyckeln alls.
    // `.nullish()` + transform normaliserar till null i stället för att fälla schemat.
    const result = parsedContentDtoSchema.safeParse(base);

    expect(result.success).toBe(true);
    if (result.success) expect(result.data.preamble).toBeNull();
  });
});

describe("parsedResumeDetailDtoSchema.blockReason (#1060)", () => {
  // Varför filen inte är sparad som CV. Backend HÄRLEDER värdet per request; FE:t ska bära
  // det utan att kunna rendera fel copy. Två olika drift-riktningar, två olika svar — och det
  // är hela poängen med fältet: en saknad nyckel är en ÄLDRE backend (tolerera, kortet
  // degraderar civilt), ett okänt värde är en NYARE grind vi saknar copy för (fail-loud).
  const base = {
    id: "9f1c2f7e-0000-4000-8000-000000000001",
    status: "PendingReview",
    detectedLanguage: "Sv",
    sourceFileName: "cv.pdf",
    confidence: {
      overall: "Degraded",
      requiresManualReview: true,
      fallback: "None",
      sections: [],
    },
    personnummer: { found: false, count: 0, kinds: [] },
    content: {
      contact: { fullName: null, email: null, phone: null, location: null },
      profile: null,
      experiences: [],
      educations: [],
      skills: [],
      languages: [],
      sections: [],
      preamble: null,
    },
    occupationProposals: [],
    createdAt: "2026-07-28T09:00:00Z",
    updatedAt: "2026-07-28T09:00:00Z",
  };

  it("bär var och en av grindarna verbatim", () => {
    for (const reason of autoPromoteBlockReasonSchema.options) {
      const result = parsedResumeDetailDtoSchema.safeParse({ ...base, blockReason: reason });

      expect(result.success).toBe(true);
      if (result.success) expect(result.data.blockReason).toBe(reason);
    }
  });

  it("accepterar blockReason: null (inget hindrar filen)", () => {
    const result = parsedResumeDetailDtoSchema.safeParse({ ...base, blockReason: null });

    expect(result.success).toBe(true);
    if (result.success) expect(result.data.blockReason).toBeNull();
  });

  it("accepterar helt UTELÄMNAD nyckel → success + null (deploy-skew, paritet preamble/gaps)", () => {
    // Ett hårt parse-fel här hade fällt HELA granska-sidan för ett fält som bara bär
    // förklarande copy. En äldre backend serialiserar inte nyckeln alls.
    const result = parsedResumeDetailDtoSchema.safeParse(base);

    expect(result.success).toBe(true);
    if (result.success) expect(result.data.blockReason).toBeNull();
  });

  it("FAIL-LOUD:ar på ett okänt skäl i stället för att rendera ett block utan text", () => {
    const result = parsedResumeDetailDtoSchema.safeParse({
      ...base,
      blockReason: "SomeNewGateWeHaveNoCopyFor",
    });

    expect(result.success).toBe(false);
  });

  it("avvisar UnclassifiedPreamble — grinden pensionerades i PR B och kan inte längre skickas", () => {
    // Medlemmen låg kvar i FE-mängden efter att backend tagit bort den: drift åt det håll ett
    // fail-loud-schema per konstruktion inte upptäcker, ett värde som accepteras men aldrig
    // kommer. Den blev bärande här, för mängden har nu exakt en copy-sträng per medlem.
    expect(autoPromoteBlockReasonSchema.options).not.toContain("UnclassifiedPreamble");
    expect(
      parsedResumeDetailDtoSchema.safeParse({ ...base, blockReason: "UnclassifiedPreamble" })
        .success,
    ).toBe(false);
  });

  it("reads hasOriginal, and offers the file when an older backend leaves the key out", () => {
    const read = (extra: object) =>
      parsedResumeDetailDtoSchema.parse({ ...base, ...extra }).hasOriginal;

    expect(read({ hasOriginal: false })).toBe(false);
    expect(read({ hasOriginal: true })).toBe(true);
    expect(read({})).toBe(true);
  });

  it("är EN mängd, delad med importsvaret — inte två uppräkningar som kan glida isär", () => {
    expect(autoPromoteBlockReasonSchema.options).toEqual([
      "PersonnummerPresent",
      "ParseNotConfident",
      "IncompleteContent",
    ]);
  });

  it("avvisar PersonnummerInAccountName — kontot har inget namn, och backend skickar den inte längre", () => {
    // ADR 0142 D7: the backend deleted the member in #1741 PR A, and this set follows it in PR B,
    // for the UnclassifiedPreamble reason above.
    expect(autoPromoteBlockReasonSchema.options).not.toContain("PersonnummerInAccountName");
  });
});


describe("cvReviewCategoryDtoSchema.band (#1062 B1 — obandat, inte lågt)", () => {
  const base = {
    category: "VisualQuality",
    passCount: 0,
    warnCount: 0,
    failCount: 0,
    notAssessedCount: 8,
  };

  it("accepterar band: null — formen backend faktiskt skickar för en obedömd kategori", () => {
    // Backend sätter ingen DefaultIgnoreCondition, så "band": null skrivs ut på tråden.
    // Utan .nullish() hade schemat fällt HELA granskningen på varje Visual-profil.
    expect(cvReviewCategoryDtoSchema.parse({ ...base, band: null }).band).toBeNull();
  });

  it("normaliserar en saknad nyckel till null i stället för att fälla granskningen", () => {
    expect(cvReviewCategoryDtoSchema.parse(base).band).toBeNull();
  });

  it("behåller ett uttalat band", () => {
    // Kontrafaktum: utan detta hade ett schema som mappade allt till null passerat ovan
    // och tyst släckt bandet för varje bedömd kategori.
    expect(cvReviewCategoryDtoSchema.parse({ ...base, band: "TopTier" }).band).toBe(
      "TopTier",
    );
  });

  it("avvisar en etikett utanför den låsta mängden", () => {
    // Mängden är 1:1 med rubrikassetens bands[]. `null` är frånvaro av ett påstående;
    // ett OKÄNT band vore ett påstående vi inte kan rendera.
    expect(() =>
      cvReviewCategoryDtoSchema.parse({ ...base, band: "Perfekt" }),
    ).toThrow();
  });
});

describe("citedEvidenceDtoSchema.isExcerpt (#1062 B2 — fail-closed)", () => {
  const base = {
    kind: "TextSpan",
    start: 0,
    length: 5,
    quote: "Ledde",
    note: null,
    observation: null,
  };

  it("saknad nyckel → false (en äldre backend visar citatet omarkerat)", () => {
    expect(citedEvidenceDtoSchema.parse(base).isExcerpt).toBe(false);
  });

  it("null → false", () => {
    expect(citedEvidenceDtoSchema.parse({ ...base, isExcerpt: null }).isExcerpt).toBe(
      false,
    );
  });

  it("true bevaras — annars kan klienten aldrig rita markören", () => {
    expect(citedEvidenceDtoSchema.parse({ ...base, isExcerpt: true }).isExcerpt).toBe(
      true,
    );
  });
});

describe("cvCriterionVerdictDtoSchema: notAssessedKind and passCriterion (#2083)", () => {
  const base = {
    criterionId: "B2",
    name: "Längd",
    category: "Structure",
    verdict: "NotAssessed",
    evidence: [],
    notAssessedReason: "Det här gäller filen, inte texten i ditt CV.",
  };

  it.each(NOT_ASSESSED_KINDS)("keeps the kind %s", (kind) => {
    expect(cvCriterionVerdictDtoSchema.parse({ ...base, notAssessedKind: kind }).notAssessedKind).toBe(kind);
  });

  it("maps a missing key and null to null (an older backend)", () => {
    expect(cvCriterionVerdictDtoSchema.parse(base).notAssessedKind).toBeNull();
    expect(cvCriterionVerdictDtoSchema.parse({ ...base, notAssessedKind: null }).notAssessedKind).toBeNull();
  });

  it("maps a kind this client does not know to null instead of failing the review", () => {
    // Fail-closed: a newer backend's code renders as the reason without a tag.
    expect(
      cvCriterionVerdictDtoSchema.parse({ ...base, notAssessedKind: "RequiresInterview" }).notAssessedKind,
    ).toBeNull();
  });

  it("keeps a pass criterion and maps a missing one to null", () => {
    const fail = { ...base, verdict: "Fail", notAssessedReason: null };
    expect(
      cvCriterionVerdictDtoSchema.parse({ ...fail, passCriterion: "CV:t är högst 2 sidor långt." }).passCriterion,
    ).toBe("CV:t är högst 2 sidor långt.");
    expect(cvCriterionVerdictDtoSchema.parse(fail).passCriterion).toBeNull();
  });
});
