import { expect, errors } from "@playwright/test";
import { loggedInTest } from "./helpers/session";
import { test as anonymousTest } from "./helpers/test";

const RUN_ID = Date.now();
const test = loggedInTest(RUN_ID);

// Sökytan är hero-sökningen (JobbHeroSearch/JobbHeroFilters): ett namngivet
// sökfält + "Sök", och Ort/Yrke/Filter-popovers. De tidigare selektorerna
// ("Sökord", "Sortering", "Återställ", en enda Filter-disclosure) speglade en
// äldre yta och hade aldrig körts i CI (#813). Scenariointentionen är bevarad:
// fältet är alltid synligt, väljarna är namn-baserade (aldrig råa SSYK-koder,
// ADR 0043), submit skriver ?q= och rensningen tar tillbaka oss till /jobb.
//
// "Sök" kräver { exact: true } — "Rensa sökfältet" substring-matchar annars
// samma namn (strict-mode-violation).
const SEARCH_FIELD_LABEL = "Sök efter yrke, arbetsgivare eller ort";

// The base `test`: a page of its own, outside the logged-in context the rest of the file shares.
anonymousTest.describe("/jobb — auth-gating", () => {
  anonymousTest("redirects to /logga-in when not signed in", async ({ page }) => {
    await page.goto("/jobb");
    await expect(page).toHaveURL(/\/logga-in/);
  });
});

anonymousTest.describe("/gast/jobb — modal dismissal", () => {
  for (const dismiss of ["escape", "close", "scrim", "back"] as const) {
    anonymousTest("returns focus to the title link after modal dismissal by " + dismiss, async ({ page }) => {
      await page.goto("/gast/jobb");
      const welcome = page.getByRole("dialog", { name: "Välkommen till demoläget", exact: true });
      await expect(welcome).toBeVisible();
      const refreshed = page.waitForResponse((response) =>
        response.request().method() === "GET" &&
        new URL(response.url()).pathname === "/gast/jobb" &&
        response.status() === 200
      );
      await welcome.getByRole("button", { name: "Börja utforska", exact: true }).click();
      await refreshed;
      await expect(welcome).toBeHidden();

      // GUEST_MOCK produces the list; the exact detail title pins findGuestJobAd admission.
      const opener = page.locator("a.jp-job__rowlink").first();
      await expect(opener).toBeVisible();
      const destination = await opener.getAttribute("href");
      if (!destination) throw new Error("The guest title link must have a destination.");
      const title = (await opener.innerText()).trim();
      expect(title).not.toBe("");
      const listUrl = page.url();
      await opener.focus();
      await page.keyboard.press("Enter");
      const dialog = page.getByRole("dialog", { name: title, exact: true });
      await expect(dialog).toBeVisible();
      await expect(dialog.getByRole("heading", { name: title, exact: true })).toBeVisible();
      await expect(page).toHaveURL(new URL(destination, listUrl).href);
      await expect(dialog.getByRole("button", { name: "Stäng", exact: true })).toBeFocused();
      if (dismiss === "escape") await page.keyboard.press("Escape");
      else if (dismiss === "close") await dialog.getByRole("button", { name: "Stäng", exact: true }).click();
      else if (dismiss === "scrim") await page.locator(".jp-modal-scrim").click({ position: { x: 1, y: 1 } });
      else await page.goBack();
      await expect(dialog).toBeHidden();
      await expect(page).toHaveURL(listUrl);
      await expect(opener).toBeFocused();
    });
  }
});

test.describe("/jobb — auth-gated rendering", () => {
  test("visar Jobb-rubriken", async ({ page }) => {
    await page.goto("/jobb");
    await expect(
      page.getByRole("heading", { name: "Sök jobb", level: 1 })
    ).toBeVisible();
  });

  test("visar sökytans alltid-synliga fält + filter-ytor", async ({ page }) => {
    await page.goto("/jobb");
    await expect(page.getByLabel(SEARCH_FIELD_LABEL)).toBeVisible();
    await expect(
      page.getByRole("button", { name: "Sök", exact: true })
    ).toBeVisible();
    for (const filter of ["Ort", "Yrke", "Filter"]) {
      await expect(
        page.getByRole("button", { name: filter, exact: true })
      ).toBeVisible();
    }
  });

  test("filter-popovern exponerar namn-baserade yrkes-/läns-väljare", async ({
    page,
  }) => {
    await page.goto("/jobb");

    // Civic-utility (ADR 0043): väljarna heter Yrkesområde/Yrkesgrupper och Län/Kommuner.
    // Rubrikerna ensamma är en svag assertion — den verkliga intentionen är att INGA RÅA
    // SSYK-KODER exponeras för användaren. Assertera den: ett alternativ får aldrig vara
    // en naken sifferkod. (Den gamla specen asserterade namngivna kontroller; ytan är
    // omgjord, men intentionen ska inte tappas på vägen.)
    await page.getByRole("button", { name: "Yrke", exact: true }).click();
    await expect(page.getByText("Yrkesområde", { exact: true })).toBeVisible();
    await expect(page.getByText("Yrkesgrupper", { exact: true })).toBeVisible();
    const yrkeOptions = await page
      .getByRole("dialog")
      .or(page.locator(".jp-hero-popover"))
      .last()
      .getByRole("checkbox")
      .or(page.getByRole("option"))
      .allInnerTexts();
    for (const label of yrkeOptions) {
      expect(label.trim()).not.toMatch(/^\d{4}$/);
    }
    await page.keyboard.press("Escape");

    await page.getByRole("button", { name: "Ort", exact: true }).click();
    await expect(page.getByText("Län", { exact: true })).toBeVisible();
    await expect(page.getByText("Kommuner", { exact: true })).toBeVisible();
  });

  test("submit av sökord uppdaterar URL till ?q=...", async ({ page }) => {
    await page.goto("/jobb");
    await page.getByLabel(SEARCH_FIELD_LABEL).fill("backend");
    await page.getByRole("button", { name: "Sök", exact: true }).click();
    await page.waitForURL(/\/jobb\?q=backend/);
  });

  // #2143 — ett minus-ord utesluter: det når URL:en som "-ord", gör aldrig anspråk på en ort,
  // och syns i filterraden som en uteslutning med eget borttagningsnamn.
  test("ett minus-ord utesluter och gör aldrig anspråk på orten (#2143)", async ({ page }) => {
    await page.goto("/jobb");
    await page.waitForLoadState("networkidle");
    await expect(page.getByText("Skriv minus före ett ord för att utesluta det")).toBeVisible();

    await page.getByLabel(SEARCH_FIELD_LABEL).fill("backend -göteborg");
    await page.getByRole("button", { name: "Sök", exact: true }).click();
    await page.waitForURL(/\/jobb\?q=backend\+-g%C3%B6teborg/);

    expect(page.url()).not.toContain("municipality=");
    await expect(
      page.getByRole("button", { name: "Ta bort det uteslutna ordet göteborg" }),
    ).toBeVisible();
  });

  // #2148 — ett ord lika med en omfattning/anställningsform blir filtertaggen, exakt som en ort;
  // det når URL:en som filtret och aldrig som ett sökord.
  test("ett ord lika med en omfattning blir filtertaggen, inte ett sökord (#2148)", async ({ page }) => {
    await page.goto("/jobb");
    await page.waitForLoadState("networkidle");

    await page.getByLabel(SEARCH_FIELD_LABEL).fill("heltid backend");
    await page.getByRole("button", { name: "Sök", exact: true }).click();
    await page.waitForURL(/worktimeExtent=/);

    expect(page.url()).not.toMatch(/q=[^&]*heltid/i);
    // #2366 — Omfattning is a row of the chip panel, and a group chip has no ×.
    await expect(
      page.getByRole("group", { name: "Omfattning", exact: true }).getByText("Heltid"),
    ).toBeVisible();
    await expect(page.getByRole("button", { name: "Ta bort sökordet backend" })).toBeVisible();
  });

  test("Rensa sökord och filter returnerar till /jobb", async ({ page }) => {
    await page.goto("/jobb?q=backend");
    await page
      .getByRole("button", { name: "Rensa sökord och filter" })
      .click();
    await page.waitForURL(/\/jobb$/);
  });

  // #823 — ERSÄTTER det borttagna "q=1 tecken ger felmeddelande"-testet (#813 raderade det
  // dokumenterat: copyn det asserterade fanns inte längre, och BETEENDET var trasigt —
  // ett enteckens sök gav ett tekniskt felkort). Här asserteras beteendet #823 skapar.
  //
  // Semantiken speglar backendens SearchQueryParser: ett för kort sökord används inte, men
  // frågan körs vidare på sina dimensioner. Alltså: inget felkort, och inget q i URL:en.
  test("ett enteckens sökord ger vägledning — inte ett tekniskt felkort (#823)", async ({
    page,
  }) => {
    await page.goto("/jobb");
    await page.waitForLoadState("networkidle");
    await page.getByLabel(SEARCH_FIELD_LABEL).fill("a");

    // SETTLA navigeringen på en signal som är FALSK vid t=0. Klicket triggar router.replace
    // (klient-side RSC-fetch); assertar man dessförinnan passerar de negativa påståendena
    // trivialt på första pollen. Ett `waitForURL`-predikat duger INTE här: URL:en får aldrig
    // något q i det här flödet, så predikatet är sant hela tiden och Playwright returnerar
    // direkt utan att vänta in någon navigering. (Jag skrev först precis det. code-reviewer
    // fångade det — sessionens sjätte assertion som inte kunde falla.)
    const rsc = page.waitForResponse(
      // pathname-exakt: `includes("/jobb")` hade även matchat /api/jobb/suggest,
      // /api/jobb/facet-counts och prod-chunkar under .../app/(app)/jobb/… — ofarligt just
      // här bara för att testet råkar skriva ETT tecken (suggest kräver två), vilket är tur,
      // inte konstruktion.
      (r) => new URL(r.url()).pathname === "/jobb" && r.status() === 200
    );
    await page.getByRole("button", { name: "Sök", exact: true }).click();
    await rsc;

    // Vägledningen står i hjälpraden. (Notistexten finns även i komponentens aria-live-
    // region — scopa till den SYNLIGA raden, annars strict-mode.)
    await expect(
      page.locator("p.jp-hero__searchhelp--notice")
    ).toContainText(/”a” är kortare än 2 tecken och används inte/);
    // Hjälptexten står kvar — notisen läggs TILL, den ersätter inte instruktionen.
    await expect(
      page.locator("p.jp-hero__searchhelp:not(.jp-hero__searchhelp--notice)")
    ).toContainText(/Ord blir taggar i filterraden/);
    // DEN BÄRANDE ASSERTIONEN — en BOUNDED WAIT PÅ DET DÅLIGA TILLSTÅNDET.
    //
    // Det goda utfallet är att ingenting händer med URL:en, och "ingenting händer" går inte
    // att assertera med en retrying-matcher: allt som pollar mot frånvaro passerar på första
    // försöket. Jag har nu gått i den fällan två gånger i rad — först ett waitForURL-predikat
    // som var INVARIANT, sedan ett "settlat" skalärt påstående som fortfarande låg FÖRE
    // router.replace (verifierat: under mutation föll testet på tomtillståndet, aldrig på
    // URL-raden). Vänd på det: vänta aktivt PÅ regressionen, med tak. Committas ett q löser
    // waitForURL och vi faller. Gör den det inte inom taket är frånvaron bevisad, inte antagen.
    const poisoned = await page
      .waitForURL(/[?&]q=/, { timeout: 5_000 })
      .then(() => true)
      // ENBART timeout betyder "ingen regression". En ovillkorlig catch hade svalt
      // page-closed, frame-detached och krascher och gjort dem till PASS (§5: ingen
      // catch-all utan åtgärd) — den sista otestade grenen i konstruktionen.
      .catch((e: unknown) => {
        if (e instanceof errors.TimeoutError) return false;
        throw e;
      });
    expect(poisoned, `q committades: ${page.url()}`).toBe(false);

    // Sekundära, medvetet svagare: "Inga jobb hittades" är redan synligt före klicket (tom
    // annons-DB) och React håller kvar det gamla trädet genom startTransition, så de kan
    // passera på det gamla trädet. De står kvar som beskrivning — inte som garanti.
    // #1505 — skopad till den SYNLIGA noden. Sedan tom-läget också annonseras genom sidans
    // live-region bär två element strängen, och en oskopad `getByText` är en strict-mode-
    // violation. Det är den synliga tom-ytan testet handlar om.
    await expect(page.locator(".jp-empty__title")).toBeVisible();
    await expect(
      page.getByText("Kunde inte ladda jobbannonser")
    ).toHaveCount(0);
  });

  // #823 — direktlänken. Klienten kan inte grinda en bokmärkt/handredigerad URL; page.tsx
  // klampar därför ett för kort q server-side (paritet med parsern). Utan den klampen
  // 400:ar backend och sidan målar teknisk-fel-kortet.
  test("direktlänk /jobb?q=a renderar träfflistan, inte ett felkort (#823)", async ({
    page,
  }) => {
    await page.goto("/jobb?q=a");
    // Positivt: träfflistans yta renderade (felkortet hade ersatt den). Testets NAMN lovar
    // det — då ska det också asserteras, inte bara frånvaron av felkortet.
    // #1505 — samma skopning som ovan: tom-läget bär nu strängen på två ställen.
    await expect(page.locator(".jp-empty__title")).toBeVisible();
    await expect(
      page.getByText("Kunde inte ladda jobbannonser")
    ).toHaveCount(0);
    // Och heron ärver inte det förgiftade q:t — fältet är tomt, så nästa sökning
    // skickar inte med "a" igen.
    await expect(page.getByLabel(SEARCH_FIELD_LABEL)).toHaveValue("");
  });

  test("nav-länk Jobb syns i layout", async ({ page }) => {
    await page.goto("/ansokningar");
    await expect(
      page.getByRole("navigation", { name: "Huvudnavigation" }).getByRole("link", { name: "Jobb" })
    ).toBeVisible();
  });
});
