import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import { PersonnummerWarning } from "./personnummer-warning";

const EARLIER_VERSION = /Det kan också finnas kvar från en tidigare version av filen\. Exportera då CV:t som en ny PDF\./;

describe("PersonnummerWarning (#2556)", () => {
  it.each([
    ["cv.pdf", true, true],
    ["CV.PDF", true, true],
    ["cv.docx", true, false],
    ["cv.pdf", false, false],
  ])("%s, one outside the text (%s): speaks of an earlier version of the file: %s", (fileName, foundOutsideText, speaks) => {
    render(
      <PersonnummerWarning
        personnummer={{ found: true, count: 1, kinds: ["Full"], foundOutsideText }}
        fileName={fileName}
      />,
    );

    const warning = screen.getByRole("region", { name: "Personnummer hittat i ditt CV" });
    if (speaks) expect(warning).toHaveTextContent(EARLIER_VERSION);
    else expect(warning).not.toHaveTextContent(EARLIER_VERSION);
  });
});
