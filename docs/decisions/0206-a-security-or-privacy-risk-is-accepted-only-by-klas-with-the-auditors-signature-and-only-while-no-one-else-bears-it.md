# ADR 0206 — A security or privacy risk is accepted only by Klas, with the auditor's signature, and a privacy risk only while no one else bears it

**Date:** 2026-12-22
**Status:** Accepted
**Decider:** Klas Olsson. The route is his directive of 2026-08-16; this ADR moves it out of `CLAUDE.md` §9.6 (3).
**Related:** ADR 0132 and ADR 0133 (local; the two acceptances made by this route) · ADR 0065, Amendment
2026-07-28 (accepting a known vulnerability) · ADR 0205

## Context

A Major security finding is normally fixed before the merge. Sometimes the fix is not available or not
proportionate. `CLAUDE.md` §9.6 held the conditions for accepting one. Older documents cite them as "§9.6 (3)".

## Decision

1. **A Blocker is never accepted.** Neither is a finding whose conditions below cannot be measured.
2. **A security Major without effect on personal data** may be accepted by Klas, recorded in an ADR.
3. **A Major that affects a data subject's rights** may be accepted only while the only person affected is the
   controller himself, or no one. All three parts are measured, with date and method:
   - no account belongs to anyone else (the account table);
   - nothing has been sent to anyone else (the send log);
   - the text or page that carries the problem is not publicly readable (the live site).

   The three parts do not cover content. A referee in an uploaded CV, or a sole trader in `job_ads` whose
   organisation number is a personnummer, also counts as someone else, if the finding reaches them.
4. **What an acceptance requires:** Klas's yes, `security-auditor`'s signature, an ADR (never a PR text), and
   written conditions for when it lapses, with a named person who checks them. A session may propose one.
5. **An acceptance removes the remedy, never the finding.** The severity stays, and what is unknown stays unknown.
6. **It lapses when any of its conditions is met,** and the measurement is taken again at every check. An earlier
   reading is never reused. GDPR Art. 24(1) lets measures scale with the risk; it does not remove a duty owed to
   someone.

## Consequences

- **Registration is open and other people have accounts, so point 3 cannot be met today for a finding that reaches
  users.** Such a finding is fixed. The route remains for one that reaches nobody but the controller.
- Whether the acceptances in ADR 0132 and 0133 have lapsed is decided by their own conditions, not here.

## Alternatives considered

- **Keep the text in `CLAUDE.md`.** It was loaded into every session and used twice.
- **Drop the route.** The next case would be settled in a PR text, without conditions for when it ends.
