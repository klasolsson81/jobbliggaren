import { describe, it, expect, vi } from "vitest";
import { render, screen } from "@testing-library/react";

// #2402: what reaches the notification bell is set in the bell itself, and the watch for new ads on Matchning. The
// e-mail page carries neither: no such switch, and no read of the bell's feed (it renders outside the shell's feed
// provider). It names where the watch is turned off, once.
vi.mock("@/lib/actions/me", () => ({
  updateMailChoicesAction: vi.fn(),
  updateDigestCadenceAction: vi.fn(),
}));

import { NotificationsSection } from "./notifications-section";

describe.each([
  ["a new account", false],
  ["everything on", true],
])("NotificationsSection — nothing of the bell's or the watch's, with %s", (_state, on) => {
  it("holds neither switch, and one link, to where the watch is turned off", () => {
    render(
      <NotificationsSection
        watchOn={on}
        topDirect={on}
        topInReport={on}
        strongInReport={on}
        goodInReport={on}
        follow={on}
        criterion={on}
        cadence="Weekly"
      />,
    );

    expect(screen.queryByRole("switch", { name: /notis i appen/, hidden: true })).not.toBeInTheDocument();
    expect(screen.queryByRole("switch", { name: "Bevaka nya annonser åt mig", hidden: true })).not.toBeInTheDocument();
    expect(screen.getAllByRole("link").map((link) => [link.textContent, link.getAttribute("href")])).toEqual([
      ["Matchning", "/mina-sidor"],
    ]);
  });
});
