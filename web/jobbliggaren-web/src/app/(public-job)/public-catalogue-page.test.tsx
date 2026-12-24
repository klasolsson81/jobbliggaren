import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { createFormatter, createTranslator } from "next-intl";
import sv from "../../../messages/sv";
import type { PublicJobAdCatalogueResult } from "@/lib/api/public-job-ad-catalogue";

vi.mock("next-intl/server", () => ({
  getTranslations: async (namespace?: string) =>
    createTranslator({ locale: "sv", messages: sv as never, namespace: namespace as never }),
  getFormatter: async () => createFormatter({ locale: "sv", timeZone: "Europe/Stockholm" }),
  getLocale: async () => "sv",
}));

// The pager is next/link; the stub marks every anchor it renders, so a row anchor without the mark is a plain <a>.
vi.mock("next/link", () => ({
  default: ({ href, prefetch, children, ...rest }: { href: string; prefetch?: boolean | null; children: ReactNode }) => (
    <a href={href} data-next-link="" data-prefetch={String(prefetch)} {...rest}>
      {children}
    </a>
  ),
}));

// The form's island navigates with the router; the page's own notFound and permanentRedirect stay real.
// One object, as Next gives: the island's effects depend on it.
const router = vi.hoisted(() => ({ push: vi.fn(), replace: vi.fn() }));
vi.mock("next/navigation", async (importOriginal) => ({
  ...(await importOriginal<typeof import("next/navigation")>()),
  useRouter: () => router,
}));

const getPublicJobAdCatalogue = vi.fn<(query: PublicCatalogueQuery) => Promise<PublicJobAdCatalogueResult>>();
vi.mock("@/lib/api/public-job-ad-catalogue", () => ({
  getPublicJobAdCatalogue: (query: PublicCatalogueQuery) => getPublicJobAdCatalogue(query),
}));

import type { PublicJobAdOptions } from "@/lib/dto/public-job-ad-options";
import { FILTER_AXES } from "@/lib/job-ads/job-ad-url-contract";
import { WHOLE_CATALOGUE, type PublicCatalogueQuery } from "@/lib/job-ads/public-catalogue-url";
import PublicCataloguePage, { generateMetadata } from "./lediga-jobb/page";
import PublicCatalogueNotFound from "./lediga-jobb/not-found";
import { notFoundMetadata } from "@/lib/metadata/not-found-title";
import { absoluteUrl } from "@/lib/site-url";

const LABEL = sv.landing.common.catalogueLink;
const SENTINEL_COMPANY = "Sentinel Namnsson Enskild Firma";

const row = (n: number, overrides: Partial<Record<string, string | null>> = {}) => ({
  id: `0b0b0b0b-1111-4222-8333-${String(n).padStart(12, "0")}`,
  title: `Sjuksköterska ${n}`,
  companyName: n === 1 ? SENTINEL_COMPANY : "Region Exempel",
  municipalityName: "Umeå",
  regionName: "Västerbottens län",
  publishedAt: "2026-10-01T08:00:00Z",
  expiresAt: "2026-10-31T22:59:59Z",
  ...overrides,
});

const GBG = "PVZL_BQT_XtL";
const VG = "zdoY_6u5_Krt";
const SJUKSKOTERSKA = "Z8ci_bBE_tmx";
const TILLSVIDARE = "kpPX_CNN_gDU";
const HELTID = "6YE1_gAC_R2G";

const OPTIONS: PublicJobAdOptions = {
  // The API's order is not the page's: the form sorts each axis by name.
  municipalities: [
    { conceptId: "QiGt_Q2q_oGq", name: "Umeå", count: 7 },
    { conceptId: GBG, name: "Göteborg", count: 1234 },
    { conceptId: "AvNB_uwa_6n6", name: "Stockholm", count: 0 },
  ],
  regions: [{ conceptId: VG, name: "Västra Götalands län", count: 2345 }],
  occupationGroups: [{ conceptId: SJUKSKOTERSKA, name: "Grundutbildade sjuksköterskor", count: 90 }],
  employmentTypes: [{ conceptId: TILLSVIDARE, name: "Tillsvidareanställning", count: 40 }],
  worktimeExtents: [{ conceptId: HELTID, name: "Heltid", count: 55 }],
  remote: 4,
};

const pageOf = (items: ReturnType<typeof row>[], totalCount: number, page = 1, options = OPTIONS) => ({
  kind: "ok" as const,
  page: { rows: { items, totalCount, page, pageSize: 20, totalPages: Math.ceil(totalCount / 20) }, options },
});

const filteredBy = (params: Record<string, string | string[]>) => ({ searchParams: Promise.resolve(params) });
const props = (sida?: string | string[]) => filteredBy(sida === undefined ? {} : { sida });
const query = (changes: Partial<PublicCatalogueQuery> = {}): PublicCatalogueQuery => ({ ...WHOLE_CATALOGUE, ...changes });

const EVERY_FILTER = {
  occupationGroup: SJUKSKOTERSKA,
  region: VG,
  municipality: GBG,
  employmentType: TILLSVIDARE,
  worktimeExtent: HELTID,
  distans: "on",
};
const EVERY_FILTER_HREF =
  `/lediga-jobb?occupationGroup=${SJUKSKOTERSKA}&region=${VG}&municipality=${GBG}&employmentType=${TILLSVIDARE}` +
  `&worktimeExtent=${HELTID}&distans=on`;
/** jsdom fires no toggle event of its own for `open`. */
const openDisclosure = (details: HTMLDetailsElement) => {
  details.open = true;
  fireEvent(details, new Event("toggle"));
};
const optionsIn = (label: string) =>
  [...screen.getByLabelText<HTMLSelectElement>(label).options].map((o) => [o.value, o.textContent]);

beforeEach(() => {
  getPublicJobAdCatalogue.mockReset();
  router.push.mockReset();
  router.replace.mockReset();
});

describe("the public catalogue page", () => {
  it("names itself with the one label the header and footer use, and leads with the source", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1), row(2)], 41));
    render(await PublicCataloguePage(props()));

    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(LABEL);
    expect(screen.getByText(sv.publicjob.catalogue.lede)).toBeInTheDocument();
  });

  it("links to the junior IT list in one plain sentence under the band, outside the nosnippet block, on every page", async () => {
    for (const sida of [undefined, "7"]) {
      getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1), row(2)], 141, sida === undefined ? 1 : 7));
      const { unmount } = render(await PublicCataloguePage(props(sida)));

      const link = screen.getByRole("link", { name: "juniora IT-jobb" });
      expect(link).toHaveAttribute("href", "/junior");
      expect(link).not.toHaveAttribute("data-next-link");
      expect(link.closest("p")?.textContent).toBe("Är du ny inom IT? Se juniora IT-jobb.");
      expect(link.closest(".jp-pagehero")).toBeNull();
      expect(link.closest("[data-nosnippet]")).toBeNull();
      unmount();
    }
  });

  it("leaves the link out of the empty state", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([], 0));
    render(await PublicCataloguePage(props()));

    expect(screen.getByRole("heading", { level: 2, name: sv.publicjob.catalogue.empty.title })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "juniora IT-jobb" })).toBeNull();
  });

  it("renders a row per ad as an h2 with one plain anchor to the job page, the company and the place", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(
      pageOf([row(1), row(2, { municipalityName: null, expiresAt: null }), row(3, { municipalityName: null, regionName: null })], 41)
    );
    render(await PublicCataloguePage(props()));

    const rows = screen.getAllByRole("listitem").filter((li) => li.closest("ol[aria-labelledby]"));
    expect(rows).toHaveLength(3);
    for (const [i, li] of rows.entries()) {
      const heading = within(li).getByRole("heading", { level: 2 });
      const links = within(heading).getAllByRole("link");
      expect(links).toHaveLength(1);
      expect(links[0]).toHaveAttribute("href", `/jobb/${row(i + 1).id}`);
      expect(links[0]).not.toHaveAttribute("data-next-link");
      expect(links[0]!.textContent).toBe(row(i + 1).title);
      expect(within(li).getByText(row(i + 1).companyName)).toBeInTheDocument();
      expect(li.querySelector("time")).toHaveAttribute("datetime", row(i + 1).publishedAt);
    }
    expect(rows[0]!.textContent).toContain(`${sv.publicjob.catalogue.lastApplication} 31 okt. 2026`);
    expect(rows[1]!.textContent, "an ad without a last day shows none").not.toContain(sv.publicjob.catalogue.lastApplication);
    expect(within(rows[0]!).getByText("Umeå")).toBeInTheDocument();
    expect(within(rows[1]!).getByText("Västerbottens län")).toBeInTheDocument();
    expect(within(rows[2]!).queryByText(/län|Umeå/)).toBeNull();
  });

  it("keeps the count line, the list and the pager in one data-nosnippet block, and no number outside it", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 2112 * 20, 5));
    const { container } = render(await PublicCataloguePage(props("5")));

    const blocks = container.querySelectorAll("[data-nosnippet]");
    expect(blocks).toHaveLength(1);
    const block = blocks[0] as HTMLElement;
    expect(block.tagName).toBe("DIV");
    expect(block.querySelector(".jp-results-count")).not.toBeNull();
    expect(block.querySelector("ol")).not.toBeNull();
    expect(within(block).getByRole("navigation")).toBeInTheDocument();

    const main = container.querySelector("main")!.cloneNode(true) as HTMLElement;
    main.querySelector("[data-nosnippet]")!.remove();
    expect(main.textContent).not.toMatch(/\d/);
  });

  it("writes the count in the locale's grouping, with the singular for one", async () => {
    getPublicJobAdCatalogue.mockResolvedValueOnce(pageOf([row(1)], 42270));
    const { container, unmount } = render(await PublicCataloguePage(props()));
    expect(container.querySelector(".jp-results-count")?.textContent).toBe("42 270 lediga jobb");
    unmount();

    getPublicJobAdCatalogue.mockResolvedValueOnce(pageOf([row(1)], 1));
    const one = render(await PublicCataloguePage(props()));
    expect(one.container.querySelector(".jp-results-count")?.textContent).toBe("1 ledigt jobb");
  });

  it("links the pager without prefetch and states pages only, never a total of hits (ADR 0120)", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 100, 2));
    render(await PublicCataloguePage(props("2")));

    const pager = screen.getByRole("navigation");
    for (const link of within(pager).getAllByRole("link")) {
      expect(link).toHaveAttribute("data-prefetch", "false");
    }
    expect(within(pager).getByRole("link", { name: /Nästa/ })).toHaveAttribute("href", "/lediga-jobb?sida=3");
    expect(within(pager).getByRole("link", { name: /Föregående/ })).toHaveAttribute("href", "/lediga-jobb");
    expect(pager.textContent).not.toMatch(/träffar/);
  });

  it("moves focus to the page's main when the catalogue shows another page (design-reviewer Blocker 1)", async () => {
    getPublicJobAdCatalogue.mockResolvedValueOnce(pageOf([row(1)], 200, 5));
    const { rerender } = render(await PublicCataloguePage(props("5")));
    expect(document.activeElement).not.toBe(document.getElementById("main"));

    getPublicJobAdCatalogue.mockResolvedValueOnce(pageOf([row(2)], 200, 6));
    rerender(await PublicCataloguePage(props("6")));

    expect(document.activeElement).toBe(document.getElementById("main"));
  });

  it("renders the empty state on a count of 0: no count line, no list, no pager", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([], 0));
    const { container } = render(await PublicCataloguePage(props()));

    expect(screen.getByRole("heading", { level: 2, name: sv.publicjob.catalogue.empty.title })).toBeInTheDocument();
    expect(container.querySelector(".jp-results-count")).toBeNull();
    expect(container.querySelector("ol")).toBeNull();
    expect(screen.queryByRole("navigation")).toBeNull();
  });

  it("sends sida=1 to the bare path with a permanent redirect, before any read", async () => {
    await expect(PublicCataloguePage(props("1"))).rejects.toMatchObject({
      digest: expect.stringMatching(/^NEXT_REDIRECT;replace;\/lediga-jobb;308;/),
    });
    expect(getPublicJobAdCatalogue).not.toHaveBeenCalled();
  });

  it.each([["abc"], ["0"], ["02"], [["2", "3"]]])(
    "answers sida=%j with a real 404 and never asks the API",
    async (sida) => {
      await expect(PublicCataloguePage(props(sida))).rejects.toMatchObject({
        digest: expect.stringContaining("NEXT_HTTP_ERROR_FALLBACK;404"),
      });
      expect(getPublicJobAdCatalogue).not.toHaveBeenCalled();
    }
  );

  it("answers a page the API does not have with a real 404", async () => {
    getPublicJobAdCatalogue.mockResolvedValue({ kind: "notFound" });
    await expect(PublicCataloguePage(props("9999"))).rejects.toMatchObject({
      digest: expect.stringContaining("NEXT_HTTP_ERROR_FALLBACK;404"),
    });
  });

  it("throws on an unavailable read, which is a 5xx and never a 404", async () => {
    getPublicJobAdCatalogue.mockResolvedValue({ kind: "unavailable" });
    const failure = await PublicCataloguePage(props()).catch((error: unknown) => error);
    expect(failure).toBeInstanceOf(Error);
    expect((failure as { digest?: string }).digest ?? "").not.toContain("NEXT_HTTP_ERROR_FALLBACK");
  });
});

describe("the public catalogue's filters (#2394)", () => {
  it("sends the whole list without the form, and a disclosure with a link to it for a browser without JavaScript", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 42270, 3));
    const { container } = render(await PublicCataloguePage(props("3")));

    expect(getPublicJobAdCatalogue).toHaveBeenCalledWith(query({ page: 3 }));
    expect(container.querySelector("summary")?.textContent).toBe(sv.publicjob.filters.summary);
    expect(container.querySelector("details")).not.toHaveAttribute("open");
    expect(container.querySelector("form")).toBeNull();
    expect(container.querySelector("option")).toBeNull();
    // The first page and nofollow, so a crawler finds no copy of every page; `hidden` because the disclosure is closed.
    const show = screen.getByRole("link", { name: sv.publicjob.filters.show, hidden: true });
    expect(show).toHaveAttribute("href", "/lediga-jobb?filter=on");
    expect(show).toHaveAttribute("rel", "nofollow");
    expect(router.replace).not.toHaveBeenCalled();
  });

  it("fetches the form in place when the disclosure opens, on the same page, and says so meanwhile", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 42270, 3));
    const { container, rerender } = render(await PublicCataloguePage(props("3")));
    const details = container.querySelector("details")!;
    const summary = container.querySelector("summary")!;
    summary.focus();

    openDisclosure(details);
    expect(router.replace).toHaveBeenCalledTimes(1);
    expect(router.replace).toHaveBeenCalledWith("/lediga-jobb?filter=on&sida=3", { scroll: false });
    expect(router.push).not.toHaveBeenCalled();
    expect(screen.getByRole("status")).toHaveTextContent(sv.publicjob.filters.loading);
    expect(screen.queryByRole("link", { name: sv.publicjob.filters.show })).toBeNull();

    rerender(await PublicCataloguePage(filteredBy({ filter: "on", sida: "3" })));
    expect(container.querySelector("details")).toBe(details);
    expect(details).toHaveAttribute("open");
    expect(container.querySelector("form")).not.toBeNull();
    expect(document.activeElement).toBe(summary);
    // The list did not change, so there is nothing to say about it.
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    expect(router.replace).toHaveBeenCalledTimes(1);
  });

  it("offers the six filters and the order in a plain GET form, whose own key keeps the form after the last clear", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 42270));
    const { container } = render(await PublicCataloguePage(filteredBy({ filter: "on" })));

    expect(getPublicJobAdCatalogue).toHaveBeenCalledWith(query({ filterForm: true }));
    const form = container.querySelector("form")!;
    expect(form.getAttribute("method")).toBe("get");
    expect(form.getAttribute("action")).toBe("/lediga-jobb");
    expect([...form.querySelectorAll("[name]")].map((field) => field.getAttribute("name"))).toEqual([
      "filter",
      "region",
      "municipality",
      "distans",
      "occupationGroup",
      "employmentType",
      "worktimeExtent",
      "sortBy",
    ]);
    expect(optionsIn("Sortera")).toEqual([
      ["PublishedAtDesc", sv.jobads.ui.toolbar.sortPublishedDesc],
      ["ExpiresAtAsc", sv.jobads.ui.toolbar.sortExpiresAsc],
    ]);
    expect(container.querySelector("details")).toHaveAttribute("open");
    expect(screen.queryByRole("link", { name: sv.publicjob.filters.clear })).toBeNull();
    expect(optionsIn("Kommun")).toEqual([
      ["", sv.publicjob.filters.chooseMunicipality],
      [GBG, "Göteborg (1\u00a0234)"],
      ["QiGt_Q2q_oGq", "Umeå (7)"],
    ]);
  });

  it("passes every chosen value to the API, shows each in the form, and links back to the whole list", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 100, 2));
    const { container } = render(await PublicCataloguePage(filteredBy({ ...EVERY_FILTER, sida: "2" })));

    expect(getPublicJobAdCatalogue).toHaveBeenCalledWith(
      query({
        occupationGroup: SJUKSKOTERSKA,
        region: VG,
        municipality: GBG,
        employmentType: TILLSVIDARE,
        worktimeExtent: HELTID,
        remote: true,
        page: 2,
      })
    );
    expect(container.querySelector("details")).toHaveAttribute("open");
    for (const [label, value] of [
      ["Län", VG],
      ["Kommun", GBG],
      ["Yrkesgrupp", SJUKSKOTERSKA],
      ["Anställningsform", TILLSVIDARE],
      ["Omfattning", HELTID],
    ] as const) {
      expect(screen.getByLabelText<HTMLSelectElement>(label).value, label).toBe(value);
    }
    expect(screen.getByRole<HTMLInputElement>("checkbox").checked).toBe(true);
    expect(screen.getByRole("link", { name: sv.publicjob.filters.clear })).toHaveAttribute("href", "/lediga-jobb");

    const pager = within(screen.getByRole("navigation"));
    expect(pager.getByRole("link", { name: /Nästa/ })).toHaveAttribute("href", `${EVERY_FILTER_HREF}&sida=3`);
    expect(pager.getByRole("link", { name: /Föregående/ })).toHaveAttribute("href", EVERY_FILTER_HREF);
  });

  it("applies a choice by itself, on the first page of the new view, and keeps the form when the last one is cleared", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 100, 3));
    const { rerender } = render(await PublicCataloguePage(filteredBy({ filter: "on", sida: "3" })));

    fireEvent.change(screen.getByLabelText("Kommun"), { target: { value: GBG } });
    expect(router.push).toHaveBeenLastCalledWith(`/lediga-jobb?municipality=${GBG}`, { scroll: false });

    rerender(await PublicCataloguePage(filteredBy({ municipality: GBG })));
    fireEvent.change(screen.getByLabelText("Kommun"), { target: { value: "" } });
    expect(router.replace).toHaveBeenLastCalledWith("/lediga-jobb?filter=on", { scroll: false });
  });

  it("sorts by the last day to apply: asks the API, opens the form, and keeps the order in the pager and past a clear", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 100, 2));
    const { container, unmount } = render(await PublicCataloguePage(filteredBy({ sortBy: "ExpiresAtAsc", sida: "2" })));

    expect(getPublicJobAdCatalogue).toHaveBeenCalledWith(query({ sortBy: "ExpiresAtAsc", page: 2 }));
    expect(container.querySelector("details")).toHaveAttribute("open");
    expect(screen.getByLabelText<HTMLSelectElement>("Sortera").value).toBe("ExpiresAtAsc");
    // An order is not a filter, so there is nothing to clear.
    expect(screen.queryByRole("link", { name: sv.publicjob.filters.clear })).toBeNull();
    const pager = within(screen.getByRole("navigation"));
    expect(pager.getByRole("link", { name: /Nästa/ })).toHaveAttribute("href", "/lediga-jobb?sortBy=ExpiresAtAsc&sida=3");
    unmount();

    render(await PublicCataloguePage(filteredBy({ sortBy: "ExpiresAtAsc", municipality: GBG, sida: "2" })));
    expect(screen.getByRole("link", { name: sv.publicjob.filters.clear })).toHaveAttribute(
      "href",
      "/lediga-jobb?sortBy=ExpiresAtAsc"
    );
  });

  it("applies the order by itself, and keeps the form when the default comes back", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 100));
    const { rerender } = render(await PublicCataloguePage(filteredBy({ filter: "on" })));

    fireEvent.change(screen.getByLabelText("Sortera"), { target: { value: "ExpiresAtAsc" } });
    expect(router.push).toHaveBeenLastCalledWith("/lediga-jobb?sortBy=ExpiresAtAsc", { scroll: false });

    rerender(await PublicCataloguePage(filteredBy({ sortBy: "ExpiresAtAsc" })));
    fireEvent.change(screen.getByLabelText("Sortera"), { target: { value: "PublishedAtDesc" } });
    expect(router.replace).toHaveBeenLastCalledWith("/lediga-jobb?filter=on", { scroll: false });
  });

  it("moves focus on a page turn within a filtered view, and not when the filter changes", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 200, 5));
    const { rerender } = render(await PublicCataloguePage(filteredBy({ filter: "on", sida: "5" })));
    const kommun = screen.getByLabelText("Kommun");
    kommun.focus();

    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 200, 1));
    rerender(await PublicCataloguePage(filteredBy({ municipality: GBG })));
    expect(document.activeElement).toBe(kommun);

    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(2)], 200, 2));
    rerender(await PublicCataloguePage(filteredBy({ municipality: GBG, sida: "2" })));
    expect(document.activeElement).toBe(document.getElementById("main"));
  });

  it("keeps the filters and one way to clear them when no ad matches", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([], 0));
    const { container } = render(await PublicCataloguePage(filteredBy({ municipality: "AvNB_uwa_6n6" })));

    expect(
      screen.getByRole("heading", { level: 2, name: sv.publicjob.catalogue.emptyFiltered.title })
    ).toBeInTheDocument();
    expect(container.querySelector("details")).toHaveAttribute("open");
    expect(optionsIn("Kommun")).toContainEqual(["AvNB_uwa_6n6", "Stockholm (0)"]);
    const clear = screen.getAllByRole("link", { name: sv.publicjob.filters.clear });
    expect(clear).toHaveLength(1);
    expect(clear[0]).toHaveAttribute("href", "/lediga-jobb");
    expect(container.querySelector(".jp-results-count")).toBeNull();
    expect(container.querySelector("ol")).toBeNull();
    expect(container.querySelectorAll("[data-nosnippet]")).toHaveLength(1);
  });

  it("offers no filter on an empty catalogue, which has nothing to narrow", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([], 0));
    const { container } = render(await PublicCataloguePage(filteredBy({ filter: "on" })));

    expect(container.querySelector("details")).toBeNull();
    expect(container.querySelector("form")).toBeNull();
  });

  it("sends sida=1 on with the filter and the order kept, and ignores a key it does not read", async () => {
    await expect(
      PublicCataloguePage(filteredBy({ municipality: GBG, sida: "1", sortBy: "ExpiresAtAsc", q: "x" }))
    ).rejects.toMatchObject({
      digest: expect.stringMatching(/^NEXT_REDIRECT;replace;\/lediga-jobb\?municipality=PVZL_BQT_XtL&sortBy=ExpiresAtAsc;308;/),
    });
    expect(getPublicJobAdCatalogue).not.toHaveBeenCalled();
  });

  const refused: ReadonlyArray<Record<string, string | string[]>> = [
    { distans: "true" },
    { filter: "open" },
    { sortBy: "Relevance" },
    { sortBy: ["ExpiresAtAsc", "ExpiresAtAsc"] },
    { municipality: [GBG, GBG] },
    ...FILTER_AXES.map((axis) => ({ [axis]: "Göteborg" })),
  ];
  it.each(refused.map((params) => [params]))("answers %j with a real 404 and never asks the API", async (params) => {
    await expect(PublicCataloguePage(filteredBy(params))).rejects.toMatchObject({
      digest: expect.stringContaining("NEXT_HTTP_ERROR_FALLBACK;404"),
    });
    expect(getPublicJobAdCatalogue).not.toHaveBeenCalled();
  });
});

describe("the public catalogue's metadata", () => {
  it("keeps every filtered or sorted view out of the index, with no canonical and no address in the preview", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 100));
    for (const [key, value] of Object.entries({ ...EVERY_FILTER, filter: "on", sortBy: "ExpiresAtAsc" })) {
      const metadata = await generateMetadata(filteredBy({ [key]: value }));
      expect(metadata.robots, key).toEqual({ index: false, follow: true });
      expect(metadata.alternates, key).toBeUndefined();
      expect(metadata.openGraph, key).not.toHaveProperty("url");
      expect(metadata.title, key).toBe(LABEL);
    }
  });

  it("titles page 1 with the label alone and later pages with their number, each with its own canonical", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 100));
    const first = await generateMetadata(props());
    expect(first.title).toBe(LABEL);
    expect(first.alternates?.canonical).toBe(absoluteUrl("/lediga-jobb"));
    expect(first.robots).toEqual({ index: true, follow: true });

    const third = await generateMetadata(props("3"));
    expect(third.title).toBe(`${LABEL} – sida 3`);
    expect(third.alternates?.canonical).toBe(absoluteUrl("/lediga-jobb?sida=3"));
  });

  it("puts no row value and no number in the title, the description or the preview", async () => {
    getPublicJobAdCatalogue.mockResolvedValue(pageOf([row(1)], 42270));
    const metadata = JSON.stringify(await generateMetadata(props()));

    expect(metadata).not.toContain(SENTINEL_COMPANY);
    expect(metadata).not.toContain("Sjuksköterska");
    expect(metadata).not.toMatch(/42[\s ]?270/);
    const { title, description, openGraph } = await generateMetadata(props());
    expect(`${title} ${description} ${JSON.stringify(openGraph?.title)}`).not.toMatch(/\d/);
  });

  it("titles an unavailable read as the error page it renders, never as a page that does not exist", async () => {
    getPublicJobAdCatalogue.mockResolvedValue({ kind: "unavailable" });
    const metadata = await generateMetadata(props());

    expect(metadata.title).toBe(sv.fallback.errorTitle);
    expect(metadata).not.toEqual(await notFoundMetadata());
  });

  it("is the not-found metadata for a page that is not one, and for a page the API does not have", async () => {
    expect(await generateMetadata(props("abc"))).toEqual(await notFoundMetadata());
    getPublicJobAdCatalogue.mockResolvedValue({ kind: "notFound" });
    expect(await generateMetadata(props("9999"))).toEqual(await notFoundMetadata());
  });
});

describe("the catalogue's 404", () => {
  it("leads back to the catalogue's first page and reads nothing", async () => {
    render(await PublicCatalogueNotFound());

    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(sv.publicjob.catalogue.notFound.title);
    const links = screen.getAllByRole("link");
    expect(links).toHaveLength(1);
    expect(links[0]).toHaveAccessibleName(sv.publicjob.catalogue.notFound.toCatalogue);
    expect(links[0]).toHaveAttribute("href", "/lediga-jobb");
    expect(links[0]).not.toHaveAttribute("data-next-link");
    expect(getPublicJobAdCatalogue).not.toHaveBeenCalled();
  });
});
