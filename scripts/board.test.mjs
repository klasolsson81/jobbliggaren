// Run: node --test scripts/board.test.mjs
// `gh` is replaced by a fake: no test reaches GitHub.

import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createBoard, format, run } from './board.mjs';

const PROJECT = {
  id: 'P',
  status: {
    id: 'S',
    options: ['Pågår', 'Härnäst', 'Väntar på dig', 'Senare', 'Klart'].map((name) => ({ id: `o-${name}`, name })),
  },
  text: { id: 'K' },
  size: { id: 'Z', options: ['S', 'M', 'L', 'XL'].map((name) => ({ id: `z-${name}`, name })) },
  start: { id: 'R', options: ['Sonnet Low', 'Opus High'].map((name) => ({ id: `r-${name}`, name })) },
  ultracode: { id: 'U', options: ['Nej', 'Ja'].map((name) => ({ id: `u-${name}`, name })) },
};

// `cards` is what each read of the issue finds, in order; the last one repeats.
function fake({ cards, state = 'OPEN', fail } = {}) {
  const calls = [];
  let read = 0;
  const gh = (args, input) => {
    if (args[1] === 'view') return `${state}\n`;
    if (args[0] === 'issue') {
      calls.push(args.join(' '));
      return '';
    }
    const { query, variables } = JSON.parse(input);
    const answer = (data) => JSON.stringify({ data });
    if (query.includes('projectV2(number')) return answer({ user: { projectV2: PROJECT } });
    if (query.includes('projectItems')) {
      const status = cards[Math.min(read++, cards.length - 1)];
      const nodes = status === null ? [] : [{ id: 'I', project: { id: 'P' }, status: status && { name: status } }];
      return answer({ repository: { issue: { id: 'ISSUE', state, projectItems: { nodes } } } });
    }
    if (query.includes('addProjectV2ItemById')) {
      calls.push('add item');
      return answer({});
    }
    if (query.includes('updateProjectV2ItemFieldValue')) {
      if (fail === 'move') throw new Error('rate limited');
      calls.push(`${variables.field}=${variables.value.text ?? variables.value.singleSelectOptionId}`);
      return answer({});
    }
    throw new Error(`unexpected query: ${query}`);
  };
  return { calls, board: createBoard({ gh, sleep: async () => {} }) };
}

const edit = 'issue edit 7 --repo klasolsson81/jobbliggaren --add-assignee @me --add-label wip';

test('start sets assignee, wip and Pågår together', async () => {
  const { calls, board } = fake({ cards: ['Härnäst'] });
  assert.equal((await run(['start', '#7'], board)).out, '#7 is in Pågår, assigned, with wip');
  assert.deepEqual(calls, [edit, 'S=o-Pågår']);
});

test('start adds a missing card and waits for the added-item workflow before it moves it', async () => {
  const { calls, board } = fake({ cards: [null, undefined, 'Senare'] });
  await run(['start', '7'], board);
  assert.deepEqual(calls, [edit, 'add item', 'S=o-Pågår']);
});

test('start leaves a closed issue alone', async () => {
  const { calls, board } = fake({ cards: ['Klart'], state: 'CLOSED' });
  assert.match((await run(['start', '7'], board)).out, /closed/);
  assert.deepEqual(calls, []);
});

test('start says so when the label is set but the card did not move', async () => {
  const { board } = fake({ cards: ['Härnäst'], fail: 'move' });
  const result = await run(['start', '7'], board);
  assert.equal(result.code, 0);
  assert.match(result.out, /has assignee and wip, but the card did not move: rate limited/);
});

test('start claims the issue even when the project cannot be read', async () => {
  const calls = [];
  const board = createBoard({
    gh: (args) => {
      if (args[0] === 'api') throw new Error('missing the project scope');
      calls.push(args.slice(0, 2).join(' '));
      return 'OPEN';
    },
  });
  const result = await run(['start', '7'], board);
  assert.deepEqual(calls, ['issue view', 'issue edit']);
  assert.match(result.out, /has assignee and wip, but the card did not move/);
});

test('wait adds no card for a closed issue', async () => {
  const { calls, board } = fake({ cards: [null], state: 'CLOSED' });
  assert.match((await run(['wait', '7'], board)).out, /closed/);
  assert.deepEqual(calls, []);
});

test('a failed issue read does not tell the session to carry on', async () => {
  const board = createBoard({
    gh: () => {
      throw new Error('Could not resolve to an issue');
    },
  });
  assert.match((await run(['brief', '7'], board)).out, /could not read issue #7/);
});

test('wait moves the card and keeps wip', async () => {
  const { calls, board } = fake({ cards: ['Pågår'] });
  await run(['wait', '7'], board);
  assert.deepEqual(calls, ['S=o-Väntar på dig']);
});

test('add writes the fields and never moves a card that has a column', async () => {
  const { calls, board } = fake({ cards: ['Härnäst'] });
  assert.match((await run(['add', '7', ' En kort text. ', 'L', 'Opus High', 'ultracode'], board)).out, /Härnäst/);
  assert.deepEqual(calls, ['K=En kort text.', 'Z=z-L', 'R=r-Opus High', 'U=u-Ja']);
});

test('add puts a card with no column in Senare', async () => {
  const { calls, board } = fake({ cards: [null, undefined] });
  await run(['add', '7', 'En kort text.', 'S', 'Sonnet Low'], board);
  assert.deepEqual(calls,
    ['add item', 'K=En kort text.', 'S=o-Senare', 'Z=z-S', 'R=r-Sonnet Low', 'U=u-Nej']);
});

test('add says which value the project does not have', async () => {
  const { board } = fake({ cards: ['Senare'] });
  assert.match((await run(['add', '7', 'x', 'S', 'Opus XHigh'], board)).out, /no start "Opus XHigh"/);
});

test('bad arguments are refused before GitHub is asked', async () => {
  const board = {};
  for (const argv of [[], ['start'], ['start', 'abc'], ['add', '7'], ['add', '7', 'x'],
    ['add', '7', 'x', 'XXL', 'Opus High'], ['add', '7', 'x', 'S', 'Opus'],
    ['add', '7', 'x', 'S', 'Opus High', 'nej'], ['add', '7', 'x'.repeat(121), 'S', 'Opus High']]) {
    assert.equal((await run(argv, board)).code, 2, argv.join(' '));
  }
});

test('an unreachable GitHub is one line and exit 0', async () => {
  const board = createBoard({
    gh: () => {
      throw Object.assign(new Error('failed'), { stderr: 'error connecting to api.github.com\nmore' });
    },
  });
  const result = await run(['list'], board);
  assert.equal(result.code, 0);
  assert.equal(result.out, 'board: could not reach GitHub or the project, carry on (error connecting to api.github.com)');
});

test('list prints one line per card, at most 20, and says what the short columns cut', () => {
  const cards = (count) => Array.from({ length: count }, (_, i) => ({ content: { number: i + 1 }, text: { text: 't' } }));
  const out = format([
    { name: 'Pågår', totalCount: 8, nodes: cards(5) },
    { name: 'Väntar på dig', totalCount: 0, nodes: [] },
    { name: 'Härnäst', totalCount: 30, nodes: cards(10) },
  ]).split('\n');
  assert.equal(out.length, 17);
  assert.ok(out.includes('Pågår: +3 till'));
  assert.ok(out.includes('Väntar på dig: (tomt)'));
  assert.equal(out.at(-1), 'Härnäst: #10 t');
});

test('list shows size, start and Ultracode, and leaves out what is not set', () => {
  const card = (number, rest) => ({ content: { number }, text: { text: 't' }, ...rest });
  const nodes = [
    card(1, { size: { name: 'L' }, start: { name: 'Opus High' }, ultracode: { name: 'Ja' } }),
    card(2, { size: { name: 'S' }, start: { name: 'Sonnet Low' }, ultracode: { name: 'Nej' } }),
    card(3),
  ];
  assert.equal(format([{ name: 'Härnäst', totalCount: 3, nodes }]),
    'Härnäst: #1 t (L, Opus High, Ultracode)\nHärnäst: #2 t (S, Sonnet Low)\nHärnäst: #3 t');
});

test('list names each open card with an empty field once, and says nothing when there is none', async () => {
  const list = (missing) => {
    const asked = [];
    const gh = (_, input) => {
      const { query } = JSON.parse(input);
      if (query.includes('projectV2(number')) return JSON.stringify({ data: { user: { projectV2: PROJECT } } });
      asked.push(query);
      const node = Object.fromEntries([...query.matchAll(/([cm]\d):items/g)].map(([, alias]) =>
        [alias, { totalCount: 0, nodes: missing[alias] ?? [] }]));
      return JSON.stringify({ data: { node } });
    };
    return createBoard({ gh }).list().then((out) => ({ out, query: asked[0] }));
  };
  const bare = { content: { number: 8 } };
  const half = { content: { number: 9 }, text: { text: 't' }, size: { name: 'M' } };

  const { out, query } = await list({ m0: [bare], m1: [bare], m2: [bare, half], m3: [bare, half] });
  assert.deepEqual(out.split('\n').slice(3),
    ['Saknar uppgifter: #8 (utan Kort sagt)', 'Saknar uppgifter: #9 t (M)']);
  for (const field of ['Kort sagt', 'Storlek', 'Rek. start', 'Ultracode']) {
    assert.ok(query.includes(JSON.stringify(`-status:Klart no:"${field}"`)), field);
  }
  assert.doesNotMatch((await list({})).out, /Saknar/);
  const many = Array.from({ length: 7 }, (_, i) => ({ content: { number: i + 1 } }));
  assert.equal((await list({ m1: many })).out.split('\n').at(-1), 'Saknar uppgifter: +2 till');
});

test('brief reads the issue, and without a number it is the list', async () => {
  const asked = [];
  const board = {
    brief: async (number) => asked.push(`brief ${number}`),
    list: async () => asked.push('list'),
  };
  for (const argv of [['brief', '7'], ['brief', ''], ['brief', '/usr/bin/bash'], ['brief']]) {
    await run(argv, board);
  }
  assert.deepEqual(asked, ['brief 7', 'list', 'list', 'list']);
});
