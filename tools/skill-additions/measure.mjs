// Skill additions: in how many live ads does each of our own skill words stand as written (#2368, ADR 0213)?
//
// Off-build, manually run. It reads JobTech's public snapshot of every published ad and prints counts, so that
// the `measured` numbers of `src/Jobbliggaren.Infrastructure/Taxonomy/skill-additions.v30.json` can be filled in
// by hand. It writes nothing to disk: an ad holds the names and contact details of recruiters.
//
// Run: node tools/skill-additions/measure.mjs --self-test
//      node tools/skill-additions/measure.mjs [--windows <n>] [--additions <file>]
//        [--try "<text>" [--capital-only] [--not-before <word>] [--for <conceptId>]] ...
// Requires: Node 18+ (built-in fetch). No npm dependency. README.md beside it says how to use the numbers.

import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, resolve } from 'node:path';

const SNAPSHOT_URL = 'https://jobstream.api.jobtechdev.se/v2/snapshot';
const WORDS_EACH_SIDE = 4;

const here = dirname(fileURLToPath(import.meta.url));
const read = (path) => JSON.parse(readFileSync(path, 'utf8'));

// ---- The rule (defined by stands-as-written.cases.json; the product's copy is WrittenSurface.cs) ----

// White space other than a line break, as .NET's char.IsWhiteSpace has it.
const BLANK = '[\\t\\v\\f \\u0085\\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000]';
const blank = new RegExp(BLANK);
const isBlank = (c) => c !== undefined && blank.test(c);
const isWordChar = (c) => c !== undefined && /[\p{L}\p{Nd}]/u.test(c);

const patterns = new Map();
/** Finds the surface's characters, ignoring case, with any run of blanks where the surface has one. */
function patternOf(surface) {
  if (!patterns.has(surface)) {
    const parts = surface.split(/\s+/).map((part) => part.replace(/[.*+?^${}()|[\]\\/]/g, '\\$&'));
    patterns.set(surface, new RegExp(parts.join(`${BLANK}+`), 'gi'));
  }
  return patterns.get(surface);
}

function wordAfter(text, end) {
  let from = end;
  while (isBlank(text[from]) || text[from] === '-') from++;
  let to = from;
  while (isWordChar(text[to])) to++;
  return text.slice(from, to);
}

/** The first place where the surface stands as written, as [start, end], or null. */
function firstStanding({ text: surface, capitalOnly, notBefore = [] }, text) {
  const letter = [...surface].findIndex((c) => /\p{L}/u.test(c));
  const pattern = patternOf(surface);
  pattern.lastIndex = 0;
  for (let match = pattern.exec(text); match; match = pattern.exec(text)) {
    const start = match.index;
    const end = start + match[0].length;
    pattern.lastIndex = start + 1; // an occurrence that fails must not hide one that overlaps it
    if (isWordChar(text[start - 1]) || isWordChar(text[end])) continue;
    if (capitalOnly && !/\p{Lu}/u.test(text[start + letter])) continue;
    const next = wordAfter(text, end).toUpperCase();
    if (next && notBefore.some((w) => w.toUpperCase() === next)) continue;
    return [start, end];
  }
  return null;
}

function selfTest() {
  const { cases } = read(resolve(here, 'stands-as-written.cases.json'));
  const missed = cases.filter((c) => (firstStanding(c.surface, c.text) !== null) !== c.stands);
  for (const c of missed) {
    console.error(`Missed: ${JSON.stringify(c.surface)} in ${JSON.stringify(c.text)} should give ${c.stands}`);
  }
  console.log(`total: ${cases.length}, failed: ${missed.length}`);
  return cases.length > 0 && missed.length === 0;
}

// ---- The arguments ----

function parseArguments(args) {
  const options = { selfTest: false, windows: 0, additions: undefined, candidates: [] };
  const queue = [...args];
  const value = (flag) => {
    const next = queue.shift();
    if (next === undefined) throw new Error(`${flag} needs a value.`);
    return next;
  };
  const candidate = (flag) => {
    if (options.candidates.length === 0) throw new Error(`${flag} belongs after a --try.`);
    return options.candidates.at(-1);
  };
  while (queue.length > 0) {
    const flag = queue.shift();
    if (flag === '--self-test') options.selfTest = true;
    else if (flag === '--windows') options.windows = Number(value(flag));
    else if (flag === '--additions') options.additions = resolve(value(flag));
    else if (flag === '--try') options.candidates.push({ text: value(flag).trim(), capitalOnly: false, notBefore: [] });
    else if (flag === '--capital-only') candidate(flag).capitalOnly = true;
    else if (flag === '--not-before') candidate(flag).notBefore.push(value(flag));
    else if (flag === '--for') candidate(flag).conceptId = value(flag);
    else throw new Error(`Unknown argument: ${flag}`);
  }
  if (!Number.isInteger(options.windows) || options.windows < 0) throw new Error('--windows needs a whole number.');
  if (options.candidates.some((c) => c.text === '')) throw new Error('--try needs a text.');
  return options;
}

/** The surfaces of the additions file. Without the file there are only the candidates. */
function shippedSurfaces(path) {
  const file = path ?? resolve(here, '../../src/Jobbliggaren.Infrastructure/Taxonomy/skill-additions.v30.json');
  if (!path && !existsSync(file)) return [];
  const additions = read(file);
  return ['synonyms', 'adopted', 'own'].flatMap((list) =>
    additions[list].flatMap((entry) => entry.surfaces.map((s) => ({ ...s, list, conceptId: entry.conceptId }))),
  );
}

// ---- The ads ----

/** Each object of a JSON array, parsed one at a time. The structural characters are single bytes in UTF-8. */
async function* objectsOf(body) {
  const [QUOTE, BACKSLASH, OPEN, CLOSE, ARRAY_END] = Buffer.from('"\\{}]');
  let kept = []; // the parts of the current object that earlier chunks held
  let depth = 0;
  let inString = false;
  let escaped = false;
  let ended = false;
  for await (const part of body) {
    const chunk = Buffer.from(part.buffer, part.byteOffset, part.byteLength);
    let from = 0;
    for (let i = 0; i < chunk.length; i++) {
      const byte = chunk[i];
      if (inString) {
        if (escaped) escaped = false;
        else if (byte === BACKSLASH) escaped = true;
        else if (byte === QUOTE) inString = false;
      } else if (byte === QUOTE) {
        inString = true;
      } else if (byte === OPEN) {
        if (depth++ === 0) from = i;
      } else if (byte === CLOSE) {
        if (--depth === 0) {
          kept.push(chunk.subarray(from, i + 1));
          yield JSON.parse(Buffer.concat(kept).toString('utf8'));
          kept = [];
        }
      } else if (byte === ARRAY_END && depth === 0) {
        ended = true;
      }
    }
    if (depth > 0) kept.push(Buffer.from(chunk.subarray(from)));
  }
  // The endpoint sometimes closes the connection early. Half the ads would give numbers that look right.
  if (!ended) throw new Error('The snapshot ended before its array was closed. Run again.');
}

/** The text the ad side of the matching reads, or null for an ad the product does not store. */
function textOf(ad) {
  const headline = ad.headline?.trim();
  const description = ad.description?.text?.trim();
  return ad.removed === true || !headline || !description ? null : `${headline}\n${description}`;
}

// An address, or a word with two digits or more: a phone number is often written in groups of two or three.
const hide = (word) =>
  /@|\(at\)|:\/\/|www\./i.test(word) || (word.match(/\d/g) ?? []).length >= 2 ? '[...]' : word;

function windowOf(text, [start, end]) {
  const words = (s) => s.split(/\s+/).filter(Boolean);
  // The rest of a word that the hit is a part of ("C#/" in "C#/.NET") belongs to the hit.
  const before = /\S*$/.exec(text.slice(0, start))[0];
  const after = /^\S*/.exec(text.slice(end))[0];
  return [
    ...words(text.slice(0, start - before.length)).slice(-WORDS_EACH_SIDE).map(hide),
    `>${words(before + text.slice(start, end) + after).map(hide).join(' ')}<`,
    ...words(text.slice(end + after.length)).slice(0, WORDS_EACH_SIDE).map(hide),
  ].join(' ');
}

async function measure({ windows, additions, candidates }) {
  const shipped = shippedSurfaces(additions);
  for (const { conceptId } of candidates) {
    if (conceptId && !shipped.some((s) => s.conceptId === conceptId)) {
      throw new Error(`--for ${conceptId}: the additions file has no such concept.`);
    }
  }
  const surfaces = [...shipped, ...candidates].map((s) => ({ ...s, ads: 0, newAds: 0, newForConcept: 0, sample: [] }));
  if (surfaces.length === 0) throw new Error('Nothing to measure: there is no additions file and no --try.');

  const response = await fetch(SNAPSHOT_URL, { headers: { accept: 'application/json' } });
  if (!response.ok) throw new Error(`The snapshot answered ${response.status}.`);

  let ads = 0;
  let leftOut = 0;
  for await (const ad of objectsOf(response.body)) {
    const text = textOf(ad);
    if (text === null) {
      leftOut++;
      continue;
    }
    ads++;
    let found = false;
    const foundConcepts = new Set();
    for (const surface of surfaces) {
      const hit = firstStanding(surface, text);
      if (!hit) continue;
      surface.ads++;
      if (surface.list) {
        found = true;
        foundConcepts.add(surface.conceptId);
      } else {
        if (!found) surface.newAds++;
        if (surface.conceptId && !foundConcepts.has(surface.conceptId)) surface.newForConcept++;
      }
      // Reservoir sampling: every hit has the same chance to be shown.
      if (surface.sample.length < windows) {
        surface.sample.push(windowOf(text, hit));
      } else if (windows > 0) {
        const place = Math.floor(Math.random() * surface.ads);
        if (place < windows) surface.sample[place] = windowOf(text, hit);
      }
    }
  }

  console.log(`${ads} ads read (${leftOut} without a headline or a description left out).`);
  for (const s of surfaces) {
    const flags = [s.capitalOnly && 'capitalOnly', s.notBefore?.length > 0 && `notBefore ${s.notBefore.join(', ')}`];
    const name = [s.text, ...flags.filter(Boolean)].join(' | ');
    const added = s.list ? '' : `, ${s.newAds} new ads`;
    const addedForConcept = !s.list && s.conceptId ? `, ${s.newForConcept} new for ${s.conceptId}` : '';
    console.log(`${s.list ?? 'try'}: ${name}: ${s.ads} ads${added}${addedForConcept}`);
    for (const line of s.sample) console.log(`    ${line}`);
  }
}

const options = parseArguments(process.argv.slice(2));
if (options.selfTest) process.exitCode = selfTest() ? 0 : 1;
else await measure(options);
