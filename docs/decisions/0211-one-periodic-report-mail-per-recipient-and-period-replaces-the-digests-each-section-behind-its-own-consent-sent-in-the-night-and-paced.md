# ADR 0211 — One periodic report mail per recipient and period replaces the digests: each section behind its own consent, sent in the night and paced

**Date:** 2026-12-24
**Status:** Accepted
**Deciders:** Klas Olsson (the doctrine of epic #1662) · `architect` (the shape) · `security-auditor` (DPIA Part D addendum
§D10, conditions K1 to K18 and the texts)
**Amends:** ADR 0087 D5 (the envelope and the save are shared between the mails) · ADR 0161 D4 (the report's own pacing rule) ·
ADR 0175 D11 (the scans' slots) and D13 (D6 below) · ADR 0144 rows 14, 21 and 22 · by the Amendment 2026-12-26:
ADR 0080 (the routing of Good), ADR 0144 (row 23, and rows 14 and 21 anew) and ADR 0203 (D9 (ii), and what the e-mail grant writes) · by the
Amendment 2026-12-26 (b): ADR 0144 (labels, rows 8, 14 and 22), ADR 0164 (a pause for the report) and ADR 0203 (D7) · by the Amendment 2026-12-26 (c): ADR 0144 (row 24, and rows 14, 21 and 23 anew), ADR 0161 (D8) and ADR 0203 (what the e-mail grant writes)
**Related:** #1665 (ships in two PRs) · #1662 · ADR 0113 · 0120 · 0146 · 0164 · 0173 · 0203 · 0208

## Context

A user could get two mails in the same minute, one summary of matches and one of followed companies' ads, and the
Branschbevakningar would have added a third. Every recipient was mailed in one run at 05:00 UTC, so N users meant N mails in
one minute. Klas's doctrine is that a Toppmatch is the alarm, mailed at once (ADR 0161), and that the periodic mail is a
summary: one mail, never a burst, and every number in it backed by rows the user can open (ADR 0120).

## Decision

### D1 — A claim state per row, no per-user watermark

`PeriodicReportJob` handles one recipient at a time: read each section's rows, ask the pacing rule, read the gates, claim
every row in one save (`Pending → Queued`), read the gates again on the live row, send one mail, mark the rows `Sent` in one
save.

- The claim set and the display set come from one query per section (#2118): the ad is `Active`, its last day has not passed,
  and the row is at most 14 days old. The last day is read because an ad whose last day was yesterday is still `Active` at
  midnight, until `ExpireJobAdsJob` runs.
- A failed send leaves its rows `Queued`. They are never mailed again, and `StrandedMatchReaperJob` fails them later. The run
  ends at the first failed send, so a provider outage costs one recipient a run.
- A row whose ad has ended is not claimed. The digest drained such rows (#864); the 14-day floor replaces that, since nothing
  is read for ever.
- No table has a concurrency token, so the job is the only claimer of Strong and Good rows, follow hits and Branschbevakning hits, and runs only under
  its worker's lock (`UserJobAdMatchClaimerTests`).

### D2 — The night window and the pace

- One job, every minute from 00:00 to 01:59 Swedish time (`* 0-1 * * *`, `Europe/Stockholm`): before the hour that daylight
  saving skips or repeats, and before the heavy night jobs.
- **The clock decides, not the cron** (`PeriodicReportSchedule`): outside the first two hours of the Swedish day the job does
  nothing, so a late run or a manual trigger never mails in daytime. A Daily recipient is due every night, a Weekly one in the
  night to Monday.
- `MailPacingRule.PeriodicReport` is a gap of 20 hours and 5 mails a run: at most 600 a night, and one report per recipient and
  night. A recipient's last report is the newest `SentAt` of the sections' own rows; Top rows are the Toppmatch mail's. Whoever
  has waited longest goes first. Whoever a night does not reach keeps `Pending` rows and is early in the next.
- The gap is asked before the rows are read and again before the claim. A recipient already mailed may hold rows the report cannot show, and
  reading them every minute would build a profile for nothing.
- **The scans move to the evening before**, in Swedish time: the follow scan to 22:25 and the Branschbevakning scan to 22:55
  (they ran at 03:25 and 03:55 UTC). After the window they would have given every report day-old ads. The order and the
  distance of one 1 800-second lock wait (ADR 0175 D11) are kept, and the last wait ends before midnight.

### D3 — One contract, one kind of mail

`PeriodicReportEmail` has one nullable section per source, and `IEmailSender.SendPeriodicReportEmailAsync` one implementation
per sender. The tally counts it as `EmailKind.PeriodicReport = 8`. `EmailKind.FollowedCompanyNotification = 2` stays as a
retired member, because the counts already stored are read by it. `DigestDispatchJob` and its two recurring jobs are gone, and
the registrar removes both ids from Hangfire's storage at start.

### D4 — A section is admitted by its own consent

- Each section has its own `NotificationMailGate`, read three times: when recipients are chosen, before the claim and directly
  before the hand-over. A gate that has closed takes out its own section and the others still go. The follow gate is also read
  before the profile is built (ADR 0164 V1).
- **This amends ADR 0087 D5.** Consents, reads, section types and gate checks stay separate per purpose. The envelope and the
  two saves are shared.
- A section without consent or without new ads leaves no trace in the mail: no heading, no zero, no hint. The mail never invites
  the reader to switch anything on. The footer names the switches of the sections that are there, and no other.
- An ad stands once: under matches before followed companies before Branschbevakningar (ADR 0173's order). An ad already mailed as
  a match, in a Toppmatch mail or an earlier report, is left out of the later sections, and one already mailed as a followed
  company's ad is left out of the Branschbevakning section. **Since 2026-12-26 it holds the other way too:** an ad mailed from a
  watch is not mailed again as a match (see the end, point 8).
- Another source's rows are read for that only while that source's own consent stands. After a withdrawal the same ad may be mailed
  once more, under the section whose consent does stand.
- The follow section reads `NewFollowedCompanyAdSet`, the set of the page it links to, without what the user has opened (#453).

### D5 — Grades and numbers

**Amended 2026-12-26: Good matches are listed too for whoever has chosen it, Top matches stand first for whoever has chosen them, and the
match section's numbers follow a new rule. See the end.**

Only Strong matches are listed and counted, at most ten per section, with the rest as a number and a link. Above what the linked
page shows (50 matches, 100 hits) the mail says "fler än 50" and gives no remainder. The matches page shows every grade, newest
first, and the followed companies' page shows the oldest unread hits first, so other rows can fill either page. Then the exact number
stops at the ten ads the mail lists, and above that it says "fler än 10". So no number promises rows the reader cannot open. A Basic match is never stored and never mentioned. The page may show an ad the mail left out because its last day has
passed or the reader has opened it: the mail's number is then the lower one, never the higher.

### D6 — The Branschbevakning section and the counts

- The third section, new ads from the user's Branschbevakningar, behind **its own consent**, off from the start. An additive
  migration gives the hits a mail state in which every existing row starts as not mailable (`Withheld`).
- **Every change from off to on stamps the consent anew**, and only hits found after that stamp are mailed. This departs from ADR
  0175 D13 ("stamped once"): with one stamp, a second opt-in would mail what was found while the consent was withdrawn. A section
  whose rows were read under one consent is left out if the gate, read again, shows another.
- The section reads `NewCriterionAdSet`, the set behind the app's own numbers. An ad two Branschbevakningar found is one ad. Above 100, the
  most a Branschbevakning's page shows, the mail says "fler än 100", and "fler än 10" when one of them holds more new hits than its page shows.
- That section is ungraded, reads no profile, names no watch, carries "Källa: SCB, egen bearbetning." and links to
  `/foretag/branschbevakningar` without an id.
- The match section says how many Bra and Toppmatch the user got since the last report, whichever sections it had, and never
  further back than 14 days (since the Amendment 2026-12-26 Bra is listed instead, for whoever has chosen it). The first report counts a day or a week back, by the chosen rhythm. They are never listed, and a period with only those gives no mail. When not all of
  them fit among the fifty the matches page shows, the mail says "fler än" the number that does.

## Consequences

- A user with both sources gets one mail instead of two, in the night instead of the morning.
- A mail goes to the provider at most five times a minute.
- **Rollback hazard.** Code from before this ADR throws on an unknown mail kind when it reads the counts, so after a rollback
  `/admin/e-post` fails until the rows of kind 8 are gone, at most eight days. Nothing is lost and no mail is affected.
- A recipient whose "endast matchade" hits are all held back is graded once a night, and again when a newer hit arrives. The Worker
  remembers it in memory (`HeldBackFollowers`), so a restart costs one more grading.
- **Lapse trigger:** more than 300 reports due in one night. 600 every night would pass the provider's 10 000 a month, which the
  sign-in codes share. Read in the run's log line (`{Due} recipients had rows`), by Klas.

## Alternatives rejected

- **A per-user watermark for the last report.** It writes `job_seekers`, the row whose token ADR 0146 rests on, and says what was
  meant to be sent rather than what was.
- **One job per source that writes to a shared outbox.** A new table for content that is already in the source rows.
- **Keeping Weekly at a Monday morning hour.** Two windows, two rules, and the burst back at the time everyone else mails.

## Amendment 2026-12-26 — the match section lists Good matches too, for whoever has chosen it

Measured on production the same day, totals only: 769 stored matches were Good, 664 Top and none Strong. Strong is rare by the
rules of `MatchGradeCalculator`: a preference the user has not stated counts as confirmed (ADR 0170), so nearly everything that
passes the requirement gate becomes Top. The section therefore had nothing to list. A user with only the match consent never got a
report, and a user without a CV, whose matches reach Good at most, got no mail at all.

Klas, asked "Ska veckorapporten även lista Bra match?" with the recommendation "låt matchningsdelen lista även Bra match, men
bara nya sedan förra rapporten och aldrig de 769 som redan ligger sparade": "Ja". `security-auditor` ruled the same day that the
e-mail consents already given do not cover a list of Good matches, since their text promises a number of them and nothing more. The
list therefore has a choice of its own (ADR 0203 D9 (ii)), and that choice is also what keeps the stored matches out.

1. **The choice.** "Bra matchningar i rapporten", three keys in `Preferences` (`GoodMatchReportMailEnabled`, `…At`, `…WithdrawnAt`),
   off for every account that has not made it. Every change from off to on stamps it anew. It has its own gate,
   `NotificationMail.GoodMatchReport`, which also needs everything the match section's gate needs, and it is read the same three times.
   If it has closed, or been made anew since the rows were read, the Good ones fall out and the rest of the mail goes.
2. **The bound.** A Good match is listed only if it was stored **after** that stamp. So a match from before the release, from before
   the choice, or from a time when it was off is never listed. No row is changed for this: the migration only records the three keys.
3. **A new grant of the e-mail consent makes the choice too**, when the client sends the version of the text that says so
   (`notificationMailConsent.textVersion`, today "2"), and the user has not turned the choice off themself. A consent that is already
   on changes nothing by being sent again, so an account from before the release stays off until its user turns the choice on. An
   unknown or missing version saves the e-mail consent alone. The audit event carries the version and whether the choice was made.
4. **One list per grade, Strong before Good**, each under its own count and at most ten ads long, and one link for both. A grade
   without a new match leaves no trace. The heading names the grade; the mail's item still carries none.
5. **New Good matches cause a report.** They are read, claimed, sent and marked exactly as the Strong ones, by the same job, so each
   is mailed once. A Good row's `SentAt` therefore counts when the recipient's last report is read.
6. **Top is unchanged** (amendment (c) below replaces this): mailed by the Toppmatch mail, a number here, and never the cause of a report. Without the choice, Good is the
   same: a number, never claimed.
7. **The numbers.** The mail asks which matches `/matchningar` shows (the newest fifty of every grade) and counts each grade against
   that. A number is exact when the page shows every match it counts, or when the mail lists them all itself. Otherwise the mail says
   "fler än" the number of them that the page shows, or "fler än 10" when that is fewer than the ten the mail lists. A number of
   matches that are not listed is left out when the page shows none of them. This replaces D5's rule for the match section, which
   stopped at ten as soon as any other row filled the page. With Good in the mail that would have been the ordinary case.
8. **An ad mailed from a watch is not mailed again as a match.** A first consent to matching reads seven days back, so a match can be
   stored after the report has mailed its ad as a followed company's or a Branschbevakning's. The later sections already left out what
   had been mailed as a match, but not the reverse, and the policy promises that the same ad is not mailed again. The match section
   and the Toppmatch mail now leave such an ad out (`AdsMailedFromWatches`), under D4's rule: a source's rows are read only while its
   own consent stands. The match stays Pending and is shown in the app. An ad the report has stamped as sent counts as mailed whether
   the mail named it or only counted it past the ten it lists, since the stored row does not tell the two apart. The later match of an
   ad that was only counted is therefore never named in a mail, only in the app. That is accepted: it takes more than ten new ads from
   the watches in one report and matching turned on afterwards, and naming an ad twice would break the policy's promise.

Rejected: **marking the stored Good matches `Withheld` in a migration** and listing Good for everyone with the match section. It bounds
the rows but not the consent: a yes given under a text that promises a number would have become a yes to a list. Rejected too: **a date in
the code** that Good rows must be newer than, since the release day is not known when the code is written.

## Amendment 2026-12-26 (b) — the report has a switch of its own, and the grades are chosen separately

Klas, on the rendered settings page: the report's settings were spread over the card, and nothing said that "Hur ofta" belonged to
the report. "borde det vara ett reglage för rapport med ? Är det av syns inte underkategorierna, är det på kan man välja
inställningar vad som ska vara med och hur ofta". `security-auditor` ruled on the form the same day.

1. **"Rapporten" is one switch**, and what it governs shows only while it is on: "Innehåll" (Starka matchningar, Bra matchningar,
   Företag du följer, Branschbevakningar) and "Hur ofta". The Toppmatch mail is another mail and keeps its own switch above it.
2. **It is a pause and no consent**: `Preferences.PeriodicReportMailOffAt`, where `null` is on, so every row from before it reads as
   on. Its command (`PUT /api/v1/me/periodic-report-mail`) writes that stamp and nothing else. All four report gates hold it, read
   the same three times as the consents; the Toppmatch gate does not. Rows wait as Pending meanwhile, and the 14-day bound decides what
   a report that is on again takes with it.
3. **Strong and Good are chosen separately.** The gate that was `NotificationMail.MatchSummary` is `StrongMatchReport`, and
   `GoodMatchReport` no longer needs it. This replaces "it also needs everything the match section's gate needs" in point 1 of the
   amendment above: Good needs the two consents, the report and its own choice. A row whose grade is off is not claimed.
4. **A new grant of the e-mail consent (point 3 above) does not choose Good for someone who has turned the matches in the report
   off** and never chosen Good. That switch used to stop both grades, and the user has said no under it.
5. The two purpose consents can be withdrawn while the report is off, under a line with a button (ADR 0203, Amendment 2026-12-26 (b)).

Rejected: **deriving the switch from its parts** (off when all four are off). Turning it off would then withdraw two consents, and turning
it on would have to grant them again.

## Amendment 2026-12-26 (c) — Top matches stand first in the report, for whoever has chosen it

Klas, on the rendered mail: Top as a bare number under the weaker grades reads wrong. The report is a summary of the day or the week and
leaves nothing out, even when an ad then comes twice. He also decided that Top in the report is a choice of its own, so that a user can have
the report without the mails sent right away. `security-auditor` ruled on the form the same day: a list of Top matches needs a stored choice,
as the Good ones do, since the consents already given name Top only in the mail sent right away.

1. **The choice** is "Toppmatchningar" under "Rapporten", three keys in `Preferences` (`TopMatchReportMailEnabled`, `…At`, `…WithdrawnAt`) on
   the pattern of Good: off for every account that has not made it, stamped anew at every change from off to on, with its own command, its own
   audit event and its own gate, `NotificationMail.TopMatchReport`. The gate needs the matching and e-mail consents and the report, but not the
   Toppmatch mail. That mail's switch is now called "Toppmatchningar direkt". A new grant of the e-mail consent makes this choice too, under
   point 3 of the first amendment and point 4 of amendment (b).
2. **The list holds two kinds, newest first, and does not tell them apart:**
   - **Mailed already:** what the Toppmatch mail has sent and no report has listed, whether or not that mail is on now. One mailed after the
     choice was made may cause a report alone. One mailed before it may not, so the switch starts no send of old rows; it stands only in a
     report that something else causes, and only if it was mailed since the recipient's last report, or one period back when there is none.
   - **Never mailed:** Top matches stored after the choice was made. The report claims, sends and marks them as it does Good ones, and they may
     cause a report alone.
   For both, the row is at most 14 days old, the ad is `Active` and its last day has not passed. Each match is listed once. Klas decided that a
   match already mailed may give a report alone: otherwise someone with "Toppmatchningar direkt" on who chooses only "Toppmatchningar" in
   the report would almost never get one. `security-auditor` signed it on the conditions in points 2, 5 and 6.
3. **The report never takes a match the Toppmatch mail may still send.** A never mailed one is the report's only when that mail's gate is closed,
   or when the match or its ad is older than the 24 hours that mail reaches back.
4. **Two claimers.** `TopMatchMailDispatcher` and this job may now reach for the same Top row under different locks. `NotificationStatus` is
   therefore a concurrency token: a claim saves only if the row is still Pending in the database. Whoever comes second gets a conflict, the
   whole claim is rolled back and nothing is sent; the next run reads again. The token is the status and not `xmin`, since the bell writes
   other columns of the row at any time and a mail that has gone must still be saved as sent.
5. **`user_job_ad_matches.reported_at`** says when a report listed the row, null for every row from before it and with no backfill.
   - On a row the report sends itself it is written with `sent_at`, from one clock reading after the send, so "sent by the report" is that the two
     are equal. The Toppmatch mail's pacing reads only the other rows.
   - On a row already mailed it is written at the claim, before the hand-over, in the same save as the other rows. A crash after the send can
     then not give the same report twice. If the send fails, or the choice is withdrawn after the claim, the row is not listed again. The
     recipient already has it.
   - It is the time of the recipient's last report for Top rows, so the 20 hours and the period hold for a report of Top matches alone, and after
     a send that failed as well. A match mailed while a report is handed over has none, and stands in the next one.
   - It is deleted with the match.
6. **The gate is read three times**, as every other. When it has closed the list goes and its matches are counted instead. When the choice has been
   made anew since the rows were read, the never mailed ones go, and the others are judged by the new choice under point 2.
7. **One ad, one mail (D4) keeps its rule for everything new.** The one exception is an ad mailed as a Toppmatch, which may stand in a report as
   well. Within the mail an ad still stands once.
8. **One number for Top.** The heading is the count alone, "16 toppmatchningar", and it also covers the Top matches the report may only count, such
   as those the Toppmatch mail may still send. The list names at most ten of the ones it may list, and "Och 6 till." under it stands for all the
   others, also when it is shorter than ten. No match is counted twice, no title or employer is added, and the number never causes a report.
   - The number is exact only while every match behind it stands in the mail or on the matches page. Otherwise the heading says "Fler än N
     toppmatchningar", where N is how many the reader can see in the two together, and nothing stands under the list.
   - When the matches page shows none of those that are only counted, they are left out of the number.
   - The line at the end, "Du har också fått …", never names Top beside a Top list. Without the list, because the choice is off, was turned off
     during the run or has nothing to list, it does as before.

   The footer names "Toppmatchningar" when the list is there.

An ad can stand in two reports when the row that told when the last report was sent has been deleted, which happens when its ad ends (ADR
0208). No text promises otherwise.

Rejected: **letting the switch of the Toppmatch mail decide** whether Top is listed. It would mail a list to accounts whose consent names only the
mail sent right away, and take the list from whoever turns those mails off. Rejected too: **one lock for both jobs**, since the report's run would then
hold back a mail that is promised within fifteen minutes.

**Two policy texts share version 2026-12-27.** #2599 changed the privacy policy earlier the same day. Klas decided to release this PR the same day: "släpp idag" (2026-12-27). `security-auditor` graded it Minor (GDPR Art. 5(2)): every visitor is shown the text in force and the consents carry their own stamps, so no data subject's right is affected. The texts are told apart by `TermsAcceptance.AcceptedAt` against the time this release went live, as in ADR 0164 D8; a stamp from while the release was going out counts as the earlier text. The times are kept in the processing register. A third policy text on the same day is not covered.

## Amendment 2026-12-27 — the report's own consents end with it, and the follow section has a lower bound

[ADR 0164](./0164-one-switch-pauses-every-notification-mail-and-one-switch-per-mail-type-pauses-that-mail-pauses-inside-the-consents-never-a-consent-or-a-withdrawal.md), Amendment 2026-12-27, holds the rule and its reason. For the report it means:

1. **Point 2 of Amendment 2026-12-26 (b)** no longer holds for the two consents: "off" withdraws them in the same save. `PeriodicReportMailOffAt` is still the only stamp of the switch itself, and for the match choices it is still a pause.
2. **Point 5 of the same amendment is gone**, with the lines and their buttons.
3. **The reason for rejecting a switch derived from its parts changes.** That turning it off would withdraw two consents is now wanted. It stays rejected, because turning it on would have to grant them again.
4. **The follow section lists only ads found after the consent**: `FollowedCompanyAdHit.CreatedAt` later than `FollowedCompanyNotificationConsentAt`, as the Branschbevakning section has done since D6. The bound is read when recipients are chosen, when the
   rows are read and before the claim, so a consent that ended and was given again during a run takes none of the rows read under the old one. Older rows stay Pending and are never mailed; they show in the app.
5. **What waits while the report is off** is then matches only.

## Amendment 2026-12-31 — two text versions cover the report

[ADR 0144](./0144-copy-density-the-self-evident-is-not-explained.md), Amendment 2026-12-31. The e-mail consent's text is shorter and has version "3". Point 3 of Amendment 2026-12-26 holds for a closed set of versions, "2" and "3" (`UpdateNotificationMailConsentCommand.TextsCoveringTheReport`). The audit event carries the version that matched, and `unknown` for any other.

## Amendment 2027-01-02 — one consent per section

[ADR 0217](./0217-each-notification-mail-is-one-switch-and-one-consent-a-match-mail-gives-the-watch-it-needs-and-the-watch-ends-it.md): each section and each grade is opened by its own mail choice, and by the watch for matches. All of them, the Strong matches too, have a lower bound: only what was stored after the yes.
