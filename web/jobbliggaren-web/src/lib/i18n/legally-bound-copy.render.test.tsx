import { describe, expect, it, vi } from "vitest";
import { NextIntlClientProvider } from "next-intl";
import { render, screen } from "@testing-library/react/pure";
import type { ReactNode } from "react";
import sv from "../../../messages/sv";
import en from "../../../messages/en";

// The E-postnotiser card under the given catalogue: its Server Actions never run here.
vi.mock("@/lib/actions/me", () => ({
  updateMailChoicesAction: vi.fn(),
  updateDigestCadenceAction: vi.fn(),
}));

import { NotificationsSection } from "@/components/settings/notifications-section";
import { WelcomeNoticesStep } from "@/components/settings/welcome-notices-step";

function renderIn(locale: "sv" | "en", messages: typeof sv, node: ReactNode) {
  render(
    <NextIntlClientProvider locale={locale} messages={messages} timeZone="Europe/Stockholm">
      {node}
    </NextIntlClientProvider>,
  );
}

function emailCard(watchOn: boolean) {
  return (
    <NotificationsSection
      watchOn={watchOn}
      topDirect={false}
      topInReport={false}
      strongInReport={false}
      goodInReport={false}
      follow={false}
      criterion={false}
      cadence="Weekly"
    />
  );
}

/** The text as it is read: the links' tags are not. */
const spoken = (message: string) => message.replace(/<\/?\w+>/g, "");
const MATCH_MAILS = ["topDirect", "top", "strong", "good"] as const;
const OTHER_MAILS = ["follow", "criterion"] as const;

// legally-bound-copy.test.ts pins the keys of rows 7 and 21 to the signed texts; this file pins that the pages render
// those keys as the description of the switches they belong to (ADR 0144 Decision 4, ADR 0217).
describe.each(["sv", "en"] as const)("the mails' bound texts on E-postnotiser (%s)", (locale) => {
  const messages = { sv, en }[locale];
  const copy = messages.settings.mailChoices;

  it.each([
    ["off", false, copy.watchOff],
    ["on", true, copy.watchOn],
  ] as const)("the watch %s: every switch has the consent text, and a match mail the watch's text too", (_state, watchOn, watchText) => {
    renderIn(locale, messages, emailCard(watchOn));

    for (const mail of MATCH_MAILS)
      expect(screen.getByRole("switch", { name: copy[mail] })).toHaveAccessibleDescription(
        expect.stringContaining(`${copy.consent} ${spoken(watchText)}`),
      );
    for (const mail of OTHER_MAILS)
      expect(screen.getByRole("switch", { name: copy[mail] })).toHaveAccessibleDescription(copy.consent);
  });

  it("the guide's two mails carry the guide's text, and the watch row 7", () => {
    renderIn(
      locale,
      messages,
      <WelcomeNoticesStep
        draft={{ matchConsent: false, topMatchMail: false, reportMail: false, cadence: "Weekly" }}
        onChange={vi.fn()}
      />,
    );

    for (const mail of ["topDirect", "guideReport"] as const)
      expect(screen.getByRole("switch", { name: copy[mail] })).toHaveAccessibleDescription(
        expect.stringContaining(copy.guide),
      );
    const watch = messages.settings.backgroundMatch;
    expect(screen.getByRole("switch", { name: watch.toggleLabel })).toHaveAccessibleDescription(watch.toggleDescription);
  });
});

it.each(["consent", "watchOff"] as const)("reads mailChoices.%s from that key and no other", (key) => {
  const marked = structuredClone(sv);
  marked.settings.mailChoices[key] = "MARKER";
  renderIn("sv", marked, emailCard(false));

  expect(screen.getByRole("switch", { name: sv.settings.mailChoices.strong })).toHaveAccessibleDescription(/MARKER/);
});
