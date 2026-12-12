import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import { EXTERNAL_PROVIDER_KEYS } from "@/lib/auth/external-login";
import { ProviderButtons } from "./provider-buttons";

const MARK_SRC = "/provider-marks/google-g-light-square-4x.png";
const GITHUB_MARK_SRC = "/provider-marks/github-invertocat-black.png";

const markOf = (row: HTMLElement): HTMLImageElement | null => row.querySelector("img");

/** The rows that start a login: each a submit button. */
const activeRows = (): HTMLButtonElement[] =>
  screen.getAllByRole<HTMLButtonElement>("button").filter((button) => button.type === "submit");

/** The rows that do nothing. */
const inactiveRows = (): HTMLElement[] =>
  screen.queryAllByRole("button").filter((button) => button.getAttribute("aria-disabled") === "true");

/** Where pressing the row sends the browser, and how. */
const startOf = (row: HTMLElement) => {
  const form = row.closest("form");
  return form === null ? null : { action: form.getAttribute("action"), method: form.getAttribute("method") };
};

describe("ProviderButtons with Google active", () => {
  it("makes the Google row a form that posts to its start, the rest staying inactive, in reach order", () => {
    render(<ProviderButtons active={["google"]} />);

    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Fortsätt med Google",
      "Fortsätt med LinkedInKommer snart",
      "Fortsätt med GitHubKommer snart",
    ]);
    const google = screen.getByRole("button", { name: "Fortsätt med Google" });
    expect(google).toHaveAttribute("type", "submit");
    expect(startOf(google)).toEqual({ action: "/api/auth/oauth/google/start", method: "post" });
    expect(google).toHaveAttribute("data-variant", "outline");
    expect(google).not.toHaveAttribute("aria-disabled");
    expect(activeRows()).toEqual([google]);
    expect(inactiveRows()).toHaveLength(2);
    for (const row of inactiveRows()) {
      expect(row).toHaveAttribute("type", "button");
      expect(row.closest("form")).toBeNull();
    }
  });

  // #2397: a link is followed by whatever reads the page, and a followed start spends every visitor's budget.
  it("renders no link at all, to the start or anywhere else", () => {
    const { container } = render(<ProviderButtons active={EXTERNAL_PROVIDER_KEYS} next="/cv" />);

    expect(screen.queryAllByRole("link")).toEqual([]);
    expect(container.querySelectorAll("a, [href]")).toHaveLength(0);
  });

  it("carries next in the form's body, and never in the address", () => {
    const { container } = render(<ProviderButtons active={["google"]} next="/ansokningar?filter=a&b" />);

    const form = container.querySelector("form")!;
    expect(form).toHaveAttribute("action", "/api/auth/oauth/google/start");
    const fields = [...form.querySelectorAll("input")];
    expect(fields.map((field) => [field.type, field.name, field.value])).toEqual([
      ["hidden", "next", "/ansokningar?filter=a&b"],
    ]);
  });

  it.each([
    ["at the longest path the start keeps", 512, 1],
    ["one character past it", 513, 0],
  ])("sends next only while the start would keep it (%s)", (_, length, fields) => {
    const { container } = render(<ProviderButtons active={["google"]} next={`/${"a".repeat(length - 1)}`} />);

    expect(container.querySelectorAll('form input[name="next"]')).toHaveLength(fields);
  });

  it("sends no next field when the page was given none", () => {
    const { container } = render(<ProviderButtons active={["google"]} />);

    expect(container.querySelectorAll("form input")).toHaveLength(0);
  });

  it("draws the provider's own mark on the active row only, hidden from the accessibility tree", () => {
    const { container } = render(<ProviderButtons active={["google"]} />);

    const marks = container.querySelectorAll("img");
    expect(marks).toHaveLength(1);
    const mark = marks[0]!;
    expect(mark).toHaveAttribute("src", MARK_SRC);
    expect(mark).toHaveAttribute("alt", "");
    expect(mark.closest("[aria-hidden='true']")).not.toBeNull();
    expect(screen.queryByRole("img")).toBeNull();
    expect(container.querySelector("svg")).toBeNull();
  });
});

// `active` is the api's providers list: `RegisteredProviders.Keys`, in `ExternalProviderKey.Known` order
// (google, linkedin, github).
describe("ProviderButtons with GitHub active", () => {
  it("makes the GitHub row a form to its start with its own mark, Google and LinkedIn staying inactive", () => {
    const { container } = render(<ProviderButtons active={["github"]} />);

    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Fortsätt med GoogleKommer snart",
      "Fortsätt med LinkedInKommer snart",
      "Fortsätt med GitHub",
    ]);
    const github = screen.getByRole("button", { name: "Fortsätt med GitHub" });
    expect(startOf(github)).toEqual({ action: "/api/auth/oauth/github/start", method: "post" });
    expect(inactiveRows()).toHaveLength(2);
    const marks = container.querySelectorAll("img");
    expect(marks).toHaveLength(1);
    expect(markOf(github)).toHaveAttribute("src", GITHUB_MARK_SRC);
    expect(markOf(github)).toHaveAttribute("alt", "");
    expect(markOf(github)!.closest("[aria-hidden='true']")).not.toBeNull();
  });

  // jsdom lays nothing out: the rendered geometry is measured in a browser (DoD 4), and this pins what
  // the browser is handed.
  it("fits GitHub's frameless mark whole in the 20x20 slot, where Google's 40x40 overflows it by layout", () => {
    render(<ProviderButtons active={["google", "github"]} />);

    const google = markOf(screen.getByRole("button", { name: "Fortsätt med Google" }))!;
    const github = markOf(screen.getByRole("button", { name: "Fortsätt med GitHub" }))!;
    expect(google).toHaveAttribute("width", "40");
    expect(google).toHaveAttribute("height", "40");
    expect(google).toHaveAttribute("class", "absolute -top-2.5 -left-2.5 h-10 w-10 max-w-none");
    expect(github).toHaveAttribute("width", "20");
    expect(github).toHaveAttribute("height", "20");
    expect(github).toHaveAttribute("class", "size-5 object-contain");
    for (const mark of [google, github]) {
      expect(mark.parentElement).toHaveAttribute("class", "relative size-5 shrink-0 overflow-hidden");
    }
  });
});

describe("ProviderButtons with Google and GitHub active", () => {
  it("posts each row to its own start, each with its own mark, in the page's order", () => {
    render(<ProviderButtons active={["google", "github"]} />);

    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Fortsätt med Google",
      "Fortsätt med LinkedInKommer snart",
      "Fortsätt med GitHub",
    ]);
    expect(activeRows().map((row) => [row.textContent, startOf(row)?.action, markOf(row)?.getAttribute("src")])).toEqual([
      ["Fortsätt med Google", "/api/auth/oauth/google/start", MARK_SRC],
      ["Fortsätt med GitHub", "/api/auth/oauth/github/start", GITHUB_MARK_SRC],
    ]);
  });

  // Declared unreachable: the api lists its keys in `ExternalProviderKey.Known` order, which is the page's
  // order. Only that the page keeps its own order is asserted.
  it("keeps the page's order when the api lists the providers in another", () => {
    render(<ProviderButtons active={["github", "google"]} />);

    expect(activeRows().map((row) => row.textContent)).toEqual(["Fortsätt med Google", "Fortsätt med GitHub"]);
  });

  // #1746: the persistence line left /logga-in (ADR 0142 Amendment (19)), so no row points at it.
  it("describes neither row, and gives each a form of its own", () => {
    render(<ProviderButtons active={["google", "github"]} />);

    const rows = activeRows();
    expect(rows).toHaveLength(2);
    for (const row of rows) expect(row).not.toHaveAttribute("aria-describedby");
    expect(new Set(rows.map((row) => row.closest("form"))).size).toBe(2);
    for (const row of rows) expect(row.closest("form")!.querySelectorAll("button")).toHaveLength(1);
  });

  // Klas's note on the rows (#1746). jsdom lays nothing out, so the geometry is measured rendered (DoD 4).
  it("gives every active row one shape and every inactive row another, the mark before the text", () => {
    const { unmount } = render(<ProviderButtons active={["google", "github"]} />);

    const rows = activeRows();
    expect(new Set(rows.map((row) => row.className)).size).toBe(1);
    expect(rows[0]!.className).toContain("justify-center");
    for (const row of rows) {
      expect(row.firstElementChild).toHaveAttribute("aria-hidden", "true");
      expect(row.lastElementChild).toHaveTextContent(/^Fortsätt med /);
    }
    unmount();

    render(<ProviderButtons />);
    const inactive = inactiveRows();
    expect(inactive).toHaveLength(3);
    expect(new Set(inactive.map((button) => button.className)).size).toBe(1);
    expect(inactive[0]!.className).toContain("justify-between");
  });
});

// DESIGN.md §3 (#1746): LinkedIn's rules admit no mark for sign-in, so its row draws none.
describe("ProviderButtons with LinkedIn active", () => {
  it("makes the LinkedIn row a form to its start with no mark, Google and GitHub staying inactive", () => {
    const { container } = render(<ProviderButtons active={["linkedin"]} />);

    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Fortsätt med GoogleKommer snart",
      "Fortsätt med LinkedIn",
      "Fortsätt med GitHubKommer snart",
    ]);
    const linkedin = screen.getByRole("button", { name: "Fortsätt med LinkedIn" });
    expect(startOf(linkedin)).toEqual({ action: "/api/auth/oauth/linkedin/start", method: "post" });
    expect(linkedin.querySelector("[aria-hidden='true']")).toBeNull();
    expect(container.querySelectorAll("img")).toHaveLength(0);
  });
});

describe("ProviderButtons with all three active", () => {
  it("posts each row to its own start in one shape, Google's and GitHub's with their marks", () => {
    render(<ProviderButtons active={EXTERNAL_PROVIDER_KEYS} />);

    const rows = activeRows();
    expect(rows.map((row) => [row.textContent, startOf(row)?.action, markOf(row)?.getAttribute("src") ?? null])).toEqual([
      ["Fortsätt med Google", "/api/auth/oauth/google/start", MARK_SRC],
      ["Fortsätt med LinkedIn", "/api/auth/oauth/linkedin/start", null],
      ["Fortsätt med GitHub", "/api/auth/oauth/github/start", GITHUB_MARK_SRC],
    ]);
    expect(new Set(rows.map((row) => row.className)).size).toBe(1);
    expect(inactiveRows()).toHaveLength(0);
  });

  // test-writer Minor 6: the rows are listed in the key mirror's order, so a reordered `Known` reorders the page.
  it("lists the rows in the order of the key mirror", () => {
    render(<ProviderButtons active={EXTERNAL_PROVIDER_KEYS} />);

    expect(activeRows().map((row) => startOf(row)?.action)).toEqual(
      EXTERNAL_PROVIDER_KEYS.map((key) => `/api/auth/oauth/${key}/start`)
    );
  });

  // Declared unreachable, as above.
  it("keeps the page's order when the api lists the three in another", () => {
    render(<ProviderButtons active={["github", "linkedin", "google"]} />);

    expect(activeRows().map((row) => row.textContent)).toEqual([
      "Fortsätt med Google",
      "Fortsätt med LinkedIn",
      "Fortsätt med GitHub",
    ]);
  });
});
