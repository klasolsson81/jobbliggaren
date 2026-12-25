import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { SiteFooter } from "./site-footer";
import { FeedbackFooterButton } from "@/components/feedback/feedback-footer-button";
import { FeedbackSessionProvider } from "@/components/feedback/feedback-session";
import type { FeedbackPromptState } from "@/lib/dto/feedback";

// SiteHeader's LanguageSwitcher reads useRouter; next/link
// resolves navigation hooks too. Mock the navigation surface so the RSC footer
// renders in jsdom (mirrors landing-page.test.tsx).
const nav = vi.hoisted(() => ({ pathname: "/" }));
vi.mock("next/navigation", () => ({
  useRouter: () => ({ refresh: vi.fn(), push: vi.fn(), prefetch: vi.fn() }),
  usePathname: () => nav.pathname,
  useSearchParams: () => new URLSearchParams(),
}));

// setLocaleAction reaches next/headers cookies (server-only) — stub it.
vi.mock("@/i18n/set-locale-action", () => ({
  setLocaleAction: vi.fn().mockResolvedValue(undefined),
}));

// The global test provider renders with locale "sv", so labels are Swedish.
describe("SiteFooter (LP-3, #256; civic-IA #390 → #393)", () => {
  it("renders exactly one footer landmark", () => {
    render(<SiteFooter />);
    expect(screen.getAllByRole("contentinfo")).toHaveLength(1);
  });

  it("renders the four even navigation columns and NO Produkt column (#390/#393)", () => {
    render(<SiteFooter />);
    for (const name of [
      "Kom igång",
      "Stöd och guider",
      "Om Jobbliggaren",
      "Juridik",
    ]) {
      expect(screen.getByRole("navigation", { name })).toBeInTheDocument();
    }
    // The auth-gated product deep-links column was removed (#390).
    expect(screen.queryByRole("navigation", { name: "Produkt" })).toBeNull();
    expect(screen.queryByRole("link", { name: "Sök jobb" })).toBeNull();
    expect(screen.queryByText("Påminnelser")).toBeNull();
  });

  it("opens Kom igång with the two open pages, then the one auth door", () => {
    render(<SiteFooter />);
    const start = screen.getByRole("navigation", { name: "Kom igång" });
    const links = within(start).getAllByRole("link");

    expect(links.map((link) => link.textContent)).toEqual([
      "Lediga jobb",
      "Jobbmarknaden i siffror",
      "Logga in eller skapa konto",
    ]);
    expect(links[0]).toHaveAttribute("href", "/lediga-jobb");
    expect(links[1]).toHaveAttribute("href", "/insikter");
  });

  it("renders the single free line exactly once (K5)", () => {
    render(<SiteFooter />);
    expect(
      screen.getAllByText("Jobbliggaren är gratis att använda."),
    ).toHaveLength(1);
  });

  it("renders the copyright exactly once", () => {
    render(<SiteFooter />);
    expect(screen.getAllByText("© 2026 Jobbliggaren")).toHaveLength(1);
  });

  it("links live routes (no dead hrefs)", () => {
    render(<SiteFooter />);
    // One entry for both doors: `/logga-in` logs in and creates an account (ADR 0142).
    expect(
      screen.getByRole("link", { name: "Logga in eller skapa konto" }),
    ).toHaveAttribute("href", "/logga-in");
    // The pair it replaced named one URL twice. Either label coming back is that defect.
    expect(screen.queryByRole("link", { name: "Skapa konto" })).toBeNull();
    expect(screen.queryByRole("link", { name: "Logga in" })).toBeNull();
    // about.self resolves to the public /om page (link, distinct from the
    // identically-named column heading).
    expect(screen.getByRole("link", { name: "Om Jobbliggaren" })).toHaveAttribute(
      "href",
      "/om",
    );
  });

  it("promotes no guest entry point — the demo is out of MVP", () => {
    render(<SiteFooter />);
    // Bites on revert: the query resolves against rendered footer links, of
    // which this surface has many, so null here is a measurement and not an
    // artefact of the query never matching anything.
    expect(
      screen.queryByRole("link", { name: "Utforska som gäst" }),
    ).not.toBeInTheDocument();
  });

  it("renders no aria-disabled link spans — every footer content route is now live (#263)", () => {
    const { container } = render(<SiteFooter />);
    // /for-utvecklare flipped live in #263 — the last gated content route. The
    // null → aria-disabled-span mechanism is kept as forward-compat scaffolding
    // (CTO 2026-06-30) but no COLUMNS entry exercises it now, so the footer must
    // render zero aria-disabled spans.
    expect(container.querySelectorAll('span[aria-disabled="true"]')).toHaveLength(
      0,
    );
  });

  it("links the now-live Hjälpcenter hub in the support column (#262)", () => {
    render(<SiteFooter />);
    const supportNav = screen.getByRole("navigation", { name: "Stöd och guider" });
    const link = within(supportNav).getByRole("link", { name: "Hjälpcenter" });
    expect(link).toHaveAttribute("href", "/hjalpcenter");
  });

  it("links the now-live För utvecklare page in the about column (#263)", () => {
    render(<SiteFooter />);
    const aboutNav = screen.getByRole("navigation", { name: "Om Jobbliggaren" });
    const link = within(aboutNav).getByRole("link", { name: "För utvecklare" });
    expect(link).toHaveAttribute("href", "/for-utvecklare");
  });

  it("has no social block or 'Följ oss' (#393)", () => {
    render(<SiteFooter />);
    expect(screen.queryByText("Följ oss")).toBeNull();
    for (const name of ["LinkedIn", "Facebook", "YouTube", "Instagram"]) {
      expect(screen.queryByText(name)).toBeNull();
    }
  });

  it("groups legal/policy links in their own 'Juridik' column, once each (#393)", () => {
    render(<SiteFooter />);
    const legalNav = screen.getByRole("navigation", { name: "Juridik" });
    // Live policy links live ONLY in this column (a single home each — no dup).
    // Tillgänglighet flipped to a live route in #263, joining the column.
    const links: ReadonlyArray<readonly [string, string]> = [
      ["Användarvillkor", "/villkor"],
      ["Integritetspolicy", "/integritet"],
      ["Cookies", "/cookies"],
      ["Tillgänglighet", "/tillganglighet"],
    ];
    for (const [name, href] of links) {
      const all = screen.getAllByRole("link", { name });
      expect(all).toHaveLength(1);
      expect(all[0]).toHaveAttribute("href", href);
      expect(within(legalNav).getByRole("link", { name })).toBe(all[0]);
    }
  });

  it("carries NO language control — it moved to the header (#1476)", () => {
    // The footer is mounted on all six shells, so it was the switcher's home on
    // every surface. It is now on the surfaces whose users cannot reach
    // Mina sidor (senior-cto-advisor bind 2026-08-23), which is a header
    // question, not a footer one. Bites on revert: re-mounting it here puts a
    // second control on every public page.
    // Only the button query can bite: `role="group"` and `.jp-foot__lang` are both
    // deleted from src/, so asserting their absence would pass on an empty page.
    render(<SiteFooter />);
    expect(screen.queryByRole("button", { name: /Språk/i })).toBeNull();
  });
});

describe("SiteFooter — the feedback slot (#1979 PR3)", () => {
  beforeEach(() => {
    nav.pathname = "/";
  });

  const STATIC_SUPPORT_LINKS = [
    "Hjälpcenter",
    "Så fungerar matchningen",
    "Så granskar vi ditt CV",
    "Vanliga frågor",
    "Tips för jobbsökande",
  ];

  function supportItems() {
    const list = within(screen.getByRole("navigation", { name: "Stöd och guider" })).getByRole("list");
    return within(list).queryAllByRole("listitem");
  }

  function signedInFooter(state: FeedbackPromptState) {
    return (
      <FeedbackSessionProvider state={state} renderedVersion={null}>
        <SiteFooter feedbackSlot={<FeedbackFooterButton />} />
      </FeedbackSessionProvider>
    );
  }

  it("has no slot by default: the support column holds exactly its static links", () => {
    render(<SiteFooter />);
    const items = supportItems();
    expect(items).toHaveLength(STATIC_SUPPORT_LINKS.length);
    expect(items.map((item) => item.textContent)).toEqual(STATIC_SUPPORT_LINKS);
    expect(screen.queryByRole("button", { name: "Lämna feedback" })).toBeNull();
  });

  it("leaves no empty list item while feedback is closed", () => {
    nav.pathname = "/jobb";
    render(signedInFooter({ kind: "closed" }));
    const items = supportItems();
    expect(items).toHaveLength(STATIC_SUPPORT_LINKS.length);
    expect(items.every((item) => item.textContent !== "")).toBe(true);
  });

  it("renders the feedback button on a route without a page key too, since its feedback is general", () => {
    nav.pathname = "/cv/ny";
    render(signedInFooter({ kind: "open", answered: [] }));
    const items = supportItems();
    expect(items).toHaveLength(STATIC_SUPPORT_LINKS.length + 1);
    expect(within(items.at(-1)!).getByRole("button", { name: "Lämna feedback" })).toBeVisible();
  });

  it("renders the feedback button as the last item of the support column while feedback is open", () => {
    nav.pathname = "/jobb";
    render(signedInFooter({ kind: "open", answered: [] }));
    const items = supportItems();
    expect(items).toHaveLength(STATIC_SUPPORT_LINKS.length + 1);
    expect(within(items.at(-1)!).getByRole("button", { name: "Lämna feedback" })).toBeVisible();
    // Only the support column carries it.
    for (const name of ["Kom igång", "Om Jobbliggaren", "Juridik"]) {
      expect(within(screen.getByRole("navigation", { name })).queryByRole("button")).toBeNull();
    }
  });
});
