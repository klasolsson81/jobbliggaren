import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import { NextIntlClientProvider } from "next-intl";
import en from "../../../messages/en";
import { CvUnreadParts } from "./cv-unread-parts";

describe("CvUnreadParts", () => {
  it.each([
    [false, "page 2 of it"],
    [true, "page 2 and another part of the file"],
  ])("names the page in English, with another part: %s", (hasOtherPart, parts) => {
    render(
      <NextIntlClientProvider locale="en" messages={en} timeZone="Europe/Stockholm">
        <CvUnreadParts unread={{ pages: [2], hasOtherPart }} suggestNewPdf={false} />
      </NextIntlClientProvider>,
    );

    expect(
      screen.getByText(
        `The file you uploaded is not saved, because we could not read ${parts}. The review covers only what we could read.`,
      ),
    ).toBeInTheDocument();
  });

  it.each([
    [{ pages: [], hasOtherPart: true }, true, true],
    [{ pages: [2], hasOtherPart: true }, true, true],
    [{ pages: [2], hasOtherPart: false }, true, false],
    [{ pages: [], hasOtherPart: true }, false, false],
  ])("says last that a new PDF may help, when a part of a PDF was not read (%o, %s)", (unread, suggestNewPdf, says) => {
    const { container } = render(
      <NextIntlClientProvider locale="en" messages={en} timeZone="Europe/Stockholm">
        <CvUnreadParts unread={unread} suggestNewPdf={suggestNewPdf} />
      </NextIntlClientProvider>,
    );

    const help =
      "The review covers only what we could read. It may help to export the CV as a new PDF from the program you wrote it in, and upload that one.";
    if (says) expect(container.textContent?.endsWith(help)).toBe(true);
    else expect(container).not.toHaveTextContent("It may help");
  });
});
