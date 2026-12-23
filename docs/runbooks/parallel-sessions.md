# Runbook: worktrees, the local stack and following a PR to production

The rules are in [`CLAUDE.md`](../../CLAUDE.md) §6 and §6.5. This is how to do it.

## 2. The local stack from a worktree

One session at a time runs Postgres on 5435 with the Api and Worker, from its own worktree.
Everyone else uses Testcontainers. A worktree never holds `appsettings.Local.json`, so
everything in it is given as environment variables in the shell that starts the stack:

```bash
# Values come from the MAIN checkout's gitignored files — never echo them.
PW=$(grep -E '^POSTGRES_PASSWORD_DEV=' C:/DOTNET-UTB/JobbPilot/.env | head -1 | cut -d= -f2- | tr -d '\r')
LOCAL=C:/DOTNET-UTB/JobbPilot/src/Jobbliggaren.Api/appsettings.Local.json
key() { jq -er "$1" "$LOCAL" | tr -d '\r'; }
export ConnectionStrings__Postgres="Host=localhost;Port=5435;Database=jobbliggaren;Username=jobbliggaren;Password=$PW"
# The Api and the Worker both refuse to start without these four.
export FieldEncryption__LocalMasterKeyBase64="$(key .FieldEncryption.LocalMasterKeyBase64)"
export AuditPseudonymization__PepperBase64="$(key .AuditPseudonymization.PepperBase64)"
export CompanyWatchPseudonymization__PepperBase64="$(key .CompanyWatchPseudonymization.PepperBase64)"
export CvReviewFingerprintPseudonymization__PepperBase64="$(key .CvReviewFingerprintPseudonymization.PepperBase64)"
```

- **The master key and the peppers must be the main copy's.** The master key wrapped every
  existing user key, and a new one cannot open them. Never echo the values, and never save them in a file.
- The `${...}` placeholder in `appsettings.Development.json` is not expanded: without
  `ConnectionStrings__Postgres` the start fails with 28P01.
- A running Api or Worker locks its own `bin/`. Stop both before committing C# changes.

```
dev:   Postgres 5435 · Redis 6379 · Redis (non-persisted) 6381 · Seq 5341
test:  Postgres 5433 · Redis 6380
```

## 3. Creating and removing a worktree

The app creates one for each child session. By hand:

```powershell
git fetch origin
git worktree add -b feat/<slug> C:/tmp/jbl-<slug> origin/main
C:/DOTNET-UTB/JobbPilot/scripts/sync-worktree-docs.ps1 C:/tmp/jbl-<slug>
```

The last line brings in the ADRs that are not tracked. It is only needed when the work
touches one of them. It never overwrites a tracked file and refuses files that look like
secrets.

Remove it when its PR has merged and `git status` in it is clean:

```powershell
git worktree remove C:/tmp/jbl-<slug>
git branch -D feat/<slug>
```

Look inside before you remove anything: untracked files disappear with the tree. Remote
branches with a merged PR are deleted daily by `delete-merged-branches.yml`.

## 5. Shared files, one owner at a time

| File | Why |
|---|---|
| The two EF model snapshots (`Persistence/Migrations`, `Identity/Migrations`) | Every migration rewrites the whole file. Two in parallel cannot be merged. |
| `AppDbContext.cs`, `Infrastructure/DependencyInjection.cs`, `Application/Common/DependencyInjection.cs`, `Api/Program.cs`, `Worker/Program.cs`, `RecurringJobRegistrar.cs` | Every new feature adds a line at the same place. |
| `Directory.Packages.props`, `Jobbliggaren.sln`, `global.json`, the pnpm lockfile | Parallel dependency changes conflict. |
| `messages/sv` and `messages/en`, above all `common`, `errors`, `validation` | Both languages must stay in step. |
| `app/globals.css`, `components/ui/*`, `components/shell/*`, `components/modals/route-modal-shell.tsx` | Used by every page. `globals.css` holds locked design tokens: a change goes through `DESIGN.md`. |

## 6. EF migrations

One owner at a time: the next starts when the previous has merged. How to write one is in the
`ef-migration` skill. Nothing is applied locally by itself, and there are two contexts:

```powershell
dotnet ef database update --context AppDbContext --project src/Jobbliggaren.Infrastructure --startup-project src/Jobbliggaren.Api
dotnet ef database update --context AppIdentityDbContext --project src/Jobbliggaren.Infrastructure --startup-project src/Jobbliggaren.Api
```

A forgotten Identity migration breaks sign-in without an error at start.

## 8. From PR to production

### 8.1 Following a PR to merge and release

A merge does not wake a session, and auto-merge does not update a branch. When both labels are
set, run this in the background and do not write a waiting loop of your own. It waits for the
merge, starts the image build and waits for that too. It ends with one line that says what
happened:

```bash
node scripts/follow-pr.mjs <N>                # --merge-only: stop at the merge
```

Read its first line before you leave it: it names the state it read. It ends with an error when
the PR needs something, when the build fails, or when GitHub cannot be read three times in a
row. Fix what it names and start it again. The states it reads (`gh pr view <N> --json
state,mergeStateStatus,statusCheckRollup,labels`):

| State | What to do |
|---|---|
| `BLOCKED` | `ci` is running or red, or a label is missing. Read which. |
| `BEHIND` | `gh pr update-branch <N>`. A clean base merge keeps `agents-done`. `--rebase` does not. |
| `DIRTY` | Resolve the conflict on the branch and push. The label is removed, so check the resolution and set it again. |
| Both labels, green, not merging | The `arm` job in `label-automerge` failed. Read its log. |

To stop a PR that is about to merge, run `gh pr merge <N> --disable-auto` first. Removing
the label takes a few seconds to have effect, and the PR can merge in between.

After the merge:

1. Close the issue if it is still open. The squash commit often drops `Closes #N`. Remove
   `wip`.
2. The images are built by the script above. After a merge it did not follow, start the build:
   `gh workflow run release-images.yml`. There is no push trigger, and the hourly schedule is
   often dropped. Running it twice does no harm.
3. The box applies the release by itself within about an hour. If the PR changed the compose
   file or a systemd unit, the box's checkout must be advanced first: `vps-deploy-stack.md`
   §3b, and §3c for an Identity migration.
4. Verify the release there with `--status`, then look at the live site.

### 8.2 Fork PRs: adopt the branch, never merge the fork PR

A PR whose head lives in a fork is never merged and never gets `agents-done`; why is in
`docs/threat-model.md` §Repository and automated reviewers. The session adopts its branch:

1. **Fetch it to a fixed ref and read the whole diff before building, testing, committing or
   pushing it.** Building and testing run the contributor's code on this machine, `git commit`
   runs the pre-commit hook, which does both, and once pushed here the code runs in this
   repository's workflows, some of which hold a write token.
   ```bash
   git fetch origin main refs/pull/<N>/head:refs/adopt/<N>
   git diff --stat $(git merge-base origin/main refs/adopt/<N>) refs/adopt/<N>
   git diff $(git merge-base origin/main refs/adopt/<N>) refs/adopt/<N>
   git log --format=%B origin/main..refs/adopt/<N>
   ```
   **A diff that touches `.github/` is not adopted by a session: stop and ask Klas.**
2. **Check the whole diff for real personal data** — every file, every file name and every commit
   message: names, addresses, phone numbers, personnummer, CV text. Every such value is replaced
   with a plainly invented one in the commit that adds it, before the first push, so the adopted
   branch never carries it. A binary file — a PDF, a document, an image — is not adopted until
   Klas has looked at it. A finding is reported by file, line and kind, never by its value: in
   chat, the PR, a commit, an issue or a review report alike. Real data in a fork PR stays public
   through `refs/pull/<N>/head` after the PR is closed: tell Klas, in the same form.
3. **Bring the commits over one by one, keeping their authorship:**
   ```bash
   git switch -c <type>/<slug> origin/main
   git rev-list --reverse --no-merges origin/main..refs/adopt/<N>
   git cherry-pick <sha>              # each listed commit, in order
   ```
   For a commit that adds a real value: `git cherry-pick --no-commit <sha>`, replace the value,
   then `git commit -C <sha>`, which keeps its message and author; `git commit --amend -m`
   replaces a message that carries one and keeps the author too. The squash merge credits the
   contributor with a `Co-authored-by` trailer carrying the commit's author address; if that is
   not a GitHub noreply address, ask the contributor before adopting. A merge commit's conflict
   resolution is dropped with it, so `git diff origin/main HEAD` must match the diff read in step 1
   apart from the replaced values.
4. **Push, open a PR from the adopted branch that names the fork PR, and run it like any
   other** — the final check in CLAUDE.md §9.6, then `agents-done`. `ci` runs on the adopted branch, so no workflow
   run of the fork PR needs approving.
5. **Close the fork PR** with a comment linking the adopted PR, and `git update-ref -d
   refs/adopt/<N>`.
