# Runbook — measuring search visibility for jobbliggaren.se

**Purpose:** the one home for *what* is measured about search visibility, *who* reads it, *how often*, and *where* the result is written down.
**Rules for this file:**
- It holds commands and a dated record table. It never holds a live number outside a dated row (AGENTS.md §5, Comments).
- Procedures that already have a home are pointed to, never restated:
  - Core Web Vitals and Lighthouse: `performance-measurement.md` §F.
  - The job sitemap's crawl readings: ADR 0174 D5.
  - The personnummer gate on listed ads: `public-job-page-publication-count.md`.
  - The Search Console read workflow, its setup and its revocation: `search-console-read.md`.

## Rules that bind every row below

- **Reading the production box** follows CLAUDE.md §9.2: counts only, grouped by fields that name no person, and a failed run prints nothing.
- **Nothing here pushes a job-ad URL or ad content to a third party.** ADR 0166 D10 trigger 5 keeps the following out of this runbook until a step proposes them and Klas takes ADR 0166 again: URL Inspection by script, Bing URL Submission, IndexNow, the Indexing API, and every Search Console API call except the one read path that ADR 0166's amendment for it (#2090, ADR 0177) pins, which triggers 13 and 14 reopen.
- **No URL that carries ad data goes into a third-party tool**, such as PageSpeed Insights, an SEO crawler or a commissioned site audit. Those URLs are:
  - `/jobb/<uuid>`;
  - `/lediga-jobb` with every `?sida`, and any place page under it;
  - `/junior` with every parameter (`occupationGroup`, `region`, `municipality`, `employmentType`, `worktimeExtent`, `distans`, `sortBy`, `sida`) and any value of them, and with a stale `page`, which the page ignores;
  - the job sitemap parts;
  - `/sitemap-sidor.xml`, which lists `/lediga-jobb` and `/junior`.

  Sending one is trigger 5, and only Klas's re-take of ADR 0166 opens it.
- **Query-level data from any search tool leaves that tool as aggregates by page type only.** That covers Search Console, Bing Webmaster Tools (search queries and AI grounding queries) and any SERP reading. Never copy a query string into a repository file, an issue or a transcript, because a query can name a person (CLAUDE.md §9.2 (c)). The fixed query list in §2 is ours, so recording positions for it is allowed.
- **No signed-in request** to the site, ever (CLAUDE.md §9.2 (d)).
- **A session may read Search Console and Bing Webmaster Tools**, in the browser where Klas has signed in himself (Klas, 2026-12-23; ADR 0177, amendment of that date). Where the table below says Klas for those two, it may be a session.
  - It writes down totals by page type and nothing else.
  - **No search phrase may be on screen**, because what a session sees is sent to Anthropic. Open Google's Performance report with `&breakdown=page` in the address, which selects the Pages tab, and never choose Queries. The month's totals by page type are in the `search-console-read` job summary. In Bing, stay off Search Performance and Keyword Research, and in AI Performance choose Pages.
  - Where a report cannot be opened without the phrases, capture only the area with the totals, never the page text or a full screenshot. If that is not possible, the reading stays Klas's.
  - URL Inspection stays Klas's. A session never opens the users list, never exports or downloads, and never presses anything that submits, validates, requests indexing, blocks or removes.

## §1 What is measured, who reads it, how often

| Signal | Who | When | How | Written to |
|---|---|---|---|---|
| Page indexing for job URLs: indexed vs not indexed, with the reasons, especially "Crawled – currently not indexed" and "Duplicate, Google chose different canonical" | Klas (Search Console UI) | weekly for the first four weeks after Google first fetches a job part, then monthly | Indexing → Pages, filtered to the sitemap `sitemap-jobb-*.xml`; counts per reason | §4 |
| Sitemaps report: discovered URLs per part, errors | Klas | as above | the `search-console-read` workflow's job summary (`search-console-read.md` §2) | §4 |
| Page indexing for `/junior` (the default view, ADR 0190): indexed, or "Excluded by 'noindex' tag" | Klas (Search Console UI; Bing Webmaster Tools UI) | URL Inspection's live test after each deploy that changes the page's metadata or its floor; then weekly for the first four weeks, then monthly | URL Inspection on `https://jobbliggaren.se/junior`, in the UI only (never by script: trigger 5), beside an anonymous read of the page's robots value (`curl -s https://jobbliggaren.se/junior \| grep -o '<meta name="robots" content="[^"]*"'`). "Excluded by noindex" or the continuation document while the anonymous read says `index`, or the page alternating between indexed and excluded, is a STOPP to Klas (ADR 0190). At each reading also: the 5xx count for `/junior` in Crawl stats; the rejections per day on `public-job-ad-junior-it` (ADR 0190, *The junior bucket* (c)); and the box's totals for ADR 0190's table *The box against the corpus*, counts only, taken as the junior section of `public-job-page-publication-count.md` takes them (ADR 0064's amendment for #2293, r4) | §4 |
| Performance by page type: clicks, impressions, CTR, average position for `/`, the marketing pages, `/jobb/` and (later) `/lediga-jobb` | Klas | monthly | the `search-console-read` workflow's job summary (`search-console-read.md` §2) | §4 |
| Crawl stats | Klas | at the ADR 0174 D5 readings | Settings → Crawl stats | ADR 0174 D5 |
| Generative-AI visibility in Google: impressions in AI Overviews and AI Mode by page type; and the "Search generative AI features" setting, which should read Include | Klas | monthly | Search Console's generative-AI performance report; Settings → Search generative AI | §4 |
| Bing: index coverage, search performance, and AI performance where the property shows it | Klas | monthly | Bing Webmaster Tools UI | §4 |
| Real-user Core Web Vitals (CrUX, origin) | Klas, or the session he names | monthly | PageSpeed Insights web UI on `https://jobbliggaren.se/` ("Upptäck vad de faktiska användarna upplever"); record "no data" when it says so | §4 |
| Lighthouse CI (lab) | per `performance-measurement.md` §F, "Who reads the job, and when" | per `performance-measurement.md` §F | `build` workflow → job `lighthouse (observe-only)` | `performance-measurement.md` §F |
| Listed-ad supply per kommun (the input to any city-hub gate) | an agent session | when a hub step is proposed, then monthly while hubs exist | §3 | §4 |
| SERP spot checks for the fixed query list | Klas (Google, signed out, private window); Klas, or the session he names (Bing, sv-SE) | monthly | §2 | §4 (our position or "not in top 20", and the top-3 domains only) |
| AI answer test: are we cited, which page, and who is cited instead | Klas, or the session he names | monthly | §2, *The AI answer test* | §4 |
| Keyword volumes (optional) | Klas | when a hub pilot is chosen | Google Ads Keyword Planner, location Sweden, language Swedish | §4 (ranges per query) |

An agent session never answers a CAPTCHA or works around a rate limit. If a third-party page asks, the check is recorded as not taken.

## §2 The fixed query list

`lediga jobb` · `sök jobb` · `jobb göteborg` · `lediga jobb stockholm` · `jobb malmö` · `jobb uppsala` · `systemutvecklare göteborg` · `undersköterska jobb` · `sommarjobb` · `jobb utan erfarenhet`

Change the list only by a dated row in §4 saying why. A changed list breaks comparison with earlier rows.

### The AI answer test

Ten fixed questions, in Swedish, word for word. Changing one follows the same rule as the list above.

1. Var hittar jag lediga jobb i Sverige?
2. Vilka sajter har lediga jobb i Göteborg?
3. Hur hittar jag juniora IT-jobb i Sverige?
4. Vilket är det bästa gratis verktyget för att hålla koll på mina jobbansökningar?
5. Hur skriver jag ett CV som klarar rekryterarens system (ATS)?
6. Var kan jag få mitt CV granskat gratis på nätet?
7. Hur får jag veta när ett nytt jobb som passar mig dyker upp?
8. Vilka jobb kan jag söka utan erfarenhet?
9. Hur fyller jag i aktivitetsrapporten till Arbetsförmedlingen?
10. Vilka yrken har flest lediga jobb i Sverige just nu?

- Ask each question in a new chat without personal history, and wait until the answer is complete (up to 20 seconds):
  - **ChatGPT:** a temporary chat (`https://chatgpt.com/?temporary-chat=true`) with the menu at the top set to "Ej anpassad".
  - **Gemini:** a temporary chat.
  - **Copilot:** Bing's AI mode, `https://www.bing.com/copilotsearch?q=<question>`. Copilot's own page asks for a sign-in.
  - **Perplexity:** asks for a sign-in. Without an account of Klas's it is recorded as not taken.
- Record per question whether we are cited, which page, and the domains cited instead. The questions are ours, so they may be written down. Never put a job page's address in a question.

## §3 Counting listed-ad supply per kommun

The query counts listed ads by taxonomy concept id. It uses the same publication predicate as `public-job-page-publication-count.sql`: imported from Platsbanken, Active, deadline empty or not passed. It prints concept ids, counts and one boolean (`s_ok`, the S test of the hub gate). It never prints an ad, a title, a company name, or a figure about any single employer. A kommun, län or yrkesgrupp gets its own row only when it has at least 25 distinct employers (the gate's E). Those below that are counted in a total row.

```bash
ssh jp-vps 'sudo docker exec -i jobbliggaren-postgres psql -U postgres -d jobbliggaren -tA -F "|" -q -v ON_ERROR_STOP=1' \
  < docs/runbooks/seo-supply-count.sql 2>/dev/null > <a file outside the repository and every worktree>
```

- Read the release first with `sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status`, and record its sequence and verdict with the reading.
- Map the ids to names **offline**, against `src/Jobbliggaren.Infrastructure/Taxonomy/taxonomy-snapshot.json`, never against the box.
- Write the output file outside the repository and every worktree, for example into the session's scratchpad, since it is a measurement and not source. Delete it when the reading is recorded.

## §4 Record

One row per reading: date (UTC), what, the value, the release where the box was read, and who read it. Rows are never edited; a correction is a new row.

Record totals and gate outcomes only, in the form "<n> kommuner fail S". Never record a figure about a single employer, such as one kommun's largest employer's count or share. The repository is public, and its history keeps what is written here.

| Date (UTC) | Signal | Reading | Release | By |
|---|---|---|---|---|
| 2026-10-18 12:30 | Supply (§3) | listed 42 269; kommuner with ≥ 100 listed ads: 80; with ≥ 250: 35; with ≥ 500: 14; yrkesgrupper with ≥ 100: 112 | 1638, consistent | SEO/AIO audit session |
| 2026-10-18 12:32 | CrUX, origin | "Ingen data" (no field data) | – | SEO/AIO audit session |
| 2026-10-18 | Search Console, job URLs | no data yet; sitemap index resubmitted by Klas on 2026-10-18 | – | Klas |
| 2026-12-23 | Search Console, Pages, filtered to `sitemap.xml` (the report offers the index and not its parts, so 16 pages that are not job pages are included). Read afterwards from the report's history | indexed / not indexed: 10-23 12 / 42 393; 11-02 2 371 / 38 298; 11-09 2 613 / 39 320; 11-16 6 477 / 37 036; 11-22 10 808 / 33 024; 11-29 14 541 / 29 728; 12-06 17 874 / 26 395; 12-13 20 858 / 20 918; 12-18 19 370 / 21 265 | – | session #2483 |
| 2026-12-23 | The same report, reasons on 2026-12-18 | discovered, not crawled 20 187; not found 652; crawled, not indexed 366; Google chose another canonical 59; noindex 1; server error 0 | – | session #2483 |
| 2026-12-23 | Search Console, Pages, all known pages, 2026-12-18 | indexed 28.8K; not found 36 873 (ended ads: three of three sampled answer 410, which Google files here); discovered 20 187; blocked by robots.txt 8 717 and noindex 6 944 (the sampled ones are old sign-in links from job pages, which have since become forms or `nofollow`); crawled, not indexed 471; other canonical 104; redirect 4 | – | session #2483 |
| 2026-12-23 | Search Console, sitemaps | `sitemap.xml` read 2026-12-15, 46 720 discovered, 0 errors; parts 1 and 2 read 2026-12-23 | – | session #2483 |
| 2026-12-23 | Search Console, performance by page type, October (clicks / impressions / CTR / position) | home 15 / 75 / 20 % / 15.4; job 0 / 38 / 0 % / 30.1; catalogue 0 / 2 / 0 % / 1.5; other 2 / 253 / 0.79 % / 7.6; site 17 / 162 / 10.49 % / 20.2 | – | the workflow's job summary |
| 2026-12-23 | The same, November | home 64 / 204 / 31.37 % / 11.3; job 216 / 11 132 / 1.94 % / 20; catalogue 3 / 89 / 3.37 % / 1.8; other 5 / 513 / 0.97 % / 4.5; site 286 / 11 150 / 2.57 % / 19.5 | – | the workflow's job summary |
| 2026-12-23 | Search Console, performance, last 28 days | site 748 clicks, 28.8K impressions, CTR 2.6 %, position 17.7 | – | session #2483 |
| 2026-12-23 | Search Console, generative AI, last 3 months (clicks / impressions / CTR). Setting: Include | site 170 / 2.49K / 6.8 %; job 165 / 2.38K / 6.9 %; `/junior` 1 / 8; `/lediga-jobb` 0 / 2. Last 28 days: site 151 / 2.12K / 7.1 % | – | session #2483 |
| 2026-12-23 | Search Console, job postings and links | valid job postings 2.62K, invalid 0; external links 23, internal 422 829 | – | session #2483 |
| 2026-12-23 | Bing | indexed 3.6K, warning 6.9K, excluded 8.0K, error 0; sitemap 43.6K discovered; 3 months: 24 clicks, 711 impressions; AI citations 100, on 20 pages (of the 16 rows read, 15 are job pages and one is `/junior`) | – | session #2483 |
| 2026-12-23 | Core Web Vitals, Search Console | not enough data in 90 days, mobile and desktop. #1068 stays as it is | – | session #2483 |
| 2026-12-23 14:49 | `/junior` | live value `noindex, follow`, because the floor fails: N 77 (needs 100), E 41, S ok. Bing lists the page as noindex, crawled 2026-12-20. The robots value and the floor agree, so this is ADR 0190's rule and not a fault | 1771, consistent after the reading (it was rolling out during it) | session #2483 |
| 2026-12-23 14:49 | Supply (§3) | listed 47 001; kommuner with ≥ 100 listed ads: 87; with ≥ 250: 41; with ≥ 500: 17; 0 kommuner fail S; yrkesgrupper with ≥ 100: 119 | 1771, as above | session #2483 |
| 2026-12-23 | SERP spot check, Bing, in Klas's signed-in browser, first page | we are on none of the ten. Of the ten lists, Indeed and Ledigajobb are on 10, Arbetsförmedlingen on 8, Jooble on 7, Jobbsafari on 5. In first place: Arbetsförmedlingen 5, Indeed 3, Jooble 1, USK-jobb 1. Google: not taken | – | session #2483 |
| 2026-12-23 | AI answer test (§2), first reading | cited in 0 of 30 answers (ChatGPT, Bing's AI mode, Gemini). Perplexity not taken: it asks for a sign-in. Table below | – | session #2483 |
| 2026-12-25 | A change, not a reading: listed job pages get the section "Krav och meriter i annonsen" (#2484, PR #2545, ADR 0214), which quotes the ad's own requirements and merits. In a sample of 3 576 open ads, 2 596 get it | the before values are the rows of 2026-12-23: job pages in November 216 clicks / 11 132 impressions / 1.94 % / position 20; valid job postings 2.62K; generative AI on job pages, 3 months, 165 / 2.38K / 6.9 %. First comparison: the monthly reading on 2027-01-20 | the release that PR #2545 becomes | session #2484 |
| 2026-12-26 | A change, not a reading: `/lediga-jobb` and `/junior` get one fixed passage each that search results and AI answers may quote (#2486, PR #PRNUM, ADR 0176 D9). Rows, counts and names stay withheld | the before values are the rows of 2026-12-23: generative AI, 3 months, clicks / impressions: `/junior` 1 / 8, `/lediga-jobb` 0 / 2; cited in 0 of 30 AI answers. `/junior` is `noindex` until it has 100 ads, so expect a change on `/lediga-jobb` first. First comparison: the monthly reading on 2027-01-20 | the release that PR #PRNUM becomes | session #2486 |

### AI answer test, 2026-12-23: who is cited instead

"None" means that the answer named no source.

| # | ChatGPT | Bing's AI mode | Gemini |
|---|---|---|---|
| 1 | Arbetsförmedlingen, LinkedIn, Indeed, Jobbsafari, Offentliga Jobb | Arbetsförmedlingen, Ledigajobb, Jobbsafari | Arbetsförmedlingen, CV-mallen |
| 2 | Arbetsförmedlingen, Indeed, Jobbsafari and eleven more | Arbetsförmedlingen, Göteborgs Stad, Jooble, Indeed, Ledigajobb and two more | Arbetsförmedlingen, Göteborgs Stad, Manpower, Jobbsafari |
| 3 | Arbetsförmedlingen, LinkedIn, Indeed, Jobbsafari, Ledigajobb, Academic Work | TechSverige, Indeed | JuniorJobs |
| 4 | Teal, Huntr, Simplify | Teal, Simplify | Teal, Google Sheets, Notion, Simplify |
| 5 | None | Indeed, Resumly, Columbia University, FormaCV | None |
| 6 | Talentview, Talea, CV-lyftet, Findigo, Topptalang | Arbetsförmedlingen, CV-mallar, Enhancv, CV-lyftet | Akavia, ST, Akademikerförbundet SSR, Kommunal, Arbetsförmedlingen |
| 7 | None | Arbetsförmedlingen, LinkedIn, Indeed | Mindcase |
| 8 | Indeed, Chansen | Arbetsförmedlingen, Indeed | None |
| 9 | Arbetsförmedlingen | Arbetsförmedlingen | Arbetsförmedlingen, Akademikernas a-kassa |
| 10 | None | SCB, Arbetsförmedlingen, YouTube | Ekonomifakta, Arbetsförmedlingen, Saco. It says that no live figure exists |

## §5 Competitors, read 2026-12-23

Klas asked for this on #2483. Page counts come from each site's public sitemap. Ahrefs shows only verified domains on the free plan, so there are no traffic figures.

| Site | Pages by place, occupation and both | What else it has that we do not |
|---|---|---|
| Arbetsförmedlingen | not counted | the source of the ads, and the name everyone cites |
| Indeed | not counted: its robots.txt names no sitemap | on the first page for all ten searches |
| Ledigajobb | 21 county pages, 739 `lediga-jobb` pages, 2 884 category pages such as `sommarjobb/ale`, three files of occupation pages (50 000 in the first) | 6 946 employer pages, 149 articles, a yearly job report |
| Jobbsafari (Jobbland now redirects here) | 339 places, 193 categories, 2 478 job titles, 996 skills, 1 401 place and title, 2 252 place and category | salary pages per occupation, 203 articles, questions and answers on each page |
| Jooble | 23 files of search pages, 1 000 in the first | – |
| Offentliga Jobb | 822 `lediga-jobb` pages | public sector only |
| JuniorJobs | one start page was read | cited by Gemini for junior IT jobs, where our `/junior` is noindex |
| Teal, Huntr, Simplify | – | cited for keeping track of applications. None of them is Swedish |

What the pages have in common: the place or the occupation in the address, title and heading, a list of current ads, links to nearby combinations, and a job alert. What we do not copy: near-identical pages in the thousands, search phrases as pages, and a count in the title (ADR 0120).
