# ADR 0209 — The web server keeps one session's list of Branschbevakningar in memory for a minute, and that session's own writes drop it

**Date:** 2026-12-23
**Status:** Accepted
**Decider:** The main session of #1705. The limit it works within is `security-auditor`'s (2026-09-07 and 2026-09-08).
**Related:** ADR 0139 (the two numbers per row) · ADR 0175 D7 (the "N nya" pills) · ADR 0204 D8 (its residual, closed
here) · ADR 0045 (performance budget)

## Context

`GET /api/v1/me/company-watch-criteria` is priced on its worst case and has a bucket of its own: five in a burst, then
one every 20 seconds. Two pages read it on every load, `/foretag/branschbevakningar` and `/oversikt`, and `/oversikt` is
where the logo, the menu and the login lead. The welcome guide also makes Next render `/oversikt` anew after every write.
So ordinary clicks, or one save in the guide, could empty the bucket, and the card then said "Branschbevakningar kunde
inte hämtas. Uppdatera sidan." although nothing was wrong.

Between those reads the answer is nearly always the same. A row changes when the session writes a criterion or its match
preferences, when an ad comes or goes, and when the worker counts a new criterion.

## Decision

1. **The web server keeps the list per session, in its own memory, for at most 60 seconds**
   (`src/lib/api/criteria-list-memo.ts`). A page that asks again within the minute gets the kept list and spends no token.
2. **The writes drop it:** create, update and delete of a criterion, and the match preferences. They drop it whatever the
   answer was, since a lost response may be a completed write. A new write path that can change a row must do the same.
3. **Only a complete answer is kept.** A refusal or an error is not, and neither is a list with a row that is not counted
   yet: the worker counts it within a minute, and the next visit must be able to show that.
4. **Requests that overlap share one read,** and a read that was under way when the list was dropped is not kept. A read
   gives up after ten seconds, so one that never answers does not hold the visits after it.
5. **At most 100 sessions are kept.** The oldest goes first, and all it costs is one read.
6. **The limit is not raised,** and the API is not changed.

**Personal data.** The list holds the user's own labels, codes and match counts. Nothing new is collected and no one new
receives it. It never reaches a disk, it is gone after a minute, and the key is a hash of the session id. Every page
validates the session before it reads, so a revoked session cannot reach a kept list.

## Consequences

- Browsing costs at most one read a minute, plus one after each change. The whole save in the welcome guide costs one.
  Measured 2026-12-23 on a production build against the real API with its limiter: one read for a login, a closed guide
  and ten page loads; one for a guide save with five writes and its close, for a new and for a resuming user. With an
  uncounted row, six loads were six reads and some were refused, as before.
- The ad counts can be up to a minute old, and so can a change made on another device.
- Creating several criteria in a row still costs one read each: the list is then really new. That flow was accepted when
  the limit was set.
- Two web processes would each keep their own list, and a write in one would not drop the other's. There is one today.

## Alternatives considered

- **A higher limit.** Refused twice by `security-auditor`: the next step up doubles the sustained rate, and that needs a
  latency measurement from production first.
- **Next's Data Cache with a tag.** It writes the body to the container's disk, and an expired entry stays there. Personal
  data would then have no end date.
- **Take the revalidation out of the shared actions.** It helps the guide only, not ordinary navigation, and the settings
  pages need it.
- **Read the list from the browser after the page has loaded.** The number of reads is the same.
