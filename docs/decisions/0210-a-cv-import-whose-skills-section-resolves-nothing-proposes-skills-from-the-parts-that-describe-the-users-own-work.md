# ADR 0210 — A CV import whose Skills section resolves nothing proposes skills from the parts that describe the user's own work

**Date:** 2026-12-24
**Status:** Accepted
**Deciders:** Klas Olsson (start, 2026-12-24; K3 (A), 2026-12-06) · `senior-cto-advisor` (the shape) ·
`security-auditor` (L3-1 to L3-8, the limits on what is read and stored)
**Amends:** ADR 0079 (where skill proposals come from, and what `skill_proposals` is called) · ADR 0197 (how a replay
line is read, by its Amendment 2026-12-24 (ADR 0210))

## Context

Skill proposals came from one place: the Skills section the segmenter recognised. 37 of 86 imports in November 2026 got
none, because the section had an unlisted heading, was missing, or held nothing the taxonomy knows. The skills were often
in the text about the jobs.

Proposals are computed once, at import, and shown as chosen chips that the user can remove. Noise therefore ends up in
the user's set by default, so the reserve may read little and must be precise.

## Decision

1. **When.** Only when the declared Skills section gives nothing that may be proposed. A list that gives at least one
   proposal is never diluted. The question is asked after the never-proposed filter, so a list that resolves only
   never-proposed concepts counts as one that resolves nothing: the user gets the reserve's proposals, and none of the
   blocked ones.
2. **What is read** is an allow-list on the lexicon's key, never on the heading as written:

   | Part of the CV | Read | Not read |
   |---|---|---|
   | Experience | title, description | employer, period |
   | Education | degree | school, period |
   | Free sections | `projekt`, `uppdrag`, `kurser`, `certifikat`, `legitimation`, `korkort` | `referenser`, `intressen`, `ideellt`, `ovrigt`, `utmarkelser`, `publikationer` |
   | The rest | nothing | preamble, contact, profile, languages, raw text |

   A section whose key cannot be decided is refused, and so is every new key: a test lists every key in the lexicon and
   fails until the new one is judged. Reading a field stops at a line that opens a refused free section ("Intressen: ...",
   "Intressen (urval)").
3. **How it is read.** One item within one line is one unit, split by the import's own `InlineSeparators` and looked up in
   the same taxonomy index as the declared skills. Nothing is matched across items, lines or fields.
4. **Noise.** Words shaped like an e-mail or web address are dropped first, unless the word is itself a label ("ASP.NET").
   A label with a one-character lexeme counts only when the item is that label as written, because "C", "C#" and "C++" are
   one lexeme. A single character counts for nothing: "C" is a driving-licence class.
   Inside a longer item, a label of one lexeme counts only where it stands as written, the first letter's case aside:
   "bakade" is not "Bakelser" and "vila" is not "ViLA". For a label of at most three letters that case counts too, and
   a capital that opens a sentence is no evidence ("Såg till att ..."). A label of several lexemes is matched by stems.
5. **Special categories (Art. 9).** What a CV says about faith, politics, health or union membership stands mostly in the
   parts that are not read. K3 (A) covers the rest: a concept in `INeverProposedSkillConcepts` is never proposed, and the
   filter is applied to the declared and the reserve proposals together, in the last step before they become proposals.
6. **What is stored** is the concept id and the taxonomy's label, as before. No text from the CV, no heading or section name,
   and no note that a proposal came from the reserve. Nothing about it is logged. Older text calls `skill_proposals`
   "non-PII". That is wrong: it is personal data about the account holder that holds no CV text.

There is no new column, no migration and no AI. Imports made before the release keep the proposals they got.

## Consequences

- A CV with its skills in the job text, or under an unlisted heading after the last job, now gives proposals.
- Cost is linear in the text read. Measured on 2026-12-24, median of five runs on a development machine: 107,000, 214,000,
  429,000 and 858,000 characters took 45, 48, 98 and 203 ms. The slowest of six hostile forms took 408 ms at 857,000. The
  extractor stops at 1,000,000 characters. A test counts the characters analysed and requires twice the text to be exactly
  twice the work.
- **Still nothing:** skills under an unlisted heading after the education, and a sentence of more than 100 characters
  under "Kompetenser". The segmenter files both under a typed heading, which has no key and is refused.
- "Utveckling i C#" gives no C#, by point 4.
- **Refused text can still be read** when the segmenter files it inside a job: under a heading nobody has listed
  ("Fritid"), or on a line such as "Om mig: ..." that it does not take for a heading. The mechanism is the one that finds
  skills under an unlisted heading. K3 (A) still applies, and security-auditor judged the rest acceptable on 2026-12-24.
- **Noise on ordinary CVs**, measured on 2026-12-24 over 17 invented CVs without a skills section, in chips as the user
  sees them. "Wrong" is the author's judgement: wrong or meaningless for that person.

  | Set | Chips by stems alone | of them wrong | Chips with the rule in point 4 | of them wrong |
  |---|---|---|---|---|
  | Nine CVs, used to choose the rule | 36 | 14 | 21 | 1 |
  | Eight other CVs, not used to choose it | 25 | 10 | 17 | 3 |

  No CV got more than five chips, one with six jobs included. The rule cost three proposals that were right.
- **No cap.** Nothing limits the number of proposals, and the measured numbers gave no reason to.
- **Noise that remains:** a label that is an ordinary word is proposed where that word stands ("Verktyg", "hår"), and so
  is an acronym when the word is a whole item ("lek, vila, måltider" gives ViLA). A job text that names a language can
  propose it. The user removes them.

## Alternatives considered

- **Read the whole CV text.** It would read references, interests and contact details, and match across lines.
- **Refuse a list of sections instead of allowing one.** A new section would be read before anyone had judged it.
- **Reuse the keyword extractor for ads.** It weighs an ad's text and has another purpose; tuning it for CVs would change
  matching.
- **Always add the job text to the declared skills.** It would put noise in the lists that already work.
