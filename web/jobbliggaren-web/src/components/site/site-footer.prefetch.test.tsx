import type { ReactNode } from "react";
import { describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { SiteFooter } from "./site-footer";

vi.mock("next/navigation", () => ({
  useRouter: () => ({ refresh: vi.fn(), push: vi.fn(), prefetch: vi.fn() }),
  usePathname: () => "/",
  useSearchParams: () => new URLSearchParams(),
}));
vi.mock("@/i18n/set-locale-action", () => ({ setLocaleAction: vi.fn().mockResolvedValue(undefined) }));

// The footer's links are next/link. jsdom never prefetches, so the prop itself is what is pinned: this stub writes the
// prefetch value it was given onto the anchor.
vi.mock("next/link", () => ({
  default: ({ href, prefetch, children, ...rest }: { href: string; prefetch?: boolean | null; children: ReactNode }) => (
    <a href={href} data-prefetch={prefetch === undefined ? "default" : String(prefetch)} {...rest}>
      {children}
    </a>
  ),
}));

describe("SiteFooter prefetch (ADR 0176 F10, F15)", () => {
  it.each([
    ["Lediga jobb", "/lediga-jobb"],
    ["Jobbmarknaden i siffror", "/insikter"],
  ])("links %s, read per request, with a plain anchor: a document load that never prefetches", (name, href) => {
    render(<SiteFooter />);

    const link = screen.getByRole("link", { name });
    expect(link).toHaveAttribute("href", href);
    expect(link).not.toHaveAttribute("data-prefetch");
  });

  it("leaves every other footer link on Next's default", () => {
    render(<SiteFooter />);

    const plain = ["/lediga-jobb", "/insikter"];
    for (const link of screen.getAllByRole("link").filter((l) => !plain.includes(l.getAttribute("href") ?? ""))) {
      expect(link).toHaveAttribute("data-prefetch", "default");
    }
  });
});
