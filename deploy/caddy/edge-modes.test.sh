#!/usr/bin/env bash
# The edge's two environment seams, measured on a built image (#1768, ADR 0154).
#
#   bash deploy/caddy/edge-modes.test.sh <caddy image>
#
# SITE_ADMISSION: the gate stands unless the value is exactly `open`. SITE_ALIASES: `apex` adds the
# www and dev. 308 sites, on both schemes. Each admission case runs in a fresh
# container on the shipped Caddyfile's adapted config, with ONE change: the TLS issuer becomes
# Caddy's internal CA, so no ACME request leaves the sandbox. The script asserts that the HTTP app
# it runs is byte-equal to the shipped one, so the route tree under test is the one that ships.
# Nothing here reaches a remote host; the upstream is a `caddy respond` stub named `web`.
set -euo pipefail
export MSYS_NO_PATHCONV=1

image=${1:?pass the caddy image to test}
id="edge-modes-$$-$RANDOM"
scratch=$(mktemp -d)
# Native jq and docker cp on a Windows workstation cannot open an MSYS path.
if command -v cygpath >/dev/null 2>&1; then scratch=$(cygpath -m "$scratch"); fi
network_created=0
owned=()
failures=0

cleanup() {
  local c
  for c in "${owned[@]}"; do docker rm -f "$c" >/dev/null 2>&1 || true; done
  if [ "$network_created" = 1 ]; then docker network rm "$id" >/dev/null 2>&1 || true; fi
  rm -rf "$scratch"
}
trap cleanup EXIT

fail() { echo "FAIL: $*" >&2; failures=$((failures + 1)); }
pass() { echo "ok: $*"; }

SITE=edge.test
HSTS='strict-transport-security: max-age=31536000'
MARKER='x-edge-stub: upstream'
USER_NAME=probe
PASSWORD=synthetic-only
HASH=$(docker run --rm --network none --entrypoint caddy "$image" hash-password --plaintext "$PASSWORD")

base_env=(-e "SITE_HOST=$SITE" -e ACME_EMAIL=probe@example.com
  -e ACME_CA=https://acme.invalid/directory
  -e "BASIC_AUTH_USER=$USER_NAME" -e "BASIC_AUTH_HASH=$HASH")

# adapt <out> [docker -e args...] — the shipped Caddyfile's JSON for one environment. Captured and
# judged on its exit code, never through a pipe.
adapt() {
  local out=$1; shift
  docker run --rm --network none "${base_env[@]}" "$@" --entrypoint caddy "$image" \
    adapt --config /etc/caddy/Caddyfile >"$out" 2>"$out.err"
}

# must_adapt — adapt, and stop the run if the shipped config does not load at all: every check
# after it would otherwise compare empty files and pass.
must_adapt() {
  adapt "$@" || { echo "FAIL: caddy adapt refused ${*:2}: $(tail -1 "$1.err")" >&2; exit 1; }
}

hosts_of() {
  jq -c '[.apps.http.servers[].routes[].match[]?.host[]?] | unique' "$1"
}

# --- Static: the admission value never enters the parsed configuration ----------------------
must_adapt "$scratch/unset.json"
must_adapt "$scratch/basic_auth.json" -e SITE_ADMISSION=basic_auth
must_adapt "$scratch/open.json" -e SITE_ADMISSION=open
if cmp -s "$scratch/unset.json" "$scratch/basic_auth.json" && cmp -s "$scratch/unset.json" "$scratch/open.json"; then
  pass "adapt output is identical for unset, basic_auth and open"
else
  fail "adapt output differs by SITE_ADMISSION — the value reached the parsed config"
fi
gate=$(jq -c '[.. | objects | select(.handler? == "authentication")] | length' "$scratch/unset.json")
[ "$gate" = 1 ] && pass "exactly one authentication handler" || fail "authentication handlers: $gate"

# --- Static: aliases only for the exact name `apex` ------------------------------------------
must_adapt "$scratch/aliases-none.json" -e SITE_ALIASES=none
none_hosts=$(hosts_of "$scratch/aliases-none.json")
[ "$none_hosts" = "[\"$SITE\"]" ] && pass "SITE_ALIASES=none serves $SITE alone" || fail "none hosts: $none_hosts"
for v in UNSET '*' 'a*' '?pex'; do
  if [ "$v" = UNSET ]; then must_adapt "$scratch/a.json"; else must_adapt "$scratch/a.json" -e "SITE_ALIASES=$v"; fi
  if cmp -s "$scratch/a.json" "$scratch/aliases-none.json"; then pass "SITE_ALIASES=[$v] adapts exactly as none"
  else fail "SITE_ALIASES=[$v] differs from none"; fi
done
must_adapt "$scratch/aliases-apex.json" -e SITE_ALIASES=apex
apex_hosts=$(hosts_of "$scratch/aliases-apex.json")
[ "$apex_hosts" = "[\"dev.$SITE\",\"$SITE\",\"www.$SITE\"]" ] && pass "SITE_ALIASES=apex adds www and dev." || fail "apex hosts: $apex_hosts"
if adapt "$scratch/apx.json" -e SITE_ALIASES=apx; then fail "SITE_ALIASES=apx adapted; the runbook preflight assumes it refuses"
else pass "an unknown alias name refuses to adapt (the runbook preflight's case)"; fi

# --- Static: a challenge-mode glob selects nothing, so both challenges stay live --------------
must_adapt "$scratch/challenge-both.json" -e ACME_CHALLENGE_MODE=both
if grep -q '"challenges"' "$scratch/challenge-both.json"; then fail "mode both disables a challenge"
else pass "mode both leaves both challenges live"; fi
for v in UNSET '*' 'b*'; do
  if [ "$v" = UNSET ]; then must_adapt "$scratch/c.json"; else must_adapt "$scratch/c.json" -e "ACME_CHALLENGE_MODE=$v"; fi
  if cmp -s "$scratch/c.json" "$scratch/challenge-both.json"; then pass "ACME_CHALLENGE_MODE=[$v] adapts exactly as both"
  else fail "ACME_CHALLENGE_MODE=[$v] differs from both"; fi
done

for admission in UNSET basic_auth open; do
  for aliases in UNSET none apex; do
    args=()
    [ "$admission" = UNSET ] || args+=(-e "SITE_ADMISSION=$admission")
    [ "$aliases" = UNSET ] || args+=(-e "SITE_ALIASES=$aliases")
    must_adapt "$scratch/combo.json" "${args[@]}"
  done
done
pass "every combination of SITE_ADMISSION and SITE_ALIASES adapts"

# --- Runtime -------------------------------------------------------------------------------
docker network create "$id" >/dev/null; network_created=1
stub="$id-web"; owned+=("$stub")
cat >"$scratch/upstream.Caddyfile" <<'STUB'
:3000 {
  header X-Edge-Stub upstream
  header Strict-Transport-Security "max-age=31536000"
  header Cross-Origin-Opener-Policy "same-origin"
  header Cross-Origin-Resource-Policy "same-origin"
  redir /oversikt /logga-in 307
  respond upstream 200
}
STUB
docker run -d --name "$stub" --network "$id" --network-alias web \
  --mount "type=bind,source=$scratch/upstream.Caddyfile,target=/etc/caddy/upstream.Caddyfile,readonly" \
  --entrypoint caddy "$image" run --config /etc/caddy/upstream.Caddyfile >/dev/null

# run_edge <name> <aliases> [docker -e args...] — sets PORT to the published 443 port. Not called in
# a command substitution: a subshell would lose the failure count and the cleanup list.
run_edge() {
  local name=$1 aliases=$2; shift 2
  local shipped="$scratch/$name.shipped.json" test_cfg="$scratch/$name.test.json"
  must_adapt "$shipped" -e "SITE_ALIASES=$aliases"
  jq '.apps.tls.automation.policies = [{"issuers": [{"module": "internal"}]}]' "$shipped" >"$test_cfg"
  if ! cmp -s <(jq -S .apps.http "$shipped") <(jq -S .apps.http "$test_cfg"); then
    fail "$name: the issuer swap changed apps.http"
  fi
  owned+=("$name")
  docker create --name "$name" --network "$id" -p 127.0.0.1::443 -p 127.0.0.1::80 \
    "${base_env[@]}" -e "SITE_ALIASES=$aliases" "$@" --entrypoint caddy "$image" \
    run --config /etc/caddy/test.json >/dev/null
  docker cp -q "$test_cfg" "$name:/etc/caddy/test.json"
  docker start "$name" >/dev/null
  PORT=$(docker port "$name" 443/tcp | head -1 | sed 's/.*://')
  PORT_HTTP=$(docker port "$name" 80/tcp | head -1 | sed 's/.*://')
  local i ready=0
  for i in $(seq 1 40); do
    if curl -sk -o "$scratch/body" --max-time 2 --connect-to "$SITE:443:127.0.0.1:$PORT" "https://$SITE/.well-known/acme-challenge/ready"; then
      ready=1; break
    fi
    sleep 0.25
  done
  [ "$ready" = 1 ] || fail "$name: the edge never answered"
}

# get <port> <host> <path> [curl args...] — response headers, lower-cased, CR stripped.
get() {
  local port=$1 host=$2 path=$3; shift 3
  # A transport failure yields no headers, so the caller's status check fails with a FAIL line
  # instead of set -e ending the run silently.
  { curl -sk -D - -o "$scratch/body" --max-time 20 --connect-to "$host:443:127.0.0.1:$port" "$@" "https://$host$path" || true; } \
    | tr -d '\r' | sed 's/^\([^:]*\):/\L\1:/'
}

# get_http <port> <host> <path> [curl args...] — the same over plain HTTP on the published port 80.
get_http() {
  local port=$1 host=$2 path=$3; shift 3
  { curl -s -D - -o "$scratch/body" --max-time 20 --connect-to "$host:80:127.0.0.1:$port" "$@" "http://$host$path" || true; } \
    | tr -d '\r' | sed 's/^\([^:]*\):/\L\1:/'
}

no_hsts() {
  local count
  count=$(grep -ci '^strict-transport-security:' <<<"$1" || true)
  [ "$count" = 0 ] && return 0
  echo "HSTS fields=$count over plain HTTP, expected none" >&2
  return 1
}

one_hsts() {
  local count
  count=$(grep -ci '^strict-transport-security:' <<<"$1" || true)
  [ "$count" = 1 ] && grep -qx "$HSTS" <<<"$1" && return 0
  echo "HSTS fields=$count, expected exactly 1 with host-only value" >&2
  return 1
}
# One COOP and one CORP, no Via. COOP is same-origin everywhere; CORP is same-origin unless the caller
# passes the value the route is meant to carry (`cross-origin` for the image and manifest routes, ADR 0163
# Amendment 2026-10-11). The upstream stub sends same-origin COOP and CORP on EVERY path, including the
# image routes, so a response that kept the upstream's copy would show two CORP fields or the wrong value.
isolated() {
  local want=${2:-same-origin} coop corp via
  coop=$(grep -ci '^cross-origin-opener-policy:' <<<"$1" || true)
  corp=$(grep -ci '^cross-origin-resource-policy:' <<<"$1" || true)
  via=$(grep -ci '^via:' <<<"$1" || true)
  [ "$coop" = 1 ] && [ "$corp" = 1 ] && [ "$via" = 0 ] \
    && grep -qx 'cross-origin-opener-policy: same-origin' <<<"$1" \
    && grep -qx "cross-origin-resource-policy: $want" <<<"$1" && return 0
  echo "COOP fields=$coop CORP fields=$corp Via fields=$via, expected 1, 1 and 0 with COOP same-origin and CORP $want" >&2
  return 1
}
status_of() { head -1 <<<"$1" | awk '{print $2}'; }

check_running() {
  [ "$(docker inspect -f '{{.State.Running}}' "$1")" = true ] && pass "$1: still running" || fail "$1: the edge stopped"
}

case_no=0
for value in UNSET basic_auth open Open OPEN ' open' 'open ' opne 'o*' '?pen' '*' 'open x' 'open basic_auth' '' \
  'x" == "x' '" == "" ? false : "'; do
  case_no=$((case_no + 1))
  name="$id-a$case_no"
  if [ "$value" = UNSET ]; then run_edge "$name" none; else run_edge "$name" none -e "SITE_ADMISSION=$value"; fi
  port=$PORT
  h=$(get "$port" "$SITE" /)
  if [ "$value" = open ]; then
    [ "$(status_of "$h")" = 200 ] && grep -qx "$MARKER" <<<"$h" && one_hsts "$h" && isolated "$h" \
      && pass "[$value] 200 from upstream, no credentials, HSTS, isolation, no Via" || fail "[$value] expected 200 from upstream: $(status_of "$h")"
  else
    [ "$(status_of "$h")" = 401 ] && grep -qi '^www-authenticate: basic' <<<"$h" && one_hsts "$h" && isolated "$h" \
      && ! grep -qx "$MARKER" <<<"$h" \
      && pass "[$value] 401 Basic with HSTS, upstream not reached" || fail "[$value] expected the gate: $(status_of "$h")"
  fi
  h=$(get "$port" "$SITE" /opengraph-image)
  if [ "$value" = open ]; then expected=200; else expected=401; fi
  [ "$(status_of "$h")" = "$expected" ] && isolated "$h" cross-origin \
    && pass "[$value] /opengraph-image: $expected with one CORP, cross-origin" || fail "[$value] /opengraph-image: $(status_of "$h")"
  h=$(get "$port" "$SITE" /.well-known/acme-challenge/x)
  [ "$(status_of "$h")" = 404 ] && one_hsts "$h" && isolated "$h" && ! grep -qx "$MARKER" <<<"$h" \
    && pass "[$value] ACME prefix answered at the edge: 404 with HSTS and isolation" || fail "[$value] ACME prefix: $(status_of "$h")"
  check_running "$name"
  docker rm -f "$name" >/dev/null
done

# The gate admits, not only refuses.
name="$id-cred"; run_edge "$name" none; port=$PORT
h=$(get "$port" "$SITE" / -u "$USER_NAME:$PASSWORD")
[ "$(status_of "$h")" = 200 ] && grep -qx "$MARKER" <<<"$h" && one_hsts "$h" && pass "gated edge admits the credential" || fail "credential refused: $(status_of "$h")"
docker rm -f "$name" >/dev/null

name="$id-hsts"; run_edge "$name" apex -e SITE_ADMISSION=open; port=$PORT
for path in / /api/health /oversikt; do
  expected=200; [ "$path" != /oversikt ] || expected=307
  h=$(get "$port" "$SITE" "$path")
  [ "$(status_of "$h")" = "$expected" ] && one_hsts "$h" && isolated "$h" && pass "open $path: $expected, exactly one HSTS, isolation, no Via" || fail "open $path: status=$(status_of "$h")"
done
# CORP by route (ADR 0163 Amendment 2026-10-11): the routes that exist to be shown on other sites say
# `cross-origin`, everything else keeps `same-origin`. Look-alikes must NOT match: the pattern is anchored.
for path in /opengraph-image '/opengraph-image?0045498bc7eb3a85' /twitter-image /apple-icon /delningsbild '/delningsbild?v=1' /icon.svg \
  /favicon.ico /manifest.webmanifest /icons/icon-192.png /icons/icon-512.png /icons/icon-maskable-512.png; do
  h=$(get "$port" "$SITE" "$path")
  [ "$(status_of "$h")" = 200 ] && one_hsts "$h" && isolated "$h" cross-origin \
    && pass "open $path: one CORP, cross-origin" || fail "open $path: status=$(status_of "$h")"
done
for path in /opengraph-imagex /xopengraph-image /opengraph-image/extra /apple-icons /icon.svgx /favicon.icox \
  /manifest.webmanifest.json /robots.txt /sitemap.xml /jobb/123 /jobb/123/opengraph-image /jobb/123/twitter-image /jobb/123/apple-icon /jobb/123/icon.svg \
  /icons/icon-192.pngx /icons/icon-192.png/x /xicons/icon-192.png /jobb/icons/icon-192.png /icons/icon-193.png \
  /delningsbildx /xdelningsbild /delningsbild/ /delningsbild/x /jobb/123/delningsbild; do
  h=$(get "$port" "$SITE" "$path")
  [ "$(status_of "$h")" = 200 ] && isolated "$h" same-origin \
    && pass "open $path: one CORP, same-origin" || fail "open $path: status=$(status_of "$h")"
done
h=$(curl -s -D - -o "$scratch/body" --max-time 5 --connect-to "$SITE:80:127.0.0.1:$PORT_HTTP" "http://$SITE/p?q=1" | tr -d '\r' | sed 's/^\([^:]*\):/\L\1:/')
count=$(grep -ci '^strict-transport-security:' <<<"$h" || true)
[ "$(status_of "$h")" = 308 ] && [ "$count" = 0 ] && grep -qx "location: https://$SITE/p?q=1" <<<"$h" && pass "HTTP redirect: 308, no HSTS, path/query retained" || fail "HTTP redirect: status=$(status_of "$h") HSTS=$count"
docker rm -f "$name" >/dev/null

# Aliases at runtime, admission unset: the redirects carry HSTS, keep path and query, never proxy.
name="$id-apex"; run_edge "$name" apex; port=$PORT
h=$(get "$port" "www.$SITE" '/p?q=1')
[ "$(status_of "$h")" = 308 ] && grep -qx "location: https://$SITE/p?q=1" <<<"$h" && one_hsts "$h" \
  && ! grep -qx "$MARKER" <<<"$h" && pass "www 308 to the apex, path and query kept, HSTS" || fail "www: $(status_of "$h") $(grep '^location' <<<"$h" || true)"
h=$(get "$port" "dev.$SITE" '/p?q=1')
[ "$(status_of "$h")" = 308 ] && grep -qx "location: https://$SITE/p?q=1" <<<"$h" && one_hsts "$h" \
  && ! grep -qx "$MARKER" <<<"$h" && pass "dev. 308 to the apex, path and query kept, HSTS" || fail "dev.: $(status_of "$h") $(grep '^location' <<<"$h" || true)"
h=$(get "$port" "www.$SITE" '/p?q=1' -H "Host: WWW.$SITE:443")
grep -qx "location: https://$SITE/p?q=1" <<<"$h"   && pass "the redirect target is SITE_HOST, never the request's Host" || fail "Host-derived location: $(grep '^location' <<<"$h" || true)"
# Plain HTTP on the aliases: ONE hop straight to the apex, never via https://<alias> first, and no
# HSTS (RFC 6797 §7.2). The ACME prefix is not proxied there either. That is all these lines show:
# a local run has no pending HTTP-01 challenge, so they prove nothing about answering a live one.
for alias in www dev; do
  h=$(get_http "$PORT_HTTP" "$alias.$SITE" '/p?q=1')
  [ "$(status_of "$h")" = 308 ] && grep -qx "location: https://$SITE/p?q=1" <<<"$h" && no_hsts "$h" \
    && ! grep -qx "$MARKER" <<<"$h" && pass "http://$alias. 308 straight to the apex, path and query kept, no HSTS" \
    || fail "http://$alias.: $(status_of "$h") $(grep '^location' <<<"$h" || true)"
  h=$(get_http "$PORT_HTTP" "$alias.$SITE" /.well-known/acme-challenge/x)
  [ -n "$(status_of "$h")" ] && ! grep -qx "$MARKER" <<<"$h" && no_hsts "$h" \
    && pass "http://$alias. ACME prefix answered at the edge ($(status_of "$h")), no HSTS" || fail "http://$alias. ACME prefix: $(status_of "$h")"
done
h=$(get_http "$PORT_HTTP" "www.$SITE" '/p?q=1' -H "Host: WWW.$SITE:80")
grep -qx "location: https://$SITE/p?q=1" <<<"$h" && pass "the http redirect target is SITE_HOST, never the request's Host" || fail "Host-derived http location: $(grep '^location' <<<"$h" || true)"
h=$(get "$port" "$SITE" /)
[ "$(status_of "$h")" = 401 ] && pass "aliases leave admission alone: apex still 401" || fail "apex with aliases: $(status_of "$h")"
rc=0
curl -sk -o "$scratch/body" --max-time 5 --connect-to "unknown.test:443:127.0.0.1:$port" https://unknown.test/ 2>/dev/null || rc=$?
case $rc in
  0) fail "a name the edge does not serve completed a TLS handshake" ;;
  7|28) fail "the unknown-SNI probe never reached the edge (curl exit $rc)" ;;
  *) pass "an unknown SNI is not served (curl exit $rc)" ;;
esac
check_running "$name"
docker rm -f "$name" >/dev/null

# M-5a: Caddy's own 503 while web is down carries HSTS, in both modes (ADR 0154 §5 C6). Gated, an
# anonymous request still meets the 401 first; the credential reaches the 503.
name="$id-503g"; run_edge "$name" none; port_gated=$PORT
name_open="$id-503o"; run_edge "$name_open" none -e SITE_ADMISSION=open; port_open=$PORT
docker stop -t 1 "$stub" >/dev/null
# Past health_interval + health_timeout, so the active check has marked web down: before that a
# request fails its dial and reads 502, after it Caddy answers 503 without dialling.
sleep 9
h=$(get "$port_gated" "$SITE" /)
[ "$(status_of "$h")" = 401 ] && one_hsts "$h" && pass "gated edge, web down, anonymous: 401 with HSTS" || fail "gated, web down: $(status_of "$h")"
h=$(get "$port_gated" "$SITE" / -u "$USER_NAME:$PASSWORD")
[ "$(status_of "$h")" = 503 ] && one_hsts "$h" && isolated "$h" && pass "gated edge, web down, past the gate: 503 with HSTS and isolation" || fail "gated past the gate, web down: $(status_of "$h")"
h=$(get "$port_open" "$SITE" /)
[ "$(status_of "$h")" = 503 ] && one_hsts "$h" && isolated "$h" && pass "open edge, web down: 503 with HSTS and isolation" || fail "open, web down: $(status_of "$h")"

# Gate N-1 on the same open edge: a 5xx Caddy answers itself writes `http.log.error` with the
# request, and the value of every key the global filter acts on must be gone from it, with the header
# map. The keys come from the config this container runs, whatever the action, so each one is proven
# at runtime; the floor below keeps a key that matters from leaving the list and the arm together.
# Each key is sent twice, once as a `.`-joined list, the two forms the app writes (#2294). `keep` is
# the control that proves the line was read at all, and the request field set is pinned whole.
filtered=$(jq -r '.logging.logs.default.encoder.fields["request>uri"].actions[]? | .parameter' "$scratch/$name_open.test.json" | tr -d '\r')
floor="token email occupationGroup occupationName parkedOccupationGroup parkedOccupationName"
for key in $floor; do
  grep -qxF "$key" <<<"$filtered" || fail "N-1: the global filter no longer acts on $key"
done
query="keep=n1-control"
for key in $(printf '%s\n' $filtered $floor | sort -u); do
  query="$query&$key=n1-scrubbed.n1-scrubbed&$key=n1-scrubbed"
done
get "$port_open" "$SITE" "/bekrafta-epost?$query" -H "Referer: https://$SITE/bekrafta-epost?$query" >/dev/null
docker logs "$name_open" >"$scratch/n1.log" 2>&1
errors=$(grep -c 'http.log.error' "$scratch/n1.log" || true)
leaked=$(grep -c 'n1-scrubbed' "$scratch/n1.log" || true)
control=$(grep 'http.log.error' "$scratch/n1.log" | grep -c 'n1-control' || true)
fields=$(grep 'http.log.error' "$scratch/n1.log" | grep 'n1-control' | head -1 | jq -c '.request | keys' 2>/dev/null | tr -d '\r' || true)
[ "$errors" -ge 1 ] && [ "$control" -ge 1 ] && [ "$leaked" = 0 ] \
  && [ "$fields" = '["client_ip","host","method","proto","remote_ip","remote_port","tls","uri"]' ] \
  && pass "N-1: the 5xx log entry keeps no filtered value and no header map" \
  || fail "N-1: errors=$errors control=$control leaked=$leaked fields=$fields"
docker rm -f "$name" "$name_open" >/dev/null

if [ "$failures" -gt 0 ]; then echo "$failures check(s) failed"; exit 1; fi
echo "all edge-mode checks passed"
