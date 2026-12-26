# ADR 0215 — A CV carries up to five profile links, each as the user wrote it, and only what is unambiguously a link in the contact part is read as one

**Date:** 2026-12-25
**Status:** Accepted
**Deciders:** Klas Olsson (2026-12-25, #2356: a saved CV carries up to five profile links, stored as the user wrote them, and
the review does not judge them) · the session on #2356 (the rest: the shape of the field, what counts as a link, where it is
read, what is hidden)
**Supersedes:** ADR 0193 D6 ("No profile-link recogniser")
**Related:** ADR 0071 (no AI in the product) · ADR 0074 (the personnummer guard) · ADR 0109 (the engine describes, the user
classifies) · ADR 0193 (places in the contact part) · ADR 0194, amendment 2026-12-25 (the same kind of new field for an
education)

ADRs 0071 and 0074 are not in this repository. Every example here is invented.

## Context

A CV's contact part often holds a link to LinkedIn, GitHub or a portfolio. The contact had four fields and none for a link,
so ADR 0193 D6 decided that nothing should recognise one: recognised text without a field is lost. The link was then lost
anyway, or misplaced, depending on where it stood:

- Before the place ("… | LinkedIn: testa-testsson | Åkersberga") it was dropped, and counted.
- After the place it stayed as text the import could not sort, and the user was told that some text was left out.

## Decision

### 1. The field

`PersonalInfo.Links` and `ParsedContact.Links` are a trailing optional list of texts in the encrypted JSON. An older row reads
as no links. There is no migration and no saved CV is read again.

A link is **one text, word for word, its label included**: "LinkedIn: testa-testsson". No address is built from it, nothing is
fetched and nothing is made clickable. At most five, each at most 200 characters. The parser and the save use the same two
numbers, so a link that was read can always be saved.

### 2. What is a link

A wrong link cannot be corrected while editing is paused. `ProfileLinkReader` therefore reads only what is unambiguously one:

| What stands there | Read |
|---|---|
| A person's page at a known service: "linkedin.com/in/testa", "github.com/testa" | anywhere in the contact part |
| An address after a label: "Portfolio: www.example.se" | anywhere in the contact part |
| An address without a label: "www.example.se", "example.se" | on a contact line, or on the line beside one |
| A user name after a service's label: "LinkedIn: testa-testsson" | on a contact line, or on the line beside one |

- A **contact line** carries an e-mail address, a phone number or a postal address. Blank lines and lines with only links do
  not break "beside".
- A **user name** has to hold a digit, a hyphen or an underscore. "LinkedIn: bifogad" is a word.
- An address without "http" or "www" has to end in one of eight listed top domains.
- Another page of a known service, and an address that stops before the name ("linkedin.com/in/"), is no link.
- Never a link: anything with "@", any scheme but http and https, a character that cannot be seen, and a value with a
  personnummer in any form a reader of the address can read it, also with the date written with hyphens.
- A link that ends its line, with a lone lower-case word below it, may be cut in half. It is left where it stood.

The words, the services and the top domains are a versioned data file, `profile-links.v1.json`.

### 3. Where it is read

The contact part is the text above the first heading and the lines under a contact heading. Never a job, an education or a
project.

A CV without a single known heading has no part above the first one: all of it is. There a link is read only on the line that
carries the CV's own e-mail address.

### 4. What is never cut

- Items set apart by a comma are read only when every one of them is contact text or a link. A comma also stands inside a
  sentence: "Se mina projekt, www.example.se, för fler exempel." is kept whole.
- No link is read on a line with an item written as prose.
- The reader returns the links **and** the text without them, as one answer. What is cut and what is kept cannot disagree.
- A line that held only links becomes an empty line. It does not count as contact text, so it does not move the end of the
  contact block, and prose above it survives (`PreambleResidue`).
- The sixth link stays in the text. The same address twice is one link.
- A line longer than 2,000 characters is left alone. It is no contact line, and reading it would cost the square of its length.

### 5. The personnummer guard

- The guard on every write reads each link, in every form of `ApplicationUrl.Readings`.
- The text stood in the preamble before, which is never shown from an import with a personnummer. The links follow the same
  rule in the import's view and in its rendering: `ParsedResume.LinksToShow` is the one place that decides it.

### 6. A write that does not state the links keeps them

No form shows them. A missing list on a write means "unchanged", and the handler fills it in before the guard runs. An empty
list removes them.

### 7. The review does not judge links

No criterion asks for one. The check for a contact section still asks for a name, an e-mail address, a phone number or a
place, so a link alone does not pass it.

## Consequences

- The link is seen as text in "Textversion för ATS" on the CV card, and in the PDF when it comes back.
- **A8 can now say "Profiltext saknas helt."** for a CV whose only text above its first heading was a link. It said "Ej bedömt"
  before, because the link was unsorted text. The new answer is true.
- **Known and accepted:**
  - An address behind a word (a hyperlink on "LinkedIn") is not read. Only text that is seen is.
  - A user name without a digit, hyphen or underscore is left as text.
  - Items set apart by commas with a street address among them keep their link as text.
  - An employer's site beside the contact details can be read as the user's. The way out is to upload the CV again.
  - A CV that is already saved gets its links by a new upload.

## Rejected

- **A label and a value as two fields.** Nothing needs them apart, and one text is what the user wrote.
- **Completing a user name to an address.** The user did not write it.
- **Links from the whole CV.** They would take an employer's or a project's site as the user's own.
- **The words in `cv-parsing-lexicon`.** Only the reader asks for them, so they have a file of their own, as the wrap join's
  words have.
- **A remark when a link is missing.** A link is optional.
