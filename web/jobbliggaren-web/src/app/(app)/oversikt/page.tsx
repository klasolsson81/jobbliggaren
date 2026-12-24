import { redirect } from "next/navigation";
import { getServerSession } from "@/lib/auth/session";
import { getMyProfile } from "@/lib/api/me";
import { getPipeline } from "@/lib/api/applications";
import { getSavedJobAds } from "@/lib/api/saved-job-ads";
import { getRecentSearches } from "@/lib/api/recent-searches";
import { getMatchCount } from "@/lib/api/match-count";
import {
  getCompanyWatches,
  getNewFollowedCompanyAdCount,
} from "@/lib/api/company-follows";
import {
  getCompanyWatchCriteria,
  getCriterionNewAdCounts,
  getCriterionReference,
} from "@/lib/api/company-criteria";
import { getTaxonomyTree } from "@/lib/api/taxonomy";
import { getCvProposalSource } from "@/lib/api/resumes";
import { resolveSkillLabels } from "@/lib/api/skills";
import { hasSeenSetupWelcome } from "@/lib/onboarding/setup-welcome";
import { getSetupState, hasSavedMatchingChoices } from "@/lib/onboarding/setup-state";
import { persistedNoticesFromProfile } from "@/lib/onboarding/welcome-notices";
import { OversiktPage } from "@/components/oversikt/oversikt-page";
import { MatchSetupLauncher } from "@/components/onboarding/match-setup-launcher";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageFeedback } from "@/components/feedback/page-feedback";

export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("oversikt");
  return { title: t("meta.title") };
}

/** CV-importflödets route (wizardens yrkes-steg tom-state-länk). */
const IMPORT_CV_HREF = "/cv/importera";

/**
 * F6 P5 Punkt 4 — `/oversikt` route. Per-user-data: ingen delad cache.
 * CTO-dom 2026-05-24 D2: `force-dynamic` + per-request `Promise.all` mot
 * 5-6 befintliga endpoints. Inget composer-endpoint, ingen Worker-cache.
 *
 * GDPR + ADR 0045 klass (a) auth-gated 300ms p95: ingen shared cache.
 */
export const dynamic = "force-dynamic";

export default async function OversiktRoute({
  searchParams,
}: {
  // Both setup links resume the existing rail with ?matchsetup=1.
  searchParams: Promise<{ matchsetup?: string }>;
}) {
  const user = await getServerSession();
  if (!user) redirect("/logga-in");

  // #742 — starta taxonomi-hämtningen EAGER (oawaitad) så den överlappar fan-out:en
  // istället för att serialisera en round-trip EFTER den för setup-gren-användare
  // (första-gången/onboarding = appens långsammaste paint). Konsumeras först när
  // `setupRequest` (nedan); för icke-setup-laddningar slängs löftet. Det ligger
  // off the critical path (körs parallellt med fan-out:en, resultatet konsumeras
  // aldrig) → noll adderad wall-clock-latency. `getTaxonomyTree` returnerar ett
  // Result och kastar aldrig i en giltig request-scope (cookie-läsning + try/catch),
  // så det svävande löftet ger ingen unhandled rejection. Data-cachen är per-
  // användare (Authorization-nyckel, `private`, revalidate 3600) — första
  // laddningen/timme är alltså kall men oblockerande.
  const taxonomyPromise = getTaxonomyTree();
  // #1681 del 3 — referensträdet ger branschbevakningarnas rader sin människoetikett
  // (`deriveDisplayLabel`). Startas EAGER av samma skäl som taxonomin ovan, så det överlappar
  // fan-out:en i stället för att serialisera en round-trip efter den.
  //
  // ⚠ Men det skiljer sig från taxonomilöftet på den punkt som betyder något: taxonomins löfte
  // awaitas VILLKORAT (bara i setup-grenen) och dess docblock påstår därför "noll adderad
  // wall-clock-latency". Det här awaitas OVILLKORAT och adderar `max(0, ref − långsammaste
  // fan-out-benet)`. Läs alltså inte grannens noll-latens-mening som om den täckte båda.
  // Läsningen är `revalidate`-cachad per användare (~100 kB, ingen forcerad `no-store`), så
  // kostnaden är kall en gång per fönster och inte per request.
  const criterionReferencePromise = getCriterionReference();
  const [
    profile,
    pipeline,
    savedJobAds,
    recentSearches,
    matchCount,
    newFollowedCompanyAdCount,
    criterionNewAdCounts,
    companyWatches,
    criteria,
  ] = await Promise.all([
    getMyProfile(),
    getPipeline(),
    // #726 — deadline-notisen läser nu riktig `expiresAt` ur de sparade
    // annonserna (findUpcomingSavedJobDeadlines).
    getSavedJobAds(),
    // includeCount=false skippar slow per-row JobAds-COUNT (TD-94). /oversikt
    // använder bara label + lastViewedAt för senaste-sökning-notisen; "N nya
    // träffar" hämtas lazy klient-side (SavedSearchNoticeText).
    getRecentSearches(false),
    // ADR 0079 STEG 6 — live match-count för notisen. Degraderar CIVILT och
    // OBEROENDE av övriga källor: ett fel (nätverk/auth mid-render/rate-limit)
    // får aldrig reject:a Promise.all eller redirecta — den löses till null
    // nedan så resten av feeden renderar och match-notisen bara utelämnas
    // (ALDRIG fallback till mock-siffran). `kind: "ok"` → number, allt annat →
    // null. Notera: till skillnad från de auth-kritiska källorna driver ett
    // unauthorized HÄR ingen redirect (notisen är icke-kritisk yta).
    getMatchCount(),
    // Bevakning F2 (#801, RF-6=6B) — "Nya annonser från bevakade företag"-count
    // (nya sedan senaste /foretag-besök) för Företagsbevaknings-notisen (#726).
    // Degraderar CIVILT och OBEROENDE precis som `getMatchCount`: ett fel får
    // aldrig reject:a Promise.all eller redirecta — det löses till 0 nedan.
    getNewFollowedCompanyAdCount(),
    // ADR 0175 D7 (#1663) — "N nya" per Branschbevakning, a delta read of its own. Unlike the row
    // above it travels WHOLE and is never degraded to 0: only `ok` gives the card its pills, and
    // every other kind, unauthorized included, renders the card without them and drives no redirect.
    getCriterionNewAdCounts(),
    // #1558 — the followed-company list, for Foretagsbevakning's standing summary. The section's
    // only other source is the watermark delta above, which the visit to /foretag/bevakade/nya
    // advances, so after that visit it is 0 and the section rendered as empty for an
    // account that follows companies with active ads. The Result travels WHOLE to the component
    // (never degraded to a count like the row above): only a Result can tell "you follow nothing"
    // from "the list could not be read", and the summary must say different things in those two
    // cases. A CTO decision (2026-08-29): this is initial data for a section, so it is fetched
    // here in the fan-out, never lazily client-side.
    getCompanyWatches(),
    // #1681 del 3 (ADR 0139) — branschbevakningarna med sina TVÅ annonstal per rad. Result:et
    // reser HELT till komponenten (aldrig degraderat till en array): bara ett Result skiljer "du
    // har inga branschbevakningar" från "listan kunde inte läsas", och blocket säger olika saker
    // i de två fallen. Initial data för en sektion, alltså hämtat här i fan-out:en och aldrig
    // lazy klient-side — samma CTO-dom som `getCompanyWatches` ovan.
    //
    // Rutten bär en EGEN rate-limit-hink (`CompanyWatchCriteriaList`, 5 burst / 3 per minut),
    // inte `MeListRead`, så den här sidan lägger noll tokens på den delade hinken. Ett besök inom
    // minuten får listan som sessionen redan har (ADR 0209), så tät navigering tömmer inte hinken.
    getCompanyWatchCriteria(),
  ]);

  // Unauthorized mid-render (token expired mellan layout-check och här):
  // redirecta. Övriga fel ⇒ degraderad render i OversiktPage.
  if (
    profile.kind === "unauthorized" ||
    pipeline.kind === "unauthorized" ||
    savedJobAds.kind === "unauthorized" ||
    recentSearches.kind === "unauthorized"
  ) {
    redirect("/logga-in");
  }

  // ADR 0079 STEG 6 — live match-count → number | null. Endast `ok` ger en
  // siffra; alla andra Result-kinds (unauthorized/rateLimited/error) blir null
  // ⇒ match-notisen utelämnas (degraderad render), aldrig mock-fallback.
  const matchCountValue = matchCount.kind === "ok" ? matchCount.data.count : null;

  // Bevakning F2 (#801, RF-6=6B) — live "Nya annonser från bevakade företag"-count → number. Endast
  // `ok` ger den riktiga siffran; alla andra Result-kinds (unauthorized mid-render / rateLimited /
  // error) degraderar till 0 (honest fallback — raden visar alltid en siffra, aldrig en mock). En
  // unauthorized HÄR driver ingen redirect (icke-kritisk yta, paritet `newMatchCount`).
  const newFollowedCompanyAdCountValue =
    newFollowedCompanyAdCount.kind === "ok" ? newFollowedCompanyAdCount.data.count : 0;

  // #1681 del 3 — trädet konsumeras här, ovillkorat. Degraderar CIVILT: utan träd får raderna
  // ingen härledd etikett och faller till användarens egen, därefter till den neutrala — men
  // ANNONSTALEN, som är blockets poäng, står kvar. Ett `null` betyder alltså "ingen härledd
  // rubrik", aldrig "inga siffror".
  const criterionReference = await criterionReferencePromise.then((r) =>
    r.kind === "ok" ? r.data : null,
  );

  const setupWelcomeSeen = await hasSeenSetupWelcome();
  const { matchsetup: matchsetupParam } = await searchParams;

  const setupState = getSetupState(profile);
  const setupRequest = setupState !== "incomplete" ? null
    : matchsetupParam === "1" ? "resume"
    : !setupWelcomeSeen ? "welcome" : null;

  // Only an opening request consumes the eagerly started taxonomy read. A failed read
  // leaves the continuation available with a retry; saved skills keep their id fallback.
  const setupProfile = setupRequest !== null && profile.kind === "ok" ? profile.data : null;
  const [taxonomy, persistedSkillGroups, cvProposalSource] = setupProfile
    ? await Promise.all([
        taxonomyPromise.then((r) => (r.kind === "ok" ? r.data : null)),
        resolveSkillLabels(setupProfile.preferredSkills).then((r) =>
          r.kind === "ok" ? r.data : [],
        ),
        // Unread is the same as none: the guide then offers the upload.
        getCvProposalSource().then((r) => (r.kind === "ok" ? r.data : null)),
      ])
    : [null, [], null];

  return (
    <>
      <OversiktPage
        profile={profile}
        pipeline={pipeline}
        savedJobAds={savedJobAds}
        recentSearches={recentSearches}
        matchCount={matchCountValue}
        newFollowedCompanyAdCount={newFollowedCompanyAdCountValue}
        companyWatches={companyWatches}
        criteria={criteria}
        criterionReference={criterionReference}
        criterionNewAdCounts={criterionNewAdCounts}
        setupUnavailable={setupRequest !== null && taxonomy === null}
      />
      <MatchSetupLauncher
        request={setupRequest}
        data={taxonomy !== null && setupProfile !== null ? {
          occupationFields: taxonomy.occupationFields,
          regions: taxonomy.regions,
          employmentTypes: taxonomy.employmentTypes,
          persistedOccupationGroups: setupProfile.preferredOccupationGroups,
          persistedRegions: setupProfile.preferredRegions,
          persistedMunicipalities: setupProfile.preferredMunicipalities,
          persistedRemote: setupProfile.preferredRemote,
          persistedEmploymentTypes: setupProfile.preferredEmploymentTypes,
          persistedSkills: setupProfile.preferredSkills,
          persistedSkillGroups,
          persistedOccupationExperience: setupProfile.preferredOccupationExperience,
          importCvHref: IMPORT_CV_HREF,
          cvProposalSource,
          persistedNotices: persistedNoticesFromProfile(setupProfile),
          resumeStep: hasSavedMatchingChoices(setupProfile) ? 1 : 0,
        } : null}
      />
      <PageFeedback pageKey="overview" />
    </>
  );
}
