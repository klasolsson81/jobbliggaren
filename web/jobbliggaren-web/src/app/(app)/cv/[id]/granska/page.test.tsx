import { describe, it, expect, vi, beforeEach } from "vitest";
import { isValidElement } from "react";
import { render, screen } from "@testing-library/react";
import { createTranslator } from "next-intl";
import svPages from "../../../../../../messages/sv/pages.json";
import type { CvReviewDto } from "@/lib/dto/parsed-resume";
import type { ResumeDetailDto } from "@/lib/dto/resumes";
import { CvPreamble } from "@/components/resumes/cv-preamble";
import { CvLanguageChoice } from "@/components/resumes/cv-language-choice";
import CanonicalCvReviewPage from "./page";

/**
 * /cv/[id]/granska — the wiring between the two reads and the ledger (#2083). The panel and the
 * preamble have their own suites; this file pins what the page hands them, which no component test
 * can see: the CV's name in the identity row, the master version's preamble in the notice slot,
 * the canonical target that turns on the action column, and the civil degradation of a failed
 * review read.
 */

const redirect = vi.fn();
const notFound = vi.fn();
const getServerSession = vi.fn();
const getResumeById = vi.fn();
const getResumeReview = vi.fn();
const panelProps = vi.fn();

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
  getResumeById: (id: string) => getResumeById(id),
  getResumeReview: (id: string, profile: string) => getResumeReview(id, profile),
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

vi.mock("@/components/resumes/cv-review-panel", () => ({
  CvReviewPanel: (props: Record<string, unknown>) => {
    panelProps(props);
    return null;
  },
}));
vi.mock("@/components/feedback/page-feedback", () => ({ PageFeedback: () => null }));

const RESUME_ID = "22222222-2222-4222-8222-222222222222";

// Only the fields the page reads; the rest of the detail DTO is irrelevant here.
const RESUME = {
  id: RESUME_ID,
  name: "Importerat CV 2026-08-29",
  createdAt: "2026-08-29T09:00:00Z",
  updatedAt: "2026-08-29T09:00:00Z",
  versions: [
    {
      id: "v1",
      kind: "Master",
      content: { preamble: "Text ovanför rubriken" },
      createdAt: "2026-08-29T09:00:00Z",
      updatedAt: "2026-08-29T09:00:00Z",
    },
  ],
  language: "En",
  unread: { pages: [], hasOtherPart: false },
} as unknown as ResumeDetailDto;

const REVIEW = { rubricVersion: "2.3.0", verdicts: [] } as unknown as CvReviewDto;

function invoke(searchParams: { profile?: string } = {}) {
  return CanonicalCvReviewPage({
    params: Promise.resolve({ id: RESUME_ID }),
    searchParams: Promise.resolve(searchParams),
  });
}

function lastPanelProps(): Record<string, unknown> {
  const calls = panelProps.mock.calls;
  return calls[calls.length - 1]![0] as Record<string, unknown>;
}

beforeEach(() => {
  redirect.mockClear();
  notFound.mockClear();
  panelProps.mockClear();
  getServerSession.mockReset();
  getResumeById.mockReset();
  getResumeReview.mockReset();
  getServerSession.mockResolvedValue({ email: "a@b.se", roles: [] });
  getResumeById.mockResolvedValue({ kind: "ok", data: RESUME });
  getResumeReview.mockResolvedValue({ kind: "ok", data: REVIEW });
});

describe("/cv/[id]/granska — what the page hands the ledger", () => {
  it("the review, the canonical target, the CV's name and the master version's preamble", async () => {
    render(await invoke());

    const props = lastPanelProps();
    expect(props.review).toBe(REVIEW);
    expect(props.target).toEqual({ kind: "canonical", resumeId: RESUME_ID });
    expect(props.profile).toBe("Ats");
    expect(props.documentName).toBe("Importerat CV 2026-08-29");
    expect(isValidElement(props.notice)).toBe(true);
    const notice = props.notice as React.ReactElement<{ preamble: string | null }>;
    expect(notice.type).toBe(CvPreamble);
    expect(notice.props.preamble).toBe("Text ovanför rubriken");
  });

  it("says that the uploaded file is not saved when a page of it could not be read, and nothing otherwise", async () => {
    const { unmount } = render(await invoke());
    expect(screen.queryByText(/är inte sparad/)).not.toBeInTheDocument();
    unmount();

    getResumeById.mockResolvedValue({
      kind: "ok",
      data: { ...RESUME, unread: { pages: [2], hasOtherPart: false } },
    });
    render(await invoke());

    expect(
      screen.getByText(
        "Filen du laddade upp är inte sparad, eftersom vi inte kunde läsa sida 2 i den. Granskningen gäller bara det vi kunde läsa.",
      ),
    ).toBeInTheDocument();
  });

  it.each([true, false])("says that a new PDF may help when a part of a PDF was not read (%s)", async (importedFromPdf) => {
    getResumeById.mockResolvedValue({
      kind: "ok",
      data: { ...RESUME, unread: { pages: [], hasOtherPart: true }, importedFromPdf },
    });
    render(await invoke());

    const text = screen.getByText(/^Filen du laddade upp är inte sparad/);
    const help =
      "Det kan hjälpa att exportera CV:t som en ny PDF från programmet du skrev det i och ladda upp den.";
    if (importedFromPdf) expect(text).toHaveTextContent(help);
    else expect(text).not.toHaveTextContent("ny PDF");
  });

  it("reads the profile from the query and falls back to ATS for an unknown one", async () => {
    render(await invoke({ profile: "Visual" }));
    expect(getResumeReview).toHaveBeenLastCalledWith(RESUME_ID, "Visual");
    expect(lastPanelProps().profile).toBe("Visual");

    render(await invoke({ profile: "visual" }));
    expect(getResumeReview).toHaveBeenLastCalledWith(RESUME_ID, "Ats");
  });

  it("degrades a failed review read to null instead of failing the page", async () => {
    getResumeReview.mockResolvedValue({ kind: "error" });
    render(await invoke());
    expect(lastPanelProps().review).toBeNull();
  });

  // #2353: the language choice gets the CV and its saved language, and stays when the review fails.
  it("hands the language choice the CV and its saved language, with or without a review", async () => {
    for (const review of [{ kind: "ok", data: REVIEW }, { kind: "error" }]) {
      getResumeReview.mockResolvedValue(review);
      render(await invoke());

      const choice = lastPanelProps().languageChoice as React.ReactElement<{
        resumeId: string;
        initialLanguage: string;
      }>;
      expect(isValidElement(choice)).toBe(true);
      expect(choice.type).toBe(CvLanguageChoice);
      expect(choice.props.resumeId).toBe(RESUME_ID);
      expect(choice.props.initialLanguage).toBe("En");
    }
  });

  it("tells the language choice whether the review holds an Åtgärdad mark, and assumes one when the review fails", async () => {
    const verdicts = (...statuses: (string | null)[]) =>
      statuses.map((userStatus, i) => ({ criterionId: `C${i + 1}`, userStatus }));
    for (const [review, expected] of [
      [{ kind: "ok", data: REVIEW }, false],
      [{ kind: "ok", data: { ...REVIEW, verdicts: verdicts("Ignored", null) } }, false],
      [{ kind: "ok", data: { ...REVIEW, verdicts: verdicts("Ignored", "Resolved") } }, true],
      [{ kind: "error" }, true],
    ] as const) {
      getResumeReview.mockResolvedValue(review);
      render(await invoke());

      const choice = lastPanelProps().languageChoice as React.ReactElement<{ hasResolvedFindings: boolean }>;
      expect(choice.props.hasResolvedFindings).toBe(expected);
    }
  });
});

describe("/cv/[id]/granska — the resume read decides the page", () => {
  it("404s on a missing CV and sends a signed-out visitor to sign in", async () => {
    getResumeById.mockResolvedValue({ kind: "notFound" });
    await expect(invoke()).rejects.toThrow("NEXT_NOT_FOUND");

    getResumeById.mockResolvedValue({ kind: "unauthorized" });
    await expect(invoke()).rejects.toThrow("NEXT_REDIRECT:/logga-in");

    getServerSession.mockResolvedValue(null);
    await expect(invoke()).rejects.toThrow("NEXT_REDIRECT:/logga-in");
  });

  it("an error renders the civil error page and no ledger", async () => {
    getResumeById.mockResolvedValue({ kind: "error" });
    render(await invoke());
    expect(screen.getByRole("heading", { level: 1 })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Tillbaka till CV" })).toHaveAttribute("href", "/cv");
    expect(panelProps).not.toHaveBeenCalled();
  });
});
