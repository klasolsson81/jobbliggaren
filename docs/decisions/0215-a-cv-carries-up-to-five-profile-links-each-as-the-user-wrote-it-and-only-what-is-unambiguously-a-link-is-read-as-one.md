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

- a person's page at a known service: "linkedin.com/in/testa", "github.com/testa"
- another address, with or without a label: "Portfolio: www.example.se", "example.se"
- a user name after a service's label: "LinkedIn: testa-testsson"

And within these:

- A **user name** has only the letters a to z, digits, hyphens and underscores, starts with a letter, and holds a digit, an
  underscore, or a hyphen between small letters. "LinkedIn: bifogad" and "GitHub: CI-server" are words.
- An address has to end in a listed top domain: one of eight, or, with "http" or "www" in front of it, one of a longer list.
  A listed service is exempt ("behance.net/testa").
- An address that stops before the name ("linkedin.com/in/"), and another page of a service that keeps its people under a path
  of their own ("linkedin.com/company/…"), is no link.
- Never a link: anything with "@", any scheme but http and https, a character that cannot be seen, and a value with a
  personnummer (section 5).
- Never an address glued to an address with "http" or "www", or, with a slash or a hyphen between them, to a page at a listed
  service: "www.example.se/https://example.org". Never one glued to a phone number that stands alone between two slashes, or
  that is written with spaces after its first group: "www.example.se/070-0000000", "www.example.se/070 000 00 00". Any other
  word glued on with a slash cannot be told from a part of the address (Consequences).
- **Never half an address, and never the end of a sentence.** A cut can leave any letters, so no list of marks finds it. The
  question is whether the line next to the address is whole in itself:
  - An address that opens its line is read only when the line above is empty or only a caption, or ends in a caption with a
    colon, a name, whole contact details or a whole link. Items that a comma holds together are judged as one, so a line that
    ends in "Undersköterska, Göteborg" does not end in a place. Contact details are whole when nothing but separators, spaces and
    at most one label is left beside them. An e-mail address is whole when nothing follows it and its ending is listed.
  - "linkedin.com/in/…", a link with a label and a colon, and a service's name in front of an address say themselves where they
    begin. They are read below any line.
  - An address that ends its line is left when the line below opens with a small letter, a digit, or a mark, unless that line
    opens with a contact detail, a caption with a colon or a link, or with a list mark and a space ("- "). After a
    slash it is left above any other word too, unless it is a LinkedIn page of a person ("linkedin.com/in/testa-testsson/"),
    which is whole as it stands.
  - When it cannot be told, the link is left.

The words, the services and the top domains are a versioned data file, `profile-links.v1.json`.

### 3. Where it is read: the contact part has an end of its own

The next heading cannot be the end of the contact part. The import knows only the headings in its lexicon, so under a heading
nobody listed a job or a list of tools would count as contact text. The rule is therefore the lines themselves:

- The **own line** is the first line with the CV's own e-mail address. In a CV without an address it is the first line with a
  phone number or a postal address.
- The contact part is the own line and the lines **joined to it**, up and down. A line joins when every item on it is a contact
  detail, a place or a link, or when it is empty, only names a detail ("Telefon", "LinkedIn"), or is the street right above a
  postal address. Above the own line a person's name joins too.
- Any other line ends it: a title, a sentence, a job, another person's e-mail address.
- Under a contact heading the same rule holds, one heading at a time. A referee's lines do not hold the CV's own address, so
  no link is read there.
- A CV without a single known heading has no part above the first one: all of it is. There only the own line is read, and only
  if it holds an e-mail address.
- The phone reader asks for the same part when the first number it finds cannot be trusted (`ProfileLinkReader.OwnLines`, #2556).
  A wrong number is worse than a missing link, so it demands more: the lines end at another person's name, at a period or a year, and
  at a label that does not name a phone number. They are tied to the user's name: it stands on them or right above them, or the
  e-mail address is made of it. Lines above such an address count when they reach up to the name, or when they stand under a
  contact heading. Further down than the top nothing but contact details may stand on the number's line, right above it or
  between it and the address. In return it follows the joined lines in a CV without headings too.
- One number is read without that tie (#2556): below the jobs, under "Personuppgifter", "Personlig information" or "Personal
  details". Such a heading is about the user, where "Kontakt" may stand over a contact person. It is asked last, and only when every
  line there is a contact detail and none holds a word for another or another person's address.

### 4. A link is copied, never cut out of what the import reads

The first version took the link out of the line first and read the rest afterwards. Every rule that asks where something stands
then got another answer: the end of the contact block moved, so prose above it was dropped; a town next to the link reached no
field; two numbers with a link between them became one. The order is now the opposite:

- The name, the phone number, the place, the end of the contact block and the dropped text are decided on the lines as they were
  written, exactly as without the reader. That the digits of a link are no phone number, as in
  "linkedin.com/in/testa-0701740605 | testa@example.com", is a rule of the phone reading itself (`PhoneNumberReader`, #2556), and
  it holds whether the link is read as one or not.
- Afterwards an item that is nothing but a stored link leaves the unsorted text. An item with other words in it stays whole, so
  such a link stands both among the links and in the text.
- No link is read on a line with an item written as prose, and items set apart by a comma are read only when every one of them
  is a contact detail, a name, a place or a link. A comma also stands inside a sentence.
- The sixth link stays in the text, and so does a second spelling of an address that is already stored.
- A line longer than 2,000 characters is left alone. It is no contact line, and reading it would cost the square of its length.

This is measured, not only argued: `ProfileLinkChangesNothingElseTests` builds contact parts of two, three and five items, in many
orders and with fifteen separators, and compares each parse with the same parse without the reader. No word may be lost and no
other field may change.

The price is what the cut could have gained. "412 58 Göteborg linkedin.com/in/testa" gives no place, as before. The town is in the
unsorted text.

### 5. The personnummer guard

- The reader and the guard on every write ask the same question, `ProfileLinkScan`, so they cannot disagree. It reads the link as
  written and decoded until nothing changes.
- The check is wide on purpose. In the reader a refusal loses nothing: the text stays where the import put it before there was a
  field, and is scanned there like the rest of the CV.
- The number and the length of the links are settled by the commands' validators, before the guard reads them.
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
- **A link that is not read stays where the import put it before.** That is among the unsorted text, or, above the last contact
  detail, dropped and counted.
- **Known and accepted, left unread:**
  - An address behind a word (a hyperlink on "LinkedIn"). Only text that is seen is read.
  - A user name that can be a word: no digit, hyphen or underscore, or a hyphen and a capital letter. A user name without a
    colon ("LinkedIn testa-testsson"), or below a line that only says "LinkedIn".
  - A link with other text between it and the own line, such as a title, a summary, "Göteborg, Sverige" or a second e-mail
    address of the user's own, and a link in the same item as a name.
  - An address other than "linkedin.com/in/…", without a label or with only a word such as "webbplats" and no colon, right below
    a title or any other text that is not whole contact details. The user's own contact row can be such a text: two details with
    a label each and only spaces between them, a slash between them, an icon in front, or the name beside the e-mail address.
  - A link with a line of small letters or a number below it, which may be its second half, and an address that ends in a slash
    above any word that is no contact detail ("Telefon" without a colon). A LinkedIn page of a person is read there.
  - The links on a row that ends in a caption with a colon ("… | GitHub:"): the row counts as prose. And a link after a contact
    detail with a hyphen glued to it ("testa@example.se- linkedin.com/in/testa").
  - An address with an ending that is not listed, such as a short link ("https://lnkd.in/…"), or, without "http" and "www", one
    of the longer list ("Portfolio: testatestsson.vercel.app").
  - An address with a bracket or a full stop right after it. A note in brackets of its own is read past when it is
    one of the known labels or captions: LinkedIn's PDF writes "www.linkedin.com/in/testa (LinkedIn)".
- **Known and accepted, read although it may not be the user's link:**
  - An employer's site beside the contact details.
  - The addresses right under a line that only says "PORTFOLIO", "LÄNKAR", "WEBB" or "GITHUB". Such a line names a contact
    detail as often as it opens a list of works, so a web designer's client sites are read as links.
  - A product written like an address on the own line or alone on a line joined to it: "Socket.io", "Monday.com".
  - "GitHub: open-source", which is written as a user name is.
  - Any page at a service that keeps a person's page right under its host: "github.com/orgs/exempelbolaget".
  - A word or a bare address written right after an address and a slash becomes part of the address: "www.example.se/Göteborg".
    So does the first part of some phone numbers ("www.example.se/+46-70 000 00 00", "www.example.se/070 - 012 34 56"), and a
    page at a listed service that is glued on in another way ("github.com/testa/se.linkedin.com/in/…", or two addresses with
    nothing between them).
  - Half an address, when the cut happens to leave a listed ending or stands right below something whole: "testa.me" over
    "dicin.se" for "testa.medicin.se". The same goes for a user name cut right before a capital letter ("github.com/Testa" over
    "Testsson"), and for an address cut after its slash when the next line is a word the import knows as a heading ("projekt").
  - A referee's link, when the referee's e-mail address is the only one in the CV and stands under a contact heading. The import
    takes that address as the CV's own, as it did before, and the link follows it.

  The way out is to upload the CV again.
- A CV that is already saved gets its links by a new upload.

## Rejected

- **A label and a value as two fields.** Nothing needs them apart, and one text is what the user wrote.
- **Completing a user name to an address.** The user did not write it.
- **Links from the whole CV.** They would take an employer's or a project's site as the user's own.
- **Taking the link out first.** Section 4 says what it cost.
- **The words in `cv-parsing-lexicon`.** Only the reader asks for them, so they have a file of their own, as the wrap join's
  words have.
- **A remark when a link is missing.** A link is optional.
