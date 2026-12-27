import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";

vi.mock("@/lib/env", () => ({
  env: { BACKEND_URL: "http://test-backend" },
}));

const { getSessionIdMock } = vi.hoisted(() => ({
  getSessionIdMock: vi.fn<() => Promise<string | null>>(),
}));
vi.mock("@/lib/auth/session", () => ({
  getSessionId: getSessionIdMock,
}));

import {
  getParsedResume,
  getParsedResumeOccupations,
  getCvProposalSource,
  getCvReview,
  getResumeReview,
  getCvImprovements,
  getCvSectionSuggestions,
} from "./resumes";

const VALID_ID = "11111111-1111-4111-8111-111111111111";

const parsedResumeFixture = {
  id: VALID_ID,
  status: "PendingReview",
  detectedLanguage: "Swedish",
  sourceFileName: "cv.pdf",
  confidence: {
    overall: "Confident",
    requiresManualReview: false,
    fallback: "None",
    sections: [
      { section: "Experience", level: "Confident", evidence: ["rubrik hittad"] },
    ],
  },
  personnummer: { found: false, count: 0, kinds: [] },
  content: {
    contact: { fullName: "Anna Andersson", email: null, phone: null, location: null },
    profile: null,
    experiences: [
      { title: "Utvecklare", organization: "Acme", period: "2021–2024", rawText: "…" },
    ],
    educations: [],
    skills: ["C#"],
    languages: ["Svenska"],
  },
  occupationProposals: [
    { conceptId: "abc", label: "Mjukvaruutvecklare", matchedOn: "Utvecklare" },
  ],
  createdAt: "2026-06-16T10:00:00+00:00",
  updatedAt: "2026-06-16T10:00:00+00:00",
};

const reviewFixture = {
  rubricVersion: "1.0.0",
  profile: "Ats",
  categories: [
    {
      category: "Content",
      passCount: 3,
      warnCount: 1,
      failCount: 0,
      notAssessedCount: 2,
      band: "Competitive",
    },
  ],
  verdicts: [
    {
      criterionId: "A1",
      name: "Kontaktuppgifter",
      category: "Content",
      verdict: "Pass",
      evidence: [
        { kind: "TextSpan", start: 0, length: 5, quote: "Anna", note: "tydligt namn", observation: null },
      ],
      notAssessedReason: null,
    },
  ],
  criticalFails: [],
  assessedCount: 4,
  totalCount: 42,
};

// Fixture covering BOTH change shapes the engine emits:
//  1. a replacement-based change (KnowledgeBank provenance, operation null)
//  2. an operation-only change (StructuralTransform provenance, replacement null)
// This mirrors the propose-and-approve contract — every change is ANTINGEN
// ersättning ELLER strukturell operation, never both.
const improvementFixture = {
  clicheListVersion: "cliche-1.2.0",
  verbMappingVersion: "verb-1.1.0",
  rubricVersion: "1.0.0",
  profile: "Ats",
  changes: [
    {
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
    },
    {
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
    },
  ],
};

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

describe("getParsedResume", () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    getSessionIdMock.mockResolvedValue("sess-1");
  });
  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
    getSessionIdMock.mockReset();
  });

  it("returnerar unauthorized utan session", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const result = await getParsedResume(VALID_ID);
    expect(result).toEqual({ kind: "unauthorized" });
  });

  it("returnerar notFound för ogiltigt (icke-GUID) id utan att nå backend", async () => {
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    const result = await getParsedResume("inte-en-guid");
    expect(result).toEqual({ kind: "notFound" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("returnerar ok + parsad DTO och anropar ägar-scopad parsed-endpoint med Bearer", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(parsedResumeFixture));
    global.fetch = fetchMock;

    const result = await getParsedResume(VALID_ID);

    expect(result.kind).toBe("ok");
    if (result.kind === "ok") {
      expect(result.data.id).toBe(VALID_ID);
      expect(result.data.personnummer.found).toBe(false);
      // The answer is from before the field.
      expect(result.data.personnummer.foundOutsideText).toBe(false);
    }
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe(`http://test-backend/api/v1/resumes/parsed/${VALID_ID}`);
    expect((init.headers as Record<string, string>).Authorization).toBe("Bearer sess-1");
  });

  it("mappar 404 → notFound", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 404 }));
    expect(await getParsedResume(VALID_ID)).toEqual({ kind: "notFound" });
  });

  it("mappar 401 → unauthorized", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 401 }));
    expect(await getParsedResume(VALID_ID)).toEqual({ kind: "unauthorized" });
  });

  it("mappar 429 → rateLimited med retryAfterSeconds", async () => {
    global.fetch = vi.fn().mockResolvedValue(
      new Response(null, { status: 429, headers: { "Retry-After": "30" } }),
    );
    expect(await getParsedResume(VALID_ID)).toEqual({
      kind: "rateLimited",
      retryAfterSeconds: 30,
    });
  });

  it("mappar 500 → error", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 500 }));
    expect(await getParsedResume(VALID_ID)).toEqual({ kind: "error" });
  });

  it("mappar shape-mismatch → error", async () => {
    global.fetch = vi.fn().mockResolvedValue(jsonResponse({ id: VALID_ID }));
    expect(await getParsedResume(VALID_ID)).toEqual({ kind: "error" });
  });

  it("mappar nätverksfel → error", async () => {
    global.fetch = vi.fn().mockRejectedValue(new Error("network"));
    expect(await getParsedResume(VALID_ID)).toEqual({ kind: "error" });
  });
});

describe("getCvProposalSource (#2369)", () => {
  const originalFetch = global.fetch;
  beforeEach(() => {
    getSessionIdMock.mockResolvedValue("sess-1");
  });
  afterEach(() => {
    global.fetch = originalFetch;
    getSessionIdMock.mockReset();
  });

  it("reads the caller's source, and takes a literal null as an answer", async () => {
    const source = {
      parsedResumeId: VALID_ID,
      sourceFileName: "cv.pdf",
      isSaved: true,
      hasOccupationProposals: true,
      hasSkillProposals: false,
      canStoreOriginal: false,
      unread: { pages: [2], hasOtherPart: false },
    };
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(source))
      .mockResolvedValueOnce(jsonResponse(null));
    global.fetch = fetchMock;

    expect(await getCvProposalSource()).toEqual({ kind: "ok", data: source });
    expect(String(fetchMock.mock.calls[0]?.[0])).toContain("/api/v1/resumes/parsed/proposal-source");
    expect(await getCvProposalSource()).toEqual({ kind: "ok", data: null });
  });

  it("counts the file as read whole when the answer is from before the two fields", async () => {
    global.fetch = vi.fn().mockResolvedValueOnce(
      jsonResponse({
        parsedResumeId: VALID_ID,
        sourceFileName: "cv.pdf",
        isSaved: true,
        hasOccupationProposals: true,
        hasSkillProposals: false,
      }),
    );

    expect(await getCvProposalSource()).toMatchObject({
      kind: "ok",
      data: { canStoreOriginal: true, unread: { pages: [], hasOtherPart: false } },
    });
  });

  it("is an error, never an empty source, when the shape is wrong or the backend is away", async () => {
    global.fetch = vi.fn().mockResolvedValueOnce(jsonResponse({ parsedResumeId: VALID_ID }));
    expect(await getCvProposalSource()).toEqual({ kind: "error" });
    global.fetch = vi.fn().mockRejectedValueOnce(new Error("ECONNREFUSED"));
    expect(await getCvProposalSource()).toEqual({ kind: "error" });
  });

  it("asks nothing without a session", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getCvProposalSource()).toEqual({ kind: "unauthorized" });
    expect(fetchMock).not.toHaveBeenCalled();
  });
});

describe("getParsedResumeOccupations", () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    getSessionIdMock.mockResolvedValue("sess-1");
  });
  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
    getSessionIdMock.mockReset();
  });

  it("returnerar unauthorized utan session (BFF läser aldrig utan Bearer)", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getParsedResumeOccupations(VALID_ID)).toEqual({
      kind: "unauthorized",
    });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("returnerar notFound för ogiltigt (icke-GUID) id utan att nå backend", async () => {
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getParsedResumeOccupations("inte-en-guid")).toEqual({
      kind: "notFound",
    });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("mappar wire {conceptId,label} → {occupationGroupConceptId,occupationGroupLabel} och anropar ägar-scopad occupations-endpoint med Bearer", async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse([
        // matchedOn finns på wire men strippas av icke-strikt Zod (kortet
        // behöver bara conceptId + label för att toggla rätt yrkesgrupp).
        { conceptId: "grp_backend", label: "Backendutvecklare", matchedOn: "Utvecklare" },
        { conceptId: "grp_frontend", label: "Frontendutvecklare", matchedOn: "Webbutvecklare" },
      ]),
    );
    global.fetch = fetchMock;

    const result = await getParsedResumeOccupations(VALID_ID);

    expect(result.kind).toBe("ok");
    if (result.kind === "ok") {
      expect(result.data).toEqual([
        { occupationGroupConceptId: "grp_backend", occupationGroupLabel: "Backendutvecklare" },
        { occupationGroupConceptId: "grp_frontend", occupationGroupLabel: "Frontendutvecklare" },
      ]);
    }
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe(
      `http://test-backend/api/v1/resumes/parsed/${VALID_ID}/occupations`,
    );
    expect((init.headers as Record<string, string>).Authorization).toBe(
      "Bearer sess-1",
    );
  });

  it("mappar tom array → ok med tom kandidatlista (CV läst, inget yrke härlett)", async () => {
    global.fetch = vi.fn().mockResolvedValue(jsonResponse([]));
    const result = await getParsedResumeOccupations(VALID_ID);
    expect(result).toEqual({ kind: "ok", data: [] });
  });

  it("mappar 404 → notFound (okänt/främmande/befordrat artefakt; fail-closed i backend)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 404 }));
    expect(await getParsedResumeOccupations(VALID_ID)).toEqual({
      kind: "notFound",
    });
  });

  it("mappar 401 → unauthorized (passthrough, ej ok)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 401 }));
    expect(await getParsedResumeOccupations(VALID_ID)).toEqual({
      kind: "unauthorized",
    });
  });

  it("mappar 500 → error", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 500 }));
    expect(await getParsedResumeOccupations(VALID_ID)).toEqual({ kind: "error" });
  });

  it("mappar shape-mismatch (ogiltigt conceptId-format) → error", async () => {
    // conceptId med otillåtna tecken bryter conceptIdSchema → fail-loud, ingen
    // tyst fel-render (samma dom som getParsedResume shape-mismatch).
    global.fetch = vi
      .fn()
      .mockResolvedValue(jsonResponse([{ conceptId: "inte giltigt!", label: "X" }]));
    expect(await getParsedResumeOccupations(VALID_ID)).toEqual({ kind: "error" });
  });

  it("mappar nätverksfel (throw) → error", async () => {
    global.fetch = vi.fn().mockRejectedValue(new Error("network"));
    expect(await getParsedResumeOccupations(VALID_ID)).toEqual({ kind: "error" });
  });
});

describe("getCvReview", () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    getSessionIdMock.mockResolvedValue("sess-1");
  });
  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
    getSessionIdMock.mockReset();
  });

  it("returnerar ok + review och skickar profilen i query (exakt case)", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(reviewFixture));
    global.fetch = fetchMock;

    const result = await getCvReview(VALID_ID, "Visual");

    expect(result.kind).toBe("ok");
    const [url] = fetchMock.mock.calls[0] as [string];
    expect(url).toBe(
      `http://test-backend/api/v1/resumes/parsed/${VALID_ID}/review?profile=Visual`,
    );
  });

  it("default-profilen Ats bär exakt case i query", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(reviewFixture));
    global.fetch = fetchMock;
    await getCvReview(VALID_ID, "Ats");
    const [url] = fetchMock.mock.calls[0] as [string];
    expect(url).toContain("review?profile=Ats");
  });

  it("returnerar unauthorized utan session", async () => {
    getSessionIdMock.mockResolvedValue(null);
    expect(await getCvReview(VALID_ID, "Ats")).toEqual({ kind: "unauthorized" });
  });

  it("returnerar notFound för ogiltigt id", async () => {
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getCvReview("xxx", "Ats")).toEqual({ kind: "notFound" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("mappar 404 → notFound (degraderar civilt på granska-sidan)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 404 }));
    expect(await getCvReview(VALID_ID, "Ats")).toEqual({ kind: "notFound" });
  });
});

// Den KANONISKA granskningen (Fas 4b PR-4/PR-8.4) — samma DTO/rubrikmotor som getCvReview men
// mot Resume-id-endpointen /api/v1/resumes/{id}/review (INTE /parsed/). Speglar getCvReview.
describe("getResumeReview", () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    getSessionIdMock.mockResolvedValue("sess-1");
  });
  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
    getSessionIdMock.mockReset();
  });

  it("returnerar ok och träffar den kanoniska URL:en (utan /parsed/) med exakt profil-case", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(reviewFixture));
    global.fetch = fetchMock;

    const result = await getResumeReview(VALID_ID, "Visual");

    expect(result.kind).toBe("ok");
    const [url] = fetchMock.mock.calls[0] as [string];
    expect(url).toBe(
      `http://test-backend/api/v1/resumes/${VALID_ID}/review?profile=Visual`,
    );
    // Skiljer den från staging-läsningen (getCvReview), som går via /parsed/.
    expect(url).not.toContain("/parsed/");
  });

  it("returnerar unauthorized utan session", async () => {
    getSessionIdMock.mockResolvedValue(null);
    expect(await getResumeReview(VALID_ID, "Ats")).toEqual({ kind: "unauthorized" });
  });

  it("returnerar notFound för ogiltigt id (backend nås aldrig)", async () => {
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getResumeReview("xxx", "Ats")).toEqual({ kind: "notFound" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("mappar 404 → notFound (degraderar civilt på granska-sidan)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 404 }));
    expect(await getResumeReview(VALID_ID, "Ats")).toEqual({ kind: "notFound" });
  });
});

describe("getCvImprovements", () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    getSessionIdMock.mockResolvedValue("sess-1");
  });
  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
    getSessionIdMock.mockReset();
  });

  it("returnerar ok + förbättrings-DTO och anropar ägar-scopad improvements-endpoint med Bearer", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(improvementFixture));
    global.fetch = fetchMock;

    const result = await getCvImprovements(VALID_ID, "Ats");

    expect(result.kind).toBe("ok");
    if (result.kind === "ok") {
      expect(result.data.changes).toHaveLength(2);
      // Both shapes survived the parse: one replacement-based, one operation-only.
      expect(result.data.changes[0]?.replacement).not.toBeNull();
      expect(result.data.changes[0]?.operation).toBeNull();
      expect(result.data.changes[1]?.operation).not.toBeNull();
      expect(result.data.changes[1]?.replacement).toBeNull();
    }
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe(
      `http://test-backend/api/v1/resumes/parsed/${VALID_ID}/improvements?profile=Ats`,
    );
    expect((init.headers as Record<string, string>).Authorization).toBe(
      "Bearer sess-1",
    );
  });

  it("skickar profilen i query med exakt case (Visual)", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(improvementFixture));
    global.fetch = fetchMock;
    await getCvImprovements(VALID_ID, "Visual");
    const [url] = fetchMock.mock.calls[0] as [string];
    expect(url).toContain("improvements?profile=Visual");
  });

  it("sätter cache: no-store (compute-on-demand, aldrig cachad)", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(improvementFixture));
    global.fetch = fetchMock;
    await getCvImprovements(VALID_ID, "Ats");
    const [, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(init.cache).toBe("no-store");
  });

  it("returnerar unauthorized utan session (BFF läser aldrig PII utan Bearer)", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getCvImprovements(VALID_ID, "Ats")).toEqual({
      kind: "unauthorized",
    });
    // Ingen backend-träff utan session.
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("returnerar notFound för ogiltigt (icke-GUID) id utan att nå backend", async () => {
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getCvImprovements("inte-en-guid", "Ats")).toEqual({
      kind: "notFound",
    });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("mappar 404 → notFound (befordrat/borttaget parsed-artefakt; sidan degraderar civilt)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 404 }));
    expect(await getCvImprovements(VALID_ID, "Ats")).toEqual({
      kind: "notFound",
    });
  });

  it("mappar 401 → unauthorized", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 401 }));
    expect(await getCvImprovements(VALID_ID, "Ats")).toEqual({
      kind: "unauthorized",
    });
  });

  it("mappar 500 → error", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 500 }));
    expect(await getCvImprovements(VALID_ID, "Ats")).toEqual({ kind: "error" });
  });

  it("mappar nätverksfel (throw) → error", async () => {
    global.fetch = vi.fn().mockRejectedValue(new Error("network"));
    expect(await getCvImprovements(VALID_ID, "Ats")).toEqual({ kind: "error" });
  });

  it("mappar zod-drift (okänt enum-värde) → error (fail-loud, ingen tyst fel-render)", async () => {
    const drifted = {
      ...improvementFixture,
      changes: [
        {
          ...improvementFixture.changes[0],
          // Okänd ändringstyp som inte finns i den låsta mängden.
          kind: "TeleportSection",
        },
      ],
    };
    global.fetch = vi.fn().mockResolvedValue(jsonResponse(drifted));
    expect(await getCvImprovements(VALID_ID, "Ats")).toEqual({ kind: "error" });
  });
});

describe("getCvSectionSuggestions", () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    getSessionIdMock.mockResolvedValue("sess-1");
  });
  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
    getSessionIdMock.mockReset();
  });

  const PAYLOAD = {
    branschgrupp: "vard",
    hasOccupationPreference: true,
    rationale: "Vanligt inom vård och omsorg",
    suggestions: [
      { sectionId: "legitimation", heading: "Legitimation och intyg", isStandard: true },
      { sectionId: "korkort", heading: "Körkort", isStandard: false },
    ],
  };

  it("returnerar unauthorized utan session (BFF läser aldrig utan Bearer)", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getCvSectionSuggestions(VALID_ID)).toEqual({ kind: "unauthorized" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("returnerar notFound för ogiltigt (icke-GUID) id utan att nå backend", async () => {
    const fetchMock = vi.fn();
    global.fetch = fetchMock;
    expect(await getCvSectionSuggestions("inte-en-guid")).toEqual({ kind: "notFound" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("anropar den ägar-scopade section-suggestions-endpointen med Bearer och parsar nyttolasten", async () => {
    // URL:en är värd ett eget test. Sidan mappar allt utom "ok" till null, och guiden
    // renderar då sin generiska panel — helt tyst. En URL-typo eller en DTO-drift skulle
    // alltså radera hela funktionen i prod med grön svit i BÅDA ändar. Det här är den enda
    // platsen där sömmen faktiskt påstås.
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(PAYLOAD));
    global.fetch = fetchMock;

    const result = await getCvSectionSuggestions(VALID_ID);

    expect(result.kind).toBe("ok");
    if (result.kind === "ok") {
      expect(result.data.branschgrupp).toBe("vard");
      expect(result.data.hasOccupationPreference).toBe(true);
      expect(result.data.suggestions).toHaveLength(2);
      expect(result.data.suggestions[0]).toEqual({
        sectionId: "legitimation",
        heading: "Legitimation och intyg",
        isStandard: true,
      });
    }

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe(
      `http://test-backend/api/v1/resumes/parsed/${VALID_ID}/section-suggestions`,
    );
    expect((init.headers as Record<string, string>).Authorization).toBe("Bearer sess-1");
  });

  it("mappar tomma förslag → ok (ärligt 'inget att lägga till', aldrig en påhittad rad)", async () => {
    global.fetch = vi
      .fn()
      .mockResolvedValue(jsonResponse({ ...PAYLOAD, suggestions: [] }));
    const result = await getCvSectionSuggestions(VALID_ID);
    expect(result.kind).toBe("ok");
    if (result.kind === "ok") expect(result.data.suggestions).toEqual([]);
  });

  it("mappar 404 → notFound (okänt/främmande artefakt; fail-closed i backend)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 404 }));
    expect(await getCvSectionSuggestions(VALID_ID)).toEqual({ kind: "notFound" });
  });

  it("mappar en shape-drift → error (fail-loud, aldrig halvtolkad nyttolast)", async () => {
    // hasOccupationPreference som sträng: de två tomma lägena hänger på den flaggan, så en
    // typdrift där får ALDRIG tolkas välvilligt.
    global.fetch = vi
      .fn()
      .mockResolvedValue(jsonResponse({ ...PAYLOAD, hasOccupationPreference: "ja" }));
    const result = await getCvSectionSuggestions(VALID_ID);
    expect(result.kind).toBe("error");
  });
});
