import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { act, render, screen } from "@testing-library/react";
import type { ComponentProps } from "react";
import { renderToString } from "react-dom/server";
import { NextIntlClientProvider } from "next-intl";
import userEvent from "@testing-library/user-event";
import messages from "../../../messages/sv";
import { JobbPage } from "@/test/jobb-page";
import { holdJobbNavigation, jobbRouter, resetJobbRouter } from "@/test/jobb-router";
import { queryLabel } from "@/test/recent-search-label";
import { JobbHeroSearch } from "./jobb-hero-search";
import { useJobbNavigation } from "./jobb-navigation";
import type { RecentJobSearchDto } from "@/lib/dto/recent-searches";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import type { ConceptParents } from "@/lib/job-ads/chip-models";
import { DEFAULT_SORT_BY, EMPTY_PARKED, type JobbUrlState } from "@/lib/job-ads/search-params";

const { replace: replaceMock } = jobbRouter;
vi.mock("next/navigation", async () => {
  const { jobbRouter: router } = await import("@/test/jobb-router");
  return { useRouter: () => router };
});

// #2199 PR 2b — the backend's save verdict reaches the hero through `search-storability`, which its own
// test and `jobb-results.test.tsx` cover. Here it is a plain answer: yes unless a test says otherwise, so
// every save test below runs against an admitted search, and `isStorableMock.mock.calls` shows which
// search the hero asked about.
const isStorableMock = vi.fn<(search: unknown) => boolean>(() => true);
vi.mock("./search-storability", () => ({
  useIsSearchStorable: (search: unknown) => isStorableMock(search),
}));
// #2285 — the Server Action that stores a search. It answers `stored: true` unless a test says
// otherwise, and `captureMock.mock.calls` shows which search the hero asked it to store.
const captureMock = vi.fn<(search: unknown) => Promise<{ stored: boolean }>>(
  async () => ({ stored: true }),
);
vi.mock("@/lib/actions/recent-searches", () => ({
  captureRecentSearchAction: (search: unknown) => captureMock(search),
}));
beforeEach(() => {
  isStorableMock.mockReset();
  isStorableMock.mockImplementation(() => true);
  captureMock.mockReset();
  captureMock.mockImplementation(async () => ({ stored: true }));
});

const taxonomy: TaxonomyTree = {
  // ADR 0043-amendment 2026-06-13 (Klass 2) — the real concept ids and source labels.
  employmentTypes: [{ conceptId: "gro4_cWF_6D7", label: "Vikariat" }],
  worktimeExtents: [
    { conceptId: "6YE1_gAC_R2G", label: "Heltid" },
    { conceptId: "947z_JGS_Uk2", label: "Deltid" },
  ],
  regions: [
    {
      conceptId: "CifL_Rzy_Mku",
      label: "Stockholms län",
      municipalities: [{ conceptId: "zHxw_uJZ_NNh", label: "Solna" }],
    },
    {
      conceptId: "oDpK_oQy_3Zc",
      label: "Västra Götalands län",
      municipalities: [{ conceptId: "PVZL_BQT_XtL", label: "Göteborg" }],
    },
  ],
  occupationFields: [
    {
      conceptId: "apaJ_2ja_LuF",
      label: "Data/IT",
      occupationGroups: [
        { conceptId: "MVqp_eS8_kDZ", label: "Systemutvecklare" },
        { conceptId: "Q5DF_juj_8do", label: "Mjukvaruarkitekt" },
      ],
    },
  ],
};

/** The field on the page at a search; rendered again with another one, that search arrives from outside. */
function Hero({
  taxonomy: tree,
  parents,
  recentSearches,
  ...search
}: Partial<JobbUrlState> & {
  taxonomy: TaxonomyTree | null;
  parents?: ConceptParents;
  recentSearches?: ReadonlyArray<RecentJobSearchDto>;
}) {
  return (
    <JobbPage urlState={search} recentSearches={recentSearches}>
      <JobbHeroSearch taxonomy={tree} parents={parents} />
    </JobbPage>
  );
}

/** Another control on the page, such as the sort or the Ort popover. */
function Change({ to }: { to: Partial<JobbUrlState> }) {
  const { state, navigate } = useJobbNavigation();
  return <button onClick={() => navigate({ ...state, ...to }, "push")}>Ändra</button>;
}

function recentSearch(over: Partial<RecentJobSearchDto>): RecentJobSearchDto {
  return {
    id: "11111111-1111-1111-1111-111111111111",
    q: null,
    occupationGroupList: [],
    occupationNameList: [],
    municipalityList: [],
    regionList: [],
    employmentTypeList: [],
    worktimeExtentList: [],
    employerList: [],
    remote: false,
    occupationGroupLabels: [],
    occupationNameLabels: [],
    municipalityLabels: [],
    regionLabels: [],
    sortBy: DEFAULT_SORT_BY,
    label: queryLabel("utvecklare"),
    currentCount: 0,
    newCount: 0,
    lastViewedAt: "2026-06-27T10:00:00Z",
    isQuickLink: false,
    ...over,
  };
}

function setup(extra?: Partial<ComponentProps<typeof Hero>>) {
  return render(
    <Hero
      taxonomy={taxonomy}
      {...extra}
    />,
  );
}

function stubSuggest(
  items: Array<{ kind: number; conceptId: string | null; label: string }>,
) {
  // #1546 — the API writes the three employer keys on EVERY row, so the schema
  // requires them. Injected here rather than at every call site: none of these
  // cases is about the employer axis.
  const wire = items.map((i) => ({
    ...i,
    organizationNumber: null,
    adCount: null,
    isProtectedIdentity: false,
  }));
  vi.stubGlobal(
    "fetch",
    vi.fn(async () => new Response(JSON.stringify(wire), { status: 200 })),
  );
}


// #823 — notisen är en EGEN rad UNDER hjälptexten (den ersätter den inte), och texten finns
// med flit också i komponentens enda aria-live-region. Testerna läser därför den synliga
// notisraden explicit i stället för att matcha texten globalt (som blir strict-mode).
const noticeLine = () =>
  document.querySelector("p.jp-hero__searchhelp--notice")?.textContent ?? "";
const helpLine = () =>
  document.querySelector(
    "p.jp-hero__searchhelp:not(.jp-hero__searchhelp--notice)"
  )?.textContent ?? "";

beforeEach(() => {
  resetJobbRouter();
});
afterEach(() => vi.unstubAllGlobals());

describe("JobbHeroSearch — fältet SPEGLAR söket (E2i, CTO VAL 1 = C′)", () => {
  it("initieras till kanonisk spegel av URL-staten", () => {
    setup({ q: "volvo", municipality: ["PVZL_BQT_XtL"] });
    expect(screen.getByRole("combobox")).toHaveValue("Göteborg volvo");
  });

  it("taxonomi-ord + mellanslag → dimension committas, TEXTEN STÅR KVAR", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "göteborg ");
    expect(replaceMock).toHaveBeenCalledWith(
      "/jobb?municipality=PVZL_BQT_XtL",
      { scroll: false },
    );
    // E2d/E2h-felklassen död: ordet försvinner ALDRIG ur fältet.
    expect(screen.getByRole("combobox")).toHaveValue("göteborg ");
  });

  it("omatchat ord + mellanslag → fritext-q committas, texten kvar", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "hogia ");
    expect(replaceMock).toHaveBeenCalledWith("/jobb?q=hogia", {
      scroll: false,
    });
    expect(screen.getByRole("combobox")).toHaveValue("hogia ");
  });

  it("Klas-flödet (#2148): 'göteborg volvo heltid ' → ort + omfattning som filter, volvo som q-ord, allt kvar i fältet", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "göteborg volvo heltid ");
    expect(replaceMock).toHaveBeenLastCalledWith(
      "/jobb?municipality=PVZL_BQT_XtL&worktimeExtent=6YE1_gAC_R2G&q=volvo",
      { scroll: false },
    );
    expect(screen.getByRole("combobox")).toHaveValue(
      "göteborg volvo heltid ",
    );
  });

  it("omfattning är en radio (#2148): 'heltid deltid ' → Deltid, det undanträngda ordet lämnar fältet", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "heltid deltid ");
    expect(replaceMock).toHaveBeenLastCalledWith(
      "/jobb?worktimeExtent=947z_JGS_Uk2",
      { scroll: false },
    );
    expect(screen.getByRole("combobox")).toHaveValue("deltid ");
  });

  it("pågående ord (caret i ordet) committas INTE", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "volvo");
    expect(replaceMock).not.toHaveBeenCalled();
  });

  it("Enter finaliserar pågående ord och sparar sökningen en gång (#2285)", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "volvo{Enter}");
    expect(replaceMock).toHaveBeenCalledWith("/jobb?q=volvo", {
      scroll: false,
    });
    expect(captureMock).toHaveBeenCalledTimes(1);
    expect(captureMock).toHaveBeenCalledWith(expect.objectContaining({ q: "volvo" }));
    expect(screen.getByRole("combobox")).toHaveValue("volvo");
  });

  it("Sök-knappen finaliserar och sparar sökningen en gång (#2285)", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "volvo");
    await user.click(screen.getByRole("button", { name: /^Sök/ }));
    expect(replaceMock).toHaveBeenCalledWith("/jobb?q=volvo", {
      scroll: false,
    });
    expect(captureMock).toHaveBeenCalledTimes(1);
    expect(captureMock).toHaveBeenCalledWith(expect.objectContaining({ q: "volvo" }));
  });

  // #823 — q-min-regeln. Den bor i applyClaimsDelta (enhetstestad i tokenize.test.ts);
  // här pinnas komponentens beteende: söket KÖRS, det för korta ordet används bara inte,
  // och notisen förklarar varför. En tidigare version höll hela navigeringen i stället —
  // det skapade en återvändsgränd ("i göteborg" gick inte att söka) och korrumperade
  // delta-bokföringen. Semantiken speglar backendens SearchQueryParser.
  describe("q-min-regeln (#823)", () => {
    it("Sök med ett tecken: navigerar UTAN q och visar notisen — inget teknisk-fel-kort", async () => {
      const user = userEvent.setup();
      setup();

      await user.type(screen.getByRole("combobox"), "a");
      await user.click(screen.getByRole("button", { name: /^Sök/ }));

      expect(replaceMock).toHaveBeenCalled();
      const [href] = replaceMock.mock.calls[0] ?? [];
      // Ingen q-param → backendens 400-väg nås aldrig.
      expect(String(href)).not.toContain("q=");
      expect(noticeLine()).toMatch(/”a” är kortare än 2 tecken och används inte/);
      // Hjälptexten (sökmodellens instruktion) får INTE försvinna när notisen visas.
      expect(helpLine()).toMatch(/Ord blir taggar i filterraden/);
    });

    it("'i göteborg': ortfiltret körs ändå — residualen 'i' stryks, ingen återvändsgränd", async () => {
      const user = userEvent.setup();
      setup();

      await user.type(screen.getByRole("combobox"), "i göteborg");
      await user.click(screen.getByRole("button", { name: /^Sök/ }));

      const [href] = replaceMock.mock.calls.at(-1) ?? [];
      expect(String(href)).toContain("municipality=PVZL_BQT_XtL");
      expect(String(href)).not.toContain("q=");
      expect(noticeLine()).toMatch(/”i” är kortare än 2 tecken och används inte/);
      // Hjälptexten (sökmodellens instruktion) får INTE försvinna när notisen visas.
      expect(helpLine()).toMatch(/Ord blir taggar i filterraden/);
    });

    it("'a bc' släpps igenom oförändrat — regeln gäller hela q, inte varje ord", async () => {
      const user = userEvent.setup();
      setup();

      await user.type(screen.getByRole("combobox"), "a bc");
      await user.click(screen.getByRole("button", { name: /^Sök/ }));

      const [href] = replaceMock.mock.calls.at(-1) ?? [];
      expect(String(href)).toContain("q=a+bc");
      expect(noticeLine()).toBe("");
    });

    it("notisen försvinner vid nästa redigering — utan att man behöver söka igen", async () => {
      // Ett pågående ord är ingen commit-punkt (CTO VAL 3), så utan självläkning stod
      // notisen kvar och ljög — även med TOMT fält, där ×-knappen inte ens renderas.
      const user = userEvent.setup();
      setup();

      await user.type(screen.getByRole("combobox"), "a");
      await user.click(screen.getByRole("button", { name: /^Sök/ }));
      expect(noticeLine()).toMatch(/”a” är kortare än 2 tecken och används inte/);
      // Hjälptexten (sökmodellens instruktion) får INTE försvinna när notisen visas.
      expect(helpLine()).toMatch(/Ord blir taggar i filterraden/);

      await user.type(screen.getByRole("combobox"), "b");

      expect(noticeLine()).toBe("");
    });

    // VAKTEN för `setAnnouncement("")` vid självläkningen. Utan den ligger notissträngen
    // kvar i live-regionen, och ett UPPREPAT för-kort försök producerar en IDENTISK sträng
    // → ingen DOM-mutation → aria-live fyrar aldrig. Seende användare ser notisen igen;
    // skärmläsaranvändaren får total tystnad efter ett tryck på primär-CTA:n (WCAG 4.1.3).
    // Det observerbara villkoret är att regionen är TOM mellan de två identiska strängarna.
    // (Fixen hade först bara "verified live" som bevis — code-reviewer påpekade att en fix
    // utan assertion är samma defektklass som resten av sessionen.)
    it("live-regionen töms vid redigering, så ett UPPREPAT för-kort försök annonseras igen", async () => {
      const user = userEvent.setup();
      setup();
      // OBS: det finns TVÅ polite live-regioner runt fältet (typeaheadens + heron:s). Ett
      // querySelector hade tagit den FÖRSTA — typeaheadens, som är tom — och gjort testet
      // vakuöst. Aggregera i stället; en selector-miss ger då "" och faller på toMatch.
      const liveRegion = () =>
        Array.from(
          document.querySelectorAll("p[role='status'][aria-live='polite']")
        )
          .map((e) => e.textContent ?? "")
          .join("");

      await user.type(screen.getByRole("combobox"), "a");
      await user.click(screen.getByRole("button", { name: /^Sök/ }));
      expect(liveRegion()).toMatch(/”a” är kortare än 2 tecken/);

      // Redigering → notisen är inaktuell → heron:s live-region MÅSTE tömmas.
      // (not.toMatch, inte toBe(""): vid två tecken är typeaheadens debounce armerad och
      // dess EGEN live-region kan bära "laddar…". Aggregatet skulle då bli icke-tomt och ge
      // ett falskt rött. Under setAnnouncement("")-mutanten bär heron:s region fortfarande
      // notisen, så det här faller ändå — verifierat.)
      await user.type(screen.getByRole("combobox"), "b");
      expect(liveRegion()).not.toMatch(/kortare än 2 tecken/);

      // Tillbaka till samma för-korta ord → samma sträng igen. Den fyrar bara om regionen
      // hann bli tom däremellan.
      await user.clear(screen.getByRole("combobox"));
      await user.type(screen.getByRole("combobox"), "a");
      await user.click(screen.getByRole("button", { name: /^Sök/ }));
      expect(liveRegion()).toMatch(/”a” är kortare än 2 tecken/);
    });
  });

  it("live-typing (mellanslag) navigerar men sparar ingenting", async () => {
    const user = userEvent.setup();
    setup();
    // Mellanslag = live-förhandsvisning: navigerar men sparar inte (annars återinförs
    // E2i:s mellanstegsspam i Senaste sökningar).
    await user.type(screen.getByRole("combobox"), "hogia sandvik ");
    expect(replaceMock).toHaveBeenCalledWith("/jobb?q=hogia", {
      scroll: false,
    });
    expect(captureMock).not.toHaveBeenCalled();
  });

  // #2285 — a commit whose capture the backend did not store, while it is still the search on
  // screen, offers "Spara sökningen" again rather than hiding it.
  it("en avsiktlig sökning som inte sparades erbjuder Spara sökningen igen", async () => {
    const user = userEvent.setup();
    captureMock.mockImplementation(async () => ({ stored: false }));
    setup();
    await user.type(screen.getByRole("combobox"), "volvo{Enter}");
    expect(
      await screen.findByRole("button", { name: "Spara sökningen" }),
    ).toBeInTheDocument();
  });

  it("radering av ord + Enter släpper anspråket (delta-remove)", async () => {
    const user = userEvent.setup();
    const { rerender } = setup();
    const input = screen.getByRole("combobox");
    await user.type(input, "göteborg ");
    expect(replaceMock).toHaveBeenCalledWith(
      "/jobb?municipality=PVZL_BQT_XtL",
      { scroll: false },
    );
    // Egen RSC-roundtrip landar (base ikapp) — texten ska INTE röras
    // (own-commit-detektionen via lastCommitted).
    rerender(
      <Hero
        taxonomy={taxonomy}
        municipality={["PVZL_BQT_XtL"]}
      />,
    );
    expect(input).toHaveValue("göteborg ");

    await user.clear(input);
    await user.keyboard("{Enter}");
    // Enter = commit-punkt (tom sökning; backendens grind sparar ändå inget).
    expect(replaceMock).toHaveBeenLastCalledWith("/jobb", {
      scroll: false,
    });
  });

  it("delta rör ALDRIG dimensioner texten inte gör anspråk på (I1 — popover-valda)", async () => {
    const user = userEvent.setup();
    // region kom utifrån (popover/URL) — serialiseras till texten; vi
    // verifierar att ett NYTT ord inte raderar den.
    setup({ region: ["CifL_Rzy_Mku"] });
    await user.type(screen.getByRole("combobox"), " volvo ");
    expect(replaceMock).toHaveBeenLastCalledWith(
      "/jobb?region=CifL_Rzy_Mku&q=volvo",
      { scroll: false },
    );
  });

  it("q-max-guard: ordet vägras, notisen visas, texten kvar", async () => {
    const user = userEvent.setup();
    setup({ q: "a".repeat(95) });
    await user.type(screen.getByRole("combobox"), " jättelångt ");
    expect(noticeLine()).toMatch(/Söktexten är full \(max 100 tecken\)/);
  });
});

describe("JobbHeroSearch — roundtrip-race (CTO-addendum BESLUT 1)", () => {
  it("mellanliggande egen props-leverans serialiserar INTE om texten (två commits i flykt)", async () => {
    holdJobbNavigation();
    const user = userEvent.setup();
    const { rerender } = setup();
    const input = screen.getByRole("combobox");
    // Två commits i flykt: S1 = {Göteborg}, S2 = {Göteborg, q:volvo}.
    await user.type(input, "göteborg volvo ");
    expect(input).toHaveValue("göteborg volvo ");

    // S1-props landar EFTER S2 committats — mellanliggande EGEN leverans
    // får inte mis-klassas som extern (texten skulle re-serialiseras
    // kanoniskt mitt under skrivning — E2d/E2h-felklassen).
    rerender(
      <Hero
        taxonomy={taxonomy}
        municipality={["PVZL_BQT_XtL"]}
      />,
    );
    expect(input).toHaveValue("göteborg volvo ");

    // S2 landar — fortfarande egen, texten orörd.
    rerender(
      <Hero
        taxonomy={taxonomy}
        q="volvo"
        municipality={["PVZL_BQT_XtL"]}
      />,
    );
    expect(input).toHaveValue("göteborg volvo ");
  });
});

describe("JobbHeroSearch — extern divergens (C′ regel 2/3)", () => {
  it("extern navigering (nya props) → texten serialiseras om", () => {
    const { rerender } = setup({ q: "volvo" });
    expect(screen.getByRole("combobox")).toHaveValue("volvo");
    rerender(
      <Hero
        taxonomy={taxonomy}
        q="sjuksköterska"
        region={["CifL_Rzy_Mku"]}
      />,
    );
    expect(screen.getByRole("combobox")).toHaveValue(
      "Stockholms län sjuksköterska",
    );
  });

  it("toolbar-× (ren borttagning) → kirurgisk text-edit som bevarar ordningen", async () => {
    const user = userEvent.setup();
    const { rerender } = setup();
    await user.type(
      screen.getByRole("combobox"),
      "volvo göteborg lastbil ",
    );
    // Extern borttagning av Göteborg (toolbar-×) → bara det ordet plockas.
    rerender(
      <Hero
        taxonomy={taxonomy}
        q="volvo lastbil"
      />,
    );
    expect(screen.getByRole("combobox")).toHaveValue("volvo lastbil");
  });

  it("Rensa allt → fältet töms", async () => {
    const user = userEvent.setup();
    const { rerender } = setup();
    await user.type(screen.getByRole("combobox"), "göteborg volvo ");
    rerender(
      <Hero
        taxonomy={taxonomy}
      />,
    );
    expect(screen.getByRole("combobox")).toHaveValue("");
  });

  it("#2072: en extern Distans-ändring överlever nästa textcommit", async () => {
    const user = userEvent.setup();
    const { rerender } = setup();
    // Distans slås på i ort-popovern: nya props där bara `remote` skiljer.
    rerender(
      <Hero
        taxonomy={taxonomy}
        remote={true}
      />,
    );
    await user.type(screen.getByRole("combobox"), "volvo ");
    expect(replaceMock).toHaveBeenLastCalledWith("/jobb?distans=on&q=volvo", {
      scroll: false,
    });
  });
});

describe("JobbHeroSearch — förslags-val skriver in label-texten", () => {
  it("val ersätter pågående ord med labeln; dimension committas; annons", async () => {
    stubSuggest([{ kind: 2, conceptId: "PVZL_BQT_XtL", label: "Göteborg" }]);
    const user = userEvent.setup();
    setup({ q: "volvo" });
    const input = screen.getByRole("combobox");
    // Fältet speglar "volvo"; skriv vidare.
    await user.type(input, " göte");
    await user.click(
      await screen.findByRole("option", { name: "Göteborg" }, {
        timeout: 2000,
      }),
    );
    expect(replaceMock).toHaveBeenCalledWith(
      "/jobb?municipality=PVZL_BQT_XtL&q=volvo",
      { scroll: false },
    );
    expect(input).toHaveValue("volvo Göteborg ");
    expect(screen.getByText("Lade till Göteborg")).toBeInTheDocument();
  });

  it("Title-label MED taxonomi-ord skrivs INTE in i texten (I1 — code-reviewer Major 2)", async () => {
    // "Säljare Göteborg" som Title: parse av labeln skulle claima
    // Municipality:Göteborg medan staten får q-ord → permanent I1-brott om
    // labeln skrevs in. Gaten utelämnar insättningen; staten får orden.
    stubSuggest([{ kind: 0, conceptId: null, label: "Säljare Göteborg" }]);
    const user = userEvent.setup();
    setup();
    const input = screen.getByRole("combobox");
    await user.type(input, "sälj");
    await user.click(
      await screen.findByRole(
        "option",
        { name: "Säljare Göteborg" },
        { timeout: 2000 },
      ),
    );
    // q får båda orden (compose Title-append) — ingen municipality-param.
    expect(replaceMock).toHaveBeenCalledWith(
      "/jobb?q=S%C3%A4ljare+G%C3%B6teborg",
      { scroll: false },
    );
    // Texten claimar INTE labeln (utkastet borttaget, ingen insättning).
    expect(input).toHaveValue("");
  });

  it("Tab väljer markerat förslag (Klas-spec)", async () => {
    stubSuggest([{ kind: 2, conceptId: "PVZL_BQT_XtL", label: "Göteborg" }]);
    const user = userEvent.setup();
    setup();
    const input = screen.getByRole("combobox");
    await user.type(input, "göte");
    await screen.findByRole("option", { name: "Göteborg" }, { timeout: 2000 });
    await user.keyboard("{ArrowDown}");
    await user.tab();
    expect(replaceMock).toHaveBeenCalledWith(
      "/jobb?municipality=PVZL_BQT_XtL",
      { scroll: false },
    );
    expect(input).toHaveValue("Göteborg ");
  });
});

describe("JobbHeroSearch — ×-clear (E2j, CTO VAL 4 = semantik ii)", () => {
  it("×-knappen visas bara när det finns text", async () => {
    const user = userEvent.setup();
    setup();
    expect(
      screen.queryByRole("button", { name: "Rensa sökfältet" }),
    ).not.toBeInTheDocument();
    await user.type(screen.getByRole("combobox"), "vo");
    expect(
      screen.getByRole("button", { name: "Rensa sökfältet" }),
    ).toBeInTheDocument();
  });

  it("× rensar texten + de filter texten gjorde anspråk på (commit-intent)", async () => {
    const user = userEvent.setup();
    setup();
    // Live-commit: municipality (göteborg) + q (volvo).
    await user.type(screen.getByRole("combobox"), "göteborg volvo ");
    await user.click(
      screen.getByRole("button", { name: "Rensa sökfältet" }),
    );
    expect(screen.getByRole("combobox")).toHaveValue("");
    // Båda text-claimen borttagna; ×-clear bär commit-intent (CTO VAL 5).
    expect(replaceMock).toHaveBeenLastCalledWith("/jobb", {
      scroll: false,
    });
  });

  it("native ::-webkit-search-cancel-button är inte den enda clear-vägen — egen knapp finns", () => {
    setup({ q: "volvo" });
    // Den kontrollerade knappen (inte native ×) bär clear-semantiken.
    expect(
      screen.getByRole("button", { name: "Rensa sökfältet" }),
    ).toHaveAttribute("type", "button");
  });
});

describe("JobbHeroSearch — no-JS-stöd", () => {
  it("GET-form med hidden inputs för committade params; synliga inputen namnlös", () => {
    // TWO values on the axis, not one. At arity 1 the joined form and the
    // repeated form are the same string, and `querySelector` reads the first of
    // N inputs identically — so this test held whether or not the production
    // change was present. Measured: with the JSX reverted to one input per
    // value the file ran 35/35 green (code-reviewer, #1144). This form is the
    // producer that could re-introduce the collision on its own, so its only
    // unit coverage must not be fail-open.
    const { container } = setup({
      q: "volvo",
      occupationGroup: ["MVqp_eS8_kDZ", "Q5DF_juj_8do"],
    });
    const form = container.querySelector("form");
    expect(form).toHaveAttribute("action", "/jobb");
    expect(form).toHaveAttribute("method", "get");
    // Spegel-texten får ALDRIG vara q (dubbel-filtrering) — committad q
    // bärs som hidden input.
    expect(screen.getByRole("combobox")).not.toHaveAttribute("name");
    expect(
      container.querySelector('input[type="hidden"][name="q"]'),
    ).toHaveValue("volvo");
    const occupationInputs = container.querySelectorAll(
      'input[type="hidden"][name="occupationGroup"]',
    );
    // ONE input carrying both values joined — not two. Two would make a native
    // GET write the repeated form again.
    expect(occupationInputs).toHaveLength(1);
    expect(occupationInputs[0]).toHaveValue("MVqp_eS8_kDZ.Q5DF_juj_8do");
    // #2285 — a no-JS submit is a plain GET and stores nothing: no GET stores a search
    // (ADR 0060's named degradation).
    expect(
      container.querySelector('input[type="hidden"][name="commit"]'),
    ).toBeNull();
  });

  it("hjälptexten bär tagg-/Tab-instruktionen; ingen placeholder", () => {
    setup();
    expect(
      screen.getByText(/Ord blir taggar i filterraden vid träffarna/),
    ).toBeInTheDocument();
    expect(screen.getByRole("combobox")).not.toHaveAttribute("placeholder");
  });
});

// #2366 — the chip panel's set-aside values are never text, but every commit carries them.
describe("JobbHeroSearch — set-aside chips (#2366)", () => {
  const parked = {
    region: [],
    municipality: ["AvNB_uwa_6n6"],
    occupationGroup: [],
    occupationName: [],
    employmentType: [],
    remote: false,
  };
  const hrefOf = (call: unknown[] | undefined) =>
    new URL(String(call?.[0]), "http://localhost");

  it("a text commit carries them", async () => {
    const user = userEvent.setup();
    setup({ municipality: ["PVZL_BQT_XtL"], parked });
    await user.type(screen.getByRole("combobox"), " volvo ");
    const url = hrefOf(replaceMock.mock.calls.at(-1));
    expect(url.searchParams.get("q")).toBe("volvo");
    expect(url.searchParams.get("parkedMunicipality")).toBe("AvNB_uwa_6n6");
  });

  it("a word that empties the group drops them, and a later word in it does not bring them back", async () => {
    const user = userEvent.setup();
    setup({ municipality: ["PVZL_BQT_XtL"], parked });
    const field = screen.getByRole("combobox");
    await user.clear(field);
    await user.type(field, "volvo ");
    expect(hrefOf(replaceMock.mock.calls.at(-1)).searchParams.has("parkedMunicipality")).toBe(false);
    await user.type(field, "solna ");
    const url = hrefOf(replaceMock.mock.calls.at(-1));
    expect(url.searchParams.get("municipality")).toBe("zHxw_uJZ_NNh");
    expect(url.searchParams.has("parkedMunicipality")).toBe(false);
  });

  it("an older own round trip arriving while a later commit is in flight does not bring them back", async () => {
    holdJobbNavigation();
    const user = userEvent.setup();
    const { rerender } = setup({ municipality: ["PVZL_BQT_XtL"], parked });
    const field = screen.getByRole("combobox");
    // c1: q=volvo, Göteborg kept, so the set-aside chip stays.
    await user.type(field, " volvo ");
    // c2: Göteborg removed, so the group empties and the chip is dropped.
    await user.clear(field);
    await user.type(field, "volvo ");
    // c1's round trip lands while c2 is still in flight.
    rerender(
      <Hero
        taxonomy={taxonomy}
        q="volvo"
        municipality={["PVZL_BQT_XtL"]}
        parked={parked}
      />,
    );
    // c3: a word in the emptied group.
    await user.type(field, "solna ");
    const url = hrefOf(replaceMock.mock.calls.at(-1));
    expect(url.searchParams.get("municipality")).toBe("zHxw_uJZ_NNh");
    expect(url.searchParams.has("parkedMunicipality")).toBe(false);
  });

  // code-reviewer Minor 7 (PR #2370 re-check): a commit with unchanged filters replaces the URL
  // with itself, so no props ever answer it. Two of them must not leave an entry that makes a later
  // delivery changing only the set-aside chips read as pending, or the next commit writes them back.
  it("two no-op commits do not stop a later delivery of only new set-aside chips being adopted", async () => {
    const user = userEvent.setup();
    const props = {
      taxonomy,
      q: "volvo",
      occupationGroup: [],
      occupationName: [],
      region: [],
      municipality: ["PVZL_BQT_XtL"],
      remote: false,
      junior: false,
      employmentType: [],
      worktimeExtent: [],
      matchGrades: [],
      employer: [],
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
      sortBy: "PublishedAtDesc" as const,
    };
    const { rerender } = render(
      <Hero {...props} parked={{ ...parked, municipality: ["zHxw_uJZ_NNh"] }} />,
    );
    const field = screen.getByRole("combobox");
    await user.click(field);
    await user.keyboard("{Enter}");
    await user.keyboard("{Enter}");
    // Same filters, only the set-aside chips differ: the URL no longer sets Solna aside.
    rerender(<Hero {...props} parked={parked} />);
    await user.type(field, " lastbil ");
    const url = hrefOf(replaceMock.mock.calls.at(-1));
    expect(url.searchParams.get("q")).toContain("lastbil");
    expect(url.searchParams.get("parkedMunicipality")).toBe("AvNB_uwa_6n6");
  });

  it("the no-JS form carries them as one joined hidden input", () => {
    const { container } = setup({ municipality: ["PVZL_BQT_XtL"], parked });
    expect(
      container.querySelectorAll('input[type="hidden"][name="parkedMunicipality"]'),
    ).toHaveLength(1);
    expect(
      container.querySelector('input[type="hidden"][name="parkedMunicipality"]'),
    ).toHaveValue("AvNB_uwa_6n6");
  });

  // #2395 — a set-aside Distans is a flag, like Distans itself.
  it("the no-JS form carries a set-aside Distans, and none beside an active one", () => {
    const setAside = { ...parked, remote: true };
    const { container, unmount } = setup({ municipality: ["PVZL_BQT_XtL"], parked: setAside });
    expect(container.querySelector('input[type="hidden"][name="parkedDistans"]')).toHaveValue("on");
    expect(container.querySelector('input[name="distans"]')).toBeNull();
    unmount();
    const active = setup({ municipality: ["PVZL_BQT_XtL"], remote: true, parked: setAside });
    expect(active.container.querySelector('input[name="parkedDistans"]')).toBeNull();
    expect(active.container.querySelector('input[name="distans"]')).toHaveValue("on");
  });
});

describe("JobbHeroSearch — degraderad taxonomi", () => {
  it("utan träd blir orden fritext-q", async () => {
    const user = userEvent.setup();
    render(
      <Hero
        taxonomy={null}
      />,
    );
    await user.type(screen.getByRole("combobox"), "göteborg ");
    expect(replaceMock).toHaveBeenCalledWith("/jobb?q=g%C3%B6teborg", {
      scroll: false,
    });
  });
});

// #419 pt6 (Klas + CTO A1) — "Spara sökningen"-länken för typeahead-komponerade
// (icke-committade) sök. Visas när ett sparbart sök inte committats med intent;
// klick sparar sökningen via Server Actionen (#2285) + visar en kort inline-bekräftelse;
// länken återkommer när söket redigeras igen.
describe("JobbHeroSearch — 'Spara sökningen'-länk (#419 pt6)", () => {
  // #2199 PR 2b — offered only when the backend admits the search; a refusal (a personnummer, a
  // religious occupation) or a verdict that has not come back yet offers nothing, and changes no copy.
  // #2366 — a lens click is view-state over the same search and stores nothing (ADR 0060), so it
  // neither hides the offer nor makes one.
  it("a lens click in the chip panel leaves the offer to save as it was", () => {
    const props = {
      taxonomy,
      q: "utvecklare",
      occupationGroup: [],
      occupationName: [],
      region: [],
      municipality: ["PVZL_BQT_XtL", "zHxw_uJZ_NNh"],
      remote: false,
      junior: false,
      employmentType: [],
      worktimeExtent: [],
      matchGrades: [],
      employer: [],
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
      sortBy: "PublishedAtDesc" as const,
    };
    const { rerender } = render(<Hero {...props} />);
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
    rerender(
      <Hero
        {...props}
        municipality={["PVZL_BQT_XtL"]}
        parked={{
          region: [],
          municipality: ["zHxw_uJZ_NNh"],
          occupationGroup: [],
          occupationName: [],
          employmentType: [],
          remote: false,
        }}
      />,
    );
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
  });

  // #2373 — what decides is whether the search is in Senaste sökningar, never how it got on screen.
  // Until then every change from outside the field hid the button, a filter pick included, which
  // stores nothing.
  it("offers a search that arrived from outside the field and is in no list", () => {
    const { rerender } = render(<Hero taxonomy={taxonomy} q="utvecklare" />);
    rerender(<Hero taxonomy={taxonomy} q="utvecklare" municipality={["PVZL_BQT_XtL"]} />);
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
  });

  it("offers nothing for a search Senaste sökningar already holds, and offers it once removed there", () => {
    const listed = [recentSearch({ q: "utvecklare", municipalityList: ["PVZL_BQT_XtL"] })];
    const search = { taxonomy, q: "utvecklare", municipality: ["PVZL_BQT_XtL"] };
    const { rerender } = render(<Hero taxonomy={taxonomy} recentSearches={listed} />);
    rerender(<Hero {...search} recentSearches={listed} />);
    expect(screen.queryByRole("button", { name: "Spara sökningen" })).toBeNull();
    rerender(<Hero {...search} recentSearches={[]} />);
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
  });

  it("a lens click in a listed search offers nothing", () => {
    const listed = [recentSearch({ municipalityList: ["PVZL_BQT_XtL", "zHxw_uJZ_NNh"] })];
    const { rerender } = render(
      <Hero taxonomy={taxonomy} municipality={["PVZL_BQT_XtL", "zHxw_uJZ_NNh"]} recentSearches={listed} />,
    );
    expect(screen.queryByRole("button", { name: "Spara sökningen" })).toBeNull();
    rerender(
      <Hero
        taxonomy={taxonomy}
        municipality={["PVZL_BQT_XtL"]}
        parked={{ ...EMPTY_PARKED, municipality: ["zHxw_uJZ_NNh"] }}
        recentSearches={listed}
      />,
    );
    expect(screen.queryByRole("button", { name: "Spara sökningen" })).toBeNull();
  });

  // code-reviewer Major 1 (PR #2372): a lens click that drops a covered name is still a lens click.
  // The props follow page.tsx: each render's parents come from the labels read for that render's
  // URL, so the second render, whose URL no longer holds the name, has none for it.
  it("a lens click that drops a name its active group covers leaves the offer to save as it was", () => {
    const props = {
      taxonomy,
      q: "utvecklare",
      occupationGroup: ["MVqp_eS8_kDZ"],
      occupationName: ["z5AM_ayf_WcL"],
      region: [],
      municipality: [],
      remote: false,
      junior: false,
      employmentType: [],
      worktimeExtent: [],
      matchGrades: [],
      employer: [],
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
      sortBy: "PublishedAtDesc" as const,
      parents: { z5AM_ayf_WcL: "MVqp_eS8_kDZ" },
    };
    const { rerender } = render(<Hero {...props} />);
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
    rerender(<Hero {...props} occupationName={[]} parents={{}} />);
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
  });

  // #2395 — Distans is an Ort value, so a click that sets aside or brings back only Distans is a
  // lens click too, though only `remote` changes.
  it("a lens click that moves only Distans leaves the offer to save as it was", () => {
    const parkedOf = (remote: boolean) => ({
      region: [],
      municipality: ["zHxw_uJZ_NNh"],
      occupationGroup: [],
      occupationName: [],
      employmentType: [],
      remote,
    });
    const props = {
      taxonomy,
      q: "utvecklare",
      occupationGroup: [],
      occupationName: [],
      region: [],
      municipality: ["PVZL_BQT_XtL"],
      remote: true,
      junior: false,
      employmentType: [],
      worktimeExtent: [],
      matchGrades: [],
      employer: [],
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
      sortBy: "PublishedAtDesc" as const,
      parked: parkedOf(false),
    };
    const { rerender } = render(<Hero {...props} />);
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
    rerender(<Hero {...props} remote={false} parked={parkedOf(true)} />);
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
    rerender(<Hero {...props} />);
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
  });

  it("a lens click that moves only Distans leaves the text as typed", async () => {
    const parkedOf = (remote: boolean) => ({
      region: [],
      municipality: ["zHxw_uJZ_NNh"],
      occupationGroup: [],
      occupationName: [],
      employmentType: [],
      remote,
    });
    const props = {
      taxonomy,
      q: "utvecklare",
      occupationGroup: [],
      occupationName: [],
      region: [],
      municipality: ["PVZL_BQT_XtL"],
      remote: true,
      junior: false,
      employmentType: [],
      worktimeExtent: [],
      matchGrades: [],
      employer: [],
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
      sortBy: "PublishedAtDesc" as const,
      parked: parkedOf(false),
    };
    const user = userEvent.setup();
    const { rerender } = render(<Hero {...props} />);
    const input = screen.getByRole("combobox");
    await user.type(input, " jav");
    const typed = (input as HTMLInputElement).value;
    rerender(<Hero {...props} remote={false} parked={parkedOf(true)} />);
    expect(input).toHaveValue(typed);
    rerender(<Hero {...props} />);
    expect(input).toHaveValue(typed);
  });

  it("offers no save when the backend's verdict for the search is no", () => {
    isStorableMock.mockImplementation(() => false);
    setup({ q: "utvecklare" });
    expect(screen.queryByRole("button", { name: "Spara sökningen" })).toBeNull();
    expect(screen.queryByText("Sökningen är sparad i Senaste sökningar")).toBeNull();
  });

  it("asks about the search it shows", () => {
    setup({ q: "utvecklare" });
    expect(isStorableMock).toHaveBeenLastCalledWith(
      expect.objectContaining({ q: "utvecklare" }),
    );
  });

  // The search it shows is the last one it committed, not the one it was mounted with: during the
  // transition the mounted props still name the previous search, whose yes would offer a save the
  // backend then refuses.
  it("asks about the search after a live edit, not the one it was mounted with", async () => {
    const user = userEvent.setup();
    isStorableMock.mockImplementation((s) => (s as { q?: string }).q === "utvecklare");
    setup({ q: "utvecklare" });
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();

    await user.type(screen.getByRole("combobox"), " imam ");

    expect(screen.queryByRole("button", { name: "Spara sökningen" })).toBeNull();
    expect(isStorableMock).toHaveBeenLastCalledWith(
      expect.objectContaining({ q: "utvecklare imam" }),
    );
  });

  // design-reviewer, round 1 on #2243: the receipt claims the search was stored, so it waits for the
  // answer; a rate limit or an error answers no and stores nothing (#2285: the action's answer).
  it("confirms nothing, visibly or aloud, until the answer says it was stored", async () => {
    const user = userEvent.setup();
    let answer: (value: { stored: boolean }) => void = () => {};
    captureMock.mockImplementation(
      () => new Promise<{ stored: boolean }>((resolve) => (answer = resolve)),
    );
    setup({ q: "utvecklare" });

    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    expect(screen.queryByText("Sökningen är sparad i Senaste sökningar")).toBeNull();

    await act(async () => answer({ stored: true }));
    expect(
      screen.getAllByText("Sökningen är sparad i Senaste sökningar").length,
    ).toBeGreaterThan(0);
    // Heard as well as seen: the visible receipt is aria-hidden and has no role, so a status
    // region carrying the text is the announcement.
    expect(
      screen.getAllByRole("status").some((region) =>
        region.textContent?.includes("Sökningen är sparad i Senaste sökningar"),
      ),
    ).toBe(true);
  });

  // #2285 — a save that did not go through says so, seen and heard, and offers the button again.
  it("says a save did not go through and offers the button again", async () => {
    const user = userEvent.setup();
    captureMock.mockImplementation(async () => ({ stored: false }));
    setup({ q: "utvecklare" });

    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));

    expect(
      await screen.findByRole("button", { name: "Spara sökningen" }),
    ).toBeInTheDocument();
    expect(
      screen.getAllByText("Sökningen kunde inte sparas. Försök igen.").length,
    ).toBeGreaterThan(0);
    expect(
      screen.getAllByRole("status").some((region) =>
        region.textContent?.includes("Sökningen kunde inte sparas. Försök igen."),
      ),
    ).toBe(true);
    expect(screen.queryByText("Sökningen är sparad i Senaste sökningar")).toBeNull();
  });

  // #2285 (code-reviewer Minor 3) — a call that never answers (a network failure, an action id a deploy
  // retired) is a save that did not go through, not one left waiting.
  it("treats a rejected save as one that did not go through", async () => {
    const user = userEvent.setup();
    captureMock.mockImplementation(() => Promise.reject(new Error("network")));
    setup({ q: "utvecklare" });

    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));

    expect(
      await screen.findByRole("button", { name: "Spara sökningen" }),
    ).toBeInTheDocument();
    expect(
      screen.getAllByText("Sökningen kunde inte sparas. Försök igen.").length,
    ).toBeGreaterThan(0);
  });

  // design-reviewer, PR #2321 Blocker 1 (WCAG 4.1.3).
  it("announces a second failed save as well as the first", async () => {
    const user = userEvent.setup();
    let answer: (value: { stored: boolean }) => void = () => {};
    captureMock.mockImplementation(
      () => new Promise<{ stored: boolean }>((resolve) => (answer = resolve)),
    );
    setup({ q: "utvecklare" });
    const announced = () =>
      screen
        .getAllByRole("status")
        .some((region) =>
          region.textContent?.includes("Sökningen kunde inte sparas. Försök igen."),
        );

    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    await act(async () => answer({ stored: false }));
    expect(announced()).toBe(true);

    await user.click(await screen.findByRole("button", { name: "Spara sökningen" }));
    expect(announced()).toBe(false);

    await act(async () => answer({ stored: false }));
    expect(announced()).toBe(true);
  });

  // design-reviewer, PR #2321 Major 2.
  it("clears a failed save's line when the search is run again", async () => {
    const user = userEvent.setup();
    captureMock.mockImplementation(async () => ({ stored: false }));
    setup({ q: "utvecklare" });

    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    await screen.findByRole("button", { name: "Spara sökningen" });
    captureMock.mockImplementation(async () => ({ stored: true }));
    await user.click(screen.getByRole("button", { name: /^Sök/ }));

    expect(screen.queryByText("Sökningen kunde inte sparas. Försök igen.")).toBeNull();
  });

  // design-reviewer, PR #2321 Major 2.
  it("never shows the receipt beside the button after a search that was not stored", async () => {
    const user = userEvent.setup();
    setup({ q: "utvecklare" });

    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    expect(
      (await screen.findAllByText("Sökningen är sparad i Senaste sökningar")).length,
    ).toBeGreaterThan(0);
    captureMock.mockImplementation(async () => ({ stored: false }));
    await user.click(screen.getByRole("button", { name: /^Sök/ }));

    expect(
      await screen.findByRole("button", { name: "Spara sökningen" }),
    ).toBeInTheDocument();
    expect(screen.queryByText("Sökningen är sparad i Senaste sökningar")).toBeNull();
  });

  // The button follows the sort, so the line from before the change can no longer stand beside it.
  it.each([
    ["a failed save", false, "Sökningen kunde inte sparas. Försök igen."],
    ["a save", true, "Sökningen är sparad i Senaste sökningar"],
  ])("clears the line of %s when the sort changes", async (_name, stored, line) => {
    const user = userEvent.setup();
    captureMock.mockImplementation(async () => ({ stored }));
    render(
      <JobbPage urlState={{ q: "utvecklare" }}>
        <JobbHeroSearch taxonomy={taxonomy} />
        <Change to={{ sortBy: "ExpiresAtAsc" }} />
      </JobbPage>,
    );
    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    expect((await screen.findAllByText(line)).length).toBeGreaterThan(0);

    await user.click(screen.getByRole("button", { name: "Ändra" }));
    expect(screen.queryByText(line)).toBeNull();
  });

  it("does not report a save on the search with another sort, chosen before the answer came", async () => {
    const user = userEvent.setup();
    let answer: (value: { stored: boolean }) => void = () => {};
    captureMock.mockImplementation(
      () => new Promise<{ stored: boolean }>((resolve) => (answer = resolve)),
    );
    render(
      <JobbPage urlState={{ q: "utvecklare" }}>
        <JobbHeroSearch taxonomy={taxonomy} />
        <Change to={{ sortBy: "ExpiresAtAsc" }} />
      </JobbPage>,
    );
    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    await user.click(screen.getByRole("button", { name: "Ändra" }));
    await act(async () => answer({ stored: true }));

    expect(screen.queryByText("Sökningen är sparad i Senaste sökningar")).toBeNull();
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
  });

  // design-reviewer, PR #2321 Major 3; the height itself is rendered in recent-search-capture.spec.ts.
  it("marks a retry's wait so it keeps the failure's height", async () => {
    const user = userEvent.setup();
    let answer: (value: { stored: boolean }) => void = () => {};
    captureMock.mockImplementation(
      () => new Promise<{ stored: boolean }>((resolve) => (answer = resolve)),
    );
    const { container } = setup({ q: "utvecklare" });
    const slot = () => container.querySelector(".jp-hero__searchsaveslot");

    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    expect(slot()).not.toHaveClass("jp-hero__searchsaveslot--retry");
    await act(async () => answer({ stored: false }));

    await user.click(await screen.findByRole("button", { name: "Spara sökningen" }));
    expect(slot()).toHaveClass("jp-hero__searchsaveslot--retry");
  });

  // #2285 — a search the hero did not commit itself (a recent search, a toolbar chip) is still the one the
  // answer is for, so its save confirms.
  it("confirms a save of a search that arrived from outside the hero", async () => {
    const user = userEvent.setup();
    const props = {
      taxonomy,
      q: "utvecklare",
      occupationGroup: [] as string[],
      occupationName: [],
      region: [] as string[],
      municipality: [] as string[],
      remote: false,
      junior: false,
      employmentType: [] as string[],
      worktimeExtent: [] as string[],
      matchGrades: [] as string[],
      employer: [],
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
      sortBy: "PublishedAtDesc" as const,
    };
    const { rerender } = render(<Hero {...props} />);
    rerender(<Hero {...props} q="" municipality={["PVZL_BQT_XtL"]} />);
    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));

    expect(
      (await screen.findAllByText("Sökningen är sparad i Senaste sökningar")).length,
    ).toBeGreaterThan(0);
  });

  // The button unmounts on the click, so focus moves to the control before it rather than to <body>.
  it("moves focus to the search button after the click", async () => {
    const user = userEvent.setup();
    setup({ q: "utvecklare" });

    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));

    expect(document.activeElement).toBe(screen.getByRole("button", { name: /Sök/ }));
  });

  // design-reviewer, 2b plan read: the action waits for the verdict, so its line is held whether or
  // not it is offered, and nothing below it moves when it arrives.
  it("holds the save line for a savable search whether or not it is offered", () => {
    isStorableMock.mockImplementation(() => false);
    const { container } = setup({ q: "utvecklare" });
    const slot = container.querySelector(".jp-hero__searchsaveslot");
    expect(slot).not.toBeNull();
    expect(slot).toBeEmptyDOMElement();
  });

  it("holds no save line when there is nothing to save", () => {
    const { container } = setup();
    expect(container.querySelector(".jp-hero__searchsaveslot")).toBeNull();
  });

  it("visar länken för en sparbar sökning som laddats från en länk", () => {
    setup({ q: "utvecklare" });
    expect(
      screen.getByRole("button", { name: "Spara sökningen" }),
    ).toBeInTheDocument();
  });

  it("döljer länken efter en avsiktlig sökning (Enter)", async () => {
    const user = userEvent.setup();
    setup({ q: "utvecklare" });
    await user.type(screen.getByRole("combobox"), "{Enter}");
    expect(
      screen.queryByRole("button", { name: "Spara sökningen" }),
    ).toBeNull();
  });

  // #2074 — a company link's search holds only the employer, and the backend can store it.
  it("offers Spara sökningen for a search that carries only an employer", () => {
    setup({ employer: ["5566010101"] });
    expect(screen.getByRole("button", { name: "Spara sökningen" })).toBeInTheDocument();
  });

  // A sole trader's organisation number is a personnummer: the backend answers no, and the hero follows it.
  it("offers no save for an employer the backend does not store", () => {
    isStorableMock.mockImplementation(() => false);
    setup({ employer: ["8112189876"] });
    expect(screen.queryByRole("button", { name: "Spara sökningen" })).toBeNull();
    expect(isStorableMock).toHaveBeenLastCalledWith(
      expect.objectContaining({ employer: ["8112189876"] }),
    );
  });

  it("holds no save line for a search that carries only the junior filter, which is never stored", () => {
    const { container } = setup({ junior: true });
    expect(container.querySelector(".jp-hero__searchsaveslot")).toBeNull();
  });

  it("döljer länken när det inte finns något sparbart sök (tomt)", () => {
    setup();
    expect(
      screen.queryByRole("button", { name: "Spara sökningen" }),
    ).toBeNull();
  });

  it("klick sparar sökningen på skärmen via actionen, utan navigering, + bekräftelse + länken försvinner", async () => {
    const user = userEvent.setup();
    setup({ q: "utvecklare" });
    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    expect(captureMock).toHaveBeenCalledTimes(1);
    expect(captureMock).toHaveBeenCalledWith(expect.objectContaining({ q: "utvecklare" }));
    expect(replaceMock).not.toHaveBeenCalled();
    // Bekräftelsen visas (synlig span + den persistenta sr-only-annonsen bär samma
    // text → två noder; findAllByText undviker multiple-match-fel).
    expect(
      (await screen.findAllByText("Sökningen är sparad i Senaste sökningar")).length,
    ).toBeGreaterThan(0);
    expect(
      screen.queryByRole("button", { name: "Spara sökningen" }),
    ).toBeNull();
  });

  it("länken återkommer när användaren redigerar söket efter att ha sparat", async () => {
    const user = userEvent.setup();
    setup({ q: "utvecklare" });
    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    expect(
      screen.queryByRole("button", { name: "Spara sökningen" }),
    ).toBeNull();
    // Live-delta (typa en term + avgränsare) → osparat igen → länken åter.
    await user.type(screen.getByRole("combobox"), "göteborg ");
    expect(
      screen.getByRole("button", { name: "Spara sökningen" }),
    ).toBeInTheDocument();
  });

  it("omrendering efter spara: länken förblir borta (own-roundtrip, ingen re-init)", async () => {
    // nextjs-ui M2 — after the save the page delivers the same search again (the re-render a stored
    // search revalidates, #2285).
    const user = userEvent.setup();
    const props = {
      taxonomy,
      q: "utvecklare",
      occupationGroup: [] as string[],
      occupationName: [],
      region: [] as string[],
      municipality: [] as string[],
      remote: false,
      junior: false,
      employmentType: [] as string[],
      worktimeExtent: [] as string[],
      matchGrades: [] as string[],
      employer: [],
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
      sortBy: "PublishedAtDesc" as const,
    };
    const { rerender } = render(<Hero {...props} />);
    await user.click(screen.getByRole("button", { name: "Spara sökningen" }));
    expect(
      screen.queryByRole("button", { name: "Spara sökningen" }),
    ).toBeNull();
    rerender(<Hero {...props} />);
    expect(
      screen.queryByRole("button", { name: "Spara sökningen" }),
    ).toBeNull();
  });
});

describe("JobbHeroSearch — no-JS bär Distans (#551 punkt 4)", () => {
  // Den TREDJE producenten av dessa params, och den enda som inte kan anropa en
  // URL-byggare: en native GET ersätter hela query-strängen. Den konstruerar
  // heller ingen JobbUrlState, så required-fältet på typen kunde inte fånga
  // den — därför denna pin.
  it("committad distans blir en hidden input, så en native GET inte raderar den", () => {
    const { container } = setup({ q: "volvo", remote: true });
    const input = container.querySelector('input[name="distans"]');
    expect(input).not.toBeNull();
    expect(input).toHaveAttribute("value", "on");
  });

  it("utan distans skrivs INGEN input (frånvaro = av, ren URL)", () => {
    const { container } = setup({ q: "volvo", remote: false });
    expect(container.querySelector('input[name="distans"]')).toBeNull();
  });
});

describe("JobbHeroSearch — the junior filter (#2261)", () => {
  it("a committed junior filter is a hidden input, so a native GET keeps it", () => {
    const { container } = setup({ q: "volvo", junior: true });
    const input = container.querySelector('input[name="junior"]');
    expect(input).not.toBeNull();
    expect(input).toHaveAttribute("value", "on");
  });

  it("without the filter there is no input", () => {
    const { container } = setup({ q: "volvo", junior: false });
    expect(container.querySelector('input[name="junior"]')).toBeNull();
  });

  it("an external junior change survives the next text commit", async () => {
    const user = userEvent.setup();
    const { rerender } = setup();
    rerender(
      <Hero
        taxonomy={taxonomy}
        junior={true}
      />,
    );
    await user.type(screen.getByRole("combobox"), "volvo ");
    expect(replaceMock).toHaveBeenLastCalledWith("/jobb?junior=on&q=volvo", {
      scroll: false,
    });
  });
});

// The toggles are set in the filter row; the field only carries them. Without this, typing a word
// brought applied ads back and switched matching on again.
describe("JobbHeroSearch — the view toggles", () => {
  const TOGGLES = [
    [{ matchningOff: true }, "matchning", "off"],
    [{ includeRelated: true }, "relaterade", "on"],
    [{ hideApplied: true }, "doljAnsokta", "on"],
    [{ onlyMatched: true }, "baraMatchade", "on"],
  ] as const;

  it.each(TOGGLES)("a typed word keeps %o", async (toggle, param, value) => {
    const user = userEvent.setup();
    setup(toggle);
    await user.type(screen.getByRole("combobox"), "volvo ");
    expect(replaceMock).toHaveBeenLastCalledWith(`/jobb?${param}=${value}&q=volvo`, {
      scroll: false,
    });
  });

  it.each(TOGGLES)("clearing the field keeps %o", async (toggle, param, value) => {
    const user = userEvent.setup();
    setup({ q: "volvo", ...toggle });
    await user.click(screen.getByRole("button", { name: "Rensa sökfältet" }));
    expect(replaceMock).toHaveBeenLastCalledWith(`/jobb?${param}=${value}`, { scroll: false });
  });

  // The filters are the same, so only the toggle tells the two searches apart.
  it.each(TOGGLES)("a word typed after the filter row set %o keeps it", async (toggle, param, value) => {
    const user = userEvent.setup();
    const { rerender } = setup();
    const off = {
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
    };
    const hero = (toggles: typeof off) => (
      <Hero
        taxonomy={taxonomy}
        {...toggles}
      />
    );
    rerender(hero({ ...off, ...toggle }));
    await user.type(screen.getByRole("combobox"), "volvo ");
    expect(replaceMock).toHaveBeenLastCalledWith(`/jobb?${param}=${value}&q=volvo`, {
      scroll: false,
    });

    // And switched off again there, the next word does not bring it back.
    rerender(hero(off));
    await user.type(screen.getByRole("combobox"), "saab ");
    expect(String(replaceMock.mock.calls.at(-1)?.[0])).not.toContain(param);
  });

  it.each(TOGGLES)("the no-JS form carries %o as a hidden input", (toggle, param, value) => {
    const { container } = setup({ q: "volvo", ...toggle });
    const inputs = container.querySelectorAll(`input[type="hidden"][name="${param}"]`);
    expect(inputs).toHaveLength(1);
    expect(inputs[0]).toHaveValue(value);
  });

  it("the no-JS form has no input for a toggle at its default", () => {
    const { container } = setup({ q: "volvo" });
    for (const [, param] of TOGGLES)
      expect(container.querySelector(`input[name="${param}"]`)).toBeNull();
  });
});

describe("JobbHeroSearch — the occupation-name axis (#2199)", () => {
  // A name is picked in the Yrke popover and is never written as text, so this
  // component must carry it through every commit and through the no-JS form.
  const NAME = "z5AM_ayf_WcL";

  it("an external name pick survives the next text commit", async () => {
    const user = userEvent.setup();
    const { rerender } = setup();
    rerender(
      <Hero
        taxonomy={taxonomy}
        occupationName={[NAME]}
      />,
    );
    await user.type(screen.getByRole("combobox"), "volvo ");
    expect(replaceMock).toHaveBeenLastCalledWith(
      `/jobb?occupationName=${NAME}&q=volvo`,
      { scroll: false },
    );
  });

  it("never writes the name into the field", () => {
    setup({ occupationName: [NAME] });
    expect(screen.getByRole("combobox")).toHaveValue("");
  });

  it("carries the names in one joined hidden input for the no-JS form", () => {
    const { container } = setup({ occupationName: [NAME, "1jm3_XFQ_TdJ"] });
    const inputs = container.querySelectorAll(
      'input[type="hidden"][name="occupationName"]',
    );
    expect(inputs).toHaveLength(1);
    expect(inputs[0]).toHaveValue(`${NAME}.1jm3_XFQ_TdJ`);
  });

  it("offers Spara sökningen for a search that carries only a name", () => {
    setup({ occupationName: [NAME] });
    expect(
      screen.getByRole("button", { name: "Spara sökningen" }),
    ).toBeInTheDocument();
  });
});

// #1787 — the field is on screen and editable before React attaches to it. These cases
// start from the server's markup, edit it the way a person does, and then hydrate it, so
// the text's fate is decided by the component and not by how fast hydration happens.
describe("JobbHeroSearch — text typed before hydration (#1787)", () => {
  type HeroProps = ComponentProps<typeof Hero>;

  function heroProps(extra?: Partial<HeroProps>): HeroProps {
    return {
      taxonomy,
      q: "",
      occupationGroup: [],
      occupationName: [],
      region: [],
      municipality: [],
      remote: false,
      junior: false,
      employmentType: [],
      worktimeExtent: [],
      matchGrades: [],
      employer: [],
      matchningOff: false,
      includeRelated: false,
      hideApplied: false,
      onlyMatched: false,
      sortBy: "PublishedAtDesc",
      ...extra,
    };
  }

  function serverRender(props: HeroProps) {
    const container = document.createElement("div");
    container.innerHTML = renderToString(
      <NextIntlClientProvider
        locale="sv"
        messages={messages}
        timeZone="Europe/Stockholm"
      >
        <Hero {...props} />
      </NextIntlClientProvider>,
    );
    document.body.appendChild(container);
    const field = container.querySelector("#jobb-q");
    if (!(field instanceof HTMLInputElement))
      throw new Error("the server markup has no #jobb-q input");
    return { container, field };
  }

  function hydrate(container: HTMLElement, props: HeroProps) {
    render(<Hero {...props} />, { container, hydrate: true });
  }

  const submit = () =>
    userEvent.setup().click(screen.getByRole("button", { name: /^Sök/ }));

  it("keeps a term typed before hydration in the same field, and Sök searches it", async () => {
    const props = heroProps();
    const { container, field } = serverRender(props);
    field.value = "backend";

    hydrate(container, props);

    expect(screen.getByRole("combobox")).toBe(field);
    expect(field).toHaveValue("backend");
    await submit();
    expect(replaceMock).toHaveBeenCalledWith("/jobb?q=backend", {
      scroll: false,
    });
  });

  it("keeps the URL's filters when the server-rendered q was edited", async () => {
    const props = heroProps({ q: "java", municipality: ["PVZL_BQT_XtL"] });
    const { container, field } = serverRender(props);
    expect(field).toHaveValue("java");
    field.value = "java backend";

    hydrate(container, props);

    expect(screen.getByRole("combobox")).toHaveValue("java backend");
    await submit();
    expect(replaceMock).toHaveBeenCalledWith(
      "/jobb?municipality=PVZL_BQT_XtL&q=java+backend",
      { scroll: false },
    );
  });

  it("shows the search's mirror once hydrated when nothing was typed", () => {
    const props = heroProps({ q: "volvo", municipality: ["PVZL_BQT_XtL"] });
    const { container, field } = serverRender(props);

    hydrate(container, props);

    expect(screen.getByRole("combobox")).toBe(field);
    expect(field).toHaveValue("Göteborg volvo");
  });

  it("carries q in exactly one field before and after hydration", () => {
    const props = heroProps({ q: "volvo" });
    const { container, field } = serverRender(props);
    expect(container.querySelectorAll('[name="q"]')).toHaveLength(1);
    expect(field).toHaveAttribute("name", "q");

    hydrate(container, props);

    expect(field).not.toHaveAttribute("name");
    const qFields = container.querySelectorAll('[name="q"]');
    expect(qFields).toHaveLength(1);
    expect(qFields[0]).toHaveAttribute("type", "hidden");
    expect(qFields[0]).toHaveValue("volvo");
  });

  it("is a plain search field before hydration and becomes the combobox in place", () => {
    const props = heroProps();
    const { container, field } = serverRender(props);
    expect(field).toHaveAttribute("type", "search");
    expect(field).not.toHaveAttribute("role");
    expect(field).not.toHaveAttribute("aria-expanded");
    expect(field).not.toHaveAttribute("aria-controls");

    hydrate(container, props);

    expect(field).toHaveAttribute("role", "combobox");
    expect(field).toHaveAttribute("aria-expanded", "false");
  });
});

describe("JobbHeroSearch — minus-ord (#2143)", () => {
  it("ett minus-ord blir ett uteslutet q-ord och gör aldrig anspråk på orten", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "volvo -göteborg ");
    const [href] = replaceMock.mock.calls.at(-1) ?? [];
    expect(String(href)).toBe("/jobb?q=volvo+-g%C3%B6teborg");
    expect(String(href)).not.toContain("municipality=");
  });

  it("hjälpraden säger hur man utesluter ett ord", () => {
    setup();
    expect(helpLine()).toMatch(/Skriv minus före ett ord för att utesluta det/);
  });

  it("ett sjätte uteslutet ord vägras med en notis och står kvar i fältet", async () => {
    const user = userEvent.setup();
    setup();
    const input = screen.getByRole("combobox");
    await user.type(input, "-aa -bb -cc -dd -ee -ff ");
    const [href] = replaceMock.mock.calls.at(-1) ?? [];
    expect(String(href)).toBe("/jobb?q=-aa+-bb+-cc+-dd+-ee");
    expect(noticeLine()).toMatch(/Du kan utesluta högst 5 ord/);
    expect(input).toHaveValue("-aa -bb -cc -dd -ee -ff ");
  });

  it("ett ord som utesluts frågar inte efter förslag", async () => {
    stubSuggest([{ kind: 2, conceptId: "PVZL_BQT_XtL", label: "Göteborg" }]);
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "-göte");
    // Longer than the 300 ms debounce, so a request would have gone out.
    await new Promise((resolve) => setTimeout(resolve, 500));
    expect(fetch).not.toHaveBeenCalled();
    expect(screen.queryByRole("option")).not.toBeInTheDocument();
  });

  it("efter vägran: tas en uteslutning bort i filterraden, läggs det vägrade ordet in vid nästa sökning", async () => {
    const user = userEvent.setup();
    const { rerender } = setup();
    const input = screen.getByRole("combobox");
    await user.type(input, "-aa -bb -cc -dd -ee -ff ");
    expect(noticeLine()).toMatch(/Du kan utesluta högst 5 ord/);

    const at = (q: string) => (
      <Hero
        taxonomy={taxonomy}
        q={q}
      />
    );
    // The own commit lands, then the toolbar's × removes "-aa" (an external change).
    rerender(at("-aa -bb -cc -dd -ee"));
    rerender(at("-bb -cc -dd -ee"));
    expect(input).toHaveValue("-bb -cc -dd -ee -ff");

    await user.keyboard("{Enter}");
    expect(replaceMock).toHaveBeenLastCalledWith(
      "/jobb?q=-bb+-cc+-dd+-ee+-ff",
      { scroll: false },
    );
  });

  it("ett uteslutet ord annonseras med sitt rena ord", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByRole("combobox"), "-deltid ");
    expect(screen.getByText("Uteslöt deltid")).toBeInTheDocument();
  });

  it("ett uteslutet ord i URL:en speglas tillbaka i fältet", () => {
    setup({ q: "volvo -deltid" });
    expect(screen.getByRole("combobox")).toHaveValue("volvo -deltid");
  });
});

describe("JobbHeroSearch — a word still being typed", () => {
  function renderTyping(search: Partial<JobbUrlState> = {}) {
    render(
      <JobbPage urlState={search}>
        <JobbHeroSearch taxonomy={taxonomy} />
        <Change to={{ municipality: ["PVZL_BQT_XtL"] }} />
      </JobbPage>,
    );
  }

  it("stays in the field when another control adds a filter, and is searched for at the next commit", async () => {
    const user = userEvent.setup();
    renderTyping({ q: "java" });
    await user.click(screen.getByRole("combobox"));
    await user.keyboard("{End} volvo");
    await user.click(screen.getByRole("button", { name: "Ändra" }));
    expect(screen.getByRole("combobox")).toHaveValue("Göteborg java volvo");
    expect(jobbRouter.push).toHaveBeenLastCalledWith("/jobb?municipality=PVZL_BQT_XtL&q=java", { scroll: false });

    await user.click(screen.getByRole("button", { name: /^Sök/ }));
    expect(replaceMock).toHaveBeenLastCalledWith("/jobb?municipality=PVZL_BQT_XtL&q=java+volvo", { scroll: false });
  });

  it("goes when a new address arrives from outside the page", async () => {
    const user = userEvent.setup();
    const { rerender } = setup();
    await user.type(screen.getByRole("combobox"), "volvo");
    rerender(<Hero taxonomy={taxonomy} municipality={["PVZL_BQT_XtL"]} />);
    expect(screen.getByRole("combobox")).toHaveValue("Göteborg");
  });
});
