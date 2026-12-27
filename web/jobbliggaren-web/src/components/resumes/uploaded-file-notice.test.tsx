import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import type { UploadOutcome } from "./cv-upload-form";
import { UploadedFileNotice } from "./uploaded-file-notice";

const saved = (unread: UploadOutcome["unread"]): UploadOutcome => ({
  kind: "promoted",
  resumeId: "r-1",
  parsedResumeId: "p-1",
  unread,
});
const waiting = (unread: UploadOutcome["unread"], personnummerCount: number): UploadOutcome => ({
  kind: "pending",
  parsedResumeId: "p-1",
  blockReason: personnummerCount > 0 ? "PersonnummerPresent" : "ParseNotConfident",
  personnummerCount,
  unread,
});
const PAGE = { pages: [2], hasOtherPart: false };
const PAGES = { pages: [2, 3, 5], hasOtherPart: false };
const PART = { pages: [], hasOtherPart: true };
const FOUND = "Vi hittade ett personnummer i filen. Ta bort det och ladda upp filen igen.";

describe("UploadedFileNotice", () => {
  it.each([
    [saved(PAGE), "Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den."],
    [saved(PAGES), "Filen är inte sparad, eftersom vi inte kunde läsa sidorna 2, 3 och 5 i den."],
    [saved(PART), "Filen är inte sparad, eftersom vi inte kunde läsa hela filen."],
    [waiting(PAGE, 0), "Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den."],
    [waiting(PAGE, 1), `${FOUND} Vi kunde inte läsa sida 2, så filen sparas inte.`],
    [waiting(PAGES, 1), `${FOUND} Vi kunde inte läsa sidorna 2, 3 och 5, så filen sparas inte.`],
    [waiting(PART, 1), `${FOUND} Vi kunde inte läsa hela filen, så den sparas inte.`],
  ])("says why the file is not stored (%o)", (outcome, text) => {
    render(<UploadedFileNotice outcome={outcome} />);

    expect(screen.getByText(text)).toBeInTheDocument();
  });

  it("says nothing about a file that was read whole", () => {
    const { container } = render(<UploadedFileNotice outcome={waiting({ pages: [], hasOtherPart: false }, 1)} />);

    expect(container).toBeEmptyDOMElement();
  });
});
