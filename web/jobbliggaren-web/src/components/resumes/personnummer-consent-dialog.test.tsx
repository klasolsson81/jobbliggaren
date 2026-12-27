import { describe, expect, it, vi } from "vitest";
import { NextIntlClientProvider } from "next-intl";
import { render, screen } from "@testing-library/react/pure";
import sv from "../../../messages/sv";
import en from "../../../messages/en";
import { PersonnummerConsentDialog } from "./personnummer-consent-dialog";

const FINDING = {
  sv: { 1: "Vi hittade ett personnummer i filen du laddade upp.", 2: "Vi hittade 2 personnummer i filen du laddade upp." },
  en: { 1: "We found a personal identity number in the file", 2: "We found 2 personal identity numbers in the file" },
} as const;

const OUTSIDE = {
  sv: {
    1: "Personnumret står utanför CV:ts huvudtext. Det kan till exempel stå i sidhuvudet eller sidfoten, i ett formulärfält, i en kommentar, i en spårad ändring eller i filens egenskaper.",
    2: "Minst ett av personnumren står utanför CV:ts huvudtext. Det kan till exempel stå i sidhuvudet eller sidfoten, i ett formulärfält, i en kommentar, i en spårad ändring eller i filens egenskaper.",
  },
  en: {
    1: "The personal identity number is outside the CV's main text. It may, for example, be in the header or footer, a form field, a comment, a tracked change or the file's properties.",
    2: "At least one of the personal identity numbers is outside the CV's main text. It may, for example, be in the header or footer, a form field, a comment, a tracked change or the file's properties.",
  },
} as const;

describe("PersonnummerConsentDialog (#2556)", () => {
  it.each([
    ["sv", 1, true],
    ["sv", 2, true],
    ["sv", 1, false],
    ["en", 1, true],
    ["en", 2, true],
    ["en", 1, false],
  ] as const)("%s, %i found: says where only when one stands outside the text (%s)", (locale, count, outsideText) => {
    const { unmount } = render(
      <NextIntlClientProvider locale={locale} messages={{ sv, en }[locale]} timeZone="Europe/Stockholm">
        <PersonnummerConsentDialog
          open
          count={count}
          outsideText={outsideText}
          saving={false}
          onConfirm={vi.fn()}
          onDecline={vi.fn()}
        />
      </NextIntlClientProvider>,
    );

    // The description is what a screen reader says with the title: the finding, and then where to look.
    const dialog = screen.getByRole("dialog");
    expect(dialog).toHaveAccessibleDescription(expect.stringContaining(FINDING[locale][count]));
    if (outsideText)
      expect(dialog).toHaveAccessibleDescription(expect.stringContaining(` ${OUTSIDE[locale][count]}`));
    else expect(dialog).not.toHaveTextContent(/huvudtext|main text/);
    unmount();
  });
});
