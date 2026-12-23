// Run: node --test scripts/follow-pr.test.mjs
// `gh` is replaced by a fake: no test reaches GitHub, and no test waits.

import assert from 'node:assert/strict';
import { test } from 'node:test';
import { follow, parse } from './follow-pr.mjs';

const OPEN = {
  state: 'OPEN',
  isDraft: false,
  mergeStateStatus: 'BLOCKED',
  labels: [{ name: 'automerge' }, { name: 'agents-done' }],
  statusCheckRollup: [{ name: 'ci', conclusion: '' }],
};
const MERGED = { ...OPEN, state: 'MERGED', mergeStateStatus: 'UNKNOWN', mergeCommit: { oid: 'abc' } };
const RUN_URL = 'https://github.com/klasolsson81/jobbliggaren/actions/runs/51\n';
const RUNNING = { status: 'in_progress', conclusion: '', headSha: 'def' };
const PUBLISHED = { status: 'completed', conclusion: 'success', headSha: 'def' };
const unreachable = new Error('failed to parse jq expression');

// Each list is what the reads of that kind find, in order; the last one repeats. An Error is thrown.
async function followed({ prs, runs = [PUBLISHED], started = [RUN_URL], ...options }) {
  const calls = [];
  const lines = [];
  const next = (list) => {
    const found = list.length > 1 ? list.shift() : list[0];
    if (found instanceof Error) throw found;
    return typeof found === 'string' ? found : JSON.stringify(found);
  };
  const lists = { 'pr view': [...prs], 'run view': [...runs], 'workflow run': [...started] };
  const gh = (args) => {
    const kind = args.slice(0, 2).join(' ');
    calls.push(kind);
    return next(lists[kind]);
  };
  const code = await follow(7, { gh, sleep: async () => {}, log: (line) => lines.push(line), ...options });
  return { code, calls, last: lines.at(-1) };
}

test('a merge starts the release build and waits for it', async () => {
  const { code, calls, last } = await followed({ prs: [OPEN, MERGED], runs: [RUNNING, PUBLISHED] });
  assert.equal(code, 0);
  assert.deepEqual(calls, ['pr view', 'pr view', 'workflow run', 'run view', 'run view']);
  assert.match(last, /release def is published/);
});

test('--merge-only starts no build', async () => {
  const { code, calls } = await followed({ prs: [MERGED], mergeOnly: true });
  assert.equal(code, 0);
  assert.deepEqual(calls, ['pr view']);
});

test('a read that never works ends the wait after three tries and gives the reason', async () => {
  const { code, calls, last } = await followed({ prs: [unreachable] });
  assert.equal(code, 3);
  assert.equal(calls.length, 3);
  assert.match(last, /STOPPED: gh pr view failed 3 times: failed to parse jq expression/);
});

test('two failed reads in a row are survived, and the count starts over', async () => {
  const { code } = await followed({
    prs: [unreachable, unreachable, OPEN, unreachable, unreachable, MERGED], mergeOnly: true,
  });
  assert.equal(code, 0);
});

test('a build that cannot be started is said, not waited for', async () => {
  const { code, last } = await followed({ prs: [MERGED], started: [unreachable] });
  assert.equal(code, 3);
  assert.match(last, /gh workflow run failed 3 times/);
});

test('a started build without a run id is said', async () => {
  const { code, last } = await followed({ prs: [MERGED], started: ['\n'] });
  assert.equal(code, 1);
  assert.match(last, /did not name the run/);
});

test('a failed release build is said', async () => {
  const { code, last } = await followed({ prs: [MERGED], runs: [{ ...PUBLISHED, conclusion: 'failure' }] });
  assert.equal(code, 1);
  assert.match(last, /run 51 ended with failure/);
});

for (const [name, change, said] of [
  ['closed', { state: 'CLOSED' }, /closed without a merge/],
  ['a draft', { isDraft: true }, /is a draft/],
  ['in conflict', { mergeStateStatus: 'DIRTY' }, /conflict with main/],
  ['behind main', { mergeStateStatus: 'BEHIND' }, /behind main/],
  ['without agents-done', { labels: [{ name: 'automerge' }] }, /lacks agents-done$/],
  ['without both labels', { labels: [] }, /lacks automerge and agents-done/],
  ['red in ci', { statusCheckRollup: [{ name: 'ci', conclusion: 'FAILURE' }] }, /red ci \(FAILURE\)/],
]) {
  test(`a PR that is ${name} stops the wait and starts no build`, async () => {
    const { code, calls, last } = await followed({ prs: [OPEN, { ...OPEN, ...change }] });
    assert.equal(code, 1);
    assert.deepEqual(calls, ['pr view', 'pr view']);
    assert.match(last, said);
  });
}

test('a check beside ci may be red: only ci is required', async () => {
  const red = { ...OPEN, statusCheckRollup: [{ name: 'e2e', conclusion: 'FAILURE' }, { name: 'ci', conclusion: 'SUCCESS' }] };
  assert.equal((await followed({ prs: [red, MERGED], mergeOnly: true })).code, 0);
});

for (const mergeStateStatus of ['CLEAN', 'UNSTABLE', 'BLOCKED']) {
  test(`a PR with a green ci that stays open is said (${mergeStateStatus})`, async () => {
    const green = { ...OPEN, mergeStateStatus, statusCheckRollup: [{ name: 'ci', conclusion: 'SUCCESS' }] };
    const { code, calls, last } = await followed({ prs: [green] });
    assert.equal(code, 1);
    assert.equal(calls.length, 15);
    assert.match(last, new RegExp(`does not merge \\(${mergeStateStatus}\\)`));
  });
}

test('a cancelled release run is started again, but not for ever', async () => {
  const cancelled = { ...PUBLISHED, conclusion: 'cancelled' };
  const again = await followed({ prs: [MERGED], runs: [cancelled, PUBLISHED] });
  assert.equal(again.code, 0);
  assert.equal(again.calls.filter((call) => call === 'workflow run').length, 2);
  const never = await followed({ prs: [MERGED], runs: [cancelled] });
  assert.equal(never.code, 1);
  assert.match(never.last, /cancelled 3 times/);
});

test('waiting has an end, for the PR and for the build', async () => {
  assert.equal((await followed({ prs: [OPEN] })).code, 4);
  assert.equal((await followed({ prs: [MERGED], runs: [RUNNING] })).code, 4);
});

test('only a PR number and --merge-only are accepted', () => {
  assert.deepEqual(parse(['#7']), { number: 7, mergeOnly: false });
  assert.deepEqual(parse(['7', '--merge-only']), { number: 7, mergeOnly: true });
  for (const argv of [[], ['x'], ['0'], ['7', '8'], ['7', '--merge']]) assert.equal(parse(argv), undefined);
});
