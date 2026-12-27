# DESIGN.md — Jobbliggaren design system

> Pedagogisk inramning för Jobbliggarens civic-utility-design.
> Fullständiga specer finns i Claude Code-skills under `.claude/skills/jobbpilot-design-*`.
>
> **Huvudspec:** [`BUILD.md`](./BUILD.md)
> **Coding conventions:** [`CLAUDE.md`](./CLAUDE.md)

---

## 1. Design-filosofi

### 1.1 Grundprincip

Jobbliggaren är ett verktyg för stressade jobbsökare. UI:t ska signalera **tillit och pålitlighet**, inte imponera eller underhålla. Målet är att en 55-årig processoperatör i Alingsås som söker sitt nästa jobb ska känna att appen är byggd för att fungera, inte för att sälja.

Referenser som ska kännas i allt vi bygger:
- **GOV.UK Design System** — typografisk hierarki, content-first, minimal dekoration
- **Digg / Sveriges designsystem** — svensk myndighetsprecedent
- **1177 Vårdguiden** — trygg, läsbar, accessible
- **Stripe Dashboard** — datatäthet utan kaos
- **Mercury Bank** — utility över branding

Referenser som **inte** ska kännas:
- Vercel / Linear / Arc — för trendigt, för mycket "vibe"
- Notion — för lekfullt
- Default shadcn/ui ur-lådan — standard-AI-look

### 1.2 Do / don't (snabbkort)

| ✅ Ja | ❌ Nej |
|-------|--------|
| Ljus default + dark mode stöds (auto via `prefers-color-scheme` + manuell toggle) | Forcerad dark utan användarval |
| Mörkgrön accent (`--jp-accent-700`, ADR 0068) | Neon, lila, cyan-accenter |
| Rak svensk copy | Emojis, utropstecken, "Let's go!" |
| Tabeller och listor (**scoped undantag:** `/oversikt` är ett kort-rutnät, ADR 0140; adminöversikten `/admin`, ADR 0150) | Kort-layouter överallt |
| `border-radius` via `--jp-r-*` | Radier över `--jp-r-lg` |
| Muted statusfärger | Glow, drop shadow, glasmorfism |
| Breadcrumbs + hierarki | Flata sidor utan kontext |
| Systemfont/Source Sans 3 | Display-fonter, scripts |
| Content-first sidor (hero-bannern är en saklig sök-/orienterings-yta, ADR 0068) | Marketing-heros, vibey microcopy |
| Kvantifierad info | Vag "positiv" feedback |
| Bara text som bär information (§8, copy-täthet) | Förklaringar av det självklara, lugnande meningar |

---

## 2. Var finns vad?

Filosofi-sammanfattningar finns i denna fil. Fullständiga specer med tokens, varianter, kod och checklistor finns i skills:

| Område | Skill | Reference-filer |
|--------|-------|-----------------|
| Filosofi + do/don't + beslutramverk | `.claude/skills/jobbpilot-design-principles/SKILL.md` | — |
| Färg, typografi, spacing, radius, tokens | `.claude/skills/jobbpilot-design-tokens/SKILL.md` | tokens-full, contrast-table, dark-mode, theme-block |
| Komponenter (Button, Card, Table, Dialog…) | `.claude/skills/jobbpilot-design-components/SKILL.md` | variants-full, composition-examples |
| Svensk copy, microcopy, felkoder, locale | `.claude/skills/jobbpilot-design-copy/SKILL.md` | error-messages, microcopy-library, locale-formatting |
| Tillgänglighet (WCAG 2.1 AA) | `.claude/skills/jobbpilot-design-a11y/SKILL.md` | wcag-criteria, screen-reader-testing, testing-tools |

**Drift-skydd:** Sammanfattningarna §3–§9 är kurerade från skills-innehåll. När en skill uppdateras rättas sammanfattningen här i samma PR.

---

## 3. Färgsystem (sammanfattning)

Paletten är medvetet begränsad. Civic-produkter bygger tillit genom konsekvens — fler färger skapar kognitiv belastning. Kanon = `globals.css` (v3-neutraler + grön accent per ADR 0068); fullständiga värden i `jobbpilot-design-tokens`-skillen.

- **Accent (mörkgrön, ADR 0068):** `--jp-accent-800` `#15603F` fill (primärknapp, EJ dark-skiftad, vit text — aldrig ljus knapp/mörk text); `--jp-accent-700` `#15603F` light / `#6EE7A8` dark för länkar, aktiv nav, fokus **och indikator-barer för markerat/aktivt tillstånd** (`#6EE7A8` ALDRIG som fill); `--jp-accent-50` selektions-**fyllning** — 1,14:1 mot vitt i light, under 1.4.11:s 3:1. Ersätter tidigare blå/navy. Logo-marken (Sigillet, ADR 0070) bär grön skiva + guldsignatur `--jp-gold` `#E8C77B` — egen färgsättning utanför interaktions-accenten.
- **Hero-gradient (scoped undantag, ADR 0068):** `--jp-hero-gradient` (118° `#0B2A1E`→`#14503A`→`#1E6B4C`) ENBART på hero-banner-plattan/pagehero/landing-hero.
- **Fokus-tokenen är yt-scopad, indikator-tokenen är det inte (G1 + ADR 0068):** `--jp-focus` re-scopas till `#FFFFFF` på gradient-ytorna (`.jp-hero__plate`, `.jp-pagehero__inner`) så ringen syns mot grönt. En indikator som läser fokus-aliaset renderas vit inuti plattan (mätt 1,18:1 mot en markerad `--jp-surface-3`-rad, 1,00:1 mot en vit yta). `--jp-accent-700` re-deklareras per tema, och en yta som pinnar den (`[data-theme="dark"] .jp-header`) pinnar till sitt eget läsbara värde — aldrig bort.
- **CV-mall-accenter (scoped undantag, PR-8b / ADR 0096):** de fyra kuraterade accentfärgerna för mallbyggarens CV-render — Marinblå `#1E3A5F`, Skogsgrön `#15603F`, Vinröd `#7A2E35`, Grafit `#3A4451` — gäller ENBART den exporterade CV-PDF:en (rubriker/streck på ljusa mallar; hela sidopanel-bakgrunden i Mörk panel under vit text, Klas 2026-07-12 "panelfärg = vald accent"). App-UI:t behåller den enda gröna interaktions-accenten (ADR 0068) — CV:t är ett användardokument, inte app-chrome, så en kuraterad flerfärgspalett där är en medveten avgränsad avvikelse (samma slag av scoped undantag som hero-gradienten). Varje accent WCAG-AA-gardad som par mot vitt (≥4.5:1, Skogsgrön ljusast = 7.56:1) via `CvPalette`-fitnessfunktionen; slutna `CvAccentColor`-SmartEnum-värden, aldrig fri hex. Bor i renderaren (`Infrastructure/Resumes/Rendering/CvPalette`), inte i `globals.css` (ingen app-yta konsumerar dem).
- **Neutraler (v3, ADR 0052; ink-3 mörkad i #296):** ink `#0C1A2E` / `#455366` / `#4F5D72` (text-tertiary mörkad från `#7C8AA0` till en hög-kontrast slate-navy så all 11–12.5px metadata-text klarar WCAG AA — min 5.45:1, issue #296; ink-1/-2 oförändrade av G1), surfaces `#FFFFFF` / `#F4F6FA` / `#E8EDF4`, canvas `#F4F6FA` light / `#0B1525` dark (mörk navy-grå, inte svart), placeholder `#626B78` (WCAG-motiverad).
- **Always-light shell header:** its dark-theme scope pins the existing light success value as well as the light text, accent and focus values, so the new-today count remains green and readable on the white strip. The notifications panel inside it (`.jp-notif`, #1666) also pins the match-grade leaf ramp (`--jp-leaf-100/600/700/900`) and the followed axis (`--jp-follow`, `--jp-follow-bg`) to their light values, and its Stark chip keeps `--jp-on-fill` text, so a grade and the Bevakar tag read the same on the white panel in both themes. It pins the danger pair too (`--jp-danger`, `--jp-danger-bg`, and `--jp-danger-50/600/700` declared again against it, #2402), so "Rensa alla"'s confirm button reads the same on the white panel in both themes.
- **Statusfärger:** success `#16793B`, warning `#A34A06` (mörkad från `#B4540B` för 4.5:1 pill-text, issue #193), danger `#BE1B1B`, info `#1B5396` + bg-varianter — endast för status (aldrig dekoration); oförändrade av accentbytet.
- **Jobbkortets matchningsfärger (scoped undantag, Klas 2026-10-03, #1963, ADR 0076 Amendment 2026-10-03 (b)):** i annonsdetaljen (jobbmodalen och `/jobb/[id]`) bär statusfärgerna matchningens utfall. En dimensionsrad som matchar har `--jp-accent-50`-yta och `--jp-success` i ikon och statusord; delvis eller matchar inte har `--jp-warning-bg` och `--jp-warning`. Kompetenschips: matchar har `--jp-success-bg` och Check i `--jp-success`; meriterande eller övrigt som saknas har `--jp-warning-bg` och Minus i `--jp-warning`; `--jp-danger-bg` och X i `--jp-danger` ENBART för ett obligatoriskt krav som saknas. Sektionens notiser och vilotillståndet för "Markera som ansökt" bär info-blått, ansökt-axeln, med `--jp-info-border` som hover-fyllning. Ikon och ord bär alltid betydelsen, färgen förstärker (WCAG 1.4.1). Gäller ingen annan yta.
- **Minus-taggen på `/jobb` (scoped undantag, Klas 2026-10-12, #2148):** en tagg i filterraden för ett uteslutet ord (`-deltid`, `.jp-filterchip--excluded`) bär `--jp-warning-bg` som yta, `--jp-warning` som kant och text och ikonen Minus i stället för förstoringsglaset. Ingen ny token. Ikonen och det inledande minustecknet bär betydelsen, färgen förstärker (WCAG 1.4.1); taggens ×-knapp har samma varningsfärg och går till `--jp-ink-1` vid hover. Gäller ingen annan tagg: filtertaggar och plus-ord behåller den neutrala chippen.
- **Annonsutdragets tona (scoped undantag, ADR 0053 Amendment 2026-10-03):** när annonstexten i annonsdetaljen är avkortad och ihopfälld tonas utdragets nederkant ut med en gradientmask. Undantaget gäller även AGENTS.md §5:s gradientförbud, bara där, och når ingen annan yta.
- **`/oversikt`-kortens fyllning och kant (scoped undantag, ADR 0140):** korten på Översikten tintas per axel — accent (`--jp-accent-50`/`-100`), bevakad (`--jp-follow-bg` + ny `--jp-follow-border` `#C5DDE1` light / `#245059` dark) och info (`--jp-info-bg` + ny `--jp-info-border` `#C5D8F0` / `#2E4F7E`) — och bär EN solid knapp var i axelns fyllning: `--jp-accent-800`, ny `--jp-follow-fill` `#3E6C74` (hover `--jp-follow-hover` `#2F5860`) och ny `--jp-info-fill` `#1B5396` (hover `--jp-info-hover` `#164478`). Fyllnings- och hover-tokens dark-skiftas ALDRIG (knapp-kontraktet, vit text ≥ 5,83:1 i båda teman); kant-tokens är dekorativa hairlines (1,2:1 mot tinten) och skiftar med den. Gäller ENBART `/oversikt`; ingen annan yta får en solid follow-/info-knapp.
- **Inloggningsleverantörernas märken (scoped undantag, ADR 0142, Klas 2026-09-25):** en AKTIV provider-rad på `/logga-in` bär leverantörens officiella märke där ägarens varumärkesregler medger inloggning som användning: oförändrat, i ägarens färger och med märkets egen gradient, 20px före radens text och `aria-hidden` (namnet kommer ur texten). Färgerna är varumärkets, inte våra: ingen `--jp-*`-token, aldrig återanvända utanför märket, ett enda hem: filen byte-identisk med leverantörens tillgång och med exakt en konsument. Raden förblir shadcn `Button variant="outline"` i appens typsnitt, text- och kantfärg; leverantörens knappvärden tas inte över och dess färg blir aldrig fyllning. Inaktiva rader bär inget märke. Undantaget gäller även §7 och AGENTS.md §5:s gradientförbud, bara inuti märket, och når ingen annan yta. Levererat: Googles G (6a) och GitHubs Invertocat (6b). LinkedIn-raden bär inget märke: LinkedIns regler medger [in]-märket bara i de användningar de räknar upp eller med skriftligt tillstånd, och inloggning är inte en av dem (brand.linkedin.com, läst 2026-09-27). Ett märke landar där först med ett sådant tillstånd eller en tillgång som LinkedIn ger ut för inloggning, pinnat på samma sätt.
- **Bevakad-tillstånd (slate-teal, ADR 0116):** `--jp-follow` `#3E6C74` light / `#7FC4CE` dark (text/border/kort-vänsterkant) + `--jp-follow-bg` `#E2EEF0` / `#153338` (fyllning) — en FJÄRDE semantisk axel (relation: "du bevakar arbetsgivaren") vid sidan av grön=grad, blå=sparad/ansökt, neutral=tid. Bär `.jp-tag[data-tag="followed"]` (BEVAKAR-taggen på /jobb-kortet) + `.jp-job[data-followed]`-vänsterkanten (pseudo-element, överlever grön hover). Icke-grön (grad+interaktion låst, ADR 0068), icke-blå (sparad/ansökt), icke-danger. AA: light 5.83:1 mot vitt kort / 4.92:1 mot bg; dark 7.21:1 / 6.84:1 (design-reviewer re-verifierar mot rendering, §12).
- **Borders:** border `#C9D2E0` (dekorativa hairlines), border-soft `#E3E8F0`, border-strong `#7C8AA0` (informationsbärande dividers, mörkad från `#97A4B8` till 3.5:1-UI-golvet, issue #193 — delar nu värde med border-input, medveten tonalitet), border-input `#7C8AA0`; border-modal/-structural per ADR 0041 (re-homade på v3-border).
- **Skuggor:** bara shadow-pop/modal (popovers/dropdowns/modal) — djup skapas via border/hairline, aldrig på cards/knappar
- WCAG AA-kontrast obligatoriskt på alla färgpar. accent-700 på vit = 7.56:1; `#6EE7A8` på dark canvas = 11.9:1. Full tabell i tokens-skillens `contrast-table.md`.

### Dark-mode-stance

Dark mode **stöds** (designsystem v2, Klas-GO 2026-05-16 + ADR — ersätter Fas 0-borttagningen som skedde pga shadcn-presetens oklch indigo-violetter). v2 använder en **civic slate-skala utan dekorativ hue** (`data-theme="dark"` på `<html>`). Light är default; `prefers-color-scheme: dark` honoreras **automatiskt och utan flash** (inline pre-paint-script), manuell toggle överrider och persisteras i localStorage. Sunken-ytor är mörkare än canvas i båda lägen (samma papper-metafor). Light och dark valideras parallellt — aldrig dark som efterhandstillägg.

Exakta tokens och hex-värden (light+dark), kontrast-tabell och deploy-ready `@theme`/`--jp-*`-block → **jobbpilot-design-tokens**.

---

## 4. Typografi (sammanfattning)

- **Primär:** Source Sans 3 (`next/font/google`, variabel `--font-sans`) — weight 400–800 laddade, hela familjen 200–900 (LP-1 #254; 800 = display-klassen). Ersätter Hanken Grotesk — högre x-höjd/versalkvot (0,736 vs 0,707) ger tydligare text vid samma px samt civic-pedigree (USWDS-default, CSN) (#549 WS4, ADR 0091). Vikt-stegen är tokeniserad (`--jp-fw-*`, #549 WS2) — aldrig numeriska font-weight-litteraler i CSS/TSX.
- **Monospace:** JetBrains Mono (`next/font/google`, variabel `--font-mono`) — endast för bokstavs-/kod-identifierare och versala caps-labels (mono-kickers, kolumnrubriker, `SV`/`EN`, versioner, opaka stöd-koder) där rollen är *etikett/kod*, inte *läs talet*. Aldrig brödtext/rubriker/knapptext. **Aldrig för informationsbärande siffror** (#376 / ADR 0038-amendment).
- **Informationsbärande siffror** (antal, belopp, datum, tider, räknare, stats, ID-/SSYK-siffror användaren läser): Source Sans 3 (sans, `--font-sans`) med `font-variant-numeric: tabular-nums` — entydig läsbarhet vid synnedsättning (`0`≠`8`) med bibehållen kolumn-justering inom samma vikt (sifferbredd växer mellan vikter — verifierat riskfritt i appen idag, ADR 0091). Låg-syn-golvet (§1.1-målanvändaren, ADR 0038-linjen) väger tyngre än mono-kod-estetiken; `tabular-nums` är progressive enhancement (faller graciöst till proportionella figurer).
- **App-UI-roller (ADR 0038 — GOV.UK-läsbarhetsgolv; #549 WS1 / ADR 0068-notat 2026-07-03):** body **16px/400** (golv — aldrig informationsbärande text < 16px), body-sm/small **14px** (min), lede **17px/400**, h3/h4 **18/16px/700/ink-1**, h2 **20px/700/`--jp-heading-2`** (navy-800), h1 **32px/700/`--jp-heading-1`** (navy-700 — enad sidtitel-tier, re-align mot ADR 0052 Beslut 5). Rubriker = navy (information), grönt = interaktion (E2f-kärnan består). Dark: rubriker ink-1. En radtitel som också är radens länk (kön, Lista, Tavlans kort, Tabellraden, `.jp-job`-kortet med radlänken `.jp-job__rowlink`) är ink-1 i vila och vid hover; klickledtråden bärs av raden: radens accent-700-kant (kön, Lista, `.jp-job`-kortet), kortets `border-strong` (Tavla), radens `--jp-surface-2` (Tabell), och grönt stannar på handlingarna (#1827 K1, Klas 2026-09-26; ADR 0068-notat 2026-09-27).
- **Display (banner-plattan, ADR 0068 G2):** 44px / 800 / line-height 1.1 / letter-spacing −0.025em (32px mobil) — följer F4-platta-komponenten var den används (/jobb-hero + pagehero på alla inre sidor). Landing-plattan: 56px-clamp / 700. Innehållsbredd-kanon app-wide = 1136px (header = platta = innehåll).
- **Inline-data (datum, ID-siffror, räknare):** sans 13px/500 + `tabular-nums`, färg `text-secondary`/`text-primary` (aldrig `text-tertiary`) — siffror läsbara, kolumner justerade (#376; mono-bärande caps-labels förblir mono)
- **Jobbkortet (#1963):** en dimensionsrads statusord bär `--text-caption` (13px) som inline-data, radens värde `--text-ui` (15px), radens notis `--text-body-sm` (14px) och kontaktpersonens namn `--text-body-lg` (17px/700).
- **Section labels:** `.jp-section-label` and `.jp-eyebrow` use `--jp-font-mono`, `--text-overline` (11px), `--jp-fw-bold`, uppercase, 0.08em tracking and `--jp-ink-2`. Nested controls keep their sans control role; `.jp-section-label__hint` is explanatory text in sans/body-sm/regular with no uppercase or added tracking.
- **Mono caps (labels):** 11px (`--text-overline`) / letter-spacing 0.08–0.16em / UPPERCASE, färg `text-secondary` — kickers, STATISKA kvitto-kolumnhuvuden (`UPPDATERAD · MAJ 2026`; statistik-tabellens icke-interaktiva `.jp-table thead th`); ALLA mono-caps-kickers är unifierade på denna kanoniska rung (#549-konsolideringen, CTO D2). Tre sanktionerade avvikelser ((1)–(2) CTO-bind 2026-07-10; (3) design-reviewer + CTO 2026-09-27, #1827):
  - **(1) Interaktivt/sorterbart kolumnhuvud → kontrolltext, ej mono-caps** — Tabell-vyns `.jp-apptable__th` (/ansökningar) är sans (`--jp-font-sans`) / `--text-body-sm` 14px / `--jp-fw-semibold` / ink-1 / sentence-case (transform none, spacing normal). Ett sorterbart huvud *är* en kontroll (`--jp-control-fs`-golvet, §6), inte en kvitto-etikett; sortbtn-affordansen bärs av accent-700-hover + pil-glyf (WCAG 1.4.1), inte av ljushet. Diskriminator (thead-granulär, ej per-huvud): en **interaktiv thead** (minst ett sorterbart huvud) → hela huvudraden kontrolltext, icke-sorterbara huvuden i samma rad följer registret (blanda aldrig sans/mono i en rad); en **statisk/kvitto-thead** (statistik/admin, inga sorterbara huvuden) → mono-caps (#779).
  - **(2) Strukturell grupp-band-eyebrow → 13px/ink-1, ej 11px/text-secondary** — `.jp-allapps__restkicker` håller mono-caps-*registret* (700 caps + tracking 0.08em + hairline `--jp-border-soft`) men på legibility-grenen (krymp ej 13→11) och i ink-1 (strukturellt grupp-band, inte metadata — #549 WS1); superordinat via register, inte storlek. Register-syskon till 11px-rungen, ingen ny storleks-tier (design-reviewer MAJOR → CTO-bind 2026-07-10 / #768).
  - **(3) Rektangulär tagg → sans-versaler, ej mono** — `.jp-tag` är 11px (`--text-overline`), versaler, tracking 0.04em, i sans: en inramad chipform som läses som en enhet, inte en kicker (2a §11, #290).
- **Läsbarhetsdoktrin (#549 WS1, CTO D4):** innehålls-/brödtext är **`text-primary` (ink-1) som default** — ljusa tiers är reserverade för äkta metadata. `text-secondary` (ink-2, 7.8:1) = timestamps, `<dt>`-etiketter, eyebrows, kvitton; `text-tertiary` (ink-3, 6.69:1 sedan #296-mörkningen — AA-säker, inte "dekorativ") = demoterad metadata (tider, ids); placeholder = `--jp-placeholder`. Aldrig grå-utils (`text-slate-*` m.fl.); shadcn `--muted-foreground` är remappad till ink-1.
- Civic-ledger-*formen* (flata tabeller, hairlines, mono-etiketter [utom interaktiva/sorterbara kolumnhuvuden, se avvikelse (1) ovan], inga cards) är oförändrad — ADR 0038 omkalibrerar skala/färg/fältstorlek; #376-amendmentet utsträcker samma läsbarhetslinje till siffer-glyfform (informationsbärande tal i sans, koder/labels i mono) (handoffen drev under §1.1-målanvändarens läsbarhetsbehov).
- Global text-tracking −0.005em (optisk täthet). Aldrig all caps i sans [utom rektangulär tagg, se avvikelse (3) ovan]. Aldrig letter-spacing-justeringar i brödtext.
- Italic bara i citat och referenser, aldrig för emfas i body.

Komplett skala, line-heights och Tailwind-mappning → **jobbpilot-design-tokens**.

---

## 5. Spacing och layout (sammanfattning)

- **4px-baserad skala.** Vanliga värden: 8, 12, 16, 24, 28, 48, 64.
- **Border-radius:** golvet är `--jp-r-md` för rader/kort/knappar, modaler går på `--jp-r-lg`, och pill är undantaget. Pill-undantaget omfattar `.jp-chip`:s egen `--jp-r-chip` (19px, halva höjden av den högsta enradschippen, 38px vid ≤768): en chip på en rad är fortfarande en exakt pill, och en chip som radbryts får hörn i stället för en allt rundare kapsel vars kurva skär texten (#1914, Klas 2026-09-29, ADR 0052). **Radier över `--jp-r-lg` är förbjudna** — `--jp-r-xl` (12px, "endast hero") togs bort med ADR 0052:s amendment 2026-07-26 när hero-plattan blev `--jp-r-md`. Komplett skala med px-värden → **jobbpilot-design-tokens** (ADR 0052 Beslut 4 + Amendment 2026-07-26, #1054).
- **App shell:** en header-meny, ingen sidebar (ADR 0054); en sidas egen avsnittsmeny i innehållet är sid-möbel, inte shell (§6); headerns höjd står i §11 och innehållsbredden i §4.
- **Formulär:** max-width 640px, labels alltid ovanför inputs.
- Desktop-first — touch (≤768px) bumpar hit-targets till 44px, ledger-tabeller stackas (utvecklaransvar).

---

## 6. Komponenter (sammanfattning)

shadcn/ui är primitive-lagret. Komponenter kopieras in i `components/ui/` — de ägs av projektet, importeras inte från npm.

Använda i v1: Button, Card, Input, Textarea, Select, Badge, Dialog, Toast, Table, Breadcrumb, Form, Skeleton, Alert.

Aldrig byt ut mot: Material UI, Chakra, Mantine, Headless UI.

**Civic-utility patterns (v2, `.jp-*`-systemet i globals.css):**
- `.jp-table--flat` — ledger-tabell. Ingen zebra-stripe, inga inramade celler, hairlines mellan rader, fetare topp/botten-linje
- `.jp-attentionqueue` — Kräver åtgärd-kön (Ansökningar): liggarrader i en `<ol>`, hairline mellan raderna, ingen låda per ärende, radfamiljens länk-overlay (en länk per rad). Rad 1: signalkickern i mono-versaler (§4:s rung) i signalens statusfärg, aldrig accentgrönt, och värdet i sans `tabular-nums`; rad 2: titel och företag; handlingarna till höger (under raden vid ≤720px). Tom kö = en ink-1-rad.
- `.jp-board` — Tavlan, ADR 0092 D1:s kanban: sex stegkolumner (`.jp-board-col`, `border-strong` och ett 3px toppband i statusfärg) med de fyra terminalzonerna som en rad under dem; korten (`.jp-board-card`) har hairline-kant och ingen skugga. Griden scrollar i x-led när den inte får plats, sidan aldrig.
- `.jp-statusDot` (förstaval i tabeller — prick + text, ingen bg) vs `.jp-pill` (accent vid entitet — färgad 50-bg + prick + text)
- `.jp-matchchip` — namngiven matchningsgrad (Toppmatch/Stark/Bra/Grundmatch),
  plus `--related` "Relaterat yrke", som är en egen grad men får den **neutrala**
  status-behandlingen — **inte ett femte grönt steg** (en femte fyllning hade krävt
  en ny leaf-hue; ADR 0084 F2).
  Enda tillåtna formen för **graden**: aldrig mätare, procenttal eller ring (§8,
  ADR 0076 Decision 4, ADR 0053 Amendment 2026-06-19). Matchar/saknas **per
  dimension** är en egen form: jobbkortets färgade rad med ikon, värde och
  statusord (§3, §8; en dimension utan bedömning renderas inte) — båda halvorna
  krävs. Föregångaren `.jp-match` (6px score bar) är borttagen.
  Frånvaro — vad som visas när annonsen inte når någon grad alls: §8.
- **The header bell (`.jp-notif`, #1666):** the count pill `.jp-notif-badge` sits on the bell glyph's shoulder (top -7px, right -2px, at most 4px into the glyph at 38 and 44px) so the bell stays recognisable at every width; it may cross the focus ring's top-right corner: `--jp-ink-1` fill, `--jp-on-fill` digits, a 2px `--jp-surface` ring, `--jp-r-pill`, 20px high, `--text-body-sm` in `--jp-fw-bold` with `tabular-nums`, "99+" above 99, and an empty 14px pill when a source refuses to count (ADR 0120). Never green (the header's market figure beside it is green), never a status colour, no animation; hidden at zero and before the first answer. The panel is non-modal (`role="dialog"`, no focus trap) with rows in the `.jp-attentionqueue` form, set in a grid with an 8px column for the unread dot (#2130): the reason first (`.jp-matchchip`, `.jp-tag[data-tag="followed"]`, or for a Branschbevakning a plain `.jp-tag--neutral` reading "Branschbevakning", never on the follow axis: ADR 0117 D2), the time to the right (`--text-caption`, `--jp-ink-2`, `<time>`), the title as the row's one link (`.jp-job__rowlink` overlay), the company below in ink-1. Unread shows as a semibold title and an 8px dot (`.jp-notif__dot`: `--jp-ink-1`, `--jp-r-pill`, `aria-hidden`, in the title's row and centred on its first line, never beside the reason chip whose Toppmatch variant has a dot of its own); there is no "Ny" tag, and the link's description carries "Oläst" as text for assistive technology. A click on a row marks it read at once (the dot goes, the count follows when the server has answered); a read row keeps its colours at regular weight and leaves the dot column empty, so nothing moves. Each row also carries an X (#2151, ADR 0169): a `.jp-icon-btn` `<button type="button">` with a 16px `X` glyph (38px, 44px at ≤768px, the touch floor), in a third grid column, a sibling of the row link and never inside it, above the link's overlay (`position: relative; z-index: 1`), named "Ta bort notisen: {reason}, {title}, {company}". It takes just that notification out of the bell and out of nothing else: no match row or hit is deleted or hidden on any other surface. The row goes at once, the count follows the server (an unread row falls out of the badge), a refusal brings the row back with a notice, and focus moves before the row leaves to the next row's X, else the previous row's, else the panel heading. Its hover tint is `--jp-border`, since the row's own hover is `--jp-surface-3`. The panel holds no link but the rows' own (the X is a button); unread notifications the list does not carry are one statement after the last row (`.jp-notif__notinlist`: `--text-body-sm`, `--jp-ink-1`, a hairline above, no link, no role), exact or, for a refused count, without a number. At ≤480px the panel is a sheet with 8px insets under the header. **The bell's own settings (#2402):** the head is three rows: the heading "Notiser" with a 16px `Settings` `.jp-icon-btn` ("Inställningar för notiser") on its right, pulled into the head's padding so it adds no height and shown only once an answer carries the settings; the count; then the action row ("Markera alla som lästa", then "Rensa alla" when at least one row is listed, both ghost `jp-btn--sm`). The panel always opens in the list. The gear swaps the panel's body for the settings view in the same dialog, never a second dialog: "‹ Tillbaka" and the heading "Inställningar" take focus, and Tillbaka gives it back to the gear. The view is ToggleRows: "Visa notiser" (semibold, a hairline under it), the group "Notiser om" (`role="group"`: Matchningar, only for a user with matching; Bevakade företag; Branschbevakningar), then "Bara Toppmatch" after a hairline, only while the bell, matching and Matchningar are on. With "Visa notiser" off, the group and "Bara Toppmatch" unmount and keep their values. Nothing in the view names the matching consent. A switch never changes the view; while its save is in flight it is `aria-disabled` and deaf to input, never `disabled` or dimmed; the receipt "Sparat." is screen-reader only, and a refusal is a `.jp-notif__notice--inline` under its switch. Off states: with "Visa notiser" off the trigger carries `BellOff` and no badge ("Notiser, avstängda"), and the panel shows the heading, the gear and "Notiserna är avstängda." with no count and no action row; with every type the user can reach off, the same with "Alla typer av notiser är avstängda.". "Rensa alla" confirms inline: the action row gives way to the question "Rensa alla notiser?" (`--text-body-sm`, semibold), its consequence "De tas bort här och kan inte tas tillbaka. Annonserna och matchningarna påverkas inte.", a `jp-btn--danger jp-btn--sm` "Rensa alla" ("Rensar…" while it works, at the same width) and a ghost "Avbryt"; Escape cancels. Only the confirm button's click sends. It takes every notification the bell can list out of the bell, beyond the rows shown, and deletes nothing: Översikt, the lists and `/matchningar` keep their rows. Never "Radera".
- **The filter popovers (`.jp-popover`, #2212, ADR 0184):** anchored 8px under their trigger, never wider than the viewport minus 32px, and moved left so the right edge keeps 16px to the viewport; the page never scrolls sideways. They sit under the sticky header in the stacking order. When a popover opens so low that its first control would fall below the fold, the page scrolls at once until the trigger stands under the header. At a client width of 640px or less, or a client height of 500px or less, every popover is a sheet under the header with 8px insets, as the bell's panel is: non-modal, no scrim, no motion, with the dialog's name and an X ("Stäng") at the top. Focus moves into a sheet when it opens, and a popover closes when keyboard focus leaves it, anchored or not. In a sheet a two-column cascade shows one column at a time: its second level has "Tillbaka" and the group's name as the column's heading. Every row and control has a hit area at least 44px tall at ≤768px.
- **The Yrke search on /jobb (#2199, ADR 0180):** the right column holds yrken and its band reads "Yrken" in every state; what is open is named under the band in `.jp-popover__grouphead`, which takes focus when it opens. A Word row opens its variants. A Group row whose hit names yrken stays the group's checkbox, with a sibling button after it, "{n} yrken" and a chevron (`aria-pressed`, `aria-controls` on the right column, named "{n} yrken i {group}"), that opens those names; no control sits inside another. Pressed, the button has a `--jp-accent-50` fill, `--jp-accent-700` text and a 4px `--jp-accent-700` bar on its leading edge. A yrke whose group is selected is included, not separately selected: `aria-checked="true"` and `aria-disabled="true"`, still focusable, a `--jp-accent-50` box with a `--jp-accent-700` border and tick, no hover surface and the default cursor, its label never dimmed, and its second line names the group.
- **The chip panel on /jobb (`.jp-chippanel`, #2366, ADR 0042 Amendments 2026-12-01 and 2026-12-07):** one row per dimension between the results heading and the count, outside the results' Suspense boundary. The row's label (`.jp-chiprow__label`) names the dimension, so its chips carry no axis icon. A row with two or more values leads with "Alla N" and narrows by toggle chips (`.jp-lenschip`, `aria-pressed`). At rest a toggle has a `--jp-surface` face and a `--jp-border-strong` boundary. Pressed, it has the `--jp-accent-50` fill, `--jp-accent-700` border and text, and a Check icon, because the fill alone does not reach 3:1 (§3). In the all-state "Alla" is pressed and no value is. Group chips have no ×: removal lives in the popovers and in "Rensa sökord och filter". A row's only value and Omfattning render static (`.jp-filterchip--static`). Distans is a value of the Ort row and toggles like a place (#2395). Sökord, Arbetsgivare and Matchning keep their ×. A lens click keeps the pressed chip's node and its focus, unless it leaves the row one value; then, as after a ×, focus follows the removal rule below and falls back to the results heading. At ≤768px the label takes its own line, the chips and their × go to 44px, and so does "Rensa sökord och filter".
- **Den publika headern (`.jp-head`, `SiteHeader`, #2172):** sigillet och en navigeringslänk, 'Lediga jobb', i samma `<nav>`; statistik (bara landningen), språk och Logga in (inte på inloggningsytorna) utanför den. Länken är `.jp-nav__link` i `--jp-ink-1`, syns i varje bredd och hamnar aldrig i en meny eller förkortas; `aria-current="page"` bara när sökvägen är exakt `/lediga-jobb`, och aktuell sida är `--jp-fw-semibold` med en 3px `--jp-accent-700`-bar på headerns underkant. Den smala stegen nycklar på raden.
- `.jp-filterBar` — flat rad mellan två hairlines, fält i naturlig bredd, ingen chrome-box
- `.jp-banner` — info-banner med 3px brand-vänsterkant, används sparsamt
- **Knapphöjd — TVÅ ratificerade system, båda korrekta. Namnge alltid vilket du menar.** `.jp-btn` = **44px** (`--sm` 36; `--lg` 52 är ratificerad men **oimplementerad** — klassen finns inte, så `jp-btn--lg` ger tyst 44px) i 46 filer (42 produktionsfiler) — ratificerad av HANDOVER-v3 §5.1 via ADR 0052 (Amendment 2026-07-27). shadcn `Button` = **40px** (`sm` 36, `lg` 44) — ratificerad av ADR 0038. **Ingen av dem är drift.** En blank mening som "knapphöjd = 40px" är falsk genom utelämnande oavsett siffra; skriv ut systemet. Vid ≤768px bär shadcn `Button` själv touch-golvet från §5: varje steg minst 44px högt (`min-h`, aldrig en fast höjd) och ikonstegen även 44px breda; en instans lägger aldrig till ett eget. Radius `--jp-r-md` = **6px** (ADR 0052 Beslut 4: knappar 6px). Transition **90ms** (`.jp-btn`; shadcn `Button` `duration-75` = 75ms). Max EN `--primary` per skärm (ADR 0038). Inline-padding = `--jp-btn-px` (**18px**, `--sm` 14px via scoped re-pin) — namnet finns för att `.jp-btn--flush` ska kunna upphäva **exakt** den med `calc(-1 * var(--jp-btn-px))`, så en knapps TEXT hamnar på rälsen (#1090; alternativen är `padding-inline: 0`, som får ghost-hoverns fyllning att klistra sig mot glyferna, och ett `-18px` kopplat till regeln av ingenting). CSS-scopad till `:first-child` — "flush" betyder bara något först i sin rad, och efter en chipsrad skulle marginalen äta gapet. **Inte** samma sak som `--jp-control-px` (kontroll-storleks-punkten nedan), som är en DELAD SSOT över flera komponenter; denna läses av knapp-familjen plus sin egen upphävare. **Inte** heller det tokeniserings-punkten avvisar: ett `--jp-field-h` **skulle** dölja vilket av två system som gällde, medan `--jp-btn-px` namnger sitt (`.jp-btn`) och ändrar inget renderat värde. Klas-beslut 2026-07-28.
- **Samma betoningsnivå på `.jp-btn`-chassit: `.jp-btn--emphasis`** (#1373). Speglar `.jp-rowbtn--emphasis` exakt — `--jp-accent-50`-vilo-tint + `--jp-accent-700` text och kant + `--jp-fw-bold` — för ytor som bär `.jp-btn` i stället för `.jp-rowbtn`. Modifiern finns för att kort-griderna behövde samma nivå: `ResumeCard` renderas en gång per CV, så en `--primary` där hade gett N solida accent-800-fyllningar på `/cv` och brutit raden nedan. Komponerar befintliga tokens, inför inga nya. Kontrast mätt: text 6,62:1, kant mot vitt kort 7,56:1.
- **Jobbkortets sidfot (#1963, ADR 0053 Amendment 2026-10-03 och 2026-10-19):** `.jp-btn--tonal` (`--jp-surface-3`-fyllning och kant i samma ton, ink-1, `--jp-fw-semibold`) bär Spara och Bevaka företaget i vila samt utdragets "Visa hela annonsen"; `.jp-btn--info-soft` (`--jp-info-bg`, `--jp-info` i text och kant, `--jp-fw-bold`, hover `--jp-info-border`) bär "Markera som ansökt"; `.jp-btn--info-outline` (`--jp-surface`, `--jp-info` i text och kant) bär notisens "Gå till Ställ in matchning". När annonsen har arbetsgivarens ansökningssida (#2191) tar "Ansök" primärens plats sist i sidfoten, och annonsen själv länkas från huvudet: "Visa annonsen på Platsbanken" ("Visa originalannonsen" när den ligger på en annan webbplats), en understruken textlänk med ikon på egen rad under datumen. Utan ansökningssida är "Öppna annonsen" kortets enda `--primary` och huvudet har ingen länk. Ansökt är status, inte kontroll: en icke-interaktiv info-badge följd av länken "Visa ansökan". På-lägena `--on-saved` och `--on-follow` är oförändrade. Modifierarna gäller annonsdetaljen och ingen annan yta, med ett undantag: `.jp-btn--info-outline` bär också "Visa texten" i CV-granskningens info-notis om text ovanför första rubriken (#2083), samma notisform på samma info-yta.
- **Den publika jobbsidan (#2214, ADR 0183):** huvudet bär rubriken "Sök jobbet" (`h2.jp-eyebrow`) och under den sidans enda `--primary`, länken ut "Öppna annonsen hos Arbetsförmedlingen". Har annonsen arbetsgivarens ansökningssida bär huvudet i stället jobbkortets två länkar (#2191): "Visa annonsen på Platsbanken" som textlänk på egen rad under faktaraden och sist "Ansök" som sidans enda `--primary`, utan rubriken (#2214 PR 1b). Kortets sidfot bär ingen av dem. Sidfoten (`.jp-modal__foot--split`, `data-nosnippet`) bär i stället inbjudan att logga in: en rubrik i h4-rollen, en rad och `jp-btn--secondary` "Logga in eller skapa konto", aldrig `--primary` eller `--emphasis`. Delningsraden "Dela annonsen" (`h2.jp-eyebrow`, `data-nosnippet`) står i kortkroppen efter kontaktpersonlänken: sex `jp-btn jp-btn--secondary` (44 px), plattformarna i bokstavsordning med `ExternalLink` efter namnet, sedan E-post, Kopiera länken och Fler sätt att dela med `Mail`, `Link` (`Check` medan den visar Kopierad) och `Share2` före, Lucide 16 px och `aria-hidden`. Inga varumärken: ägarnas regler medger dem inte på en dela-länk (ADR 0183 Amendment 2026-10-25). Från 640 px står plattformarna på en rad och de tre andra på nästa; smalare bryts raden. "Kopiera länken" behåller den bredare etikettens bredd, och "Fler sätt att dela" håller sin plats osynligt tills sidan har monterats, så raden flyttar sig aldrig. Den inloggade annonsytan — jobbmodalen och `/jobb/[id]` — bär samma `ShareJobAd`-rad sist i kroppen efter beskrivningen och kontaktkortet, men bara för en listad annons (`isListed` beräknas i backend av `JobAdPublication`, härleds aldrig i klienten) och aldrig i gästläget, med h3 i modalen och h2 på sidan (#2214 PR 3). Jobbkortets sidfot ovan gäller inte den publika sidan.
- **Sidfotens feedbackknapp (#1979, Klas 2026-10-10):** `.jp-foot__cta` är den enda fyllda knappen på den djupgröna sidfoten: en `--jp-on-fill`-platta med `--jp-accent-900`-text (15,39:1), `--jp-fw-semibold`, 44px, `--jp-r-md` och ikonen `MessageSquare`. Ljus knapp med mörk text är ett undantag från §3:s primärknapp (`--jp-accent-800`, vit text), som gäller sidans ljusa yta, eftersom en grön knapp inte syns mot den gröna sidfoten. Ingen animation utöver hoverns opacitet på 150ms (§10). Gäller bara den knappen.
- **Rad-CTA-betoning (`.jp-rowbtn--emphasis`, ej en andra primär):** en föreslagen radhandling (t.ex. "Flytta till {status}" i ansöknings-raden) betonas via `--jp-accent-700`-kant + `--jp-fw-bold` på den vita `.jp-rowbtn`-basen — en UNDERORDNAD nivå *under* den solida en-per-skärm-primären (`.jp-btn--primary`, accent-800-fyllning). Aldrig solid fyllning per rad (N rader = N knappar bryter regeln ovan); betoningen håller sig innanför ADR 0038 just genom att vara icke-solid. Blir nivån för tyst eskaleras den *inom* den icke-solida nivån (t.ex. `--jp-accent-50`-vilo-tint + distinkt hover), aldrig till solid fyllning (CTO-bind 2026-07-12, #788).
- **Input/Select-höjd — samma två system, samma regel.** `.jp-input` = **48px** (sm 40 ratificerad men **oimplementerad** — ingen `.jp-input--sm` finns) och radie **6px** — HANDOVER-v3 §5.2 via ADR 0052 (Amendment 2026-07-27); bumpen gjordes för att ett v2-användartest föll för §1.1-målanvändaren (55-åriga jobbsökare), så den är avsiktlig, inte slarv. shadcn `Input` = **44px** (ingen size-prop) och `SelectTrigger` = **44px** (`sm` 36) — ADR 0038; de bär flest ytor (`ui/input` i 20 filer, `ui/select` i 2 produktionsfiler). `.jp-sortfield__select` läser `--jp-control-h`; `.jp-select`/`.jp-textarea` städades bort i #1073; textarea bärs av `[data-slot="textarea"]` (`min-h-16`). **Följd av deltat:** en `.jp-input` (48px) och en `.jp-btn` (44px) på samma rad linjerar inte — para dem med `.jp-btn--field` (48px). Label alltid ovanför, hint under. **Ingen exempel-placeholder i något inmatningsfält** (ADR 0038, amendment 2026-05-17); formathjälp bara där §8 regel 3 ger den.
- **Varför två system, och varför det inte är drift (#1095, avgjort 2026-07-27).** En revision flaggade 48/44 som avvikelse från ADR 0038. Fel: båda värdena är protokollförda i `HANDOVER-v3.md` §5.1/§5.2, den Klas-beslutade designspec vars **header** (rad 3) bär vetot över befintliga ADR:er (filen är **gitignorerad** — `.gitignore:104`; substansen är transkriberad in i ADR 0052:s amendment så den går att läsa ur repot, och `.worktreeinclude` tar med den i worktrees), och som ADR 0052 säger sig vara transkriberad från. Radien och typografin fördes över till Beslut 4/5; **höjdraderna tappades i just den transkriptionen** — en ofullständig transkription, inte ett obeslutat värde. ADR 0038:s 44/40 står kvar och är korrekt **för de primitiver den styr**. Alltså: ADR 0038 → shadcn-primitiverna, ADR 0052/HANDOVER → `.jp-*`. **Tokenisera inte 48:an** — ett `--jp-field-h` skulle dölja vilket system som gäller bakom ett namn där ingen letar (samma form som density-systemet, retirerat 2026-07-26). Den verkliga SSOT-kandidaten ligger i /jobb-sökraden, som upprepar 52px i tre regler för en visuell rad.
- **`.jp-*` är OLAGRAT — en Tailwind-utility för en egenskap som `.jp-*`-regeln SJÄLV sätter är tyst verkningslös.** `@layer base`/`utilities` ägs av Tailwind; `.jp-*`-reglerna står utanför alla lager, och olagrad CSS vinner över varje lager. Det gäller varje egenskap, inte bara höjd: `.jp-btn` sätter både `height` och `padding`, så `className="jp-btn h-12"` OCH `className="jp-btn px-0"` är båda no-ops. Utan fel och utan varning — `guard:css` läser stilmallen, jsdom har ingen kaskad, eslint ser en giltig sträng. Mätt 2026-07-26: `{"input":48,"button":44}` med `h-12` på elementet. Ändra i regeln eller i en `.jp-*`-modifier (som `.jp-btn--field`) — aldrig med en utility. **Shorthand-fällan:** en regel som sätter `padding: 0 32px` blockerar även `py-4`, inte bara `px-*` — shorthanden sätter alla fyra sidorna. Omvänt gäller regeln BARA de egenskaper klassen faktiskt sätter: `.jp-skeleton` sätter bara `background` + `border-radius`, så `className="jp-skeleton h-10"` fungerar och görs på 59 ställen.
- **Kontroll-storlek (filterrader)** — `--jp-control-h` (40px) + `--jp-control-fs` (14px) + `--jp-control-px` (14px) i `globals.css` är SSOT för filterradernas kontroll-storlek (hero-pills + sort-select på /jobb). Ändra storlek/textstorlek HÄR, aldrig inline per komponent — så hela filterraden förblir EN form med EN textstorlek (Klas 2026-06-30). Textstorlek ≥ 14px-golvet (§4 — kontrolltext aldrig under body-sm); mobil bumpar hit-targets till 44px (WCAG 2.5.5).
- **Sidbandet (`.jp-pagehero`, `.jp-hero`): titel och exakt en rad** (Klas-direktiv 2026-09-28, #1917; ersätter ADR 0145:s "Band utan ingress"). Raden (`__lede`) är en mening som ryms på en rad vid 1280 px på svenska och engelska; smalare får den brytas. Är bandets rad rättsligt bärande står den i sin signerade form (§8 regel 7). Den är ren text i `--jp-gold` (§11), aldrig en länk, med `max-width: min(60ch, 75%)` i sidbandet; sökbandets `42ch` står. Kicker och titel behåller sina färger. Vad raden säger styr §8 regel 8. Är titeln statisk är raden det också, och sidans laddningsläge renderar samma titel och rad, så att bandet inte ändrar höjd när sidan kommer. Landningsplattan har egen ingress. **På /jobb, och bara där** (Klas 2026-11-20, #2265), står snabblänksraden under raden: en `<nav>` med högst sex lågmälda, understrukna textlänkar i plattans bläck (Klas 2026-12-15, #2424), var och en med ett ×, och sist en lågmäld knapp med kugghjul, "Anpassa" ("Välj snabblänkar" när länkar saknas), som öppnar en lista (Klas 2026-11-21, #2275). En lång etikett bryts på fler rader och kortas aldrig. Raden själv förblir en ren mening och aldrig en länk. Laddningsläget reserverar en länkrad, och på /jobb byggs hela bandet och träffarnas rad av de riktiga delarnas klasser och texter, med kontrollerna som grå block, så att inget flyttar sig när sidan kommer (#2271).
- **Avsnittsmeny (`.jp-settingsnav` i `(app)/app.css`, #1891, #1916, ADR 0145) — sid-möbel, inte shell.** En sida med flera avsnitt får en egen meny i en 232px vänsterkolumn under pageheron, 24px från avsnittet och i topplinje med det, inom innehållsbredden, bara på den sidans rutter och bara med dess egna avsnitt (ett per URL, `aria-current="page"`); produktens destinationer bor i headern (ADR 0054). Gränsen mot en shell-sidebar hålls av placering och räckvidd, inte av radernas stil: menyn som helhet har ingen egen yta eller ram och är sticky under headern inom sidans rutnät. Varje rad är minst 40px hög, `--jp-r-md`, med en 16px Lucide-ikon per avsnitt (`aria-hidden`, en fast glyf per destination); text `--jp-ink-1` i `--jp-fw-regular`, ikon `--jp-ink-2`, hover `--jp-surface-3`. Aktuellt avsnitt = `--jp-accent-50`-platta + `--jp-accent-700` på text och ikon + `--jp-fw-semibold`. Plattan når inte 3:1 (§3), så viktsteget 400→600 är tillståndets signal utöver färg och jämnas aldrig ut (WCAG 1.4.1). Headern, drawern och `.jp-subnav` behåller bläck + accentbar (E2f, ADR 0068). På Mina sidor följs avsnitten av Logga ut under en hårlinje, i samma radform i `--jp-ink-2` och med neutral hover (§3: statusfärger bara för status). ≤900px blir menyn en radbrytande rad ovanför avsnittet i samma radform, varje val minst 44px högt och utan sidledsscroll (#996), och Logga ut står då bara i användarmenyn. Samma princip som CV-guidens stegräl: delade tokens, inte delade klasser.

Regler:
- En primary button per form — aldrig två primärknappar sida vid sida
- Destruktiva handlingar kräver bekräftelse-dialog, med fyra undantag som sker direkt. Två av dem kan användaren ångra där saken kom ifrån, så länge annonsen eller företaget går att söka fram (WCAG 3.3.4): att ta bort bokmärket för en annons (Spara på annonsen) och att sluta bevaka ett företag utan filter (Bevaka). Det tredje är att ta bort bokmärket för en annons som inte längre finns: annonsen är redan borta, och raden har bara datumet då den sparades, som inte heller de två andra ger tillbaka. Det fjärde är att ta bort en snabblänk (#2265), som också går att ångra där den kom ifrån: den läggs tillbaka i listan bakom Anpassa eller under Inställningar › Snabblänkar, och en söklänk också från sökningens rad i Senaste sökningar, så länge sökningen finns kvar. Borttaget rör bara snabblänken, aldrig sökningen. Att sluta bevaka ett företag med filter bekräftas, eftersom Bevaka inte ger tillbaka filtret. Klockans "Rensa alla" (#2402) bekräftas inne i panelen och inte i en dialog, eftersom panelen själv är en icke-modal dialog och en dialog i en dialog tappar fokusvägen: frågan ersätter handlingsraden, och bara bekräftelseknappens klick skickar. Den har ingen ångra-knapp: en fördröjd sändning vore en skrivning som en timer utlöser.
- Borttag ur en lista: har fokus tappats när en rad eller ett kort tas bort, går det till nästa rads eller korts första stopp, annars föregående, annars sidans h1 (`tabIndex={-1}`). Listans egen `role="status"` står kvar när listan blir tom och säger vad som togs bort, med utfallet först och namnet efter kolon ("Bokmärket har tagits bort: Undersköterska, natt"). Chipsen i Matchning (#1918) och snabblänkarna på /jobb (#2275) följer samma ordning, men efter det sista går fokus till ägarens kontroll för att lägga till eller välja.
- Icon-only buttons kräver `aria-label`
- Loading state: ersätt label med "Sparar…", behåll bredd, sätt `disabled`. En kontroll som har fokus medan handlingen körs kan i stället ha `aria-disabled` och en spärr i hanteraren, eftersom en `disabled` kontroll med fokus tappar det till `<body>` (#1391). En rads eller ett korts ta bort-knapp i en lista har alltid den formen. Spara- och Bevaka-togglarna är aldrig `disabled` eller `aria-disabled` medan de väntar (Klas 2026-05-23).
- Inga stats-kort runt enstaka värden — visa siffran direkt i rad/tabell ovanför listan. **Scoped undantag (ADR 0140): `/oversikt` är ett rutnät av sex kort med ett stort tal var (`--jp-fs-oversikt-num` 40px), en solid CTA per kort i kortets egen axelfärg, aldrig fler.** Undantaget når ingen annan sida. Adminöversikten `/admin` har ett eget scopat undantag (ADR 0150 D1): kort med stora tal, utan axeltoner och solida knappar, och det når ingen annan adminsida.
- Ej byggd handling (ADR 0150 D2): en ej byggd region behåller sin form, dess kontroller är `disabled` och pekar med `aria-describedby` på en synlig rad "Kommer snart"; en enskild ej byggd knapp i en levande region är `aria-disabled` med "Kommer snart" i det tillgängliga namnet (ADR 0142 D8). Ingen effekt, ingen kvittens och aldrig solid primär- eller danger-fyllning.

Full spec, variant-states och JSX-kompositionsexempel → **jobbpilot-design-components**.

---

## 7. Ikoner

- Bibliotek: **Lucide React** — stroke/outline only, inga filled variants
- Default: `size-4` (16px) inline med text, `size-5` (20px) fristående
- Färg ärvs via `currentColor` — aldrig hårdkodad ikonfärg
- Undantag: leverantörsmärket på en aktiv provider-rad (§3).
- Undantag: betygsstjärnorna i sidornas feedbackrad och feedbackdialogen (#1979): stjärnorna upp till valt eller utpekat betyg fylls med `currentColor` (`--jp-accent-700`), övriga står i kontur. Gäller bara stjärnorna.
- Inga emojis i UI-text, oavsett kontext

---

## 8. Copy-riktlinjer (sammanfattning)

**Application contacts (#1944, 2026-10-03):** available frozen contacts appear after status actions and before follow-ups in the shared full-page/modal body, with one contact region and one whole contact-person notice. No contact produces no contact area or local notice. The same contacts-only notice rule applies to job-ad detail. Source liveness never refills an erased/minimized snapshot. Declared/derived provenance, contact methods and the notice route/copy stay intact. **One exception (2026-10-11, the public job page, ADR 0160 D9.2):** the anonymous job page at `/jobb/<uuid>` carries the notice line without any contact, after the description, because it publishes the ad's free text, which can name a person, to search engines. It never carries a contact block, and it is the only job-ad surface with a notice and no contact.

- **Du-tilltal** alltid — "du" inte "Du" eller "ni"
- **Direkt:** 10 ord där möjligt, inte 25
- **Konkret:** siffror, datum, namn — "Intervjun är 14 apr kl 10:00" slår "Du har en kommande intervju"
- **Opretentiös:** inga ordspråk, inga liknelser, ingen peppning
- **Copy-täthet: det självklara förklaras inte** (Klas-direktiv 2026-09-24, som gör hans "så få klick
  och info som möjligt" från 2026-09-16 (ADR 0142) till regel; #1003; ADR 0144). `design-reviewer`
  graderar överskott som **Major**, på samma sätt som hon graderar brist (ADR 0047):
  1. Ingen mening som säger vad en rubrik (h1, dialog-, kort- eller Alert-titel), etikett eller knapp
     redan säger.
  2. Ett formulär (sida, kort eller dialog) bär högst EN ledtext, och bara när rubrik + etikett + knapp
     inte redan säger vad som händer.
  3. Formathjälp (hint) bara när en förstagångsanvändare utan den skriver ett värde som fältet
     avvisar. Skrivsätt som fältet tolererar (bindestreck, mellanslag) förklaras inte; fältet tar emot
     dem. E-postadressens syntax får ingen hint (fel format besvaras i felmeddelandet);
     organisationsnummer, datum i fritext och concept-id är exempel på vad testet ger.
  4. Vad systemet gör härnäst skrivs bara där användaren inte kan sluta sig till det av knappen.
  5. Förklaringar ligger bakom ?-hjälpen (`InfoDialog` + `.jp-labelhelp`, #408, #1003), aldrig inline
     som default; regel 7:s text flyttar inte dit utan hennes signatur.
  6. Lugnande meningar är förbjudna (en försäkran om vad vi inte gör, en dementi av ett krav som
     inte ställs): en yta som inte påstår något behöver inte dementera det. Det gäller inte vad en
     oåterkallelig handling lämnar orört, eller raden till den som fått ett mejl hen inte begärt: det
     är följd och instruktion (ADR 0047).
  7. Rättsligt bärande text (samtycke och återkallelse enligt Art. 7, upplysningar enligt Art. 13
     och 14, #1003:s undantag) står kvar i sin minsta signerade form: den kortas eller flyttas bara
     med `security-auditor`s signatur och stryks aldrig. Vad som är rättsligt bärande avgör hon;
     hennes bekräftade strängar står i ADR 0144.
  8. Sidbandets rad (§6) finns alltid: reglerna ovan avgör vad den säger, aldrig om den finns. Den
     säger vad sidan innehåller eller varifrån uppgifterna kommer, på en dokumentsida när den
     senast uppdaterades och under en statuskicker vad statusen innebär för innehållet, aldrig hur
     sidan används. Det raden säger stryks ur sidans ingress.
  Brist och överskott möts i samma mening: går uppgiften inte att slutföra utan att gissa, eller syns
  inte en oåterkallelig handlings följd före handlingen, när meningen stryks (ADR 0047 punkt 1 och 3),
  är fyndet en kortare mening eller en bättre etikett/knapp, aldrig gissningen.
- Inga utropstecken i info/success. OK i error om det förstärker brådska — sparsamt.
- Inga emojis, inga engelska fraser i svensk copy
- Svenska locale-format: "14 apr 2026", "14:32", "33 456 kr"
- Matchning och CV-omdömen presenteras som kategori, aldrig som procenttal,
  mätare eller ring (ADR 0076 Decision 4, ADR 0053 Amendment 2026-06-19). För
  matchning är formen en namngiven grad plus matchar/saknas per dimension
- **Saknad matchningsgrad visas inte** — har en annons ingen grad alls renderas
  varken `.jp-matchchip` eller en mening om att graden saknas, varken på
  /jobb-kortet eller i matchningssektionen (Klas 2026-09-01, räckvidden
  2026-09-02, #1613). I jobbkortet renderas en dimension utan bedömning (Ej
  bedömt, Underlag saknas) inte alls; en rad där annonsen är tyst men verdiktet
  är Matchar inte (ort, anställningsform) står kvar med annonsens skäl som värde,
  eftersom den sänker graden (Klas 2026-10-03). Saknar annonsen yrkesgrupp, så att
  graden uteblir utan att någon rad säger varför, står annonsens skäl som en neutral
  rad under rubriken. Kompetensrutan renderas alltid, så sektionen blir aldrig tom.
  Skyltar som är **åtgärdbara** — angivet yrke, bekräftade kompetenser — står kvar
  och säger var inställningen görs; den om angivet yrke ersätter dessutom hela
  sektionen och bär kortets enda länk till matchningsinställningarna
- **Skill and requirement evidence** (#1864/#1872; Checklistan #1963, Klas 2026-10-03):
  noninteractive chips in one "Kompetenser" box, grouped as "Obligatoriska krav",
  "Meriterande", "Matchar (också) din profil" and "Finns inte i din profil"; an
  empty group is not rendered. A chip shows its concept group's display only, never
  member or alias words, and keeps the taxonomy's own qualifier (a parenthesis or a
  comma suffix), which is what tells distinct concepts apart.
  Grouping stays within one dimension and side, by concept identity and the shared
  taxonomy surface grouping. A profile chip that repeats a requirement chip on the
  same side is shown once, in the requirement group, decided by shared concept
  identity only. Display-only legacy evidence is never deduplicated by label and
  carries no counter. The counter counts distinct matched and not-in-profile
  skills over every rendered chip, collapsed ones included. Requirement groups
  assess skill requirements only. Empty extracted data does not prove the ad text
  has no requirements: state the missing matching data once, inside the box, and
  direct the reader to the ad text; do not claim all employer requirements are met.
  Confirmed skills are the capability source; CV import can propose skills for
  confirmation. Matching reads no CV (#1871).
- **Ort-axeln heter "Ort"** — dess granulariteter heter "Län" och "Kommun". En
  resultat-etikett namnger AXELN (senior-cto-advisor 2026-09-01, #1623). Regeln
  binder varje yta som rapporterar utfallet, resultatrad såväl som förklaringstabell
- **En dimensionsrads värde är namnen** (#1644, #1963): yrkesgruppen, orten
  (kommun före län) eller anställningsformen, utan ram som
  "Yrke som matchar:"; raden utan bevis bär sitt skäl som värde. Etiketten namnger
  axeln, statusordet bär utfallet
- Varje CV-omdöme pekar ut sitt underlag i CV:t, som citat eller som observation;
  "Ej bedömt" redovisas som ej bedömt, aldrig som en gissad grad (CLAUDE.md §5)
- Ingen AI/LLM i produkten (ADR 0071) — det finns ingen AI-samtyckescopy att skriva

Microcopy-library, felkoder (40+ med svenska translations) och locale-formatting-funktioner → **jobbpilot-design-copy**.

---

## 9. Tillgänglighet (sammanfattning)

WCAG 2.1 AA är golvet, inte målet. Ingen dispens för MVP eller tidspress.

- Lighthouse a11y-score **≥ 95** innan merge
- axe DevTools: **0 violations** per ny sida/komponent
- Synlig fokusring obligatorisk — aldrig `outline: none` utan ersättning
- Tangentbordsnavigation måste fungera för alla interaktiva element
- Formulär: `<label>` alltid kopplad, `aria-invalid` på felfält, feltext (inte bara röd border)
- Design-reviewer klassificerar alla a11y-brister som **Blocker** utan undantag

Komplett WCAG-checklist (20 punkter), screen reader-testplaybook (NVDA + VoiceOver) och verktygsguide (axe, Lighthouse, eslint-plugin-jsx-a11y) → **jobbpilot-design-a11y**.

---

## 10. Motion

- Minimalt. Civic-produkter rör sig inte för att "kännas levande".
- Tillåtna animationer: Fade 150ms (toast, dropdown), Slide 200ms (side panel), Opacity 150ms (hover)
- Ingen bounce, spring, scale-on-hover, parallax, wiggle
- Undantag: betygsstjärnorna i sidornas feedbackrad och feedbackdialogen (#1979, Klas 2026-10-09) växer till 1,1 gånger under 120 ms när musen pekar på dem. Gäller bara stjärnorna och bara musens hover, och är avstängt med `prefers-reduced-motion: reduce`.
- `prefers-reduced-motion: reduce` respekteras — stänger av alla animationer

---

## 11. Logotyp

Logo-marken är **Sigillet** ([ADR 0070](./docs/decisions/0070-sigillet-brand-mark-och-spinner.md), 2026-06-13): ett fyllt civilt registersigill — slät grön skiva (`--jp-accent-800` `#15603F`) + tunn vit inre ring + tre liggar-rader, mittenraden guld (`--jp-gold` `#E8C77B`) med en bock = en loggad post. Semantiskt knutet till namnet Jobbliggaren (liggare = register) och `.jp-table--flat`-formspråket. Ersätter den tidigare 4-uddiga kompassen; ADR 0068:s "kompassen förblir navy + guldprick"-not är därmed superseded.

SSOT: `web/jobbliggaren-web/src/components/brand/brand-mark-svg.tsx` (`BrandMarkSvg`, 3-färgskontrakt primär/accent/papper via `--jp-mark-*`) + `brand-logo.tsx` (`BrandLogo`). Wordmark "Jobbliggaren" i ink. Ytor: `icon.svg`, `apple-icon`, `opengraph-image`, `twitter-image`, `delningsbild` (den publika jobbsidans kvadratiska förhandsbild, 400 × 400, ADR 0165 Amendment 2026-10-25), `manifest.ts` (theme_color grön `#15603F`), samt rasterfilerna `favicon.ico` och `public/icons/*.png`, som genereras ur `icon.svg` av `scripts/generate-brand-icons.mjs` (en pinnad hash i `brand-assets.test.ts` fäller bygget om `icon.svg` ändras utan omgenerering).

**Header-lockup** (ADR 0070 Fas 3): `BrandLogo` `full`-varianten är mark + en staplad [wordmark / tagline]. Taglinen "Den svenska jobbansökningshanteraren" (= OG-/social-taglinen) sätts som under-rad i sentence-case (12px, vikt 500, `--jp-ink-2`), `aria-hidden` (`.jp-brand`-länken bär accessible name). Mark 40px, wordmark 24px, alla fyra brand-header-barer 88px (`.jp-header__inner` = app + gäst, `.jp-head__inner` = landing + site). `mark`-varianten (minimala kontexter) är oförändrad — bara sigillet, ingen tagline.

**Laddningsindikator — spinner-vs-skeleton-doktrin** (ADR 0070 Fas 2): `BrandSpinner` ("Sigillet i rörelse" — pulserande register + roterande guldbåge; ren CSS, `prefers-reduced-motion` → statisk seal, `role="status"` + sr-only-label). **Skeleton är default (~90 %)** för innehållsladdning med känd form (listor, kort, detaljvyer) — den visar formen som fylls i. `BrandSpinner` används **endast** för känt-långsamma, formlösa väntor (> ~1–2 s): öppna ytan direkt, visa sedan spinnern + en svensk statusrad inuti ("Jobbannonsen läses in…"). Första konsumenter: jobbannons-modalen + sparad-ansökan-modalen (`ModalLoadingShell`). **Aldrig** spinner på snabba sid-/flik-byten — läser som jank och eroderar det seriösa intrycket.

**Guld utanför sigillet** (Klas-direktiv 2026-08-23, #1480; 2026-09-28, #1917): `--jp-gold` får bära en **typografisk roll** på landningsplattans kicker (`.jp-land-hero__kicker`), footerns kolumnrubriker (`.jp-foot__colhead`) och sidbandets rad (`.jp-pagehero__lede`, `.jp-hero__lede`, §6). Kickern och kolumnrubrikerna är mono-versaler i överlinje-storlek och båda ligger på `#0B2A1E`: footern på solid `--jp-accent-900`, kickern på hero-gradientens första stopp (`--jp-hero-from`, samma värde). Paret mäter **9,45:1**, räknat ur tokenvärdena. Sidbandets rad ligger över hela gradienten, där guldet mäter 3,95:1 mot slutstoppet, så den når 4,5:1 bara genom sin bredd: `max-width: min(60ch, 75%)` håller varje radruta i gradientens mörkare del, och en rad utan taket är en Blocker. Ett band bär guld bara i raden. **Fristående dekor är fortsatt förbjudet**: ingen guldregel, ingen guldram, ingen guldprick som inte är sigillets egen. Regeln är den här filens — ADR 0070 *inför* guldet och förbjuder ingenting. `design-reviewer` har veto på varje ny guldyta.

Krav (uppfyllda): SVG; fungerar på ljus och mörk bakgrund; monokrom fallback (sätt accent = papper); civic-ton (geometrisk, stabil, inte lekfull).

---

## 11.5 E-post

Transaktionell e-post är ett eget medium med egna begränsningar, och **tre av den här filens regler
kan inte följas där**. Avstegen är ratificerade här i stället för att argumenteras i en kodkommentar,
så att den som redigerar en token vet att kopior finns (#183, 2026-08-12, `design-reviewer`).

**Enda implementation:** `src/Jobbliggaren.Infrastructure/Email/EmailHtml.cs` (skal + primitiver);
copyn ligger i `EmailTemplates.cs` bredvid textdelen den speglar. Ingen annan yta får rendera e-post.

1. **Färger är hex-literaler, inte `--jp-*`.** En e-postklient läser inga custom properties, så
   literalen är den enda möjliga formen. Varje literal namnger sin källtoken på egen rad, och
   `EmailPaletteMirrorsDesignTokensTests` assertar dem mot `globals.css` — kopian är gjord
   kontrollerbar, inte bara deklarerad (samma disciplin som `CvPalette`/`CvPaletteTests`).
   **Inga nya tokens definieras i e-postlagret**, och en färgändring är fortfarande en DESIGN.md-
   ändring först.
2. **Systemfonter, inte Source Sans 3.** En webbfont är en fjärresurs, och HTML-delen får referera
   **noll** fjärresurser — det är en GDPR-kontroll (Art. 30-postens retentionsgrund, pinnad med test),
   inte en preferens. Avsteget är verkligt och inte en teknikalitet: skill-regeln lyder "aldrig
   Inter/Roboto/Arial/**system-ui** som primär", och `-apple-system` *är* system-ui. Stacken är
   `-apple-system, BlinkMacSystemFont, 'Segoe UI', Helvetica, Arial, sans-serif`; Outlooks Word-motor
   hoppar över de två första och landar på Segoe UI.
3. **Egen typskala, inte app-UI-rollerna i §4.** Ett mejl är inte app-chrome och renderas i en
   främmande klient. Skalan är: rubrik **22px/700** i `--jp-navy-800`-värdet, brödtext **16px/1.55**,
   sidfot **14px** (golvet, aldrig under). Ordmärket i sidfoten är **16px/700 utan negativ tracking** —
   det får aldrig väga tyngre än brödtexten, eftersom "ingen grå text" tar bort färg som hierarki-axel
   och då måste storlek och vikt bära den ensamma. Engångskoden i ett kodmejl är ett eget steg,
   **28px/700/1.2** med `tabular-nums` och letter-spacing 0.08em i ink-värdet, i ett eget stycke: koden
   är mejlets ärende och väger därför avsiktligt tyngre än rubriken, och den är ingen brödtext, så §4:s
   förbud mot letter-spacing i brödtext når den inte (Klas-direktiv 2026-09-24, #1825). Ett mejl med flera
   delar har en avsnittsrubrik per del, och matchningsdelen en per matchningsgrad, ett `<h2>` i **18px/700/1.35** i rubrikens värde, med 32px luft över från och med den andra (#1665). Sidfotens rad
   under ordmärket är taglinen "Den svenska jobbansökningshanteraren" (§11) i sidfotens 14px och
   ink-värdet, inte §11:s 12px/500/`--jp-ink-2`, och den ersätter prisraden (Klas-direktiv 2026-09-24,
   #1825).

**Dessutom, och utan avsteg:** tabellayout och inline-CSS (inget `<style>`-block alls), max 600px,
ingen flexbox/grid, `color-scheme: light` — mejlet är avsiktligt ljust i båda teman, vilket är rätt
e-postpraxis och ett undantag från "light-only är blockerat". **Guld (`--jp-gold`) hör till
sigillet och får inte användas som fristående dekor i mejl** (§11 ovan; ADR 0070
inför guldet och bär ingen sådan regel). Brand-signalen är den gröna
4px-regeln överst, och den ska vara den enda.

---

## 11.6 Fortsättningsdokumentet

Sidan som en extern inloggning landar på (`web/jobbliggaren-web/src/lib/auth/continuation-document.ts`, ADR 0142 D8),
som en länk från en annan webbplats studsar via (`continuation-answer.ts`, ADR 0018 Amendments 2026-10-10 och 2026-11-21),
och som starten svarar med på väg ut till leverantören (`app/api/auth/oauth/[provider]/start/route.ts`, ADR 0142 Amendment 2026-12-12),
får inte hämta något medan URL:en bär `code` och `state`, så den läser inte `globals.css`.

1. **Färgerna är hex-literaler** i sidans enda `<style>`, var och en det ljusa temats värde av en namngiven token:
   `--jp-canvas` (samma värde som `--jp-surface-2`, som inloggningssidornas layout läser), `--jp-ink-1`,
   `--jp-heading-1` och `--jp-accent-700`. Ett test jämför dem med `globals.css`, som i §11.5 punkt 1. Inga nya tokens.
2. **Systemtypsnitt:** svansen av `--jp-font-sans` efter webbtypsnittet.

Innehållet hålls osynligt i två sekunder av en animation, aldrig av grundstilen. Döljandet är ett enda steg utan rörelse
och gäller även vid `prefers-reduced-motion: reduce`, som ett undantag från §10. Länken är minst 44 px hög. Bara ljust
tema medan `DARK_MODE_ENABLED` är `false`.

---

## 12. Granskning

Design-compliance verifieras av `design-reviewer`-agenten vid varje frontend-diff. Hennes auktoritet är denna fil + skills-detaljerna. Hon har veto-makt på design-frågor — ingen MVP-dispens, inget konsensus-override.

Ett designverdikt över en yta vars icke-vilotillstånd (fel, vägran, kvittens/utfall, tomläge, laddning) ingår i deltat fälls mot rendering av de tillstånden, inte mot diffen ensam. Saknas renderingen är verdiktet inte godkänt — det är återremiss tills tillståndet renderats. Ingen MVP-dispens. (AGENTS.md §8 punkt 4; trigger, kostnadsgräns och mekanik i `docs/runbooks/frontend-visual-verification.md`.)

---

**Slut på DESIGN.md.** Fullständiga specer i `.claude/skills/jobbpilot-design-*`. Huvudspec i [`BUILD.md`](./BUILD.md). Coding conventions i [`CLAUDE.md`](./CLAUDE.md).
