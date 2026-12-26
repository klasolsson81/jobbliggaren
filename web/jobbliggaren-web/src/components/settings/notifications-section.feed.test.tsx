import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

// #2402: what reaches the notification bell is set in the bell itself. The e-mail page carries none of it: no bell
// switch, no read of the bell's feed (it renders outside the shell's feed provider).
// #2413: the match mails' group, with its one passive line naming where matching is turned off, renders only while
// the e-mail consent and the matching consent are both on. Otherwise the only words about matching on the page are
// the e-mail consent's own bound text (security V45, design Major 6).

const { mailMock, consentMock, topMock, summaryMock, followConsentMock, criterionConsentMock, goodMock, topInReportMock, cadenceMock } = vi.hoisted(() => ({
  mailMock: vi.fn(),
  consentMock: vi.fn(),
  topMock: vi.fn(),
  summaryMock: vi.fn(),
  followConsentMock: vi.fn(),
  criterionConsentMock: vi.fn(),
  goodMock: vi.fn(),
  topInReportMock: vi.fn(),
  cadenceMock: vi.fn(),
}));
vi.mock("@/lib/actions/me", () => ({
  updateNotificationMailConsentAction: mailMock,
  updateNotificationConsentAction: consentMock,
  updateTopMatchMailAction: topMock,
  updateMatchSummaryMailAction: summaryMock,
  updateGoodMatchReportMailAction: goodMock,
  updateTopMatchReportMailAction: topInReportMock,
  updateFollowedCompanyNotificationConsentAction: followConsentMock,
  updateCriterionAdMailConsentAction: criterionConsentMock,
  updateDigestCadenceAction: cadenceMock,
}));

import { NotificationsSection } from "./notifications-section";

const MAIL = "Få e-postnotiser";
const TOP = "Toppmatchningar direkt";
const WHERE = "Du stänger av bevakningen av nya annonser under Matchning.";

/** The line names Matchning as a link inside its sentence, so it is found by its whole text. */
function maybeWhereLine(): HTMLElement | null {
  return screen.queryByText((_content, element) => element?.tagName === "P" && element.textContent === WHERE);
}

/** The e-mail consent's description: the one element on the page whose own text may speak of matching. */
function mailConsentDescription(): HTMLElement {
  const id = screen.getByRole("switch", { name: MAIL }).getAttribute("aria-describedby")?.split(" ")[0];
  const element = id === undefined ? null : document.getElementById(id);
  if (element === null) throw new Error("The e-mail consent has no description.");
  return element;
}

function renderSection({ mail = true, match = false }: { mail?: boolean; match?: boolean } = {}) {
  return render(
    <NotificationsSection
      initialMailConsentEnabled={mail}
      matchConsent={match}
      initialTopMatchEnabled
      initialReportEnabled
      initialStrongInReportEnabled
      initialTopInReportEnabled={false}
      initialGoodInReportEnabled={false}
      initialFollowEnabled
      initialCriterionEnabled
      initialCadence="Weekly"
    />,
  );
}

beforeEach(() => {
  for (const mock of [mailMock, consentMock, topMock, summaryMock, followConsentMock, criterionConsentMock, goodMock, topInReportMock, cadenceMock]) {
    mock.mockReset();
    mock.mockResolvedValue({ success: true });
  }
});

describe("NotificationsSection — nothing of the bell's (#2402)", () => {
  it.each([
    [true, true],
    [true, false],
    [false, true],
    [false, false],
  ])("renders outside the feed provider with no bell switch (mail %s, match %s)", (mail, match) => {
    renderSection({ mail, match });

    expect(screen.queryByRole("switch", { name: /notis i appen/ })).not.toBeInTheDocument();
  });
});

describe("NotificationsSection — what the page says about matching", () => {
  it.each([
    [true, false],
    [false, false],
    [false, true],
  ])("with e-mail %s and matching %s, only the e-mail consent's text speaks of matching", (mail, match) => {
    renderSection({ mail, match });

    expect(screen.queryByRole("switch", { name: TOP })).not.toBeInTheDocument();
    expect(maybeWhereLine()).not.toBeInTheDocument();
    expect(screen.queryByRole("link")).not.toBeInTheDocument();
    expect(screen.queryAllByText(/matchning/i)).toEqual([mailConsentDescription()]);
  });

  it("with e-mail and matching on, the line under the e-mail consent names where matching is turned off", () => {
    renderSection({ mail: true, match: true });

    const line = maybeWhereLine();
    expect(line).toBeVisible();
    expect(within(line!).getByRole("link", { name: "Matchning" })).toHaveAttribute("href", "/mina-sidor");
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    expect(screen.getByRole("switch", { name: "Bra matchningar" })).toHaveAccessibleDescription(/^Vi mejlar dig/);
    expect(screen.getByRole("switch", { name: "Starka matchningar" })).not.toHaveAccessibleDescription(/samtyck/i);
  });

  it("turning e-mail off takes the match mails away, line included, and writes nothing of matching", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, match: true });

    await user.click(screen.getByRole("switch", { name: MAIL }));

    await waitFor(() => expect(mailMock).toHaveBeenCalledWith({ enabled: false, textVersion: "2" }));
    expect(screen.queryByRole("switch", { name: TOP })).not.toBeInTheDocument();
    expect(maybeWhereLine()).not.toBeInTheDocument();
    expect(consentMock).not.toHaveBeenCalled();
  });
});
