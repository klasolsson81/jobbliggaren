#!/usr/bin/env bash
# One part of the .NET suite, as `build.yml` runs it. Every part measures coverage, and
# `scripts/coverage-report.sh` joins them (ADR 0044, ADR 0207).
#
#   scripts/ci-tests.sh fast                      every test project without containers
#   scripts/ci-tests.sh worker                    Worker.IntegrationTests
#   scripts/ci-tests.sh api-1 | api-2 | api-3     Api.IntegrationTests, split by namespace
#   scripts/ci-tests.sh parts                     how many coverage reports all parts write
#
# NOTHING CAN FALL BETWEEN THE PARTS. `fast` is every test project in the solution except the
# two named here and StubCvReader, a program the tests start, and `api-3` is every namespace the other two do not name. A new project or
# namespace therefore lands somewhere without an edit. A part that runs zero tests fails.
#
# To rebalance: each part's `test-results-*` artifact holds a CTRF report with a duration per test.
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

readonly NS=Jobbliggaren.Api.IntegrationTests
readonly API_1=(JobAds)
readonly API_2=(Auth Admin Matching Sessions)

mapfile -t fast < <(grep -oE '"tests\\[^"]*\.csproj"' Jobbliggaren.sln | tr -d '"\r' \
  | grep -vE '\\Jobbliggaren\.((Api|Worker)\.IntegrationTests|StubCvReader)\.csproj$')
[ "${#fast[@]}" -gt 0 ] || { echo "::error::no fast test project found in Jobbliggaren.sln" >&2; exit 1; }

# A namespace and everything under it, never a sibling that merely shares the prefix.
filters() { local n; for n in "$@"; do printf '%s\n' "$NS.$n" "$NS.$n.*"; done; }

out="$root/artifacts/tests"
run() {
  dotnet test "${target[@]}" -c Release --results-directory "$out" \
    -- --coverage --coverage-output-format cobertura --report-xunit-ctrf "$@"
}

part="${1:-}"
api=(--project "tests/$NS/$NS.csproj")
rm -rf "$out"
export ASPNETCORE_ENVIRONMENT=Development
case "$part" in
  parts) echo $((${#fast[@]} + 4)); exit 0 ;;
  fast)
    filter="$root/ci-fast.slnf"
    trap 'rm -f "$filter"' EXIT
    printf '%s\n' "${fast[@]}" | jq -R . | jq -s '{solution: {path: "Jobbliggaren.sln", projects: .}}' > "$filter"
    target=(--solution "$filter"); expected=${#fast[@]}; run ;;
  worker)
    target=(--project tests/Jobbliggaren.Worker.IntegrationTests/Jobbliggaren.Worker.IntegrationTests.csproj)
    expected=1; run ;;
  api-1) target=("${api[@]}"); expected=1; mapfile -t f < <(filters "${API_1[@]}"); run --filter-namespace "${f[@]}" ;;
  api-2) target=("${api[@]}"); expected=1; mapfile -t f < <(filters "${API_2[@]}"); run --filter-namespace "${f[@]}" ;;
  api-3) target=("${api[@]}"); expected=1; mapfile -t f < <(filters "${API_1[@]}" "${API_2[@]}"); run --filter-not-namespace "${f[@]}" ;;
  *) echo "usage: ci-tests.sh fast|worker|api-1|api-2|api-3|parts" >&2; exit 2 ;;
esac

actual=$(find "$out" -name '*.cobertura.xml' -type f | wc -l)
if [ "$actual" -ne "$expected" ]; then
  echo "::error::$part: expected $expected coverage report(s), found $actual" >&2
  exit 1
fi
