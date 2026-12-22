#!/usr/bin/env bash
#
# Fixture tests for jobbliggaren-reconcile.sh (#1238, #1295).
#
# Run:  bash deploy/systemd/jobbliggaren-reconcile.test.sh
#
# WHAT RUNS FOR REAL AND WHAT IS STUBBED. The wrapper needs a daemon, a registry and root, so `docker`
# is a stub backed by files: a registry (tags → digests, digests → record bytes), a local image store
# (references → image ids, the way `docker image inspect` answers), compose's resolved model, and the
# containers an `up` leaves running. The verifier is a stub that knows which commit each digest was
# "built from". Everything else is the real code: the wrapper, the record tool it reads releases with,
# and the runtime-id helper the secrets gate measures with.
#
# THE ORDERING PROPERTIES ARE THE POINT, and an ordering cannot be seen on a happy path. Markers make
# the never-happened assertable: a record copied out before its identity verified, an image tagged
# `:applied` before every image verified, an image RUN before it verified, a receipt written for an
# apply that did not measurably happen.
#
# THREE OUTCOMES, NEVER COLLAPSED: 0 applied · 1 refused · 2 could not answer.

set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
readonly SUT="$script_dir/jobbliggaren-reconcile.sh"
readonly RECORD_TOOL_SRC="$script_dir/jobbliggaren-release-record.sh"
for f in "$SUT" "$RECORD_TOOL_SRC" "$script_dir/jobbliggaren-runtime-ids.sh"; do
  [ -f "$f" ] || {
    echo "missing script under test: $f" >&2
    exit 1
  }
done

TMPROOT=$(mktemp -d)
readonly TMPROOT
trap 'rm -rf "$TMPROOT"' EXIT
readonly BIN="$TMPROOT/bin" REG="$TMPROOT/registry" TOOLS="$TMPROOT/tools" CHECKOUT="$TMPROOT/checkout"
readonly SECRETS="$TMPROOT/secrets" API_SECRETS="$TMPROOT/api-secrets" WORKER_SECRETS="$TMPROOT/worker-secrets"
readonly VAR="$TMPROOT/var" ETC="$TMPROOT/etc"
mkdir -p "$BIN" "$REG" "$TOOLS" "$CHECKOUT/deploy/redis" "$VAR" "$ETC"

pass=0
fail=0
# Two platform-dependent skips (#1295): a mode case needs a filesystem honouring chmod, a group case an
# account in more than one group. CI turns each into an error via its own flag.
skipped=0

# --- the code under test, pointed at the fixtures ------------------------------------------------------
# THE ABSENCE PROOFS BELOW ARE FAIL-OPEN WITHOUT THESE: "no absolute docker path in the copy" is just as
# true of a source that never had one. Presence first, absence after.
for f in "$SUT" "$RECORD_TOOL_SRC" "$script_dir/jobbliggaren-runtime-ids.sh"; do
  grep -qF -- "/usr/bin/docker" "$f" || {
    echo "FIXTURE BROKEN: $f does not call docker by absolute path — the redirect proofs are vacuous" >&2
    exit 1
  }
done
readonly FIXTURE_SUT="$TOOLS/reconcile.sh" FIXTURE_IDS="$TOOLS/runtime-ids.sh"
readonly RECEIPT="$VAR/applied-release.env" STAMP="$VAR/stamp" PIN="$ETC/release-pin" ENVF="$CHECKOUT/deploy/.env"
grep -qxF 'readonly MIGRATE_OVERRIDE_PATTERN=/run/jobbliggaren-migrate.XXXXXX.json' "$SUT" || exit 1
grep -qxF 'readonly PREPARATION_UID=0' "$SUT" || exit 1
readonly FIXTURE_UID=$(id -u)
sed -e "s#^readonly CHECKOUT=.*#readonly CHECKOUT=$CHECKOUT#" \
  -e "s#^readonly COMPOSE_FILE=.*#readonly COMPOSE_FILE=$CHECKOUT/deploy/docker-compose.yml#" \
  -e "s#^readonly ENV_FILE=.*#readonly ENV_FILE=$ENVF#" \
  -e "s#^readonly VERIFIER=.*#readonly VERIFIER=$TOOLS/verify-image-attestation.sh#" \
  -e "s#^readonly RECORD_TOOL=.*#readonly RECORD_TOOL=$TOOLS/jobbliggaren-release-record.sh#" \
  -e "s#^readonly RETENTION=.*#readonly RETENTION=$TOOLS/retention.sh#" \
  -e "s#^readonly LOCK=.*#readonly LOCK=$TMPROOT/lock#" \
  -e "s#^readonly STAMP=.*#readonly STAMP=$STAMP#" \
  -e "s#^readonly RECEIPT=.*#readonly RECEIPT=$RECEIPT#" \
  -e "s#^readonly PIN_FILE=.*#readonly PIN_FILE=$PIN#" \
  -e "s#^readonly PREPARATION=.*#readonly PREPARATION=$VAR/identity-preparation.env#" \
  -e "s#^readonly PREPARATION_UID=.*#readonly PREPARATION_UID=$FIXTURE_UID#" \
  -e "s#^readonly MIGRATE_OVERRIDE_PATTERN=.*#readonly MIGRATE_OVERRIDE_PATTERN=$VAR/migrate.XXXXXX.json#" \
  -e "s#^readonly REDIS_SECRETS=.*#readonly REDIS_SECRETS=$TOOLS/redis-secrets.sh#" \
  -e "s#^readonly REDIS_POLICY=.*#readonly REDIS_POLICY=$TOOLS/redis-policy.py#" \
  -e "s#^readonly SECRETS_DIR=.*#readonly SECRETS_DIR=$SECRETS#" \
  -e "s#^readonly API_SECRETS_DIR=.*#readonly API_SECRETS_DIR=$API_SECRETS#" \
  -e "s#^readonly WORKER_SECRETS_DIR=.*#readonly WORKER_SECRETS_DIR=$WORKER_SECRETS#" \
  -e "s#^readonly RUNTIME_IDS=.*#readonly RUNTIME_IDS=$FIXTURE_IDS#" \
  -e "s#^readonly PYTHON=.*#readonly PYTHON=$TOOLS/python3#" \
  -e "s#/usr/bin/docker#docker#g" \
  "$SUT" >"$FIXTURE_SUT"
for want in "readonly SECRETS_DIR=$SECRETS" "readonly API_SECRETS_DIR=$API_SECRETS" \
  "readonly WORKER_SECRETS_DIR=$WORKER_SECRETS" "readonly RUNTIME_IDS=$FIXTURE_IDS" "readonly RECEIPT=$RECEIPT" \
  "readonly PIN_FILE=$PIN" "readonly CHECKOUT=$CHECKOUT" "readonly RECORD_TOOL=$TOOLS/jobbliggaren-release-record.sh" \
  "readonly PYTHON=$TOOLS/python3" "readonly PREPARATION=$VAR/identity-preparation.env" \
  "readonly PREPARATION_UID=$FIXTURE_UID" "readonly MIGRATE_OVERRIDE_PATTERN=$VAR/migrate.XXXXXX.json" \
  "readonly REDIS_SECRETS=$TOOLS/redis-secrets.sh" "readonly REDIS_POLICY=$TOOLS/redis-policy.py"; do
  grep -qxF "$want" "$FIXTURE_SUT" || {
    echo "FIXTURE BROKEN: redirect did not apply: $want — the suite would touch the host's real paths" >&2
    exit 1
  }
done
host_python=$(command -v python3 || true)
[ -n "$host_python" ] || {
  echo "FIXTURE BROKEN: no python3 on this host — the wrapper reads compose's model with it" >&2
  exit 1
}
# Python on Windows ends its lines with CRLF; the box's, like CI's, does not.
printf '#!/usr/bin/env bash\nset -o pipefail\n"%s" "$@" | tr -d "\\r"\n' "$host_python" >"$TOOLS/python3"
chmod +x "$TOOLS/python3"
sed -e "s#/usr/bin/docker#docker#g" "$RECORD_TOOL_SRC" >"$TOOLS/jobbliggaren-release-record.sh"
sed -e "s#/usr/bin/docker#docker#g" "$script_dir/jobbliggaren-runtime-ids.sh" >"$FIXTURE_IDS"
for f in "$FIXTURE_SUT" "$TOOLS/jobbliggaren-release-record.sh" "$FIXTURE_IDS"; do
  if grep -qF -- "/usr/bin/docker" "$f"; then
    echo "FIXTURE BROKEN: the docker redirect did not apply in $f" >&2
    exit 1
  fi
done
chmod +x "$FIXTURE_SUT" "$TOOLS/jobbliggaren-release-record.sh" "$FIXTURE_IDS"

# THE RIG MUST MEASURE WHAT IT CLAIMS: the ownership cases compare a directory's numeric owner against
# ids the stub returns, so stat and id must agree about a directory this process made.
probe_dir=$(mktemp -d "$TMPROOT/idprobe.XXX")
if [ "$(stat -c '%u %g' "$probe_dir")" != "$(id -u) $(id -g)" ]; then
  echo "FIXTURE BROKEN: stat and id disagree about who owns $probe_dir" >&2
  exit 1
fi
rm -rf "$probe_dir"

cat >"$TOOLS/retention.sh" <<'EOF'
#!/usr/bin/env bash
REG="__REG__"
RECEIPT="__RECEIPT__"
STAMP="__STAMP__"
[ "$*" = "--apply --compose-file __COMPOSE__ --receipt $RECEIPT --budget-seconds 60 --lock-fd 9" ] || exit 9
[ -e /proc/self/fd/9 ] || exit 9
count=0
[ ! -f "$REG/retention-calls" ] || count=$(wc -l <"$REG/retention-calls")
sha=$(sed -n 's/^JBL_RELEASE_SOURCE_SHA=//p' "$RECEIPT")
printf '%s stamp=%s\n' "$sha" "$([ -f "$STAMP" ] && echo yes || echo no)" >>"$REG/retention-calls"
printf 'retention %s\n' "$count" >>"$REG/docker-calls"
[ ! -f "$REG/retention-fail-$count" ]
EOF
sed -i -e "s#__REG__#$REG#g" -e "s#__RECEIPT__#$RECEIPT#g" -e "s#__STAMP__#$STAMP#g" \
  -e "s#__COMPOSE__#$CHECKOUT/deploy/docker-compose.yml#g" "$TOOLS/retention.sh"
chmod +x "$TOOLS/retention.sh"
# --- the verifier stub --------------------------------------------------------------------------------
mkdir -p "$REG/attested"
cat >"$TOOLS/verify-image-attestation.sh" <<EOF
#!/usr/bin/env bash
printf '%s\n' "\$*" >>"$REG/verifier-calls"
[ -f "$REG/verifier-cannot" ] && exit 2
d="\${1#*@}"
[ -f "$REG/attested/\$d" ] || exit 1
[ "\$#" -lt 2 ] || [ "\$(cat "$REG/attested/\$d")" = "\$2" ] || exit 1
exit 0
EOF
chmod +x "$TOOLS/verify-image-attestation.sh"

cat >"$TOOLS/redis-secrets.sh" <<'EOF'
#!/usr/bin/env bash
REG="__REG__"
[ -e /proc/self/fd/9 ] || exit 91
exec 7>>"__LOCK__"
if flock -n 7; then exit 91; fi
[ ! -f "$REG/policy-fails" ] || exit 1
case "$1" in
--check-images) [ "$(cat "$REG/policy-installed")" = candidate ] || exit 1 ;;
--check-transition)
  case "$(cat "$REG/policy-installed")" in candidate|predecessor) ;; *) exit 1 ;; esac ;;
--publish-policy)
  printf 'publish-policy\n' >>"$REG/preparation-order"
  printf candidate >"$REG/policy-installed"
  [ ! -f "$REG/policy-publish-ack-lost" ] || exit 1 ;;
*) exit 99 ;;
esac
cat "$REG/policy-installed"
EOF
sed -i -e "s#__REG__#$REG#g" -e "s#__LOCK__#$TMPROOT/lock#g" "$TOOLS/redis-secrets.sh"
cat >"$TOOLS/redis-policy.py" <<EOF
import fcntl, os, pathlib, sys
root = pathlib.Path('$REG')
assert sys.argv[1:4] == ['--lock-fd', '9', '--policy']
assert os.fstat(9).st_ino == pathlib.Path('$TMPROOT/lock').stat().st_ino
with open('$TMPROOT/lock') as other:
    try:
        fcntl.flock(other, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError:
        pass
    else:
        raise AssertionError('inherited lock not exclusive')
phase = sys.argv[4]
allowed = {'candidate', 'predecessor'} if phase == 'transition' else {phase}
assert not (root / 'policy-fails').exists()
assert (root / 'policy-installed').read_text() in allowed
assert (root / 'policy-active').read_text() in allowed
with (root / 'preparation-order').open('a') as output:
    output.write('verify-policy ' + phase + '\\n')
EOF

# --- the docker stub: a registry, a local store, compose and containers, all files -------------------------
cat >"$BIN/docker" <<'EOF'
#!/usr/bin/env bash
REG="__REG__"
key() { printf '%s' "$1" | tr '/:@' '___'; }
idof() { printf 'sha256:%s' "$(printf 'image-of-%s' "$1" | sha256sum | cut -d' ' -f1)"; }
printf '%s\n' "$*" >>"$REG/docker-calls"
mkdir -p "$REG/local" "$REG/tags" "$REG/blobs" "$REG/known" "$REG/running" "$REG/containers"
if [ "$1" = compose ]; then
  shift; [ "$1" = -f ] && shift 2
  while [ "${1:-}" = -f ]; do shift 2; done
  profile=""; [ "$1" = --profile ] && { profile="$2"; shift 2; }
  case "$1" in
  run)
    shift
    while [ "$#" -gt 0 ] && [ "$1" != migrate ]; do shift; done
    [ "$#" -ge 2 ] || exit 1
    shift
    operation=$1
    shift
    printf 'candidate-migrate %s\n' "$operation" >>"$REG/preparation-order"
    case "$operation" in
    identity-history)
      [ "$#" -eq 0 ] || exit 1
      [ ! -f "$REG/history-fails" ] || exit 1
      printf 'JBL_IDENTITY_HISTORY=%s\n' "$(cat "$REG/identity-history")" ;;
    bootstrap)
      [ "$#" -eq 4 ] && [ "$1" = --expect-history ] && [ "$3" = --expect-migrations ] || exit 1
      [ "$2" = 20260101000000_I ] && [ "$4" = 20261007074622_AddAccountAccessSuspension ] || exit 1
      printf '%s\n' "$@" >"$REG/bootstrap-arguments"
      [ ! -f "$REG/bootstrap-fails" ] || exit 1
      cp "$REG/candidate-identity" "$REG/identity-history"
      [ ! -f "$REG/bootstrap-ack-lost" ] || exit 1 ;;
    *) exit 99 ;;
    esac
    exit 0 ;;
  stop)
    printf 'drain\n' >>"$REG/preparation-order"
    touch "$REG/stopped-api" "$REG/stopped-worker"
    exit 0 ;;
  config)
    # What compose v5.5.1 printed for an unterminated quote in .env (security-auditor, 2026-10-04).
    if [ -f "$REG/compose-config-leaks" ]; then
      echo 'unterminated quoted value "SECRET-FROM-DOT-ENV' >&2
      [ "$(cat "$REG/compose-config-leaks")" = fail ] && exit 1
    fi
    case "$2 ${3:-}" in
    "--format json")
      # A real model carries values interpolated from .env; the sentinel under migrate stands for them.
      # A service compose would build has no `image` key at all.
      awk '($1 != "migrate-rewrap" && $1 != "cv-import-replay" && $1 != "company-register-set") || p' p="$profile" "$REG/compose-images" |
        awk 'BEGIN { printf "{\"name\": \"jobbliggaren-prod\", \"services\": {" }
          { img = ($2 == "") ? "" : sprintf("\"image\": \"%s\"", $2)
            env = ($1 == "migrate") ? "\"environment\": {\"POSTGRES_MASTER_PASSWORD\": \"SECRET-IN-COMPOSE-MODEL\"}" : ""
            printf "%s\"%s\": {%s%s%s}", (NR > 1 ? ", " : ""), $1, img, (img != "" && env != "" ? ", " : ""), env }
          END { print "}}" }' ;;
    --images*)
      # Compose 5.4.0 names a service's dependencies with it. Measured on the box, 2026-10-04:
      # `config --images api` printed the migrate, redis, postgres, api and redis images. These are
      # deploy/docker-compose.yml's depends_on, transitively, for the services this fixture declares.
      case "$3" in
      web) deps="redis api migrate postgres" ;;
      api) deps="migrate redis postgres" ;;
      worker) deps="migrate postgres redis" ;;
      migrate) deps="postgres" ;;
      *) deps="" ;;
      esac
      for s in "$3" $deps; do awk -v s="$s" '$1 == s { print $2 }' "$REG/compose-images"; done ;;
    *) echo "stub: unexpected compose config $*" >&2; exit 99 ;;
    esac
    exit 0 ;;
  up)
    printf '%s\n' "$*" >"$REG/up-args"
    # api's bind source as `up` met it: create_host_path is false, so an absent one refuses api's start.
    if [ -d "__API_SECRETS__" ] && [ ! -L "__API_SECRETS__" ]; then echo present; else echo absent; fi >"$REG/up-saw-api-secrets"
    # The worker's, for the same reason (#1981 PR 4).
    if [ -d "__WORKER_SECRETS__" ] && [ ! -L "__WORKER_SECRETS__" ]; then echo present; else echo absent; fi >"$REG/up-saw-worker-secrets"
    [ -f "$REG/up-fails" ] && exit 1
    if [ -f "$REG/healthy-after" ] && [[ " $* " == *" --wait "* ]]; then
      wait_timeout=0
      previous=""
      for argument in "$@"; do
        [ "$previous" != --wait-timeout ] || wait_timeout=$argument
        previous=$argument
      done
      [ "$wait_timeout" -ge "$(cat "$REG/healthy-after")" ] || exit 1
    fi
    redis_only=0
    if [[ " $* " == *" --force-recreate "* ]]; then
      redis_only=1
      printf 'redis-recreate\n' >>"$REG/preparation-order"
      [ ! -f "$REG/redis-recreate-fails" ] || exit 1
      cat "$REG/policy-installed" >"$REG/policy-active"
    else
      printf 'apply\n' >>"$REG/preparation-order"
      rm -f "$REG/stopped-api" "$REG/stopped-worker"
    fi
    while read -r svc img; do
      [ "$redis_only" -eq 0 ] || [[ $svc == redis || $svc == redis-volatile ]] || continue
      [ "$svc" = migrate-rewrap ] && continue
      [ "$svc" = cv-import-replay ] && continue
      [ "$svc" = company-register-set ] && continue
      [ -f "$REG/up-skips-$svc" ] && continue
      id=$(cat "$REG/local/$(key "$img")" 2>/dev/null) || { echo "No such image: $img" >&2; exit 1; }
      printf '%s' "$id" >"$REG/running/$svc"
    done <"$REG/compose-images"
    exit 0 ;;
  esac
  echo "stub: unexpected compose $*" >&2; exit 99
fi
case "$1" in
ps)
  project="" svc="" oneoff=""
  while [ "$#" -gt 0 ]; do
    case "$1" in
    --filter)
      case "$2" in
      label=com.docker.compose.project=*) project="${2#*project=}" ;;
      label=com.docker.compose.service=*) svc="${2#*service=}" ;;
      label=com.docker.compose.oneoff=*) oneoff="${2#*oneoff=}" ;;
      esac
      shift 2 ;;
    *) shift ;;
    esac
  done
  [ "$project" = jobbliggaren-prod ] || exit 0
  [ -f "$REG/running/$svc" ] && echo "cid-$svc"
  [ -f "$REG/oneoff-$svc" ] && [ "$oneoff" != False ] && echo "cid-$svc-run-1"
  exit 0 ;;
pull)
  ref="${@: -1}"
  [ -f "$REG/pull-fails" ] && { echo "denied" >&2; exit 1; }
  case "$ref" in
  *@sha256:*) d="${ref#*@}"; [ -f "$REG/known/$d" ] || exit 1 ;;
  postgres:* | redis:* | datalust/*) printf '%s' "$(idof "$ref")" >"$REG/local/$(key "$ref")"; exit 0 ;;
  *) d=$(cat "$REG/tags/$(key "$ref")" 2>/dev/null) || { echo "not found" >&2; exit 1; }
     [ -f "$REG/flip-after-pull/$(key "$ref")" ] && cp "$REG/flip-after-pull/$(key "$ref")" "$REG/tags/$(key "$ref")"
     printf '%s' "$(idof "$d")" >"$REG/local/$(key "$ref")" ;;
  esac
  printf '%s' "$(idof "$d")" >"$REG/local/$(key "${ref%%[:@]sha256*}@$d")"
  printf '%s' "$(idof "$d")" >"$REG/local/$(key "${ref%@*}@$d")"
  exit 0 ;;
image)
  [ "$2" = inspect ] || exit 99
  fmt="$4"; ref="$5"
  id=$(cat "$REG/local/$(key "$ref")" 2>/dev/null) || exit 1
  case "$fmt" in
  *RepoDigests*)
    repo="${ref%%@*}"; repo="${repo%:*}"
    # A docker that reports another repo digest for the release image than the one pulled.
    if [ -f "$REG/repodigest-as" ] && [[ $repo == *-release ]]; then printf '%s@%s\n' "$repo" "$(cat "$REG/repodigest-as")"; exit 0; fi
    for f in "$REG"/local/*; do
      n=$(basename "$f")
      [ "$(cat "$f")" = "$id" ] || continue
      case "$n" in *_sha256_*) printf '%s@sha256:%s\n' "$repo" "${n##*_sha256_}" ;; esac
    done | sort -u
    [ -f "$REG/extra-repodigest" ] && printf '%s@sha256:%s\n' "$repo" "$(printf 'e%.0s' $(seq 64))"
    ;;
  *.Id*) printf '%s\n' "$id" ;;
  esac
  exit 0 ;;
tag)
  n=$(( $(cat "$REG/tag-count" 2>/dev/null || echo 0) + 1 )); echo "$n" >"$REG/tag-count"
  # Fails exactly the N-th tag of the run, so the restore's own tags after it succeed.
  [ -f "$REG/tag-fails-at" ] && [ "$n" -eq "$(cat "$REG/tag-fails-at")" ] && exit 1
  src="$2" dst="$3"
  case "$src" in
  sha256:*) id="$src" ;;
  *) id=$(cat "$REG/local/$(key "$src")" 2>/dev/null) || exit 1 ;;
  esac
  printf '%s' "$id" >"$REG/local/$(key "$dst")"; exit 0 ;;
rmi)
  [ -f "$REG/rmi-fails" ] && exit 1
  rm -f "$REG/local/$(key "${@: -1}")"; exit 0 ;;
create)
  shift; name="" ref=""
  while [ "$#" -gt 0 ]; do case "$1" in --name) name="$2"; shift 2 ;; --pull|--network) shift 2 ;; *) [ -z "$ref" ] && ref="$1"; shift ;; esac; done
  touch "$REG/created"
  d="${ref#*@}"; [ -f "$REG/blobs/$d" ] || exit 1
  printf '%s' "$d" >"$REG/containers/$name"; exit 0 ;;
cp)
  name="${2%%:*}"; d=$(cat "$REG/containers/$name") || exit 1
  t=$(mktemp -d); cp "$REG/blobs/$d" "$t/release.env"; (cd "$t" && tar -cf - release.env); rm -rf "$t"; exit 0 ;;
rm) exit 0 ;;
inspect)
  cid="${@: -1}"
  if [[ $* == *'.State.Running'* ]]; then
    if [ -f "$REG/stopped-${cid#cid-}" ]; then echo false; else echo true; fi
  else cat "$REG/running/${cid#cid-}"; echo; fi
  exit 0 ;;
exec)
  [ "$2" = cid-postgres ] && [ "$3" = psql ] || exit 99
  [ ! -f "$REG/history-fails" ] || exit 1
  cat "$REG/identity-history"; echo; exit 0 ;;
run)
  echo "$*" >"$REG/idmeasured"
  echo "$*" >>"$REG/idmeasured-all"
  # The worker image answers with its own ids when a case gives it some (#1981 PR 4), and with the api's otherwise.
  if [[ $* == *jobbliggaren-worker@* ]] && [ -f "$REG/ids-out-worker" ]; then cat "$REG/ids-out-worker"; exit "$(cat "$REG/ids-exit")"; fi
  cat "$REG/ids-out"; exit "$(cat "$REG/ids-exit")" ;;
esac
echo "unexpected docker invocation: $*" >&2
exit 99
EOF
sed -i -e "s#__REG__#$REG#" -e "s#__API_SECRETS__#$API_SECRETS#g" -e "s#__WORKER_SECRETS__#$WORKER_SECRETS#g" "$BIN/docker"
grep -qF "[ -d \"$API_SECRETS\" ]" "$BIN/docker" || {
  echo "FIXTURE BROKEN: the docker stub does not look for the api-only directory — the up-ordering cases would be vacuous" >&2
  exit 1
}
grep -qF "[ -d \"$WORKER_SECRETS\" ]" "$BIN/docker" || {
  echo "FIXTURE BROKEN: the docker stub does not look for the worker-only directory — the up-ordering cases would be vacuous" >&2
  exit 1
}
chmod +x "$BIN/docker"

# `flock` is absent on some developer hosts (Git Bash); the acquire path is stubbed there, and the two
# cases ABOUT the lock skip themselves rather than assert against a stub.
HAVE_FLOCK=$(command -v flock >/dev/null 2>&1 && echo 1 || echo 0)
readonly HAVE_FLOCK
if [ "$HAVE_FLOCK" -eq 0 ]; then
  printf '#!/usr/bin/env bash\nexit 0\n' >"$BIN/flock"
  chmod +x "$BIN/flock"
fi

# --- fixtures ------------------------------------------------------------------------------------------
readonly PREFIX="ghcr.io/klasolsson81/jobbliggaren" RELEASE="ghcr.io/klasolsson81/jobbliggaren-release"
readonly NAMES=(api worker migrate web caddy)
key() { printf '%s' "$1" | tr '/:@' '___'; }
digest_of() { printf 'sha256:%s' "$(printf '%s' "$1" | sha256sum | cut -d' ' -f1)"; }
idof() { printf 'sha256:%s' "$(printf 'image-of-%s' "$1" | sha256sum | cut -d' ' -f1)"; }
sha_of() { printf '%s' "$1" | sha1sum | cut -d' ' -f1; }
readonly SHA1=$(sha_of one) SHA2=$(sha_of two) SHA3=$(sha_of three)

printf 'services: {}\n  ConnectionStrings__Redis_FILE: fixture\n' >"$CHECKOUT/deploy/docker-compose.yml"
printf '#!/bin/sh\n' >"$CHECKOUT/deploy/redis/healthcheck.sh"
for file in persistent.acl.template volatile.acl.template operator-persistent.acl.template operator-volatile.acl.template \
  predecessor-1976/persistent.acl.template predecessor-1976/volatile.acl.template \
  predecessor-1976/operator-persistent.acl.template predecessor-1976/operator-volatile.acl.template; do
  mkdir -p "$(dirname "$CHECKOUT/deploy/redis/$file")"
  cp "$script_dir/../redis/$file" "$CHECKOUT/deploy/redis/$file"
done
mkdir -p "$CHECKOUT/deploy/systemd"
for file in jobbliggaren-reconcile.sh jobbliggaren-redis-secrets.sh jobbliggaren-redis-policy.py; do
  cp "$script_dir/$file" "$CHECKOUT/deploy/systemd/$file"
done
DEPLOY=$(PATH="$BIN:/usr/bin:/bin" bash "$TOOLS/jobbliggaren-release-record.sh" deploy-hash "$CHECKOUT")
readonly DEPLOY

default_compose() {
  cat >"$REG/compose-images" <<EOF
caddy $PREFIX-caddy:applied
web $PREFIX-web:applied
api $PREFIX-api:applied
worker $PREFIX-worker:applied
migrate $PREFIX-migrate:applied
migrate-rewrap $PREFIX-migrate:applied
cv-import-replay $PREFIX-migrate:applied
company-register-set $PREFIX-migrate:applied
postgres postgres:18.3
redis redis:8.6-alpine
redis-volatile redis:8.6-alpine
seq datalust/seq:2026.1
EOF
}

# A published release of commit <sha> at <sequence>: five attested images, and a record (attested) in the
# registry under `sha-<sha>`. Optional <app-ids> overrides the AppDbContext migration list. Prints the
# record digest.
release() {
  local sha="$1" seq="$2" app="${3:-20260101000000_A,20260201000000_B}" identity="${4:-20260101000000_I}" name d rec
  for name in "${NAMES[@]}"; do
    d=$(digest_of "$name-$sha")
    touch "$REG/known/$d"
    printf '%s' "$sha" >"$REG/attested/$d"
  done
  {
    printf 'JBL_RELEASE_FORMAT=1\nJBL_RELEASE_REPOSITORY=klasolsson81/jobbliggaren\nJBL_RELEASE_SOURCE_REF=refs/heads/main\n'
    printf 'JBL_RELEASE_SOURCE_SHA=%s\nJBL_RELEASE_SEQUENCE=%s\n' "$sha" "$seq"
    for name in API WORKER MIGRATE WEB CADDY; do printf 'JBL_RELEASE_IMAGE_%s=%s\n' "$name" "$(digest_of "${name,,}-$sha")"; done
    printf 'JBL_RELEASE_DEPLOY_SHA256=%s\n' "$DEPLOY"
    printf 'JBL_RELEASE_MIGRATIONS_APP=%s\nJBL_RELEASE_MIGRATIONS_IDENTITY=%s\n' "$app" "$identity"
  } >"$REG/rec.tmp"
  rec="sha256:$(sha256sum <"$REG/rec.tmp" | cut -d' ' -f1)"
  mv "$REG/rec.tmp" "$REG/blobs/$rec"
  touch "$REG/known/$rec"
  printf '%s' "$sha" >"$REG/attested/$rec"
  printf '%s' "$rec" >"$REG/tags/$(key "$RELEASE:sha-$sha")"
  printf '%s' "$rec"
}
channel() { printf '%s' "$1" >"$REG/tags/$(key "$RELEASE:dev")"; }
applied_is() { # <sha>: every :applied tag names that release's image
  local name
  for name in "${NAMES[@]}"; do
    [ "$(cat "$REG/local/$(key "$PREFIX-$name:applied")" 2>/dev/null)" = "$(idof "$(digest_of "$name-$1")")" ] || return 1
  done
}

reset() {
  rm -rf "$REG/local" "$REG/tags" "$REG/blobs" "$REG/known" "$REG/running" "$REG/containers" "$REG/attested" "$REG/flip-after-pull"
  mkdir -p "$REG/local" "$REG/tags" "$REG/blobs" "$REG/known" "$REG/running" "$REG/containers" "$REG/attested" "$REG/flip-after-pull"
  rm -f "$REG"/up-args "$REG"/up-fails "$REG"/up-skips-* "$REG"/oneoff-* "$REG"/compose-config-leaks "$REG"/pull-fails "$REG"/extra-repodigest "$REG"/repodigest-as "$REG"/tag-count \
    "$REG"/tag-fails-at "$REG"/rmi-fails "$REG"/created "$REG"/idmeasured "$REG"/verifier-cannot \
    "$REG"/docker-calls "$REG"/verifier-calls "$RECEIPT" "$STAMP" "$PIN"
  rm -f "$REG"/healthy-after
  rm -f "$REG"/retention-calls "$REG"/retention-fail-*
  rm -f "$VAR/identity-preparation.env" "$REG"/history-fails "$REG"/bootstrap-fails \
    "$REG"/bootstrap-arguments \
    "$REG"/bootstrap-ack-lost "$REG"/redis-recreate-fails "$REG"/policy-fails \
    "$REG"/policy-publish-ack-lost "$REG"/preparation-order "$REG"/stopped-*
  printf '20260101000000_I' >"$REG/identity-history"
  printf '20260101000000_I,20261007074622_AddAccountAccessSuspension' >"$REG/candidate-identity"
  printf candidate >"$REG/policy-installed"
  printf candidate >"$REG/policy-active"
  default_compose
  printf 'POSTGRES_APP_PASSWORD=x\n#IMAGE_TAG=sha-0000000\n' >"$ENVF"
  rm -rf "$SECRETS" "$API_SECRETS" "$WORKER_SECRETS"
  rm -f "$REG"/up-saw-api-secrets "$REG"/up-saw-worker-secrets "$REG"/ids-out-worker "$REG"/idmeasured-all
  printf '%s\n%s\n' "$(id -u)" "$(id -g)" >"$REG/ids-out"
  printf '0' >"$REG/ids-exit"
}

run_sut() {
  PATH="$BIN:/usr/bin:/bin" bash "$FIXTURE_SUT" "$@" >"$TMPROOT/out" 2>&1
}
expect_exit() {
  local want="$1" desc="$2" got=0
  shift 2
  run_sut "$@" || got=$?
  if [ "$got" -eq "$want" ]; then
    pass=$((pass + 1))
    echo "  ok   $desc (exit $got)"
  else
    fail=$((fail + 1))
    echo "  FAIL $desc — wanted exit $want, got $got" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}
check() {
  if eval "$1"; then
    pass=$((pass + 1))
    echo "  ok   $2"
  else
    fail=$((fail + 1))
    echo "  FAIL $2" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}
said() { grep -qF -- "$1" "$TMPROOT/out"; }
applied() { [ -f "$REG/up-args" ]; }
no_receipt() { [ ! -e "$RECEIPT" ] && [ ! -e "$STAMP" ]; }
nothing_tagged() { ! grep -q "^tag " "$REG/docker-calls" 2>/dev/null; }

echo "jobbliggaren-reconcile.sh"

echo "-- the happy path: one record, followed from the channel"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
expect_exit 0 "a proven release is applied"
check 'applied' "and 'up -d' ran"
check 'grep -qF -- "--pull never" "$REG/up-args"' "with --pull never: up does not consult the registry again"
check 'applied_is "$SHA1"' "every :applied tag names the record's image"
check '[ -f "$RECEIPT" ] && [ -f "$STAMP" ]' "a receipt and the success stamp are written"
check 'PATH="$BIN:/usr/bin:/bin" bash "$TOOLS/jobbliggaren-release-record.sh" receipt "$RECEIPT" >/dev/null && grep -qx "JBL_RECEIPT_RECORD_DIGEST=$REC" "$RECEIPT"' \
  "and the receipt validates and names the record digest"
check '[ "$(sed -n 1p "$REG/verifier-calls")" = "$RELEASE@$REC" ]' "the record's identity was checked first, before its commit was known"
check '[ "$(sed -n 2p "$REG/verifier-calls")" = "$RELEASE@$REC $SHA1" ]' "then the record bound to its commit"
check '[ "$(grep -c " $SHA1\$" "$REG/verifier-calls")" -eq 6 ]' "and all five images, each bound to that commit"
check 'said "verified 5 image(s)"' "the journal names the verified count"
check '! said "SECRET-IN-COMPOSE-MODEL"' "and no value compose's model carries reaches the output"
check '[ "$(grep -c "^pull --quiet $RELEASE:dev" "$REG/docker-calls")" -eq 1 ]' "the channel is read exactly once"

reset
REC=$(release "$SHA1" 10)
channel "$REC"
run_sut
: >"$REG/docker-calls"
expect_exit 0 "the same release again is a re-apply, not a refusal"

reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf '390\n' >"$REG/healthy-after"
expect_exit 0 "Compose readiness after the cold health dependency windows permits apply"
check 'grep -qF -- "--wait --wait-timeout 600" "$REG/up-args"' "apply waits within the configured ten-minute health budget"
check 'applied_is "$SHA1" && [ -f "$RECEIPT" ] && [ -f "$STAMP" ]' "late readiness writes the verified receipt and stamp"
printf '601\n' >"$REG/healthy-after"
REC=$(release "$SHA2" 11)
channel "$REC"
prior_receipt=$(cat "$RECEIPT")
prior_stamp=$(cat "$STAMP")
expect_exit 1 "Compose readiness beyond the budget remains an apply failure"
check 'applied_is "$SHA1" && [ "$(cat "$RECEIPT")" = "$prior_receipt" ] && [ "$(cat "$STAMP")" = "$prior_stamp" ]' "a real timeout retains the previous tags, receipt and stamp"

echo "-- retention pass ordering and failure recovery"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
expect_exit 0 "bootstrap applies before its sole retention pass"
check '[ "$(wc -l <"$REG/retention-calls")" -eq 1 ] && grep -qx "$SHA1 stamp=yes" "$REG/retention-calls"' "bootstrap post-pass sees committed receipt and stamp"
check '[ "$(grep -n "^retention " "$REG/docker-calls" | cut -d: -f1)" -gt "$(grep -n "^compose.* up " "$REG/docker-calls" | cut -d: -f1)" ]' "post-pass follows compose up"
: >"$REG/docker-calls"
: >"$REG/retention-calls"
touch "$REG/retention-fail-0"
expect_exit 0 "pre-pass failure is resolved by a complete post-pass"
check '[ "$(wc -l <"$REG/retention-calls")" -eq 2 ] && said "pre-pass incomplete"' "both passes run"
check '[ "$(head -n 1 "$REG/docker-calls")" = "retention 0" ]' "pre-pass precedes the first pull"

reset
REC1=$(release "$SHA1" 10)
channel "$REC1"
run_sut
: >"$REG/retention-calls"
REC2=$(release "$SHA2" 11)
channel "$REC2"
touch "$REG/retention-fail-1"
expect_exit 2 "post-pass failure reports failure after successful deploy"
check 'applied_is "$SHA2" && grep -qx "JBL_RECEIPT_RECORD_DIGEST=$REC2" "$RECEIPT" && [ -f "$STAMP" ]' "new tags, receipt and stamp survive post-pass failure"
check '[ "$(head -n 1 "$REG/retention-calls" | cut -d" " -f1)" = "$SHA1" ] && [ "$(tail -n 1 "$REG/retention-calls" | cut -d" " -f1)" = "$SHA2" ]' "pre-pass protects old receipt; post-pass protects new receipt"

reset
REC1=$(release "$SHA1" 10)
channel "$REC1"
run_sut
: >"$REG/retention-calls"
REC2=$(release "$SHA2" 11)
channel "$REC2"
touch "$REG/retention-fail-0" "$REG/up-fails"
expect_exit 1 "ordinary deploy failure preserves its exit and restores prior tags"
check 'applied_is "$SHA1" && grep -qx "JBL_RECEIPT_RECORD_DIGEST=$REC1" "$RECEIPT" && [ "$(wc -l <"$REG/retention-calls")" -eq 1 ]' "failed deploy has only a pre-pass and keeps old receipt"
: >"$REG/retention-calls"
expect_exit 0 "status stays read-only with no retention" --status
check '[ ! -s "$REG/retention-calls" ]' "status calls no helper"

reset
REC=$(release "$SHA1" 10)
channel "$REC"
expect_exit 0 "stage never runs retention" --stage
check '[ ! -e "$REG/retention-calls" ]' "stage calls no helper"
echo "-- selection"
reset
REC1=$(release "$SHA1" 10)
REC2=$(release "$SHA2" 11)
channel "$REC2"
printf 'sha-%s\n' "$SHA1" >"$PIN"
expect_exit 0 "a sha-<commit> pin applies that release, not the channel's"
check 'applied_is "$SHA1"' "and :applied names the pinned release"

reset
REC1=$(release "$SHA1" 10)
REC2=$(release "$SHA2" 11)
printf '%s' "$REC2" >"$REG/tags/$(key "$RELEASE:sha-$SHA1")"
printf 'sha-%s\n' "$SHA1" >"$PIN"
expect_exit 1 "a pin whose tag was re-pointed at another commit's record refuses — a tag vouches for nothing"
check '! applied && nothing_tagged' "and nothing is tagged or applied"

reset
REC1=$(release "$SHA1" 10)
printf '%s\n' "$REC1" >"$PIN"
expect_exit 0 "a digest pin applies exactly that record"
reset
REC1=$(release "$SHA1" 10)
printf '%s\n' "$REC1" >"$PIN"
# UNREACHABLE STATE, DECLARED: a real `docker pull repo@sha256:X` records X as the repo digest, so no
# actor produces a pinned pull carrying another one. The case asserts only that the read side refuses
# if that invariant ever breaks.
printf '%s' "$(digest_of something-else)" >"$REG/repodigest-as"
expect_exit 1 "a digest pin whose pulled image carries another repo digest refuses"
# Bound to the message — measured by mutation: with the equality check deleted, the later read of the
# other digest still failed, green for the wrong reason.
check 'said "but $PIN pins $REC1"' "and it is the pin's own equality check that answered"

for bad in "" "latest" "sha-$SHA1 sha-$SHA2" "sha-${SHA1:0:7}"; do
  reset
  release "$SHA1" 10 >/dev/null
  channel "$(cat "$REG/tags/$(key "$RELEASE:sha-$SHA1")")"
  printf '%s\n' "$bad" >"$PIN"
  expect_exit 1 "a pin file holding '$bad' refuses and never falls back to the channel"
  check '! applied' "  … nothing applied"
done
reset
release "$SHA1" 10 >/dev/null
printf 'sha-%s\nsha-%s\n' "$SHA1" "$SHA1" >"$PIN"
expect_exit 1 "a pin file with two lines refuses"

reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf 'POSTGRES_APP_PASSWORD=x\nIMAGE_TAG=sha-1234567\n' >"$ENVF"
expect_exit 1 "a set IMAGE_TAG refuses — it would pin nothing, silently"
check '! said "POSTGRES_APP_PASSWORD" && ! said "sha-1234567"' "and no line of .env is ever printed"
check '! grep -q "^pull" "$REG/docker-calls"' "and it refused before any network call"

echo "-- the compose binding (before any network call)"
for broken in "api $PREFIX-api:latest" "migrate-rewrap $PREFIX-api:applied" "cv-import-replay postgres:18.3" "company-register-set $PREFIX-worker:applied" "api $PREFIX-web:applied"; do
  reset
  release "$SHA1" 10 >/dev/null
  channel "$(cat "$REG/tags/$(key "$RELEASE:sha-$SHA1")")"
  svc=${broken%% *}
  awk -v s="$svc" -v line="$broken" '$1 == s { print line; next } { print }' "$REG/compose-images" >"$REG/ci" && mv "$REG/ci" "$REG/compose-images"
  expect_exit 1 "compose binding '$broken' refuses"
  check '! grep -q "^pull" "$REG/docker-calls"' "  … before any pull"
  check '! said "SECRET-IN-COMPOSE-MODEL"' "  … and nothing from compose's model reaches the output"
done
reset
REC=$(release "$SHA1" 10)
channel "$REC"
expect_exit 0 "a release applies where compose names a service's dependencies with it (Compose 5.4.0)"
check '[ "$(PATH="$BIN:/usr/bin:/bin" docker compose --profile ops config --images api | wc -l)" -gt 1 ]' "  … the fixture answers as Compose 5.4.0 does"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
mkdir -p "$TMPROOT/cwd" && printf 'raise SystemExit(3)\n' >"$TMPROOT/cwd/json.py"
cd "$TMPROOT/cwd"
expect_exit 0 "a json.py in the directory the wrapper is run from is never imported (python3 -I)"
cd - >/dev/null
reset
REC=$(release "$SHA1" 10)
channel "$REC"
mv "$TOOLS/python3" "$TOOLS/python3.hidden"
expect_exit 2 "python3 missing on the box cannot be answered"
mv "$TOOLS/python3.hidden" "$TOOLS/python3"
check 'said "python3 missing or not executable" && nothing_tagged && ! grep -q "^pull" "$REG/docker-calls"' "  … with its own line, before any pull"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
mv "$TOOLS/python3" "$TOOLS/python3.real"
printf '#!/bin/sh\nexit 1\n' >"$TOOLS/python3" && chmod +x "$TOOLS/python3"
expect_exit 2 "python3 failing on the box cannot be answered"
mv "$TOOLS/python3.real" "$TOOLS/python3"
check 'said "model could not be read" && nothing_tagged && ! grep -q "^pull" "$REG/docker-calls"' "  … with a line naming compose and python3, before any pull"
check '! said "SECRET-IN-COMPOSE-MODEL"' "  … and nothing from compose's model reaches the output"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
grep -v "^migrate-rewrap " "$REG/compose-images" >"$REG/ci" && mv "$REG/ci" "$REG/compose-images"
expect_exit 1 "a released service missing from compose's model refuses"
check 'said "compose service migrate-rewrap runs" && ! grep -q "^pull" "$REG/docker-calls"' "  … from its own line, before any pull"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf 'builder\n' >>"$REG/compose-images"
expect_exit 1 "a service compose would build, with no image, refuses"
check 'said "is neither one of the released images" && ! grep -q "^pull" "$REG/docker-calls"' "  … before any pull"
for extra in "mongo mongo:7" "postgres postgres:19.0"; do
  reset
  release "$SHA1" 10 >/dev/null
  channel "$(cat "$REG/tags/$(key "$RELEASE:sha-$SHA1")")"
  printf '%s\n' "$extra" >>"$REG/compose-images"
  expect_exit 1 "an image that is neither ours nor allow-listed ('${extra#* }') refuses"
done

echo "-- one snapshot, read verify-first"
reset
touch "$REG/pull-fails"
expect_exit 2 "a release that cannot be pulled cannot be answered (a private or unpublished package reads the same)"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
touch "$REG/extra-repodigest"
expect_exit 1 "two repo digests for the release repository refuse — index 0 is not a contract"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
rm -f "$REG/attested/$REC"
expect_exit 1 "a record our workflow did not attest refuses"
check '[ ! -f "$REG/created" ]' "and not one byte of it was copied out — create never ran"
check 'nothing_tagged && ! applied' "and nothing was tagged or applied"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf '%s' "$SHA2" >"$REG/attested/$REC"
expect_exit 1 "a record attested as another commit's build refuses"
reset
REC1=$(release "$SHA1" 10)
REC2=$(release "$SHA2" 11)
channel "$REC1"
printf '%s' "$REC2" >"$REG/flip-after-pull/$(key "$RELEASE:dev")"
expect_exit 0 "dev moving right after the snapshot changes nothing in this run"
check 'grep -qx "JBL_RECEIPT_RECORD_DIGEST=$REC1" "$RECEIPT" && applied_is "$SHA1"' "it applies — and records — the release it snapshotted"

echo "-- what compose says about .env stays out of the journal (security-auditor N5)"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf 'warn' >"$REG/compose-config-leaks"
expect_exit 0 "compose writing a value from .env to stderr on every config call still applies"
check '! said "SECRET-FROM-DOT-ENV"' "and nothing compose wrote reaches the output"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf 'fail' >"$REG/compose-config-leaks"
expect_exit 2 "compose failing on a malformed .env cannot be answered"
check '! said "SECRET-FROM-DOT-ENV" && said "model could not be read"' "with the wrapper's own line, not compose's"

echo "-- containers are the service's, never a one-off run's (dotnet-architect P4)"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
touch "$REG/oneoff-migrate"
expect_exit 0 "a left-over one-off migrate container does not fail the postcondition"
check '[ -f "$RECEIPT" ]' "and the receipt is written"
project_in_compose=$(sed -n 's/^name: //p' "$script_dir/../docker-compose.yml" | tr -d '\r')
project_in_wrapper=$(sed -n 's/^readonly COMPOSE_PROJECT="\(.*\)"$/\1/p' "$SUT")
check '[ -n "$project_in_compose" ] && [ "$project_in_compose" = "$project_in_wrapper" ]' \
  "the wrapper's project constant is the real compose file's name: ($project_in_compose / $project_in_wrapper)"

echo "-- the lock, receipt and pin paths: every copy in the tracked files is the wrapper's constant"
path_drift() {
  local wrapper="$1" name family want found
  shift
  for name in LOCK RECEIPT PIN_FILE; do
    case "$name" in
    LOCK) family='/run/[A-Za-z0-9._/-]*reconcile[A-Za-z0-9._/-]*[.]lock' ;;
    RECEIPT) family='/var/lib/jobbliggaren/[A-Za-z0-9._/-]*applied-release([A-Za-z0-9._/-]*[A-Za-z0-9])?' ;;
    PIN_FILE) family='/etc/jobbliggaren/[A-Za-z0-9._/-]*release-pin([A-Za-z0-9._/-]*[A-Za-z0-9])?' ;;
    esac
    want=$(sed -n "s/^readonly $name=//p" "$wrapper" | tr -d '\r')
    found=$({ grep -IohE -- "$family" "$@" || true; } | LC_ALL=C sort -u | paste -sd' ' -)
    if [ -z "$want" ] || [ "$found" != "$want" ]; then echo "$name: wrapper '$want', tracked files '$found'"; fi
  done
}
repo_root=$(cd -- "$script_dir/../.." && pwd)
tracked=$(git -C "$repo_root" ls-files -- deploy docs/runbooks BUILD.md docs/threat-model.md 2>/dev/null) || tracked=""
consumers=()
while IFS= read -r f; do
  case "$f" in "" | deploy/systemd/jobbliggaren-reconcile.sh | deploy/systemd/jobbliggaren-reconcile.test.sh) continue ;; esac
  consumers+=("$repo_root/$f")
done <<<"$tracked"
check '[ "${#consumers[@]}" -gt 0 ]' "git lists the tracked files that may spell the paths out (${#consumers[@]})"
drift=$(path_drift "$SUT" "${consumers[@]}")
check '[ -z "$drift" ]' "each of the three is the wrapper's constant in every copy${drift:+ — $drift}"
moved="$TMPROOT/moved"
for name in LOCK RECEIPT PIN_FILE; do
  sed "s#^readonly $name=\(.*\)\$#readonly $name=\1-moved#" "$SUT" >"$moved"
  drift=$(path_drift "$moved" "${consumers[@]}")
  check '! cmp -s "$SUT" "$moved" && [[ $drift == *"$name:"* ]]' "mutant: the wrapper's $name moves and no copy follows — refused"
done
for spec in "LOCK|deploy/systemd/jobbliggaren-redis-secrets.sh|^readonly LOCK=" \
  "RECEIPT|docs/runbooks/registration-gate.md|." "PIN_FILE|deploy/.env.example|."; do
  IFS='|' read -r name rel anchor <<<"$spec"
  want=$(sed -n "s/^readonly $name=//p" "$SUT" | tr -d '\r')
  case "$want" in *.*) new="${want%.*}-moved.${want##*.}" ;; *) new="$want-moved" ;; esac
  awk -v old="$want" -v new="$new" -v anchor="$anchor" \
    '!done && $0 ~ anchor && (i = index($0, old)) { $0 = substr($0, 1, i - 1) new substr($0, i + length(old)); done = 1 } { print }' \
    "$repo_root/$rel" >"$moved" 2>/dev/null || : >"$moved"
  copies=()
  for f in "${consumers[@]}"; do
    if [ "$f" = "$repo_root/$rel" ]; then copies+=("$moved"); else copies+=("$f"); fi
  done
  drift=$(path_drift "$SUT" "${copies[@]}")
  check '! cmp -s "$repo_root/$rel" "$moved" && [[ $drift == *"$name:"* ]]' "mutant: one copy of $name moves in $rel — refused"
done

echo "-- the deployment configuration a release was built with"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf 'services:\n  api: {}\n' >"$CHECKOUT/deploy/docker-compose.yml"
expect_exit 1 "a checkout whose compose configuration differs refuses"
check 'said "merge --ff-only $SHA1"' "and prints the exact command that advances the checkout to the release"
check 'nothing_tagged && ! applied' "and nothing was tagged or applied"
printf 'services: {}\n  ConnectionStrings__Redis_FILE: fixture\n# a comment that changes no configuration\n\n' >"$CHECKOUT/deploy/docker-compose.yml"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
expect_exit 0 "a comment-only difference in compose still applies (the canonical form)"
printf 'services: {}\n  ConnectionStrings__Redis_FILE: fixture\n' >"$CHECKOUT/deploy/docker-compose.yml"

echo "-- following the channel never moves backwards"
reset
OLD=$(release "$SHA1" 10)
NEW=$(release "$SHA2" 11)
channel "$NEW"
run_sut
channel "$OLD"
: >"$REG/docker-calls"
expect_exit 1 "a channel moved back to an older sequence refuses"
check 'nothing_tagged && applied_is "$SHA2"' "and :applied still names the applied release"
reset
NEW=$(release "$SHA2" 11)
channel "$NEW"
run_sut
SAME=$(release "$SHA3" 11)
channel "$SAME"
expect_exit 1 "the same sequence with another commit refuses (a diverged history)"
reset
A=$(release "$SHA1" 10 "20260101000000_A,20260201000000_B")
channel "$A"
run_sut
B=$(release "$SHA2" 11 "20260101000000_A")
channel "$B"
expect_exit 1 "a newer release that lacks an applied migration refuses before the destructive up"
check 'said "20260201000000_B"' "and names the migration"
reset
A=$(release "$SHA2" 11)
channel "$A"
run_sut
B=$(release "$SHA1" 10)
printf 'sha-%s\n' "$SHA1" >"$PIN"
expect_exit 0 "a PIN to an older release is an operator's act: it applies, and migrate's gate decides"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
run_sut
sed -i "s/^JBL_RELEASE_MIGRATIONS_IDENTITY=.*/JBL_RELEASE_MIGRATIONS_IDENTITY=20260101000000_I,20260301000000_J/" "$REG/blobs/$(release "$SHA2" 11)" 2>/dev/null || true
REC2=$(cat "$REG/tags/$(key "$RELEASE:sha-$SHA2")")
NEWBYTES="$REG/blobs/$REC2"
NEWREC="sha256:$(sha256sum <"$NEWBYTES" | cut -d' ' -f1)"
mv "$NEWBYTES" "$REG/blobs/$NEWREC"
touch "$REG/known/$NEWREC"
printf '%s' "$SHA2" >"$REG/attested/$NEWREC"
channel "$NEWREC"
: >"$REG/docker-calls"
expect_exit 1 "a release adding Identity migrations refuses before apply"
check 'said "actual Identity history differs" && nothing_tagged && applied_is "$SHA1"' "the actual history gate refuses before tags"

echo "-- exact actual Identity history gates ordinary and pinned apply"
for selection_kind in channel pin; do
  reset
  REC=$(release "$SHA1" 10)
  if [ "$selection_kind" = pin ]; then printf '%s\n' "$REC" >"$PIN"; else channel "$REC"; fi
  printf '20260101000000_I,20261007074622_AddAccountAccessSuspension' >"$REG/identity-history"
  expect_exit 1 "$selection_kind refuses actual migrations absent from the candidate"
  check 'nothing_tagged && ! applied && no_receipt' "no service, tags or receipt changed"
done
reset
REC=$(release "$SHA1" 10)
channel "$REC"
touch "$REG/history-fails"
expect_exit 2 "unavailable primary Identity history gives no assumed compatibility"
check 'nothing_tagged && ! applied && no_receipt' "history outage leaves apply untouched"

prepare_fixture() {
  reset
  OLD=$(release "$SHA1" 10)
  channel "$OLD"
  run_sut
  printf predecessor >"$REG/policy-installed"
  printf predecessor >"$REG/policy-active"
  PREPARE=$(release "$SHA2" 11 '20260101000000_A,20260201000000_B' \
    '20260101000000_I,20261007074622_AddAccountAccessSuspension')
  channel "$PREPARE"
  rm -f "$REG/preparation-order" "$REG/up-args" "$REG/docker-calls"
}

echo "-- authorized narrow preparation, drain and interruption recovery"
prepare_fixture
expect_exit 1 "preparation refuses a different approved record digest" --prepare-identity "sha256:$(printf 'a%.0s' {1..64})"
check '! applied && ! grep -q drain "$REG/preparation-order" 2>/dev/null' "wrong release drains nothing"
prepare_fixture
printf candidate >"$REG/policy-installed"
printf candidate >"$REG/policy-active"
expect_exit 1 "first preparation refuses candidate policy without a checkpoint" --prepare-identity "$PREPARE"
check 'said "first preparation requires" && ! applied' "first-run predecessor requirement is decisive"
prepare_fixture
expect_exit 0 "same approved candidate drains, prepares and applies" --prepare-identity "$PREPARE"
check 'grep -qx "JBL_RECEIPT_RECORD_DIGEST=$PREPARE" "$RECEIPT" && [ ! -e "$VAR/identity-preparation.env" ]' \
  "only completed candidate writes its receipt and removes the checkpoint"
check '[ "$(cat "$REG/preparation-order")" = "candidate-migrate identity-history
verify-policy predecessor
drain
publish-policy
redis-recreate
verify-policy candidate
candidate-migrate bootstrap
candidate-migrate identity-history
apply" ]' "the actual CLI orders drain, policy, bootstrap and apply under one lock"
check '[ "$(cat "$REG/bootstrap-arguments")" = "--expect-history
20260101000000_I
--expect-migrations
20261007074622_AddAccountAccessSuspension" ]' "bootstrap receives the exact predecessor and approved additions"
expect_exit 0 "prepared candidate has consistent read-only status" --status
check 'said "identity:  primary history matches"' "status reads actual Identity history"

for interruption in policy-publish-ack-lost redis-recreate-fails bootstrap-ack-lost; do
  prepare_fixture
  touch "$REG/$interruption"
  expected_exit=1
  [[ "$interruption" != bootstrap-ack-lost ]] || expected_exit=2
  expect_exit "$expected_exit" "interruption $interruption leaves an incomplete preparation" --prepare-identity "$PREPARE"
  check '[ -e "$VAR/identity-preparation.env" ] && grep -qx "JBL_RECEIPT_RECORD_DIGEST=$OLD" "$RECEIPT"' \
    "checkpoint retained and predecessor receipt is not replaced"
  cp "$RECEIPT" "$TMPROOT/interrupted-receipt"
  cp "$STAMP" "$TMPROOT/interrupted-stamp"
  cp "$VAR/identity-preparation.env" "$TMPROOT/interrupted-checkpoint"
  refuse_checkpoint_apply() {
    local description=$1
    shift
    rm -f "$REG/docker-calls" "$REG/up-args" "$REG/retention-calls"
    expect_exit 1 "$description refuses the interrupted preparation" "$@"
    check 'said "Identity preparation is incomplete" && ! applied && nothing_tagged \
      && [ ! -s "$REG/docker-calls" ] && [ ! -s "$REG/retention-calls" ] \
      && cmp -s "$RECEIPT" "$TMPROOT/interrupted-receipt" \
      && cmp -s "$STAMP" "$TMPROOT/interrupted-stamp" \
      && cmp -s "$VAR/identity-preparation.env" "$TMPROOT/interrupted-checkpoint" \
      && applied_is "$SHA1"' "checkpoint refusal changes no containers, tags, receipt, stamp or checkpoint"
  }
  refuse_checkpoint_apply "same channel record after $interruption"
  printf '%s\n' "$PREPARE" >"$PIN"
  refuse_checkpoint_apply "same pinned record after $interruption"
  rm -f "$PIN"
  OTHER=$(release "$SHA3" 12 '20260101000000_A,20260201000000_B' \
    '20260101000000_I,20261007074622_AddAccountAccessSuspension')
  channel "$OTHER"
  refuse_checkpoint_apply "different channel record after $interruption"
  printf '%s\n' "$OTHER" >"$PIN"
  refuse_checkpoint_apply "different pinned record after $interruption"
  refuse_checkpoint_apply "stage after $interruption" --stage
  rm -f "$PIN"
  channel "$PREPARE"
  rm -f "$REG/$interruption"
  expect_exit 0 "same verified record resumes after $interruption" --prepare-identity "$PREPARE"
  check 'grep -qx "JBL_RECEIPT_RECORD_DIGEST=$PREPARE" "$RECEIPT" && [ ! -e "$VAR/identity-preparation.env" ]' \
    "resumption commits only the authorized release"
done
for damaged_checkpoint in symlink directory; do
  reset
  if [ "$damaged_checkpoint" = symlink ]; then
    ln -s "$VAR/operator-removed-target" "$VAR/identity-preparation.env"
  else
    mkdir "$VAR/identity-preparation.env"
  fi
  expect_exit 1 "operator-damaged checkpoint $damaged_checkpoint refuses ordinary apply"
  check 'said "Identity preparation is incomplete" && nothing_tagged && ! applied && no_receipt' \
    "damaged checkpoint degrades to refusal before mutations"
  expect_exit 1 "operator-damaged checkpoint $damaged_checkpoint refuses stage" --stage
  if [ "$damaged_checkpoint" = directory ]; then
    rmdir "$VAR/identity-preparation.env"
  else
    rm "$VAR/identity-preparation.env"
  fi
done
prepare_fixture
touch "$REG/policy-publish-ack-lost"
run_sut --prepare-identity "$PREPARE" || true
rm -f "$REG/policy-publish-ack-lost"
printf partial >"$REG/policy-installed"
expect_exit 1 "resume refuses partial installed policy" --prepare-identity "$PREPARE"
check 'grep -qx "JBL_RECEIPT_RECORD_DIGEST=$OLD" "$RECEIPT"' "partial policy cannot grant an apply receipt"
prepare_fixture
touch "$REG/redis-recreate-fails"
run_sut --prepare-identity "$PREPARE" || true
rm -f "$REG/redis-recreate-fails"
printf unknown >"$REG/policy-active"
expect_exit 1 "resume refuses unknown effective ACL" --prepare-identity "$PREPARE"
check 'grep -qx "JBL_RECEIPT_RECORD_DIGEST=$OLD" "$RECEIPT"' "active-policy refusal leaves receipt unchanged"
prepare_fixture
touch "$REG/bootstrap-fails"
expect_exit 2 "bootstrap failure is unresolved, never an apply" --prepare-identity "$PREPARE"
check '[ "$(cat "$REG/identity-history")" = 20260101000000_I ] && grep -qx "JBL_RECEIPT_RECORD_DIGEST=$OLD" "$RECEIPT"' \
  "failed bootstrap creates neither assumed schema nor candidate receipt"

echo "-- every image, bound to the record's commit — no mixed set"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf '%s' "$SHA2" >"$REG/attested/$(digest_of "web-$SHA1")"
expect_exit 1 "an image built from ANOTHER commit refuses the whole release"
check 'nothing_tagged && ! applied && no_receipt' "and nothing is tagged, applied or recorded"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
run_sut
: >"$REG/verifier-calls"
REC2=$(release "$SHA2" 11)
channel "$REC2"
touch "$REG/verifier-cannot"
expect_exit 2 "a verifier that cannot answer keeps its own code (2), never 1, never 0"
check 'applied_is "$SHA1"' "and :applied still names the applied release"

echo "-- :applied, the apply and the receipt"
reset
REC1=$(release "$SHA1" 10)
channel "$REC1"
run_sut
REC2=$(release "$SHA2" 11)
channel "$REC2"
rm -f "$REG/tag-count"
printf '3' >"$REG/tag-fails-at"
expect_exit 1 "a tag failure midway fails the run"
check 'applied_is "$SHA1"' "and :applied is restored to what the run found"
check 'grep -qx "JBL_RECEIPT_RECORD_DIGEST=$REC1" "$RECEIPT"' "and the receipt still names the applied release"
reset
REC1=$(release "$SHA1" 10)
channel "$REC1"
run_sut
REC2=$(release "$SHA2" 11)
channel "$REC2"
touch "$REG/up-fails"
rm -f "$STAMP"
expect_exit 1 "an up that fails fails the run"
check 'applied_is "$SHA1" && [ ! -e "$STAMP" ]' "and :applied is restored, and no stamp is written"
check 'grep -qx "JBL_RECEIPT_RECORD_DIGEST=$REC1" "$RECEIPT"' "and the receipt is not rewritten"
reset
REC1=$(release "$SHA1" 10)
channel "$REC1"
run_sut
REC2=$(release "$SHA2" 11)
channel "$REC2"
touch "$REG/up-fails" "$REG/rmi-fails"
rm -f "$REG/local/$(key "$PREFIX-api:applied")"
expect_exit 2 "a restore that itself fails says :applied may be mixed (2)"
check 'said "may be mixed"' "and says so"
# Killed a surviving mutant: the case below has NO web container at all, so the "no single container"
# check answered and the image comparison was never reached. Here web keeps the previous release.
# THE ACTOR, for this case and the next: compose's own `up` re-creates a service whose image moved, so
# `up-skips-web` stands for a hand-typed, lockless `docker` or `compose` command that moves `:applied`
# or re-creates web between the tag phase and the postcondition — the one the wrapper's header names
# under WHAT MANUAL COMMANDS SEE.
reset
REC1=$(release "$SHA1" 10)
channel "$REC1"
run_sut
REC2=$(release "$SHA2" 11)
channel "$REC2"
touch "$REG/up-skips-web"
expect_exit 1 "a service still running the PREVIOUS release's image after up fails the postcondition"
check 'said "service web runs"' "and it is the image comparison that answered"
check 'grep -qx "JBL_RECEIPT_RECORD_DIGEST=$REC1" "$RECEIPT" && applied_is "$SHA1"' "the receipt still names the applied release, and :applied is put back"

reset
REC=$(release "$SHA1" 10)
channel "$REC"
touch "$REG/up-skips-web"
expect_exit 1 "a service not running the release's image after up fails the postcondition"
check 'no_receipt' "and no receipt or stamp is written for an apply that did not measurably happen"
check '[ -z "$(cat "$REG/local/$(key "$PREFIX-web:applied")" 2>/dev/null)" ]' "and :applied is put back to what the run found (here: none)"

echo "-- --stage: a first boot"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
expect_exit 0 "--stage verifies and tags a release on a box that has applied nothing" --stage
check 'applied_is "$SHA1" && ! applied && no_receipt' "it tags :applied and applies nothing, writes no receipt"
run_sut
expect_exit 1 "--stage on a box with a receipt refuses — it is first-boot only" --stage
reset
REC=$(release "$SHA1" 10)
channel "$REC"
printf '%s' "$SHA2" >"$REG/attested/$(digest_of "api-$SHA1")"
expect_exit 1 "--stage refuses an unproven image like the apply does" --stage
check 'nothing_tagged' "and tags nothing"

echo "-- --status"
reset
expect_exit 1 "--status with nothing applied says NOT APPLIED" --status
REC=$(release "$SHA1" 10)
channel "$REC"
run_sut --stage
expect_exit 1 "--status on a staged box (no receipt) still says NOT APPLIED" --status
check 'grep -qE "^applied:   api [0-9a-f]{12}$" "$TMPROOT/out"' "and prints each :applied image by its short id alone"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
run_sut
expect_exit 0 "--status after an apply is consistent" --status
check 'said "verdict:   consistent"' "and says so"
printf 'services:\n  api: {}\n' >"$CHECKOUT/deploy/docker-compose.yml"
expect_exit 1 "--status sees a checkout advanced past the applied release's configuration" --status
check 'said "config:    the checkout'"'"'s deployment files DIFFER"' "and names it"
printf 'services: {}\r\n' >"$CHECKOUT/deploy/docker-compose.yml"
expect_exit 2 "--status cannot answer when the checkout's deployment files cannot be hashed" --status
printf 'services: {}\n  ConnectionStrings__Redis_FILE: fixture\n' >"$CHECKOUT/deploy/docker-compose.yml"
cp "$RECEIPT" "$TMPROOT/receipt.saved"
printf 'not a receipt\n' >"$RECEIPT"
expect_exit 2 "--status cannot answer over a receipt that does not validate" --status
cp "$TMPROOT/receipt.saved" "$RECEIPT"
printf 'services: {}\n  ConnectionStrings__Redis_FILE: fixture\n' >"$CHECKOUT/deploy/docker-compose.yml"
printf '%s' "$(idof other)" >"$REG/running/api"
rm -f "$REG/docker-calls" "$REG/up-args" "$TMPROOT/lock"
expect_exit 1 "--status sees a container running something else" --status
check 'said "running:   api DIFFERS"' "and names it"
check '[ ! -e "$TMPROOT/lock" ] && [ ! -f "$REG/up-args" ] && ! grep -qE "^(pull|tag|rmi|create|run) " "$REG/docker-calls"' \
  "(--status is read-only: it takes no lock, pulls, tags or runs nothing, and applies nothing)"

echo "-- the lock"
reset
REC=$(release "$SHA1" 10)
channel "$REC"
mv "$BIN/flock" "$BIN/flock.hidden" 2>/dev/null || true
if PATH="$BIN:/usr/bin:/bin" command -v flock >/dev/null 2>&1; then
  echo "  skip real flock is on PATH outside \$BIN; cannot hide it for this case"
else
  expect_exit 2 "flock absent → exit 2 (cannot answer), not 0"
  check '! applied' "and nothing is applied"
fi
mv "$BIN/flock.hidden" "$BIN/flock" 2>/dev/null || true
if [ "$HAVE_FLOCK" -eq 0 ]; then
  echo "  skip lock-held behaviour needs a real flock; this host has none (stubbed elsewhere)"
else
  exec 8>"$TMPROOT/lock"
  flock -n 8
  expect_exit 0 "lock held → exit 0 (a benign overlap is not a unit failure)"
  exec 8>&-
  check '! applied && no_receipt' "and a locked-out run applies and records nothing"
fi

echo "-- the secrets ownership gate (#1295)"
seed_secrets() {
  rm -rf "$SECRETS"
  mkdir -p "$SECRETS"
  printf '%s' seeded >"$SECRETS/FieldEncryption__LocalMasterKeyBase64"
  printf '%s' seeded >"$SECRETS/AuditPseudonymization__PepperBase64"
}
stub_ids() { printf '%s\n%s\n' "$1" "$2" >"$REG/ids-out"; printf '%s' "${3:-0}" >"$REG/ids-exit"; }
fresh() { reset; REC=$(release "$SHA1" 10); channel "$REC"; seed_secrets; }

fresh
expect_exit 0 "ids agree → the apply proceeds"
check '[ -f "$REG/idmeasured" ] && grep -qF -- "@sha256:" "$REG/idmeasured"' "the image WAS measured, by DIGEST"
for flag in "--pull never" "--network none" "--cap-drop ALL" "--security-opt no-new-privileges"; do
  check 'grep -qF -- "$flag" "$REG/idmeasured"' "the measurement runs contained ($flag)"
done

fresh
stub_ids "$(id -u)" "$(($(id -g) + 1))"
expect_exit 1 "gid drift → refuses"
check 'said "cannot TRAVERSE" && said "chown root:"' "naming the traversal axis and keeping root as the dir's owner"
check '! said "chown -R" && grep -qE "^[[:space:]]*sudo find [^|]*-mindepth 1 -maxdepth 1 -exec chown " "$TMPROOT/out"' "with a bounded, directory-excluding find — never chown -R"
check '! grep -qE "(chown|chmod|stat)[^|]*/\*" "$TMPROOT/out"' "and never a shell glob the operator's shell cannot expand"
check 'nothing_tagged && ! applied' "and nothing is tagged or applied"

fresh
stub_ids "$(($(id -u) + 1))" "$(id -g)"
expect_exit 1 "uid drift → refuses"
check 'said "cannot READ the injected secrets"' "naming the owner axis"
check '! said "chown -R" && grep -qE "^[[:space:]]*sudo find [^|]*-mindepth 1 -maxdepth 1 -exec chown " "$TMPROOT/out"' "with the same bounded find"

fresh
printf '%s' "$SHA2" >"$REG/attested/$(digest_of "api-$SHA1")"
expect_exit 1 "a refused image still refuses with secrets present"
check '[ ! -f "$REG/idmeasured" ]' "and a REFUSED image is never run to read its ids"

fresh
stub_ids "$(id -u)" "$(id -g)" 97
expect_exit 2 "the measurement failing is 'cannot answer' (2)"
check 'nothing_tagged' "and nothing is tagged"

fresh
rm -rf "$SECRETS"
mkdir -p "$SECRETS/not-a-secret"
expect_exit 0 "a non-regular entry is not an injected secret: the gate is skipped, on the journal"
check 'said "ownership gate skipped" && [ ! -f "$REG/idmeasured" ]' "and no image is run"

fresh
mv "$FIXTURE_IDS" "$FIXTURE_IDS.hidden"
expect_exit 2 "a missing runtime-id helper is 'cannot answer' (2)"
check 'said "runtime-id helper missing"' "and it is the precondition guard that answered"
mv "$FIXTURE_IDS.hidden" "$FIXTURE_IDS"

fresh
chmod 0000 "$SECRETS/FieldEncryption__LocalMasterKeyBase64" 2>/dev/null || true
if [ "$(stat -c '%a' "$SECRETS/FieldEncryption__LocalMasterKeyBase64")" = "0" ]; then
  expect_exit 1 "right owner but mode 0000 → refuses; ownership alone is not readability"
  check 'said "the owner cannot read it" && said "sudo chmod 0400"' "naming the mode and its repair"
else
  skipped=$((skipped + 1))
  echo "  SKIP mode 0000 case: this filesystem does not honour chmod. It RUNS in CI (JBL_REQUIRE_MODE_CASES)."
  [ "${JBL_REQUIRE_MODE_CASES:-0}" != "1" ] || { fail=$((fail + 1)); echo "  FAIL JBL_REQUIRE_MODE_CASES=1 but chmod is not honoured" >&2; }
fi
chmod 0400 "$SECRETS/FieldEncryption__LocalMasterKeyBase64" 2>/dev/null || true

# The fixture's uid equals its gid on both platforms in play, so swapping `%g` for `%u` passes every case
# above. Only a directory whose group is a SECONDARY group of this account tells them apart.
second_gid=""
for g in $(id -G); do [ "$g" != "$(id -g)" ] && { second_gid="$g"; break; }; done
if [ -z "$second_gid" ]; then
  skipped=$((skipped + 1))
  echo "  SKIP no secondary group on this host; the %g-vs-%u swap cannot be told apart here (CI: JBL_REQUIRE_GROUP_CASES)."
  [ "${JBL_REQUIRE_GROUP_CASES:-0}" != "1" ] || { fail=$((fail + 1)); echo "  FAIL JBL_REQUIRE_GROUP_CASES=1 but no secondary group" >&2; }
else
  fresh
  chgrp "$second_gid" "$SECRETS" "$SECRETS"/* 2>/dev/null || true
  if [ "$(stat -c '%g' "$SECRETS")" != "$second_gid" ]; then
    skipped=$((skipped + 1))
    echo "  SKIP chgrp to $second_gid did not take on this filesystem"
    [ "${JBL_REQUIRE_GROUP_CASES:-0}" != "1" ] || { fail=$((fail + 1)); echo "  FAIL JBL_REQUIRE_GROUP_CASES=1 but chgrp did not take" >&2; }
  else
    stub_ids "$(id -u)" "$second_gid"
    expect_exit 0 "dir group != file owner, and the gate reads the RIGHT one of each"
  fi
fi

echo "-- the api-only directory exists before any up (#1981 PR 2)"
# api's bind of it carries create_host_path: false, so a source absent at `up` refuses api's start. The
# box this guards is one the read key never reached: advanced to a release that carries the mount,
# applied by the unit, with no injection run since. reset() leaves exactly that box.
modes_honoured() { local probe; probe=$(mktemp -d "$TMPROOT/modeprobe.XXX"); chmod 0710 "$probe" 2>/dev/null || true; [ "$(stat -c '%a' "$probe")" = 710 ]; }
fresh
expect_exit 0 "a box the read-key injection never reached is applied"
check '[ "$(cat "$REG/up-saw-api-secrets")" = present ]' "and up met api's bind source already there"
check 'applied_is "$SHA1" && [ -f "$RECEIPT" ]' "and the release is recorded as applied"
check '[ -d "$API_SECRETS" ] && [ -z "$(ls -A "$API_SECRETS")" ] && said "created $API_SECRETS"' "the directory is created empty, on the journal"
if modes_honoured; then
  check '[ "$(stat -c "%a" "$API_SECRETS")" = 700 ]' "and closed: 0700, as the tmpfiles line creates it"
else
  skipped=$((skipped + 1))
  echo "  SKIP the created directory's mode: this filesystem does not honour chmod (CI: JBL_REQUIRE_MODE_CASES)."
  [ "${JBL_REQUIRE_MODE_CASES:-0}" != "1" ] || { fail=$((fail + 1)); echo "  FAIL JBL_REQUIRE_MODE_CASES=1 but chmod is not honoured" >&2; }
fi

reset
REC=$(release "$SHA1" 10)
channel "$REC"
expect_exit 0 "the stage mode applies nothing" --stage
check '[ ! -e "$API_SECRETS" ] && [ ! -e "$WORKER_SECRETS" ]' "and creates nothing"

# The injection's grant must survive every apply: an existing directory is never adjusted.
fresh
mkdir -p "$API_SECRETS"
printf '%s' seeded >"$API_SECRETS/Email__ScalewayRead__SecretKey"
chmod 0710 "$API_SECRETS" 2>/dev/null || true
before=$(stat -c '%a %u %g' "$API_SECRETS")
expect_exit 0 "a box holding the read key is applied when the incoming image can read it"
check '[ "$(stat -c "%a %u %g" "$API_SECRETS")" = "$before" ] && ! said "created $API_SECRETS"' "and the directory is left exactly as the injection set it"

fresh
printf '%s' not-a-directory >"$API_SECRETS"
expect_exit 1 "a file where the directory belongs refuses"
check 'said "not a plain directory" && nothing_tagged && ! applied' "naming it, with nothing tagged or applied"

fresh
mkdir -p "$TMPROOT/elsewhere"
if ln -s "$TMPROOT/elsewhere" "$API_SECRETS" 2>/dev/null && [ -L "$API_SECRETS" ]; then
  expect_exit 1 "a link where the directory belongs refuses: the mount would follow it"
  check 'said "not a plain directory" && nothing_tagged && ! applied' "with nothing tagged or applied"
else
  skipped=$((skipped + 2))
  echo "  SKIP the linked-directory case: this filesystem does not create symlinks (CI runs it)."
  [ "${JBL_REQUIRE_MODE_CASES:-0}" != "1" ] || { fail=$((fail + 1)); echo "  FAIL JBL_REQUIRE_MODE_CASES=1 but no symlink" >&2; }
fi
rm -rf "$API_SECRETS" "$TMPROOT/elsewhere"

# The ownership gate reads the api-only directory too, once it holds a file. The crypto directory is
# left empty, so the api-only one is the only reason either refusal below can fire.
read_key_only() { fresh; rm -rf "$SECRETS"; mkdir -p "$API_SECRETS"; printf '%s' seeded >"$API_SECRETS/Email__ScalewayRead__SecretKey"; }
read_key_only
stub_ids "$(($(id -u) + 1))" "$(id -g)"
expect_exit 1 "uid drift on the read key alone → refuses"
check 'said "cannot READ the injected secrets" && grep -qF -- "sudo find $API_SECRETS -mindepth 1 -maxdepth 1 -exec chown" "$TMPROOT/out"' \
  "naming the api-only directory in its bounded re-own"
check 'nothing_tagged && ! applied' "and nothing is tagged or applied"

read_key_only
stub_ids "$(id -u)" "$(($(id -g) + 1))"
expect_exit 1 "gid drift on the api-only directory → refuses"
check 'said "cannot TRAVERSE $API_SECRETS" && said "chown root:$(($(id -g) + 1)) $API_SECRETS"' "naming that directory and keeping root as its owner"

read_key_only
expect_exit 0 "ids agree with the read key alone → the apply proceeds"
check '[ -f "$REG/idmeasured" ]' "and the image WAS measured for it"

echo "-- the worker-only directory exists before any up, and is judged by the worker image's ids (#1981 PR 4)"
# The worker's bind of it carries create_host_path: false, as api's of its own does. reset() leaves the box the
# mailbox password never reached.
fresh
expect_exit 0 "a box the mailbox-password injection never reached is applied"
check '[ "$(cat "$REG/up-saw-worker-secrets")" = present ]' "and up met the worker's bind source already there"
check '[ -d "$WORKER_SECRETS" ] && [ -z "$(ls -A "$WORKER_SECRETS")" ] && said "created $WORKER_SECRETS"' \
  "the directory is created empty, on the journal"
if modes_honoured; then
  check '[ "$(stat -c "%a" "$WORKER_SECRETS")" = 700 ]' "and closed: 0700, as the tmpfiles line creates it"
else
  skipped=$((skipped + 1))
  echo "  SKIP the created directory's mode: this filesystem does not honour chmod (CI: JBL_REQUIRE_MODE_CASES)."
  [ "${JBL_REQUIRE_MODE_CASES:-0}" != "1" ] || { fail=$((fail + 1)); echo "  FAIL JBL_REQUIRE_MODE_CASES=1 but chmod is not honoured" >&2; }
fi

fresh
printf '%s' not-a-directory >"$WORKER_SECRETS"
expect_exit 1 "a file where the worker-only directory belongs refuses"
check 'said "$WORKER_SECRETS is not a plain directory" && nothing_tagged && ! applied' "naming it, with nothing tagged or applied"
rm -f "$WORKER_SECRETS"

fresh
mkdir -p "$TMPROOT/elsewhere"
if ln -s "$TMPROOT/elsewhere" "$WORKER_SECRETS" 2>/dev/null && [ -L "$WORKER_SECRETS" ]; then
  expect_exit 1 "a link where the worker-only directory belongs refuses: the mount would follow it"
  check 'said "$WORKER_SECRETS is not a plain directory" && nothing_tagged && ! applied' "with nothing tagged or applied"
else
  skipped=$((skipped + 2))
  echo "  SKIP the linked-directory case: this filesystem does not create symlinks (CI runs it)."
  [ "${JBL_REQUIRE_MODE_CASES:-0}" != "1" ] || { fail=$((fail + 1)); echo "  FAIL JBL_REQUIRE_MODE_CASES=1 but no symlink" >&2; }
fi
rm -rf "$WORKER_SECRETS" "$TMPROOT/elsewhere"

# The ownership gate reads the worker-only directory once it holds a file, against the WORKER image. The crypto
# directory is left empty, so the worker-only one is the only reason any refusal below can fire.
mailbox_only() { fresh; rm -rf "$SECRETS"; mkdir -p "$WORKER_SECRETS"; printf '%s' seeded >"$WORKER_SECRETS/Dmarc__Mailbox__Password"; }
stub_worker_ids() { printf '%s\n%s\n' "$1" "$2" >"$REG/ids-out-worker"; }
measured_worker_only() { grep -qF -- "jobbliggaren-worker@sha256:" "$REG/idmeasured-all" && ! grep -qF -- "jobbliggaren-api@" "$REG/idmeasured-all"; }

mailbox_only
before=$(stat -c '%a %u %g' "$WORKER_SECRETS")
expect_exit 0 "ids agree with the mailbox password alone → the apply proceeds"
check 'measured_worker_only' "and the WORKER image was measured for it, by digest, and the api image not at all"
check '[ "$(stat -c "%a %u %g" "$WORKER_SECRETS")" = "$before" ] && ! said "created $WORKER_SECRETS"' \
  "and the directory is left exactly as the injection set it"

mailbox_only
stub_worker_ids "$(($(id -u) + 1))" "$(id -g)"
expect_exit 1 "uid drift in the worker image → refuses"
check 'said "the incoming worker image cannot READ the injected secrets" && grep -qF -- "sudo find $WORKER_SECRETS -mindepth 1 -maxdepth 1 -exec chown" "$TMPROOT/out"' \
  "naming the worker image and the worker-only directory in its bounded re-own"
check 'nothing_tagged && ! applied' "and nothing is tagged or applied"

mailbox_only
stub_worker_ids "$(id -u)" "$(($(id -g) + 1))"
expect_exit 1 "gid drift in the worker image on the worker-only directory → refuses"
check 'said "the incoming worker image cannot TRAVERSE $WORKER_SECRETS" && said "chown root:$(($(id -g) + 1)) $WORKER_SECRETS"' \
  "naming that directory and keeping root as its owner"

# THE TWO IMAGES ARE NEVER ASSUMED TO AGREE. The api image's ids drifting must not refuse a directory only the worker
# reads, and the worker image's drifting must not refuse the ones api reads: each directory answers to its reader.
mailbox_only
stub_ids "$(($(id -u) + 1))" "$(($(id -g) + 1))"
stub_worker_ids "$(id -u)" "$(id -g)"
expect_exit 0 "an api image whose ids differ does not judge the worker-only directory"

fresh
stub_worker_ids "$(($(id -u) + 1))" "$(($(id -g) + 1))"
expect_exit 0 "a worker image whose ids differ does not judge the directories api reads"
check '! grep -qF -- "jobbliggaren-worker@" "$REG/idmeasured-all"' "and with no mailbox password the worker image is not run at all"

# Both readers at once: the api gate passes, then the worker's refuses — neither answer hides the other.
fresh
mkdir -p "$WORKER_SECRETS"
printf '%s' seeded >"$WORKER_SECRETS/Dmarc__Mailbox__Password"
stub_worker_ids "$(($(id -u) + 1))" "$(id -g)"
expect_exit 1 "secrets in both, the worker image drifted → refuses"
check 'said "readable by the incoming api image" && said "the incoming worker image cannot READ"' \
  "after the api image's directories passed on their own ids"

echo
echo "passed: $pass   failed: $fail   skipped: $skipped"
[ "$fail" -eq 0 ]
