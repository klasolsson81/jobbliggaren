#!/usr/bin/env bash
# Which checks can fail because of a change (ADR 0207). `build.yml` is the only consumer.
#
#   ci-scope.sh decide               changed paths on stdin, `area=true|false` lines on stdout
#   ci-scope.sh diff                 `decide` for the commit GitHub checked out for this event
#   ci-scope.sh prune <area>         CI only: delete every tracked file that cannot select <area>
#   ci-scope.sh verdict              the `ci` aggregate: NEEDS (toJSON(needs)) in, exit code out
#
# The areas are what may be skipped. The scripts job, the fast backend tests and the
# vulnerability audit have no area, because they run for every change.
#
# FAIL-CLOSED: a path no rule below recognises selects every area, and so does a diff that
# cannot be read, an empty one, a base other than main, and every event but `pull_request`.
#
# WHAT KEEPS THE RULES TRUE is `prune`. A job that can be skipped first deletes every file
# that would not have selected it, with these same rules. A test that starts to read such a
# file fails in the PR that adds the read. The fix is a line in the matching list below.
set -euo pipefail

readonly AREAS=(integration web image_dotnet image_web image_caddy)

# Files outside src/ and tests/ that Api.IntegrationTests or Worker.IntegrationTests read.
is_integration_read() {
  case "$1" in
    BUILD.md | \
    deploy/docker-compose.yml | \
    deploy/redis/* | \
    deploy/systemd/fixtures/observations/* | \
    docs/runbooks/account-deletion.md | \
    docs/runbooks/insikter-counts.sql | \
    docs/runbooks/junior-list-floor-count.sql) return 0 ;;
  esac
  return 1
}

# Files outside web/ that Vitest or the public-page smoke reads.
is_web_read() {
  case "$1" in
    src/Jobbliggaren.Domain/Feedback/FeedbackPage.cs | \
    src/Jobbliggaren.Infrastructure/JobAds/Junior/junior-rules.data-it.v1.json | \
    src/Jobbliggaren.Infrastructure/Taxonomy/klass2-taxonomy.json | \
    src/Jobbliggaren.Infrastructure/Taxonomy/taxonomy-snapshot.json | \
    tests/Jobbliggaren.Architecture.Tests/CaddyfileTokenScrubbingPinTests.cs) return 0 ;;
  esac
  return 1
}

# Sets one variable per area for a single path. Variables and not output, so that `prune` can
# ask about every tracked file without a subshell each.
classify() {
  local f=$1
  integration=false web=false image_dotnet=false image_web=false image_caddy=false

  case "$f" in
    web/jobbliggaren-web/*) web=true image_web=true ;;
    src/*)                  integration=true image_dotnet=true ;;
    tests/*)                integration=true ;;
    deploy/caddy/*)         image_caddy=true ;;
    # Read by the scripts job and the fast backend tests, which always run.
    deploy/* | docs/* | .claude/*) ;;
    .github/ISSUE_TEMPLATE/* | .github/pull_request_template.md | .github/CODEOWNERS) ;;
    AGENTS.md | BUILD.md | CLAUDE.md | DESIGN.md | README.md | REVIEW.md) ;;
    *) integration=true web=true image_dotnet=true image_web=true image_caddy=true ;;
  esac

  if is_integration_read "$f"; then integration=true; fi
  if is_web_read "$f"; then web=true; fi
}

# `images` is the OR of the three image areas, for the job-level condition.
emit() { local a; for a in "${AREAS[@]}" images; do printf '%s=%s\n' "$a" "$1"; done; }

everything() { echo "ci-scope: everything runs: $1" >&2; emit true; }

decide() {
  local f a n=0
  declare -A on=()
  while IFS= read -r f || [ -n "$f" ]; do
    [ -n "$f" ] || continue
    n=$((n + 1))
    classify "$f"
    for a in "${AREAS[@]}"; do
      if [ "${!a}" = true ]; then on[$a]=true; fi
    done
  done
  if [ "$n" -eq 0 ]; then everything "no changed path was read"; return; fi
  echo "ci-scope: $n changed path(s)" >&2
  for a in "${AREAS[@]}"; do printf '%s=%s\n' "$a" "${on[$a]:-false}"; done
  printf 'images=%s\n' "$([ -n "${on[image_dotnet]:-}${on[image_web]:-}${on[image_caddy]:-}" ] && echo true || echo false)"
}

# `pull_request` checks out the merge of the PR into its base, so its first parent is the base
# and the difference between the two is exactly what a merge would add.
diff_scope() {
  local files
  if [ "${GITHUB_EVENT_NAME:-}" != pull_request ]; then everything "event ${GITHUB_EVENT_NAME:-unknown}"; return; fi
  if [ "${GITHUB_BASE_REF:-}" != main ]; then everything "the base is not main"; return; fi
  if ! git rev-parse -q --verify 'HEAD^2' >/dev/null; then everything "HEAD is not a merge commit"; return; fi
  # --no-renames: a moved file counts at its old path too. quotePath off: å, ä and ö stay readable.
  if ! files=$(git -c core.quotePath=false diff --no-renames --name-only 'HEAD^1' HEAD); then
    everything "git diff failed"; return
  fi
  printf '%s\n' "$files" >&2
  decide <<< "$files"
}

prune() {
  local area=$1 f kept=0 gone=0
  case " ${AREAS[*]} " in *" $area "*) ;; *) echo "::error::unknown area '$area'" >&2; exit 2 ;; esac
  if [ "${GITHUB_ACTIONS:-}" != true ]; then
    echo "prune deletes tracked files, so it runs in GitHub Actions only" >&2; exit 2
  fi
  while IFS= read -r -d '' f; do
    classify "$f"
    if [ "${!area}" = true ]; then kept=$((kept + 1)); continue; fi
    rm -f -- "$f"; gone=$((gone + 1))
  done < <(git ls-files -z)
  echo "prune $area: kept $kept tracked file(s), deleted $gone"
  if [ "$kept" -eq 0 ]; then echo "::error::prune kept nothing" >&2; exit 1; fi
}

# Every needed job must have succeeded. A skip is accepted only for a job listed here, and
# only when its area was decided to be false.
verdict() {
  local job result area ok bad=0 jobs
  if [ "$(jq -r '.scope.result // "missing"' <<< "$NEEDS")" != success ]; then
    echo "::error::the scope job did not succeed, so no skip can be trusted"; exit 1
  fi
  jobs=$(jq -r 'to_entries[] | "\(.key)\t\(.value.result)"' <<< "$NEEDS" | tr -d '\r')
  while IFS=$'\t' read -r job result; do
    if [ "$result" = success ]; then echo "ok      $job"; continue; fi
    ok=false
    if [ "$result" = skipped ]; then
      case "$job" in
        integration | coverage) area=integration ;;
        frontend | vitest)      area=web ;;
        images)                 area=images ;;
        *)                      area= ;;
      esac
      if [ -n "$area" ] && [ "$(jq -r --arg a "$area" '.scope.outputs[$a] // "missing"' <<< "$NEEDS" | tr -d '\r')" = false ]; then ok=true; fi
    fi
    if [ "$ok" = true ]; then
      echo "skipped $job (this change cannot affect it)"
    else
      echo "::error::$job: $result"; bad=1
    fi
  done <<< "$jobs"
  exit "$bad"
}

case "${1:-}" in
  decide)  decide ;;
  diff)    diff_scope ;;
  prune)   prune "${2:-}" ;;
  verdict) verdict ;;
  *) echo "usage: ci-scope.sh decide|diff|prune <area>|verdict" >&2; exit 2 ;;
esac
