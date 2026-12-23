---
paths:
  - "src/**/Matching/**"
  - "src/**/Resumes/**"
  - "src/**/KnowledgeBank/**"
  - "src/**/TextAnalysis/**"
  - "src/**/Taxonomy/**"
  - "tests/**/Matching/**"
  - "tests/**/Resumes/**"
  - "tests/**/KnowledgeBank/**"
---

# CV and matching engines (§5, ADR 0071)

The engines are deterministic. The privacy policy promises it.

- No LLM or AI inference call, no provider abstraction for one.
- **Data, not code:** thresholds, cliché lists and action verbs are versioned data files,
  never inline C# strings.
- **Every CV verdict cites the text it rests on.** A criterion that cannot be judged with
  precision says "Ej bedömt", and is never reported as a pass or a fail.
- **A CV never changes silently.** Show the diff and wait for the user's approval.
- Never write prose or a qualification the user did not write. Diagnose and structure only.
- **The personnummer guard comes first.** A personnummer is never logged and never shown
  without being flagged. An organisation number of a sole trader is a personnummer.
- A match score is never a bare number: matched and missing keywords are shown.
- An occupation code (SSYK) is a suggestion until the user confirms it (ADR 0040).
- `*.dic`, `*.aff` and the stop-word files are unmodified third-party bytes pinned by a
  hash. Do not reformat them or change their line endings.
