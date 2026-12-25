import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { createTranslator } from "next-intl";
import en from "../../../messages/en/insights.json";
import sv from "../../../messages/sv";
import type { JobMarketInsightsResult } from "@/lib/api/job-market-insights";
import type { JobMarketInsights } from "@/lib/dto/job-market-insights";
import { INSIGHTS_CSV_FILES } from "@/lib/insights/insights-urls";
import { SITE_URL } from "@/lib/site-url";
import { BELOW, exactly, jobMarketInsightsFixture, WITHHELD } from "@/test/fixtures/job-market-insights";

vi.mock("next-intl/server", () => ({
  getTranslations: async (namespace?: string) =>
    createTranslator({ locale: "sv", messages: sv as never, namespace: namespace as never }),
  getLocale: async () => "sv",
}));

const getJobMarketInsights = vi.fn<() => Promise<JobMarketInsightsResult>>();
vi.mock("@/lib/api/job-market-insights", () => ({ getJobMarketInsights: () => getJobMarketInsights() }));

import InsightsPage, { generateMetadata } from "./insikter/page";

/** Numbers and dates take no-break characters; the assertions below are written with plain spaces. */
const plain = (node: Element | null) => (node?.textContent ?? "").replace(/\u2060/g, "").replace(/[\u00A0\u202F]/g, " ").replace(/\s+/g, " ").trim();

async function renderPage(change: (insights: JobMarketInsights) => void = () => {}) {
  const insights = jobMarketInsightsFixture();
  change(insights);
  getJobMarketInsights.mockResolvedValue({ kind: "ok", insights });
  return render(await InsightsPage());
}
const section = (name: string) => screen.getByRole("region", { name });
const cells = (rowName: string) =>
  within(screen.getByRole("row", { name: new RegExp(`^${rowName}`) }))
    .getAllByRole("cell")
    .map(plain);
const weekRows = (name: string) => within(within(section(name)).getByRole("list", { name })).getAllByRole("listitem");

beforeEach(() => getJobMarketInsights.mockReset());

describe("/insikter (#2485)", () => {
  it("states the window with dates, and when the figures were computed in Swedish time", async () => {
    await renderPage();
    expect(plain(screen.getByRole("main"))).toContain(
      "Sidan visar vecka 40 till 51, 28 sep.–20 dec. 2026. Siffrorna räknades fram 24 dec. 2026 kl. 04:40."
    );
  });

  it("gives every figure its method, period, source and CSV file", async () => {
    await renderPage();
    const figures = [
      ["Nya annonser per vecka", INSIGHTS_CSV_FILES["new-ads-by-week"], "vecka 40 till 51, 28 sep.–20 dec. 2026"],
      ["Nya annonser per län", INSIGHTS_CSV_FILES["new-ads-by-region-and-week"], "vecka 51 (14–20 dec. 2026) och vecka 46 till 49 (9 nov.–6 dec. 2026)"],
      ["Yrken med flest nya annonser", INSIGHTS_CSV_FILES["new-ads-by-region-and-occupation-group"], "vecka 46 till 49, 9 nov.–6 dec. 2026"],
      ["Andel distansjobb", INSIGHTS_CSV_FILES["remote-share-by-week"], "vecka 40 till 51, 28 sep.–20 dec. 2026"],
    ] as const;
    for (const [name, file, period] of figures) {
      const facts = within(section(name)).getAllByRole("definition").map(plain);
      expect(facts.slice(0, 2), name).toEqual([period, "Platsbanken, Arbetsförmedlingen"]);
      expect(within(section(name)).getByRole("link", { name: /\(CSV\)$/ })).toHaveAttribute("href", `/insikter/${file}`);
      expect(within(section(name)).getByRole("link", { name: "CC\u00A0BY\u00A04.0" })).toHaveAttribute("href", "#anvand");
    }
  });

  it("dates the län columns, says what the län file holds, and dates the occupations before their lists", async () => {
    await renderPage();
    const headings = screen.getAllByRole("columnheader").map(plain);
    expect(headings).toEqual([
      "Län",
      "vecka 51 14–20 dec. 2026",
      "Ändring från vecka 50",
      "vecka 46 till 49 9 nov.–6 dec. 2026",
    ]);
    expect(plain(section("Nya annonser per län"))).toContain(
      "Filen har alla 12 veckor: vecka 40 till 51, 28 sep.–20 dec. 2026."
    );
    expect(plain(section("Yrken med flest nya annonser"))).toMatch(
      /^Yrken med flest nya annonserNya annonser vecka 46 till 49, 9 nov\.–6 dec\. 2026\.Hela landet/
    );
  });

  it("never breaks a date, a range or a time across lines", async () => {
    await renderPage();
    const text = screen.getByRole("main").textContent!;
    expect(text).toContain("28\u00A0sep.–\u206020\u00A0dec.\u00A02026");
    expect(text).toContain("24\u00A0dec.\u00A02026 kl.\u00A004:40");
  });

  it("shows every week's number as text, with the newest week and its change in words", async () => {
    await renderPage();
    const rows = weekRows("Nya annonser per vecka");
    expect(rows).toHaveLength(12);
    expect(plain(rows[0]!)).toMatch(/^vecka 40, 28 sep\.–4 okt\. 2026: .*13 100$/);
    expect(plain(rows[11]!)).toMatch(/12 000$/);
    expect(plain(section("Nya annonser per vecka"))).toContain(
      "12 000 nya annonser i hela landet vecka 51, 14–20 dec. 2026. Det är 100 färre än vecka 50."
    );
  });

  it.each([
    [12_200, "Det är 100 fler än vecka 50."],
    [12_100, "Det är lika många som vecka 50."],
  ])("words a newest week of %i against 12 100", async (value, words) => {
    await renderPage((i) => {
      i.national.weekly[11]!.newAds = exactly(value);
    });
    expect(plain(section("Nya annonser per vecka"))).toContain(words);
  });

  it("lists each län with the newest week, the change and the period, and the whole country last", async () => {
    await renderPage();
    expect(cells("Stockholms län")).toEqual(["3 220", "+20", "12 760"]);
    expect(cells("Skåne län")).toEqual(["1 390", "−10", "5 620"]);
    expect(cells("Hela landet")).toEqual(["12 000", "−100", "48 600"]);
  });

  it("reads a hidden cell as its state, and works out no change from it", async () => {
    await renderPage();
    expect(cells("Gotlands län")).toEqual(["färre än 10", "–går inte att räkna ut", "visas inte"]);
    expect(cells("Inget län angivet")).toEqual(["visas inte", "–går inte att räkna ut", "800"]);
    expect(plain(section("Nya annonser per län"))).toContain("”Visas inte” och ”–” betyder att en siffra är dold");
  });

  it("explains no hidden number when the table has none", async () => {
    await renderPage((i) => {
      for (const row of [i.regions[0]!, i.unspecifiedRegion]) {
        row.weekly = i.regions[1]!.weekly;
        row.period = exactly(800);
      }
    });
    expect(plain(section("Nya annonser per län"))).not.toMatch(/betyder|visas inte/i);
  });

  it("draws no bar, share or change for a national week that is not exact", async () => {
    await renderPage((i) => {
      i.national.weekly[11] = { newAds: WITHHELD, remoteAds: exactly(40) };
      i.national.weekly[10] = { newAds: exactly(12_100), remoteAds: BELOW };
    });
    const ads = weekRows("Nya annonser per vecka");
    expect(plain(ads[11]!)).toMatch(/visas inte$/);
    expect(ads[11]!.querySelector("[style]")).toBeNull();
    expect(ads[10]!.querySelector("[style]")).not.toBeNull();
    expect(plain(section("Nya annonser per vecka"))).not.toMatch(/fler än|färre än vecka|lika många/);

    const shares = weekRows("Andel distansjobb");
    expect(plain(shares[11]!)).toMatch(/visas inte$/);
    expect(plain(shares[10]!)).toMatch(/färre än 10 annonser$/);
    expect(plain(section("Andel distansjobb"))).not.toContain("40 av");
  });

  it("shows the remote share per week with a decimal comma, and for the period", async () => {
    await renderPage();
    expect(plain(weekRows("Andel distansjobb")[0]!)).toMatch(/4,6 %$/);
    expect(plain(section("Andel distansjobb"))).toContain(
      "5,0 % av de nya annonserna vecka 51, 14–20 dec. 2026, gällde distansjobb: 600 av 12 000. För vecka 46 till 49 var andelen 5,0 %."
    );
  });

  it("links an occupation to the open list, by län where it has one, and never one the list cannot filter on", async () => {
    await renderPage();
    const national = screen.getByRole("list", { name: "Hela landet" });
    expect(within(national).getByRole("link", { name: "Grundutbildade sjuksköterskor" })).toHaveAttribute(
      "href",
      "/lediga-jobb?occupationGroup=Z8ci_bBE_tmx"
    );
    expect(within(national).getByText("Personliga assistenter").closest("a")).toBeNull();

    const links = [...document.querySelectorAll('a[href^="/lediga-jobb"]')].map((a) => a.getAttribute("href"));
    expect(links).toEqual([
      "/lediga-jobb?occupationGroup=Z8ci_bBE_tmx",
      "/lediga-jobb?occupationGroup=Z8ci_bBE_tmx&region=CifL_Rzy_Mku",
      "/lediga-jobb?occupationGroup=Z8ci_bBE_tmx&region=CaRE_1nn_cSU",
    ]);
  });

  it("keeps every län's list in the document while folded, and says when there is none", async () => {
    await renderPage();
    const folded = [...document.querySelectorAll("details")];
    expect(folded.map((d) => d.querySelector("summary")?.textContent)).toEqual(["Gotlands län", "Stockholms län", "Skåne län"]);
    expect(folded.every((d) => !d.open)).toBe(true);
    expect(folded[0]).toHaveTextContent("Inget yrke hade minst 10 nya annonser under perioden.");
    expect(folded[1]).toHaveTextContent("790");
  });

  it("names the year of each week when the period crosses one, two weeks before the newest week", async () => {
    await renderPage((i) => {
      i.weeks.forEach((week, index) => {
        const start = new Date(Date.UTC(2026, 10, 2 + index * 7));
        week.startDate = start.toISOString().slice(0, 10);
        week.endDate = new Date(start.getTime() + 6 * 86_400_000).toISOString().slice(0, 10);
        week.isoWeek = index < 9 ? 45 + index : index - 8;
        week.isoYear = index < 9 ? 2026 : 2027;
      });
      i.period = { startDate: i.weeks[6]!.startDate, endDate: i.weeks[9]!.endDate, weekCount: 4 };
    });
    expect(screen.getAllByRole("columnheader").map(plain).slice(1)).toEqual([
      "vecka 3 18–24 jan. 2027",
      "Ändring från vecka 2",
      "vecka 51 2026 till vecka 1 2027 14 dec. 2026–10 jan. 2027",
    ]);
  });

  it("says that län and occupations are totals for fixed periods, and shows the newest that has ended", async () => {
    await renderPage();
    expect(plain(section("Så räknar vi"))).toContain(
      "Län och yrken summeras över fasta perioder på 4 veckor, och sidan visar den nyaste som är avslutad: vecka 46 till 49."
    );
  });

  it("links to the query, the source and the licence", async () => {
    await renderPage();
    expect(within(section("Så räknar vi")).getByRole("link", { name: "Se hur den är skriven (GitHub, på engelska)" })).toHaveAttribute(
      "href",
      "https://github.com/klasolsson81/jobbliggaren/blob/main/docs/runbooks/insikter-counts.sql"
    );
    expect(plain(section("Använd siffrorna"))).toContain(
      "Du får använda siffrorna, även kommersiellt, om du anger källan (CC BY 4.0).Licensen gäller siffrorna på den här sidan, inte annonserna eller Jobbliggarens kod. Ange källan så här:"
    );
    expect(within(section("Använd siffrorna")).getByRole("link", { name: "CC\u00A0BY\u00A04.0" })).toHaveAttribute(
      "href",
      "https://creativecommons.org/licenses/by/4.0/deed.sv"
    );
    expect(plain(section("Använd siffrorna"))).toContain("Källa: Jobbliggaren, bearbetning av annonser från Platsbanken. jobbliggaren.se/insikter, 24 dec. 2026. CC BY 4.0.");
  });

  it("carries one Dataset with the contract's dates, the licence and the four files, and no count", async () => {
    const { container } = await renderPage();
    const scripts = container.querySelectorAll('script[type="application/ld+json"]');
    expect(scripts).toHaveLength(1);
    const dataset = JSON.parse(scripts[0]!.innerHTML);
    expect(dataset).toMatchObject({
      "@type": "Dataset",
      name: "Jobbmarknaden i siffror",
      url: `${SITE_URL}/insikter`,
      temporalCoverage: "2026-09-28/2026-12-20",
      license: "https://creativecommons.org/licenses/by/4.0/",
      creator: { "@type": "Organization", name: "Jobbliggaren", url: SITE_URL },
      isBasedOn: { name: "Platsbanken, Arbetsförmedlingen" },
    });
    expect(dataset.distribution.map((d: { contentUrl: string }) => d.contentUrl)).toEqual(
      Object.values(INSIGHTS_CSV_FILES).map((file) => `${SITE_URL}/insikter/${file}`)
    );
    expect(JSON.stringify(dataset)).not.toMatch(/12.?000|48.?600/);
  });

  it("links each entry of the contents to a heading that exists", async () => {
    await renderPage();
    const links = within(screen.getByRole("navigation", { name: "På sidan" })).getAllByRole("link");
    expect(links).toHaveLength(6);
    for (const link of links) {
      expect(document.querySelector(link.getAttribute("href")!)).toHaveTextContent(link.textContent!);
    }
  });
});

describe("/insikter's metadata and outage", () => {
  it("is indexable with its own canonical, and carries no number (ADR 0120)", async () => {
    getJobMarketInsights.mockResolvedValue({ kind: "ok", insights: jobMarketInsightsFixture() });
    const metadata = await generateMetadata();
    expect(metadata.alternates?.canonical).toBe(`${SITE_URL}/insikter`);
    expect(metadata.robots).toEqual({ index: true, follow: true });
    const { title, description, openGraph } = metadata;
    expect([title, description, openGraph?.title, openGraph?.description].join(" ")).not.toMatch(/\d/);
  });

  it("throws on an outage, so the answer is a 5xx, and its title says so with noindex and no canonical", async () => {
    getJobMarketInsights.mockResolvedValue({ kind: "unavailable" });
    await expect(InsightsPage()).rejects.toThrow("unavailable");
    expect(await generateMetadata()).toEqual({
      title: sv.fallback.errorTitle,
      robots: { index: false, follow: true },
    });
  });
});

describe("the insights messages", () => {
  const leaves = (node: unknown, prefix = ""): string[] =>
    node !== null && typeof node === "object"
      ? Object.entries(node).flatMap(([key, value]) => leaves(value, `${prefix}.${key}`))
      : [prefix];

  it("have the same keys in Swedish and English", () => {
    expect(leaves(en).sort()).toEqual(leaves(sv.insights).sort());
  });
});
