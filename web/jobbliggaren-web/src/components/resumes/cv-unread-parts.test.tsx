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
        <CvUnreadParts unread={{ pages: [2], hasOtherPart }} />
      </NextIntlClientProvider>,
    );

    expect(
      screen.getByText(
        `The file you uploaded is not saved, because we could not read ${parts}. The review covers only what we could read.`,
      ),
    ).toBeInTheDocument();
  });
});
