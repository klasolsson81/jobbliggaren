import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen } from "@testing-library/react";
import { createTranslator } from "next-intl";
import svPages from "../../../../../../../messages/sv/pages.json";
import type {
  CriterionVerdict,
  CvReviewDto,
  ParsedResumeDetailDto,
} from "@/lib/dto/parsed-resume";
import CvReviewPage from "./page";

/**
 * /cv/granska/[parsedId] — the surface #1060 PR C exists to deliver.
 *
 * This file was missing, and `code-reviewer` found what that cost: deleting the
 * `<CvBlockReason reason={parsed.blockReason} />` line from the page survived the entire
 * suite. The component had its own tests and the DTO had its own tests, and the wiring
 * between them — DTO → page → component, i.e. the whole user-visible deliverable — had none.
 * That is the FE-survivor class the two previous PRs in this lane were both bitten by.
 */

const redirect = vi.fn();
const notFound = vi.fn();
const getServerSession = vi.fn();
const getParsedResume = vi.fn();
const getCvReview = vi.fn();

vi.mock("next-intl/server", () => ({
  getTranslations: async (namespace?: string) =>
    createTranslator({
      locale: "sv",
      messages: { pages: svPages },
      namespace: namespace as "pages" | undefined,
    }),
}));

vi.mock("@/lib/auth/session", () => ({
  getServerSession: () => getServerSession(),
}));

vi.mock("@/lib/api/resumes", () => ({
  getParsedResume: (id: string) => getParsedResume(id),
  getCvReview: (id: string, profile: string) => getCvReview(id, profile),
}));

vi.mock("next/navigation", () => ({
  redirect: (url: string) => {
    redirect(url);
    throw new Error(`NEXT_REDIRECT:${url}`);
  },
  notFound: () => {
    notFound();
    throw new Error("NEXT_NOT_FOUND");
  },
}));

// Client islands with their own suites; the page test is about which blocks render.
// Prop-capturing rather than `() => null`: a null mock never inspects props, so pointing
// this surface back at the generated-render path would pass the whole suite (test-writer,
// PR #1684).
const cvPreviewProps = vi.fn();
vi.mock("@/components/resumes/cv-preview", () => ({
  CvPreview: (props: Record<string, unknown>) => {
    cvPreviewProps(props);
    return null;
  },
}));
const panelProps = vi.fn();
vi.mock("@/components/resumes/cv-review-panel", () => ({
  CvReviewPanel: (props: Record<string, unknown>) => {
    panelProps(props);
    return null;
  },
}));

const PARSED_ID = "11111111-1111-4111-8111-111111111111";

function detail(
  blockReason: ParsedResumeDetailDto["blockReason"],
): ParsedResumeDetailDto {
  return {
    id: PARSED_ID,
    status: "PendingReview",
    detectedLanguage: "Sv",
    sourceFileName: "cv.pdf",
    confidence: {
      overall: "Degraded",
      fallback: "None",
      sections: [],
      unread: { pages: [], hasOtherPart: false },
    },
    personnummer: { found: false, count: 0, kinds: [], foundOutsideText: false },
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
    blockReason,
    hasOriginal: true,
  };
}

function invoke() {
  return CvReviewPage({
    params: Promise.resolve({ parsedId: PARSED_ID }),
    searchParams: Promise.resolve({}),
  });
}

beforeEach(() => {
  redirect.mockClear();
  notFound.mockClear();
  getServerSession.mockReset();
  getParsedResume.mockReset();
  getCvReview.mockReset();
  getServerSession.mockResolvedValue({ email: "a@b.se", roles: [] });
  getCvReview.mockResolvedValue({ kind: "error" });
});

describe("/cv/granska/[parsedId] — a file that is not saved", () => {
  const unreadText =
    "Filen du laddade upp är inte sparad, eftersom vi inte kunde läsa CV-texten i den.";

  it.each(["ScannedImageNoText", "ExtractionFailed"])(
    "says so where the file is otherwise opened, and why (%s)",
    async (fallback) => {
      cvPreviewProps.mockClear();
      const base = detail("ParseNotConfident");
      getParsedResume.mockResolvedValue({
        kind: "ok",
        data: {
          ...base,
          hasOriginal: false,
          confidence: { ...base.confidence, overall: "Failed", fallback },
        },
      });

      render(await invoke());

      expect(screen.getByText(unreadText)).toBeInTheDocument();
      expect(cvPreviewProps).not.toHaveBeenCalled();
    },
  );

  it.each(["None", "NoSectionsDetected"])(
    "gives no reading problem as the reason for a file that was read (%s)",
    async (fallback) => {
      cvPreviewProps.mockClear();
      const base = detail("PersonnummerPresent");
      getParsedResume.mockResolvedValue({
        kind: "ok",
        data: {
          ...base,
          hasOriginal: false,
          confidence: { ...base.confidence, fallback },
        },
      });

      render(await invoke());

      expect(screen.getByText("Filen du laddade upp är inte sparad.")).toBeInTheDocument();
      expect(cvPreviewProps).not.toHaveBeenCalled();
    },
  );

  it.each([
    [{ pages: [2], hasOtherPart: false }, "inte kunde läsa sida 2 i den. Granskningen gäller bara det vi kunde läsa."],
    [{ pages: [2, 3], hasOtherPart: false }, "inte kunde läsa sidorna 2 och 3 i den."],
    [{ pages: [2], hasOtherPart: true }, "inte kunde läsa sida 2 och en annan del av filen. Granskningen gäller"],
    [{ pages: [2, 3], hasOtherPart: true }, "inte kunde läsa sidorna 2 och 3 samt en annan del av filen. Granskningen gäller"],
    [{ pages: [], hasOtherPart: true }, "inte kunde läsa hela filen."],
  ])("names what could not be read (%o)", async (unread, expected) => {
    cvPreviewProps.mockClear();
    const base = detail("IncompleteContent");
    getParsedResume.mockResolvedValue({
      kind: "ok",
      data: { ...base, hasOriginal: false, confidence: { ...base.confidence, unread } },
    });

    render(await invoke());

    expect(screen.getByText(/^Filen du laddade upp är inte sparad/)).toHaveTextContent(expected);
    expect(cvPreviewProps).not.toHaveBeenCalled();
  });

  it.each([
    [true, 1, "Personnumret står utanför CV:ts huvudtext."],
    [true, 2, "Minst ett av personnumren står utanför CV:ts huvudtext."],
    [false, 1, null],
  ])("says where to look for a personnummer outside the CV's main text (%s, %i)", async (foundOutsideText, count, expected) => {
    getParsedResume.mockResolvedValue({
      kind: "ok",
      data: {
        ...detail("PersonnummerPresent"),
        personnummer: { found: true, count, kinds: ["Personnummer"], foundOutsideText },
      },
    });

    render(await invoke());

    const warning = screen.getByRole("region", { name: "Personnummer hittat i ditt CV" });
    if (expected === null) expect(warning).not.toHaveTextContent("huvudtext");
    else expect(warning).toHaveTextContent(expected);
  });

  it.each([
    ["cv.pdf", false, 1],
    ["cv.docx", false, 0],
    // The warning says it instead.
    ["cv.pdf", true, 0],
  ])("says that a new PDF may help when a part of a PDF was not read (%s, %s)", async (sourceFileName, foundOutsideText, times) => {
    const base = detail(foundOutsideText ? "PersonnummerPresent" : "IncompleteContent");
    getParsedResume.mockResolvedValue({
      kind: "ok",
      data: {
        ...base,
        sourceFileName,
        hasOriginal: false,
        confidence: { ...base.confidence, unread: { pages: [], hasOtherPart: true } },
        personnummer: foundOutsideText
          ? { found: true, count: 1, kinds: ["Personnummer"], foundOutsideText }
          : base.personnummer,
      },
    });

    render(await invoke());

    expect(screen.queryAllByText(/Det kan hjälpa att exportera CV:t som en ny PDF/)).toHaveLength(times);
    expect(screen.queryAllByText(/Exportera då CV:t som en ny PDF\./)).toHaveLength(foundOutsideText ? 1 : 0);
  });

  it("lets the stored file decide, not the parse", async () => {
    cvPreviewProps.mockClear();
    const base = detail("ParseNotConfident");
    getParsedResume.mockResolvedValue({
      kind: "ok",
      data: {
        ...base,
        confidence: { ...base.confidence, overall: "Failed", fallback: "ScannedImageNoText" },
      },
    });

    render(await invoke());

    expect(cvPreviewProps).toHaveBeenCalledTimes(1);
    expect(screen.queryByText(unreadText)).not.toBeInTheDocument();
  });
});

describe("/cv/granska/[parsedId] — the original file reaches CvPreview", () => {
  it("passes the PARSED original path and no atsTextUrl", async () => {
    cvPreviewProps.mockClear();
    getParsedResume.mockResolvedValue({ kind: "ok", data: detail("IncompleteContent") });

    render(await invoke());

    expect(cvPreviewProps).toHaveBeenCalledTimes(1);
    const props = cvPreviewProps.mock.calls[0]![0] as Record<string, unknown>;
    // Klas-direktiv 2026-09-06: the staging surface shows the user's OWN file. `/preview`
    // is our generated rendering and is exactly what had to go.
    expect(props.originalUrl).toBe(`/api/cv/parsed/${PARSED_ID}/original`);
    expect(String(props.originalUrl)).not.toContain("/preview");
    // No canonical id here, so no ATS-text tab — and therefore no tab row at all.
    expect(props.atsTextUrl).toBeUndefined();
    // The file name the page already renders, so the download is identifiable.
    expect(props.fileName).toBe("cv.pdf");
  });
});

describe("/cv/granska/[parsedId] — what the page hands the review panel", () => {
  it("the parsed target, so the ledger has no action column, and no second file name", async () => {
    panelProps.mockClear();
    getParsedResume.mockResolvedValue({ kind: "ok", data: detail("IncompleteContent") });

    render(await invoke());

    const props = panelProps.mock.calls[0]![0] as Record<string, unknown>;
    expect(props.target).toEqual({ kind: "parsed", parsedId: PARSED_ID });
    // The file name already stands in the page's own meta line.
    expect(props.documentName).toBeUndefined();
  });
});

describe("/cv/granska/[parsedId] — the Beta marker", () => {
  it("marks the staging review Beta, because it is the one a user meets FIRST", async () => {
    getParsedResume.mockResolvedValue({ kind: "ok", data: detail("IncompleteContent") });

    const { container } = render(await invoke());

    // The import flow lands here BEFORE promotion, so an unmarked staging surface would
    // implicitly claim it is not beta while the canonical one says it is — inverting the
    // marker's purpose (design-reviewer, PR #1684).
    const kicker = container.querySelector(".jp-pagehero__kicker");
    expect(kicker).not.toBeNull();
    expect(kicker!.textContent).toBe("Beta");
    // The reservation itself is the sentence, and it lives in the lede so the skeleton
    // reserves the right band height without a second paragraph.
    expect(screen.getByText(/Kriterier kan tillkomma och ändras\./)).toBeInTheDocument();
  });
});

describe("/cv/granska/[parsedId] — the block reason reaches the page", () => {
  it("renders the reason the DTO carried, not a generic block", async () => {
    getParsedResume.mockResolvedValue({ kind: "ok", data: detail("IncompleteContent") });

    render(await invoke());

    expect(
      screen.getByRole("heading", { name: "Därför är filen inte sparad som CV" }),
    ).toBeInTheDocument();
    expect(screen.getByText(/anställning har arbetsgivare och titel/i)).toBeInTheDocument();
  });

  it("renders the file-scoped cleared state when nothing blocks the artifact", async () => {
    getParsedResume.mockResolvedValue({ kind: "ok", data: detail(null) });

    render(await invoke());

    expect(
      screen.getByRole("heading", { name: "Inget i filen hindrar den" }),
    ).toBeInTheDocument();
    expect(screen.queryByText(/uppfyller kraven/)).not.toBeInTheDocument();
  });

  it("still 404s and redirects on the existing dispositions", async () => {
    getParsedResume.mockResolvedValue({ kind: "notFound" });
    await expect(invoke()).rejects.toThrow("NEXT_NOT_FOUND");
    expect(notFound).toHaveBeenCalled();

    getParsedResume.mockResolvedValue({ kind: "unauthorized" });
    await expect(invoke()).rejects.toThrow("NEXT_REDIRECT:/logga-in");
  });
});

function review(verdicts: CriterionVerdict[]): CvReviewDto {
  return {
    rubricVersion: "1",
    profile: "Ats",
    categories: [],
    verdicts: verdicts.map((verdict, index) => ({
      criterionId: `A${index + 1}`,
      name: `Kriterium ${index + 1}`,
      category: "Content",
      verdict,
      evidence: [],
      notAssessedReason: null,
      notAssessedKind: null,
      passCriterion: null,
      userStatus: null,
      userStatusStaleAt: null,
      isIgnorable: false,
    })),
    criticalFails: [],
    assessedCount: verdicts.length,
    totalCount: verdicts.length,
  };
}

describe("/cv/granska/[parsedId] — the next-step sentence", () => {
  const NEXT_STEP_BODY = "Uppdatera filen utifrån anmärkningarna och ladda upp den på nytt.";

  it("renders the sentence when the review has a finding to fix", async () => {
    getParsedResume.mockResolvedValue({ kind: "ok", data: detail("IncompleteContent") });
    getCvReview.mockResolvedValue({ kind: "ok", data: review(["Pass", "Warn"]) });

    render(await invoke());

    expect(screen.getByText(NEXT_STEP_BODY)).toBeInTheDocument();
  });

  it("renders no sentence when the review has no finding to fix", async () => {
    getParsedResume.mockResolvedValue({ kind: "ok", data: detail("IncompleteContent") });
    getCvReview.mockResolvedValue({ kind: "ok", data: review(["Pass", "NotAssessed"]) });

    render(await invoke());

    expect(screen.getByRole("heading", { name: "Nästa steg" })).toBeInTheDocument();
    expect(screen.queryByText(NEXT_STEP_BODY)).toBeNull();
  });

  it("renders no sentence when the review could not be loaded", async () => {
    getParsedResume.mockResolvedValue({ kind: "ok", data: detail("IncompleteContent") });

    render(await invoke());

    expect(screen.getByRole("heading", { name: "Nästa steg" })).toBeInTheDocument();
    expect(screen.queryByText(NEXT_STEP_BODY)).toBeNull();
  });
});
