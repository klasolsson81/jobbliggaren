import { describe, it, expect, vi } from "vitest";
import { render, screen, fireEvent } from "@testing-library/react";
import { ToggleRow } from "./toggle-row";

describe("ToggleRow (F6 Prompt 2)", () => {
  it("renderar label + switch-knapp med korrekt aria-checked", () => {
    render(
      <ToggleRow
        label="Veckosammanfattning via e-post"
        checked={true}
        onChange={() => {}}
      />,
    );
    expect(
      screen.getByText("Veckosammanfattning via e-post"),
    ).toBeInTheDocument();
    const sw = screen.getByRole("switch", {
      name: "Veckosammanfattning via e-post",
    });
    expect(sw).toHaveAttribute("aria-checked", "true");
  });

  it("klick togglar checked-state via onChange", () => {
    const onChange = vi.fn();
    render(
      <ToggleRow
        label="Notifikationer"
        checked={false}
        onChange={onChange}
      />,
    );
    fireEvent.click(screen.getByRole("switch", { name: "Notifikationer" }));
    expect(onChange).toHaveBeenCalledWith(true);
  });

  it("renderar description-text + aria-describedby när description ges", () => {
    render(
      <ToggleRow
        label="Notifikationer"
        description="Få mejl vid viktiga händelser"
        checked={false}
        onChange={() => {}}
      />,
    );
    const sw = screen.getByRole("switch");
    expect(sw).toHaveAttribute("aria-describedby");
    expect(
      screen.getByText("Få mejl vid viktiga händelser"),
    ).toBeInTheDocument();
  });

  it("disabled=true gör switchen otillgänglig och onChange triggas inte", () => {
    const onChange = vi.fn();
    render(
      <ToggleRow
        label="Notifikationer"
        checked={false}
        onChange={onChange}
        disabled
      />,
    );
    const sw = screen.getByRole("switch");
    expect(sw).toBeDisabled();
    fireEvent.click(sw);
    expect(onChange).not.toHaveBeenCalled();
  });

  // #2402 (as Segment's #2353): a pending switch stays focusable, is announced as unavailable and ignores input.
  it("pending: aria-disabled, never disabled, keeps focus and ignores a click and a key", () => {
    const onChange = vi.fn();
    render(<ToggleRow label="Visa notiser" checked={true} onChange={onChange} pending />);
    const sw = screen.getByRole("switch", { name: "Visa notiser" });
    sw.focus();

    fireEvent.click(sw);
    fireEvent.keyDown(sw, { key: " " });

    expect(sw).toHaveAttribute("aria-disabled", "true");
    expect(sw).not.toBeDisabled();
    expect(sw).toHaveFocus();
    expect(onChange).not.toHaveBeenCalled();
  });

  it("without pending carries no aria-disabled", () => {
    render(<ToggleRow label="Visa notiser" checked={true} onChange={() => {}} />);
    expect(screen.getByRole("switch")).not.toHaveAttribute("aria-disabled");
  });

  it("groupLabelId: the group's visible name is read before the label", () => {
    render(
      <div>
        <p id="group-title">Notiser om</p>
        <ToggleRow label="Matchningar" checked={false} onChange={() => {}} groupLabelId="group-title" />
      </div>,
    );
    expect(screen.getByRole("switch")).toHaveAccessibleName("Notiser om Matchningar");
  });
});
