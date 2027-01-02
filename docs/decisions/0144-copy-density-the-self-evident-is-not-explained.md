# ADR 0144 — Copy density: the self-evident is not explained

**Date:** 2026-09-24
**Status:** Accepted
**Decider:** Klas Olsson (directive 2026-09-24; his three answers are recorded below)
**Related:** epic #1822 (parts #1823–#1828); #1003; ADR 0003; ADR 0038 (amendment 2026-05-17); ADR 0047; ADR 0140; ADR 0142

## Context

On 2026-09-24 Klas showed four surfaces — `/logga-in`, `/logga-in/kod`, the no-account
mail and the code mail — and said they were examples: many pages carry "brus". In his
words: *"man ska aldrig behöva beskriva självklara saker"*; the format hint under the
email field was *"helt onödigt"*; the code step is *"en halv roman, för att enbart
klistra in en kod"*; the code mail shows a *"superliten kod, men mer BRUS som tar upp
fokus"*; the mail footer should carry the real tagline. He asked whether the design
agent has wrong instructions. It has, and this record measures how.

### The guidance produces the fluff

Measured 2026-09-24 against `origin/main` at `23d38792`:

- `.claude/skills/jobbpilot-design-copy/SKILL.md:302-315` modelled the email format hint
  as the ✅ example of the placeholder rule.
- `.claude/skills/jobbpilot-design-components/SKILL.md:148-151` named the email
  address's syntax as the typical case that needs a hint, and `:169-171` recorded the
  same hint as the placeholder's replacement.
- `.claude/skills/jobbpilot-design-a11y/SKILL.md:156-180` said "Every form input must
  have all of the following" and its example carried a reassurance sentence under the
  email field.
- `.claude/agents/nextjs-ui-engineer.md:73-74`: "label/help text carries the
  instruction".
- `.claude/agents/design-reviewer.md:63-66` (area 4: empty states give a next step,
  errors name cause + action), `:68-75` (area 5: "without guessing", ADR 0047) and the
  severity table `:79-84`: a missing explanation is a Blocker or a Major; **excess text
  had no finding class** — the nearest row was "Minor: micro-copy polish", graded Allow.
  One sentence too few blocked a merge; ten too many passed.
- The only rules pushing the other way were soft ("Direkt: 10 ord där möjligt") or
  aimed at marketing copy, emoji and exclamation marks. The one silence rule (the match
  grade, DESIGN.md §8) was deliberately kept from becoming a principle
  (`docs/reviews/2026-09-02-design-silence-design-reviewer.md:19,42`, local-only).

### The directive that never became a rule

- ADR 0142 line 38 quotes Klas: *"så få klick och info som möjligt"*. No reviewer
  graded against it.
- #1003 (2026-07-20): explanations are not printed inline by default; they go behind
  the ?-help/expander pattern, with the GDPR Art. 5 disclosure in Ansökningshistorik as
  the hard exception. No skill or charter referenced it.
- Klas's live review of `/foretag/sok` on 2026-07-23, point 9 ("för många utskrivna
  hints"), became a per-surface Minor (`docs/reviews/2026-07-25-foretag-sok-followup-design.md:35`,
  local-only).

### Where the four surfaces' copy came from

- The two-sentence lede on `/logga-in` (`pages.auth.passwordless.entry.lede`) and the
  format hint row (`pages.auth.passwordless.entry.emailHint`) were bound by
  design-reviewer in the #1738 form round (`docs/reviews/2026-09-21-1738-form-design.md`
  Q6, local-only), citing ADR 0047, and written into
  ADR 0142's Page form. Neither was argued on its own merits; the hint was a reuse of
  the skill's example.
- The Art. 13 line (`pages.auth.passwordless.entry.privacyHint`) is security-auditor's
  Major 8 (`docs/reviews/2026-09-17-auth-epic-security.md:117`): the notice moves with the
  collection point, "ingen ny separat notis", under the email field.
- The persistence disclosure (`pages.auth.passwordless.persistence`) is security-auditor's
  D4 point 2 ("kravet uppfylls om — och bara om — persistensen uppges där handlingen
  görs") and design-reviewer's Blocker B3: directly above the primary button, never behind a link. ADR 0142 D4 says "30 is the number the
  copy leads with" while its bound string leads with 180 — an inconsistency inside
  ADR 0142. security-auditor resolved it on PR #1829: the string stands ("upp till 180
  dagar" is the only single number true of every device), the subclause is true of the
  cookie policy and false of the string, and #1824's ADR 0142 amendment strikes it.
- The resting copy on `/logga-in/kod` (`pages.auth.passwordless.code.resting` and
  `codeHint`) is enumeration-safe by design: the page never states what the system did,
  only what the user should do, because the backend answers alike whether or not an
  address has an account (ADR 0142 Page form; security-auditor on #1779 and #1786).
- The Art. 14 blocks in the no-account mails
  (`src/Jobbliggaren.Infrastructure/Email/EmailTemplates.LoginChallenge.cs`:
  `NoCredentialBasis*`, `ControllerRightsAndComplaint*`, the retention sentences) are
  security-auditor's conditions from the #1737 form round ("ovillkorat", "exakt").
- The mail footer line and the 16px rendering of the code come from DESIGN.md §11.5's
  type scale (22/16/14), which has no rung for a code; the footer entered with #183
  (2026-08-12).

### Volume

Measured 2026-09-24 at `23d38792` in `web/jobbliggaren-web/messages/sv`, namespaces
outside `content-*`: 2 367 keys / 12 873 words, of which 304 explanatory-type keys
(last key segment `hint|help|lede|intro|description|desc|note|explainer|explanation|info|body|p[1-9]|caption|subtitle|sub|tip|footnote|legend|helper`)
/ 4 176 words; `pages.auth.*` alone 153 keys / 987 words; the email format hint at
5 sv + 5 en sites. Regenerate from `web/jobbliggaren-web`:

```
python - <<'EOF'
import json, glob, os, re
pat = re.compile(r'(hint|help|lede|intro|description|desc|note|explainer|explanation|info|body|p[1-9]|caption|subtitle|sub|tip|footnote|legend|helper)$', re.I)
def walk(p, v, out):
    if isinstance(v, dict):
        for k, x in v.items(): walk(p + '.' + k if p else k, x, out)
    elif isinstance(v, str): out.append((p, v))
tk = tw = ek = ew = 0
for f in sorted(glob.glob('messages/sv/*.json')):
    if os.path.basename(f).startswith('content-'): continue
    rows = []; walk('', json.load(open(f, encoding='utf-8')), rows)
    ex = [(k, v) for k, v in rows if pat.search(k.split('.')[-1])]
    tk += len(rows); tw += sum(len(v.split()) for _, v in rows)
    ek += len(ex); ew += sum(len(v.split()) for _, v in ex)
print(tk, tw, ek, ew)
EOF
```

## Decision

1. **DESIGN.md §8 carries the rule** "Copy-täthet: det självklara förklaras inte":
   one-sentence, yes/no gradeable rules and the ADR 0047 tie-break (deleting a sentence
   may never leave the task a guess or hide an irreversible action's consequence; the
   finding is then a shorter sentence or a better label/button). The rule text lives
   there and is not restated here.
2. **Carrier.** DESIGN.md is canonical (ADR 0003 Alt B: DESIGN.md owns philosophy and
   pedagogy, the skills own the detailed spec; `design-reviewer`'s authority is
   DESIGN.md). The four design skills carry examples and pointers, never restatements
   (#1173). `design-reviewer` grades excess copy as a **Major** (area 4, the severity
   table) and applies the tie-break in area 5; `nextjs-ui-engineer` carries the builder
   form. `docs/spec-rationale.md` is keyed to CLAUDE.md/AGENTS.md only, so this ADR is
   the derivation's home.
3. **What this supersedes, for the density question only:** ADR 0142's Page form
   requirement of a body sentence on `/logga-in` and its `email-hint` row
   (design-reviewer #1738 form round Q6 points 2-3, 2026-09-21). Every other Page-form
   binding stands. The sweep (#1824) amends ADR 0142's Page form with the form as
   delivered and the corrections it makes.
4. **Legally bound strings (DESIGN.md §8 rule 7)** — shortened or moved only with
   `security-auditor`'s signature, never deleted, and never re-argued in a PR body. The
   class is rule 7's (consent and withdrawal under Art. 7, information under Art. 13 and
   14, #1003's exception). The set below is her confirmation of 2026-09-24 on PR #1829
   (`docs/reviews/2026-09-24-copy-density-security-auditor.md`, local-only), sv and en
   alike; #1824 (catalogue strings) and #1825 (mail templates) are graded against it, and
   later additions land as amendments here:
   1. `pages.auth.passwordless.entry.privacyHint` — the whole line; visible without a
      click; stays in the email field's `aria-describedby` (auth-epic Major 8 → ADR 0142
      D6; Art. 13(1), 12(1)). It may stand anywhere in the collection form, under the
      button included, on those two conditions; she signs such a move with one line in #1824.
   2. `pages.auth.passwordless.persistence` — that one stays logged in on the device;
      "upp till 180 dagar", never 30 alone; Logga ut on every page; directly above the
      primary button (D4 point 2 + design B3; ePrivacy 5(3)/WP194). A
      shortened string may add 30 as the inactivity limit but never lead with it.
   3. `pages.auth.passwordless.code.resting` (the conditional clause), `code.resend.receipt`,
      `code.expired`, `code.burned` — never state or presume that a code or link was sent;
      name no cause the uniform answer hides; show no address except `code.youEntered`,
      and never inside a sentence about mail (ADR 0142 Page form + Amendment 2026-09-21 (3);
      #1779 Minor 1; #1738 B; Art. 5(1)(a), 12(1)). `code.codeHint` is not bound.
   4. `pages.auth.passwordless.consent.termsLabel`, `consent.privacySibling` — the
      acceptance covers the terms and only them; the privacy policy is a sibling sentence,
      never inside the acceptance; from part 6a this is the collection notice on the OAuth
      path (auth-epic Major 8 → D6 + Page form; Art. 6(1)(b), 13, 5(2)).
   5. `pages.auth.passwordless.link.alreadyLoggedIn.body`, second sentence — says what
      "fortsätt" does; no address (#1738 M-2 + Klas "(a) Två knappar"; Art. 32(1)).
   6. `resumes.consent.*` and `resumes.personnummer.outsideText` and `.earlierVersion` — versioned consent; a material change bumps
      `PnrConsentDialog.Version` in the same PR (CV-pivot 5b security bind B6; Art. 7(1)–(2),
      87 + DSL 3:10). No test pins the copy to the version, so the bump is the sweep's duty.
   7. `settings.backgroundMatch.intro` + `.toggleDescription` — what the consent covers,
      and that it can be withdrawn, which only `intro` says (ADR 0080 flip gate 3;
      Art. 7(2)–(3), 13(2)(c)).
   8. `settings.followedCompanyNotifications.toggleDescription` — what the consent covers,
      plus "Du kan dra tillbaka samtycket …" (ADR 0087; Art. 7(2)–(3)).
   9. `jobads.applicationHistory.incompleteNote`, and the word "minst" in
      `applicationHistory.applicationCount`, `ui.card.previousApplications` and
      `ui.detail.previousApplications` — the notice is visible above the content in both
      branches, never behind help; the floor "minst" stays (#824 PR 4, #858, #1003;
      Art. 5(1)(a)/(d)).
   10. `jobads.ui.detail.recruiterNoticeLink`, `applications.ui.preservedAd.recruiterNoticeLink`
      — the link, shown with the contact block (#842 CTO rebind R5, #842 PR 4; Art. 14(5)(b)).
   11. `pages.sokningar.lede` — the retention sentence and the policy reference; may move
      into the ?-help (ADR 0060 says "hjälptext"), never be struck (ADR 0060 mechanics
      note 6; Art. 13(1)(c)/(2)(a)).
   12. `settings.account.delete.{description,mailOff,contactRoute}`,
      `pages.auth.passwordless.notice.accountDeleted.body` — the 30-day window; the
      kontakt@ address where self-service ends (#1740 form round; Art. 12(2)–(3), 17).
   13. `LoginRegistrationClosed`, `LoginNewAccountCode`, `LoginNewAccountCodeLimitReached`
      and `LoginAddressChangeCode` in `EmailTemplates.LoginChallenge.cs` — the whole
      class-(3) notice: the ground paragraph (`NoCredentialBasis*`, NewAccountCode's own
      paragraph per condition 20, AddressChangeCode's own paragraph with the 14(2)(f)
      category sentence), the retention paragraph, `ProcessorPlain/Html` and
      `ControllerRightsAndComplaint*` (#1735 Q20.2, #1737 B3 + conditions 19–21, #1739 Q8,
      #1795; Art. 14(1)–(2)).
   14. `MatchNotification`, `FollowedCompanyNotification` in `EmailTemplates.cs` — the
      "Du får detta för att …" paragraph and the link to the settings (docblock
      "OBLIGATORISK (GDPR Art. 7(3))"; #1740; Art. 7(3)).
   15. `LoginReauthenticationCode` (what the code unlocks + "Om det inte var du är någon
      annan inloggad … Skriv till oss"), `EmailChangedNotification` ("Om du inte känner
      igen ändringen …"), `PasswordChangedNotice` while the template exists — the
      detection channel (ADR 0142 D5, #679 CTO bind 4, #1740 Minor 5; Art. 32(1)).
   16. the subject and preheader of every code-bearing template — the code never appears
      there (#1737 condition 22; Art. 32(1)).
   Not bound, strikable without her signature: `code.codeHint`; in `resting` the sentence
   "Kontrollera inkorgen och skräpposten", and "Koden gäller i 15 minuter" (if kept it must
   match `ChallengeTtl`); `entry.lede`; `entry.emailHint`; the opening sentence of the
   class-(3) mails; and the free-standing "Om det inte var du behöver du inte göra något."
   in the class-(1) mails and in `LoginRegistrationClosed`/`…LimitReached` — a reassurance
   that §8 rule 6's carve-out and the Klas requirement in `EmailTemplates.cs` decide, not
   she. The `content-*` namespaces need no row; the cookie policy's persistence sentence
   lives there.
5. **Three contradictions fixed in the same PR:** the empty state was defined three ways
   (principles: one sentence; copy: statement + next step; components: title +
   explanation + action) and is now one statement + one action, at most two short
   sentences, in the delivered inline form (never a `role="alert"` box); DESIGN.md §6 still allowed the auth
   format placeholder the ADR 0038 amendment abolished; the components skill's
   `references/variants-full.md` still said auth format placeholders "behålls".
6. **Klas's three answers of 2026-09-24 (never re-ask):**
   1. *"Regel först, sedan autonomt svep."* The rule lands first (this ADR, #1823); the
      FE sweep (#1824) follows after #1742 releases `hotspot:i18n`; the BE mail PR
      (#1825) runs in parallel. Klas reviews dev post-merge — no per-row questions, no
      inventory for him to tick.
   2. *"Sex rutor, riv ADR-raden."* The six-digit code field becomes six visual boxes
      over `input-otp`'s single real `<input>` (#1826). That reverses ADR 0142's Page
      form M3 and is recorded as an ADR 0142 amendment in that PR, not here.
   3. *"Egen designomgång inom DESIGN.md"* for `/ansokningar` (#1827). ADR 0140's
      card-grid exception reaches no other page and is untouched.

## Alternatives considered

### DESIGN.md §8 as canonical, an ADR for the derivation — selected

The rule is philosophy-grade (it changes what "Direkt" means) and must be gradeable;
that is the ADR 0003 split. The derivation, the measurement and the override of
reviewer-bound designs need a tracked home, and DESIGN.md has none for derivations.

### A DESIGN.md-only edit with dated attribution — rejected

The 2026-09-02 silence rule took this form. It leaves no home for the measurement
above and no record that ADR 0142's lede and hint bindings are overridden, so the
sweep PR would have to argue it in prose — the review-discipline failure mode.

### An ADR 0142 amendment — rejected

ADR 0142's amendments record per-part auth delivery. This rule reaches 59 routes and
15 mails. The six-box reversal (#1826) is an ADR 0142 amendment because it reverses
ADR 0142's own Page form.

### AGENTS.md §10 — rejected

§10 holds tone rules; AGENTS.md is byte-budgeted (ADR 0135) and is not the
reviewer's authority.

### An inventory Klas ticks per row — rejected by Klas

Answer 1. His taste is the oracle the rules lacked; the rule now carries it, and the
reviewer grades against it.

## Consequences

### Positive

- The pressure runs both ways: a sentence too many blocks a merge exactly as a
  sentence too few does.
- The sweep has a grading form: `key · rule # · words before/after · bound? · signer`.
- Klas's directive of 2026-09-16 and #1003 are finally rules a reviewer reads.

### Negative

- Every shipped surface is non-compliant until #1824 and #1825 land; the sweep touches
  the i18n hotspot and waits on #1742.
- Rule 7 names the class; Decision 4 is `security-auditor`'s confirmed set of 2026-09-24,
  and #1824 and #1825 are graded against it.

## Implementation and acceptance

- PR for #1823: this ADR (promoted with `git add -f`; row in the index), DESIGN.md
  (§1.2 row, §6 placeholder sentence, §8 rule), the four design skills and
  `references/variants-full.md`, `design-reviewer.md`, `nextjs-ui-engineer.md`.
- Acceptance: the old hint-example strings grep to zero across `.claude/`, DESIGN.md and
  this ADR (ADRs up to 0143 are immutable records; `namn@exempel.se` is allowed in an
  error-message example, never in a hint); `design-reviewer.md` names
  DESIGN.md §8 in area 4, area 5 and the Major row; the parity guard
  (`.github/scripts/codex-agent-parity-guard.sh`) passes unchanged, since a text edit
  needs no stub change; the delta is `.md` only, so DoD #4 (rendered states) does not
  fire.
- Panel: `dotnet-architect` + `code-reviewer` (spec edit, CLAUDE.md §9.2),
  `design-reviewer` (her own charter and DESIGN.md), `security-auditor` scoped to rule 7
  and the list in Decision 4.
- Then #1825 in parallel, #1824 when #1742 merges, #1826 after #1824, #1827 and #1828
  as design rounds.

## References

- DESIGN.md §8 (the rule), §11.5 (mail), §1.2, §6.
- `.claude/skills/jobbpilot-design-{copy,components,a11y,principles}/SKILL.md`,
  `.claude/agents/design-reviewer.md`, `.claude/agents/nextjs-ui-engineer.md`.
- ADR 0003 (skills own the detailed spec), ADR 0038 amendment 2026-05-17 (no
  placeholders), ADR 0047 (task completion without guessing), ADR 0140 (the `/oversikt`
  grid reaches no other page), ADR 0142 (Page form; D4; D6).
- #1003, #1822–#1828, #1742, #1743, #1626 (the DESIGN.md-only rule PR precedent).
- Local-only reviews cited above live in `docs/reviews/` of the main checkout and are
  synced into worktrees by `.worktreeinclude`; they are not on any branch.
- `input-otp` 1.5.0 read 2026-09-24: npm, github.com/guilhermerodz/input-otp and
  ui.shadcn.com/docs/components/input-otp — one real `<input>` with
  `autocomplete="one-time-code"`, visual slots drawn on top.

## Amendment 2026-09-24 — #1825: the mail rows as signed

`security-auditor` signed the shortened mail texts in #1825's pre-code form round on
2026-09-24 (her report, `docs/reviews/2026-09-24-1825-form-security.md`, local-only, like
the #1829 report Decision 4 cites); the shortenings remove words and no element, and the
texts themselves live in the templates, each changed block pinned word for word in both
parts of its mail. Four elements join Decision 4's set:

- Row 12: and in `LoginPendingDeletion`, the earliest permanent-deletion date,
  unavailable restoration/cancellation and the questions contact via kontakt@
  (the #1977 amendment below supersedes the earlier restore promise)
- Row 13: and AddressChangeCode's line to a recipient who did not ask ('Bortser du från
  meddelandet ändras ingenting: adressen kopplas aldrig till kontot.'), the counterpart
  of condition 20's last sentence
- Row 15: `EmailChangedNotification` (its subject/h1, since #1825 the only statement of
  the event, and 'Om du inte känner igen ändringen …')
- Row 16: the subject and preheader of every code-bearing template, and the first
  paragraph of its plain part — the code never appears there (#1737 condition 22;
  #1825; Art. 32(1))

## Amendment 2026-09-25 — #1824: the catalogue rows as signed

`security-auditor` ruled on the catalogue sweep in #1824's pre-code form round on 2026-09-25 (her report,
`docs/reviews/2026-09-25-1824-form-security.md`, local-only). She signed the shortened texts of rows 2, 3, 5 and
11, Swedish and English; each keeps every element its row lists. Three elements join Decision 4's set:

- Row 8: and the first sentence of `settings.followedCompanyNotifications.intro` ('Nya annonser från företag du
  följer visas alltid i appen, oavsett vad du väljer här.'), which separates the contract channel (the app) from
  the consent channel (email); without it the toggle reads as governing every notice (Art. 4(11), 7(2))
- Row 12: and `pages.auth.passwordless.outcome.pendingDeletion.body` with the `{date}` in its `title`, the
  kontakt@ route and the permanent-deletion date, the in-app counterpart of `LoginPendingDeletion`'s elements
  (Art. 12(2)–(3), 17)
- Row 17: `pages.foretag.criteria.browse.source`, `pages.foretag.sok.source` and the SCB half of
  `pages.foretag.criteria.ads.source`, the whole line; the ground is the DPIA measure C-D2/M-D2 (attribution on
  every surface that shows SCB company data) and SCB's terms (ADR 0091), not Art. 14, since the register holds no
  natural person; the Platsbanken half is not hers

Every catalogue row of Decision 4 is pinned whole, sv and en, in
`web/jobbliggaren-web/src/lib/i18n/legally-bound-copy.test.ts`, so a change to a bound string fails that test.

## Amendment 2026-09-26 — #1828: the card and detail rows as signed, row 10's reading, row 18

`security-auditor` signed #1828's texts in its form round (her report, `docs/reviews/2026-09-25-1828-form-security.md`,
local-only, with its follow-ups of 2026-09-25 and 2026-09-26):

- Row 9: `jobads.ui.card.previousApplications`, sv "Minst {count, plural, one {# tidigare ansökan} other {# tidigare
  ansökningar}} till företaget", en "At least {count, plural, one {# previous application} other {# previous
  applications}} to this employer"; `jobads.ui.detail.previousApplications`, the same with a closing full stop. The
  detail's second sentence ("Sammanställningen kan vara ofullständig.") is struck: it is not bound, since "minst"
  reserves the number on its own. Her element set for any later shortening: the floor word governs the number in every
  ICU branch and in every channel that carries the count (visible text, an `aria-label`, a description, sr-only text, a `title`); what is
  counted is named as applications; the scope is the employer, in words, in the same text run, never readable as the ad.
  Where the count reaches an accessible description, the description names the whole counter line, never a fragment.
- Row 10: `jobads.ui.detail.recruiterNoticeLink` renders on the detail surface with or without contacts, visible
  without a click, pointing at `/kontaktperson-i-annons`, beside where the contact block stands or would stand. Row 10
  binds that, not position, size or alignment. A move keeps the link outside `RecruiterContactBlock`, which renders
  nothing for `[]`; never behind help, an expander or a tooltip; never in or after the modal foot. For both of row 10's
  keys the line stays at least 13 px, at least 4.5:1 against its surface, and underlined; for the detail key, a test
  pins that the link renders with and without contacts. #1828 moved it directly after the block, left-aligned, 14 px,
  in the house link
  colour.
- Row 18 (new): `jobads.ui.contact.derived`, the whole tag ("Från annonstexten" / "From the ad text"), visible beside
  the lead value of every derived contact (#842 CTO rebind R1(b), #842 PR 4; Art. 5(1)(a)/(d)): our extraction is never
  presented as the advertiser's own statement.

Every catalogue row above is pinned whole, sv and en, in `web/jobbliggaren-web/src/lib/i18n/legally-bound-copy.test.ts`.

## Amendment 2026-09-27 — #1891 PR 1: rows 7 and 8 as signed

`security-auditor` signed the Notiser card's consent texts in #1891's pre-code form round on 2026-09-27 (her report,
`docs/reviews/2026-09-27-1891-form-security.md`, promoted with that PR because the session ran in a cloud container
whose local files do not outlive it). Each switch now carries its whole consent text as its description, visible without
a click and in its `aria-describedby` both on and off. The two `intro` keys are struck; their bound elements moved into
the descriptions:

- Row 7: `settings.backgroundMatch.toggleDescription`, sv "Slår du på det samtycker du till att vi varje natt matchar nya
  annonser mot din profil och mejlar dig toppmatchningar direkt och starka i en sammanfattning. Bra matchningar visas
  bara i din matchningslista. Du kan stänga av det när som helst.", en "Turning this on means you consent to us matching
  new job ads against your profile every night and emailing you top matches right away and strong ones in a summary.
  Good matches appear only in your match list. You can turn this off at any time." `settings.backgroundMatch.intro` is
  struck.
- Row 8: `settings.followedCompanyNotifications.toggleDescription`, sv "Nya annonser från företag du följer visas alltid
  i appen. Slår du på det samtycker du till att vi också mejlar dem till dig. Du kan dra tillbaka samtycket när som
  helst genom att stänga av det här.", en "New ads from companies you follow always appear in the app. Turning this on
  means you consent to us also emailing them to you. You can withdraw your consent at any time by turning this off."
  `settings.followedCompanyNotifications.intro` is struck.

`legally-bound-copy.test.ts` pins the catalogue, which cannot see a bound string stop rendering, so a component test
(`notifications-section.test.tsx`) pins each switch's accessible description to its bound string, on and off. Row 14's
new link target and a new row for the export's contact route were signed in the same round and land with #1891's second
PR, which amends this record for them.

## Amendment 2026-09-27 — #1827: row 10's reading for the preserved-ad panel

`security-auditor` ruled on the panel key in #1827's pre-code form round on 2026-09-26 (her report,
`docs/reviews/2026-09-26-1827-form-security.md`, local-only, S1 and S2); #699's PR applies it:

- Row 10: `applications.ui.preservedAd.recruiterNoticeLink` renders on the preserved-ad panel with or without
  contacts, wherever the panel renders the copy's text or its contact block, visible without a click, pointing at
  `/kontaktperson-i-annons`. A contact person's name can stand in the text, where no scrub reaches it, so the contacts
  alone do not decide. Where the copy is minimised (no text and no block), row 10 binds nothing on the panel. The gate
  reads the copy's content, never the application's status: minimisation runs only on Accepted, Rejected and
  Withdrawn, Ghosted keeps text and contacts, and a reactivated application keeps its minimised copy.
- A move of the panel's line needs no new signature on four conditions: (i) the link is a sibling of
  `RecruiterContactBlock`, never inside it, directly after the block, or directly after the ad text when no block
  renders (directly before the block's place also passes); (ii) never behind the ?-help, an expander, `<details>` or
  a tooltip, and never in or after `.jp-modal__foot`; if the text, the block or the whole panel is ever folded, the
  link stands outside the folded part and shows without a click; (iii) at least 13 px, at least 4.5:1 against the
  surface it stands on in both themes, and underlined; (iv) the presence test lands in the same PR as any change to
  the gate.
- For both of row 10's keys a test now pins that the link renders with and without contacts. The panel's test runs
  through `SourceAdSection`, the one gate both detail contexts render, and was shown red against the former
  `contacts.length > 0` gate before the gate changed.

## Amendment 2026-09-27 — #1891 PR 2: row 14's new target and row 19

`security-auditor` signed both in #1891's pre-code form round on 2026-09-27; her report,
`docs/reviews/2026-09-27-1891-form-security.md`, carries the element sets as she set them.

- Row 14: the notification mails' settings link is `{BaseUrl}/mina-sidor/notiser` in both templates
  (`EmailTemplates.MatchNotification`, `EmailTemplates.FollowedCompanyNotification`) and in both parts,
  text and HTML. The "Du får detta för att …" paragraphs are unchanged. The template tests pin the new
  link exactly in both parts.
- Row 19 (new): `settings.privacy.contactRoute`, sv "Vill du ha en kopia av dina data kan du mejla
  <mail>kontakt@jobbliggaren.se</mail>.", en "If you want a copy of your data, email
  <mail>kontakt@jobbliggaren.se</mail>.", visible at the export button without a click while the
  export is not built. `legally-bound-copy.test.ts` pins the catalogue, and `privacy-card.test.tsx`
  pins that it renders as the export button's description.


## Amendment 2026-09-28 — #1917: one line under every green band

**Source and decision.** Klas's directive of 2026-09-28 and his planning answers:
1. *"Alla sidor med 'band'."* Every `.jp-pagehero` and `.jp-hero` band is in scope, including guest and public information pages. The landing plate keeps its own lede.
2. *"Ev så tänker jag att underrubriken kan ha våran guld-färgade textfärg, om inte design-reviewen sätter sig emot det starkt. Dvs samma färg vi har på landingpage och i 'footen'."*
3. The draft table's direction: *"Rätt riktning"*.

On 2026-09-28 Klas approved design-reviewer's corrected table, the intro deletions and gold with the 75% cap. The approved table is the one in `docs/reviews/2026-09-28-1917-form-design-reviewer.md`, not the earlier draft in `docs/sessions/2026-09-28-1917-band-form-brief.md`.

**What this supersedes.** This directive replaces his third answer of 2026-09-27, *"Band utan ingress"*, and ADR 0145 D1's *"title only, no lede"* clause. For the band it also reverses #1824's six deleted lines on /oversikt, /ansokningar, /aktivitetsrapport, /statistik, /cv/importera and /gast/oversikt. Whether the band carries a line is no longer a density question; what that line says remains one. The rule's homes are DESIGN.md §6, §8 rule 8 and §11; it is not restated here.

**Intro deletions, rows 24–29.** The new band line removes its overlapping statements from each page's intro, in both locales:

| Page / key | Swedish intro after the deletion | English intro after the deletion |
|---|---|---|
| /om — `content-legal.about.intro` | Tjänsten bygger på öppna jobbdata från Arbetsförmedlingens JobTech (Platsbanken). | The service uses open job data from Arbetsförmedlingen’s JobTech (Platsbanken). |
| /kontakt — `content-legal.contact.intro` | Jobbliggaren är ett litet hobbyprojekt. Hör av dig, så svarar vi så snart vi kan. | Jobbliggaren is a small hobby project. Get in touch and we will reply as soon as we can. |
| /hjalpcenter — `content-legal.help.intro` | Deleted. | Deleted. |
| /tips — `content-tips.intro` | Deleted. | Deleted. |
| /vanliga-fragor — `content-faq.intro` | Hittar du inte svaret kan du kontakta oss. | If you cannot find the answer, you can contact us. |
| /for-utvecklare — `content-legal.developers.intro` | Jobbliggaren är ett självständigt hobbyprojekt byggt i öppenhet. | Jobbliggaren is an independent hobby project built in the open. |

**The gold decision's dated ground.** In the form round on 2026-09-28, design-reviewer measured the production build of `cb9f00bb`, sampling the band's computed 118° gradient under every rendered line box, including kickers and titles wrapping across four to six lines. This is the form round's historical measurement, not #1917's implementation verification:

- Without the cap, 16 of 114 cases at 320–720px fell below 4.5:1, minimum 4.33:1. Row 30's own /gast/oversikt line reached 4.47:1 at 390px. A character-count limit did not bound the failing geometry.
- With `max-width: min(60ch, 75%)`, 0 of those 114 cases fell below 4.5:1, minimum 4.95:1. At ≥721px the separate reading was at least 4.84:1; at 1280px it was at least 6.39:1.
- `.jp-hero__lede` at its existing 42ch measured at least 4.99:1. The 1280px light/dark reading was 7.02:1 in both themes.

Under her DESIGN.md §11 veto, design-reviewer approved gold on conditions V1–V5 in `docs/reviews/2026-09-28-1917-form-design-reviewer.md`. The source artefacts were `C:/tmp/jobbliggaren-visual/1917/dr/gold-geometry.json`, `gold-hero-and-kicker.json` and `gold-dark-1280.json` in the same directory.

**Decision 4 and the date move.** In security-auditor's form-round reading of 2026-09-28, no band key belonged to Decision 4's set. The moved `*.updated` keys are in `content-*`, which Decision 4 says "need no row". The existing date strings and keys move into the band without a second copy below it. This does not authorise changing a bound key or string. Her reading of rows 17–23, including her own V1–V2, follows verbatim; its viewport values are that dated form measurement:

### Svar 1: datumet flyttas in i bandet (rad 17–23)
**Signatur: nej, och ingen rad kräver den.** Mätt i worktree @ cb9f00bb:
- Ingen `*.updated`-nyckel är en D4-rad. D4 undantar själv `content-*` med orden "need no row" (ADR 0144:198). Flytten ändrar varken sträng eller nyckel.
- Två av datumen är bundna, men som sträng, nyckel och publicering, inte som position. `privacy.updated` och `terms.updated` är den publicerade halvan av versionsstämpeln: ADR 0142:452 ("the ISO date already in the copy"), paritetstestet läser nycklarna per path (TermsAcceptanceVersionsMatchPublishedPolicyTests.cs:71), och release-checklist.md:2476-2479 säger "…som ingen levande sida bär". En ren JSX-flytt rör inget av detta. Ändras nyckel eller sträng ändå går det till mig enligt D6.
- Policyerna binder själva positionen med meningen "…med datum för senaste uppdatering högst upp" (content-legal.json sv/en: rad 177 integritet, 294 villkor, 389 cookies). Bandet ligger högst upp, så meningen förblir sann.
- Rad 21 (tillgänglighetsredogörelsen) och rad 22–23 (förklaringssidorna) ligger utanför min domän. Jag har inga villkor för dem. ADR 0090 och 0071 nämner inte sidorna (grep).

**Syns datumet lika bra som idag?** Mätt 2026-09-28 på main:s produktionsbygge (localhost:3916). Varje sidas egen datumparagraf flyttades in i bandet som `p.jp-pagehero__lede`. Kontrasten räknades mot bandets beräknade gradient, efter flytten, i varje samplad punkt under radboxen. Det blev 7 sidor × 320/360/390/430/768/1280/1920 = 49 fall. Jag mätte den svenska strängen (29 tecken), som är det sämsta fallet. Den engelska (24 tecken) mättes inte; kortare rad når en mörkare del av gradienten.
- **Idag:** 14 px, #455366 på #FFFFFF = 7,83:1, första raden i innehållskolumnen.
- **I bandet:** 16 px, 68–80 px högre upp, direkt efter h1. En skärmläsare läser det också direkt efter h1.
  - Vitt 0,78: 5,33–7,54 vid 320–768 px och 8,34 vid ≥1280.
  - Guld: 4,65–6,93 vid 320–768 px och 7,78 vid ≥1280.
  - Lägst: guld på /kontaktperson-i-annons vid 320 (titeln på tre rader), 4,65. På /integritet, /villkor och /cookies vid 320: 4,73.
- **Slutsats:** datumet blir mer framträdande (högre upp, större), får lägre kontrast än idag på mobil och klarar ≥4,5:1 i alla 49 fall i båda färgerna. Tröskel och färgval avgör design-reviewer; jag lägger ingen egen tröskel.

**Villkor för att flytten ska stå utan min signatur (mätbara):**
- **V1:** På /integritet, /villkor och /cookies renderas sidans egen `*.updated`-sträng som synlig text utan klick, i `.jp-pagehero__main` efter h1. Den får inte ligga i `sr-only`, `aria-hidden`, `InfoDialog`, `<details>` eller en tooltip. Om design-reviewer underkänner datumet som bandrad står det kvar som första element under bandet, som idag. Det flyttas aldrig längre ned och stryks aldrig. Grunden är "högst upp"-meningen ovan, för /integritet och /villkor även D6.
- **V2:** Om bandraden på rad 17–20 blir något annat än sidans `*.updated`, och raden påstår eller sammanfattar behandling av personuppgifter, går den till mig före merge. Den står på Art. 13/14-informationen.

Bryts V1 eller V2 gäller DESIGN.md §8 regel 7 och ADR 0142 D6, och ärendet går tillbaka till mig.

## Amendment — 2026-10-03, #1944 D4 row10 presence and carrier

Klas's current binding supersedes row10's presence/carrier clauses in the 2026-09-26 #1828
amendment (with/without contacts) and 2026-09-27 #1827 amendment (panel text-or-contacts gate).
With zero permitted/displayable contacts, the detail renders no contact area or local notice.
With any permitted declared or derived contact, it always renders the whole notice beside
the contact block. Name-only contacts count. Both job-ad and application detail follow this gate.

Application contacts come only from the frozen snapshot and stand after status actions,
before follow-ups, in the shared full-page/modal body. The preserved-ad panel carries neither
another block nor another notice. Source liveness and status never refill cleared data.

The whole sv/en strings, /kontaktperson-i-annons route, permanent underline, font/contrast
constraints and row18's visible derived provenance remain unchanged. The public notice and
information duties remain available independently of this local presentation gate.

## Amendment 2026-10-08 — #1977: pending deletion is not restoration

Row 12's pending-deletion email paragraphs now state the earliest permanent
cleanup date and that the account cannot be restored or deletion cancelled.
The separate questions paragraph retains kontakt@ without promising a way back.
`EmailTemplatesLoginChallengeTests` pins each whole paragraph in both plain text
and HTML and their order. The owner confirmation, scheduling receipt/login
outcome and sv/en privacy notice carry the same lifecycle meaning; the earliest
date never claims completed erasure. Security-auditor binds the changed strings
against the actual #1977 implementation before the final merge gate.

## Amendment 2026-10-09 — #1979 PR3: row 20, the feedback consent

- Row 20 (new): `feedback.consent` and `feedback.consentHint`, sv and en, whole. The label names everything the
  device context carries (screen and window size, pixel density, device type, operating system, browser) *(2026-10-09: shortened, see Amendment 2026-10-09 (b) below)* on a box
  that starts unticked; the hint stands under the box without a click, is the box's accessible description, and
  says before the tick that the consent is optional and how it is withdrawn (Art. 7(2)–(3), 13(2)(c); LEK 9 kap.
  28 §, Klas 2026-10-09 "Frivillig kryssruta"). `legally-bound-copy.test.ts` pins the catalogue, and
  `feedback-form.test.tsx` pins that the hint is the checkbox's description.

## Amendment 2026-10-09 (b) — #1979: row 20 shortened after Klas's live test

Klas found the consent copy too much beside a feedback form. Row 20 now reads: `feedback.consent` sv "Skicka med
teknisk information om skärm, enhet och webbläsare", en "Include technical information about screen, device and
browser"; `feedback.consentHint` sv "Frivilligt. Du kan ta tillbaka det genom att mejla oss. <privacy>Läs mer</privacy>",
en "Optional. You can withdraw it by emailing us. <privacy>Read more</privacy>". The box shows only in the feedback
dialog. The hint stays the box's accessible description and still says, before the tick, that the consent is optional
and how it is withdrawn. `legally-bound-copy.test.ts` pins both rows.

## Amendment 2026-10-11 — #2106: row 7 loses "every night"

Matching now runs every five minutes (ADR 0161), so "varje natt" / "every night" in row 7 would be a false statement. `security-auditor`
signed the changed text in #2106's pre-code form round on 2026-10-11; her report, `docs/reviews/2026-10-11-2106-form-security.md`, is
promoted with that PR. This replaces the row-7 strings quoted in Amendment 2026-09-27 (#1891 PR 1):

- Row 7: `settings.backgroundMatch.toggleDescription`, sv "Slår du på det samtycker du till att vi matchar nya annonser mot din profil och mejlar dig toppmatchningar direkt och starka i en sammanfattning. Bra matchningar visas bara i din matchningslista. Du kan stänga av det när som helst.", en "Turning this on means you consent to us matching new job ads against your profile and emailing you top matches right away and strong ones in a summary. Good matches appear only in your match list. You can turn this off at any time."

The element set is unchanged except that (b) loses "nattlig": (a) the consent is given by the switch; (b) inside the consent sentence,
matching of new ads against the profile and e-mail; (c) top matches are mailed right away, strong ones come in a summary, good ones are
never mailed; (d) it can be turned off at any time. No fresh consent is required: she ruled that the purpose, the data and the recipient
are unchanged (EDPB Guidelines 05/2020, p. 57, 58, 64, 90). `legally-bound-copy.test.ts` pins row 7 whole, sv and en, and
`notifications-section.test.tsx` pins the switch's accessible description to it, on and off.

## Amendment 2026-10-11 (b) — #2107: row 7's variant and row 14 per mail type

The e-mail pauses of ADR 0164 (a master switch and one switch per mail type, none of them a consent or a withdrawal) change two bound
strings. `security-auditor` signed both in #2107's pre-code form round on 2026-10-11 and re-signed row 14 per mail type in a scoped,
report-only continuation after the CTO's ruling; her report, `docs/reviews/2026-10-11-2107-form-security.md`, carries the element sets as
she set them and is promoted with that PR. No fresh consent is required: the purpose, the data and the recipient are unchanged (EDPB
Guidelines 05/2020 ¶58 is not triggered). This replaces the row-7 strings quoted in Amendment 2026-10-11 (#2106) and the "Du får detta för
att …" paragraphs that Amendment 2026-09-27 (#1891 PR 2) left unchanged.

**Row 7, variant 3.** `settings.backgroundMatch.toggleDescription`, sv "Slår du på det samtycker du till att vi matchar nya annonser mot din profil och mejlar dig toppmatchningar direkt och starka i en sammanfattning. Bra matchningar visas bara i appen. Du kan stänga av det när som helst.", en "Turning this on means you consent to us matching new job ads against your profile and emailing you top matches right away and strong ones in a summary. Good matches appear only in the app. You can turn this off at any time."

The only change from Amendment 2026-10-11 (#2106) is "i din matchningslista" to "i appen" and "in your match list" to "in the app". The
bell (ADR 0162) can show Good matches, so "only in your match list" would be false once it shows them, while "only in the app" is true
before and after (security V8). The element set is unchanged: (a) the consent is given by the switch; (b) inside the consent sentence,
matching of new ads against the profile and e-mail; (c) top matches are mailed right away, strong ones come in a summary, good ones are
never mailed; (d) it can be turned off at any time. Element (c) is now carried by "visas bara i appen". A move of rows 7 and 8 on the
page needs no new signature while their switches stay usable whatever the master switch says (V2) and the strings are unchanged or row 7
is this variant.

**Row 14, per mail type.** The mails exist in Swedish only. Each paragraph stands after the call to action, in the text part and in the
HTML part, and the quotation marks are ” (U+201D) on both sides, identical in both parts. The first replaces her first-round signature for
the Direct variant, which named "matchningsnotiser" and so steered the reader to no control on the page.

1. `EmailTemplates.MatchNotification`, Kind = Direct (the Toppmatch mail)
   - text: "Du får detta för att du har slagit på matchningen och ”Toppmatchningar via e-post” är på. Du kan stänga av mejlen i dina inställningar:" followed by `{BaseUrl}/mina-sidor/notiser`
   - html: `LinkParagraph("Du får detta för att du har slagit på matchningen och ”Toppmatchningar via e-post” är på. Du kan stänga av mejlen:", settingsLink, "Ändra dina inställningar")`
2. `EmailTemplates.MatchNotification`, Kind = Digest (the summary)
   - text: "Du får detta för att du har slagit på matchningen och ”Sammanfattning via e-post” är på. Du kan ändra hur ofta du får den, eller stänga av den, i dina inställningar:" followed by the same link
   - html: `LinkParagraph("Du får detta för att du har slagit på matchningen och ”Sammanfattning via e-post” är på. Du kan ändra hur ofta du får den, eller stänga av den:", settingsLink, "Ändra dina inställningar")`
3. `EmailTemplates.FollowedCompanyNotification`
   - text: "Du får detta för att du har slagit på ”Nya annonser via e-post” för företag du följer. Du kan ändra hur ofta du får dem, eller stänga av dem helt, i dina inställningar:" followed by the same link
   - html: `LinkParagraph("Du får detta för att du har slagit på ”Nya annonser via e-post” för företag du följer. Du kan ändra hur ofta du får dem, eller stänga av dem helt:", settingsLink, "Ändra dina inställningar")`

The element set per variant, replacing row 14's from the form round: (a) why the recipient gets the mail: the sentence names exactly what
gives this mail. A consent switch is named as an act, "du har slagit på": row 7 as "matchningen" and row 8 by its label and its
section. A type switch is named by the page's own label in state form, "… är på", and never as "du har slagit på", which is false for a
recipient who has it on by default. Direct names the Toppmatch switch, Digest the summary switch, and the follow mail only row 8, its
only control. (b) how the mail is turned off: the sentence says it can be turned off in the settings, and a clause about how often
appears only in Digest and in the follow mail, never in Direct. (c) `{BaseUrl}/mina-sidor/notiser` stands in both parts. (d) the
paragraph stands after the call to action and is never merged with the follow mail's filter disclosure.

The label half of the change, that each sentence names the page's label, was signed with no fallback: she found it legally
unobjectionable, so the CTO's fallback (if she had declined it on legal grounds, the first-round text would have governed) was not used.
A later change of a switch label or section heading follows into the sentence word for word without a new signature, as long as the
forms in (a) stand, and the same labels may be used in the privacy policy's pre-signed word swap. Anything else returns to her. Graded if
broken: a Direct paragraph with a cadence clause, or a type switch named as "du har slagit på", is a Major (Art. 5(1)(a), in the
paragraph Art. 7(3) requires); a missing word-for-word pin of any paragraph in either part is a Minor.

The privacy policy's withdrawal sentences (her signature 2) are not a catalogue row; ADR 0164 D8 records them.

**Pins.** `legally-bound-copy.test.ts` pins row 7 whole, sv and en, as variant 3 (it replaces the #2106 strings).
`notifications-section.test.tsx` pins the switch's accessible description to it, on and off, and renders the master switch off to show
that both consent switches (rows 7 and 8) stay active, each with its description (V2). `EmailTemplatesMatchNotificationTests` pins the
Direct and the Digest paragraphs word for word in the text part and the HTML part, each kind in its own test, and
`EmailTemplatesFollowedCompanyNotificationTests` pins the follow paragraph the same way (V6).

## Amendment 2026-10-24 — #2214 PR 1: row 10's third key, the public job page

`security-auditor` signed the label in #2214's plan read on 2026-10-24 (`docs/reviews/2026-10-24-share-plan-security-auditor.md`,
local-only, (iv) and Major M-1). Klas answered her escalation "Ja, ingen trigger (Rek.)" the same day.

- Row 10 gains a third key, `publicjob.recruiterNoticeLink`: sv "Så behandlar vi uppgifter om kontaktpersoner i annonser", en "How
  we process details about contact persons in job ads". It is the public job page's own label for the notice row ADR 0165 D4
  carries (ADR 0166 D5/D7). It says what `/kontaktperson-i-annons` explains and presupposes no visible contact block, which the
  public page never renders. The detail's and the panel's keys are unchanged.
- It renders on every listed `/jobb/<uuid>` 200 whatever the contacts, because the #1944 gate is the signed-in detail's and does
  not reach the public page. It is visible without a click, never sr-only, `aria-hidden` or behind help, an expander or a tooltip;
  at least 13 px, at least 4.5:1 and underlined; it points at `/kontaktperson-i-annons`; it stands inside `<article>`, directly
  after the description, never only in the footer and never in the related section. Moving it needs her signature, and
  DESIGN.md §8's exception for the public job page follows any move.
- **Pins.** `legally-bound-copy.test.ts` pins the key whole in sv and en as row 10. `public-job-ad.test.tsx` pins its place after
  the description, its target and its text.

## Amendment 2026-12-15 — #2413: e-mail is a consent of its own (rows 7 and 14 as now signed, and row 21)

ADR 0203 makes e-mail a consent of its own and retires the master pause that Amendment 2026-10-11 (b) built row 14 around (Klas 2026-12-14: "Nej, e-post ska bli eget samtycke"
and "matchning och epost är 2 skilda saker!"). `security-auditor` signed all three strings in #2413's pre-code form round on 2026-12-14, and signed "både" in the two match mails in
her addition of 2026-12-15; her report, `docs/reviews/2026-12-14-2413-form-security-auditor.md`, is local-only and is not promoted (it holds a line about one account's settings), so the
signed texts are in ADR 0203 D8 and here. **Row 21 is the next free row of Decision 4** (rows 1–20 exist); the "rows 17–30" of Amendment 2026-09-28 are that amendment's own band
table, not Decision 4 rows.

**Row 7, narrowed to matching only** (label unchanged, "Matcha nya annonser åt mig" / "Match new job ads for me"). `settings.backgroundMatch.toggleDescription`, sv "Slår du på det
samtycker du till att vi matchar nya annonser mot din profil och visar matchningarna i appen. Du kan stänga av det när som helst.", en "Turning this on means you consent to us matching
new job ads against your profile and showing the matches in the app. You can turn this off at any time." These replace variant 3 of Amendment 2026-10-11 (b). The element set is
(a) the consent is given by the switch, (b) the processing, matching new ads against the profile, (c) the output and where it is shown, "i appen", which covers `/matchningar` and the
bell, and (d) it can be turned off at any time. There is **no mail word**: mail is the e-mail consent's, and two texts that claimed one scope would breach Art. 7(1) and 12(1). No fresh
consent is required: EDPB Guidelines 05/2020 ¶58 is not triggered, because we stop using part of a consent that was given (¶57) and the mail part moves to the e-mail consent on the same
evidence. A move of rows 7 and 8 on the page needs no new signature while their switches stay usable whatever the e-mail consent says (V2) and the strings are unchanged or row 7 is
this variant.

**Row 14, per mail type, as now signed.** The mails exist in Swedish only, so the English versions are not binding until an English template exists. Each paragraph stands after the
call to action, in the text part and the HTML part, with ” (U+201D) on both sides of the quoted label, identical in both parts; the HTML part leaves out "i dina inställningar", ends
the sentence at the colon and carries the link "Ändra dina inställningar" after it. The link is `{BaseUrl}/mina-sidor/notiser`, which needs a sign-in; there is no `List-Unsubscribe`.

1. `EmailTemplates.MatchNotification`, Kind = Direct (the Toppmatch mail): "Du får detta för att du har slagit på matchningen och för att både e-postnotiser och ”Toppmatchningar via e-post” är på. Du kan stänga av mejlen i dina inställningar:"
2. `EmailTemplates.MatchNotification`, Kind = Digest (the summary): "Du får detta för att du har slagit på matchningen och för att både e-postnotiser och ”Sammanfattning via e-post” är på. Du kan ändra hur ofta du får den, eller stänga av den, i dina inställningar:"
3. `EmailTemplates.FollowedCompanyNotification`: "Du får detta för att du har slagit på ”Nya annonser via e-post” för företag du följer och för att e-postnotiser är på. Du kan ändra hur ofta du får dem, eller stänga av dem helt, i dina inställningar:"

The form changes in one way from Amendment 2026-10-11 (b): matching stays in action form ("du har slagit på matchningen", as every row-7 holder has), but the e-mail consent and the type are
in **state form** ("… är på"), because the accounts that were carried over to the e-mail consent never touched its switch themselves, and "du har slagit på e-postnotiser" would be false
for them. Exactly one quoted label per mail, the type's own (the rule of F-V9); the e-mail consent is named without quotation marks. The cadence clause stays only in the summary and the
follow mail. Elements (b) to (d) of that amendment are unchanged: the paragraph stands after the call to action and is never merged with the follow mail's filter disclosure. Graded as
condition E9 of ADR 0203: row 14 verbatim, linking to the page that carries the switch, is Major if broken.

**Row 21 (new): `settings.notificationMailConsent.toggleDescription`**, sv and en, whole; the label, `settings.notificationMailConsent.toggleLabel`, is "Få e-postnotiser" / "Get email
notifications" (moved from `notices.mailLabel`) and may change without a new signature while the element set holds.

- sv: "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och starka matchningar i en sammanfattning när matchningen är på, och nya annonser från företag du följer om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst."
- en: "Turning this on means you consent to us emailing you top matches right away and strong matches in a summary while matching is on, and new ads from companies you follow if you have chosen that. You choose which emails you get. You can turn this off at any time."

The element set is (a) the consent is given by the switch, (b) which grades and when, "direkt" and never a number (ADR 0120), strong matches in a summary and Good never mailed, (c) the
matching condition, in state form, (d) the follow mail, in state form, (e) the delivery choice, and (f) it can be turned off at any time. It promises no mail, gives no time, does not
mention the matching consent and never names a type switch in action form, so it is true in every state of the page and in the welcome guide. It stands under the switch without a click and
in its `aria-describedby`, on and off, and it is **one key**: the guide renders the same key and never a copy in its own namespace (E8, Major).

**Pins.** `legally-bound-copy.test.ts` pins row 7 whole, sv and en, as the narrowed text (and that it names no mail), and row 21 whole, sv and en. `notifications-section.test.tsx` pins the
e-mail consent switch's accessible description to row 21, on and off, and that it is always rendered. `EmailTemplatesMatchNotificationTests` pins the Direct and the Digest paragraphs
word for word in the text part and the HTML part, `EmailTemplatesFollowedCompanyNotificationTests` pins the follow paragraph the same way, and
`NotificationMailQuotesTheSettingsPageLabelsTests` reads each mail's labels as a list of keys per mail from `settings.json` (F-V9).

## Amendment 2026-12-22 — #2404: rows 7 and 21 signed for the welcome guide, row 8 not

Rows 7 and 21 are signed by `security-auditor` (S3, 2026-12-22) for one more surface, the welcome guide's step that asks about matching and e-mail (ADR 0204). The strings are those of Amendment 2026-12-15, sv and en, unchanged. The guide renders them from `settings.backgroundMatch.toggleDescription` and `settings.notificationMailConsent.toggleDescription`, never from a copy in its own namespace. Each stands whole under its own switch, visible without a click and in that switch's `aria-describedby`, on and off, whatever the other consent says. The signature holds while both switches are rendered and usable in every state of the step, each starts in its own saved state and moves only by the user's own act on it, nothing is written before the guide's save, and the guide names and links the page where each consent is withdrawn: Matchning (`/mina-sidor`) for row 7 and E-postnotiser (`/mina-sidor/notiser`) for row 21. Row 8 is not signed for the guide: its text ends "genom att stänga av det här", and in the guide "här" points at a surface that disappears (Art. 7(3), 12(1)). Pins: `match-setup-rail-modal.notices.test.tsx` pins both switches' accessible descriptions in Swedish, on and off, with the other consent on and off; `legally-bound-copy.test.ts` pins both rows whole, sv and en.

## Amendment 2026-12-23 — #2138: rows 7, 14 and 21 name the watch, and row 7 says what a withdrawal deletes

ADR 0208. The label of row 7 is now "Bevaka nya annonser åt mig" / "Watch new job ads for me", because "matcha" was read as governing the number on Översikt. The strings replace those of Amendments 2026-12-15 and 2026-12-22.

- Row 7, `settings.backgroundMatch.toggleDescription`, sv "Slår du på det samtycker du till att vi matchar nya annonser mot din profil, sparar dem som passar i listan Mina matchningar och visar dem under Notiser. Du kan stänga av det när som helst, och då raderas listan direkt. Antalet matchande annonser på Översikt påverkas inte.", en "Turning this on means you consent to us matching new job ads against your profile, saving the ones that fit in the list My matches and showing them under Notifications. You can turn this off at any time, and the list is then deleted right away. The number of matching job ads on the Overview is not affected." The elements of 2026-12-15 stand, and three join them: that the ads are saved and in which list, that turning it off deletes the list right away, and that the number on Översikt is not affected. There is still no mail word.
- Row 21, `settings.notificationMailConsent.toggleDescription`: "när matchningen är på" / "while matching is on" becomes "när bevakningen av nya annonser är på" / "while the watch for new job ads is on". Nothing else changes.
- Row 14, the two match mails: "du har slagit på matchningen" becomes "du har slagit på bevakningen av nya annonser".

The processing is the same, so no new consent is asked for. The pins are the ones the earlier amendments name.

## Amendment 2026-12-24 — #1665: row 14 for the periodic report

[ADR 0211](./0211-one-periodic-report-mail-per-recipient-and-period-replaces-the-digests-each-section-behind-its-own-consent-sent-in-the-night-and-paced.md). The report replaces the summary and the follow mail, so their two paragraphs in row 14 are replaced by one, signed by
`security-auditor` on 2026-12-24:

"Du får rapporten för att det här är på hos dig: {lista}. Du kan ändra hur ofta den kommer, eller stänga av den helt eller delvis, i dina inställningar:"

The HTML part ends at the colon without "i dina inställningar" and carries the link "Ändra dina inställningar". `{lista}` starts
with "e-postnotiser" and then names only the switches of the sections in that mail, in this order: "bevakning av nya annonser" and
"”Matchningar i rapporten”"; "”Nya annonser via e-post” för företag du följer". The Toppmatch mail's paragraph is unchanged.
`EmailTemplatesPeriodicReportTests` pins each combination in both parts.

The label of the summary switch is now "Matchningar i rapporten" / "Matches in the report". It is no consent: its value and meaning
are unchanged. Rows 7, 8 and 21 are unchanged; row 21 still says "sammanfattning" and changes in #1665's second PR, with the
privacy policy.

## Amendment 2026-12-24 (b) — #1665 PR 2: row 22, row 21 with the report's words, and row 14's third section

[ADR 0211](./0211-one-periodic-report-mail-per-recipient-and-period-replaces-the-digests-each-section-behind-its-own-consent-sent-in-the-night-and-paced.md) D6, as built. The strings were signed by `security-auditor` on 2026-12-24 (DPIA Part D addendum §D10, texts T1, T2-B and T6)
and are pinned in `legally-bound-copy.test.ts`.

- **Row 22 (new), the Branschbevakning mail consent.** `settings.criterionAdMailConsent.toggleLabel`: sv "Branschbevakningar via e-post", en "Industry watches by email".
  `settings.criterionAdMailConsent.toggleDescription`: sv "Nya annonser från dina branschbevakningar visas i appen. Slår du på det samtycker du till att vi också mejlar dem till dig i rapporten, med annonsens titel och arbetsgivarens namn. Du får bara annonser som vi hittar efter att du har slagit på det. Du kan dra tillbaka samtycket när som helst genom att stänga av det här.", en "New ads from your industry watches appear in the app. Turning this on means you consent to us also emailing them to you in the report, with the ad's title and the employer's name. You only get ads that we find after you have turned it on. You can withdraw your consent at any time by turning this off."
  Its elements: that turning it on is a consent, what is mailed and in which mail, that only ads found after it are, and how it is withdrawn. It stands on `/mina-sidor/notiser` alone.
- **Row 21, `settings.notificationMailConsent.toggleDescription`:** sv "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och starka matchningar i en rapport, som också visar hur många bra matchningar och toppmatchningar du har fått, när bevakningen av nya annonser är på. Det gäller också nya annonser från företag du följer och från dina branschbevakningar om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst.", en "Turning this on means you consent to us emailing you top matches right away and strong matches in a report, which also shows how many good matches and top matches you have had, while the watch for new job ads is on. It also covers new ads from companies you follow and from your industry watches if you have chosen that. You choose which emails you get. You can turn this off at any time." This replaces the string of Amendment 2026-12-23. It names the report, the
  counts and the Branschbevakningar. The welcome guide renders it from the same key. People who gave the consent under the older text are mailed the counts and nothing more: the third section
  has its own consent.
- **Row 14, the report's paragraph:** `{lista}` may end with "”Branschbevakningar via e-post”". The section it names ends with "Källa: SCB, egen bearbetning.", row 17's words.
- **Rows 8 and 22 while the e-mail consent is off** (ADR 0203, Amendment 2026-12-24): a consent that is on is one line with a button.
  - Row 8, `settings.followedCompanyNotifications.mailOffLine`: sv "Du har sagt ja till mejl om nya annonser från företag du följer. De skickas inte medan e-postnotiser är av.", en "You have said yes to emails about new ads from companies you follow. They are not sent while email notifications are off."
    The button's name, `.withdrawLabel`: sv "Stäng av mejl om företag du följer", en "Turn off emails about companies you follow".
  - Row 22, `settings.criterionAdMailConsent.mailOffLine`: sv "Du har sagt ja till mejl om nya annonser från dina branschbevakningar. De skickas inte medan e-postnotiser är av.", en "You have said yes to emails about new ads from your industry watches. They are not sent while email notifications are off."
    The button's name, `.withdrawLabel`: sv "Stäng av mejl om branschbevakningar", en "Turn off emails about industry watches".
  - The button on both, `settings.notices.withdraw`: sv "Stäng av", en "Turn off".

## Amendment 2026-12-26 — #1665: row 23, and rows 21 and 14 with the Good matches

[ADR 0211](./0211-one-periodic-report-mail-per-recipient-and-period-replaces-the-digests-each-section-behind-its-own-consent-sent-in-the-night-and-paced.md), Amendment 2026-12-26. The strings were signed by `security-auditor` on 2026-12-26 and are pinned in `legally-bound-copy.test.ts`.

- **Row 23 (new), the Good matches in the report.** `settings.backgroundMatch.goodInReportLabel`: sv "Bra matchningar i rapporten", en "Good matches in the report".
  `settings.backgroundMatch.goodInReportDescription`: sv "Nya bra matchningar i rapporten, med annonsens titel och arbetsgivarens namn. Slår du på det samtycker du till att vi mejlar dem till dig, och du får bara matchningar som vi sparar därefter. Du kan stänga av det när som helst.", en "New good matches in the report, with the ad's title and the employer's name. Turning this on means you consent to us emailing them to you, and you only get matches that we save after that. You can turn this off at any time."
  Its elements: what is mailed and in which mail, that turning it on is a consent, that only matches stored after it are, and how it is turned off. It stands on `/mina-sidor/notiser` alone, directly under
  "Matchningar i rapporten", whenever that switch does, and no other switch disables it.
- **Row 21, `settings.notificationMailConsent.toggleDescription`:** sv "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och starka och bra matchningar i en rapport, som också visar hur många bra matchningar och toppmatchningar du har fått, när bevakningen av nya annonser är på. Det gäller också nya annonser från företag du följer och från dina branschbevakningar om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst.", en "Turning this on means you consent to us emailing you top matches right away and strong and good matches in a report, which also shows how many good matches and top matches you have had, while the watch for new job ads is on. It also covers new ads from companies you follow and from your industry watches if you have chosen that. You choose which emails you get. You can turn this off at any time." This replaces the string of Amendment 2026-12-24 (b).
  It says that the report lists Good matches, so a first yes under it turns row 23 on (ADR 0203, Amendment 2026-12-26).
  **The text has a version**, `settings.notificationMailConsent.textVersion`, today "2", which both the page and the welcome guide send with the consent. A new string needs a new version and a look at what the server lets it cover:
  `MailConsentTextVersionTests` turns red when the string changes without it.
- **Row 14, the report's paragraph:** `{lista}` names "”Bra matchningar i rapporten”" directly after "”Matchningar i rapporten”", only in a mail that lists Good matches.

## Amendment 2026-12-26 (b) — #1665: the report's switch, shorter labels, and row 14 after it

[ADR 0211](./0211-one-periodic-report-mail-per-recipient-and-period-replaces-the-digests-each-section-behind-its-own-consent-sent-in-the-night-and-paced.md), Amendment 2026-12-26 (b). The strings were signed by `security-auditor` on 2026-12-26. Under the switch "Rapporten" the parts no longer say which mail they are in.

- **Labels.** Row 8: sv "Företag du följer", en "Companies you follow". Row 22: sv "Branschbevakningar", en "Industry watches". Row 23: sv "Bra matchningar", en "Good matches". The Strong matches' switch, which is no consent:
  sv "Starka matchningar", en "Strong matches". The consents' own texts are unchanged, and each still says what is mailed.
- **The report's switch**, `settings.reportMail.toggleDescription`, is no consent: sv "Nya annonser samlade i ett mejl. Du väljer vad som ska vara med och hur ofta det kommer. När rapporten är av skickas den inte, men dina val sparas."
- **The welcome guide's text for the same switch**, `.guideDescription`, since the contents are not chosen there: sv "Nya annonser samlade i ett mejl. Vad som ska vara med väljer du under E-postnotiser på Mina sidor."
- **With every choice under "Innehåll" off**, `.contentMissing` stands in place of the line about when the report comes: sv "Välj minst en sak under Innehåll, annars skickas ingen rapport."
- **Rows 8 and 22 while the report is off**, `.reportOffLine`, beside `.mailOffLine`:
  - Row 8: sv "Du har sagt ja till mejl om nya annonser från företag du följer. De skickas inte medan rapporten är av.", en "You have said yes to emails about new ads from companies you follow. They are not sent while the report is off."
  - Row 22: sv "Du har sagt ja till mejl om nya annonser från dina branschbevakningar. De skickas inte medan rapporten är av.", en "You have said yes to emails about new ads from your industry watches. They are not sent while the report is off."
- **Row 14, the report's paragraph:** `{lista}` starts with "e-postnotiser" and "”Rapporten”", and then names, in this order and only for what the mail lists: "bevakning av nya annonser", "”Starka matchningar”", "”Bra matchningar”",
  "”Företag du följer”", "”Branschbevakningar”".

## Amendment 2026-12-26 (c) — #1665: row 24, and rows 14, 21 and 23 with Top matches in the report

[ADR 0211](./0211-one-periodic-report-mail-per-recipient-and-period-replaces-the-digests-each-section-behind-its-own-consent-sent-in-the-night-and-paced.md), Amendment 2026-12-26 (c). The Swedish strings were signed by `security-auditor` on 2026-12-26, and all are pinned in `legally-bound-copy.test.ts`. Klas's requirement for the page: a short label and at most one short sentence per switch.

- **Row 24 (new), the Top matches in the report.** `settings.backgroundMatch.topInReportLabel`: sv "Toppmatchningar", en "Top matches".
  `settings.backgroundMatch.topInReportDescription`: sv "Vi mejlar dig nya toppmatchningar med titel och arbetsgivare, även de du redan har fått direkt.", en "We email you new top matches with title and employer, including those you have already received right away."
  It stands first under "Innehåll".
- **Row 23, `settings.backgroundMatch.goodInReportDescription`:** sv "Vi mejlar dig nya bra matchningar med titel och arbetsgivare.", en "We email you new good matches with title and employer." This replaces the string of Amendment 2026-12-26. That turning it on is a consent, and what is not
  included, is said by the policy.
- **Row 21, `settings.notificationMailConsent.toggleDescription`:** sv "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och en rapport med toppmatchningar, starka matchningar och bra matchningar, när bevakningen av nya annonser är på. Rapporten kan också visa hur många andra matchningar du har fått. Samtycket gäller också nya annonser från företag du följer och från dina branschbevakningar om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst.", en "Turning this on means you consent to us emailing you top matches right away and a report with top matches, strong matches and good matches, while the watch for new job ads is on. The report can also show how many other matches you have had. The consent also covers new ads from companies you follow and from your industry watches if you have chosen that. You choose which emails you get. You can turn this off at any time." This replaces the string of Amendment 2026-12-26. Its version is still "2", since no one has been shown the string it replaces.
- **The switch of the Toppmatch mail**, which is no consent: sv "Toppmatchningar direkt", en "Top matches right away", with "Ett mejl när en ny annons kommer in."
- **The report's switch**, `settings.reportMail.toggleDescription`: sv "Nya annonser samlade i ett mejl." This replaces the string of Amendment 2026-12-26 (b).
- **Row 14, the Toppmatch mail's paragraph** names "”Toppmatchningar direkt”" where it named "”Toppmatchningar via e-post”".
- **Row 14, the report's paragraph:** `{lista}` names "”Toppmatchningar”" after "bevakning av nya annonser" and before "”Starka matchningar”", only when the mail lists such matches.

## Amendment 2026-12-27 — #1665: rows 8 and 22 lose the lines for a switch that is off

[ADR 0164](./0164-one-switch-pauses-every-notification-mail-and-one-switch-per-mail-type-pauses-that-mail-pauses-inside-the-consents-never-a-consent-or-a-withdrawal.md), Amendment 2026-12-27. Turning e-mail or the report off withdraws the two consents, so nothing is left to say while their switches are not shown. `.mailOffLine`, `.reportOffLine` and `.withdrawLabel` in
`settings.followedCompanyNotifications` and `settings.criterionAdMailConsent`, and `settings.notices.withdraw`, are removed, and no text replaces them. The consents' own texts are unchanged. What happens when a switch is turned off is said by the
privacy policy.

**A refused yes** (409) to row 8 or 22 is told by the switch that is off, where its receipt stands and until its next change, since the page read again no longer shows the row: `settings.notices.notSavedReportOff`, sv "Ändringen sparades inte. Rapporten är av.",
and `settings.notices.notSavedMailOff`, sv "Ändringen sparades inte. E-postnotiser är av.", which is the one when both are off. The reason comes from that read, never from the refusal: with both on again the row stands and says only
`settings.notices.notSaved`, sv "Ändringen sparades inte." Nothing is said when the user turned the switch off themself.

## Amendment 2026-12-31 — #1665: row 21 in three sentences

Klas found the text too long on the live page, and read it as "turn it on and you get everything". He approved the new Swedish string on 2026-12-31, and `security-auditor` signed both the same day. They are pinned in `legally-bound-copy.test.ts`.

- **Row 21, `settings.notificationMailConsent.toggleDescription`:** sv "Slår du på det samtycker du till att vi mejlar dig nya matchningar, direkt och i en rapport. Sedan väljer du vilka mejl du vill ha. Du kan stänga av det när som helst.", en "Turning this on means you consent to us emailing you new matches, right away and in a report. Then you choose which emails you want. You can turn this off at any time." This replaces the string of Amendment 2026-12-26 (c). Its elements are in [ADR 0203](./0203-e-mail-is-a-consent-of-its-own-the-channel-conjunct-of-every-notification-mail-the-master-pause-retired-the-mailable-matching-consents-carried-over-once.md), Amendment 2026-12-31.
- **What it no longer says:** the grades by name, that match mails need the watch for new job ads, the number of other matches, and the ads from followed companies and Branschbevakningar. The switches under it name the grades, rows 8 and 22 are consents with texts of their own, and the privacy policy says the rest.
- **`textVersion` is "3".** The server also takes "2" as a text that covers the report, for a page that was open over the release.

## Amendment 2027-01-02 — #1665: one text for every mail, and rows 8, 22, 23 and 24 gone

[ADR 0217](./0217-each-notification-mail-is-one-switch-and-one-consent-a-match-mail-gives-the-watch-it-needs-and-the-watch-ends-it.md) D5 holds the strings. Row 21 is now `settings.mailChoices.consent`, `.watchOff`, `.watchOn` and `.guide`, in place of `settings.notificationMailConsent.toggleDescription`. Row 7 also says that the mails with matches are turned off with the watch. Rows 8, 22, 23 and 24 are gone with the switches' own texts. Row 14 no longer names an e-mail consent or the report's switch.
