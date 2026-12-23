#!/usr/bin/env node
// Follows a PR to merge, then builds the release and waits for it. Run it in the background when
// both labels are set: a merge wakes no session, and nothing builds the images by itself.
//
//   node scripts/follow-pr.mjs <pr>                 merge, then release-images
//   node scripts/follow-pr.mjs <pr> --merge-only    stop at the merge
//
// It ends when there is something to do, never silently:
//   0  merged, and the release is published
//   1  the PR or the release build needs work; the line says what
//   2  wrong usage
//   3  GitHub could not be read, three times in a row
//   4  nothing happened within the time limit

import { execFileSync } from 'node:child_process';
import { pathToFileURL } from 'node:url';

const REPO = 'klasolsson81/jobbliggaren';
const LABELS = ['automerge', 'agents-done'];
const EVERY_MS = 20_000;
const MAX_FAILED_READS = 3;
const MERGE_READS = 270; // 90 minutes
const RELEASE_READS = 180; // 60 minutes
// Green `ci` with both labels, and still open. The merge state is not asked: an observe-only check
// makes it UNSTABLE, and an open review thread makes it BLOCKED.
const MAX_READY_READS = 15;
// GitHub cancels a waiting release run when a newer one is queued.
const MAX_BUILDS = 3;
const USAGE = 'usage: follow-pr.mjs <pr> [--merge-only]';

// An argument array and no shell, so nothing here depends on quoting.
function runGh(args) {
  return execFileSync('gh', args, { encoding: 'utf8', timeout: 30_000, stdio: ['ignore', 'pipe', 'pipe'] });
}

const sleepMs = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

class Stop extends Error {
  constructor(code, message) {
    super(message);
    this.code = code;
  }
}

function reason(error) {
  const text = String(error.stderr || error.message || error);
  return text.split('\n').find((line) => line.trim())?.trim().slice(0, 200) ?? 'unknown error';
}

const ciOf = (pr) => pr.statusCheckRollup.find(({ name }) => name === 'ci')?.conclusion;

// What stops the PR from merging by itself, or undefined while waiting is right.
export function blockedBy(pr) {
  if (pr.state === 'CLOSED') return 'is closed without a merge';
  if (pr.isDraft) return 'is a draft';
  if (pr.mergeStateStatus === 'DIRTY') return 'has a conflict with main: resolve it on the branch and push';
  if (pr.mergeStateStatus === 'BEHIND') return 'is behind main: gh pr update-branch, without --rebase';
  const missing = LABELS.filter((label) => !pr.labels.some(({ name }) => name === label));
  if (missing.length > 0) return `lacks ${missing.join(' and ')}`;
  const ci = ciOf(pr);
  if (ci && ci !== 'SUCCESS') return `has a red ci (${ci}): gh pr checks`;
  return undefined;
}

export async function follow(number, { mergeOnly = false, gh = runGh, sleep = sleepMs, log = console.log } = {}) {
  // Every GitHub call goes through here, so a call that cannot work ends the wait and says why.
  async function call(args) {
    for (let failures = 1; ; failures++) {
      try {
        return gh([...args, '--repo', REPO]);
      } catch (error) {
        if (failures === MAX_FAILED_READS) {
          throw new Stop(3, `gh ${args.slice(0, 2).join(' ')} failed ${failures} times: ${reason(error)}`);
        }
        await sleep(EVERY_MS);
      }
    }
  }

  async function merged() {
    let ready = 0;
    for (let read = 1; read <= MERGE_READS; read++) {
      const pr = JSON.parse(await call([
        'pr', 'view', String(number), '--json', 'state,isDraft,mergeStateStatus,labels,statusCheckRollup,mergeCommit',
      ]));
      if (pr.state === 'MERGED') return pr.mergeCommit.oid;
      const blocked = blockedBy(pr);
      if (blocked) throw new Stop(1, `PR ${number} ${blocked}`);
      ready = ciOf(pr) === 'SUCCESS' ? ready + 1 : 0;
      if (ready === MAX_READY_READS) {
        throw new Stop(1, `PR ${number} has a green ci and both labels but does not merge (${pr.mergeStateStatus}): `
          + 'look for an open review thread, then read the arm job in label-automerge');
      }
      if (read === 1) log(`PR ${number} is open (${pr.mergeStateStatus}), waiting for the merge`);
      await sleep(EVERY_MS);
    }
    throw new Stop(4, `PR ${number} has not merged within the time limit`);
  }

  async function released() {
    for (let build = 1; build <= MAX_BUILDS; build++) {
      const commit = await built();
      if (commit) return commit;
      log('that run was cancelled, most likely by a newer one: starting again');
    }
    throw new Stop(1, `release-images was cancelled ${MAX_BUILDS} times: gh run list --workflow release-images.yml`);
  }

  // The commit the run published, or undefined when the run was cancelled.
  async function built() {
    const started = await call(['workflow', 'run', 'release-images.yml', '--ref', 'main']);
    const id = /\/actions\/runs\/(\d+)/.exec(started)?.[1];
    if (!id) throw new Stop(1, 'release-images was started, but gh did not name the run: gh run list --workflow release-images.yml');
    log(`release-images run ${id} started`);
    for (let read = 1; read <= RELEASE_READS; read++) {
      const run = JSON.parse(await call(['run', 'view', id, '--json', 'status,conclusion,headSha']));
      if (run.status === 'completed') {
        if (run.conclusion === 'cancelled') return undefined;
        if (run.conclusion !== 'success') throw new Stop(1, `release-images run ${id} ended with ${run.conclusion}`);
        return run.headSha;
      }
      await sleep(EVERY_MS);
    }
    throw new Stop(4, `release-images run ${id} has not finished within the time limit`);
  }

  try {
    const commit = await merged();
    log(`PR ${number} merged as ${commit}`);
    if (mergeOnly) return 0;
    log(`release ${await released()} is published; the box applies it within the hour, verify it there`);
    return 0;
  } catch (error) {
    if (!(error instanceof Stop)) throw error;
    log(`STOPPED: ${error.message}`);
    return error.code;
  }
}

export function parse(argv) {
  const flags = argv.filter((arg) => arg.startsWith('--'));
  const [raw, ...rest] = argv.filter((arg) => !arg.startsWith('--'));
  const number = Number(String(raw ?? '').replace(/^#/, ''));
  if (!Number.isInteger(number) || number <= 0 || rest.length > 0 || flags.some((flag) => flag !== '--merge-only')) {
    return undefined;
  }
  return { number, mergeOnly: flags.length > 0 };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const given = parse(process.argv.slice(2));
  if (!given) console.log(USAGE);
  process.exitCode = given ? await follow(given.number, given) : 2;
}
