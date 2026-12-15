import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

// #2402: what reaches the notification bell is set in the bell itself. The e-mail page carries none of it: no bell
// switch, no Branschbevakningar group, no read of the bell's feed (it renders outside the shell's feed provider), and,
// with the matching consent off, nothing about matching at all (security V45). With the consent on, its group holds the
// match mails and one passive line naming where matching is turned off, with no consent word and no button.

const { mailMock, consentMock, topMock, summaryMock, followConsentMock, cadenceMock } = vi.hoisted(() => ({
  mailMock: vi.fn(),
  consentMock: vi.fn(),
  topMock: vi.fn(),
  summaryMock: vi.fn(),
  followConsentMock: vi.fn(),
  cadenceMock: vi.fn(),
}));
vi.mock("@/lib/actions/me", () => ({
  updateNotificationMailAction: mailMock,
  updateNotificationConsentAction: consentMock,
  updateTopMatchMailAction: topMock,
  updateMatchSummaryMailAction: summaryMock,
  updateFollowedCompanyNotificationConsentAction: followConsentMock,
  updateDigestCadenceAction: cadenceMock,
}));

import { NotificationsSection } from "./notifications-section";

const MAIL = "Få e-postnotiser";
const TOP = "Toppmatchningar via e-post";
const SUMMARY = "Sammanfattning via e-post";
const WHERE = "Du stänger av matchningen under Matchning.";

/** The line names Matchning as a link inside its sentence, so it is found by its whole text. */
function whereLine(group: HTMLElement): HTMLElement {
  return within(group).getByText((_content, element) => element?.tagName === "P" && element.textContent === WHERE);
}

function renderSection({ mail = true, match = false }: { mail?: boolean; match?: boolean } = {}) {
  return render(
    <NotificationsSection
      initialMailEnabled={mail}
      matchConsent={match}
      initialTopMatchEnabled
      initialSummaryEnabled
      initialFollowEnabled
      initialCadence="Weekly"
    />,
  );
}

beforeEach(() => {
  for (const mock of [mailMock, consentMock, topMock, summaryMock, followConsentMock, cadenceMock]) {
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
  ])("renders outside the feed provider with no bell switch and no Branschbevakningar (mail %s, match %s)", (mail, match) => {
    renderSection({ mail, match });

    expect(screen.queryByRole("switch", { name: /notis i appen/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Branschbevakningar" })).not.toBeInTheDocument();
    expect(screen.queryByText("Branschbevakningar")).not.toBeInTheDocument();
  });
});

describe("NotificationsSection — the matching consent decides what renders about matching (V45)", () => {
  it.each([true, false])("with the consent off, nothing about matching renders (mail %s)", (mail) => {
    const { container } = renderSection({ mail, match: false });

    expect(screen.queryByRole("region", { name: "Matchningar" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link")).not.toBeInTheDocument();
    expect(container).not.toHaveTextContent(/matchning/i);
  });

  it.each([true, false])("with the consent on, the group names where matching is turned off (mail %s)", (mail) => {
    renderSection({ mail, match: true });

    const group = screen.getByRole("region", { name: "Matchningar" });
    expect(whereLine(group)).toBeVisible();
    expect(within(group).getByRole("link", { name: "Matchning" })).toHaveAttribute("href", "/mina-sidor");
    expect(within(group).queryByRole("button")).not.toBeInTheDocument();
    expect(group).not.toHaveTextContent(/samtyck/i);
  });

  it("with the consent on and e-mail on, the group holds the two match mails before the line", () => {
    renderSection({ mail: true, match: true });

    const group = screen.getByRole("region", { name: "Matchningar" });
    const switches = within(group).getAllByRole("switch");
    expect(switches.map((s) => s.getAttribute("aria-labelledby") !== null)).toEqual([true, true]);
    expect(within(group).getByRole("switch", { name: TOP })).toBeInTheDocument();
    expect(within(group).getByRole("switch", { name: SUMMARY })).toBeInTheDocument();
    const line = whereLine(group);
    expect(switches[1]!.compareDocumentPosition(line) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it("turning e-mail off keeps the line and hides the match mails", async () => {
    const user = userEvent.setup();
    renderSection({ mail: true, match: true });

    await user.click(screen.getByRole("switch", { name: MAIL }));

    await waitFor(() => expect(mailMock).toHaveBeenCalledWith({ enabled: false }));
    const group = screen.getByRole("region", { name: "Matchningar" });
    expect(within(group).queryByRole("switch")).not.toBeInTheDocument();
    expect(whereLine(group)).toBeVisible();
    expect(consentMock).not.toHaveBeenCalled();
  });
});
