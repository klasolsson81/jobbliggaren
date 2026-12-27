import { describe, expect, it, vi } from "vitest";
import { NextIntlClientProvider } from "next-intl";
import { render, screen } from "@testing-library/react/pure";
import sv from "../../../messages/sv";
import en from "../../../messages/en";

// The E-postnotiser card under the given catalogue: its Server Actions never run here.
vi.mock("@/lib/actions/me", () => ({
  updateNotificationMailConsentAction: vi.fn(),
  updateTopMatchMailAction: vi.fn(),
  updateMatchSummaryMailAction: vi.fn(),
  updateGoodMatchReportMailAction: vi.fn(),
  updateTopMatchReportMailAction: vi.fn(),
  updateFollowedCompanyNotificationConsentAction: vi.fn(),
  updateCriterionAdMailConsentAction: vi.fn(),
  updateDigestCadenceAction: vi.fn(),
}));

import { NotificationsSection } from "@/components/settings/notifications-section";

function renderEmailCard(locale: "sv" | "en", messages: typeof sv, mailConsent: boolean) {
  render(
    <NextIntlClientProvider locale={locale} messages={messages} timeZone="Europe/Stockholm">
      <NotificationsSection
        initialMailConsentEnabled={mailConsent}
        matchConsent
        initialTopMatchEnabled
        initialReportEnabled
        initialStrongInReportEnabled
        initialTopInReportEnabled
        initialGoodInReportEnabled
        initialFollowEnabled
        initialCriterionEnabled
        initialCadence="Weekly"
      />
    </NextIntlClientProvider>,
  );
}

// #2413 (security E8, design Blocker 2): the e-mail consent's switch on E-postnotiser is described by
// `settings.notificationMailConsent.toggleDescription`, whole, on and off. legally-bound-copy.test.ts pins that
// key to the signed text; this file pins that the page renders the key.
describe("the e-mail consent's bound text on E-postnotiser (ADR 0144 Decision 4)", () => {
  it.each([
    ["sv", true],
    ["sv", false],
    ["en", true],
    ["en", false],
  ] as const)("%s: the key describes the consent's switch (consent %s)", (locale, mailConsent) => {
    const messages = { sv, en }[locale];
    renderEmailCard(locale, messages, mailConsent);

    const consent = messages.settings.notificationMailConsent;
    expect(screen.getByRole("switch", { name: consent.toggleLabel })).toHaveAccessibleDescription(
      consent.toggleDescription,
    );
  });

  // #1665, rows 23 and 24.
  it.each(["sv", "en"] as const)("%s: the good and the top matches' switches carry their own bound texts", (locale) => {
    const messages = { sv, en }[locale];
    renderEmailCard(locale, messages, true);

    const bound = messages.settings.backgroundMatch;
    expect(screen.getByRole("switch", { name: bound.goodInReportLabel })).toHaveAccessibleDescription(
      bound.goodInReportDescription,
    );
    expect(screen.getByRole("switch", { name: bound.topInReportLabel })).toHaveAccessibleDescription(
      bound.topInReportDescription,
    );
  });

  it("reads the text from that key and no other", () => {
    const marked = structuredClone(sv);
    marked.settings.notificationMailConsent.toggleDescription = "MARKER";
    renderEmailCard("sv", marked, false);

    expect(
      screen.getByRole("switch", { name: sv.settings.notificationMailConsent.toggleLabel }),
    ).toHaveAccessibleDescription("MARKER");
  });
});
