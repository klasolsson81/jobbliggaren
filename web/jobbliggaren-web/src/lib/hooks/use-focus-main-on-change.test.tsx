import { afterEach, describe, expect, it, vi } from "vitest";
import { render } from "@testing-library/react";
import { useFocusMainOnChange } from "./use-focus-main-on-change";

function Probe({ value, scope }: { value: number; scope?: string }) {
  useFocusMainOnChange(value, scope);
  return null;
}

// The activator keeps focus after a client-side navigation: the input stands in for the pager link that was pressed.
function Page({ value, scope }: { value: number; scope?: string }) {
  return (
    <>
      <main id="main" tabIndex={-1}>
        <Probe value={value} scope={scope} />
      </main>
      <input aria-label="activator" />
    </>
  );
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe("useFocusMainOnChange (design-reviewer Blocker 1, PR #2180)", () => {
  it("leaves focus alone on the first render", () => {
    const { getByLabelText } = render(<Page value={5} />);

    expect(document.activeElement).toBe(document.body);
    getByLabelText("activator").focus();
    expect(document.activeElement).toBe(getByLabelText("activator"));
  });

  it("leaves focus alone when the key does not change", () => {
    const { rerender, getByLabelText } = render(<Page value={5} />);
    const activator = getByLabelText("activator");
    activator.focus();

    rerender(<Page value={5} />);

    expect(document.activeElement).toBe(activator);
  });

  it("moves focus to #main without scrolling when the key changes", () => {
    const { rerender, getByLabelText } = render(<Page value={5} />);
    getByLabelText("activator").focus();
    const main = document.getElementById("main")!;
    const focus = vi.spyOn(main, "focus");

    rerender(<Page value={6} />);

    expect(focus).toHaveBeenCalledWith({ preventScroll: true });
    expect(document.activeElement).toBe(main);
  });

  it("moves focus to #main when the key changes within the same scope", () => {
    const { rerender, getByLabelText } = render(<Page value={2} scope="/junior?distans=on" />);
    getByLabelText("activator").focus();

    rerender(<Page value={3} scope="/junior?distans=on" />);

    expect(document.activeElement).toBe(document.getElementById("main"));
  });

  // #2297: a filter on /junior sends the visitor from page 3 of one view to page 1 of another; the select they changed
  // keeps the focus (WCAG 3.2.2).
  it("leaves focus on the activator when the scope changes with the key", () => {
    const { rerender, getByLabelText } = render(<Page value={3} scope="/junior" />);
    const activator = getByLabelText("activator");
    activator.focus();

    rerender(<Page value={1} scope="/junior?distans=on" />);

    expect(document.activeElement).toBe(activator);
  });

  it("moves focus on the next page turn after a scope change", () => {
    const { rerender, getByLabelText } = render(<Page value={3} scope="/junior" />);
    getByLabelText("activator").focus();
    rerender(<Page value={1} scope="/junior?distans=on" />);

    rerender(<Page value={2} scope="/junior?distans=on" />);

    expect(document.activeElement).toBe(document.getElementById("main"));
  });
});
