#!/usr/bin/env bash
# Records the SCB API-key API responses the company-register tests run on. See README.md.
#
# The key never reaches a command line, an environment variable, a log or this script's output: it is
# read from a file into a header file inside a temp directory, curl reads that file, and the directory
# is removed on exit. The script prints, per call, the HTTP status, the byte count, the row count and
# the SHA-256 of the raw response. It never prints a response body.
#
# Nothing reaches the repository until every response has been fetched and has passed check-*.jq.
# A response that fails its check stops the script with a fixed line, and no fixture is written.
set -euo pipefail
export LC_ALL=C

BASE_URL='https://apiafr.scb.se/v1'
LEGAL_FORM='84' # Regioner: public bodies, a few dozen entities. Never 10, 21, 22, 31, 49 or 91.
MAX_COUNT_BYTES=4096

key_file="${SCB_AFR_KEY_FILE:-$HOME/.jbl-escrow/scb-afr-api-key.txt}"
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$script_dir/../.." && pwd)"
out_dir="$repo_root/tests/Jobbliggaren.Application.UnitTests/CompanyRegister/Fixtures/scb-afr"

fail() { echo "$1" >&2; exit "${2:-1}"; }

# posix <path>: the path as this shell reads it (a Windows path on Git Bash, unchanged elsewhere).
posix() { if command -v cygpath > /dev/null 2>&1; then cygpath -u "$1"; else printf '%s\n' "$1"; fi; }

# outside_every_repository <directory>: fails when the directory is inside any git work tree.
outside_every_repository() {
  if git -C "$1" rev-parse --is-inside-work-tree > /dev/null 2>&1; then
    fail "$2 must live outside every git repository." 2
  fi
}

key_file="$(posix "$key_file")"
[[ -f "$key_file" ]] || fail "Key file missing: $key_file" 2
outside_every_repository "$(cd "$(dirname "$key_file")" && pwd)" "The key file"

# The file holds the key alone on one line: 16 to 512 letters, digits and . _ ~ + / = - and nothing
# else, so no label, no quote, no space and no byte-order mark.
if [[ "$(tr -d '\r' < "$key_file" | grep -c '')" != "1" ]] \
  || ! tr -d '\r' < "$key_file" | grep -qxE '[A-Za-z0-9._~+/=-]{16,512}'; then
  fail "The key file must hold the key alone on one line (no label, no quotes, no space, no byte-order mark, no second line)." 2
fi

# SCB's API is down for half an hour from 04:00 every night, and SCB does not name the time zone.
# The window below covers 04:00 in UTC and in Swedish time, winter and summer.
hour_minute="$(date -u +%H%M)"
if [[ "$hour_minute" > "0144" && "$hour_minute" < "0446" ]]; then
  fail "Refusing to call SCB between 01:45 and 04:45 UTC (its nightly maintenance window)." 2
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
outside_every_repository "$work" "The temp directory"

# Only this account reads the directory. chmod does it on a POSIX file system; on Windows the
# directory's inherited access list is replaced.
chmod 700 "$work"
if command -v icacls > /dev/null 2>&1; then
  MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' icacls "$(cygpath -w "$work")" \
    /inheritance:r /grant:r "${USERNAME}:(OI)(CI)F" > /dev/null 2>&1 \
    || fail "Could not restrict the temp directory to this account." 2
fi

{ printf 'X-API-Key: '; tr -d '\r\n' < "$key_file"; printf '\n'; } > "$work/header"
mkdir "$work/staged"
recorded_on="$(date -u +%Y-%m-%d)"

# fetch <name> <path-and-query>: one GET into $work/<name>.raw. Stops the whole recording on any
# status but 200, and prints nothing from the body. -q comes first so no curlrc is read; the protocol
# is pinned and no redirect is followed.
fetch() {
  local name="$1" path="$2" status bytes
  sleep 1
  status="$(curl -q -sS --proto '=https' --proto-redir '=https' --connect-timeout 10 --max-time 30 \
    -o "$work/$name.raw" -w '%{http_code}' \
    -H @"$work/header" -H 'Accept: application/json' "$BASE_URL/$path")"
  bytes="$(wc -c < "$work/$name.raw" | tr -d ' ')"
  if [[ "$status" != "200" ]]; then
    fail "$name: HTTP $status, $bytes bytes. Stopping; nothing more is requested and no fixture is written."
  fi
}

# check <name> <file> <kind>: the file is the kind of answer that was asked for. jq's own output is
# discarded, because a jq error message can quote the input.
#
# The file is stored byte for byte, so it must be what jq judged: exactly one JSON text, and no key
# given twice. jq keeps the last of two equal keys and reads a second text as a second input, and
# either would let bytes through that no check below has looked at.
check() {
  local name="$1" file="$2" kind="$3" texts as_sent as_read
  texts="$(jq -c 'type' "$file" 2> /dev/null | wc -l | tr -d ' ')" || texts=0
  # A repeated key is in the text as sent and gone from the value as read, so the two streams
  # differ in length.
  as_sent="$(jq -c --stream . "$file" 2> /dev/null | wc -l | tr -d ' ')" || as_sent=-1
  as_read="$(jq -c tostream "$file" 2> /dev/null | wc -l | tr -d ' ')" || as_read=-2
  if [[ "$texts" != "1" || "$as_sent" != "$as_read" ]]; then
    fail "$name: the answer is not one JSON text with each key given once. Stopping; no fixture is written."
  fi
  if ! jq -e -L "$script_dir" --arg form "$LEGAL_FORM" -f "$script_dir/check-$kind.jq" "$file" > /dev/null 2>&1; then
    fail "$name: the answer is not a well-formed $kind answer. Stopping; no fixture is written."
  fi
}

# stage <name> <endpoint> <kind>: checks a fetched response and puts what will be committed, with its
# source line, in $work/staged. A page is reduced first, and the reduced page is checked again.
stage() {
  local name="$1" endpoint="$2" kind="$3" sha bytes rows source note
  sha="$(sha256sum "$work/$name.raw" | cut -d' ' -f1)"
  bytes="$(wc -c < "$work/$name.raw" | tr -d ' ')"

  if [[ "$kind" == "count" && "$bytes" -gt "$MAX_COUNT_BYTES" ]]; then
    fail "$name: a count answer of $bytes bytes. Stopping; it is not read and no fixture is written."
  fi
  check "$name" "$work/$name.raw" "$kind"

  if [[ "$kind" == "page" ]]; then
    jq -f "$script_dir/reduce-full-page.jq" "$work/$name.raw" > "$work/$name.reduced" 2> /dev/null \
      || fail "$name: the reduction failed. Stopping; no fixture is written."
    check "$name" "$work/$name.reduced" "reduced-page"
    mv "$work/$name.reduced" "$work/staged/$name.json"
    rows="$(jq -r '.jes | length' "$work/staged/$name.json" 2> /dev/null)"
    source='Källa: SCB, egen bearbetning'
    note='Reduced by tools/scb-afr-recording/reduce-full-page.jq before it was written here: the values of tel, epost and every postAdress field are replaced, key and JSON type kept, null kept as null. The SHA-256 is of the response as SCB sent it, which is not stored.'
  else
    cp "$work/$name.raw" "$work/staged/$name.json"
    rows="$(jq -r 'if type == "array" then length else 1 end' "$work/staged/$name.json" 2> /dev/null)"
    source='Källa: SCB'
    note='Stored byte for byte as SCB sent it.'
  fi

  printf '%s\n\nSource: Statistiska centralbyrån (SCB), API för Företagsregistret (API-nyckel), %s\nEndpoint: GET %s\nRecorded: %s (UTC)\nSHA-256 of the response: %s\n%s\n' \
    "$source" "$BASE_URL" "$endpoint" "$recorded_on" "$sha" "$note" > "$work/staged/$name.source.txt"

  echo "$name: HTTP 200, $bytes bytes, $rows rows, sha256 $sha ($kind)"
}

record() {
  local name="$1" path="$2" kind="$3"
  fetch "$name" "$path"
  stage "$name" "/v1/${path%%&cursorId=*}" "$kind"
}

record api-info                 'api-info'                                                  api-info
record jurformkoder             'kodtabeller/jurformkoder'                                  code-table
record kommunkoder              'kodtabeller/kommunkoder'                                   code-table
record ftgstatkoder             'kodtabeller/ftgstatkoder'                                  code-table
record reklamsparrtypkoder      'kodtabeller/reklamsparrtypkoder'                           code-table
record telefonsparrtypkoder     'kodtabeller/telefonsparrtypkoder'                          code-table
record epostsparrtypkoder       'kodtabeller/epostsparrtypkoder'                            code-table
record register-count           'juridiskaenheter/count'                                    count
record "form-$LEGAL_FORM-count" "juridiskaenheter/juridiskform/$LEGAL_FORM/count"           count
record "form-$LEGAL_FORM-full"  "juridiskaenheter/juridiskform/$LEGAL_FORM/full?limit=5000" page

# Two consecutive small pages, so the tests walk a real cursor. The cursor is read from the checked,
# reduced page and must be a whole number.
record "form-$LEGAL_FORM-page-1" "juridiskaenheter/juridiskform/$LEGAL_FORM/full?limit=5" page
cursor="$(jq -r '.pagination.nextCursorId' "$work/staged/form-$LEGAL_FORM-page-1.json" 2> /dev/null)"
[[ "$cursor" =~ ^[0-9]{1,10}$ ]] || fail "form-$LEGAL_FORM-page-1: no usable cursor. Stopping; no fixture is written."
record "form-$LEGAL_FORM-page-2" "juridiskaenheter/juridiskform/$LEGAL_FORM/full?limit=5&cursorId=$cursor" page

# Everything was fetched and checked. Only now does anything reach the repository.
mkdir -p "$out_dir"
mv "$work"/staged/* "$out_dir"/

echo "Done. Raw responses were held in a temp directory that is now removed."
