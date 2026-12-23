# Review guide

For `/code-review`. Report errors that would hurt a user, their data or production, with the
input that triggers them. Leave out style, naming, comment wording and what CI already checks
(formatting, types, layer boundaries).

## Look here first

- **Another user's data.** Every query and command on user data is scoped to the current
  user. An id from the client is never trusted alone.
- **Personal data in logs or errors:** message, structured property, exception, request body.
  CV text, personnummer, e-mail addresses, tokens.
- **Erasure and retention.** A new table or column with personal data is reached by the
  account-deletion cascade and by a retention rule.
- **Personnummer masking** when text is split by a line break, a hyphen, a table cell or odd
  whitespace.
- **Consent.** Nothing is sent or matched without the consent it needs, checked at the moment
  of sending. A withdrawal always gets through.
- **Mail is sent at most once.** Claim before sending, and no blind retry.
- **A guard that fails open:** an unknown value, a missing key, an empty list or a swallowed
  exception that leads to "allowed".
- **CV and matching.** No verdict without the quoted text, no change without approval, no AI
  call, no invented text.
- **Two requests at once** on the same row: lost update, double insert, missing `xmin` token.
- **Migrations.** Work on tables with rows and while the old version still runs.
- **Queries.** No pagination, N+1, a client-side filter, or a bulk load without ANALYZE.
- **Next.js.** A function passed from server to client, a `"use server"` module that exports
  something other than an async function, a secret in a client bundle, a cached page with
  user data.
- **`sv` and `en` messages** out of step, or an error the user cannot act on.
- **Tests** that pass without the fix, or that rest on a state production cannot reach.
- **Deploy.** A change in `deploy/` that needs a step on the server which the PR does not name.

A wrong command in a runbook is an error. Imperfect wording is not.
