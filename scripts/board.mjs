#!/usr/bin/env node
// The priority board: the private GitHub project that holds the order of the open issues.
//
//   node scripts/board.mjs brief [issue]           what /start loads: the issue, or `list`
//   node scripts/board.mjs list                    what is in progress, waiting and next
//   node scripts/board.mjs start <issue>           card to Pågår, assignee and `wip`
//   node scripts/board.mjs wait <issue>            card to Väntar på dig; `wip` stays
//   node scripts/board.mjs add <issue> "<text>"    new card in Senare with its Kort sagt
//
// Nothing here changes the order within a column: Klas owns it. A GitHub that cannot be
// reached is one line and exit 0, so the session's real work goes on.

import { execFileSync } from 'node:child_process';
import { pathToFileURL } from 'node:url';

const OWNER = 'klasolsson81';
const REPO = 'jobbliggaren';
const PROJECT = 4;
const TEXT_FIELD = 'Kort sagt';
const TEXT_MAX = 120;
// column, how many cards `list` prints
const LISTED = [['Pågår', 5], ['Väntar på dig', 4], ['Härnäst', 10]];
// The owner's comments only: the status comment and the last three.
const BRIEF_JQ = '{number,title,state,labels:[.labels[].name],author:.author.login,body} + '
  + `([.comments[]|select(.author.login=="${OWNER}")|.body] | `
  + '{status:(map(select(startswith("## Status")))|last), latest:.[-3:]})';
const USAGE = 'usage: board.mjs brief [issue] | list | start <issue> | wait <issue> | add <issue> "<Kort sagt>"';

function runGh(args, input) {
  return execFileSync('gh', args, {
    input, encoding: 'utf8', timeout: 30_000, stdio: ['pipe', 'pipe', 'pipe'],
  });
}

const sleepMs = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

export function createBoard({ gh = runGh, sleep = sleepMs } = {}) {
  const graphql = (query, variables = {}) =>
    JSON.parse(gh(['api', 'graphql', '--input', '-'], JSON.stringify({ query, variables }))).data;

  let cachedProject;
  function project() {
    if (cachedProject) return cachedProject;
    const found = graphql(
      `query($owner:String!,$number:Int!){user(login:$owner){projectV2(number:$number){
        id
        status:field(name:"Status"){... on ProjectV2SingleSelectField{id options{id name}}}
        text:field(name:"${TEXT_FIELD}"){... on ProjectV2Field{id}}}}}`,
      { owner: OWNER, number: PROJECT },
    ).user.projectV2;
    cachedProject = {
      id: found.id,
      statusField: found.status.id,
      textField: found.text.id,
      options: Object.fromEntries(found.status.options.map((o) => [o.name, o.id])),
    };
    return cachedProject;
  }

  function issue(number) {
    const found = graphql(
      `query($owner:String!,$repo:String!,$number:Int!){repository(owner:$owner,name:$repo){
        issue(number:$number){id state projectItems(first:20){nodes{id project{id}
          status:fieldValueByName(name:"Status"){... on ProjectV2ItemFieldSingleSelectValue{name}}}}}}}`,
      { owner: OWNER, repo: REPO, number },
    ).repository.issue;
    const item = found.projectItems.nodes.find((n) => n.project.id === project().id);
    return { id: found.id, state: found.state, itemId: item?.id, status: item?.status?.name };
  }

  function setField(itemId, fieldId, value) {
    graphql(
      `mutation($project:ID!,$item:ID!,$field:ID!,$value:ProjectV2FieldValue!){
        updateProjectV2ItemFieldValue(input:{projectId:$project,itemId:$item,fieldId:$field,value:$value}){
          clientMutationId}}`,
      { project: project().id, item: itemId, field: fieldId, value },
    );
  }

  // Adds the card when it is missing. GitHub's "item added" workflow then sets Senare a moment
  // later, so a new card is read until that has happened, or a status set now would be undone.
  async function card(number) {
    let found = issue(number);
    if (found.state !== 'OPEN') return found;
    if (!found.itemId) {
      graphql(
        `mutation($project:ID!,$content:ID!){
          addProjectV2ItemById(input:{projectId:$project,contentId:$content}){item{id}}}`,
        { project: project().id, content: found.id },
      );
      found = issue(number);
    }
    for (let tries = 0; !found.status && tries < 5; tries += 1) {
      await sleep(2000);
      found = issue(number);
    }
    return found;
  }

  const move = (itemId, column) =>
    setField(itemId, project().statusField, { singleSelectOptionId: project().options[column] });

  return {
    // The claim comes first and needs no project access: a board that is down must not leave
    // the issue free for another session.
    async start(number) {
      const state = gh(['issue', 'view', String(number), '--repo', `${OWNER}/${REPO}`,
        '--json', 'state', '--jq', '.state']).trim();
      if (state !== 'OPEN') return `#${number} is closed: nothing changed`;
      gh(['issue', 'edit', String(number), '--repo', `${OWNER}/${REPO}`,
        '--add-assignee', '@me', '--add-label', 'wip']);
      try {
        move((await card(number)).itemId, 'Pågår');
      } catch (error) {
        return `#${number} has assignee and wip, but the card did not move: ${reason(error)}`;
      }
      return `#${number} is in Pågår, assigned, with wip`;
    },

    async wait(number) {
      const found = await card(number);
      if (found.state !== 'OPEN') return `#${number} is closed: nothing changed`;
      move(found.itemId, 'Väntar på dig');
      return `#${number} is in Väntar på dig`;
    },

    async add(number, text) {
      const found = await card(number);
      setField(found.itemId, project().textField, { text });
      // A card that is already somewhere else stays there: the order is Klas's.
      if (!found.status) move(found.itemId, 'Senare');
      return `#${number} is in ${found.status ?? 'Senare'} with its Kort sagt`;
    },

    async brief(number) {
      return gh(['issue', 'view', String(number), '--repo', `${OWNER}/${REPO}`,
        '--json', 'number,title,state,labels,author,body,comments', '--jq', BRIEF_JQ]).trim();
    },

    async list() {
      const columns = LISTED.map(([name, max], i) =>
        `c${i}:items(first:${max},query:${JSON.stringify(`status:"${name}"`)}){totalCount nodes{
          content{... on Issue{number}}
          text:fieldValueByName(name:"${TEXT_FIELD}"){... on ProjectV2ItemFieldTextValue{text}}}}`);
      const found = graphql(
        `query($id:ID!){node(id:$id){... on ProjectV2{${columns.join(' ')}}}}`,
        { id: project().id },
      ).node;
      return format(LISTED.map(([name], i) => ({ name, ...found[`c${i}`] })));
    },
  };
}

export function format(columns) {
  const lines = [];
  for (const { name, totalCount, nodes } of columns) {
    if (nodes.length === 0) lines.push(`${name}: (tomt)`);
    for (const node of nodes) {
      lines.push(`${name}: #${node.content?.number ?? '?'} ${node.text?.text ?? '(utan Kort sagt)'}`);
    }
    // Härnäst is cut on purpose; the two short columns say what they leave out.
    if (name !== 'Härnäst' && totalCount > nodes.length) {
      lines.push(`${name}: +${totalCount - nodes.length} till`);
    }
  }
  return lines.join('\n');
}

function reason(error) {
  const text = String(error.stderr || error.message || error);
  return text.split('\n').find((line) => line.trim())?.trim().slice(0, 160) ?? 'unknown error';
}

export async function run(argv, board = createBoard()) {
  const [given, rawNumber, text] = argv;
  const number = Number(String(rawNumber ?? '').replace(/^#/, ''));
  // `/start` without a number passes nothing, or the shell's own $0.
  const command = given === 'brief' && !(Number.isInteger(number) && number > 0) ? 'list' : given;
  const numbered = ['brief', 'start', 'wait', 'add'].includes(command);
  const usable = command === 'list'
    || (numbered && Number.isInteger(number) && number > 0 && (command !== 'add' || text?.trim()));
  if (!usable) return { code: 2, out: USAGE };
  if (command === 'add' && text.trim().length > TEXT_MAX) {
    return { code: 2, out: `Kort sagt is ${text.trim().length} characters; the limit is ${TEXT_MAX}` };
  }
  try {
    return { code: 0, out: await board[command](number, text?.trim()) };
  } catch (error) {
    const failed = command === 'brief'
      ? `could not read issue #${number}, read it with gh before going on`
      : 'could not reach GitHub or the project, carry on';
    return { code: 0, out: `board: ${failed} (${reason(error)})` };
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const { code, out } = await run(process.argv.slice(2));
  console.log(out);
  process.exitCode = code;
}
