#!/usr/bin/env bash
# Records the SCB API-key API responses the company-register tests run on. See README.md.
#
# The key never reaches a command line, an environment variable, a log or this script's output: it is
# read from a file into a header file inside a private temp directory, curl reads that file, and the
# directory is removed on exit. The script prints, per call, the HTTP status, the byte count, the row
# count and the SHA-256 of the raw response. It never prints a response body, and it writes a body
# into the repository only after the reduction in reduce-full-page.jq has run on it.
set -euo pipefail

BASE_URL='https://apiafr.scb.se/v1'
LEGAL_FORM='84' # Regioner: public bodies, a few dozen entities. Never 10, 91, 21, 31 or 49.

key_file="${SCB_AFR_KEY_FILE:-$HOME/.jbl-escrow/scb-afr-api-key.txt}"
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$script_dir/../.." && pwd)"
out_dir="$repo_root/tests/Jobbliggaren.Application.UnitTests/CompanyRegister/Fixtures/scb-afr"

if [[ ! -s "$key_file" ]]; then
  echo "Key file missing or empty: $key_file" >&2
  exit 2
fi

case "$(cd "$(dirname "$key_file")" && pwd)/" in
  "$repo_root"/*) echo "The key file must live outside the repository." >&2; exit 2 ;;
esac

# SCB's API is down for half an hour from 04:00 every night, and SCB does not name the time zone.
# The window below covers 04:00 in UTC and in Swedish time, winter and summer.
hour_minute="$(date -u +%H%M)"
if [[ "$hour_minute" > "0144" && "$hour_minute" < "0446" ]]; then
  echo "Refusing to call SCB between 01:45 and 04:45 UTC (its nightly maintenance window)." >&2
  exit 2
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
chmod 700 "$work"

{ printf 'X-API-Key: '; tr -d '\r\n' < "$key_file"; printf '\n'; } > "$work/header"
mkdir -p "$out_dir"
recorded_on="$(date -u +%Y-%m-%d)"

# fetch <name> <path-and-query>: one GET into $work/<name>.raw. Stops the whole recording on any
# status but 200, and prints nothing from the body.
fetch() {
  local name="$1" path="$2" status bytes
  sleep 1
  status="$(curl -sS -o "$work/$name.raw" -w '%{http_code}' \
    -H @"$work/header" -H 'Accept: application/json' "$BASE_URL/$path")"
  bytes="$(wc -c < "$work/$name.raw" | tr -d ' ')"
  if [[ "$status" != "200" ]]; then
    echo "$name: HTTP $status, $bytes bytes. Stopping; nothing more is requested." >&2
    exit 1
  fi
  jq -e . "$work/$name.raw" > /dev/null
}

# publish <name> <endpoint> <rows-jq> <mode>: moves a response into the repository, verbatim or
# reduced, with its source line beside it.
publish() {
  local name="$1" endpoint="$2" rows_jq="$3" mode="$4" sha rows bytes source reduction
  sha="$(sha256sum "$work/$name.raw" | cut -d' ' -f1)"
  bytes="$(wc -c < "$work/$name.raw" | tr -d ' ')"
  rows="$(jq -r "$rows_jq" "$work/$name.raw")"

  if [[ "$mode" == "reduced" ]]; then
    jq -f "$script_dir/reduce-full-page.jq" "$work/$name.raw" > "$out_dir/$name.json"
    source='Källa: SCB, egen bearbetning'
    reduction='Reduced by tools/scb-afr-recording/reduce-full-page.jq before it was written here: the values of tel, epost and every postAdress field are replaced, key and JSON type kept, null kept as null. The SHA-256 is of the response as SCB sent it, which is not stored.'
  else
    cp "$work/$name.raw" "$out_dir/$name.json"
    source='Källa: SCB'
    reduction='Stored byte for byte as SCB sent it.'
  fi

  printf '%s\n\nSource: Statistiska centralbyrån (SCB), API för Företagsregistret (API-nyckel), %s\nEndpoint: GET %s\nRecorded: %s (UTC)\nSHA-256 of the response: %s\n%s\n' \
    "$source" "$BASE_URL" "$endpoint" "$recorded_on" "$sha" "$reduction" > "$out_dir/$name.source.txt"

  echo "$name: HTTP 200, $bytes bytes, $rows rows, sha256 $sha ($mode)"
}

record() {
  local name="$1" path="$2" rows_jq="$3" mode="$4"
  fetch "$name" "$path"
  publish "$name" "/v1/${path%%&cursorId=*}" "$rows_jq" "$mode"
}

record api-info                 'api-info'                                              '1'      verbatim
record jurformkoder             'kodtabeller/jurformkoder'                              'length' verbatim
record kommunkoder              'kodtabeller/kommunkoder'                               'length' verbatim
record ftgstatkoder             'kodtabeller/ftgstatkoder'                              'length' verbatim
record reklamsparrtypkoder      'kodtabeller/reklamsparrtypkoder'                       'length' verbatim
record telefonsparrtypkoder     'kodtabeller/telefonsparrtypkoder'                      'length' verbatim
record epostsparrtypkoder       'kodtabeller/epostsparrtypkoder'                        'length' verbatim
record register-count           'juridiskaenheter/count'                                '1'      verbatim
record "form-$LEGAL_FORM-count" "juridiskaenheter/juridiskform/$LEGAL_FORM/count"       '1'      verbatim
record "form-$LEGAL_FORM-full"  "juridiskaenheter/juridiskform/$LEGAL_FORM/full?limit=5000" '.jes | length' reduced

# Two consecutive small pages, so the tests walk a real cursor.
fetch "form-$LEGAL_FORM-page-1" "juridiskaenheter/juridiskform/$LEGAL_FORM/full?limit=5"
cursor="$(jq -e -r '.pagination.nextCursorId | select(type == "number")' "$work/form-$LEGAL_FORM-page-1.raw")"
publish "form-$LEGAL_FORM-page-1" "/v1/juridiskaenheter/juridiskform/$LEGAL_FORM/full?limit=5" '.jes | length' reduced
record "form-$LEGAL_FORM-page-2" "juridiskaenheter/juridiskform/$LEGAL_FORM/full?limit=5&cursorId=$cursor" '.jes | length' reduced

echo "Done. Raw responses were held in a temp directory that is now removed."
