#!/usr/bin/env bash
#
# Fixture tests for jobbliggaren-backup.sh.
#
# Run:  bash deploy/systemd/jobbliggaren-backup.test.sh
#
# NEEDS NO DAEMON, NO ROOT, NO NETWORK AND NO POSTGRES. `docker`, `age`, `rclone` and `flock` are
# stubbed on a sandboxed PATH, and the rclone stub keeps a real object store on disk so the
# upload/read-back/compare round trip executes for real rather than being asserted about.
#
# WHY THE PATH IS BUILT FROM SCRATCH RATHER THAN PREPENDED TO. The properties worth pinning here
# include "a missing tool produces NO backup", and that cannot be measured by prepending a stub
# directory: `command -v flock` would still find /usr/bin/flock underneath. So the suite links
# exactly the coreutils the script uses into one directory and runs with PATH set to it alone —
# absence is then something the fixture can actually create, one tool at a time. Each of the five
# required tools gets its own case, for the reason the sibling suite states: a loop checked
# through one representative name reports the whole list as covered.
#
# WHAT THIS SUITE DOES NOT MEASURE, NAMED RATHER THAN IMPLIED:
#   * That the artefact decrypts. The box holds no private key by design, so nothing here or on
#     the box can establish it. That is the restore drill's claim (#197 PR-2 + the runbook).
#   * The root requirement. The SUT copy has its EUID guard neutralised so the suite can run
#     unprivileged; the guard's presence is pinned as source text below instead, and the real
#     enforcement is that systemd runs the unit as root.
#   * Anything about the remote's retention behaviour. Retention is server-side by decision
#     (senior-cto-advisor D5) and is therefore not this script's code to test.
#   * What a versioned bucket does with an upload. The rclone stub MODELS it after the
#     measurement in vps-deploy-stack.md §5 row 27d′; that row, not this stub, is the evidence.
#   * What `stat -f`'s `%a` means. The suite pins the call the script makes; the field's meaning
#     (blocks free to a non-root writer) is coreutils'.
#
# JBL_REQUIRE_MODE_CASES=1 and JBL_REQUIRE_SIGNAL_CASES=1 turn the matching skips into failures.

set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
readonly SUT="$script_dir/jobbliggaren-backup.sh"
[ -f "$SUT" ] || {
  echo "missing script under test: $SUT" >&2
  exit 1
}

TMPROOT=$(mktemp -d)
readonly TMPROOT
SUT_PID=""
on_exit() {
  # A signal case that failed half-way must not leave a blocked SUT behind.
  : > "$TMPROOT/release" 2>/dev/null || true
  [ -z "$SUT_PID" ] || kill -KILL -- "-$SUT_PID" 2>/dev/null || true
  rm -rf "$TMPROOT"
}
trap on_exit EXIT

readonly HOST_SECRETS="$TMPROOT/run/jobbliggaren/host-secrets"
readonly RECIPIENT="$TMPROOT/deploy/backup/age.recipient"
readonly STAMP="$TMPROOT/var/lib/jobbliggaren/last-successful-backup"
readonly LOCK="$TMPROOT/var/lock/jobbliggaren-backup.lock"
readonly SPOOL="$TMPROOT/var/lib/jobbliggaren/backup-spool"
readonly STORE="$TMPROOT/objectstore"   # the rclone stub's world
readonly CALLS="$TMPROOT/calls"         # argv recordings, one file per tool
readonly RELEASE="$TMPROOT/release"     # unblocks a blocked rclone stub
readonly REMOTE="jbl-backup:jobbliggaren-backups"
# The floor the SUT copy runs with. Small enough for any runner's disk, and a multiple of the
# 4096-byte block the stat stub reports, so the boundary cases below land exactly on it.
readonly FIXTURE_FLOOR=40960

# A well-formed X25519 age recipient. Shape matters to the SUT (it regex-checks), the bytes do
# not — the age stub never does cryptography.
readonly GOOD_RECIPIENT="age1ql3z7hjy54pw3hyww5ayyfg7zqgvc7w3j2elw8zmrj2kg5sfn9aqmcac8p"

pass=0
fail=0
skipped=0
skipped_signal=0

# ---------------------------------------------------------------------------------------------
# The sandboxed PATH.
# ---------------------------------------------------------------------------------------------
readonly BIN="$TMPROOT/bin"
mkdir -p "$BIN"

REAL_BASH=$(command -v bash)
readonly REAL_BASH
REAL_STAT=$(command -v stat)
readonly REAL_STAT

# Every external the SUT invokes, resolved from the host and linked in. If one is missing the
# suite stops here rather than reporting a green run that never executed the code.
# `bash` and `env` are in the list because the stubs carry `#!/usr/bin/env bash` shebangs: with
# PATH set to this directory alone, an absent `env` or `bash` makes every stub exit 127 — which
# the exit-code assertions would have read as a refusal by the script under test. That is the
# rig reporting an unmeasured run as a result, and it happened while this suite was written.
# `sleep` is there for the rclone stub alone (a blocked upload polls for its release).
#
# THEY ARE WRAPPERS, NOT SYMLINKS, AND ON WINDOWS THAT IS THE DIFFERENCE BETWEEN RUNNING AND NOT.
# A Git Bash coreutil is an MSYS binary that resolves msys-2.0.dll relative to its own location;
# symlinked into a directory outside /usr/bin it dies with "error while loading shared libraries"
# — which surfaces as exit 127 and would otherwise have been scored as a refusal. The wrapper
# execs the absolute path, so the binary runs from where its libraries are. `#!/bin/sh` is an
# absolute interpreter path deliberately: a `env`-based shebang would need a PATH lookup inside
# the very PATH this is constructing.
for util in bash env date tr cut base64 sha256sum install mktemp chmod mkdir grep rm dirname cat touch ls sleep; do
  path=$(command -v "$util" 2>/dev/null) || {
    echo "FIXTURE BROKEN: '$util' not found on this host; the suite cannot build its PATH" >&2
    exit 1
  }
  printf '#!/bin/sh\nexec %s "$@"\n' "'$path'" > "$BIN/$util"
  chmod +x "$BIN/$util"
done

# stat: the real one, except that the free-space call is RECORDED, and can be answered with a
# chosen block count so the floor's two sides are measurable on any disk. Every other stat call
# (sizes, the stubs' own snapshots) passes straight through.
{
  printf '#!/bin/sh\n'
  cat <<'WRAP'
if [ "$1" = "-f" ]; then
  printf '%s\n' "$*" >> "$CALLS/stat-f"
  if [ -n "${STAT_F_FAILS:-}" ]; then
    echo "stat: cannot read file system information: Input/output error" >&2
    exit 1
  fi
  if [ -n "${STAT_F_AVAIL:-}" ]; then
    printf '%s %s\n' "$STAT_F_AVAIL" "${STAT_F_BSIZE:-4096}"
    exit 0
  fi
fi
WRAP
  printf 'exec %s "$@"\n' "'$REAL_STAT'"
} > "$BIN/stat"
chmod +x "$BIN/stat"

make_stub() {
  local name="$1"
  cat > "$BIN/$name"
  chmod +x "$BIN/$name"
}

# docker: answers the running-container probe and plays pg_dump. Records its full argv so the
# tests can assert on the dump flags — which is the only place the exclude/include polarity of
# user_data_keys is observable from outside. A failing dump writes PART of its payload first:
# a pg_dump that dies mid-table hands age a truncated stream, not an empty one.
make_stub docker <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$CALLS/docker"
case "$1" in
  inspect) [ "${DOCKER_PG_RUNNING:-true}" = "true" ] && echo true || echo false ;;
  exec)
    if [ "${DOCKER_DUMP_FAILS:-}" = "main" ] && printf '%s' "$*" | grep -q -- '--exclude-table-data'; then
      printf 'PGDMP-STUB-PAYLOAD partial'
      echo "pg_dump: stub failure (main)" >&2; exit 3
    fi
    if [ "${DOCKER_DUMP_FAILS:-}" = "dek" ] && printf '%s' "$*" | grep -q -- '--data-only'; then
      printf 'PGDMP-STUB-PAYLOAD partial'
      echo "pg_dump: stub failure (dek)" >&2; exit 3
    fi
    printf 'PGDMP-STUB-PAYLOAD %s\n' "$*"
    # The main dump crosses the 102400 bytes past which the rclone stub needs --size.
    if printf '%s' "$*" | grep -q -- '--exclude-table-data'; then printf '%*s\n' 102400 ''; fi
    ;;
  *) echo "docker stub: unexpected verb '$1'" >&2; exit 64 ;;
esac
STUB

# age: records argv, then frames stdin so the framing is observable in the stored object. It
# never encrypts — the property under test is that the bytes leaving the box passed THROUGH age,
# and that the recipient reached it as -r.
#
# It also records what the spool held as it started (call number, then mode and size per file),
# which is how the suite sees the spool file exist, 0600 and still empty, before a byte of
# ciphertext is written. AGE_FAILS_ON_CALL picks ONE call by number (1 is the main artefact, 2
# the DEK artefact); it drains stdin first, so the failure is age's own stage and never a broken
# pipe scored against pg_dump.
make_stub age <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$CALLS/age"
n=$(grep -c '' "$CALLS/age")
if [ -d "$SPOOL" ]; then
  for f in "$SPOOL"/*; do
    [ -e "$f" ] || continue
    printf '%s %s %s\n' "$n" "$(stat -c '%a' "$f")" "$(stat -c '%s' "$f")" >> "$CALLS/spool-at-age"
  done
fi
if [ "${AGE_FAILS_ON_CALL:-}" = "$n" ]; then
  cat > /dev/null
  printf 'age-encrypted-frame:partial'
  echo "age: stub failure" >&2; exit 5
fi
printf 'age-encrypted-frame:'
cat
STUB

# rclone: a real little object store. rcat writes stdin to a file named after the object, cat
# reads it back. That makes the SUT's round-trip comparison a genuine measurement rather than a
# tautology, and lets a test corrupt an object between the two halves.
#
# IT MODELS THE VERSIONED TARGET, as measured in vps-deploy-stack.md §5 row 27d′: an rcat without
# --s3-no-head, or without --size on a stream of at least 102400 bytes, still LANDS the object, and
# then fails. Below that size rclone v1.60.1 reads the whole stream first (`Rcat`, fs/operations,
# --streaming-upload-cutoff), so its length is known without --size. Any other flag, a second
# object or an unknown verb is refused with 64, so a new flag in the script under test has to be
# taught here rather than silently swallowed.
#
# Every rcat also records what the spool held at that moment (object|dir mode|file count|file
# mode|file size|first 20 bytes): the positive control for every "the spool is gone" check below.
#
#   RCLONE_FAILS_ON   object PREFIX refused before a byte lands (exit 7). A prefix, not equality:
#                     the main artefact's name carries a run stamp minted inside the SUT, so a test
#                     could never name it in advance.
#   RCLONE_BLOCK_ON   object PREFIX that blocks until $RCLONE_RELEASE exists, then exits 143 with
#                     nothing written: an upload in flight when systemd's stop arrives.
#   RCLONE_CORRUPTS   every stored object gets bytes appended after it lands.
make_stub rclone <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$CALLS/rclone"
verb="${1:-}"; shift || true
obj=""; size=""; nohead=""
while [ $# -gt 0 ]; do
  case "$1" in
    --config|--log-level|--retries) shift 2 ;;
    --size) size="$2"; shift 2 ;;
    --s3-no-head) nohead=1; shift ;;
    --*) echo "rclone-stub: unknown flag $1 (teach the stub)" >&2; exit 64 ;;
    *) [ -z "$obj" ] || { echo "rclone-stub: a second object $1" >&2; exit 64; }
       obj="$1"; shift ;;
  esac
done
target="$STORE/$(printf '%s' "$obj" | tr '/:' '__')"
case "$verb" in
  rcat)
    snap_dir="-"; snap_n=0; snap_mode="-"; snap_size="-"; snap_head="-"
    if [ -d "$SPOOL" ]; then
      snap_dir=$(stat -c '%a' "$SPOOL")
      for f in "$SPOOL"/* "$SPOOL"/.[!.]*; do
        [ -e "$f" ] || continue
        snap_n=$((snap_n + 1))
        snap_mode=$(stat -c '%a' "$f"); snap_size=$(stat -c '%s' "$f")
        IFS= read -r -n 20 snap_head < "$f" || true
      done
    fi
    printf '%s|%s|%s|%s|%s|%s\n' "$obj" "$snap_dir" "$snap_n" "$snap_mode" "$snap_size" "$snap_head" \
      >> "$CALLS/spool-at-rcat"
    case "$obj" in ${RCLONE_FAILS_ON:-__no_such_object__}*)
      echo "rclone-stub: refusing $obj" >&2; exit 7 ;;
    esac
    case "$obj" in ${RCLONE_BLOCK_ON:-__no_such_object__}*)
      : > "$CALLS/rclone.blocked"
      i=0
      while [ ! -e "$RCLONE_RELEASE" ] && [ "$i" -lt 600 ]; do sleep 0.1; i=$((i + 1)); done
      exit 143 ;;
    esac
    cat > "$target"
    got=$(stat -c '%s' "$target")
    [ -z "${RCLONE_CORRUPTS:-}" ] || printf 'corrupted' >> "$target"
    if [ -z "$nohead" ] || { [ -z "$size" ] && [ "$got" -ge 102400 ]; }; then
      echo "rclone-stub: versioned target refused the follow-up request after $obj landed" >&2; exit 1
    fi
    ;;
  cat)
    [ -z "$size" ] || { echo "rclone-stub: cat takes no --size" >&2; exit 64; }
    [ -f "$target" ] || { echo "rclone-stub: no such object $obj" >&2; exit 3; }
    cat "$target"
    ;;
  *) echo "rclone-stub: unexpected verb '$verb'" >&2; exit 64 ;;
esac
STUB

make_stub flock <<'STUB'
#!/usr/bin/env bash
[ -z "${FLOCK_HELD:-}" ] || exit 1
exit 0
STUB

# THE STUB'S MODEL OF THE TARGET IS ITSELF CHECKED, once, before anything is scored against it.
# A stub that accepted every upload would turn every "the flags are there" assertion below into a
# measurement of nothing.
stub_selfcheck() {
  local d="$TMPROOT/selfcheck" got
  rm -rf "$d"; mkdir -p "$d/store" "$d/calls"
  printf 'abc' > "$d/in"
  printf '%*s' 102400 '' > "$d/big"
  stub_rcat() {
    local in="$1"; shift
    got=0
    env PATH="$BIN" STORE="$d/store" CALLS="$d/calls" SPOOL="$d/none" \
      rclone rcat "$@" < "$in" >/dev/null 2>&1 || got=$?
  }
  stub_rcat "$d/in" --size 3 "r:x/b"
  [ "$got" -eq 1 ] && [ -e "$d/store/r_x_b" ] || { echo "FIXTURE BROKEN: an upload without --s3-no-head did not land-then-fail" >&2; exit 1; }
  stub_rcat "$d/big" --s3-no-head "r:x/c"
  [ "$got" -eq 1 ] && [ -e "$d/store/r_x_c" ] || { echo "FIXTURE BROKEN: a 102400-byte upload without --size did not land-then-fail" >&2; exit 1; }
  stub_rcat "$d/in" --size 3 --s3-no-head "r:x/d"
  [ "$got" -eq 0 ] && [ -e "$d/store/r_x_d" ] || { echo "FIXTURE BROKEN: the stated-length upload was refused" >&2; exit 1; }
  stub_rcat "$d/in" --size 3 --s3-no-head --checksum "r:x/e"
  [ "$got" -eq 64 ] || { echo "FIXTURE BROKEN: an unknown flag was not refused with 64" >&2; exit 1; }
  rm -rf "$d"
}
stub_selfcheck

# ---------------------------------------------------------------------------------------------
# The SUT copy: constants redirected at the fixture, EUID guard neutralised, EVERY rewrite proved.
#
# Without the proofs a renamed constant would leave the copy pointing at the real /run and
# /var/lib paths, and the suite would measure the host — passing or failing for reasons that have
# nothing to do with the code. That failure class has bitten this repo before.
#
# Extra sed expressions after the destination build a MUTANT, used to prove a check can fail.
# ---------------------------------------------------------------------------------------------
readonly SUT_COPY="$TMPROOT/sut.sh"
build_sut_copy() {
  local dest="$1"; shift
  sed \
    -e "s#^readonly HOST_SECRETS_DIR=.*#readonly HOST_SECRETS_DIR=$HOST_SECRETS#" \
    -e "s#^readonly RECIPIENT_FILE=.*#readonly RECIPIENT_FILE=$RECIPIENT#" \
    -e "s#^readonly STAMP_FILE=.*#readonly STAMP_FILE=$STAMP#" \
    -e "s#^readonly LOCK_FILE=.*#readonly LOCK_FILE=$LOCK#" \
    -e "s#^readonly SPOOL_DIR=.*#readonly SPOOL_DIR=$SPOOL#" \
    -e "s#^readonly SPOOL_MIN_FREE_BYTES=.*#readonly SPOOL_MIN_FREE_BYTES=$FIXTURE_FLOOR#" \
    -e 's#^\[\[ ${EUID} -eq 0 \]\].*#EUID_GUARD_NEUTRALISED_BY_FIXTURE=1#' \
    "$@" \
    "$SUT" > "$dest"

  local expected=(
    "readonly HOST_SECRETS_DIR=$HOST_SECRETS"
    "readonly RECIPIENT_FILE=$RECIPIENT"
    "readonly STAMP_FILE=$STAMP"
    "readonly LOCK_FILE=$LOCK"
    "readonly SPOOL_DIR=$SPOOL"
    "readonly SPOOL_MIN_FREE_BYTES=$FIXTURE_FLOOR"
    "EUID_GUARD_NEUTRALISED_BY_FIXTURE=1"
  )
  local line
  for line in "${expected[@]}"; do
    grep -qxF "$line" "$dest" || {
      echo "FIXTURE BROKEN: rewrite did not apply -> '$line'. The suite would measure the host." >&2
      exit 1
    }
  done
  # The EUID guard must still exist in the REAL script; neutralising it in the copy is only
  # allowed because the original enforces it.
  grep -q 'EUID.*-eq 0' "$SUT" || {
    echo "FIXTURE BROKEN: the real script no longer carries a root guard, but the copy assumes one" >&2
    exit 1
  }
}
build_sut_copy "$SUT_COPY"

reset_world() {
  rm -rf "$TMPROOT/run" "$TMPROOT/deploy" "$TMPROOT/var" "$STORE" "$CALLS" "$RELEASE"
  mkdir -p "$HOST_SECRETS" "$(dirname "$RECIPIENT")" "$(dirname "$STAMP")" \
           "$(dirname "$LOCK")" "$STORE" "$CALLS"
  printf '%s' "$GOOD_RECIPIENT" > "$RECIPIENT"
  # base64 of a plausible rclone config. Content is irrelevant to the stub; the SUT only
  # requires that it decodes to something non-empty.
  printf '[jbl-backup]\ntype = s3\n' | base64 > "$HOST_SECRETS/Backup__RcloneConfigBase64"
  unset DOCKER_PG_RUNNING DOCKER_DUMP_FAILS RCLONE_FAILS_ON RCLONE_BLOCK_ON RCLONE_CORRUPTS \
        AGE_FAILS_ON_CALL FLOCK_HELD STAT_F_AVAIL STAT_F_BSIZE STAT_F_FAILS
  SUT_RUN_COPY="$SUT_COPY"
}

# Fills $TMPROOT/runbin with the sandboxed PATH, minus any tool named.
prepare_runbin() {
  local runbin="$TMPROOT/runbin"
  rm -rf "$runbin"; mkdir -p "$runbin"
  local f base skip o
  for f in "$BIN"/*; do
    base=$(basename "$f")
    skip=no
    for o in "$@"; do [ "$base" = "$o" ] && skip=yes; done
    [ "$skip" = yes ] || cp "$f" "$runbin/$base"
  done
}

# --exec replaces the calling (sub)shell with the SUT. A background start needs it: otherwise `$!`
# is an intermediate subshell that a signal kills at once, and `wait` returns while the SUT is
# still running its trap — measured, the spool check then raced the cleanup it was checking.
sut_exec() {
  local ex=""
  [ "${1:-}" != "--exec" ] || { ex=exec; shift; }
  $ex env -i \
    PATH="$TMPROOT/runbin" \
    HOME="$TMPROOT" \
    STORE="$STORE" \
    CALLS="$CALLS" \
    SPOOL="$SPOOL" \
    RCLONE_RELEASE="$RELEASE" \
    DOCKER_PG_RUNNING="${DOCKER_PG_RUNNING:-true}" \
    DOCKER_DUMP_FAILS="${DOCKER_DUMP_FAILS:-}" \
    RCLONE_FAILS_ON="${RCLONE_FAILS_ON:-}" \
    RCLONE_BLOCK_ON="${RCLONE_BLOCK_ON:-}" \
    RCLONE_CORRUPTS="${RCLONE_CORRUPTS:-}" \
    AGE_FAILS_ON_CALL="${AGE_FAILS_ON_CALL:-}" \
    FLOCK_HELD="${FLOCK_HELD:-}" \
    STAT_F_AVAIL="${STAT_F_AVAIL:-}" \
    STAT_F_BSIZE="${STAT_F_BSIZE:-}" \
    STAT_F_FAILS="${STAT_F_FAILS:-}" \
    "$REAL_BASH" "$SUT_RUN_COPY" "$@" >"$TMPROOT/out" 2>&1
}

# Runs the SUT with a PATH containing exactly the tools named, plus the coreutils.
run_sut() {
  local -a omit=()
  while [ "${1:-}" = "--omit" ]; do omit+=("$2"); shift 2; done
  prepare_runbin "${omit[@]+"${omit[@]}"}"
  sut_exec "$@"
}

# An exit of 127 means "command not found" — the shape a broken PATH takes. It is never a
# verdict the script under test issued, so no case may be allowed to score against it.
guard_not_127() {
  local got="$1" desc="$2"
  [ "$got" -ne 127 ] || {
    echo "FIXTURE BROKEN: '$desc' exited 127 (command not found). The sandboxed PATH is" >&2
    echo "                incomplete and this run measured nothing." >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
    exit 1
  }
}

expect_exit() {
  local want="$1" desc="$2"; shift 2
  local got=0
  run_sut "$@" || got=$?
  guard_not_127 "$got" "$desc"
  if [ "$got" -eq "$want" ]; then
    pass=$((pass + 1)); echo "  ok   $desc (exit $got)"
  else
    fail=$((fail + 1)); echo "  FAIL $desc — wanted exit $want, got $got" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

check() {
  local desc="$1"; shift
  if "$@"; then
    pass=$((pass + 1)); echo "  ok   $desc"
  else
    fail=$((fail + 1)); echo "  FAIL $desc" >&2
    [ -f "$TMPROOT/out" ] && sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

stored() { printf '%s' "$STORE/$(printf '%s' "$1" | tr '/:' '__')"; }

# The cleanup claims, as one reusable pair. Both are only meaningful where the case ALSO shows
# the spool or the working directory existed during the run — the spool-at-rcat/age records and
# the happy path's own checks are those positive controls.
spool_is_empty() { [ ! -e "$SPOOL" ] || [ -z "$(ls -A "$SPOOL")" ]; }
workdir_is_gone() { ! ls -d "$HOST_SECRETS"/backup.* >/dev/null 2>&1; }
no_upload_at_all() { [ ! -f "$CALLS/rclone" ] || ! grep -q '^rcat ' "$CALLS/rclone"; }
check_left_nothing() {
  check "…the spool is empty" spool_is_empty
  check "…the working directory is gone" workdir_is_gone
}

# POSIX modes are kept on Linux and not on every Windows filesystem; probe once, skip by name.
modes_kept() {
  local p="$TMPROOT/modeprobe"
  : > "$p"; chmod 600 "$p" 2>/dev/null
  [ "$("$REAL_STAT" -c '%a' "$p" 2>/dev/null)" = "600" ]
}
MODES=no
modes_kept && MODES=yes
check_mode() {
  local desc="$1"; shift
  if [ "$MODES" = yes ]; then check "$desc" "$@"
  else skipped=$((skipped + 1)); echo "  skip $desc: this filesystem does not keep POSIX modes"; fi
}

# The SOURCE pins: where the spool may live, and that nothing is uploaded from a pipe.
echo "== the script under test, as text =="
check "the spool is a directory of its own under /var/lib/jobbliggaren, never that directory itself" \
  grep -qE '^readonly SPOOL_DIR=/var/lib/jobbliggaren/[a-z][a-z-]*$' "$SUT"
check "no code line pipes INTO rclone: every upload reads a file whose length was stated" \
  bash -c '! grep -v "^[[:space:]]*#" "$1" | grep -Eq "\|[[:space:]]*rclone"' _ "$SUT"

echo "== preflight: every required tool is required =="
# Each name separately. Together these also prove the SUT refuses BEFORE dumping: an absent tool
# must leave the object store empty.
for tool in docker age rclone sha256sum flock; do
  reset_world
  expect_exit 2 "missing '$tool' -> exit 2 (cannot answer)" --omit "$tool"
  check "missing '$tool' uploaded nothing" [ -z "$(ls -A "$STORE")" ]
done

echo "== preflight: recipient =="
reset_world; rm -f "$RECIPIENT"
expect_exit 2 "recipient file absent -> exit 2"

reset_world; printf '%s' "AGE-SECRET-KEY-1QQQQQQQQQQQQQQQQ" > "$RECIPIENT"
expect_exit 1 "a PRIVATE key in the recipient file is refused"
check "the refusal names it as a private key" grep -qi "PRIVATE key" "$TMPROOT/out"

reset_world; printf '%s' "age1NOT-BECH32!!" > "$RECIPIENT"
expect_exit 1 "malformed recipient is refused"

reset_world; printf '%s' "  $GOOD_RECIPIENT  " > "$RECIPIENT"
expect_exit 0 "surrounding whitespace in the recipient file is tolerated"

echo "== preflight: credential =="
reset_world; rm -f "$HOST_SECRETS/Backup__RcloneConfigBase64"
expect_exit 2 "credential absent -> exit 2 (tmpfs is empty after a boot)"

reset_world; : > "$HOST_SECRETS/Backup__RcloneConfigBase64"
expect_exit 1 "empty credential is refused"

reset_world; printf 'not~valid~base64~~~' > "$HOST_SECRETS/Backup__RcloneConfigBase64"
expect_exit 1 "credential that is not base64 is refused"
check "…and its working directory is gone" workdir_is_gone

echo "== preflight: the database must be there =="
reset_world; DOCKER_PG_RUNNING=false
expect_exit 1 "postgres container not running -> refuse"
unset DOCKER_PG_RUNNING

echo "== happy path =="
reset_world
expect_exit 0 "a complete run succeeds"
check "the stamp is written" [ -s "$STAMP" ]
check "a main artefact was uploaded" bash -c '[ -n "$(ls -A "'"$STORE"'" | grep main)" ]'
check "the DEK generation was promoted" [ -f "$(stored "$REMOTE/deks/verified.dump.age")" ]
check "the staged DEK object exists too" [ -f "$(stored "$REMOTE/deks/staged.dump.age")" ]

# The polarity of the two dumps is the decision (senior-cto-advisor D2) and it is invisible
# everywhere except in the argv the container was handed.
check "the main dump excludes user_data_keys DATA (not the table)" \
  grep -q -- '--exclude-table-data=user_data_keys' "$CALLS/docker"
check "the main dump excludes screenshot DATA while keeping its definition" \
  bash -c 'm=$(grep -- "--exclude-table-data=user_data_keys" "'"$CALLS"'/docker");
    [ -n "$m" ] && printf "%s" "$m" | grep -q -- "--exclude-table-data=public.feedback_screenshots" &&
    ! printf "%s" "$m" | grep -Eq -- "--exclude-table=([^ ]*\.)?feedback_screenshots"'
# The dump scope is the OTHER invisible decision in the same argv, and both arms are pinned because
# only the pair fails a swap back to the allow-list form.
#
# BOTH ARE SCOPED TO THE MAIN CALL'S OWN LINE, and that is not tidiness. File-wide, a scope flag
# MOVED from the main dump to the DEK dump leaves both checks green while the main artefact carries
# hangfire again -- #1285 reinstated under a green gate. The main call is identified by the polarity
# flag only it carries, not by position. The negative arm matches --schema in any spelling pg_dump
# accepts, `-n` included, which is safe HERE and would not be file-wide: `journalctl -n` and
# `flock -n` both appear elsewhere in the script under review.
check "the main dump excludes the hangfire schema" bash -c \
  'm=$(grep -- "--exclude-table-data=user_data_keys" "'"$CALLS"'/docker");
   [ -n "$m" ] && printf "%s" "$m" | grep -q -- "--exclude-schema=hangfire"'
check "the main dump does not SELECT schemas (an allow-list drops their dependencies)" bash -c \
  'm=$(grep -- "--exclude-table-data=user_data_keys" "'"$CALLS"'/docker");
   [ -n "$m" ] && ! printf "%s" "$m" | grep -qE -- "(^| )(--schema|-n)"'
check "the main dump does not exclude the table definition" \
  bash -c '! grep -q -- "--exclude-table=user_data_keys" "'"$CALLS"'/docker"'
check "the DEK dump is data-only and scoped to user_data_keys" \
  grep -q -- '--data-only --table=user_data_keys' "$CALLS/docker"
check "main is dumped BEFORE the DEKs" bash -c \
  'x=$(grep -n -- "--exclude-table-data" "'"$CALLS"'/docker" | head -1 | cut -d: -f1);
   y=$(grep -n -- "--data-only" "'"$CALLS"'/docker" | head -1 | cut -d: -f1); [ "$x" -lt "$y" ]'

check "age was invoked with -r (a recipient)" grep -q -- '-r age1' "$CALLS/age"
# THE ONLY CODE-LEVEL CHECK OF ADR 0050 §7 REQUIREMENT (b), AND IT COULD NOT FAIL.
# The pattern used to be " -i " with a space on BOTH sides - and a leading flag has none, so
# `age -i /tmp/key -r age1...` passed it. Mutation-verified by code-reviewer against both the
# 53-case and the 72-case suite: green with -i injected into both invocations.
#
# The repaired form went red on that mutation but still let two spellings through, both
# measured green at 77/0 by the same reviewer: `--identity`, which is age's own documented
# long form of the very same flag, and `-i/tmp/k` glued. The form below drops the trailing
# boundary and matches -i at the start of any token, covering all three. Safe rather than
# over-broad: age has no other short flag beginning -i (-e -d -o -a -p -r -R -j), so nothing
# legitimate collides.
check "age was NEVER invoked with -i (an identity)" bash -c \
  '! grep -qE "(^| )(-i|--identity)" "'"$CALLS"'/age"'
# EVERY UPLOADED OBJECT IS age-FRAMED - WITH ONE DELIBERATE EXEMPTION, NAMED HERE SO IT CANNOT
# BE WIDENED SILENTLY. deks/verified.stamp is plaintext by design: a restore compares it before
# it decrypts anything, and it carries no information the main artefacts' own object names do
# not already publish in clear. Every OTHER object must be framed, and the exemption is an exact
# name rather than a pattern, so a second unencrypted object cannot inherit it.
check "everything uploaded passed through age, except the pairing stamp" bash -c \
  'for f in "'"$STORE"'"/*; do case "$f" in *verified.stamp) continue ;; esac; head -c 20 "$f" | grep -q "age-encrypted-frame:" || { echo "unframed: $f"; exit 1; }; done'

# EVERY UPLOAD STATES ITS LENGTH AND SKIPS THE FOLLOW-UP REQUEST, and the length it states is the
# length that landed. Four uploads, in this order, and one read-back — the stub would have failed
# a missing flag anyway (its model of the versioned target), so this is the argv-level half.
rcat_lines() { grep '^rcat ' "$CALLS/rclone"; }
check "exactly four uploads and one read-back" bash -c \
  '[ "$(grep -c "^rcat " "$1")" -eq 4 ] && [ "$(grep -c "^cat " "$1")" -eq 1 ]' _ "$CALLS/rclone"
check "every upload carries --size <bytes> --s3-no-head" bash -c \
  '! grep "^rcat " "$1" | grep -vqE -- "--size [1-9][0-9]* --s3-no-head jbl-backup:"' _ "$CALLS/rclone"
check "the uploads go main, staged, verified, stamp — in that order" bash -c \
  'grep "^rcat " "$1" | sed "s/.* //" | sed "s#^jbl-backup:jobbliggaren-backups/##; s#^main/.*#main#" | tr "\n" " " |
     grep -qx "main deks/staged.dump.age deks/verified.dump.age deks/verified.stamp "' _ "$CALLS/rclone"
sizes_match_store() {
  local line size obj
  while IFS= read -r line; do
    size=$(printf '%s' "$line" | sed -E 's/.*--size ([0-9]+) .*/\1/')
    obj=${line##* }
    [ "$size" = "$("$REAL_STAT" -c '%s' "$(stored "$obj")")" ] || { echo "size mismatch: $obj" >&2; return 1; }
  done < <(rcat_lines)
}
check "each stated --size equals the bytes that landed" sizes_match_store
check "the pairing stamp states 17 bytes (YYYYmmddTHHMMSSZ and a newline)" \
  grep -q -- '--size 17 --s3-no-head jbl-backup:jobbliggaren-backups/deks/verified.stamp$' "$CALLS/rclone"

# THE SPOOL, SEEN FROM INSIDE THE RUN. The main upload read a single age-framed file whose size
# is the length it stated; by the DEK leg that file was already gone.
check "during the main upload the spool held exactly one age-framed file of the stated size" bash -c \
  'line=$(grep "^jbl-backup:jobbliggaren-backups/main/" "$1"); IFS="|" read -r _ _ n _ sz head <<<"$line";
   want=$(grep "^rcat .*/main/" "$2" | sed -E "s/.*--size ([0-9]+) .*/\1/");
   [ "$n" = 1 ] && [ "$head" = "age-encrypted-frame:" ] && [ "$sz" = "$want" ]' _ "$CALLS/spool-at-rcat" "$CALLS/rclone"
check "during every DEK-leg upload the spool was already empty" bash -c \
  '[ "$(grep -c "^jbl-backup:jobbliggaren-backups/deks/" "$1")" -eq 3 ] &&
   ! grep "^jbl-backup:jobbliggaren-backups/deks/" "$1" | grep -vq "|0|-|-|-$"' _ "$CALLS/spool-at-rcat"
check_mode "the spool directory is 0700 and its file 0600 while the upload reads it" bash -c \
  'IFS="|" read -r _ dir _ mode _ _ < <(grep "^jbl-backup:jobbliggaren-backups/main/" "$1"); [ "$dir" = 700 ] && [ "$mode" = 600 ]' \
  _ "$CALLS/spool-at-rcat"
check_mode "the spool file exists, 0600 and empty, before age writes a byte into it" \
  grep -qx '1 600 0' "$CALLS/spool-at-age"

check "no plaintext dump survives anywhere under the fixture root" bash -c \
  '! grep -rl "PGDMP-STUB-PAYLOAD" "'"$TMPROOT"'/run" "'"$TMPROOT"'/var" 2>/dev/null | grep -q .'
check "the working directory was cleaned up" workdir_is_gone
check "the spool is empty after the run" spool_is_empty

echo "== failure directions =="
# A pg_dump that dies MID-STREAM (the stub writes part of its payload first) is refused before any
# upload starts — the property the spool exists to give: nothing truncated reaches the target.
reset_world; DOCKER_DUMP_FAILS=main
expect_exit 1 "a pg_dump that dies mid-stream on the main artefact fails the run"
check "…reported as stage 1 of 2" grep -q "main artefact stage 1 of 2 exited 3" "$TMPROOT/out"
check "…and NOTHING was uploaded" no_upload_at_all
check "…the object store is empty" [ -z "$(ls -A "$STORE")" ]
check "…and writes no stamp" [ ! -f "$STAMP" ]
check_left_nothing
unset DOCKER_DUMP_FAILS

reset_world; DOCKER_DUMP_FAILS=dek
expect_exit 1 "a failing pg_dump on the DEK artefact fails the run"
check "…and writes no stamp" [ ! -f "$STAMP" ]
check "…and promotes no DEK generation" [ ! -f "$(stored "$REMOTE/deks/verified.dump.age")" ]
check_left_nothing
unset DOCKER_DUMP_FAILS

reset_world; RCLONE_FAILS_ON="$REMOTE/deks/staged.dump.age"
expect_exit 1 "a failing DEK upload fails the run"
check "…and promotes no DEK generation" [ ! -f "$(stored "$REMOTE/deks/verified.dump.age")" ]
check_left_nothing
unset RCLONE_FAILS_ON

# STAGE 2 OF EACH PIPE, which had no coverage until the stage-by-stage check was added. The main
# pipe's case is the one that used to leave a truncated object offsite; it now leaves nothing.
echo "== every stage of every pipe can fail the run =="
reset_world; AGE_FAILS_ON_CALL=1
expect_exit 1 "an age that dies mid-stream on the main artefact (stage 2) fails the run"
check "…reported as stage 2 of 2, not a success" grep -q "main artefact stage 2 of 2 exited 5" "$TMPROOT/out"
check "…and it says nothing was uploaded" grep -q "Nothing was uploaded" "$TMPROOT/out"
check "…and NOTHING was uploaded" no_upload_at_all
check "…and no stamp is written" [ ! -f "$STAMP" ]
check "…and no DEK generation is promoted" [ ! -f "$(stored "$REMOTE/deks/verified.dump.age")" ]
check_left_nothing
unset AGE_FAILS_ON_CALL

reset_world; AGE_FAILS_ON_CALL=2
expect_exit 1 "an age that dies on the DEK artefact (stage 2) fails the run"
check "…reported as the DEK pipe's stage 2 of 2" grep -q "DEK artefact stage 2 of 2 exited 5" "$TMPROOT/out"
check "…and it tells the truth about the main artefact already offsite" grep -q "IS offsite" "$TMPROOT/out"
check_left_nothing
unset AGE_FAILS_ON_CALL

reset_world; RCLONE_FAILS_ON="$REMOTE/main/"
expect_exit 1 "a failing main upload fails the run"
check "…the spool DID hold the ciphertext while the upload was attempted" bash -c \
  'grep "^jbl-backup:jobbliggaren-backups/main/" "$1" | grep -q "|1|.*|age-encrypted-frame:$"' _ "$CALLS/spool-at-rcat"
check "…and no DEK generation is promoted" [ ! -f "$(stored "$REMOTE/deks/verified.dump.age")" ]
check "…and no stamp is written" [ ! -f "$STAMP" ]
check "…and it does not claim the main artefact is offsite" bash -c '! grep -q "IS offsite" "$1"' _ "$TMPROOT/out"
check_left_nothing
unset RCLONE_FAILS_ON

# THE UNPAIRED-MAIN WARNING. When the DEK leg fails AFTER the main artefact is already offsite,
# the newest verified DEK generation is OLDER than that main artefact — the one pairing the
# ordering invariant forbids. The message used to say the opposite ("still pairs with it"), which
# is why this is asserted on the wording and not only on the exit code.
echo "== a failed DEK leg tells the truth about what it left offsite =="
reset_world; DOCKER_DUMP_FAILS=dek
expect_exit 1 "the run fails"
check "…the refusal says the main artefact IS offsite" grep -q "IS offsite" "$TMPROOT/out"
check "…and that the newest DEK artefact is OLDER" grep -q "OLDER than" "$TMPROOT/out"
check "…and never claims the old generation still pairs" bash -c '! grep -qi "still pairs" "'"$TMPROOT"'/out"'
unset DOCKER_DUMP_FAILS

# THE PAIRING STAMP. A restore compares it against the stamp in a main artefact's name, so it
# must exist on success and must never be written when no generation was promoted.
echo "== the pairing stamp =="
reset_world
expect_exit 0 "a complete run publishes the pairing stamp"
check "the stamp object exists" [ -f "$(stored "$REMOTE/deks/verified.stamp")" ]
check "it holds the run stamp, not a path or a hash" bash -c   'grep -qE "^[0-9]{8}T[0-9]{6}Z$" "$(ls "'"$STORE"'" | grep verified.stamp | sed "s#^#'"$STORE"'/#")"'
check "it is deliberately NOT age-framed, so a restore can read it before decrypting" bash -c \
  '! head -c 20 "$(ls "'"$STORE"'"/*verified.stamp)" | grep -q "age-encrypted-frame:"'

reset_world; DOCKER_DUMP_FAILS=dek
expect_exit 1 "a failed DEK leg publishes no pairing stamp"
check "…no stamp object" [ ! -f "$(stored "$REMOTE/deks/verified.stamp")" ]
unset DOCKER_DUMP_FAILS

# THE PROMOTION STEP CAN FAIL SEPARATELY FROM THE UPLOAD, AND THE RUNBOOK'S FALLBACK RESTS ON
# WHAT IT LEAVES BEHIND: `staged` is verified at that point, so §5 tells an operator to use it
# when `verified` will not decrypt. Untested, that instruction is a hypothesis.
echo "== a failed promotion leaves the verified staged object behind =="
reset_world; RCLONE_FAILS_ON="$REMOTE/deks/verified.dump.age"
expect_exit 1 "a failing promotion fails the run"
check "…the staged object survives, and it is what the runbook falls back to" \
  [ -f "$(stored "$REMOTE/deks/staged.dump.age")" ]
check "…the refusal names the staged object as usable" grep -q "staged.dump.age" "$TMPROOT/out"
check "…no pairing stamp is published" [ ! -f "$(stored "$REMOTE/deks/verified.stamp")" ]
check "…and no local stamp is written" [ ! -f "$STAMP" ]
check_left_nothing
unset RCLONE_FAILS_ON

# THE STAMP UPLOAD IS ITS OWN FAILURE PATH, AND IT PRODUCES THE STATE §5 STEP 0 MUST REFUSE ON.
# Promotion succeeds, the stamp does not: the generation is current but nothing records which
# generation it is. An operator meeting an empty read-back there has to read absence as a
# refusal rather than as an unknown, so the refusal text has to say to re-run.
echo "== a failed stamp upload is its own state, and it is named =="
reset_world; RCLONE_FAILS_ON="$REMOTE/deks/verified.stamp"
expect_exit 1 "a failing stamp upload fails the run"
check "…the promoted generation is still there" \
  [ -f "$(stored "$REMOTE/deks/verified.dump.age")" ]
check "…but no stamp was published" [ ! -f "$(stored "$REMOTE/deks/verified.stamp")" ]
check "…the refusal calls an absent stamp a REFUSAL, not an unknown" grep -q "REFUSAL rather than an unknown" "$TMPROOT/out"
check "…and tells the operator to re-run before relying on tonight" grep -q "Re-run this unit" "$TMPROOT/out"
check "…and no local stamp is written" [ ! -f "$STAMP" ]
check_left_nothing
unset RCLONE_FAILS_ON

# THE ROUND TRIP MUST BE ABLE TO FAIL, and this is the case that proves it does. Without it the
# comparison could be tautological — comparing a value against itself — and every run would pass.
echo "== the round trip actually verifies =="
reset_world; RCLONE_CORRUPTS=1
expect_exit 1 "a DEK object that differs from what was uploaded is refused"
check "…the refusal names the mismatch" grep -qi "does not match what was" "$TMPROOT/out"
check "…and nothing is promoted" [ ! -f "$(stored "$REMOTE/deks/verified.dump.age")" ]
check "…and no stamp is written" [ ! -f "$STAMP" ]
check_left_nothing
unset RCLONE_CORRUPTS

# THE FLAGS ARE LOAD-BEARING, and a copy without either one is the proof: against the stub's
# model of the versioned target, the upload lands and the run still fails — the 2026-12-06
# finding, reproduced.
echo "== without the stated length, a versioned target fails the run =="
for flag in "--s3-no-head" '--size "$size"'; do
  reset_world
  SUT_RUN_COPY="$TMPROOT/sut-mutant.sh"
  build_sut_copy "$SUT_RUN_COPY" -e "/^  rclone rcat /s# ${flag}##"
  if grep -qF -- "$flag" <(grep '^  rclone rcat ' "$SUT_RUN_COPY"); then
    echo "FIXTURE BROKEN: the mutant still carries ${flag}; this case would measure nothing" >&2
    exit 1
  fi
  expect_exit 1 "an upload without ${flag%% *} fails the run"
  check "…although the main object landed" bash -c '[ -n "$(ls -A "$1" | grep main)" ]' _ "$STORE"
  check "…and it is reported as a failed main upload" grep -q "upload of the main artefact failed" "$TMPROOT/out"
done
reset_world

echo "== the free-space floor =="
# Driven through the stat stub so both sides of the floor are measurable on any runner's disk.
# The floor is $FIXTURE_FLOOR bytes in the copy and the stub reports 4096-byte blocks.
reset_world; STAT_F_AVAIL=$((FIXTURE_FLOOR / 4096 - 1))
expect_exit 1 "one block under the floor is refused"
check "…naming the floor" grep -q "the floor is ${FIXTURE_FLOOR}" "$TMPROOT/out"
check "…before any dump: docker was only asked whether postgres runs" bash -c '! grep -q "^exec " "$1"' _ "$CALLS/docker"
check "…and before any upload" [ -z "$(ls -A "$STORE")" ]
check_left_nothing
unset STAT_F_AVAIL

reset_world; STAT_F_AVAIL=$((FIXTURE_FLOOR / 4096))
expect_exit 0 "exactly the floor is enough (the comparison is >=)"
check "the free space is read for the spool's own path, as blocks free to a non-root writer" \
  grep -qxF -- "-f -c %a %S -- $SPOOL" "$CALLS/stat-f"
unset STAT_F_AVAIL

# The floor counts bytes: a filesystem made with 1024-byte blocks (mke2fs -b 1024) reports them in
# %S, and the same block count is then a quarter of the bytes.
reset_world; STAT_F_BSIZE=1024; STAT_F_AVAIL=$((FIXTURE_FLOOR / 1024 - 1))
expect_exit 1 "on 1024-byte blocks, one block under the floor is refused"
unset STAT_F_AVAIL STAT_F_BSIZE

# The actor: statfs(2), which `stat -f` calls, fails on a filesystem that is there (EIO and the
# other errors its man page lists).
reset_world; STAT_F_FAILS=1
expect_exit 2 "a free-space read that fails -> exit 2 (cannot answer)"
check "…and nothing was dumped" bash -c '! grep -q "^exec " "$1"' _ "$CALLS/docker"
check_left_nothing
unset STAT_F_FAILS

# The actor: whoever replaces the spool directory with a symlink on the box (an operator's ln -s).
# The run must not sweep or spool through it.
reset_world; mkdir -p "$(dirname "$SPOOL")" "$TMPROOT/elsewhere"; printf 'keep' > "$TMPROOT/elsewhere/keep"
ln -s "$TMPROOT/elsewhere" "$SPOOL" 2>/dev/null || true
if [ -L "$SPOOL" ]; then
  expect_exit 1 "a spool directory that is a symlink is refused"
  check "…naming it" grep -q "is a symlink" "$TMPROOT/out"
  check "…and what it points at is untouched" [ -f "$TMPROOT/elsewhere/keep" ]
  check "…and nothing was dumped" bash -c '! grep -q "^exec " "$1"' _ "$CALLS/docker"
else
  skipped=$((skipped + 1)); echo "  skip the symlinked-spool case: ln -s made no symlink on this filesystem"
fi
rm -rf "$TMPROOT/elsewhere"

echo "== the floor stays above what the root disk has already promised =="
# Read from the files that own the two values (logship's T12 is the pattern). The largest main
# artefact is the third term; it lives in the journal, not in the repo, so it is not read here.
wal_gib=$(grep -oE 'max_wal_size=[0-9]+GB' "$script_dir/../docker-compose.yml" | grep -oE '[0-9]+' || true)
keep_gib=$(grep -oE '^SystemKeepFree=[0-9]+G$' "$script_dir/journald-jobbliggaren-retention.conf" | grep -oE '[0-9]+' || true)
floor_expr=$(sed -nE 's/^readonly SPOOL_MIN_FREE_BYTES=\$\(\((.*)\)\)$/\1/p' "$SUT")
check "max_wal_size, SystemKeepFree and the floor are each read from their own file" \
  bash -c '[ -n "$1" ] && [ -n "$2" ] && [ -n "$3" ]' _ "$wal_gib" "$keep_gib" "$floor_expr"
check "the spool floor is above max_wal_size + SystemKeepFree" \
  bash -c '[ "$(( $3 ))" -gt "$(( ($1 + $2) * 1024 * 1024 * 1024 ))" ]' _ "${wal_gib:-0}" "${keep_gib:-0}" "${floor_expr:-0}"

echo "== the spool is swept only by the run that holds the lock =="
# A spool left by a run that no trap could clean (SIGKILL, power loss), seeded with a widened mode.
seed_stale_spool() {
  mkdir -p "$SPOOL"; chmod 755 "$SPOOL"
  printf 'age-encrypted-frame:stale' > "$SPOOL/jobbliggaren-19700101T000000Z.dump.age"
}
reset_world; seed_stale_spool; FLOCK_HELD=1
expect_exit 1 "a run refused at the lock fails"
check "…naming the lock" grep -q "another jobbliggaren-backup run holds" "$TMPROOT/out"
check "…and leaves the other run's spool exactly where it was" \
  [ -f "$SPOOL/jobbliggaren-19700101T000000Z.dump.age" ]
check_mode "…including its directory mode" bash -c '[ "$("$1" -c %a "$2")" = 755 ]' _ "$REAL_STAT" "$SPOOL"
check "…and dumps nothing" bash -c '! grep -q "^exec " "$1"' _ "$CALLS/docker"
check "…and its own working directory is gone" workdir_is_gone
unset FLOCK_HELD

reset_world; seed_stale_spool
expect_exit 0 "the next run that holds the lock succeeds"
check "…and the leftover is gone" [ ! -e "$SPOOL/jobbliggaren-19700101T000000Z.dump.age" ]
check "…and was never uploaded" bash -c '! grep -rq "stale" "$1"' _ "$STORE"
check_mode "…and the directory is back to 0700" bash -c '[ "$("$1" -c %a "$2")" = 700 ]' _ "$REAL_STAT" "$SPOOL"

echo "== a stop mid-upload leaves nothing behind =="
# systemd's stop and TimeoutStartSec both signal the unit's whole cgroup; a process group is the
# fixture's equivalent, so the SUT runs in one of its own (`set -m`) and the signal goes to it.
# Without job control a background job also ignores SIGINT, and an ignored signal cannot be
# trapped — another reason for `set -m` rather than a bare `&`.
signal_case() {
  local sig="$1" want="$2" i rc=0
  reset_world; RCLONE_BLOCK_ON="$REMOTE/main/"
  prepare_runbin
  set -m
  sut_exec --exec &
  SUT_PID=$!
  set +m
  if ! kill -0 -- "-$SUT_PID" 2>/dev/null; then
    : > "$RELEASE"; wait "$SUT_PID" 2>/dev/null || true; SUT_PID=""
    skipped_signal=$((skipped_signal + 1))
    echo "  skip SIG$sig case: this host gave the run no process group of its own"
    return 0
  fi
  i=0
  while [ ! -e "$CALLS/rclone.blocked" ] && [ "$i" -lt 300 ]; do sleep 0.1; i=$((i + 1)); done
  if [ ! -e "$CALLS/rclone.blocked" ]; then
    : > "$RELEASE"; kill -KILL -- "-$SUT_PID" 2>/dev/null || true; wait "$SUT_PID" 2>/dev/null || true
    SUT_PID=""
    fail=$((fail + 1)); echo "  FAIL SIG$sig: the main upload never started" >&2
    return 0
  fi
  check "SIG$sig: mid-upload the spool holds the ciphertext and the working directory exists" bash -c \
    '[ -n "$(ls -A "$1")" ] && ls -d "$2"/backup.* >/dev/null 2>&1' _ "$SPOOL" "$HOST_SECRETS"
  kill -"$sig" -- "-$SUT_PID" 2>/dev/null || true
  : > "$RELEASE"
  wait "$SUT_PID" 2>/dev/null || rc=$?
  SUT_PID=""
  check "SIG$sig: the run exits $want, not 1 through the failed-upload path" [ "$rc" -eq "$want" ]
  check "SIG$sig: the spool is empty afterwards" spool_is_empty
  check "SIG$sig: the working directory is gone (only the trap removes it)" workdir_is_gone
  check "SIG$sig: no stamp, no promotion, no main object" bash -c \
    '[ ! -f "$1" ] && [ ! -f "$2" ] && [ -z "$(ls -A "$3" | grep main)" ]' \
    _ "$STAMP" "$(stored "$REMOTE/deks/verified.dump.age")" "$STORE"
}
signal_case TERM 143
signal_case INT 130
unset RCLONE_BLOCK_ON

echo "== --check, the freshness probe =="
reset_world; rm -f "$STAMP"
expect_exit 1 "no stamp at all -> stale" --check

reset_world; printf 'x' > "$STAMP"
expect_exit 0 "a stamp written just now -> fresh" --check

# BACKDATING MUST WORK OR THE THRESHOLD CASES MEASURE NOTHING. The earlier form fell back to
# `touch` with no argument, which stamps NOW — so the 25 h case would have reported "fresh" while
# measuring only that a fresh stamp is fresh, and the 27 h case would have measured a 1970
# fallback rather than the boundary. Measured 2026-08-09: `touch -d` works on both Git Bash and
# ubuntu, so this never fires; it fails loudly rather than degrading if that ever changes.
backdate() {
  touch -d "$1" "$STAMP" 2>/dev/null || {
    echo "FIXTURE BROKEN: 'touch -d' is unavailable, so the freshness threshold cannot be" >&2
    echo "                measured on this host. The suite refuses to report a result." >&2
    exit 1
  }
}

reset_world; printf 'x' > "$STAMP"; backdate '27 hours ago'
expect_exit 1 "a stamp 27h old -> stale (threshold is 26h)" --check
check "…the message says how old it is" grep -qi "STALE" "$TMPROOT/out"

reset_world; printf 'x' > "$STAMP"; backdate '25 hours ago'
expect_exit 0 "a stamp 25h old -> still fresh (the threshold is not 24h)" --check

reset_world; printf 'x' > "$STAMP"; backdate '2 hours'
expect_exit 1 "a stamp dated in the FUTURE is not fresh" --check

# THE STAMP IS SEEDED FRESH ON PURPOSE. Without it --check exits 1 on the missing-stamp branch,
# and this case passed while measuring nothing about argument handling — it would have stayed
# green against a --check that silently honoured an invented flag. With a fresh stamp the only
# remaining route to exit 1 is the argument itself, and the message binds it.
reset_world; printf 'x' > "$STAMP"
expect_exit 1 "--check refuses a second argument" --check --force
check "…and names the argument rather than the stamp" grep -q "unknown argument" "$TMPROOT/out"

echo "== argument handling =="
reset_world
expect_exit 1 "an unknown argument is refused" --backup-everything

echo ""
echo "passed: $pass   failed: $fail   skipped: $skipped (modes, symlinks) + $skipped_signal (signals)"
if [ -n "${JBL_REQUIRE_MODE_CASES:-}" ] && [ "$skipped" -ne 0 ]; then
  echo "JBL_REQUIRE_MODE_CASES is set and $skipped mode or symlink case(s) were skipped; a skip is not a measurement." >&2
  exit 1
fi
if [ -n "${JBL_REQUIRE_SIGNAL_CASES:-}" ] && [ "$skipped_signal" -ne 0 ]; then
  echo "JBL_REQUIRE_SIGNAL_CASES is set and $skipped_signal signal case(s) were skipped; a skip is not a measurement." >&2
  exit 1
fi
[ "$fail" -eq 0 ]
