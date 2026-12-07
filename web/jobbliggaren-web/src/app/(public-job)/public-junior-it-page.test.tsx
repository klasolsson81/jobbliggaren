import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { createFormatter, createTranslator } from "next-intl";
import sv from "../../../messages/sv";
import { ANNOUNCE_GAP_MS, SETTLE_MS } from "@/components/job-ads/public-junior-it-filter-form";
import type { PublicJuniorItJobAdsResult } from "@/lib/api/public-junior-it-job-ads";
import type { PublicJuniorItOptions } from "@/lib/dto/public-junior-it-job-ads";
import { FILTER_AXES } from "@/lib/job-ads/job-ad-url-contract";
import { DEFAULT_JUNIOR_IT_QUERY, publicJuniorUrl, type JuniorItQuery } from "@/lib/job-ads/junior-it-params";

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
const { push, replace } = vi.hoisted(() => ({ push: vi.fn(), replace: vi.fn() }));
vi.mock("next/navigation", async (importOriginal) => ({
  ...(await importOriginal<typeof import("next/navigation")>()),
  useRouter: () => ({ push, replace }),
}));

const getPublicJuniorItJobAds = vi.fn<(query: JuniorItQuery) => Promise<PublicJuniorItJobAdsResult>>();
vi.mock("@/lib/api/public-junior-it-job-ads", () => ({
  getPublicJuniorItJobAds: (query: JuniorItQuery) => getPublicJuniorItJobAds(query),
}));

import PublicJuniorItPage, { generateMetadata } from "./junior/page";
import PublicJuniorItNotFound from "./junior/not-found";
import { notFoundMetadata } from "@/lib/metadata/not-found-title";

const SENTINEL_COMPANY = "Sentinel Namnsson Enskild Firma";
const SENTINEL_TITLE = "Sentinel juniorutvecklare";
const STHLM = "AvNB_uwa_6n6";
const GBG = "PVZL_BQT_XtL";
const VG = "zdoY_6u5_Krt";
const SYSTEMUTVECKLARE = "DJh5_yyF_hEM";
const TILLSVIDARE = "kpPX_CNN_gDU";
const HELTID = "6YE1_gAC_R2G";

const query = (changes: Partial<JuniorItQuery> = {}): JuniorItQuery => ({ ...DEFAULT_JUNIOR_IT_QUERY, ...changes });

const row = (n: number, overrides: Partial<Record<string, string | null>> = {}) => ({
  id: `0c0c0c0c-1111-4222-8333-${String(n).padStart(12, "0")}`,
  title: n === 1 ? SENTINEL_TITLE : `Junior utvecklare ${n}`,
  companyName: n === 1 ? SENTINEL_COMPANY : "Exempel AB",
  municipalityName: "Göteborg",
  regionName: "Västra Götalands län",
  publishedAt: "2026-11-10T08:00:00Z",
  expiresAt: "2026-12-10T22:59:59Z",
  ...overrides,
});

// The API's order is not the page's: the form sorts each axis by name, so a select's letter search works.
const places = [
  { conceptId: STHLM, name: "Stockholm", count: 39 },
  { conceptId: GBG, name: "Göteborg", count: 20 },
];

// A floor that holds needs a whole list of at least 100 ads, so the answers that carry it carry these places.
const placesAtFloor = [
  { conceptId: GBG, name: "Göteborg", count: 41 },
  { conceptId: STHLM, name: "Stockholm", count: 60 },
];

const optionsOf = (municipalities: typeof places, changes: Partial<PublicJuniorItOptions> = {}): PublicJuniorItOptions => ({
  municipalities,
  regions: [],
  occupationGroups: [],
  employmentTypes: [],
  worktimeExtents: [],
  remote: 0,
  ...changes,
});

const EVERY_AXIS: Partial<PublicJuniorItOptions> = {
  regions: [
    { conceptId: VG, name: "Västra Götalands län", count: 20 },
    { conceptId: "CifL_Rzy_Mku", name: "Stockholms län", count: 39 },
    { conceptId: "9QUH_2bb_6Np", name: "Kalmar län", count: 0 },
  ],
  occupationGroups: [{ conceptId: SYSTEMUTVECKLARE, name: "Mjukvaru- och systemutvecklare m.fl.", count: 52 }],
  employmentTypes: [
    { conceptId: TILLSVIDARE, name: "Tillsvidareanställning", count: 40 },
    { conceptId: "PFZr_Syz_cUq", name: "Behovsanställning", count: 3 },
  ],
  worktimeExtents: [{ conceptId: HELTID, name: "Heltid", count: 55 }],
  remote: 4,
};

const pageOf = (
  items: ReturnType<typeof row>[],
  totalCount: number,
  page = 1,
  placeList = places,
  floorHolds = false,
  options: Partial<PublicJuniorItOptions> = {}
) => ({
  kind: "ok" as const,
  page: {
    rows: { items, totalCount, page, pageSize: 20, totalPages: Math.ceil(totalCount / 20) },
    options: optionsOf(placeList, options),
    floorHolds,
  },
});

const props = (params: Record<string, string | string[]> = {}) => ({ searchParams: Promise.resolve(params) });

// The router is a mock, so the test lands each navigation itself: the page renders again with the address's view.
const landed = (href: string) => props(Object.fromEntries(new URL(href, "https://example.test").searchParams));

const selectIn = (label: string) => screen.getByLabelText<HTMLSelectElement>(label);

const optionsIn = (label: string) =>
  [...(screen.getByLabelText(label) as HTMLSelectElement).options].map((o) => [o.value, o.textContent]);

beforeEach(() => {
  getPublicJuniorItJobAds.mockReset();
  push.mockReset();
  replace.mockReset();
});

describe("the junior IT list page", () => {
  it("names itself and asks the API for the whole list, newest first, page 1, by default", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1), row(2)], 59));
    render(await PublicJuniorItPage(props()));

    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(sv.publicjob.junior.title);
    expect(getPublicJuniorItJobAds).toHaveBeenCalledWith(DEFAULT_JUNIOR_IT_QUERY);
  });

  it("renders each row as an h2 with one plain anchor to the job page, the company, the place, and both dates", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1), row(2, { expiresAt: null })], 2));
    render(await PublicJuniorItPage(props()));

    const rows = screen.getAllByRole("listitem").filter((li) => li.closest("ol[aria-labelledby]"));
    expect(rows).toHaveLength(2);
    const link = within(within(rows[0]!).getByRole("heading", { level: 2 })).getByRole("link");
    expect(link).toHaveAttribute("href", `/jobb/${row(1).id}`);
    expect(link).not.toHaveAttribute("data-next-link");
    expect(within(rows[0]!).getByText(SENTINEL_COMPANY)).toBeInTheDocument();
    expect(rows[0]!.querySelectorAll("time")).toHaveLength(2);
    expect(rows[0]!.textContent).toContain(sv.publicjob.junior.lastApplication);
    expect(rows[1]!.querySelectorAll("time")).toHaveLength(1);
  });

  it("offers every axis in a plain GET form, each option with its count, by name, and none an ad lacks", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, places, false, EVERY_AXIS));
    const { container } = render(await PublicJuniorItPage(props()));

    const form = container.querySelector("form")!;
    expect(form.getAttribute("method")).toBe("get");
    expect(form.getAttribute("action")).toBe("/junior");
    expect([...form.querySelectorAll("[name]")].map((field) => field.getAttribute("name"))).toEqual([
      "region",
      "municipality",
      "distans",
      "occupationGroup",
      "employmentType",
      "worktimeExtent",
      "sortBy",
    ]);

    expect(optionsIn("Län")).toEqual([
      ["", sv.publicjob.junior.filters.chooseRegion],
      ["CifL_Rzy_Mku", "Stockholms län (39)"],
      [VG, "Västra Götalands län (20)"],
    ]);
    expect(optionsIn("Kommun")).toEqual([
      ["", sv.publicjob.junior.filters.chooseMunicipality],
      [GBG, "Göteborg (20)"],
      [STHLM, "Stockholm (39)"],
    ]);
    expect(optionsIn("Yrkesgrupp")).toEqual([
      ["", "Alla"],
      [SYSTEMUTVECKLARE, "Mjukvaru- och systemutvecklare m.fl. (52)"],
    ]);
    expect(optionsIn("Anställningsform")).toEqual([
      ["", "Alla"],
      ["PFZr_Syz_cUq", "Behovsanställning (3)"],
      [TILLSVIDARE, "Tillsvidareanställning (40)"],
    ]);
    expect(optionsIn("Omfattning")).toEqual([
      ["", "Alla"],
      [HELTID, "Heltid (55)"],
    ]);
    const distans = screen.getByRole("checkbox", { name: "Distans (4)" }) as HTMLInputElement;
    expect([distans.name, distans.value, distans.checked]).toEqual(["distans", "on", false]);
    const sort = screen.getByLabelText(sv.jobads.ui.toolbar.sortLabel) as HTMLSelectElement;
    expect(sort.name).toBe("sortBy");
    expect([...sort.options].map((o) => o.value)).toEqual(["PublishedAtDesc", "ExpiresAtAsc"]);
  });

  it("groups län, kommun and distans under Ort and says they are added together", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, places, false, EVERY_AXIS));
    render(await PublicJuniorItPage(props()));

    const place = screen.getByRole("group", { name: "Ort" });
    expect(place).toHaveAccessibleDescription(sv.publicjob.junior.filters.placeHint);
    expect(within(place).getByLabelText("Län")).toBeInTheDocument();
    expect(within(place).getByLabelText("Kommun")).toBeInTheDocument();
    expect(within(place).getByRole("checkbox")).toBeInTheDocument();
  });

  it("keeps the filters closed on the whole list in its default order, with no clear link", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59));
    const { container } = render(await PublicJuniorItPage(props()));

    expect(container.querySelector("details")).not.toHaveAttribute("open");
    expect(screen.queryByRole("link", { name: sv.publicjob.junior.filters.clear })).toBeNull();
  });

  it("opens the filters on the deadline order alone, which has nothing to clear", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59));
    const { container } = render(await PublicJuniorItPage(props({ sortBy: "ExpiresAtAsc" })));

    expect(container.querySelector("details")).toHaveAttribute("open");
    expect(screen.queryByRole("link", { name: sv.publicjob.junior.filters.clear })).toBeNull();
  });

  it("passes every chosen value to the API, keeps each chosen in the form, and clears them to the chosen order", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 20, 1, places, false, EVERY_AXIS));
    const { container } = render(
      await PublicJuniorItPage(
        props({
          occupationGroup: SYSTEMUTVECKLARE,
          region: VG,
          municipality: GBG,
          employmentType: TILLSVIDARE,
          worktimeExtent: HELTID,
          distans: "on",
          sortBy: "ExpiresAtAsc",
        })
      )
    );

    expect(getPublicJuniorItJobAds).toHaveBeenCalledWith(
      query({
        occupationGroup: SYSTEMUTVECKLARE,
        region: VG,
        municipality: GBG,
        employmentType: TILLSVIDARE,
        worktimeExtent: HELTID,
        remote: true,
        sortBy: "ExpiresAtAsc",
      })
    );
    expect(container.querySelector("details")).toHaveAttribute("open");
    expect(container.querySelector(".jp-results-count")?.textContent).toBe("20 lediga jobb");
    expect((screen.getByLabelText("Yrkesgrupp") as HTMLSelectElement).value).toBe(SYSTEMUTVECKLARE);
    expect((screen.getByLabelText("Län") as HTMLSelectElement).value).toBe(VG);
    expect((screen.getByLabelText("Kommun") as HTMLSelectElement).value).toBe(GBG);
    expect((screen.getByLabelText("Anställningsform") as HTMLSelectElement).value).toBe(TILLSVIDARE);
    expect((screen.getByLabelText("Omfattning") as HTMLSelectElement).value).toBe(HELTID);
    expect((screen.getByRole("checkbox") as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText(sv.jobads.ui.toolbar.sortLabel) as HTMLSelectElement).value).toBe("ExpiresAtAsc");
    expect(screen.getByRole("link", { name: sv.publicjob.junior.filters.clear })).toHaveAttribute(
      "href",
      "/junior?sortBy=ExpiresAtAsc"
    );
  });

  // Klas, K7 (2026-12-07): a choice applies by itself, as on /jobb, with no button to press after it.
  it("applies a choice by itself, on the first page of the new view, and keeps the button only for a browser without JS", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 3, placesAtFloor, false, EVERY_AXIS));
    const { container, rerender } = render(await PublicJuniorItPage(props({ sida: "3", sortBy: "ExpiresAtAsc" })));

    fireEvent.change(selectIn("Kommun"), { target: { value: STHLM } });
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${STHLM}&sortBy=ExpiresAtAsc`, { scroll: false });
    rerender(await PublicJuniorItPage(landed(push.mock.lastCall![0])));

    fireEvent.click(screen.getByRole("checkbox"));
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${STHLM}&distans=on&sortBy=ExpiresAtAsc`, {
      scroll: false,
    });
    rerender(await PublicJuniorItPage(landed(push.mock.lastCall![0])));

    fireEvent.change(selectIn(sv.jobads.ui.toolbar.sortLabel), { target: { value: "PublishedAtDesc" } });
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${STHLM}&distans=on`, { scroll: false });
    expect(push).toHaveBeenCalledTimes(3);
    expect(replace).not.toHaveBeenCalled();

    const noscript = container.querySelector("form noscript");
    expect(noscript).not.toBeNull();
    expect(container.querySelectorAll("form button")).toHaveLength(container.querySelectorAll("form noscript button").length);
  });

  // design-reviewer and code-reviewer, #2297: Back and Forward change the view without the form.
  it("shows the view of the address in every control after a change of view the form did not make, on the same controls", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 20, 1, places, false, EVERY_AXIS));
    const chosen = {
      occupationGroup: SYSTEMUTVECKLARE,
      region: VG,
      municipality: GBG,
      employmentType: TILLSVIDARE,
      worktimeExtent: HELTID,
      distans: "on",
      sortBy: "ExpiresAtAsc",
    };
    const { rerender } = render(await PublicJuniorItPage(props()));
    const controls = () => [
      ...["Län", "Kommun", "Yrkesgrupp", "Anställningsform", "Omfattning", sv.jobads.ui.toolbar.sortLabel].map(selectIn),
      screen.getByRole<HTMLInputElement>("checkbox"),
    ];
    const before = controls();
    const kommun = selectIn("Kommun");
    kommun.focus();

    rerender(await PublicJuniorItPage(props(chosen)));
    expect(controls().map((control) => (control instanceof HTMLInputElement ? control.checked : control.value))).toEqual([
      VG,
      GBG,
      SYSTEMUTVECKLARE,
      TILLSVIDARE,
      HELTID,
      "ExpiresAtAsc",
      true,
    ]);

    fireEvent.change(kommun, { target: { value: STHLM } });
    rerender(await PublicJuniorItPage(landed(push.mock.lastCall![0])));
    expect(kommun.value).toBe(STHLM);

    rerender(await PublicJuniorItPage(props()));
    expect(controls().map((control) => (control instanceof HTMLInputElement ? control.checked : control.value))).toEqual([
      "",
      "",
      "",
      "",
      "",
      "PublishedAtDesc",
      false,
    ]);
    expect(controls()).toEqual(before);
    expect(document.activeElement).toBe(kommun);
  });

  // design-reviewer and security-auditor, #2297: the arrow keys on a closed select fire a change per option they pass.
  it("navigates once for a run of keyboard changes on a select, to the run's last value, when the run rests", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, placesAtFloor, false, EVERY_AXIS));
    render(await PublicJuniorItPage(props()));
    const kommun = selectIn("Kommun");
    const offered = [...kommun.options].map((o) => o.value).filter((v) => v !== "");
    expect(offered.length).toBeGreaterThan(1);
    vi.useFakeTimers();
    try {
      for (let sweep = 0; sweep < 10; sweep++) {
        const value = offered[sweep % offered.length]!;
        fireEvent.keyDown(kommun, { key: "ArrowDown" });
        fireEvent.change(kommun, { target: { value } });
        expect(kommun.value).toBe(value);
        await act(() => vi.advanceTimersByTimeAsync(SETTLE_MS - 1));
      }
      expect(push).not.toHaveBeenCalled();

      await act(() => vi.advanceTimersByTimeAsync(1));
      expect(push).toHaveBeenCalledTimes(1);
      expect(push).toHaveBeenCalledWith(`/junior?municipality=${offered[9 % offered.length]}`, { scroll: false });
    } finally {
      vi.useRealTimers();
    }
  });

  it("navigates at once for a pick with the pointer, and for the box from the keyboard", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, placesAtFloor, false, EVERY_AXIS));
    const { rerender } = render(await PublicJuniorItPage(props()));
    const kommun = selectIn("Kommun");

    fireEvent.keyDown(kommun, { key: "ArrowDown" });
    fireEvent.pointerDown(kommun);
    fireEvent.change(kommun, { target: { value: STHLM } });
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${STHLM}`, { scroll: false });
    rerender(await PublicJuniorItPage(landed(push.mock.lastCall![0])));

    const distans = screen.getByRole("checkbox");
    fireEvent.keyDown(distans, { key: " " });
    fireEvent.click(distans);
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${STHLM}&distans=on`, { scroll: false });
    expect(push).toHaveBeenCalledTimes(2);
  });

  it("adds one history entry while a control keeps the focus, and a new one once a control takes it again", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, placesAtFloor, false, EVERY_AXIS));
    const { rerender } = render(await PublicJuniorItPage(props()));
    const kommun = selectIn("Kommun");
    kommun.focus();

    fireEvent.change(kommun, { target: { value: STHLM } });
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${STHLM}`, { scroll: false });
    rerender(await PublicJuniorItPage(landed(push.mock.lastCall![0])));

    fireEvent.change(kommun, { target: { value: GBG } });
    expect(replace).toHaveBeenLastCalledWith(`/junior?municipality=${GBG}`, { scroll: false });
    rerender(await PublicJuniorItPage(landed(replace.mock.lastCall![0])));
    expect(push).toHaveBeenCalledTimes(1);

    selectIn("Län").focus();
    kommun.focus();
    fireEvent.change(kommun, { target: { value: STHLM } });
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${STHLM}`, { scroll: false });
    expect(push).toHaveBeenCalledTimes(2);
    expect(replace).toHaveBeenCalledTimes(1);
  });

  it("adds one history entry for a change made before the previous one has landed", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, placesAtFloor, false, EVERY_AXIS));
    const { rerender } = render(await PublicJuniorItPage(props()));
    const kommun = selectIn("Kommun");
    kommun.focus();

    fireEvent.change(kommun, { target: { value: STHLM } });
    fireEvent.change(kommun, { target: { value: GBG } });
    expect(push).toHaveBeenCalledTimes(2);
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${GBG}`, { scroll: false });
    expect(replace).not.toHaveBeenCalled();

    rerender(await PublicJuniorItPage(landed(push.mock.lastCall![0])));
    fireEvent.change(kommun, { target: { value: STHLM } });
    expect(replace).toHaveBeenLastCalledWith(`/junior?municipality=${STHLM}`, { scroll: false });
    expect(push).toHaveBeenCalledTimes(2);
  });

  it("adds a history entry for the first change after Back or Forward, while the control keeps the focus", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, placesAtFloor, false, EVERY_AXIS));
    const { rerender } = render(await PublicJuniorItPage(props()));
    const kommun = selectIn("Kommun");
    kommun.focus();

    fireEvent.change(kommun, { target: { value: STHLM } });
    rerender(await PublicJuniorItPage(landed(push.mock.lastCall![0])));
    act(() => {
      window.dispatchEvent(new PopStateEvent("popstate"));
    });
    rerender(await PublicJuniorItPage(props()));
    expect(kommun.value).toBe("");
    expect(document.activeElement).toBe(kommun);

    fireEvent.change(kommun, { target: { value: GBG } });
    expect(push).toHaveBeenLastCalledWith(`/junior?municipality=${GBG}`, { scroll: false });
    expect(push).toHaveBeenCalledTimes(2);
    expect(replace).not.toHaveBeenCalled();
  });

  it("drops a resting change on Back or Forward, and the control shows the view it lands on", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, placesAtFloor, false, EVERY_AXIS));
    render(await PublicJuniorItPage(props()));
    const kommun = selectIn("Kommun");
    vi.useFakeTimers();
    try {
      fireEvent.keyDown(kommun, { key: "ArrowDown" });
      fireEvent.change(kommun, { target: { value: STHLM } });
      act(() => {
        window.dispatchEvent(new PopStateEvent("popstate"));
      });
      await act(() => vi.advanceTimersByTimeAsync(SETTLE_MS));

      expect(push).not.toHaveBeenCalled();
      expect(replace).not.toHaveBeenCalled();
      expect(kommun.value).toBe("");
    } finally {
      vi.useRealTimers();
    }
  });

  it("speaks the count line after a change of view, never on a fresh load or a page turn, and keeps focus on the control", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, placesAtFloor));
    const { rerender } = render(await PublicJuniorItPage(props()));
    const status = screen.getByRole("status");
    expect(status).toBeEmptyDOMElement();
    vi.useFakeTimers();
    try {
      getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 2, placesAtFloor));
      rerender(await PublicJuniorItPage(props({ sida: "2" })));
      act(() => vi.advanceTimersByTime(ANNOUNCE_GAP_MS));
      expect(status).toBeEmptyDOMElement();

      const kommun = selectIn("Kommun");
      kommun.focus();
      getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 41, 1, placesAtFloor));
      rerender(await PublicJuniorItPage(props({ municipality: GBG })));
      expect(status).toBeEmptyDOMElement();
      act(() => vi.advanceTimersByTime(ANNOUNCE_GAP_MS));
      expect(screen.getByRole("status")).toBe(status);
      expect(status).toHaveTextContent("41 lediga jobb");
      expect(document.activeElement).toBe(kommun);

      // The same line for the next view is emptied and written again, so it is spoken again.
      rerender(await PublicJuniorItPage(props({ municipality: GBG, sortBy: "ExpiresAtAsc" })));
      expect(status).toBeEmptyDOMElement();
      act(() => vi.advanceTimersByTime(ANNOUNCE_GAP_MS));
      expect(status).toHaveTextContent("41 lediga jobb");

      getPublicJuniorItJobAds.mockResolvedValue(pageOf([], 0, 1, placesAtFloor));
      rerender(await PublicJuniorItPage(props({ municipality: GBG, distans: "on" })));
      act(() => vi.advanceTimersByTime(ANNOUNCE_GAP_MS));
      expect(screen.getByRole("status")).toBe(status);
      expect(status).toHaveTextContent(sv.publicjob.junior.emptyFiltered.title);
    } finally {
      vi.useRealTimers();
    }
  });

  it("keeps the form open when the visitor clears the last filter in it", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 41, 1, placesAtFloor));
    const { container, rerender } = render(await PublicJuniorItPage(props({ municipality: GBG })));
    expect(container.querySelector("details")).toHaveAttribute("open");

    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 101, 1, placesAtFloor));
    rerender(await PublicJuniorItPage(props()));

    expect(container.querySelector("details")).toHaveAttribute("open");
  });

  it("keeps a chosen value no ad carries selectable, read as 0, so the next submission keeps it", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(
      pageOf([row(1)], 3, 1, places, false, {
        ...EVERY_AXIS,
        regions: [...EVERY_AXIS.regions!, { conceptId: "NvUF_SP1_1zo", name: "Hallands län", count: 0 }],
      })
    );
    render(await PublicJuniorItPage(props({ region: "NvUF_SP1_1zo" })));

    const region = screen.getByLabelText("Län") as HTMLSelectElement;
    expect(region.value).toBe("NvUF_SP1_1zo");
    expect(optionsIn("Län")).toContainEqual(["NvUF_SP1_1zo", "Hallands län (0)"]);
    expect(optionsIn("Län").map(([value]) => value)).not.toContain("9QUH_2bb_6Np");
  });

  it("keeps the filters, the count line, the list and the pager in one data-nosnippet block", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 2));
    const { container } = render(await PublicJuniorItPage(props({ sida: "2" })));

    const blocks = container.querySelectorAll("[data-nosnippet]");
    expect(blocks).toHaveLength(1);
    expect(blocks[0]!.querySelector("form")).not.toBeNull();
    expect(blocks[0]!.querySelector(".jp-results-count")).not.toBeNull();
    expect(blocks[0]!.querySelector("ol")).not.toBeNull();
    expect(within(blocks[0] as HTMLElement).getByRole("navigation")).toBeInTheDocument();
  });

  it("links the pager without prefetch, by sida, and keeps every chosen value and the order on each page link", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 2));
    render(await PublicJuniorItPage(props({ municipality: STHLM, distans: "on", sortBy: "ExpiresAtAsc", sida: "2" })));

    expect(getPublicJuniorItJobAds).toHaveBeenCalledWith(
      query({ municipality: STHLM, remote: true, sortBy: "ExpiresAtAsc", page: 2 })
    );
    const pager = screen.getByRole("navigation");
    for (const link of within(pager).getAllByRole("link")) {
      expect(link).toHaveAttribute("data-prefetch", "false");
    }
    expect(within(pager).getByRole("link", { name: /Nästa/ })).toHaveAttribute(
      "href",
      `/junior?municipality=${STHLM}&distans=on&sortBy=ExpiresAtAsc&sida=3`
    );
    expect(within(pager).getByRole("link", { name: /Föregående/ })).toHaveAttribute(
      "href",
      `/junior?municipality=${STHLM}&distans=on&sortBy=ExpiresAtAsc`
    );
  });

  it("names no total in an axis's empty option, which the ads without that value would contradict", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 64, 1, places, false, EVERY_AXIS));
    const { container } = render(await PublicJuniorItPage(props()));

    for (const label of ["Län", "Kommun", "Yrkesgrupp", "Anställningsform", "Omfattning"]) {
      expect((screen.getByLabelText(label) as HTMLSelectElement).options[0]!.textContent, label).not.toMatch(/\d/);
    }
    expect(container.querySelector(".jp-results-count")?.textContent).toBe("64 lediga jobb");
  });

  it("keeps the form, the order included, when no listed ad has a named kommun", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1, { municipalityName: null })], 1, 1, []));
    render(await PublicJuniorItPage(props()));

    expect(optionsIn("Kommun").map(([value]) => value)).toEqual([""]);
    expect(screen.getByLabelText(sv.jobads.ui.toolbar.sortLabel)).toBeInTheDocument();
  });

  it("names the län where an ad names no kommun, and no place where it names neither", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(
      pageOf([row(1, { municipalityName: null }), row(2, { municipalityName: null, regionName: null })], 2)
    );
    render(await PublicJuniorItPage(props()));

    const rows = screen.getAllByRole("listitem").filter((li) => li.closest("ol[aria-labelledby]"));
    expect(within(rows[0]!).getByText("Västra Götalands län")).toBeInTheDocument();
    expect(within(rows[1]!).queryByText(/län|Göteborg/)).toBeNull();
  });

  it("renders the empty state alone when the whole list is empty, since there is nothing to narrow", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([], 0, 1, []));
    const { container } = render(await PublicJuniorItPage(props()));

    expect(screen.getByRole("heading", { level: 2, name: sv.publicjob.junior.empty.title })).toBeInTheDocument();
    expect(container.querySelector(".jp-results-count")).toBeNull();
    expect(container.querySelector("ol")).toBeNull();
    expect(container.querySelector("form")).toBeNull();
  });

  it("keeps the whole list's empty state in the deadline order, which narrows nothing", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([], 0, 1, []));
    const { container } = render(await PublicJuniorItPage(props({ sortBy: "ExpiresAtAsc" })));

    expect(screen.getByRole("heading", { level: 2, name: sv.publicjob.junior.empty.title })).toBeInTheDocument();
    expect(container.querySelector("form")).toBeNull();
  });

  it("keeps the filters open and one way to clear them when a chosen value has no junior job left", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(
      pageOf([], 0, 1, [
        { conceptId: STHLM, name: "Stockholm", count: 39 },
        { conceptId: GBG, name: "Göteborg", count: 0 },
      ])
    );
    const { container } = render(await PublicJuniorItPage(props({ municipality: GBG, sortBy: "ExpiresAtAsc" })));

    expect(screen.getByRole("heading", { level: 2, name: sv.publicjob.junior.emptyFiltered.title })).toBeInTheDocument();
    expect(container.querySelector("details")).toHaveAttribute("open");
    expect(optionsIn("Kommun")).toContainEqual([GBG, "Göteborg (0)"]);
    expect((screen.getByLabelText("Kommun") as HTMLSelectElement).value).toBe(GBG);
    const clear = screen.getAllByRole("link", { name: sv.publicjob.junior.filters.clear });
    expect(clear).toHaveLength(1);
    expect(clear[0]).toHaveAttribute("href", "/junior?sortBy=ExpiresAtAsc");
    expect(container.querySelector(".jp-results-count")).toBeNull();
    expect(container.querySelector("ol")).toBeNull();
    expect(container.querySelectorAll("[data-nosnippet]")).toHaveLength(1);
  });

  it("ignores a stale page key, which sida replaced, and asks for the first page", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59));
    render(await PublicJuniorItPage(props({ page: "0" })));

    expect(getPublicJuniorItJobAds).toHaveBeenCalledWith(DEFAULT_JUNIOR_IT_QUERY);
  });

  it("answers sida=1 with a 308 to the same view without it, and never asks the API", async () => {
    await expect(PublicJuniorItPage(props({ municipality: GBG, sida: "1" }))).rejects.toMatchObject({
      digest: expect.stringMatching(/^NEXT_REDIRECT;replace;\/junior\?municipality=PVZL_BQT_XtL;308;/),
    });
    await expect(PublicJuniorItPage(props({ sida: "1" }))).rejects.toMatchObject({
      digest: expect.stringMatching(/^NEXT_REDIRECT;replace;\/junior;308;/),
    });
    expect(getPublicJuniorItJobAds).not.toHaveBeenCalled();
  });

  const refused: ReadonlyArray<Record<string, string | string[]>> = [
    { sida: "0" },
    { sida: "" },
    { sida: ["1", "2"] },
    { sortBy: "Relevance" },
    { distans: "true" },
    ...FILTER_AXES.map((axis) => ({ [axis]: "Göteborg" })),
    { municipality: "Göteborg", sida: "1" },
  ];
  it.each(refused.map((params) => [params]))("answers %j with a real 404 and never asks the API", async (params) => {
    await expect(PublicJuniorItPage(props(params))).rejects.toMatchObject({
      digest: expect.stringContaining("NEXT_HTTP_ERROR_FALLBACK;404"),
    });
    expect(getPublicJuniorItJobAds).not.toHaveBeenCalled();
  });

  it("answers a page or a value the API does not have with a real 404", async () => {
    getPublicJuniorItJobAds.mockResolvedValue({ kind: "notFound" });
    await expect(PublicJuniorItPage(props({ sida: "99" }))).rejects.toMatchObject({
      digest: expect.stringContaining("NEXT_HTTP_ERROR_FALLBACK;404"),
    });
    await expect(PublicJuniorItPage(props({ occupationGroup: "zzzz_zzz_zzz" }))).rejects.toMatchObject({
      digest: expect.stringContaining("NEXT_HTTP_ERROR_FALLBACK;404"),
    });
  });

  it("throws on an unavailable read, which is a 5xx and never a 404", async () => {
    getPublicJuniorItJobAds.mockResolvedValue({ kind: "unavailable" });
    const failure = await PublicJuniorItPage(props()).catch((error: unknown) => error);
    expect(failure).toBeInstanceOf(Error);
    expect((failure as { digest?: string }).digest ?? "").not.toContain("NEXT_HTTP_ERROR_FALLBACK");
  });

  it("renders its 404 with a way back to the list's first page and no read", async () => {
    render(await PublicJuniorItNotFound());

    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(sv.publicjob.junior.notFound.title);
    expect(screen.getByRole("link", { name: sv.publicjob.junior.notFound.toList })).toHaveAttribute("href", "/junior");
    expect(getPublicJuniorItJobAds).not.toHaveBeenCalled();
  });
});

describe("the junior IT list's metadata", () => {
  it("is noindex, follow on every answer while the floor fails, with no canonical", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59));
    const views: Record<string, string>[] = [{}, { municipality: GBG }, { sortBy: "ExpiresAtAsc", sida: "2" }];
    for (const params of views) {
      const metadata = await generateMetadata(props(params));
      expect(metadata.robots).toEqual({ index: false, follow: true });
      expect(metadata.alternates).toBeUndefined();
      expect(metadata.openGraph).not.toHaveProperty("url");
    }
  });

  it("is index, follow with its own canonical and preview address on the whole list's first page while the floor holds", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 101, 1, placesAtFloor, true));
    const spellings: Record<string, string>[] = [
      {},
      { page: "3" },
      { sortBy: "PublishedAtDesc", municipality: "", region: "", distans: "" },
      { utm_source: "linkedin", vidare: "1" },
    ];
    for (const params of spellings) {
      const metadata = await generateMetadata(props(params));
      expect(metadata.robots).toEqual({ index: true, follow: true });
      expect(metadata.alternates).toEqual({ canonical: publicJuniorUrl() });
      expect(metadata.openGraph).toHaveProperty("url", publicJuniorUrl());
    }
  });

  it("keeps every axis, distans, the deadline order and a later page noindex, follow with no canonical while the floor holds", async () => {
    const views: Record<string, string>[] = [
      ...FILTER_AXES.map((axis) => ({ [axis]: GBG })),
      { distans: "on" },
      { sortBy: "ExpiresAtAsc" },
      { sida: "2" },
    ];
    for (const params of views) {
      getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 101, Number(params.sida ?? "1"), placesAtFloor, true));
      const metadata = await generateMetadata(props(params));
      expect(metadata.robots, JSON.stringify(params)).toEqual({ index: false, follow: true });
      expect(metadata.alternates).toBeUndefined();
      expect(metadata.openGraph).not.toHaveProperty("url");
    }
  });

  it("puts no row value and no number in the title, the description or the preview", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 59, 1, places, false, EVERY_AXIS));
    const metadata = JSON.stringify(await generateMetadata(props({ municipality: GBG, region: VG })));
    expect(metadata).not.toContain(SENTINEL_COMPANY);
    expect(metadata).not.toContain(SENTINEL_TITLE);
    expect(metadata).not.toContain("Göteborg");
    expect(metadata).not.toContain("Västra Götalands län");
    expect(metadata.replace(/"url":"[^"]*"|"width":\d+|"height":\d+/g, "")).not.toMatch(/\d/);
  });

  it("titles the page and its preview with the search title, not the heading", async () => {
    getPublicJuniorItJobAds.mockResolvedValue(pageOf([row(1)], 101, 1, placesAtFloor, true));
    const metadata = await generateMetadata(props({}));
    expect(metadata.title).toBe(sv.publicjob.junior.metaTitle);
    expect(metadata.description).toBe(sv.publicjob.junior.metaDescription);
    expect(metadata.openGraph).toMatchObject({
      title: sv.publicjob.junior.metaTitle,
      description: sv.publicjob.junior.metaDescription,
    });
    expect(sv.publicjob.junior.metaTitle).not.toBe(sv.publicjob.junior.title);
  });

  it("titles a refused parameter and a missing page as not found, and reads nothing for sida=1, which is a 308", async () => {
    expect(await generateMetadata(props({ sida: "0" }))).toEqual(await notFoundMetadata());
    await generateMetadata(props({ sida: "1" }));
    expect(getPublicJuniorItJobAds).not.toHaveBeenCalled();
    getPublicJuniorItJobAds.mockResolvedValue({ kind: "notFound" });
    expect(await generateMetadata(props({ sida: "99" }))).toEqual(await notFoundMetadata());
  });
});
