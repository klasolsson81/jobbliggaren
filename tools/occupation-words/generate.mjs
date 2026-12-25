// Occupation words: the job titles and alternative names JobTech files under its occupation-names
// (#2365, #2213, ADR 0180 Amendment 2026-12-24).
//
// Off-build, manually run generator (ADR 0043 Beslut B: no build-time fetch, no runtime hop). The JSON file
// `src/Jobbliggaren.Infrastructure/Taxonomy/occupation-words.v30.json` is the source of truth in the
// repository; this script is its auditable reproduction. README.md beside it says what a word may do.
//
// Run: node tools/occupation-words/generate.mjs
// Requires: Node 18+ (built-in fetch). No npm dependency.

import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, resolve } from 'node:path';
import { gql } from '../taxonomy-snapshot/lib.mjs';

const TAXONOMY_VERSION = '30';
const FETCHED_AT = '2026-12-24';

// A word that heads names or words in at least this many OTHER groups must be refused or accepted by hand.
const HEAD_WORD_GROUPS = 3;

const here = dirname(fileURLToPath(import.meta.url));
const infrastructure = resolve(here, '../../src/Jobbliggaren.Infrastructure');
const read = (path) => JSON.parse(readFileSync(path, 'utf8'));

const snapshot = read(resolve(infrastructure, 'Taxonomy/taxonomy-snapshot.json'));
const frozenMap = read(
  resolve(infrastructure, 'Persistence/Migrations/Resources/occupation-name-to-ssyk-level-4.v30.json'),
).mappings;
const authored = read(resolve(here, 'refused-words.v30.json'));

if (snapshot.taxonomyVersion !== TAXONOMY_VERSION || authored.taxonomyVersion !== TAXONOMY_VERSION) {
  throw new Error(`The snapshot and the refusals must both be read against taxonomy version ${TAXONOMY_VERSION}.`);
}

const clean = (s) => s.normalize('NFC').trim().replace(/\s+/g, ' ');
// The comparison the application makes (OccupationWords.KeyOf): case, spaces and hyphens do not count.
const keyOf = (s) => clean(s).toLowerCase().replace(/[\s\-\u2010\u2011\u2013]+/gu, '');
const ordinal = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

const groupLabels = new Map(
  snapshot.occupationFields.flatMap((f) => f.occupationGroups.map((g) => [g.conceptId, g.label])),
);
const snapshotNames = snapshot.occupationFields.flatMap((f) => f.occupations);
const snapshotNameIds = new Set(snapshotNames.map((o) => o.conceptId));
const mappedNames = snapshotNames.filter((o) => groupLabels.has(frozenMap[o.conceptId]));
const mappedNameKeys = new Set(mappedNames.map((o) => keyOf(o.label)));

const [names, titles] = await Promise.all([
  gql(`{ concepts(type: "occupation-name", version: "${TAXONOMY_VERSION}") { id preferred_label alternative_labels } }`),
  gql(
    `{ concepts(type: "job-title", version: "${TAXONOMY_VERSION}") { id preferred_label related(type: "occupation-name") { id } } }`,
  ),
]);

const words = new Map();
function add(label, nameIds) {
  const word = clean(label);
  const key = keyOf(word);
  if (!key || mappedNameKeys.has(key)) return; // an occupation-name of the index answers for itself
  const known = words.get(key) ?? { word, nameIds: new Set() };
  if (ordinal(word, known.word) < 0) known.word = word;
  for (const id of nameIds) {
    if (!groupLabels.has(frozenMap[id])) {
      throw new Error(`"${word}" points at ${id}, which the frozen map does not resolve to a group of the snapshot.`);
    }
    known.nameIds.add(id);
  }
  words.set(key, known);
}

for (const title of titles) {
  if (title.related.length === 0) throw new Error(`The job title "${title.preferred_label}" has no occupation-name.`);
  add(title.preferred_label, title.related.map((n) => n.id));
}
for (const name of names) {
  for (const label of name.alternative_labels ?? []) add(label, [name.id]);
  // A name of this version that our snapshot does not hold is known to the application only as a word.
  if (!snapshotNameIds.has(name.id)) add(name.preferred_label, [name.id]);
}

const groupsOf = (entry) => new Set([...entry.nameIds].map((id) => frozenMap[id]));

for (const { reason, words: refused } of authored.refused) {
  for (const word of refused) {
    const entry = words.get(keyOf(word));
    if (!entry) throw new Error(`The refused word "${word}" is not in the taxonomy.`);
    if (entry.refused) throw new Error(`The word "${word}" is refused twice.`);
    if (groupsOf(entry).size > 1) throw new Error(`"${word}" reaches several groups and is never proposed as it is.`);
    entry.refused = reason;
  }
}

// A word that is one of the alternatives of another group's name ("Musiklärare" in "Musikpedagog/Musiklärare")
// is filed under two trades by the taxonomy itself.
for (const name of mappedNames) {
  for (const alternative of clean(name.label).split('/')) {
    const entry = words.get(keyOf(alternative));
    if (!entry || entry.refused || groupsOf(entry).size > 1 || groupsOf(entry).has(frozenMap[name.conceptId])) continue;
    throw new Error(`"${entry.word}" is also an alternative of "${name.label}" in another group. Refuse it.`);
  }
}

// Which other groups each word heads an occupation in: it ends the first word of the label ("Chefsassistent" in
// "Ekonomichefsassistent"), or it stands whole at the start or the end of a label of several words.
const byLowerCase = new Map([...words.values()].map((e) => [e.word.toLowerCase(), e]));
const headedGroups = new Map();
function heads(text, group) {
  const entry = byLowerCase.get(text);
  if (!entry || text.length < 4 || groupsOf(entry).has(group)) return;
  headedGroups.set(entry, (headedGroups.get(entry) ?? new Set()).add(group));
}
for (const [label, groups] of [
  ...mappedNames.map((o) => [clean(o.label).toLowerCase(), new Set([frozenMap[o.conceptId]])]),
  ...[...words.values()].map((e) => [e.word.toLowerCase(), groupsOf(e)]),
]) {
  if (groups.size !== 1) continue;
  const [group] = groups;
  const first = label.split(/[ ,(:/]/, 1)[0];
  for (let i = 0; i < first.length; i++) heads(first.slice(i), group);
  for (let at = label.indexOf(' '); at >= 0; at = label.indexOf(' ', at + 1)) {
    heads(label.slice(0, at), group);
    heads(label.slice(at + 1), group);
  }
}

const accepted = new Set(authored.acceptedHeadWords.map((a) => keyOf(a.word)));
const undecided = [];
for (const [key, entry] of words) {
  if (groupsOf(entry).size > 1) continue;
  const others = headedGroups.get(entry)?.size ?? 0;
  if (others < HEAD_WORD_GROUPS) {
    if (accepted.has(key)) throw new Error(`The accepted head word "${entry.word}" no longer needs a decision.`);
  } else if (accepted.has(key) === Boolean(entry.refused)) {
    undecided.push(`${entry.word} (${others})`);
  }
}
for (const key of accepted) if (!words.has(key)) throw new Error(`An accepted head word is not in the taxonomy: ${key}`);
if (undecided.length > 0) {
  throw new Error(`These words head occupations in several other groups. Refuse or accept each: ${undecided.join(', ')}`);
}

const entries = [...words.values()].sort((a, b) => ordinal(a.word, b.word));
const lines = entries.map((e) =>
  JSON.stringify({
    word: e.word,
    conceptIds: [...e.nameIds].sort(ordinal),
    ...(e.refused ? { refused: e.refused } : {}),
  }),
);
const header = {
  wordsVersion: '1',
  taxonomyVersion: TAXONOMY_VERSION,
  source: 'https://taxonomy.api.jobtechdev.se (job-title, and the alternative labels of occupation-name)',
  licence: 'EPL-2.0 (Arbetsförmedlingen/JobTech)',
  fetchedAt: FETCHED_AT,
};
const head = JSON.stringify(header, null, 2).slice(0, -2);
writeFileSync(
  resolve(infrastructure, 'Taxonomy/occupation-words.v30.json'),
  `${head},\n  "words": [\n    ${lines.join(',\n    ')}\n  ]\n}\n`,
);

const single = entries.filter((e) => groupsOf(e).size === 1);
console.log(
  `${entries.length} words; ${single.length} reach one group, ${entries.length - single.length} several; ` +
    `${entries.filter((e) => e.refused).length} refused; ${single.filter((e) => !e.refused).length} left to propose.`,
);
