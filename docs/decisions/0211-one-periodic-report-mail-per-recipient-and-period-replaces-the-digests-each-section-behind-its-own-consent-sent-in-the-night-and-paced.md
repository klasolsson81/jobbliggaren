# ADR 0211 — One periodic report mail per recipient and period replaces the digests: each section behind its own consent, sent in the night and paced

**Date:** 2026-12-24
**Status:** Accepted
**Deciders:** Klas Olsson (the doctrine of epic #1662) · `architect` (the shape) · `security-auditor` (DPIA Part D addendum
§D10, conditions K1 to K18 and the texts)
**Amends:** ADR 0087 D5 (the envelope and the save are shared between the mails) · ADR 0161 D4 (the report's own pacing rule) ·
ADR 0175 D11 (the scans' slots) and D13 (D6 below) · ADR 0144 rows 14, 21 and 22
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
- No table has a concurrency token, so the job is the only claimer of Strong rows, follow hits and Branschbevakning hits, and runs only under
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
  company's ad is left out of the Branschbevakning section.
- Another source's rows are read for that only while that source's own consent stands. After a withdrawal the same ad may be mailed
  once more, under the section whose consent does stand.
- The follow section reads `NewFollowedCompanyAdSet`, the set of the page it links to, without what the user has opened (#453).

### D5 — Grades and numbers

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
  further back than 14 days. The first report counts a day or a week back, by the chosen rhythm. They are never listed, and a period with only those gives no mail. When not all of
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
