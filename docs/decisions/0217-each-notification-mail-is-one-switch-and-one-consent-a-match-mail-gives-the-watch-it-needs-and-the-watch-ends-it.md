# ADR 0217 — Each notification mail is one switch and one consent; a match mail gives the watch it needs, and the watch ends it

**Status:** Accepted, 2027-01-02 (Klas on the form; `security-auditor` on the model)
**Amends:** ADR 0203 (D1, D2, D7 to D9 and every amendment: the overall e-mail consent is gone) · ADR 0164 (the pauses and the report's switch are gone; what the bell may show, D1, stands) · ADR 0211 (what opens each section) · ADR 0144 Decision 4 (rows 7, 14 and 21; rows 8, 22, 23 and 24 are gone) · ADR 0204 (the guide's step) · ADR 0087 D5 (followed companies stay a purpose of their own)
**Issue:** [#1665](https://github.com/klasolsson81/jobbliggaren/issues/1665)

## Context

One mail could need three yeses: the watch for new ads, "Få e-postnotiser" and a choice under "Rapporten". Klas, 2027-01-02, on the live page: too many consents, and e-mail notifications on with the watch off should not even be possible. He had asked for e-mail as a consent of its own on 2026-12-14 ("matchning och epost är 2 skilda saker!"). Both hold: the watch is useful without mail, but a mail about matches is nothing without the watch.

The law asks for one clear yes per purpose, not for several to the same mail. Mailing matches needs matching, so one act may give both when the text beside it says so (GDPR Art. 4(11), 7; recitals 32, 43).

On 2027-01-02, as totals: of 162 accounts 4 had the e-mail consent, and none of them without the watch.

## Decision

### D1 — Six mails, each one switch and one consent

`MailChoice`: the Toppmatch mail, and in the report Top, Strong and Good matches, followed companies and Branschbevakningar. Each has `Enabled` (default off), `At` and `WithdrawnAt` in `Preferences`. There is no consent or switch above them. "Rapporten" is a heading: a report with nothing in it is not sent, and how often it comes is shown while something in it is on.

`At` is stamped anew by every "on" after an "off", and only what was stored after it is mailed. This now holds for the Toppmatch mail and the Strong matches too. A Top match that the Toppmatch mail has sent may still be listed again in the report (ADR 0211).

### D2 — A match mail and the watch

- Turning a match mail on while the watch is off turns the watch on in the same act and the same save, as its own switch does (ADR 0208). `NotificationConsentGivenWithMail` records that the grant in force was given under the mail's text.
- The client says that it showed that text (`grantsWatch`). Without it, on an account where the watch is off, the answer is 409 and nothing is written: the page was read before the watch was turned off elsewhere.
- Turning the watch off ends the four match mails in the same save. Turning it on again brings none of them back.
- Turning the last match mail off leaves the watch on. The page says so, and links to where it is turned off.
- Followed companies and Branschbevakningar need no watch.

Every gate (`NotificationMail`) still asks for the watch itself and does not lean on these rules.

### D3 — One write

`PATCH /api/v1/me/mail-choices` names the mails to turn on, or the mails to turn off, never both, so a refused yes cannot hold up a withdrawal (Art. 7(3)). It replaces eight routes and stays in the `consent-write` bucket, whose numbers still hold: seven switches. The audit event is `JobSeeker.MailChoicesUpdated` with the mails as requested and `watchGranted`. The watch's own event names the mails it ended. The watch's history is read from both.

### D4 — Existing accounts

`ReplaceMailConsentWithOneChoicePerMail` turns a mail on exactly where its whole old gate was open, and fails as a whole if any account would get or lose a mail. The Toppmatch mail and the Strong matches were pauses, where a missing value meant on, so they are never copied as they stand; where the gate was closed they are off and carry no stamp, since a pause was no withdrawal. `At` for those two is the old consent's `NotificationMailConsentAt`. A choice that stood behind a closed gate is ended with the migration's time. `MailChoicesCarriedOverAt` marks every account where the old consent stood.

The old consent's three stamps stay as history, because they are the evidence for the mails sent under it. Nothing reads them.

There is no way back to an older image: it knows none of the new keys, mails nobody, and drops the choices at the next preference write.

### D5 — The texts (ADR 0144 Decision 4, signed by `security-auditor`)

Under `settings.mailChoices`, pinned whole in `legally-bound-copy.test.ts`:

- **Row 21, `consent`:** "Slår du på ett mejl samtycker du till att få det. Du kan stänga av det när som helst."
- **Row 21, `watchOff`**, whenever the watch is off, and for the whole visit if it was off when the page opened: "Slår du på ett mejl om matchningar samtycker du också till att vi matchar nya annonser mot din profil, sparar dem som passar i Mina matchningar och visar dem under Notiser. Det fortsätter tills du stänger av bevakningen under Matchning. Då raderas listan direkt."
- **Row 21, `watchOn`:** "Vi bevakar nya annonser åt dig. Du stänger av det under Matchning."
- **Row 21, `guide`:** "Slår du på ett mejl samtycker du till att få det, och bevakningen slås på samtidigt. Du kan stänga av det när som helst." It stands in the guide directly under row 7.
- **Row 7** now ends: "Du kan stänga av det när som helst, och då raderas listan direkt och mejlen med matchningar stängs av. Antalet matchande annonser på Översikt påverkas inte."
- **Row 14:** each mail's footer names the switches behind it, and the watch for a mail with matches, and no longer "e-postnotiser" or "Rapporten".

The texts describe every switch they cover (`aria-describedby`). A new mail or a new grade is decided anew.

## Rejected

- **Keeping "Få e-postnotiser" and turning the watch on with it.** Who only wants mail about a company they follow would have to accept matching.
- **Forbidding the combination and explaining it on the card.** One more text about a state that need not exist.
- **A button "Stäng av alla mejl".** `security-auditor` recommended it and the law does not need it. Left out because the page is to hold less. Each mail is turned off with one press.

## Consequences

- The page has no state in which a switch is hidden or locked by another.
- A future mail, such as the one in #1664, is one more `MailChoice` with its own switch.
