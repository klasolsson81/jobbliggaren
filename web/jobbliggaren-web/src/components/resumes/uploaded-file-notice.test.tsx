import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import { NextIntlClientProvider } from "next-intl";
import en from "../../../messages/en";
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

const NEW_PDF =
  "Det kan hjälpa att exportera CV:t som en ny PDF från programmet du skrev det i och ladda upp den.";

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
      { ...waiting(PAGE, 1), personnummerOutsideText: true, isPdf: true },
      `${FOUND} Vi kunde inte läsa sida 2, så filen sparas inte. ${outsideText("Personnumret står")} Det kan också finnas kvar från en tidigare version av filen. Exportera då CV:t som en ny PDF.`,
    ],
    [
      { ...waiting(PART, 2), personnummerOutsideText: true },
      `Vi hittade 2 personnummer i filen. Ta bort dem och ladda upp filen igen. Vi kunde inte läsa hela filen, så den sparas inte. ${outsideText("Minst ett av personnumren står")}`,
    ],
    [waiting(PART, 1), `${FOUND} Vi kunde inte läsa hela filen, så den sparas inte.`],
    // A PDF with a part that was not read. The advice is not given for a page, a scan or a Word file.
    [
      { ...saved(PART), isPdf: true },
      `Filen är inte sparad, eftersom vi inte kunde läsa hela filen. ${NEW_PDF}`,
    ],
    [
      { ...saved(PAGE_AND_PART), isPdf: true },
      `Filen är inte sparad, eftersom vi inte kunde läsa sida 2 och en annan del av filen. ${NEW_PDF}`,
    ],
    [
      { ...waiting(PART, 1), isPdf: true },
      `${FOUND} Vi kunde inte läsa hela filen, så den sparas inte. ${NEW_PDF}`,
    ],
    [{ ...saved(PAGE), isPdf: true }, "Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den."],
    [{ ...waiting(NO_PART_NAMED, 0), isPdf: true }, "Filen är inte sparad, eftersom vi inte kunde läsa hela filen."],
    // The sentences about an earlier version already say it.
    [
      { ...waiting(PART, 1), personnummerOutsideText: true, isPdf: true },
      `${FOUND} Vi kunde inte läsa hela filen, så den sparas inte. ${outsideText("Personnumret står")} Det kan också finnas kvar från en tidigare version av filen. Exportera då CV:t som en ny PDF.`,
    ],
  ])("says why the file is not stored (%o)", (outcome, text) => {
    render(<UploadedFileNotice file={outcome} />);

    expect(screen.getByText(text)).toBeInTheDocument();
  });

  it.each([
    [saved(PAGE), "The file is not saved, because we could not read page 2 in it."],
    [
      saved({ pages: [2, 3], hasOtherPart: true }),
      "The file is not saved, because we could not read pages 2 and 3 and another part of the file.",
    ],
    [
      waiting(PAGE, 1),
      "We found a personal identity number in the file. Remove it and upload the file again. We could not read page 2, so the file is not saved.",
    ],
    [
      waiting(PAGE_AND_PART, 2),
      "We found 2 personal identity numbers in the file. Remove them and upload the file again. We could not read page 2 and another part of the file, so it is not saved.",
    ],
  ])("says it in English (%o)", (outcome, text) => {
    render(
      <NextIntlClientProvider locale="en" messages={en} timeZone="Europe/Stockholm">
        <UploadedFileNotice file={outcome} />
      </NextIntlClientProvider>,
    );

    expect(screen.getByText(text)).toBeInTheDocument();
  });

  it("says nothing about a file that can be stored", () => {
    const { container } = render(
      <UploadedFileNotice file={{ ...waiting(NO_PART_NAMED, 1), canStoreOriginal: true }} />,
    );

    expect(container).toBeEmptyDOMElement();
  });
});
