#!/usr/bin/env bash
# SessionStart: at most ten lines about where this session stands. Never fails the start.
set -u
cd "${CLAUDE_PROJECT_DIR:-.}" 2>/dev/null || exit 0
git rev-parse --git-dir >/dev/null 2>&1 || exit 0
here="$(cd "$(dirname "$0")" && pwd)"
tmp=$(mktemp -d) || exit 0
trap 'rm -rf "$tmp"' EXIT

# The slow questions run side by side, each with its own limit.
timeout 6 git fetch -q origin main 2>/dev/null &
fetch=$!
(timeout 5 docker info >/dev/null 2>&1 && echo up || echo down) >"$tmp/docker" &
docker=$!
timeout 6 gh run list --workflow=release-images.yml --status=success --limit 1 \
  --json headSha --jq '.[0].headSha' >"$tmp/built" 2>/dev/null &
built=$!
wait "$fetch" && fresh="" || fresh=" (fetch failed, so this may be old)"
wait "$docker" "$built"

branch=$(git branch --show-current)
if [ "$(git rev-parse --path-format=absolute --git-dir)" = "$(git rev-parse --path-format=absolute --git-common-dir)" ]; then
  echo "Main copy, branch ${branch:-detached}. Do not commit or switch branch here: create a worktree from origin/main."
else
  echo "Worktree, branch ${branch:-detached}."
fi

behind=$(git rev-list --count HEAD..origin/main 2>/dev/null || echo "?")
echo "Commits behind origin/main: ${behind}${fresh}"
dirty=$(git status --porcelain 2>/dev/null | wc -l | tr -d ' ')
[ "$dirty" = "0" ] || echo "Uncommitted files: $dirty"

[ "$(cat "$tmp/docker")" = "up" ] && echo "Docker: running" || echo "Docker: not running (integration tests need it)"

verdict=$(bash "$here/main-ahead-of-images.sh" "$(git rev-parse origin/main 2>/dev/null)" "$(cat "$tmp/built")" 2>/dev/null)
case "$verdict" in
  "ahead "*) echo "Merged but not built for production yet: gh workflow run release-images.yml (parallel-sessions.md §8.1)" ;;
esac
exit 0
