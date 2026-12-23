import { beforeEach, describe, expect, it, vi } from "vitest";
import { act, fireEvent, render, screen } from "@testing-library/react";
import type { ActionResult } from "@/lib/actions/_action-result";

// Row 7 on Matchning (#2402, security V46): its own group, its own heading and its own write, which sends the consent
// alone and nothing of the match profile.

const { consent } = vi.hoisted(() => ({ consent: vi.fn() }));
vi.mock("@/lib/actions/me", () => ({ updateNotificationConsentAction: consent }));
import { MatchConsentCard } from "./match-consent-card";

const LABEL = "Bevaka nya annonser åt mig";
const TITLE = "Bevakning av nya annonser";

beforeEach(() => {
  consent.mockReset();
  consent.mockResolvedValue({ success: true });
});

function held() {
  let settle!: (result: ActionResult) => void;
  const promise = new Promise<ActionResult>((resolve) => {
    settle = resolve;
  });
  return { promise, settle };
}

describe("MatchConsentCard (#2402)", () => {
  it.each([true, false])("shows the saved value %s under its own heading", (enabled) => {
    render(<MatchConsentCard initialEnabled={enabled} />);

    const region = screen.getByRole("region", { name: TITLE });
    expect(screen.getByRole("heading", { level: 2, name: TITLE })).toBeInTheDocument();
    const toggle = screen.getByRole("switch", { name: LABEL });
    expect(region).toContainElement(toggle);
    expect(toggle).toHaveAttribute("aria-checked", String(enabled));
    expect(toggle).toBeEnabled();
  });

  it.each([true, false])("sends exactly {enabled: %s} through its own write", async (next) => {
    render(<MatchConsentCard initialEnabled={!next} />);

    await act(async () => {
      fireEvent.click(screen.getByRole("switch", { name: LABEL }));
    });

    expect(consent).toHaveBeenCalledExactlyOnceWith({ enabled: next });
    expect(screen.getByRole("switch", { name: LABEL })).toHaveAttribute("aria-checked", String(next));
  });

  // A pending switch stays focusable and ignores input (#2413, design Minor 12).
  it("is busy only while its own write is pending, and stays focusable", async () => {
    const save = held();
    consent.mockReturnValue(save.promise);
    render(<MatchConsentCard initialEnabled={false} />);
    const toggle = screen.getByRole("switch", { name: LABEL });

    await act(async () => {
      fireEvent.click(toggle);
    });
    expect(toggle).toHaveAttribute("aria-disabled", "true");
    expect(toggle).toBeEnabled();
    await act(async () => {
      fireEvent.click(toggle);
    });
    expect(consent).toHaveBeenCalledTimes(1);
    expect(toggle).toHaveAttribute("aria-checked", "true");

    await act(async () => save.settle({ success: true }));
    expect(toggle).not.toHaveAttribute("aria-disabled");
    expect(toggle).toHaveAttribute("aria-checked", "true");
  });

  it("puts a refused value back and names the refusal on the switch", async () => {
    consent.mockResolvedValue({ success: false, error: "Det gick inte att spara. Försök igen." });
    render(<MatchConsentCard initialEnabled={true} />);

    await act(async () => {
      fireEvent.click(screen.getByRole("switch", { name: LABEL }));
    });

    const toggle = screen.getByRole("switch", { name: LABEL });
    expect(toggle).toHaveAttribute("aria-checked", "true");
    expect(toggle).toHaveAccessibleDescription(expect.stringContaining("Det gick inte att spara. Försök igen."));
  });
});
