import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import type { UploadOutcome } from "./cv-upload-form";
import { UploadedFileNotice } from "./uploaded-file-notice";

const saved = (unread: UploadOutcome["unread"]): UploadOutcome => ({
  kind: "promoted",
  resumeId: "r-1",
  parsedResumeId: "p-1",
  canStoreOriginal: false,
  unread,
});
const waiting = (unread: UploadOutcome["unread"], personnummerCount: number): UploadOutcome => ({
  kind: "pending",
  parsedResumeId: "p-1",
  blockReason: personnummerCount > 0 ? "PersonnummerPresent" : "ParseNotConfident",
  personnummerCount,
  canStoreOriginal: false,
  unread,
});
const PAGE = { pages: [2], hasOtherPart: false };
const PAGES = { pages: [2, 3, 5], hasOtherPart: false };
const PART = { pages: [], hasOtherPart: true };
const PAGE_AND_PART = { pages: [2], hasOtherPart: true };
const NO_PART_NAMED = { pages: [], hasOtherPart: false };
const outsideText = (subject: string) =>
  `${subject} utanför CV:ts huvudtext. Det kan till exempel stå i sidhuvudet eller sidfoten, i ett formulärfält, i en kommentar, i en spårad ändring eller i filens egenskaper.`;
const FOUND = "Vi hittade ett personnummer i filen. Ta bort det och ladda upp filen igen.";

describe("UploadedFileNotice", () => {
  it.each([
    [saved(PAGE), "Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den."],
    [saved(PAGES), "Filen är inte sparad, eftersom vi inte kunde läsa sidorna 2, 3 och 5 i den."],
    [saved(PART), "Filen är inte sparad, eftersom vi inte kunde läsa hela filen."],
    // A scan: none of its text was read, and no page is named.
    [waiting(NO_PART_NAMED, 0), "Filen är inte sparad, eftersom vi inte kunde läsa hela filen."],
    [waiting(PAGE, 0), "Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den."],
    [waiting(PAGE, 1), `${FOUND} Vi kunde inte läsa sida 2, så filen sparas inte.`],
    [waiting(PAGES, 1), `${FOUND} Vi kunde inte läsa sidorna 2, 3 och 5, så filen sparas inte.`],
    [
      waiting(PAGE, 2),
      "Vi hittade 2 personnummer i filen. Ta bort dem och ladda upp filen igen. Vi kunde inte läsa sida 2, så filen sparas inte.",
    ],
    [saved(PAGE_AND_PART), "Filen är inte sparad, eftersom vi inte kunde läsa sida 2 och en annan del av filen."],
    [
      saved({ pages: [2, 3], hasOtherPart: true }),
      "Filen är inte sparad, eftersom vi inte kunde läsa sidorna 2 och 3 samt en annan del av filen.",
    ],
    [
      waiting({ pages: [2, 3], hasOtherPart: true }, 1),
      `${FOUND} Vi kunde inte läsa sidorna 2 och 3 samt en annan del av filen, så den sparas inte.`,
    ],
    [
      waiting(PAGE_AND_PART, 1),
      `${FOUND} Vi kunde inte läsa sida 2 och en annan del av filen, så den sparas inte.`,
    ],
    [
      { ...waiting(PAGE, 1), personnummerOutsideText: true },
      `${FOUND} Vi kunde inte läsa sida 2, så filen sparas inte. ${outsideText("Personnumret står")}`,
    ],
    [
      { ...waiting(PART, 2), personnummerOutsideText: true },
      `Vi hittade 2 personnummer i filen. Ta bort dem och ladda upp filen igen. Vi kunde inte läsa hela filen, så den sparas inte. ${outsideText("Minst ett av personnumren står")}`,
    ],
    [waiting(PART, 1), `${FOUND} Vi kunde inte läsa hela filen, så den sparas inte.`],
  ])("says why the file is not stored (%o)", (outcome, text) => {
    render(<UploadedFileNotice file={outcome} />);

    expect(screen.getByText(text)).toBeInTheDocument();
  });

  it("says nothing about a file that can be stored", () => {
    const { container } = render(
      <UploadedFileNotice file={{ ...waiting(NO_PART_NAMED, 1), canStoreOriginal: true }} />,
    );

    expect(container).toBeEmptyDOMElement();
  });
});
