# ADR 0204 — The welcome guide asks about matching and e-mail in one step, as two independent consents, both off from the start, and nothing is written before the save

**Date:** 2026-12-22
**Status:** Accepted
**Deciders:** Klas Olsson (controller and product owner), by his answers quoted under Context · `senior-cto-advisor`, by the ruling of 2026-12-22 on the reports of `security-auditor`,
`design-reviewer` and `dotnet-architect` (local files, not promoted; what binds is restated here)
**Amends:** ADR 0080 and ADR 0077, by dated local pointers limited to the welcome guide · ADR 0144, by its Amendment 2026-12-22 (rows 7 and 21 are signed for the guide, row 8 is not)
**Departs from:** ADR 0203 D7, where D1 says so
**Related:** [#2404](https://github.com/klasolsson81/jobbliggaren/issues/2404) (this ADR ships under it) · [#2413](https://github.com/klasolsson81/jobbliggaren/issues/2413) ·
[#1662](https://github.com/klasolsson81/jobbliggaren/issues/1662) · ADR 0146 · ADR 0148 · ADR 0164 D5 · ADR 0203
**Measured against:** branch `feat/welcome-matching-and-mail-step`, the code not yet committed on `8e3d736bc`, read on 2026-12-22: `welcome-notices.ts`, `welcome-notices-step.tsx`,
`match-setup-rail-modal.tsx` and `match-setup-launcher.tsx` under `web/jobbliggaren-web/src/`. Written by `adr-keeper` from the driving session's brief; it adds no decision of its own.

## Context

The welcome guide, one fixed-size rail modal, asked about occupations, skills, locations and employment types, asked for no consent, and saved in one write (ADR 0077, Amendment
2026-07-03).

**Klas's directive, 2026-12-14, word for word:**

> Välkomstsetup. Den frågar inte om matchning, notiser etc. Jag tror vi behöver ett väldigt enkelt steg, med snygga toogle etc. För Matchning (På som standards). E-post notiser (Av som standard, om man sätter den PÅ, kommer flera toogles upp, t ex. Direktmail vid Toppmatch, Dagliga mail, Veckomail, etc... DVS säter man E-post Notiser till PÅ, så blir alla "automatiskt" PÅ, men man kan enkelkt stänga av (Eller så har vi t ex. Mail vid toppmatch på, samt veckorapport PÅ, som standard, övriga av).

**Two escalations by `security-auditor`, answered by Klas the same day,** each with the recommended option. The blocks are her text. The first describes e-mail as it was modelled then;
his later words below replaced that part.

> **"Matchning (På som standard)" går inte.** Brytaren "Matcha nya annonser åt mig" bygger på användarens samtycke, och en förvald brytare är inget samtycke (EU-domstolen, Planet49; EDPB 05/2020 punkt 79). Vår integritetspolicy säger dessutom "Båda är avstängda som standard". Det jag godkänner är att brytaren finns i guiden men startar **av**, och att användaren slår på den själv. Matchningen i Jobb (sortering efter dina val) är redan på för alla utan samtycke och påverkas inte. E-post av som standard fungerar som du vill: när e-posten slås på visas Toppmatch och sammanfattning redan på, och veckovis är förvalt. **Fråga:** Ska guiden ha matchningsbrytaren på de villkoren? Det ersätter ditt beslut 2026-06-24 om att samtycket bara erbjuds på inställningssidan, utan uppmaning eller modal, men bara för välkomstguiden. Överallt annars gäller beslutet fortfarande. (Rek.: ja, brytaren startar av.)

Klas's answer: "Ja, brytaren startar av (Rek.)"

> **Vill du i stället ha matchningen på utan samtycke?** Det betyder en annan rättslig grund (berättigat intresse). Det kräver en intresseavvägning, en ny konsekvensbedömning, att registret ändras och att integritetspolicyn skrivs om, och användarna ska få en tydlig rätt att invända. Den som redan har sagt nej eller återkallat får aldrig matchas igen på den grunden (EDPB 05/2020 punkt 122–123). Det hör inte hemma i #2404, och jag godkänner det inte här. **Fråga:** Ska det utredas som ett eget ärende? (Rek.: nej.)

Klas's answer: "Nej, inget eget ärende (Rek.)"

**After the first render, the same day,** he wrote:

> jag ser i dina bilder, detta är ju rörigt fortfarande?? Matchning på står t ex att man accepterar epost notiser osv... dvs man skrämmer bort användarna direkt, där toogle enbart handlar om matchning, inte om epost notiser?? eller tänker vi olika ??

and then "Nej, e-post ska bli eget samtycke" and "matchning och epost är 2 skilda saker!".

**Two consents.** ADR 0203 then made e-mail a consent of its own. Below, **M** is matching (row 7 of ADR 0144 D4) and **E** is e-mail (row 21). Both are off by default, neither writes
the other, and a match mail needs both and its own type switch on.

**The surface clause this replaces.** ADR 0080 Beslut 5, "Consent surface (Klas product 2026-06-24)", in full (the file is local-only):

> opt-in invitation is in `/inställningar` only (passive). No nudge, no banner, no modal prompt. The user chooses to enable; the system does not solicit.

It is Klas's product decision, not a rule of law (EDPB Guidelines 05/2020 ¶82 lets a consent request interrupt use). His directive and answers replace it for the welcome guide only, for
both consents; everywhere else it stands.

## Decision

The welcome guide gets one step, "Matchning och e-post", that asks for both consents, each on its own switch with its own bound text, each starting in its saved state. None of the
guide's choices is written before "Spara dina val".

### D1 — The step, its four states, and where it departs from ADR 0203 D7

It is the sixth of seven steps, before Granska; this, and a save that sends more than the preferences, is what amends ADR 0077. The heading names the two things in Klas's words
("Notiser" is the bell's name), and there is no intro. "Hoppa över det här steget" keeps the draft.

M stands first and E second, each in its own group, always rendered and usable. Each has the settings page's own label and, as its description, that page's whole bound text, visible
without a click and in the switch's `aria-describedby`, on and off, never from a copy in the guide's message file. With both off (a new user), only M on or only E on, the step shows the
two consents and nothing else. With both on, the Toppmatch mail and the summary mail appear under E, the cadence while the summary is on, and the cadence hint only if row 8 was on when
the guide opened.

The guide follows ADR 0203 D7 (E always shown, the types when E and M are on, hidden means unmounted, no second e-mail control) and departs in four ways: M stands first, while the e-mail
page has no matching switch; there are no subheadings, no line on where matching is turned off and no row 8 switch; the cadence does not show for row 8 alone; and the cadence hint, which
the page always shows under the cadence, shows only to a user with row 8 on.

### D2 — Two independent consents, and no seed rule

Neither consent is derived from the other, from a mail type, from row 8 or from anything else, and no other control, step visit, skip or CV upload moves them. Each draft starts from its
saved value: for a new user both consents off, both mail types on, Veckovis. A rule that set one value from another would write an act nobody made. `noticeVisibility` types both consents
as literally `true`, so a condition on either does not compile. A type switch never writes a consent, and E never writes a type.

### D3 — Three phases and one chain rule

Moving a switch, "Gör det senare", a skipped step and closing the guide write no preference and no notice choice; the draft lives in the modal's state only. "Spara dina val" sends the
preferences (`PATCH /api/v1/me/match-preferences`, left out only when this opening has confirmed the same payload) and one PUT for each shown control whose draft differs from what is
stored, through the existing server actions (ADR 0164 D5), one at a time. A hidden control, or one that matches what is stored, is not written (ADR 0146). The writes go in three phases:

1. **Withdrawals:** a consent going off.
2. **Settings:** the preferences, Toppmatch, the summary, the cadence.
3. **Grants:** a consent going on.

**The one rule: a withdrawal is always attempted; every other write is sent only when everything before it is confirmed.** So a refused setting stops both grants, a refused withdrawal
does not stop the other one, and a refused grant of M stops the grant of E. A withdrawal never waits behind the preferences (Art. 7(3)), and no grant follows a write that did not land.

### D4 — An attempt with an unknown outcome is written again

The record of what is stored starts as the snapshot the guide opened with (the preferences as not yet sent), and only this opening's own attempts move it, never a later server read; the
launcher keeps that snapshot while the guide is open. A confirmed write stores its value. A refused or thrown one stores "unknown", which equals no draft, so it is written again at the
next save that shows the control, also if the user has moved it back. An unsent one changes nothing. Otherwise a consent that reached the database while its answer was lost, and was then
switched off, would plan no write, and Klart would show while the consent stands.

### D5 — Throws, and ADR 0148 D8

A send that throws is not confirmed, and the chain goes on under D3. After the whole chain, so that every withdrawal has been attempted, a stale-build error reloads the page when
`reloadIfStaleBuild` allows it, with no alert and no Klart, and the reload reads what is saved. Otherwise the alert of D6 shows.

The line that ADR 0148 D7 shows after the reload is not always visible. While no occupation is stated the guide opens again, showing a consent whose withdrawal never ran as still on, with
the line behind its overlay until it is closed. When it does not open again, for instance because an occupation was saved earlier in the same opening, the line shows on the page.

### D6 — Granska, the alert and Klart

**Granska** adds the group MATCHNING OCH E-POST: one chip for each control the step shows, its label with "På", "Av" or the chosen cadence, so never fewer than two. The chips show the
draft, not what is stored. **The rail's meta** reads the two consents only ("Båda på", "Matchning på", "E-post på", and with both off "Ej ifyllt" until the step is passed, then "Båda
av"), never a promise of mail.

**The alert** is one `role="alert"` on Granska. First comes the first unconfirmed attempt's own message, or `settings.matchPrefs.errors.network` if that attempt threw. Then "Det här är
inte sparat: {choices}.", naming every planned write that is not confirmed (refused, thrown or never sent) in the order "dina önskemål", M, E, Toppmatch, summary, cadence. Then, unless
the preferences are the only item, "Du ändrar dina val när som helst under Matchning och E-postnotiser på Mina sidor." with both page names as links. The primary button sends again what
is not confirmed, and moving to another step clears the alert.

**Klart** is reached only when every planned write is confirmed: "Dina val är sparade", "Nya matchningar dyker upp under Jobb och räknas på Översikt." and that same sentence with its two
links (one key), with nothing about consent or mail. The primary button on Granska reads "Spara dina val", since it saves an e-mail consent too.

### D7 — The lock

While the save runs, closing (X, Escape, a click outside) and moving (rail rows, "Tillbaka", "Ändra", the primary button) do nothing. The locked buttons are `aria-disabled`, never
`disabled`, so focus stays on the primary button, which reads "Sparar…" at the same width; the dialog's close button keeps its normal look. What Granska shows and what is sent must be
the same draft, and a chain that finished after the guide was gone would hide a refused consent or withdrawal.

### D8 — Leaving through the launcher, and what a close reads

A close goes through `MatchSetupLauncher`, which closes the dialog and awaits `markSetupWelcomeSeen()`. That action writes a cookie, so its own response already carries the page read
anew; if it stops being a cookie write, the close no longer reads the page. `router.replace("/oversikt")` runs only when the address carries `?matchsetup=1`, which must go before the
same link can open the guide again. `router.refresh()` is gone.

The links in Klart and in the alert are real links, to `/mina-sidor` and `/mina-sidor/notiser` only. A plain click goes to the modal's `onLeave`: the launcher closes, awaits the same
mark and calls `router.push` to the page. A modified or middle click is the browser's. Only that function sets the welcome-seen cookie, so a plain link would leave it unset and bring the
guide, with its consents, back to a user with no stated occupation.

**Why the close reads as little as it can.** Every write in the save, and the mark, makes Next read /oversikt anew, and each such read spends one token of
`GET /api/v1/me/company-watch-criteria`: five in a burst, one back every 20 seconds. Measured 2026-12-22 on a production build against the real API with its limiter, the bucket full when
the save starts and Klart closed at once:

| Who, and the writes in the save | Reads by save + close, before | After |
|---|---|---|
| New user, the preferences only (1) | 1 + 3 | 1 + 1 |
| New user, both consents on (3) | 3 + 3, the last refused | 3 + 1 |
| New user, both on, Dagligen (4) | not measured | 4 + 1 |
| New user, both on, Toppmatch off, Dagligen (5) | 5 + 3, all three of the close refused | 5 + 1, the one of the close refused |
| Resuming user, both on, Dagligen (4) | not measured | 4 + 2, the last refused |

**The residual, accepted by `senior-cto-advisor` 2026-12-22.** With a full bucket when the save starts, a read is refused when the writes and the close's own reads together pass five
before a token is back: from five writes for a new user, whose close reads once, and from four for a resuming user, whose close reads twice. Every write is confirmed and Klart is true;
the only effect seen is one line in the smart-watch card on Översikt, "Branschbevakningar kunde inte hämtas. Uppdatera sidan.", until a later read finds a token. The remedy is a
revalidation that does not read the list again, and its home is [#1705](https://github.com/klasolsson81/jobbliggaren/issues/1705). It is not a raised limit, not a combined write (ADR
0164 D5) and not a `revalidatePath` taken out of the shared `me.ts`.

**Closed by ADR 0209 (2026-12-23).** The web server keeps the list for a minute and only the preference write drops it, so the whole save and its close spend one token.

### D9 — What does not change

- **Legal basis and published text.** Art. 6(1)(a) for both consents, and no change to the policy or the terms. The policy's "Alla tre är avstängda som standard", "sker bara för det du
  själv aktivt slår på" and withdrawal "i dina inställningar" stay true. A change that made one of them false is a Blocker and returns to `security-auditor`.
- **Row 8 is not in the guide,** and no plan can write it; it is read only for the cadence hint. Its text ends "genom att stänga av det här", and in the guide "här" would point at a
  surface that disappears. A new user follows no company. The bell's switches are not in the guide either.
- **ADR 0080 Beslut 5 outside the guide** stands, and ADR 0162 D11, 0168 and 0175, which rest on it, are not touched.
- **ADR 0203's consents, mail gate and routes, and ADR 0164 D5's one PUT per control,** are used as they are: no backend change, no migration, no new write path.

## Alternatives considered

- **Matching on by default** (the directive's first words). A pre-ticked switch is no consent (recital 32 GDPR; *Planet49*, C-673/17; EDPB 05/2020 ¶79) and would make the published policy
  false. `security-auditor` ruled it a Blocker that no acceptance route reaches.
- **A mail pause under the matching consent,** the form first built on this branch. Klas rejected it, and ADR 0203 then retired the pause: a pause is not a consent.
- **One combined write.** Less code, but a replay from a stale read lays all its old values over another tab's commit and can grant a withdrawn consent again (ADR 0146, ADR 0164 D5).
- **An alert with a positive receipt** that the rest is saved. Two status sentences, a plural, a choice of pages and further link rules are too much for this step; one closed list of what
  is not saved replaces it.

## Consequences

- A new user can give both consents in the guide, under the same names and texts as on Mina sidor, and withdraw them there. Both start off, so "Matchning (På som standards)" is not met,
  as Klas's first answer accepts, and one who skips the step has neither consent.
- The guide asks for consent in a modal, which the decision of 2026-06-24 excluded. ADR 0080 and ADR 0077 are local-only, so this ADR is the tracked home of the exception.
- **The audit row does not say which surface was used:** the guide and the settings pages send the same consent writes, each audited as `{"enabled": bool}`. The evidence of how a consent
  was given rests on both surfaces rendering one pinned text, and on the tests of both.
- **A hung write keeps the guide locked.** The writes set no deadline of their own; reloading the page is a way out.
- When a write is saved and its answer is lost, the alert still says "inte sparat". The next save that shows the control writes it again (D4).

## Amendment 2027-01-02 (#1665) — the step has the watch and two mails

[ADR 0217](./0217-each-notification-mail-is-one-switch-and-one-consent-a-match-mail-gives-the-watch-it-needs-and-the-watch-ends-it.md): "Få e-postnotiser" is gone from the step. "Toppmatchningar direkt" and "Matchningar i rapporten" always show. Turning one on turns the watch on beside it, and turning the watch off takes both with it, in view before anything is saved. "Matchningar i rapporten" turns on Top, Strong and Good matches.
