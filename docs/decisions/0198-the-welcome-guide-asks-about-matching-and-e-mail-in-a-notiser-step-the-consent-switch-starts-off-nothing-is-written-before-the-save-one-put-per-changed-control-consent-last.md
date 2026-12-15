# ADR 0198 — The welcome guide asks about matching and e-mail in a Notiser step: the consent switch starts off, nothing is written before the save, and the save is one PUT per changed control with the consent last

**Date:** 2026-12-14
**Status:** Accepted
**Deciders:** Klas Olsson (controller and product owner), by his directive and his two answers of 2026-12-14, verbatim under Context 3 and 5 ·
`senior-cto-advisor` (binding ruling of 2026-12-14, `docs/reviews/2026-12-14-2404-form-cto.md`, its D1–D11; promoted with the PR) on the reports of
`security-auditor` (`docs/reviews/2026-12-14-2404-form-security.md`: the form approved on conditions W1–W16, and the signature S1; promoted with the PR),
`design-reviewer` and `dotnet-architect` (form reports of the same date; inputs, local-only, so what binds from them is restated here and no tracked text points
to their finding numbers)
**Amends:** ADR 0080, by a dated local pointer: Beslut 5's surface clause is replaced for the welcome guide only. ADR 0077, by a dated local pointer:
Amendment 2026-07-03 (b) is amended to seven steps and a save that writes more than the preferences. ADR 0144, by its Amendment 2026-12-14 (#2404): row 7 is
signed for the guide's surface and row 8 is not. ADR 0164 gets a dated pointer and nothing in it changes.
**Related:** [#2404](https://github.com/klasolsson81/jobbliggaren/issues/2404) (the issue this ADR ships under) ·
[#1662](https://github.com/klasolsson81/jobbliggaren/issues/1662) (the notification epic) · ADR 0077 · ADR 0080 Beslut 5 · ADR 0144 (Decision 4 rows 7 and 8;
Amendment 2026-10-11 (b)) · ADR 0146 (replay on a concurrency conflict) · ADR 0164 (D5, D6) · ADR 0162 D11, 0168 and 0175 (rest on Beslut 5 and are not touched) ·
CLAUDE.md §9.2, §9.6 · AGENTS.md §5, §12
**Measured against:** branch `feat/welcome-matching-and-mail-step`, the build commit `d95ca82bb` on `80d602a5d`, read on 2026-12-14 (a rebase gives the commit a
new hash; the branch name stays). The backend facts under *Consequences* were read at the same head.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. Klas's words are quoted as
> the brief gives them, the escalation texts as `security-auditor`'s report records them, and the quotations from ADR 0077 and ADR 0080 from their local files,
> since both are gitignored and a reader of this ADR cannot open them. The rulings' labels (CTO D1–D11, security W1–W16 and S1) are their own and are not this
> ADR's D1–D7. The code facts were read at the head named above.
>
> **Numbering.** 0198 was checked free on 2026-12-14 by `adr-keeper` (the `docs/decisions/README.md` on `origin/main`, whose last row is 0197; every worktree's
> `docs/decisions/` and the main copy; the files of the open PRs; no claim found). The ADR lies in the ignored 0071–0199 range and needs `git add -f` and a README row
> (precedent 0154, 0156–0164, 0190–0197).

---

## Context

1. **What the guide was.** The welcome guide is one fixed-size rail modal that asks about occupations, skills, locations and employment types and nothing about
   notices. ADR 0077's Amendment 2026-07-03 gives its form: "a 272px left rail (6 steps + live meta + a live match counter)", and (b) "client-only draft, nothing
   persisted until the single explicit `PUT /me/match-preferences` at "Spara matchning" (propose-and-approve)".
2. **Where consent was invited.** The background-match consent is row 7 of ADR 0144 Decision 4 (`settings.backgroundMatch.toggleLabel`, "Matcha nya annonser åt
   mig", with the bound description `settings.backgroundMatch.toggleDescription`, variant 3 per ADR 0144 Amendment 2026-10-11 (b)). It is a consent under Art. 6(1)(a).
   The e-mail master and the Toppmatch and summary switches are pauses inside the consents and never a consent or a withdrawal (ADR 0164 D1, D2). ADR 0080
   Beslut 5 fixes the surface: "opt-in invitation is in `/inställningar` only (passive). No nudge, no banner, no modal prompt." (Klas, 2026-06-24). Until now the
   guide asked for neither the consent nor the mail.
3. **The directive.** On 2026-12-14 Klas wrote, word for word:

   > Välkomstsetup. Den frågar inte om matchning, notiser etc. Jag tror vi behöver ett väldigt enkelt steg, med snygga toogle etc. För Matchning (På som standards). E-post notiser (Av som standard, om man sätter den PÅ, kommer flera toogles upp, t ex. Direktmail vid Toppmatch, Dagliga mail, Veckomail, etc... DVS säter man E-post Notiser till PÅ, så blir alla "automatiskt" PÅ, men man kan enkelkt stänga av (Eller så har vi t ex. Mail vid toppmatch på, samt veckorapport PÅ, som standard, övriga av).

4. **Why "På som standard" was not followed.** `security-auditor` ruled the first half of the directive, matching on by default, a Blocker that nothing can accept. Row 7 rests
   on consent, and a pre-ticked switch is no consent: recital 32 GDPR, the Court of Justice in *Planet49* (C-673/17, 2019-10-01) and EDPB Guidelines 05/2020 ¶79
   (pre-ticked boxes are invalid, and merely proceeding with a service is no active indication). It would also make three sentences of the published privacy policy false
   (`privacy.sections[6]` and `[10].list[6]`, version 2026-12-06: "Båda är avstängda som standard", "sker bara för det du själv aktivt slår på", and that consent is withdrawn
   "i dina inställningar"; Art. 5(1)(a) and 13). With free navigation in the rail and "Hoppa över", a save could also write a consent whose bound text the user had
   never seen.
5. **The two escalations, and Klas's answers.** `security-auditor` escalated two questions. Klas answered both on 2026-12-14. Each block below is her text, as
   her report records it; the question is the one Klas was asked and the answer is the option he chose, which was the recommended one in both.

   **Question 1.**

   > **"Matchning (På som standard)" går inte.** Brytaren "Matcha nya annonser åt mig" bygger på användarens samtycke, och en förvald brytare är inget samtycke (EU-domstolen, Planet49; EDPB 05/2020 punkt 79). Vår integritetspolicy säger dessutom "Båda är avstängda som standard". Det jag godkänner är att brytaren finns i guiden men startar **av**, och att användaren slår på den själv. Matchningen i Jobb (sortering efter dina val) är redan på för alla utan samtycke och påverkas inte. E-post av som standard fungerar som du vill: när e-posten slås på visas Toppmatch och sammanfattning redan på, och veckovis är förvalt. **Fråga:** Ska guiden ha matchningsbrytaren på de villkoren? Det ersätter ditt beslut 2026-06-24 om att samtycket bara erbjuds på inställningssidan, utan uppmaning eller modal, men bara för välkomstguiden. Överallt annars gäller beslutet fortfarande. (Rek.: ja, brytaren startar av.)

   - Question: "Ska guiden ha matchningsbrytaren på de villkoren?"
   - Klas's answer: "Ja, brytaren startar av (Rek.)"
   - What it settles: the consent switch is in the guide and starts off, and it replaces ADR 0080 Beslut 5's surface clause for the welcome guide only.

   **Question 2.**

   > **Vill du i stället ha matchningen på utan samtycke?** Det betyder en annan rättslig grund (berättigat intresse). Det kräver en intresseavvägning, en ny konsekvensbedömning, att registret ändras och att integritetspolicyn skrivs om, och användarna ska få en tydlig rätt att invända. Den som redan har sagt nej eller återkallat får aldrig matchas igen på den grunden (EDPB 05/2020 punkt 122–123). Det hör inte hemma i #2404, och jag godkänner det inte här. **Fråga:** Ska det utredas som ett eget ärende? (Rek.: nej.)

   - Question: "Ska det utredas som ett eget ärende?"
   - Klas's answer: "Nej, inget eget ärende (Rek.)"
   - What it settles: matching on legitimate interest, Art. 6(1)(f), is not investigated. The legal basis and the policy text are unchanged, and nothing in this ADR depends on that question.
6. **The surface clause this replaces.** ADR 0080 Beslut 5, "Consent surface (Klas product 2026-06-24)": "opt-in invitation is in `/inställningar` only (passive). No nudge, no banner, no modal prompt."
   `security-auditor` records that it is Klas's product decision and not a rule of law: GDPR does not forbid asking for consent in a modal, and EDPB ¶82 allows a request to interrupt use. Klas's
   directive can therefore replace it, and only for the guide: an unbounded replacement would read as permission to ask for consent everywhere, and ADR 0162 D11, 0168 and 0175 rest on Beslut 5.
7. **A second surface for row 7 needs a signature.** ADR 0144 Decision 4 lets a bound string move only with `security-auditor`'s signature. Its Amendment 2026-10-11 (b) exempts only "A move of rows 7 and 8 on the page needs no new signature" (on two stated conditions),
   and the guide is a second surface, not a move on the page. The signature is S1, recorded in ADR 0144's Amendment 2026-12-14.
8. **What the guide's save could not do.** ADR 0077's "single explicit `PUT /me/match-preferences`" cannot carry five more settings. A combined write (one endpoint, command or server action with a settings
   object) is ruled out by ADR 0164 D5 and ADR 0146: a replay from a stale read lays all the old values over another tab's commit and re-grants a withdrawal. The five single-control PUTs already exist
   (`/background-match-notification-consent`, `/notification-mail`, `/top-match-mail`, `/match-summary-mail`, `/digest-cadence`), each with `MeWritePolicy`.

## Decision

The welcome guide gets a **Notiser** step of its own, the sixth of seven. The matching consent switch in it starts in its saved state, which is off for a new user. Nothing is written until "Spara matchning", and the save then
writes the preferences and one PUT for each shown control whose value changed, the consent last, stopping at the first refusal. ADR 0080 Beslut 5's surface clause is replaced for this guide only, and everywhere else it stands.

Three calls in this ADR are `senior-cto-advisor`'s own, taken under Klas's delegation, and the ruling sends Klas no question on them: the title of Klart ("Dina val är sparade"), the lock while the save runs (D5), and the seed of the master
switch (D2). The ruling records that Klas can override any of them after the merge.

### D1 — The step: seven steps, Notiser sixth

The rail is Start, Yrken, Kompetenser, Orter, Anställningsform, **Notiser**, Granska, then Klart. Notiser is index 5, Granska 6 and Klart 7 (`STEP_NOTISER`, `STEP_GRANSKA`, `STEP_DONE`). `RAIL_STEPS` is `as const`,
the step index is a union type, and the `switch`es over it end with `assertNever`. The counter's total comes from `RAIL_STEPS.length`, and the mobile progress shows seven segments.

- The step has its own heading, "Notiser" (the name of the section on Mina sidor), and no intro text.
- It sits before Granska and never after the save, so the guide has one saving moment and Klart keeps meaning done.
- "Hoppa över det här steget" works as on every step before Granska: it moves on and keeps the draft as it is. It never switches anything on.
- The Start step's pitch is unchanged. The step is worded so that background matching does not appear to run regardless of its switch: row 7's bound text is conditional ("Slår du på det …").

This amends ADR 0077's Amendment 2026-07-03. Its "(6 steps …)" is seven, and its (b) now reads: client-only draft, nothing persisted until the explicit `PUT /me/match-preferences` at "Spara matchning", followed by up to five notice PUTs, one for each shown control that
changed (D3). This ADR amends only the step count and (b); (a), (c) and (d) of the amendment are not touched.

### D2 — The step's form

| What Klas wrote | What the step does |
|---|---|
| "För Matchning (På som standards)" | Not followed (Context 4). The switch starts in its saved state, off for a new user. Klas answered "Ja, brytaren startar av (Rek.)". |
| "E-post notiser (Av som standard" | The e-mail master starts off for every user it does not yet govern (the seed rule below). |
| "om man sätter den PÅ, kommer flera toogles upp" | The Toppmatch and summary switches, and the cadence, appear when the master is on (and the consent is on). |
| "Direktmail vid Toppmatch, Dagliga mail, Veckomail" | One Toppmatch switch, one summary switch, and the cadence as one `Segment` of Dagligen and Veckovis. "Dagliga mail" and "Veckomail" are the segment's two values, never two switches. |
| "så blir alla "automatiskt" PÅ, men man kan enkelkt stänga av" | The type switches show their saved values, which are on for a user who never changed them (a missing stamp is on, ADR 0164 D2; the cadence default is Veckovis), and each can be turned off. The master never writes them. |

The controls, in this order, built from the same `ToggleRow` and `Segment` as `/mina-sidor/notiser` and the same `settings.*` keys word for word, so that each control has one name on both surfaces:

1. **The consent**, always shown: `settings.backgroundMatch.toggleLabel`, with `settings.backgroundMatch.toggleDescription` (row 7) as its description, rendered from the settings key and never copied into the guide's message file, so that
   the evidence of consent points to one pinned text. The description is visible without a click and is in the switch's `aria-describedby`, off and on. The switch starts in its saved state and changes only by the user's own
   act on it: the e-mail master, a type switch, "Nästa", visiting a step and a CV upload do not touch it, no button combines the consent with saving or with moving on, and the step recommends no choice.
2. **The e-mail master**, `settings.notices.mailLabel` ("E-postnotiser"), shown only while the consent is on. It has no description.
3. **Toppmatch** (`backgroundMatch.topMatchLabel` and `topMatchDescription`) and **the summary** (`summaryLabel` and `summaryDescription`), shown while the consent and the master are on.
4. **The cadence** (`cadenceLabel`, `cadenceDaily`, `cadenceWeekly` and `cadenceHint`), shown while the consent, the master and the summary are on. It is never read as Toppmatch's.

The settings page puts the master first. The guide puts the consent first, because the master is shown only while the consent is on. Hidden rows are unmounted, never hidden in place, and the same predicate (`noticeVisibility`) decides what
the step renders, what Granska mirrors and what a save writes.

**The seed rule for the master.** `mail = (saved.matchConsent || saved.followMailConsent) ? saved.mail : false`. The master starts off only while it governs no mail, which is every new user, since a new user follows no company. A user with either consent on sees the saved master, because
the master pauses every notification mail (ADR 0164) and such a user can reach the guide again, through `?matchsetup=1` while no occupation is stated. Otherwise switching the consent on would write `mail{false}` over follow mails the user already gets, and the
step never shows them. The value of row 8 comes in as a read-only seed input kept outside `NoticeSettings`, so that no plan can write it.

**Row 8 is not in the guide, and neither is the bell switch.** Row 8's bound text ends "genom att stänga av det här", and in a guide shown once "här" points at a surface that disappears. A new user follows no company, so a second consent question would have nothing to apply
to. Klas did not ask for it. A row 8 in the guide would need its own variant, its own signature, its own switch that starts off and a master that never turns it on.

### D3 — The write model

1. **Nothing is written until "Spara matchning".** Moving a switch, closing the guide (X, Escape, a click outside), "Gör det senare", a skipped step, and closing after the consent was switched on write nothing. The draft lives in the modal's state
   only: never in storage, a cookie or the URL, and never resubmitted at a later visit. The reason, in `security-auditor`'s words in substance: the guide is propose-and-approve, so a consent written before "Spara" is one the user took as discarded.
2. **The baseline is the snapshot read when the guide opened** (`persistedNotices`), and only this session's own confirmed writes move it (`advanceBaseline`). A later read never does, and that includes the re-render that `revalidatePath("/oversikt")` in
   `updateMatchPreferencesAction` can give in the middle of the chain. Otherwise a consenting user who resumes the guide, with the consent withdrawn in another tab, would have an untouched switch written back as a consent (ADR 0146).
3. **Only a shown control whose draft differs from the baseline is written** (`planNoticeWrites`). So a control nobody moved is never written, and the consent is never written `false` for a switch nobody touched, which would stamp a withdrawal nobody made for a user who had consented and write an audit row that looks like an act for one who had not.
   With the consent off in the draft the plan is at most the consent itself, so a withdrawal never waits behind a pause. A new user who switches the consent on and leaves the master as the step showed it (off) gets the plan `mail{false}`, then `matchConsent{true}`:
   the step writes what it showed.
4. **The order and the mechanism.** The preferences first (`updateMatchPreferencesAction`), then one existing server action and so one PUT per control in `NOTICE_WRITE_ORDER`:
   the master, Toppmatch, the summary, the cadence and the consent last (ADR 0164 D5, so that a replay under ADR 0146 writes only its own field). The chain stops at the first refusal and never reaches the consent after one,
   so a refused pause can never be followed by a consent, and a Toppmatch is never mailed right away against a pause the user saw. There is no new or combined write path, no backend change and no migration.
5. **Only confirmed writes advance the baseline, and a retry resends only what is unconfirmed.** The preferences payload of the last confirmed write in this opening is remembered (`confirmedPreferences`), and a retry skips it when the payload is the same, which spares a rate-limit token
   of the `MeWrite` policy the other `/me` writes share.
6. **Klart only when every planned write is confirmed.** The save state is a union of idle, preferences refused, a notice write refused and done.
   - A refused preferences write runs no notice write, and the alert (`role="alert"`, `.jp-wizard__error`) shows the action's own message.
   - A refused notice write keeps the user on Granska, the primary button keeps its label "Spara matchning" and retries, and the rail's Granska meta stays "Återstår". The alert holds, in order: the guide's sentence "Dina önskemål är sparade, men inte valen under Notiser.", the action's own
     `error` word for word (for instance `tooManyAttempts`, `saveFailed` or `notLoggedIn`), and a link "Notiser på Mina sidor" that leaves through `onLeave` (D6).
   - The guide's sentence never says "Matchningen är sparad", and it names neither cause nor remedy. The action's message carries both. A sentence saying matching is saved would tell a user who switched the consent on, and whose consent write was refused or never attempted,
     that matching is on (Art. 5(1)(a)).
   - The link names the page, not the step, because both are called Notiser. It is there because a user can switch the consent off in the guide: if that withdrawal is refused, consent is still on, and the alert must show where withdrawal works (Art. 7(3)).
   - The guide joins the strings and never compares them (AGENTS.md §5). There is no typed `reason` and no edit to `lib/actions/me.ts`.

The planner is `web/jobbliggaren-web/src/lib/onboarding/welcome-notices.ts`: no React, no `"use server"`, no `next/*`. It exports `NoticeSettings`, `seedNoticeDraft`, `noticeVisibility`, `NOTICE_WRITE_ORDER`, `planNoticeWrites`, `runNoticeWrites` (sequential, with an injected `send`, stopping at the first refusal) and
`advanceBaseline`, and the modal binds `send` to the five actions with an exhaustive `switch`. It is tested without rendering the modal.

### D4 — Granska mirrors the step, and Klart says only what is confirmed

- **Granska** gets a fifth group, NOTISER, and its "Ändra" goes to the Notiser step. It mirrors the step: one chip for each control `noticeVisibility` renders, in the step's order, each the control's `settings.*` label word for word followed by its state, "På" or "Av" for a switch and the chosen segment label for the
  cadence ("Hur ofta: Veckovis"). With the consent off there is exactly one chip, "Matcha nya annonser åt mig: Av". With everything on there are five. There are no consequence chips: the consent control has one name on every surface (Art. 7(2)), and a mapping from the draft to a phrase would be a second
  thing that can drift from what is written. A hidden control is not listed, because it is not written.
- **Klart** is reached only when every planned write is confirmed, so it never describes a refusal. Its title is "Dina val är sparade". It does not say "Matchningen är sparad", which could be read as a consent. Its body is one text for every outcome and has no consent sentence: "Nya matchningar dyker upp under Jobb och räknas på Översikt. Du ändrar dina val när som helst under Matchning och Notiser på Mina sidor." with "Matchning"
  (`/mina-sidor`) and "Notiser" (`/mina-sidor/notiser`) as two links inline in the sentence. The first sentence is true without consent, because the Översikt number is the live match count (ADR 0079 STEG 6) and not the background rows.
- **The rail's meta** for Notiser is "Ej ifyllt" until the step is passed with the consent off, "Av" once it is passed with the consent off, and with the consent on "På, utan e-post" or "På, med e-post", the latter when the master and at least one of Toppmatch and the summary are on.

### D5 — The guide is locked while the chain runs

While the chain runs, closing (X, Escape, a click outside) and every move the user starts do nothing: the rail items, Tillbaka, "Hoppa över", "Ändra" and the primary button. The chain is never left to finish in the background.

- The dialog ignores `onOpenChange(false)` while saving, and `onEscapeKeyDown` and `onInteractOutside` call `preventDefault` (Escape composed with `keepHostOpenWhileSearchHasText`).
- The user's navigation goes through one choke point, `navigate`, with guards in `onPrimary` and `onSkip`. The chain's own step to Klart calls `goToStep` directly, because it runs inside the transition where the lock is still on.
- Every locked control is `aria-disabled="true"` with a guard in its handler, never `disabled`. A focused control that becomes `disabled` drops focus to `<body>` (WCAG 2.4.3), and a refusal's alert would then land with nothing focused. The primary button reads "Sparar…" and keeps focus, also when the save
  has no notice write.
- The Notiser step's own switches need no lock: the chain runs from Granska, so the step is not shown while it runs.

Why lock: the receipt (Klart or the alert) and the plan must describe the same draft. A chain that finishes in the background hides a refused consent or withdrawal after the guide is gone, so the user believes it was saved (Art. 5(1)(a)). It would also race the launcher's close, which
marks the welcome seen and refreshes the page, and the next opening could be seeded from a read older than the chain's last write.

### D6 — The links leave through the launcher

Klart's two links and the alert's link are real `<Link href>`s that leave through the modal's required `onLeave(href)` prop. Its `href` type allows only the two routes the guide links to, `/mina-sidor` and `/mina-sidor/notiser`. The launcher's `handleLeave` closes the dialog, awaits
`markSetupWelcomeSeen()` and then calls `router.push(href)`. It never calls `router.replace("/oversikt")`. An ordinary left click is intercepted and sent to `onLeave`; a modifier click and a middle click keep the browser's own behaviour.

Why it is new: the welcome-seen mark is a cookie that only `markSetupWelcomeSeen()` sets, in the launcher's close transition. A plain link unmounts the dialog without calling `onOpenChange`, so the mark is never set, and a user who saved without stating an occupation gets the guide again on the next visit to `/oversikt`, consent step
included: the repeated prompt this ADR forbids. Calling `onOpenChange(false)` first and then navigating fails as well, because the launcher's `replace("/oversikt")` races the link and takes the user back. The rule that every close marks the welcome seen is unchanged.

### D7 — What does not change

- The legal basis (Art. 6(1)(a)) and the published policy text. With the switch starting off and no row 8, "Båda är avstängda som standard" stays true. A change that made any of those sentences false is a Blocker and returns to `security-auditor`.
- Row 7's bound text, and Beslut 5 everywhere outside the guide: no nudge, banner, repeated question, bell entry or Översikt prompt after the guide. ADR 0162 D11, 0168 and 0175 stand.
- ADR 0164's pause semantics: the master writes no consent and no withdrawal, and switching it on lifts only the pause and changes no type value. Switching the master on never switches row 7 or row 8 on.
- The backend and the five PUTs, which the guide uses as they are.

## Alternatives considered

### Alt A — The matching switch on by default (the directive as written)
**For:** it is what Klas wrote.
**Against:** a pre-ticked consent is invalid (Context 4), it would make three sentences of the published policy false, and `security-auditor` rules it a Blocker that no acceptance route reaches. It also lets a save write a consent whose text the user never saw, through free navigation and "Hoppa över". Klas chose Alt B.

### Alt B — A switch that starts in its saved state, off for a new user (chosen)
**For:** the consent is given by the user's own act on a control that is the same as the withdrawal on the settings page, so giving it is as easy as taking it back (EDPB ¶114); the presentation is neutral; it needs no change to the policy or the legal basis.
**Against:** "Matchning på som standard" is not met: a new user who skips the step has no background matching until they switch it on, here or on Mina sidor. Klas accepted this ("Ja, brytaren startar av (Rek.)").

### Alt C — Two equal choices with no preselection ("Ja" and "Inte nu")
**For:** `security-auditor` finds it valid as well.
**Against:** she prefers the switch, being the same control as the withdrawal. `Segment` gives only the selected option a tab stop, so a group with no selection has no Tab stop (WCAG 2.1.1), and the third state, unanswered, would be saved as off anyway.

### Alt D — Matching without consent, on legitimate interest (Art. 6(1)(f))
**For:** it would give Klas's "på som standard".
**Against:** `security-auditor` does not sign it. It needs a balancing test, the right to object, a new impact assessment, a changed register and a rewritten policy, and a user who has been told matching rests on consent cannot be moved to another basis (EDPB ¶122–123). Klas answered "Nej, inget eget ärende (Rek.)", so it is not investigated.

### Smaller choices the ruling rejected
- **Write each control as it is switched.** Rejected: a consent written before "Spara matchning" is one the user took as discarded, and the guide has one saving moment.
- **One combined write.** Rejected by ADR 0164 D5 and ADR 0146 (Context 8).
- **Let the chain finish in the background if the guide is closed.** Rejected (D5): it gives up a receipt with legal weight to make closing more convenient.
- **A typed `reason` on a notice action's failure, to tell a rate limit apart.** Rejected: nothing in the guide behaves differently on the reason, only the copy, and `notificationSettingOutcome` already is the one home of the advice for a rate limit. It would add a field that only this caller reads and an edit to a file the
  parallel notification work shares.
- **Consequence chips on Granska ("Inga notiser om nya matchningar").** Rejected (D4): a second name for the consent's off state, and a second mapping that can drift from what is written.
- **The Notiser step after the save.** Rejected: it gives two saving moments, and Klart would no longer mean done.

## Consequences

### Positive
- A new user can give the consent and choose the e-mail in the guide, with the same control, label and bound text as on Mina sidor, and withdraw it there.
- The consent is given only by the user's own act on its switch, and nothing is written without "Spara matchning". An untouched switch never re-grants a withdrawal made in another tab.
- Klart and the alert state only what is confirmed, and a refused withdrawal says where withdrawal works.
- No backend change, no migration and no new write path: ADR 0164's per-control PUTs and ADR 0146's replay carry the save.

### Negative
- Beslut 5's surface clause no longer holds in the guide, so the guide now asks for a consent in a modal, which Klas's decision of 2026-06-24 excluded and his answer of 2026-12-14 allows for this one surface. ADR 0080 and ADR 0077 are local-only, so their pointers do not travel with the PR; this ADR is the tracked home of the exception, and a reader of Beslut 5 must follow it.
- **The audit trail cannot tell the guide from the settings page (M1, Minor).** The consent PUT writes the same audit row from either surface (`JobSeeker.NotificationConsentUpdated`, payload `{"enabled": bool}`) and `UpdateMatchPreferencesCommand` is not audited (both read on 2026-12-14), so the evidence of how the consent was obtained rests on both surfaces showing one pinned text with one act, and on both flows being tested (EDPB ¶108).
- **A hung write keeps the guide locked.** Neither `authedFetch` nor `putNotificationSetting` sets a deadline, so a PUT that hangs keeps the guide locked until the transport gives up. Reloading the page is a way out, and the next opening is seeded from a fresh read. A deadline on the shared fetch client is its own change-reason and is not part of this change.
- A new user who switches the consent on and leaves the master gets the master written off, so no mail comes until they switch it on, in the guide or on Mina sidor. That is "Av som standard" as Klas wrote it, but it is a choice the user must make once more to get mail.
- A user whose notice write keeps being refused cannot reach Klart. The user can close the guide, since the preferences are saved, and the alert's link to Mina sidor is the way to make the notice choices.
- The guide is one step longer, and its rail has seven rows.

## Implementation

Built in #2404 on the branch named above: the planner and its tests (`web/jobbliggaren-web/src/lib/onboarding/welcome-notices.ts`, `welcome-notices.test.ts`); the step, the save chain, the lock, the Granska mirror, Klart and the alert in
`web/jobbliggaren-web/src/components/settings/match-setup-rail-modal.tsx` (tests in `match-setup-rail-modal.notices.test.tsx`, with the two older suites updated); the launcher's `handleLeave`
(`web/jobbliggaren-web/src/components/onboarding/match-setup-launcher.tsx` and its test); `persistedNotices`, mapped in `web/jobbliggaren-web/src/app/(app)/oversikt/page.tsx` from the profile read that was already there; the `matchsetup` messages, sv and en; and the rule that styles the locked controls in `app.css` under
`.jp-wizard--rail`. The unused `onSaved` prop is removed.

The security-critical surface rides automerge only with the component tests that show: the accessible description of the consent switch is the bound string, on and off; the master and the type switches never call the consent action; no write is made when nothing was moved, and none when the guide is closed after the consent was switched on; the order, and the stop at a refusal;
the alert's sentence, the action's `error` and the link, and never "Matchningen är sparad"; and a consenting user who resumes the guide and leaves the switch alone gets no consent write (AGENTS.md §12). It also needs a `security-auditor` APPROVE (0 Blocker, 0 Major) against the final diff.

In the same PR: this ADR with a README row (`git add -f`), ADR 0144's Amendment 2026-12-14, ADR 0164's pointer, and the promoted security report and CTO ruling. The pointers in ADR 0077 and ADR 0080 are written in the main copy, since both files are gitignored. The PR body carries the verdict table and the named skip for the audit row (M1 is Minor and no condition of the PR; the skip is named there under CLAUDE.md §9.6 and no issue is filed).

## References

- `docs/reviews/2026-12-14-2404-form-cto.md` (promoted with the PR) · `docs/reviews/2026-12-14-2404-form-security.md` (promoted with the PR; it carries the S1 signature and the two escalation texts) · the design and architecture form reports of the same date are local-only.
- ADR 0077, Amendment 2026-07-03 (local-only) · ADR 0080 Beslut 5 (local-only) · ADR 0144 Decision 4 rows 7 and 8, Amendment 2026-10-11 (b) and Amendment 2026-12-14 · ADR 0146 · ADR 0164 D1, D2, D5, D6 · ADR 0162 D11, ADR 0168, ADR 0175.
- Code: `web/jobbliggaren-web/src/lib/onboarding/welcome-notices.ts` · `web/jobbliggaren-web/src/components/settings/match-setup-rail-modal.tsx` · `web/jobbliggaren-web/src/components/onboarding/match-setup-launcher.tsx` · `src/Jobbliggaren.Api/Endpoints/MeEndpoints.cs` ·
  `src/Jobbliggaren.Application/JobSeekers/Commands/UpdateNotificationConsent/UpdateNotificationConsentCommand.cs` · `src/Jobbliggaren.Application/JobSeekers/Commands/UpdateMatchPreferences/UpdateMatchPreferencesCommand.cs`.
- Regulation (EU) 2016/679 Art. 4(11), 5(1)(a), 6(1)(a), 7(1)–(3), 12(1), 13 and recital 32 · Court of Justice, *Planet49*, C-673/17 (2019-10-01) · EDPB, Guidelines 05/2020 on consent under Regulation 2016/679, v1.1, ¶79, ¶82, ¶108, ¶114 and ¶122–123, as `security-auditor` cites them (the paragraph numbers are hers; the document was read by her on 2026-12-14).
- WCAG 2.1, SC 2.1.1 and 2.4.3 · AGENTS.md §5 (the ban on matching a message string), §12 · CLAUDE.md §9.2, §9.6.
