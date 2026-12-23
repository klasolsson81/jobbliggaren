#!/usr/bin/env bash
# Fixtures for ci-scope.sh.   Run:  bash .github/scripts/ci-scope.test.sh
set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
SUT="$HERE/ci-scope.sh"
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
PASS=0; FAIL=0
expect() { if [ "$2" = "$3" ]; then PASS=$((PASS+1)); echo "  ok   — $1"; else FAIL=$((FAIL+1)); echo "  FAIL — $1 (got '$2', want '$3')"; fi; }

# selected <path...> -> the areas that are true, or `none`
on() { local o; o=$(grep '=true$' | sed 's/=true//' | tr '\n' ' ' | sed 's/ $//'); echo "${o:-none}"; }
selected() { printf '%s\n' "$@" | bash "$SUT" decide 2>/dev/null | on; }
ALL="integration web image_dotnet image_web image_caddy images"

echo "one path per rule"
expect "docs"                       "$(selected docs/runbooks/e2e-ci.md)" none
expect "a rule file"                "$(selected .claude/rules/web.md)" none
expect "CLAUDE.md"                  "$(selected CLAUDE.md)" none
expect "an issue template"          "$(selected .github/ISSUE_TEMPLATE/bug.yml)" none
expect "web"                        "$(selected web/jobbliggaren-web/src/app/page.tsx)" "web image_web images"
expect "production backend"         "$(selected src/Jobbliggaren.Api/Program.cs)" "integration image_dotnet images"
expect "a backend test"             "$(selected tests/Jobbliggaren.Domain.UnitTests/X.cs)" "integration"
expect "the edge"                   "$(selected deploy/caddy/Caddyfile)" "image_caddy images"
expect "a box script"               "$(selected deploy/systemd/jobbliggaren-backup.sh)" none
expect "a path with å, ä and space" "$(selected 'docs/en åtgärd.md')" none

echo "files a skippable suite reads across the border"
expect "the box compose file"       "$(selected deploy/docker-compose.yml)" "integration"
expect "a redis policy"             "$(selected deploy/redis/volatile.acl.template)" "integration"
expect "BUILD.md"                   "$(selected BUILD.md)" "integration"
expect "a taxonomy file"            "$(selected src/Jobbliggaren.Infrastructure/Taxonomy/klass2-taxonomy.json)" "integration web image_dotnet images"
expect "the Caddyfile pin"          "$(selected tests/Jobbliggaren.Architecture.Tests/CaddyfileTokenScrubbingPinTests.cs)" "integration web"

echo "fail-closed"
for f in new-directory/x.txt Directory.Packages.props Jobbliggaren.sln global.json .editorconfig docker-compose.yml \
         scripts/coverage.sh .github/workflows/build.yml .github/scripts/ci-scope.sh web/other/x.ts docs srcx/a.cs \
         .dockerignore .gitattributes; do
  expect "$f selects everything"    "$(selected "$f")" "$ALL"
done
expect "an empty list"              "$(printf '' | bash "$SUT" decide 2>/dev/null | on)" "$ALL"
expect "one unknown among known"    "$(selected docs/a.md new-directory/x.txt)" "$ALL"

echo "mixed"
expect "web and docs"               "$(selected docs/a.md web/jobbliggaren-web/a.ts)" "web image_web images"
expect "backend and web"            "$(selected src/a.cs web/jobbliggaren-web/a.ts)" "integration web image_dotnet image_web images"
expect "every area is always named" "$(printf 'docs/a.md\n' | bash "$SUT" decide 2>/dev/null | wc -l | tr -d ' ')" 6

echo "every declared read is a tracked file"
while IFS= read -r p; do
  n=$(git -C "$HERE/../.." ls-files -- "$p" | wc -l | tr -d ' ')
  expect "$p exists" "$([ "$n" -gt 0 ] && echo yes || echo no)" yes
done < <(sed -n '/^is_integration_read/,/^}/p; /^is_web_read/,/^}/p' "$SUT" | grep -oE '[A-Za-z./0-9_-]+/[A-Za-z./0-9_*-]+|BUILD\.md')

echo "diff, in a real history"
R="$TMP/r"; git init -q -b main "$R"
g() { git -C "$R" -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false -c core.hooksPath=/dev/null "$@"; }
mkdir -p "$R/src" "$R/docs"; echo a > "$R/src/a.cs"; echo d > "$R/docs/d.md"; g add -A; g commit -qm base
g checkout -qb pr; echo b >> "$R/docs/d.md"; g commit -qam docs
# main moves on with a backend change: it is not part of what the PR adds.
g checkout -q main; echo c >> "$R/src/a.cs"; g commit -qam backend
g merge -q --no-ff -m merge pr >/dev/null
d() { ( cd "$R" && env GITHUB_EVENT_NAME="$1" GITHUB_BASE_REF="$2" bash "$SUT" diff 2>/dev/null | on ); }
expect "only the PR's own change counts" "$(d pull_request main)" none
expect "a schedule runs everything"      "$(d schedule '')" "$ALL"
expect "a push runs everything"          "$(d push '')" "$ALL"
expect "a stacked PR runs everything"    "$(d pull_request feat/x)" "$ALL"
g checkout -q pr
expect "no merge commit"                 "$(d pull_request main)" "$ALL"
g checkout -q main; g checkout -qb mv; mkdir -p "$R/docs"; g mv src/a.cs docs/a.cs; g commit -qm move
g checkout -q main; g merge -q --no-ff -m merge2 mv >/dev/null
expect "a file moved out of src/ counts" "$(d pull_request main)" "integration image_dotnet images"

echo "prune"
( cd "$R" && env -u GITHUB_ACTIONS bash "$SUT" prune integration >/dev/null 2>&1 ); expect "refuses outside Actions" "$?" 2
( cd "$R" && GITHUB_ACTIONS=true bash "$SUT" prune nonsense >/dev/null 2>&1 ); expect "refuses an unknown area" "$?" 2
mkdir -p "$R/src" "$R/web/jobbliggaren-web"; echo x > "$R/src/k.cs"; echo x > "$R/web/jobbliggaren-web/w.ts"; echo x > "$R/BUILD.md"; echo x > "$R/x.sln"; g add -A; g commit -qm more
( cd "$R" && GITHUB_ACTIONS=true bash "$SUT" prune integration >/dev/null 2>&1 )
expect "keeps what selects the area and the unknown, deletes the rest" "$(cd "$R" && find . -path ./.git -prune -o -type f -print | sort | tr '\n' ' ')" "./BUILD.md ./src/k.cs ./x.sln "

echo "verdict"
needs() { # <scope result> <integration> <web> <images> then job=result...
  local s=$1 i=$2 w=$3 m=$4 j; shift 4
  j=$(jq -n --arg s "$s" --arg i "$i" --arg w "$w" --arg m "$m" '{scope:{result:$s,outputs:{integration:$i,web:$w,images:$m}}}')
  local kv; for kv in "$@"; do j=$(jq --arg k "${kv%%=*}" --arg v "${kv#*=}" '.[$k]={result:$v,outputs:{}}' <<< "$j"); done
  echo "$j"
}
v() { NEEDS="$(needs "$@")" bash "$SUT" verdict >/dev/null 2>&1; echo $?; }
expect "all green"                      "$(v success true true true scripts=success integration=success coverage=success frontend=success vitest=success images=success)" 0
expect "permitted skips"                "$(v success false false false scripts=success integration=skipped coverage=skipped frontend=skipped vitest=skipped images=skipped)" 0
expect "a selected job was skipped"     "$(v success true false false integration=skipped)" 1
expect "a web job skipped but selected" "$(v success false true false vitest=skipped)" 1
expect "scripts may never be skipped"   "$(v success false false false scripts=skipped)" 1
expect "backend-fast may never be skipped" "$(v success false false false backend-fast=skipped)" 1
expect "an unlisted job may not be skipped" "$(v success false false false new-job=skipped)" 1
expect "a failure"                      "$(v success true true true frontend=failure)" 1
expect "a failure in an unselected area" "$(v success false false false frontend=failure)" 1
expect "a cancelled job"                "$(v success true true true images=cancelled)" 1
expect "the scope job failed"           "$(v failure '' '' '' integration=skipped scripts=success)" 1
expect "the scope output is missing"    "$(v success '' '' '' integration=skipped)" 1

echo; echo "ci-scope: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ] && [ "$PASS" -gt 0 ]
