# ADR 0208 — Withdrawing the background-match consent deletes the stored matches, and a new grant refills seven days without mailing an ad twice

**Date:** 2026-12-23
**Status:** Accepted
**Decider:** Klas Olsson (decision quoted below)
**Amends:** ADR 0162 (D6 "Not widened" and s8) · ADR 0168 (Context, "Match rows outlive a withdrawn consent") · ADR 0173 (D6; lapse
trigger 3 is answered) · ADR 0144 (Decision 4, rows 7, 14 and 21; see its Amendment 2026-12-23)
**Related:** [#2138](https://github.com/klasolsson81/jobbliggaren/issues/2138) · ADR 0080 · 0146 (`xmin` and the replay) · 0161 · 0203

## Context

A row in `user_job_ad_matches` holds the outcome of the profiling and the matched skill ids. Its only legal basis is the
background-match consent. A withdrawal stamped the time and left the rows, and `/matchningar` kept listing them. `security-auditor`
graded that a GDPR Blocker (Art. 17(1)(b)).

Klas, 2026-12-23: "samtycket behålls. När någon stänger av "Matcha nya annonser åt mig" raderas de sparade matchningarna direkt. När
det slås på igen fylls listan på med aktiva annonser från de senaste 7 dagarna, utan att samma annonser mejlas en gång till. Antalet
i Översikt påverkas inte."

## Decision

1. **The withdrawal deletes the user's rows in the same save.** `BackgroundMatchingJob` writes rows only in a save that also moves the
   same `job_seekers` row, so the `xmin` token orders the two. A withdrawal that loses is replayed on a fresh read and deletes the
   new rows too. A scan that loses reads again, finds no consent and stores nothing.
2. **A grant after an "off" clears `LastMatchScanAt`.** The next scan then reaches as far back as a first one, `ColdStartDays` = 7. The
   scan runs every five minutes, so the list is empty until then.
3. **`Preferences.NotificationConsentLastWithdrawnAt` keeps the latest withdrawal across a new grant.** The deleted rows were the only
   record of what had been mailed. An ad ingested at or before this time may have been mailed, so its new row is born
   `NotificationStatus.Withheld`: listed, never mailed. An ad ingested after it cannot have been, and is mailed as on a first grant.
   A new grant also stamps `NotificationConsentAt` anew, because every stored match then rests on it (Art. 7(1)). This departs from
   ADR 0203 rule 3 for this consent only; the other two keep their first stamp.
4. **A scan never advances the watermark past ads its run did not read.** The candidate read is sized from the watermarks at the start
   of the run. If a withdrawal and a new grant clear one of them after that, the user waits for the next run.
5. **Rows left by earlier withdrawals are deleted once**, by the migration
   `KeepLastMatchConsentWithdrawalAndPurgeWithdrawnMatches`. It changes no schema.
6. **The bell's consent gate stays** (ADR 0162 D6), as a check of its own beside the deletion.
7. **The switch says what it governs:** the list and the notifications, not the number on Översikt. That number is computed on each read
   from the saved preferences and never reads the table.

## Consequences

- The bell shows refilled matches as new, as on a first grant. What the user had read or removed there went with the rows.
- An ad from before the withdrawal that was never mailed is not mailed either. Keeping a per-ad record of mails to avoid that would
  keep the data the withdrawal is meant to delete.
- A mail phase that has claimed a row which a withdrawal then deletes fails its next save and ends. The next run continues.
- `Withheld` is stored by name. A release from before this one cannot read such a row, so a rollback past it is not allowed: roll
  forward or restore (`vps-deploy-stack.md` §3a).
- Deleted rows remain in the backups until those expire, as the privacy policy says.

## Alternatives rejected

- **Hide the rows instead.** They would still be stored without a basis, and every reader would need the gate.
- **Keep the rows on another basis.** `security-auditor` found none that holds.
- **Keep the ids of the mailed ads.** It is the same personal data under another name.

## Amendment 2026-12-23 — a match is deleted when its ad has ended

A row whose ad has ended was never shown but stayed until the consent was withdrawn or the account deleted. `security-auditor`
called that storage without a purpose (Art. 5(1)(e)). Klas, asked on 2026-12-23: "skapa direkt i en undersession, då det rör ditt
egna issue".

1. **`EndedAdMatchRetentionJob` deletes, daily at 05:05 UTC, every match whose ad is not Active.** The ad's status decides, not the
   row's age, for every user alike. One set-based delete that logs a count. It uses the set the bell and the new-match count are the
   complement of (`NewMatchSet`), so nothing a surface shows is removed.
2. **An ad never returns to Active.** `JobAd` is born Active and every transition leads away from it. When the source sends an ended
   ad again, the row is updated and stays Archived. The scan reads Active ads only, so a deleted match is never created again and its
   ad is never mailed a second time, also after the consent has been turned off and on. A repost under a new id at the source is a
   new ad, as before.
3. **The bell does not change.** Its match source, its unread count and the set of ads it holds against the other sources (ADR 0173)
   all read Active ads only, and so do the other sources. An ended ad has left every one of them before its match is deleted, so no
   followed-company notification takes its place.
4. **A `Queued` row waits for the next run.** A mail job holds it between its claim and its last save, and a row deleted there would
   fail that save and leave the recipient's other rows `Queued`. The row becomes `Sent`, or `StrandedMatchReaperJob` marks it `Failed`
   after 48 hours, 20 minutes before this job runs. The admin page can start any job at any time, so this rule and not the clock
   keeps the jobs apart. What remains is a row deleted between a mail job's read and its claim: the claim fails before anything is
   sent, and the next run of that mail job continues. A withdrawal that meets a deleted row is replayed (ADR 0146).
5. **The policy says "oftast natten efter och senast inom en vecka".** A row normally goes within a day, and a `Queued` one within
   about three. The week leaves room for runs that fail. A new schedule, or a longer hold, is checked against that sentence.

The time of a recipient's last Toppmatch mail is read from these rows. It decides nothing while `MailPacingRule.TopMatch` has no gap
per recipient. A gap above zero needs another source for that time, since a withdrawal and this job both delete rows.

ADR 0087's note that `user_job_ad_matches` grows without a retention sweep no longer holds. Its other half, `followed_company_ad_hits`,
is unchanged: the policy says those rows are kept with the account.
