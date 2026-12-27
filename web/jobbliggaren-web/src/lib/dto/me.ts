import { z } from "zod";

/**
 * `GET /api/v1/me` — current authenticated user.
 *
 * Roles modelleras som `z.array(z.string())` (required, ej optional) för att
 * matcha backend `IReadOnlyList<string>`. Tom array tillåten — `undefined`
 * inte. Detta fångar TD-7-original-buggen där `roles?: string[]` tyst
 * accepterade saknad nyckel som tom lista.
 *
 * Schema:t är icke-strikt per ADR 0020 §4 — extra fält från backend ignoreras.
 * Säkerhetsmässigt OK eftersom `roles` är auth-beslutskällan och valideras
 * strikt; eventuella extra fält kan inte användas för privilege-escalation
 * från frontend-koden. Avvägningen prioriterar forward-compat (backend kan
 * lägga till fält utan att bryta frontend) över tight binding.
 */
export const currentUserSchema = z.object({
  userId: z.string(),
  email: z.string(),
  roles: z.array(z.string()).readonly(),
});

export type CurrentUserDto = z.infer<typeof currentUserSchema>;

/**
 * ADR 0080 Vag 4 PR-6 — digest-kadens för bakgrundsmatchnings-notiser. Speglar
 * backend `DigestCadence`-enumen, som serialiseras BY NAME på wire
 * (`[JsonConverter(typeof(JsonStringEnumConverter))]`) — så detta är ett
 * sträng-enum med de exakta wire-värdena `Daily`/`Weekly` (PascalCase, engelska
 * kod-identifierare per språkpolicyn §1). De svenska etiketterna
 * Daglig/Veckovis lever ENBART i UI-copyn (`messages/{sv,en}/settings.json`),
 * aldrig på wire. En okänd kadens får schemat att förkasta svaret (strikt enum),
 * parallellt med `me-matches` `grade`-mirrorn.
 */
export const digestCadenceSchema = z.enum(["Daily", "Weekly"]);

export type DigestCadence = z.infer<typeof digestCadenceSchema>;

/**
 * `GET /api/v1/me/profile` — JobSeeker-profil.
 *
 * `createdAt` är ISO 8601-string på wire (DateTimeOffset). Ingen Date-cast
 * här — UI-formatering är konsumentansvar. Se ADR 0020 §6.
 *
 * F4-12 PR-B (ADR 0076): profilen bär nu även matchnings-önskemålen +
 * `hasStatedDesiredOccupation` (härlett serverside: true så snart minst en
 * yrkesgrupp angetts — driver setup-nudgen på /oversikt). Backend returnerar
 * alltid fälten (required, ej optional — `IReadOnlyList<string>` aldrig null);
 * `undefined` skulle maskera kontraktsdrift. `.readonly()` speglar
 * `IReadOnlyList<string>`. Schemat förblir icke-strikt per ADR 0020 §4.
 */
export const jobSeekerProfileSchema = z.object({
  id: z.string(),
  language: z.string(),
  // ADR 0080 Vag 4 PR-6: background-match notification consent (opt-in, GDPR
  // Art. 6/7, default OFF per PR-1) + the digest cadence for accumulated Strong
  // matches. Backend always projects both additively on the JobSeekerProfileDto
  // → required keys; `undefined` would mask contract drift. Read back so the
  // consent card pre-fills the user's current state. The cadence is only
  // meaningful when the toggle is on; the wire still always carries it (the
  // engine default is Weekly). (TD-115: the legacy emailNotifications/
  // weeklySummary keys were retired — they gated no email path.)
  backgroundMatchNotificationsEnabled: z.boolean(),
  digestCadence: digestCadenceSchema,
  // ADR 0087 D5 / bevakning F4 (#803): consent for the followed-company email
  // digest. A DISTINCT processing purpose from the background-match consent
  // above (its own flag, its own Art. 7 timestamps, its own endpoint) — but the
  // two SHARE `digestCadence` (ADR 0087 D2), which is why only one card renders
  // a cadence control. After 7C the in-app follow-rail runs for every follower
  // regardless of this flag (Art. 6(1)(b)); the flag gates the EMAIL channel
  // only (Art. 6(1)(a), default OFF). Backend always projects it → required key.
  followedCompanyNotificationsEnabled: z.boolean(),
  // #2413: the e-mail consent (Art. 6(1)(a)/7, default OFF), the channel every notification mail
  // passes through. A missing key reads as no consent, never as a grant.
  notificationMailConsentEnabled: z.boolean().default(false),
  // #1665: the Branschbevakning mail consent (Art. 6(1)(a)/7, default OFF). A missing key reads as no consent.
  criterionAdMailConsentEnabled: z.boolean().default(false),
  // #1665: whether the report lists the good matches (default OFF). A missing key reads as not chosen.
  goodMatchReportMailEnabled: z.boolean().default(false),
  // #1665: whether the report lists the top matches (default OFF). A missing key reads as not chosen.
  topMatchReportMailEnabled: z.boolean().default(false),
  // ADR 0164 (#2107): the Toppmatch and summary pauses, `true` = on (the default for every user).
  // Not consents: each only stops mails the consents already cover. The backend always projects
  // them → required keys.
  topMatchMailEnabled: z.boolean(),
  matchSummaryMailEnabled: z.boolean(),
  // #1665: the whole periodic report, `true` = on (the default for every user). A pause like the two above. An API that
  // does not know it yet sends no key, and it pauses nothing, so a missing key reads as on.
  periodicReportMailEnabled: z.boolean().default(true),
  // ADR 0188 (#2265): whether the junior quick link shows in the /jobb hero, `true` = shown (the default for every
  // user). The backend always projects it → required key.
  juniorQuickLinkEnabled: z.boolean(),
  createdAt: z.string(),
  hasStatedDesiredOccupation: z.boolean(),
  preferredOccupationGroups: z.array(z.string()).readonly(),
  preferredRegions: z.array(z.string()).readonly(),
  // Spår 3 PR-D (ADR 0076-amendment 2026-06-21): kommun-axeln. Backend
  // projicerar nu `PreferredMunicipalities` (`IReadOnlyList<string>`, aldrig
  // null) → required (ej optional), `.readonly()` speglar kontraktet. Läses
  // tillbaka för pre-fill så region + kommun submittas atomiskt (NOTE-1).
  preferredMunicipalities: z.array(z.string()).readonly(),
  // #551 punkt 4: distans-axeln. Required, INTE optional: ett utelämnat fält hade
  // maskerat kontraktsdrift som "användaren vill inte ha distans".
  //
  // ⚠ Det som gör `required` SANT är inte den här kommentaren utan pinnar på andra
  // sidan wire:t. Namnen står OBRUTNA så ett svep hittar dem:
  //   MatchPreferencesTests.Profile_carries_preferredRemote_false_for_a_user_who_never_set_it
  //   MatchPreferencesContractParityTests — fäller varje dimension som inte når
  //   läsprojektionen ELLER skrivkontraktet. Den ordningen är inte akademisk: det här fältet gjordes
  // required på styrkan av ett PÅSTÅENDE om backend som var falskt, och varje
  // enhetstest förblev grönt eftersom fixturerna uppdaterats till att matcha
  // antagandet. En required-nyckel utan pin på wire:t är en obevisad hypotes.
  preferredRemote: z.boolean(),
  preferredEmploymentTypes: z.array(z.string()).readonly(),
  // STEG 3 / ADR 0079 (Beslut 1): the CV-seeded, editable, trusted skill chips.
  // Backend always returns the list (`IReadOnlyList<string>` never null) →
  // required key (`undefined` would mask contract drift).
  // An api from before #2516 also sends a general `experienceYears`, dropped here:
  // years belong to an occupation.
  preferredSkills: z.array(z.string()).readonly(),
  // exp-per-occ (ADR 0079-amendment PR-4): the persisted per-occupation
  // experience overlay — a SPARSE subset of `preferredOccupationGroups`, each
  // entry `{conceptId, years}` with `years` a nullable int (`null` = stated but
  // not specified; the engine never scores it, ADR 0071). Backend always
  // returns the array (`IReadOnlyList<...>` never null) → required key, with a
  // tolerant `.default([])` so an older backend that omits it still parses
  // (forward-compat, ADR 0020 §4).
  preferredOccupationExperience: z
    .array(
      z.object({
        conceptId: z.string(),
        years: z.number().int().nullable(),
      })
    )
    .default([]),
});

export type JobSeekerProfileDto = z.infer<typeof jobSeekerProfileSchema>;
