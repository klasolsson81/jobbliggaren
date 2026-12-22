#!/usr/bin/env bash
#
# Fixture tests for jobbliggaren-inject-secrets.sh.
#
# Run:  bash deploy/systemd/jobbliggaren-inject-secrets.test.sh
#
# WHY --check IS THE THING WORTH PINNING. It is the box's only alarm for a missing key: a
# crash-looping container never appears in `systemctl --failed`, so if this predicate is wrong
# an unplanned reboot leaves the API down with nothing on the only surface anyone reads
# (#1175: no log sink). A false "all present" is the failure this suite exists for.
#
# THE NEGATIVE FIXTURES CARRY THE FILE. A detector whose cases all pass has shown it does not
# crash, not that it detects anything. Each secret gets its own removal case rather than one
# representative: a loop that checked only the first name would report the whole list as
# covered — the exact shape mutation-testing caught in the attestation suite on 2026-08-08.

set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
readonly SUT="$script_dir/jobbliggaren-inject-secrets.sh"
[ -f "$SUT" ] || {
  echo "missing script under test: $SUT" >&2
  exit 1
}

TMPROOT=$(mktemp -d)
readonly TMPROOT
trap 'rm -rf "$TMPROOT"' EXIT

readonly SECRETS="$TMPROOT/run/jobbliggaren/secrets"
readonly HOST_SECRETS="$TMPROOT/run/jobbliggaren/host-secrets"
readonly API_SECRETS="$TMPROOT/run/jobbliggaren/api-secrets"
readonly WORKER_SECRETS="$TMPROOT/run/jobbliggaren/worker-secrets"
readonly ENV_FIXTURE="$TMPROOT/deploy.env"

# THE PRODUCTION VALUES THEMSELVES, PINNED AGAINST THE ORIGINAL AND NEVER THE COPY. The seam below
# rewrites both owner constants in the SUT COPY so that both arms are reachable unprivileged — and
# that rewrite is exactly why no case in this file can otherwise see the shipped value. For
# ENV_FILE_OWNER that is harmless: a wrong value fails LOUDLY, because a correct root-owned .env
# would then alarm. For SECRETS_DIR_OWNER it is fail-OPEN, and that is the whole reason these lines
# exist: the same constant feeds `install -d -o` and the assertion, so changing it to the
# container's uid would put the box in precisely the #1319 posture AND make --check certify it,
# with this suite green. Compare DIR_MODE, whose production value IS pinned, because the fixture
# reproduces 0710 and the positive case would fall.
assert_ships_production_owner() {
  grep -qxF -- "readonly $1=0" "$SUT" || {
    echo "FIXTURE BROKEN: $SUT does not ship '$1=0'. Every case here rewrites that constant, so" >&2
    echo "                nothing else in this suite can see the value the box actually runs." >&2
    exit 1
  }
}
assert_ships_production_owner SECRETS_DIR_OWNER
assert_ships_production_owner ENV_FILE_OWNER

# THE OWNER SEAM (#1319, #1320), AND WHY IT MOVES THE EXPECTATION RATHER THAN THE FILESYSTEM.
# --check asserts two ABSOLUTE owners — uid 0, root, for the secrets directory and for
# deploy/.env. This suite does not run as root and cannot `chown`, so the fixture's directory and
# its .env are owned by this account instead. The rig therefore moves the other side: the SUT
# copy's two owner constants are rewritten to whatever owns the fixture. That is the same move
# jobbliggaren-reconcile.test.sh makes for the #1295 ownership cases, where the docker stub
# reports ids that do or do not match the directory this unprivileged process owns — and it makes
# BOTH arms reachable without root, on Windows and on the ubuntu runner alike.
#
# TWO VARIABLES, NOT ONE, and the isolation is the whole reason. With a single expectation a
# wrong-owner case would fire the directory arm and the .env arm together, and neither could be
# shown to work on its own — the fail-open shape this suite's %g-vs-%u case exists to refuse
# ("Only the correct pair passes"). Each case sets exactly the one it is measuring.
readonly FIXTURE_OWNER="$(id -u)"
SUT_SECRETS_DIR_OWNER="$FIXTURE_OWNER"
SUT_ENV_FILE_OWNER="$FIXTURE_OWNER"

# Set per case, never left over: a stale expectation is a case measuring its neighbour's
# condition. seed_all_secrets calls this, so the default for every case is "both correct".
reset_owner_expectations() {
  SUT_SECRETS_DIR_OWNER="$FIXTURE_OWNER"
  SUT_ENV_FILE_OWNER="$FIXTURE_OWNER"
}

pass=0
fail=0
skipped=0

# The five files the running stack needs. Deliberately RESTATED here rather than sourced from
# the SUT: a test that derives its expectation from the code under test cannot detect the code
# dropping an entry. If these two lists disagree, that disagreement is the finding.
readonly -a EXPECTED_FILES=(
  "FieldEncryption__LocalMasterKeyBase64"
  "FieldEncryption__LocalMasterKeyId"
  "AuditPseudonymization__PepperBase64"
  "CompanyWatchPseudonymization__PepperBase64"
  "CvReviewFingerprintPseudonymization__PepperBase64"
)

# The host-only files (#197). Restated here for the same reason as the list above: a test that
# derives its expectation from the code under test cannot detect the code dropping an entry.
# These live in a DIFFERENT directory, and that separation is the control — see
# jobbliggaren-tmpfiles.conf. A case that seeded them into $SECRETS would pass while the
# structural property it exists to protect was gone.
readonly -a EXPECTED_HOST_FILES=(
  "Backup__RcloneConfigBase64"
)

# The two files that are required ONLY when EMAIL_PROVIDER=Scaleway. Restated here for the same
# reason as the lists above — a test deriving its expectation from the code under test cannot
# detect the code dropping an entry — and they are deliberately NOT seeded by
# seed_all_secrets(): the whole point of the cases below is that a stack without them is
# healthy until the provider is flipped.
#
# Each gets its own case below rather than one representative, and here that is more than the
# usual argument: the two rotate independently (#183), so "one placed, the other not" is a state
# an operator reaches on an ordinary rotation rather than only by mistake.
readonly -a EXPECTED_SCALEWAY_FILES=(
  "Email__Scaleway__SecretKey"
  "Email__Scaleway__ProjectId"
)

# The three .env lines the flip needs beside the files. Restated for the same reason, and kept as
# a list so a case can hold every one but the variable under test.
readonly -a EXPECTED_SCALEWAY_VARS=(
  "EMAIL_SCALEWAY_SECRET_KEY_FILE"
  "EMAIL_SCALEWAY_PROJECT_ID_FILE"
  "EMAIL_SCALEWAY_REGION"
)

# Whether this filesystem honours chmod at all. Git Bash on Windows does not — `chmod 0710`
# returns 0 and the directory stays 0755 — so the directory-mode cases cannot be measured
# there. They are SKIPPED LOUDLY rather than silently tolerated: a suite that quietly drops a
# case on the developer's machine and runs it only in CI is a suite whose local green means
# less than it appears to. CI runs on ubuntu, where they execute.
MODE_ENFORCED=no
probe=$(mktemp -d "$TMPROOT/modeprobe.XXX")
chmod 0710 "$probe" 2>/dev/null || true
[ "$(stat -c '%a' "$probe" 2>/dev/null)" = "710" ] && MODE_ENFORCED=yes
readonly MODE_ENFORCED
rm -rf "$probe"

seed_all_secrets() {
  rm -rf "$TMPROOT/run"
  # The .env fixture is reset HERE rather than by each case, so "no provider set" is the state a
  # case starts from structurally instead of by being written before the block that sets one.
  # It was order-dependent until 2026-08-12: nothing mismeasured, but the property held because
  # of where the SES block sat in the file, which is not a property at all.
  rm -f "$ENV_FIXTURE"
  reset_owner_expectations
  mkdir -p "$SECRETS"
  # 0710 is the mode the running stack needs and the mode --check asserts: root owns the
  # directory, the container's group traverses it. The fixture must reproduce the production
  # shape, not a convenient one.
  chmod 0710 "$SECRETS" 2>/dev/null || true
  for f in "${EXPECTED_FILES[@]}"; do
    printf '%s' "seeded-value-for-$f" > "$SECRETS/$f"
  done
  mkdir -p "$HOST_SECRETS"
  chmod 0700 "$HOST_SECRETS" 2>/dev/null || true
  for f in "${EXPECTED_HOST_FILES[@]}"; do
    printf '%s' "seeded-value-for-$f" > "$HOST_SECRETS/$f"
  done
}

# THE DELIVERING BASELINE (#1735). api refuses to boot on a provider that cannot deliver, so a case
# whose subject is anything else starts from a box configured to send, or the provider refusal
# answers first and the case measures it instead of its own subject.
seed_delivering_box() {
  seed_all_secrets
  local k
  for k in "${EXPECTED_SCALEWAY_FILES[@]}"; do printf '%s' "seeded-value-for-$k" > "$SECRETS/$k"; done
  write_env "SITE_HOST=jobbliggaren.se" "EMAIL_PROVIDER=Scaleway" "EMAIL_SCALEWAY_SECRET_KEY_FILE=/x" \
    "EMAIL_SCALEWAY_PROJECT_ID_FILE=/y" "EMAIL_SCALEWAY_REGION=fr-par" \
    "EMAIL_SCALEWAY_KEY_EXPIRES_AT=$(date -u -d '+400 days' +%F)"
}

# Builds a copy of the SUT with SECRETS_DIR redirected at the fixture, and PROVES the redirect
# landed. Without that proof a change to the declaration's spelling would leave the copy pointing
# at the real /run path, and every case would measure the host instead of the fixture — passing
# or failing for reasons unrelated to the code. The rig reporting an unmeasured run as a result
# is a known failure class here.
#
# Extracted to one function deliberately: three call sites used to build this copy, two of them
# with a duplicated and UNVERIFIED sed. On a runner that happened to have /run/jobbliggaren/secrets
# populated, those two would have passed for the wrong reason.
make_sut_copy() {
  local sut_copy="$TMPROOT/sut.sh"
  sed \
    -e "s#^readonly SECRETS_DIR=.*#readonly SECRETS_DIR=$SECRETS#" \
    -e "s#^readonly HOST_SECRETS_DIR=.*#readonly HOST_SECRETS_DIR=$HOST_SECRETS#" \
    -e "s#^readonly API_SECRETS_DIR=.*#readonly API_SECRETS_DIR=$API_SECRETS#" \
    -e "s#^readonly WORKER_SECRETS_DIR=.*#readonly WORKER_SECRETS_DIR=$WORKER_SECRETS#" \
    -e "s#^readonly ENV_FILE=.*#readonly ENV_FILE=$ENV_FIXTURE#" \
    -e "s#^readonly SECRETS_DIR_OWNER=.*#readonly SECRETS_DIR_OWNER=$SUT_SECRETS_DIR_OWNER#" \
    -e "s#^readonly ENV_FILE_OWNER=.*#readonly ENV_FILE_OWNER=$SUT_ENV_FILE_OWNER#" \
    "$SUT" > "$sut_copy"
  grep -qxF "readonly SECRETS_DIR=$SECRETS" "$sut_copy" || {
    echo "FIXTURE BROKEN: SECRETS_DIR redirect did not apply — the suite would measure the host" >&2
    exit 1
  }
  grep -qxF "readonly HOST_SECRETS_DIR=$HOST_SECRETS" "$sut_copy" || {
    echo "FIXTURE BROKEN: HOST_SECRETS_DIR redirect did not apply — the suite would measure the host" >&2
    exit 1
  }
  # Same proof as the two above, and it earns its place for a sharper reason: the mail cases are
  # the only ones whose EXPECTED result depends on a file's CONTENT rather than its presence. An
  # unapplied redirect here would point at the real /opt/jobbliggaren/deploy/.env, which on a
  # developer machine and on a CI runner alike does not exist — so email_provider would answer
  # `console`, the provider-is-Scaleway cases would measure the not-Scaleway branch, and BOTH
  # would still report the exit code they wanted. Green for the opposite reason.
  grep -qxF "readonly ENV_FILE=$ENV_FIXTURE" "$sut_copy" || {
    echo "FIXTURE BROKEN: ENV_FILE redirect did not apply — the suite would measure the host" >&2
    exit 1
  }
  grep -qxF "readonly API_SECRETS_DIR=$API_SECRETS" "$sut_copy" || {
    echo "FIXTURE BROKEN: API_SECRETS_DIR redirect did not apply — the suite would measure the host" >&2
    exit 1
  }
  grep -qxF "readonly WORKER_SECRETS_DIR=$WORKER_SECRETS" "$sut_copy" || {
    echo "FIXTURE BROKEN: WORKER_SECRETS_DIR redirect did not apply — the suite would measure the host" >&2
    exit 1
  }
  # THE TWO OWNER REDIRECTS, PROVEN FOR A REASON THE OTHERS DO NOT CARRY. An unapplied redirect
  # here does not point the suite at the host — it leaves the constant at its production value 0,
  # which no fixture path is owned by. Every exit-0 case in this file would then fail with a
  # posture line, which reads as a broken SUT rather than a broken rig: the suite would be
  # reporting a defect in the thing it is measuring, caused by itself. Measured before this proof
  # existed: 5 of 66 cases went red for exactly that reason.
  grep -qxF "readonly SECRETS_DIR_OWNER=$SUT_SECRETS_DIR_OWNER" "$sut_copy" || {
    echo "FIXTURE BROKEN: SECRETS_DIR_OWNER redirect did not apply — every exit-0 case would" >&2
    echo "                report a posture fault against the rig, not against the SUT" >&2
    exit 1
  }
  grep -qxF "readonly ENV_FILE_OWNER=$SUT_ENV_FILE_OWNER" "$sut_copy" || {
    echo "FIXTURE BROKEN: ENV_FILE_OWNER redirect did not apply — every exit-0 case with an .env" >&2
    echo "                would report a posture fault against the rig, not against the SUT" >&2
    exit 1
  }
  printf '%s' "$sut_copy"
}

# The provider is written by the case that needs it, never left over from the previous one:
# these cases differ ONLY in this file's content, so a stale value is a case measuring its
# neighbour's condition.
set_env_provider() {
  local value="${1:-}"
  if [ -z "$value" ]; then
    rm -f "$ENV_FIXTURE"
    return
  fi
  write_env "SITE_HOST=jobbliggaren.se" "EMAIL_PROVIDER=$value"
}

# Writes the fixture verbatim, one argument per line. The parser cases need RAW lines rather
# than a value: every form that broke the first implementation is a property of the LINE — an
# export prefix, a colon delimiter, a trailing comment — and a helper taking a value cannot
# express any of them. Passing no arguments writes an .env that EXISTS and is EMPTY, which is a
# distinct state from having no file at all.
write_env() {
  : > "$ENV_FIXTURE"
  # 0600 IS THE PRODUCTION SHAPE AND THE FIXTURE MUST CARRY IT, for the same reason
  # seed_all_secrets chmods the directory 0710: a fixture built by the runner's umask is 0644,
  # which is a state --check now REFUSES (#1320). Leaving it would make every mail case a posture
  # case by accident, and the wrong-mode case below would then prove nothing — it would be
  # measuring the default rather than a deviation from it. Best-effort, like every other chmod
  # here: a filesystem that ignores it takes the announced skip.
  chmod 0600 "$ENV_FIXTURE" 2>/dev/null || true
  local line
  for line in "$@"; do printf '%s\n' "$line" >> "$ENV_FIXTURE"; done
}

run_check() {
  PATH="/usr/bin:/bin" bash "$(make_sut_copy)" --check >"$TMPROOT/out" 2>&1
}

# The host-only detector is a SEPARATE entry point since #1329, so it needs a separate runner.
# Same fixture, same redirected copy — only the argument differs.
run_check_host() {
  PATH="/usr/bin:/bin" bash "$(make_sut_copy)" --check-host >"$TMPROOT/out" 2>&1
}

# The two summaries, by a substring unique to each. Bound to the SUMMARY and never to a per-line
# message, because which entry point answered is invisible to every `MISSING:` assertion here.
readonly BLOCKING_SUMMARY="crash-loop by design"
readonly HOST_ONLY_SUMMARY="A host-only secret is absent"

# Asserts the blocking summary, and the ABSENCE of the host-only one. The negative half is what
# makes it a pin: a check moved to the wrong entry point still prints its own MISSING line, still
# exits 1, and still satisfies every other assertion in this suite.
assert_blocking_summary() {
  local desc="$1"
  if grep -qF "$BLOCKING_SUMMARY" "$TMPROOT/out" && ! grep -qF "$HOST_ONLY_SUMMARY" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   $desc summarises as blocking"
  else
    fail=$((fail + 1)); echo "  FAIL $desc did not summarise as blocking" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

expect_check_host() {
  local want="$1" desc="$2"
  local got=0
  run_check_host || got=$?
  if [ "$got" -eq "$want" ]; then
    pass=$((pass + 1)); echo "  ok   $desc (exit $got)"
  else
    fail=$((fail + 1)); echo "  FAIL $desc — wanted exit $want, got $got" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

expect_check() {
  local want="$1" desc="$2"
  local got=0
  run_check || got=$?
  if [ "$got" -eq "$want" ]; then
    pass=$((pass + 1))
    echo "  ok   $desc (exit $got)"
  else
    fail=$((fail + 1))
    echo "  FAIL $desc — wanted exit $want, got $got" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

echo "jobbliggaren-inject-secrets.sh --check"

echo "-- the positive case"
if [ "$MODE_ENFORCED" = "yes" ]; then
  seed_delivering_box
  expect_check 0 "every secret present on a box configured to send is a pass"
else
  skipped=$((skipped + 1))
  echo "  SKIP positive case: --check asserts directory mode 0710 and this filesystem does not"
  echo "       honour chmod (Git Bash/Windows). It RUNS in CI on ubuntu."

  # Recover what CAN be measured here. Without this, a chmod-less run has NO exit-0 assertion
  # at all -- the positive case is skipped and the docker case asserts only that docker was not
  # invoked -- so the file loop's happy path would go entirely unmeasured locally.
  seed_all_secrets
  run_check || true
  if grep -q "MISSING:" "$TMPROOT/out"; then
    fail=$((fail + 1))
    echo "  FAIL with all five files seeded, --check still reported a MISSING file" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  else
    pass=$((pass + 1))
    echo "  ok   with all five seeded, no file is reported missing (mode branch not measured)"
  fi
fi

echo "-- every secret is individually load-bearing"
for missing in "${EXPECTED_FILES[@]}"; do
  seed_all_secrets
  rm -f "$SECRETS/$missing"
  expect_check 1 "missing $missing is detected"

  # The journal line must NAME the file. An operator reading `systemctl --failed` at 03:00
  # needs to know which one, and a bare exit code does not carry that.
  if grep -qF "MISSING: ${SECRETS}/${missing}" "$TMPROOT/out"; then
    pass=$((pass + 1))
    echo "  ok   the failure names $missing"
  else
    fail=$((fail + 1))
    echo "  FAIL the failure did not name $missing" >&2
  fi
done

echo "-- the host-only secrets answer on their OWN entry point (#1329)"
# Their absence has a different consequence from a missing master key — the stack keeps serving
# and only the nightly backup stops — so since the split they are a different check, a different
# unit and a different alarm. The message is asserted, not just the exit code.
for missing in "${EXPECTED_HOST_FILES[@]}"; do
  seed_all_secrets
  rm -f "$HOST_SECRETS/$missing"
  expect_check_host 1 "missing $missing is detected by --check-host"
  if grep -qF "MISSING: ${HOST_SECRETS}/${missing}" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   the failure names $missing in the host-only directory"
  else
    fail=$((fail + 1)); echo "  FAIL the failure did not name $missing" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

echo "-- THE WHOLE POINT OF THE SPLIT: --check is silent about the host-only set (#1329)"
# THIS IS THE CASE THE SPLIT EXISTS FOR, and it is a counterfactual, not a tautology. Before it,
# an absent rclone credential failed --check, so jobbliggaren-secrets-present.timer could not be
# enabled until #197's ops half landed — and enabling it anyway put a permanent entry on
# `systemctl --failed`. Measured on the box 2026-08-13. That entry holds heartbeat P1 red:
# one page, then a surface deaf to the next fault (host-detection.md §7, expecter
# side, 2026-08-17). Both halves are asserted: --check goes GREEN, --check-host goes RED,
# in one and the
# same fixture state.
#
# Mode-gated because --check asserts the directory mode, which a chmod-less filesystem cannot
# reproduce; the --check-host half needs no such gate and is asserted above regardless.
if [ "$MODE_ENFORCED" = "yes" ]; then
  seed_delivering_box
  rm -f "$HOST_SECRETS/Backup__RcloneConfigBase64"
  expect_check 0 "--check passes with the host-only credential absent"
  expect_check_host 1 "--check-host fails in the very same state"
else
  skipped=$((skipped + 2))
  echo "  SKIP the split's counterfactual: --check asserts directory mode and this filesystem"
  echo "       does not honour chmod. It RUNS in CI."
fi

# THE DIRECTORIES MUST NOT BE INTERCHANGEABLE, and this is the case that says so. Seeding the
# credential into the MOUNTED directory instead of the host-only one must still read as missing:
# if --check-host accepted either location, the structural separation that keeps the credential
# away from api and worker could be undone by an operator's typo and nothing would report it.
seed_all_secrets
rm -f "$HOST_SECRETS/Backup__RcloneConfigBase64"
printf '%s' "seeded-in-the-wrong-place" > "$SECRETS/Backup__RcloneConfigBase64"
run_check_host || true
if grep -qF "MISSING: ${HOST_SECRETS}/Backup__RcloneConfigBase64" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   the credential in the MOUNTED directory does not satisfy the check"
else
  fail=$((fail + 1)); echo "  FAIL a credential in the container-readable directory was accepted" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- every CRASH-LOOP branch of --check reaches the BLOCKING summary, and only those (#1328)"
# ⚠ AMENDED 2026-08-16 (#183 E4): the claim was "every branch", and that stopped being true when
# --check gained the key-expiry branches. Those reach a DIFFERENT summary on purpose — an expired
# key is not a crash-loop, and the advance notice is not a fault at all. They are pinned in their
# own block below, which asserts the blocking summary ABSENT. Do not add them here: this block's
# invariant is about the branches that DO crash-loop, and widening it would erase the distinction
# the expiry work exists to draw.
# WHAT THE SPLIT DID NOT REMOVE. --check now answers for one set, so its single summary is true
# of every route that reaches it — but "every route" is still six branches, and which summary a
# branch reaches is invisible to every per-line and exit-code assertion in this file. Measured
# 2026-08-13 on the pre-split shape: moving the INVALID-provider branch alone to the host counter
# left the ENTIRE suite green while --check told the operator the stack was serving over a box
# AddEmailSender refuses to start. The same blindness would let a branch drift to --check-host.
#
# The host-only summary is asserted ABSENT in each case, which is what makes these pins rather
# than restatements of the exit code.
#
# Mode-gated, and not incidentally: where chmod is unavailable the WRONG MODE branch fires in
# every case, so each would pass for a reason that is not its own.
if [ "$MODE_ENFORCED" = "yes" ]; then
  # EVERY BLOCKING BRANCH, ONE ISOLATED CASE EACH — not one representative. Measured 2026-08-13:
  # moving the INVALID-provider branch alone from `missing` to `host_missing` left the ENTIRE
  # suite green while --check told the operator the stack was serving over a box AddEmailSender
  # refuses to start. Every other assertion here binds to a per-line string or to exit 1, and a
  # miscounted branch changes neither. Each case below isolates ONE branch, so a pass measures
  # that branch alone.
  #
  # The `-d` branch for SECRETS_DIR is deliberately absent, and named rather than faked: with no
  # directory the five file branches fire too, so no fixture can isolate it. The file loop's own
  # case below covers the counter it shares.
  seed_all_secrets; rm -f "$SECRETS/FieldEncryption__LocalMasterKeyBase64"; run_check || true
  assert_blocking_summary "a missing crypto file"

  seed_all_secrets; chmod 0700 "$SECRETS"; run_check || true
  assert_blocking_summary "a wrong directory mode"

  seed_all_secrets; set_env_provider "Resend"; run_check || true
  assert_blocking_summary "an invalid EMAIL_PROVIDER"

  # Scaleway files absent, all three .env variables set — so the variable branch stays quiet and
  # the file branch is the only one firing.
  seed_all_secrets
  write_env "EMAIL_PROVIDER=Scaleway" "EMAIL_SCALEWAY_SECRET_KEY_FILE=/x" \
    "EMAIL_SCALEWAY_PROJECT_ID_FILE=/y" "EMAIL_SCALEWAY_REGION=fr-par"
  run_check || true
  assert_blocking_summary "a missing Scaleway credential file"

  # The mirror: files present, one variable unset.
  seed_all_secrets
  for k in "${EXPECTED_SCALEWAY_FILES[@]}"; do printf '%s' "seeded-value-for-$k" > "$SECRETS/$k"; done
  write_env "EMAIL_PROVIDER=Scaleway" "EMAIL_SCALEWAY_SECRET_KEY_FILE=/x" \
    "EMAIL_SCALEWAY_PROJECT_ID_FILE=/y"
  run_check || true
  assert_blocking_summary "an unset EMAIL_SCALEWAY_REGION"

  # BOTH SETS ABSENT — the state the box is in after EVERY reboot, since /run is tmpfs. Since the
  # split the two entry points answer independently, so this case pins that independence in the
  # one state where a shared predicate would show: --check must still summarise as blocking, and
  # must not borrow the host-only wording for a host-only file it no longer reads.
  seed_all_secrets
  rm -f "$SECRETS/FieldEncryption__LocalMasterKeyBase64"
  rm -f "$HOST_SECRETS/Backup__RcloneConfigBase64"
  run_check || true
  assert_blocking_summary "both sets absent (the post-reboot state)"

  # And --check must not NAME the host-only file at all: it is no longer its business, and a
  # MISSING line for a file this entry point does not own is how the two sets creep back together.
  if ! grep -qF "$HOST_SECRETS" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   --check does not mention the host-only directory"
  else
    fail=$((fail + 1)); echo "  FAIL --check still reports on the host-only set" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
else
  skipped=$((skipped + 7))
  echo "  SKIP summary cases: this filesystem does not honour chmod, so the mode branch sets the"
  echo "       blocking counter in every case and each would pass for a reason that is not its"
  echo "       own. Six branch cases plus the host-only-directory pin. They RUN in CI."
fi

echo "-- the key's expiry date: which branch, which summary, which exit (#183 E4)"
# THE ONE BRANCH SET IN --check THAT IS NOT A CRASH-LOOP, and the distinction is the whole point:
# an EXPIRED key exits non-zero onto the fault surface, while the advance NOTICE exits 0 and must
# NOT reach the blocking summary. Folding the notice back into `missing` — which is exactly what
# a later edit would do if nothing pinned it — leaves every other assertion in this file green
# while a healthy box latches systemctl --failed for the whole notice window, suppressing the
# transition every heartbeat predicate needs in order to notify. That is #1328's defect in a new
# branch, so it gets #1328's treatment: one isolated case each, bound to MESSAGES.
#
# EVERY FIXTURE DATE IS COMPUTED FROM `date`, never written as a literal. A hardcoded 2027-08-16
# passes today and silently becomes an EXPIRED test in August 2027 — a case that still reports
# green while measuring the opposite branch.
seed_scaleway_flip() {   # seed_scaleway_flip <expiry-line...> — provider + files + pointers set
  seed_all_secrets
  local k
  for k in "${EXPECTED_SCALEWAY_FILES[@]}"; do printf '%s' "seeded-value-for-$k" > "$SECRETS/$k"; done
  write_env "EMAIL_PROVIDER=Scaleway" "EMAIL_SCALEWAY_SECRET_KEY_FILE=/x" \
    "EMAIL_SCALEWAY_PROJECT_ID_FILE=/y" "EMAIL_SCALEWAY_REGION=fr-par" "$@"
}

# want_exit · a substring that must appear ("" = assert nothing) · whether the BLOCKING summary
# must be present · description. The blocking half is the pin; exit code alone cannot say which
# summary an operator was shown.
expect_expiry() {
  local want_exit="$1" want_line="$2" want_blocking="$3" desc="$4"
  local got=0 ok=1
  run_check || got=$?
  [ "$got" -eq "$want_exit" ] || ok=0
  if [ -n "$want_line" ] && ! grep -qF "$want_line" "$TMPROOT/out"; then ok=0; fi
  if grep -qF "$BLOCKING_SUMMARY" "$TMPROOT/out"; then
    [ "$want_blocking" = "yes" ] || ok=0
  else
    [ "$want_blocking" = "no" ] || ok=0
  fi
  if [ "$ok" -eq 1 ]; then
    pass=$((pass + 1)); echo "  ok   $desc (exit $got)"
  else
    fail=$((fail + 1)); echo "  FAIL $desc — wanted exit $want_exit, got $got" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

# MODE-GATED FOR THE SAME REASON AS THE #1328 BLOCK, and here it bites harder: where chmod is
# unavailable the WRONG MODE branch sets `missing` in EVERY case, so the exit-0 cases can never
# reach 0 and the exit-1 cases reach it through the wrong branch, carrying the blocking summary
# this block exists to assert ABSENT. Measured while writing these: all seven failed on a Windows
# filesystem with the expiry logic entirely correct. They RUN in CI (build.yml sets
# JBL_REQUIRE_MODE_CASES=1 on ubuntu, where a skip is an error).
if [ "$MODE_ENFORCED" = "yes" ]; then
seed_scaleway_flip "EMAIL_SCALEWAY_KEY_EXPIRES_AT=$(date -u -d '+5 days' +%F)"
expect_expiry 0 "NOTICE: the Scaleway API key expires" no \
  "a key inside the notice window is a journal line, not a fault"

# THE COUNTERFACTUAL, and without it the case above passes for the wrong reason: a check that
# never fires at all would also exit 0 and print no blocking summary. This one proves the notice
# window has an outside edge.
seed_scaleway_flip "EMAIL_SCALEWAY_KEY_EXPIRES_AT=$(date -u -d '+400 days' +%F)"
expect_expiry 0 "all secrets present" no \
  "a key far outside the notice window is silent"

seed_scaleway_flip "EMAIL_SCALEWAY_KEY_EXPIRES_AT=$(date -u -d '-1 day' +%F)"
expect_expiry 1 "EXPIRED: the Scaleway API key expired" no \
  "an expired key exits non-zero WITHOUT the crash-loop summary"

seed_scaleway_flip
expect_expiry 1 "MISSING: EMAIL_SCALEWAY_KEY_EXPIRES_AT" no \
  "an unset expiry date under Scaleway fails closed"

seed_scaleway_flip "EMAIL_SCALEWAY_KEY_EXPIRES_AT=not-a-date"
expect_expiry 1 "INVALID: EMAIL_SCALEWAY_KEY_EXPIRES_AT" no \
  "an unreadable expiry date is a failure, never 'no expiry'"

# THE FAIL-OPEN `date` ALONE LEAVES: relative forms parse, and they re-resolve against the clock
# every run, so the remaining days never shrink and the notice can never fire. Indistinguishable
# from a healthy key, which is the one direction this check cannot afford.
seed_scaleway_flip "EMAIL_SCALEWAY_KEY_EXPIRES_AT=nextyear"
expect_expiry 1 "INVALID: EMAIL_SCALEWAY_KEY_EXPIRES_AT" no \
  "a self-renewing relative date is rejected by the shape guard"

# PROVIDER-GATED: before the flip the branch must be inert, or every Console box on an old date
# would light up for a key it does not use.
seed_all_secrets
write_env "EMAIL_PROVIDER=Console" "EMAIL_SCALEWAY_KEY_EXPIRES_AT=$(date -u -d '-1 day' +%F)"
expect_expiry 1 "UNDELIVERABLE: EMAIL_PROVIDER" yes \
  "under Console the provider refusal answers (#1735)"
if grep -qF "EXPIRED:" "$TMPROOT/out"; then
  fail=$((fail + 1)); echo "  FAIL an expired date was read while the provider is Console" >&2
else
  pass=$((pass + 1)); echo "  ok   and the key date stays inert while the provider is Console"
fi
if grep -qF "stops api alone" "$TMPROOT/out" && ! grep -qF "api and worker will crash-loop" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   and it says api alone, never api and worker"
else
  fail=$((fail + 1)); echo "  FAIL the Console refusal was not summarised as api alone" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

seed_all_secrets
rm -f "$SECRETS/${EXPECTED_FILES[0]}"
write_env "EMAIL_PROVIDER=Console"
run_check || true
if grep -qF "api and worker will crash-loop" "$TMPROOT/out" && ! grep -qF "worker serves" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a missing file beside Console reports the crash-loop of both, never a serving worker"
else
  fail=$((fail + 1)); echo "  FAIL a missing file beside Console printed a contradictory summary" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi
else
  skipped=$((skipped + 10))
  echo "  SKIP expiry cases: this filesystem does not honour chmod, so the mode branch sets the"
  echo "       blocking counter in every case — the exit-0 cases can never reach 0, and the"
  echo "       exit-1 cases reach it through the wrong branch carrying the summary these pins"
  echo "       assert ABSENT. Ten cases. They RUN in CI."
fi

echo "-- a missing host-only DIRECTORY is the post-reboot state"
seed_all_secrets
rm -rf "$HOST_SECRETS"
run_check_host || true
if grep -qF "MISSING: $HOST_SECRETS (directory does not exist)" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a missing host-only directory is reported as a missing DIRECTORY"
else
  fail=$((fail + 1)); echo "  FAIL a missing host-only directory was not distinguished" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- an EMPTY file is not a present secret"
# Message-bound for the same reason as the whitespace block below: --check reaches exit 1 by
# more than one route, so an exit code alone cannot say WHICH check fired.
seed_all_secrets
: > "$SECRETS/FieldEncryption__LocalMasterKeyBase64"
run_check || true
if grep -qF "MISSING: ${SECRETS}/FieldEncryption__LocalMasterKeyBase64" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a zero-byte master key is reported missing by name"
else
  fail=$((fail + 1)); echo "  FAIL a zero-byte master key was NOT reported missing" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- a WHITESPACE-ONLY file is not a present secret either"
# THE PREDICATE-DIVERGENCE CASE, and it is the one that matters most. The reader trims and
# treats whitespace-only as absent, so a file holding a single space passes a size test while
# the app refuses to boot. Before this case existed, --check used `-s` alone: it reported
# "all secrets present" while api and worker crash-looped, which is a false all-clear on the
# box's only alarm surface. A zero-byte file (above) does NOT cross this threshold — `-s`
# catches that one — so a suite with only the zero-byte case proves nothing about whitespace.
#
# Producible by the actor the runbook itself names: the operator, editing a file by hand during
# rotation, or any `echo > file`. The three peppers have no content validation at all, so
# nothing upstream would reject it.
#
# THE ASSERTION IS ON THE MESSAGE, NOT ON THE EXIT CODE, and that is not decoration. --check
# has more than one reason to exit 1 (a wrong directory mode is another), so on a filesystem
# that ignores chmod the mode branch fires first and the exit code alone would report these
# cases as passing while the whitespace predicate was gone. Measured: with the whitespace half
# of has_usable_content deleted, an exit-code-only assertion stayed green here. Binding to
# "MISSING: <the pepper>" makes the case fail for the one reason it exists to detect.
for ws in " " "  " "$(printf '\n')" "$(printf '\t')"; do
  seed_all_secrets
  printf '%s' "$ws" > "$SECRETS/AuditPseudonymization__PepperBase64"
  run_check || true
  if grep -qF "MISSING: ${SECRETS}/AuditPseudonymization__PepperBase64" "$TMPROOT/out"; then
    pass=$((pass + 1))
    echo "  ok   a whitespace-only pepper is reported missing by name"
  else
    fail=$((fail + 1))
    echo "  FAIL a whitespace-only pepper was NOT reported missing" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

echo "-- the DIRECTORY's mode is load-bearing, not just the files"
# Files present but the directory un-traversable by the container's group is a real crash-loop
# state: systemd-tmpfiles can revoke the injection script's chmod on any later --create. A
# files-only sweep reports that state as healthy, which is the second false all-clear.
if [ "$MODE_ENFORCED" = "yes" ]; then
  seed_all_secrets
  chmod 0700 "$SECRETS"
  expect_check 1 "a 0700 directory (container cannot traverse) is detected"
  if grep -qF "WRONG MODE" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   the failure names the mode problem, not a missing file"
  else
    fail=$((fail + 1)); echo "  FAIL the 0700 directory was reported as a missing file" >&2
  fi
else
  skipped=$((skipped + 2))
  echo "  SKIP directory-mode cases: this filesystem does not honour chmod (Git Bash/Windows)."
  echo "       They RUN in CI on ubuntu. A local green here does not cover them."
fi

echo "-- a missing directory is the post-reboot state"
# OVERDETERMINED, and named as such: with no directory the -d branch fires AND all five file
# branches fire. Deleting the -d check entirely leaves this case green (stat fails, dir_mode
# becomes "?", WRONG MODE fires). So it is bound to the directory branch's own wording, which
# is the only string that distinguishes "no directory" from "the files are gone".
rm -rf "$TMPROOT/run"
run_check || true
if grep -qF "MISSING: $SECRETS (directory does not exist)" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a missing directory is reported as a missing DIRECTORY"
else
  fail=$((fail + 1)); echo "  FAIL a missing directory was not distinguished from missing files" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- --check never touches docker"
# It runs at boot, potentially before dockerd. If it ever shells out to docker, a boot-time
# run would fail for the wrong reason and the alarm would mean something other than what it
# says. Proven by putting a docker on PATH that fails loudly if invoked.
seed_all_secrets
# The probe must CROSS the branch it is testing. With no .env the mail branch is skipped
# entirely, so this case would have proven docker-freedom only of the code path that existed
# before the mail work — and that branch, which is the one that reads a file, would be the
# unproven one. Scaleway is set so the whole branch executes under the poisoned PATH.
set_env_provider "Scaleway"
mkdir -p "$TMPROOT/bin"
cat >"$TMPROOT/bin/docker" <<'EOF'
#!/usr/bin/env bash
echo "DOCKER WAS INVOKED" >&2
exit 97
EOF
chmod +x "$TMPROOT/bin/docker"
sut_copy=$(make_sut_copy)
got=0
PATH="$TMPROOT/bin:/usr/bin:/bin" bash "$sut_copy" --check >"$TMPROOT/out" 2>&1 || got=$?
# The property under test is "docker was never invoked", which holds regardless of the
# verdict --check reaches, so this case does not depend on the mode assertion.
if ! grep -qF "DOCKER WAS INVOKED" "$TMPROOT/out"; then
  pass=$((pass + 1))
  echo "  ok   --check completed without invoking docker"
else
  fail=$((fail + 1))
  echo "  FAIL --check invoked docker (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- argument handling"
seed_all_secrets
got=0
PATH="/usr/bin:/bin" bash "$(make_sut_copy)" --nonsense >"$TMPROOT/out" 2>&1 || got=$?
if [ "$got" -eq 1 ] && grep -qF "unknown argument" "$TMPROOT/out"; then
  pass=$((pass + 1))
  echo "  ok   an unknown argument is refused, never treated as --check"
else
  fail=$((fail + 1))
  echo "  FAIL an unknown argument was not refused (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

# A TRAILING ARGUMENT AFTER A FLAG THAT MATCHED, WHICH THE CASE ABOVE CANNOT REACH. `--nonsense`
# matches neither branch and falls to the catch-all; a first argument that DID match never gets
# there, so each branch needs its own guard and each guard needs its own case.
#
# BOUND TO THE MESSAGE, NEVER TO THE EXIT CODE, AND THAT ALONE IS WHAT MAKES THESE
# COUNTERFACTUALS. Exit 1 is shared with the catch-all above and with every absence in the suite,
# so it cannot tell which refusal fired; the parenthetical can. Measured 2026-08-13: each
# `(use <flag> on its own)` string has exactly ONE emitting source, its own guard, so deleting that
# guard puts the string out of reach and the case fells the mutant whatever the fixture holds.
#
# SEEDED COMPLETE FOR TWO OTHER REASONS, neither of them the counterfactual — an earlier revision
# of this comment claimed the seed carried it, which is false in the direction that matters: it
# would invite the next case to copy the seed and bind to the exit code alone.
#   1. It reproduces PRODUCTION'S DAMAGE SHAPE. With the guard gone and the fixture complete,
#      `--check --host` exits 0 saying "all secrets present" — the operator asked about the
#      host-only set, spelled it one keystroke off, and was told the OTHER set was fine. Against an
#      incomplete fixture the same mutant exits 1 with the wrong message, which fails the case for
#      a reason an operator never meets.
#   2. Independence from whatever the previous case left behind — the reason seed_all_secrets
#      clears $TMPROOT/run and $ENV_FIXTURE at all (see its own note: order-dependence was
#      removed 2026-08-12).
for spec in "--check:--host" "--check-host:--host"; do
  flag=${spec%%:*}; extra=${spec#*:}
  seed_all_secrets
  got=0
  PATH="/usr/bin:/bin" bash "$(make_sut_copy)" "$flag" "$extra" >"$TMPROOT/out" 2>&1 || got=$?
  if [ "$got" -eq 1 ] && grep -qF "(use $flag on its own)" "$TMPROOT/out"; then
    pass=$((pass + 1))
    echo "  ok   $flag refuses a trailing argument rather than swallowing it"
  else
    fail=$((fail + 1))
    echo "  FAIL $flag did not refuse '$extra' naming itself (exit $got)" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

echo "-- the Scaleway credentials are conditional on EMAIL_PROVIDER (#183)"
#
# EVERY CASE HERE IS BOUND TO THE FILE NAMES, NEVER TO THE EXIT CODE. Where chmod is
# unavailable the directory-mode branch already sets missing=1, so an exit-code assertion would
# report the wanted number without having measured this condition at all — and the two
# provider-is-Scaleway cases would be indistinguishable from the two provider-is-Console ones.

seed_all_secrets
set_env_provider ""
run_check || true
if ! grep -qE "Email__Scaleway__(SecretKey|ProjectId)|INVALID: EMAIL_PROVIDER" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   no .env at all does not demand the Scaleway credentials"
else
  fail=$((fail + 1)); echo "  FAIL an absent .env demanded the Scaleway credentials" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

seed_all_secrets
set_env_provider "Console"
run_check || true
if ! grep -qE "Email__Scaleway__(SecretKey|ProjectId)|INVALID: EMAIL_PROVIDER" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   EMAIL_PROVIDER=Console does not demand the Scaleway credentials"
else
  fail=$((fail + 1)); echo "  FAIL EMAIL_PROVIDER=Console demanded the Scaleway credentials" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

# One case per file rather than one representative, for the reason the suite already states
# about its other lists: a loop that checked only the first name would report both as covered.
# The OTHER file is seeded in each case, so a passing case measures this file alone. Here it is
# load-bearing beyond that argument: the two secrets have separate rotation lifecycles, so
# "SecretKey placed, ProjectId not yet" is a state an operator reaches on an ordinary rotation
# rather than only by mistake.
for missing_key in "${EXPECTED_SCALEWAY_FILES[@]}"; do
  seed_all_secrets
  set_env_provider "Scaleway"
  for k in "${EXPECTED_SCALEWAY_FILES[@]}"; do
    [ "$k" = "$missing_key" ] && continue
    printf '%s' "seeded-value-for-$k" > "$SECRETS/$k"
  done
  run_check || true
  if grep -qF "MISSING: $SECRETS/$missing_key" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   EMAIL_PROVIDER=Scaleway demands $missing_key"
  else
    fail=$((fail + 1)); echo "  FAIL EMAIL_PROVIDER=Scaleway did not demand $missing_key" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

# CROSSES THE PREDICATE'S OWN THRESHOLD. AddEmailSender compares the provider with
# OrdinalIgnoreCase, so `scaleway` IS Scaleway to the application. A name-exact guard would
# decline to demand the files while the app accepted the value, and the box would boot into
# AddEmailSender's registration-time throw with the credentials absent — precisely the state
# --check exists to catch, missed by the detector itself.
seed_all_secrets
set_env_provider "scaleway"
run_check || true
if grep -qF "MISSING: $SECRETS/Email__Scaleway__SecretKey" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a lower-case scaleway is Scaleway, as it is to AddEmailSender"
else
  fail=$((fail + 1)); echo "  FAIL a lower-case scaleway did not demand the credentials" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

seed_all_secrets
set_env_provider "Scaleway"
for k in "${EXPECTED_SCALEWAY_FILES[@]}"; do
  printf '%s' "seeded-value-for-$k" > "$SECRETS/$k"
done
run_check || true
if ! grep -qE "MISSING: .*Email__Scaleway__" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   EMAIL_PROVIDER=Scaleway with both files present reports neither"
else
  fail=$((fail + 1)); echo "  FAIL a present Scaleway credential was still reported missing" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- each login provider's client secret is conditional on its client id or its pointer (#1744, #1745)"
#
# Bound to the file name and the pointer line, never to the exit code, for the reason the Scaleway
# block states. Each case starts from the delivering box, so no mail line answers first, and each
# asserts api ALONE: the worker never reads a provider's key. One call per row of the script's
# OAUTH_CLIENT_SECRETS.
oauth_client_cases() {   # oauth_client_cases <secret file> <env prefix> <sample client id>
  local file="$1" prefix="$2" sample_id="$3" trigger

  seed_delivering_box
  run_check || true
  if ! grep -qE "$file|AUTH_OAUTH_${prefix}" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   a box without a $prefix client demands nothing for it"
  else
    fail=$((fail + 1)); echo "  FAIL a box without a $prefix client demanded its secret" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi

  for trigger in "AUTH_OAUTH_${prefix}_CLIENT_ID=$sample_id" \
                 "AUTH_OAUTH_${prefix}_CLIENT_SECRET_FILE=/run/app-secrets/$file"; do
    seed_delivering_box
    printf '%s\n' "$trigger" >> "$ENV_FIXTURE"
    run_check || true
    if grep -qF "MISSING: $SECRETS/$file" "$TMPROOT/out"; then
      pass=$((pass + 1)); echo "  ok   ${trigger%%=*} alone demands $file"
    else
      fail=$((fail + 1)); echo "  FAIL ${trigger%%=*} alone did not demand $file" >&2
      sed 's/^/       /' "$TMPROOT/out" >&2
    fi
    # Mode-gated: where chmod is ignored the directory branch sets the blocking counter first, and
    # its api-and-worker summary would answer instead of this one.
    if [ "$MODE_ENFORCED" = "yes" ]; then
      if grep -qF "stops api alone" "$TMPROOT/out" && ! grep -qF "api and worker will crash-loop" "$TMPROOT/out"; then
        pass=$((pass + 1)); echo "  ok   and it stops api alone, never api and worker"
      else
        fail=$((fail + 1)); echo "  FAIL ${trigger%%=*} was not summarised as api alone" >&2
        sed 's/^/       /' "$TMPROOT/out" >&2
      fi
    else
      skipped=$((skipped + 1))
      echo "  SKIP the api-alone summary for ${trigger%%=*}: this filesystem does not honour chmod."
    fi
  done

  seed_delivering_box
  printf '%s' "seeded-value-for-$file" > "$SECRETS/$file"
  printf '%s\n' "AUTH_OAUTH_${prefix}_CLIENT_ID=$sample_id" >> "$ENV_FIXTURE"
  run_check || true
  if grep -qF "MISSING: AUTH_OAUTH_${prefix}_CLIENT_SECRET_FILE is unset" "$TMPROOT/out" \
    && ! grep -qF "MISSING: $SECRETS/$file" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   a $prefix client id whose secret is present but whose pointer is unset is named"
  else
    fail=$((fail + 1)); echo "  FAIL a $prefix client id without its pointer was not named" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi

  seed_delivering_box
  printf '%s' "seeded-value-for-$file" > "$SECRETS/$file"
  printf '%s\n' "AUTH_OAUTH_${prefix}_CLIENT_ID=$sample_id" \
    "AUTH_OAUTH_${prefix}_CLIENT_SECRET_FILE=/run/app-secrets/$file" >> "$ENV_FIXTURE"
  if [ "$MODE_ENFORCED" = "yes" ]; then
    expect_check 0 "a configured $prefix client with its secret and pointer is a pass"
  else
    run_check || true
    if ! grep -qE "MISSING: .*($file|AUTH_OAUTH_${prefix})" "$TMPROOT/out"; then
      pass=$((pass + 1)); echo "  ok   a configured $prefix client with its secret and pointer reports nothing for it"
    else
      fail=$((fail + 1)); echo "  FAIL a present $prefix secret was still reported missing" >&2
      sed 's/^/       /' "$TMPROOT/out" >&2
    fi
  fi
}

oauth_client_cases "Auth__OAuth__Google__ClientSecret" "GOOGLE" "gate.apps.googleusercontent.com"
oauth_client_cases "Auth__OAuth__GitHub__ClientSecret" "GITHUB" "gate-github-client-id"
oauth_client_cases "Auth__OAuth__LinkedIn__ClientSecret" "LINKEDIN" "gate-linkedin-client-id"

# The providers are independent: one configured client never demands another's secret.
seed_delivering_box
printf '%s' "seeded-value-for-Auth__OAuth__GitHub__ClientSecret" > "$SECRETS/Auth__OAuth__GitHub__ClientSecret"
printf '%s\n' "AUTH_OAUTH_GITHUB_CLIENT_ID=gate-github-client-id" \
  "AUTH_OAUTH_GITHUB_CLIENT_SECRET_FILE=/run/app-secrets/Auth__OAuth__GitHub__ClientSecret" >> "$ENV_FIXTURE"
run_check || true
if ! grep -qE "Auth__OAuth__(Google|LinkedIn)__ClientSecret|AUTH_OAUTH_(GOOGLE|LINKEDIN)" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a configured GitHub client demands nothing for Google or LinkedIn"
else
  fail=$((fail + 1)); echo "  FAIL a configured GitHub client demanded another provider's secret" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

seed_delivering_box
printf '%s' "seeded-value-for-Auth__OAuth__LinkedIn__ClientSecret" > "$SECRETS/Auth__OAuth__LinkedIn__ClientSecret"
printf '%s\n' "AUTH_OAUTH_LINKEDIN_CLIENT_ID=gate-linkedin-client-id" \
  "AUTH_OAUTH_LINKEDIN_CLIENT_SECRET_FILE=/run/app-secrets/Auth__OAuth__LinkedIn__ClientSecret" >> "$ENV_FIXTURE"
run_check || true
if ! grep -qE "Auth__OAuth__(Google|GitHub)__ClientSecret|AUTH_OAUTH_(GOOGLE|GITHUB)" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a configured LinkedIn client demands nothing for Google or GitHub"
else
  fail=$((fail + 1)); echo "  FAIL a configured LinkedIn client demanded another provider's secret" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- A RETIRED PROVIDER NAME IS A BOOT REFUSAL, NOT A QUIETER CONSOLE (#183, E1 b71c14de)"
#
# THIS IS security-auditor's MAJOR 1 FROM E1, AND IT IS THE CASE THAT CLOSES IT. While the
# SES arm existed, `EMAIL_PROVIDER=Ses` was a value the box booted on and this detector answered
# `ses` to. E1 DELETED that arm rather than repointing it: AddEmailSender's switch ends in
# `else throw`, so `Ses` now reaches the same throw as `Resend`, pinned on the application side by
# AddEmailSenderGateTests. A detector that still mapped `ses` to a bootable state — or, worse, to
# `console` — would report "all secrets present" over a stack that refuses to start, on the box's
# only alarm surface, and it would do so for exactly the operator most likely to type it: one
# following a stale instruction, a stale runbook, or this repository's own history.
#
# The mitigation E1 shipped with was "unreachable until E2 itself writes a provider value onto the
# box", and that expires in this very commit — deploy/.env.example now instructs an operator to
# write EMAIL_PROVIDER. So the false-GREEN is closed here, before anything can write one.
#
# BOUND TO THE `INVALID:` LINE AND TO THE VALUE IT NAMES, never to the exit code: --check reaches
# exit 1 by six branches, and on a chmod-less filesystem the mode branch reaches it first. Only
# this string separates "reported the retired name" from "failed for some other reason".
#
# BOTH CASES ALSO ASSERT THAT NO CREDENTIAL IS DEMANDED. A mutant that kept a `ses)` arm alive
# would print MISSING lines for the Scaleway files instead of INVALID, exit 1 all the same, and
# satisfy any assertion that only read the exit code.
for retired in "Ses" "ses" "Resend"; do
  seed_all_secrets
  set_env_provider "$retired"
  run_check || true
  if grep -qF "INVALID: EMAIL_PROVIDER='$retired'" "$TMPROOT/out" \
    && ! grep -qE "MISSING: .*Email__Scaleway__" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   EMAIL_PROVIDER=$retired is INVALID and demands no credential"
  else
    fail=$((fail + 1)); echo "  FAIL EMAIL_PROVIDER=$retired was not reported INVALID" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

# AND THE RETIRED POINTER NAMES ARE INERT. `EMAIL_SES_*` is not a spelling of the current
# variables: nothing reads it, so a leftover line from the SES era must neither demand a file nor
# satisfy a requirement. The fixture sets the provider to Console so the ONLY thing that could
# fire is a surviving SES pointer arm — which is what this case exists to prove is gone.
seed_all_secrets
write_env "EMAIL_PROVIDER=Console" \
  "EMAIL_SES_ACCESS_KEY_ID_FILE=/run/app-secrets/Email__Ses__AccessKeyId" \
  "EMAIL_SES_SECRET_ACCESS_KEY_FILE=/run/app-secrets/Email__Ses__SecretAccessKey" \
  "EMAIL_SES_REGION=eu-north-1"
run_check || true
if ! grep -qE "Email__Ses__|EMAIL_SES_|Email__Scaleway__|INVALID: EMAIL_PROVIDER" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   leftover EMAIL_SES_* lines are read by nothing"
else
  fail=$((fail + 1)); echo "  FAIL a retired EMAIL_SES_* line still reached a branch" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- the .env forms compose accepts, all of which mean Scaleway"
#
# THE FIRST IMPLEMENTATION READ ONLY THE FIRST OF THESE and answered not-configured to the rest,
# which is the fail-OPEN direction: compose renders the value, AddEmailSender throws at
# registration, the containers crash-loop, and --check exits 0 saying "all secrets present" over a
# dead box. All three reviewing agents found it independently.
#
# WHAT COMPOSE v2.40.3 WAS MEASURED ON, 2026-08-12, IS THE FORM AND NOT THE VALUE — delimiter,
# quoting, `export` and inline-comment handling are properties of its parser and are blind to the
# provider name on the right-hand side. The literal changed with #183; the parser behaviour these
# lines are the fixture for did not, and no line below claims a 2026-08-12 measurement of the
# string `Scaleway`.
for env_line in \
  'EMAIL_PROVIDER=Scaleway' \
  'EMAIL_PROVIDER=Scaleway # flippat 2026-08-15' \
  'export EMAIL_PROVIDER=Scaleway' \
  'EMAIL_PROVIDER: Scaleway' \
  'EMAIL_PROVIDER="Scaleway" # quoted plus comment' \
  '  EMAIL_PROVIDER   =   scaleway   ' \
  ; do
  seed_all_secrets
  write_env "SITE_HOST=jobbliggaren.se" "$env_line"
  run_check || true
  if grep -qF "MISSING: $SECRETS/Email__Scaleway__SecretKey" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   [$env_line] is Scaleway"
  else
    fail=$((fail + 1)); echo "  FAIL [$env_line] was not read as Scaleway" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

echo "-- a quoted value KEEPS its hash, and compose treats that as a boot refusal"
# The fix for the parser introduced this one and security-auditor measured it: compose renders
# `<value> # x` for a single-quoted value, which AddEmailSender throws on, while a naive strip
# read it as the bare value and reported a box configured for mail that does not start. WIDER is
# fail-closed everywhere except here, which is why the strip now stops at the closing quote.
seed_all_secrets
write_env "SITE_HOST=jobbliggaren.se" "EMAIL_PROVIDER='Scaleway # not really'"
run_check || true
if grep -qF "INVALID: EMAIL_PROVIDER=" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a quoted hash makes the value unknown, as it is to compose"
else
  fail=$((fail + 1)); echo "  FAIL a quoted hash was stripped and read as Scaleway" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- an .env that exists without the key is the box's state today"
# THE MUTATION THIS EXISTS FOR: `== "scaleway"` -> `!= "console"` survived the whole suite before
# this case, and under it the box's own .env — which has no EMAIL_PROVIDER line at all — would
# take a permanent MISSING. That is verbatim the outcome the design exists to avoid, and no
# case could see it, because every fixture either had no file or had the key.
seed_all_secrets
write_env "SITE_HOST=jobbliggaren.se" "POSTGRES_APP_PASSWORD=x"
run_check || true
if ! grep -qE "Email__Scaleway__|EMAIL_SCALEWAY_|INVALID: EMAIL_PROVIDER" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   an .env with no EMAIL_PROVIDER line demands nothing"
else
  fail=$((fail + 1)); echo "  FAIL an .env with no EMAIL_PROVIDER line demanded mail config" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

# (The "neither Console nor Scaleway is not a quieter Console" case is not repeated here: the
# retired-provider loop above already asserts it for `Resend`, and asserts the stronger property
# that no credential is demanded either. Two homes for one rule is two rules.)

echo "-- a _FILE pointer alone demands the credentials, whatever the provider says"
# EnvFileSecretsConfiguration throws on a pointer naming a path it cannot read and never
# consults Email:Provider, so this is a boot refusal with the provider back on Console — the
# state reached by rolling the flip BACK and rebooting, which a provider-only predicate calls
# healthy.
#
# ONE CASE PER POINTER, not one representative, and here that is more than the usual argument:
# the two secrets have separate rotation lifecycles, so a rollback can plausibly leave EITHER
# pointer behind on its own, and a predicate reading only the first would call the other healthy.
for spec in "EMAIL_SCALEWAY_SECRET_KEY_FILE:Email__Scaleway__SecretKey" \
            "EMAIL_SCALEWAY_PROJECT_ID_FILE:Email__Scaleway__ProjectId"; do
  pointer=${spec%%:*}; file=${spec#*:}
  seed_all_secrets
  write_env "EMAIL_PROVIDER=Console" "${pointer}=/run/app-secrets/${file}"
  run_check || true
  if grep -qF "MISSING: $SECRETS/$file" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   ${pointer} alone demands the files even under Console"
  else
    fail=$((fail + 1)); echo "  FAIL ${pointer} under Console demanded nothing" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

echo "-- injected files do not make the flip complete"
# The other half of the same boot refusal: files present, .env lines absent. One case per
# variable, because a loop checking only the first would report all three as covered.
for scw_var in "${EXPECTED_SCALEWAY_VARS[@]}"; do
  seed_all_secrets
  for k in "${EXPECTED_SCALEWAY_FILES[@]}"; do
    printf '%s' "seeded-value-for-$k" > "$SECRETS/$k"
  done
  # Everything set EXCEPT the one under test, so a pass measures that variable alone.
  lines=("EMAIL_PROVIDER=Scaleway")
  for other in "${EXPECTED_SCALEWAY_VARS[@]}"; do
    [ "$other" = "$scw_var" ] && continue
    lines+=("$other=set-for-fixture")
  done
  write_env "${lines[@]}"
  run_check || true
  if grep -qF "MISSING: ${scw_var} is unset" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   EMAIL_PROVIDER=Scaleway demands ${scw_var}"
  else
    fail=$((fail + 1)); echo "  FAIL a missing ${scw_var} was not reported" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

echo "-- the at-rest posture: the secrets directory's OWNER (#1319)"
# WHAT THIS SECTION MEASURES AND WHY IT CAN. --check now asserts that root owns the secrets
# directory. The suite is not root, so it moves the EXPECTATION (SUT_SECRETS_DIR_OWNER) rather
# than the filesystem — see the seam's note at the top. Both arms are therefore reachable
# unprivileged.
#
# THE PRODUCTION TRIPLE ITSELF (0710 root:<container-gid>) IS NOT MEASURED HERE and cannot be;
# its proof is the cutover row in vps-deploy-stack.md. What is measured is the PREDICATE.

# A uid that is certainly not the fixture's owner, derived from it rather than hard-coded: a
# literal would collide the day this suite runs as that uid, and the case would silently invert.
readonly NOT_FIXTURE_OWNER=$((FIXTURE_OWNER + 1))

# The posture summary, by a substring unique to it. The NEGATIVE half of each assertion below is
# what makes it a pin rather than a coincidence: a posture fault wrongly routed into `missing`
# still prints its own WRONG OWNER line and still exits 1, so only the absence of the crash-loop
# summary tells the two apart — and telling them apart is the whole reason the third flag exists.
readonly POSTURE_SUMMARY="Do not read a serving stack as"

assert_posture_summary() {
  local desc="$1"
  if grep -qF "$POSTURE_SUMMARY" "$TMPROOT/out" && ! grep -qF "$BLOCKING_SUMMARY" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   $desc summarises as posture, not as a crash-loop"
  else
    fail=$((fail + 1)); echo "  FAIL $desc did not summarise as posture" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

assert_output_has() {
  if grep -qF -- "$1" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   $2"
  else
    fail=$((fail + 1)); echo "  FAIL $2 — the output did not name it:" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

assert_output_lacks() {
  if grep -qF -- "$1" "$TMPROOT/out"; then
    fail=$((fail + 1)); echo "  FAIL $2 — the output named it and should not have:" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  else
    pass=$((pass + 1)); echo "  ok   $2"
  fi
}

# EVERY CASE BELOW NEEDS A CLEAN DIRECTORY POSTURE, not only a chmod-able .env — which is why
# this gate sits at the section and not at the mode cases. Where chmod is ignored the fixture
# directory is 0755, --check's own mode arm fires, `missing` is set, and the blocking summary
# prints beside every posture line. That defeats the negative half of assert_posture_summary and
# both independence assertions at once. Measured on Git Bash before the gate moved out: 4 of these
# went red for the platform rather than for the SUT, which is a rig reporting a defect it caused.
if [ "$MODE_ENFORCED" = "yes" ]; then
  seed_delivering_box
  SUT_SECRETS_DIR_OWNER="$NOT_FIXTURE_OWNER"
  expect_check 1 "a secrets directory owned by anyone but root refuses"
  assert_output_has "WRONG OWNER: $SECRETS" "and the line names the directory"
  assert_posture_summary "the directory-owner fault"
  # THE MODE IS CORRECT IN THIS CASE, deliberately. Without that the arm could be piggybacking on
  # the mode branch — both set a flag from the same `if`-chain — and a predicate that only ever
  # fires alongside another is not shown to work.
  assert_output_lacks "WRONG MODE: $SECRETS" "and it is the OWNER arm firing, not the mode arm"
  # INDEPENDENCE, the property this suite's %g-vs-%u case establishes for the other gate: a wrong
  # directory owner must not drag deploy/.env into the report. Without it, one over-broad predicate
  # would satisfy both sections here and neither would have measured its own subject.
  assert_output_lacks "$ENV_FIXTURE" "and it says nothing about deploy/.env"

  # THE REPAIR IS THE DIRECTORY ALONE. `chown -R` from the directory is the defect that produced
  # this state in the first place (#1319: three published repair commands took the operand too),
  # so a repair published here that recursed would re-create it. And a glob cannot be run by the
  # operator it addresses — 0710 denies the read to every non-root user and the shell expands
  # before sudo elevates — which is the same measurement vps-deploy-stack.md row 32b's drill took.
  if grep -qF -- "chown -R" "$TMPROOT/out"; then
    fail=$((fail + 1)); echo "  FAIL the owner repair published a recursive chown" >&2
  else
    pass=$((pass + 1)); echo "  ok   the owner repair is not recursive"
  fi
  if grep -qE -- '(chown|chmod|stat)[^|]*/\*' "$TMPROOT/out"; then
    fail=$((fail + 1)); echo "  FAIL the owner repair published a shell glob the operator cannot expand" >&2
  else
    pass=$((pass + 1)); echo "  ok   the owner repair publishes no glob"
  fi

  echo "-- the at-rest posture: deploy/.env's owner and mode (#1320)"
  # Every permanent plaintext credential the stack has rests on this file's posture, and until
  # #1320 it was prescribed in four places and read by none of them.

  seed_delivering_box
  SUT_ENV_FILE_OWNER="$NOT_FIXTURE_OWNER"
  expect_check 1 "an .env owned by anyone but root refuses"
  assert_output_has "WRONG OWNER: $ENV_FIXTURE" "and the line names the file"
  assert_posture_summary "the .env-owner fault"
  # The mirror of the independence assertion above, and it must be here too: the two arms read two
  # different paths, and either one alone reporting both would go unnoticed with only one direction
  # measured.
  assert_output_lacks "WRONG OWNER: $SECRETS" "and it says nothing about the secrets directory"

  # 0644 — the mode a fresh file gets under the default umask, which is exactly how this drifts
  # in the field: an operator recreates the file and never runs the chmod the four prescriptions
  # ask for.
  seed_delivering_box
  chmod 0644 "$ENV_FIXTURE"
  expect_check 1 "a world-readable .env refuses"
  assert_output_has "WRONG MODE: $ENV_FIXTURE" "and the line names the file and its mode"
  assert_posture_summary "the .env-mode fault"

  # 0640 — the GROUP bit alone. A mask that only covered `other` would call this healthy, and a
  # group-readable credentials file is the shape a "let the deploy group read it" convenience
  # takes. This case is what makes the mask 0077 rather than 0007.
  seed_delivering_box
  chmod 0640 "$ENV_FIXTURE"
  expect_check 1 "a group-readable .env refuses too"
  assert_output_has "WRONG MODE: $ENV_FIXTURE" "and the group bit alone is enough to refuse"

  # 0400 PASSES, AND THIS CASE IS THE MASK'S OTHER HALF. The assertion is "no non-root reader",
  # not "the mode is 600" — jobbliggaren-reconcile.sh wrote that precedent for the files' 0400.
  # An `== 600` implementation passes every case above and fails this one; without it the
  # difference between a property and an opinion about permissions is unmeasured.
  seed_delivering_box
  chmod 0400 "$ENV_FIXTURE"
  expect_check 0 "a stricter-than-prescribed .env (0400) is a pass, not a deviation"

  seed_delivering_box
  chmod 0600 "$ENV_FIXTURE"
  expect_check 0 "the prescribed 0600 with a root-owned directory is a clean posture"

  # A SYMLINKED .env IS MEASURED AT ITS TARGET, and this pair is what fails without the `-L`. A
  # symlink's own mode is 0777 on Linux and means nothing; `chmod` follows the link while a bare
  # `stat` does not, so a link-measuring arm refuses, publishes a chmod, and that chmod changes a
  # target which was already correct — an alarm nobody can clear, which rows 30/32b of
  # vps-deploy-stack.md call worse than no gate at all.
  seed_delivering_box
  mv "$ENV_FIXTURE" "$TMPROOT/env-target"
  chmod 0600 "$TMPROOT/env-target"
  if ln -s "$TMPROOT/env-target" "$ENV_FIXTURE" 2>/dev/null && [ -L "$ENV_FIXTURE" ]; then
    expect_check 0 "a symlinked .env whose TARGET is 0600 is a clean posture, not a refusal"

    # The other direction, so the case above cannot be passing merely because the arm went quiet:
    # the same link over a world-readable target must still refuse.
    chmod 0644 "$TMPROOT/env-target"
    expect_check 1 "and the same link over a 0644 target still refuses"
    assert_output_has "WRONG MODE: $ENV_FIXTURE" "naming the path the operator will chmod"
  else
    skipped=$((skipped + 3))
    echo "  SKIP the symlinked-.env cases: this filesystem does not create symlinks (Windows"
    echo "       without developer mode). They RUN in CI on ubuntu."
  fi
  rm -f "$ENV_FIXTURE" "$TMPROOT/env-target"
else
  skipped=$((skipped + 21))
  echo "  SKIP the whole at-rest posture section: this filesystem does not honour chmod"
  echo "       (Git Bash/Windows), so the directory cannot be put in the 0710 posture these"
  echo "       cases measure against. They RUN in CI on ubuntu, where JBL_REQUIRE_MODE_CASES"
  echo "       makes a skip an error."
fi

echo "-- the delivery read key is conditional on its pointer, and lives in api's own directory (#1981 PR 2)"
# Bound to the read key's own lines, never to the exit code, for the reason the Scaleway block states.
# Each case starts from the delivering box, so no mail line answers first, and from NO api-only
# directory: that is the box the read key never reached. A case seeds the directory when it needs one.
readonly READ_KEY="Email__ScalewayRead__SecretKey"
readonly READ_POINTER="EMAIL_SCALEWAY_READ_SECRET_KEY_FILE=/run/api-secrets/$READ_KEY"
seed_read_key_box() {   # seed_read_key_box <dir|key|none>: the pointer set, and that much placed
  seed_delivering_box
  printf '%s\n' "$READ_POINTER" >> "$ENV_FIXTURE"
  [ "$1" = none ] && return 0
  mkdir -p "$API_SECRETS"
  chmod 0710 "$API_SECRETS" 2>/dev/null || true
  [ "$1" = key ] && printf '%s' "seeded-value-for-$READ_KEY" > "$API_SECRETS/$READ_KEY"
  return 0
}

seed_delivering_box
run_check || true
if ! grep -qE "ScalewayRead|EMAIL_SCALEWAY_READ|api-secrets" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   no pointer demands nothing for the read key, neither its file nor its directory"
else
  fail=$((fail + 1)); echo "  FAIL a box without the read key's pointer was asked for it" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi
if [ "$MODE_ENFORCED" = "yes" ]; then
  expect_check 0 "and that box, with no api-only directory at all, is a pass"
else
  skipped=$((skipped + 1))
  echo "  SKIP the gate-off pass: this filesystem does not honour chmod."
fi

seed_read_key_box dir
run_check || true
if grep -qF "MISSING: $API_SECRETS/$READ_KEY" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   the pointer alone demands $READ_KEY in the api-only directory"
else
  fail=$((fail + 1)); echo "  FAIL the pointer did not demand $READ_KEY" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi
if [ "$MODE_ENFORCED" = "yes" ]; then
  if grep -qF "stops api alone" "$TMPROOT/out" && ! grep -qF "api and worker will crash-loop" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   and it stops api alone, never api and worker"
  else
    fail=$((fail + 1)); echo "  FAIL the missing read key was not summarised as api alone" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
  expect_check 1 "and it is a failure on the fault surface"
else
  skipped=$((skipped + 2))
  echo "  SKIP the api-alone summary for the read key: this filesystem does not honour chmod."
fi

seed_read_key_box none
run_check || true
if grep -qF "MISSING: $API_SECRETS (directory does not exist)" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   the pointer with no api-only directory names the directory"
else
  fail=$((fail + 1)); echo "  FAIL a missing api-only directory was not named" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

# THE DIRECTORIES ARE NOT INTERCHANGEABLE: the key in the directory the worker mounts is the state this
# whole arrangement exists to prevent, and it must never read as present.
seed_read_key_box dir
printf '%s' "seeded-in-the-shared-directory" > "$SECRETS/$READ_KEY"
run_check || true
if grep -qF "MISSING: $API_SECRETS/$READ_KEY" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   the read key in the SHARED directory does not satisfy the check"
else
  fail=$((fail + 1)); echo "  FAIL a read key in the directory the worker mounts was accepted" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

if [ "$MODE_ENFORCED" = "yes" ]; then
  seed_read_key_box key
  expect_check 0 "the pointer with its key in a 0710 api-only directory is a pass"

  seed_read_key_box key
  chmod 0700 "$API_SECRETS"
  expect_check 1 "a 0700 api-only directory (api cannot traverse it) is detected"
  assert_output_has "WRONG MODE: $API_SECRETS" "and the failure names the api-only directory's mode"
  if grep -qF "stops api alone" "$TMPROOT/out" && ! grep -qF "api and worker will crash-loop" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   and that mode stops api alone"
  else
    fail=$((fail + 1)); echo "  FAIL the api-only directory's mode was not summarised as api alone" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi

  # Held to SECRETS_DIR_OWNER, so the seam moves both directories' expectation at once; this case asserts
  # the api-only directory's own line.
  seed_read_key_box key
  SUT_SECRETS_DIR_OWNER="$NOT_FIXTURE_OWNER"
  expect_check 1 "an api-only directory owned by anyone but root refuses"
  assert_output_has "WRONG OWNER: $API_SECRETS" "and the line names the api-only directory"
  reset_owner_expectations
else
  skipped=$((skipped + 6))
  echo "  SKIP the api-only directory's mode, owner and pass cases: this filesystem does not honour chmod."
fi

echo "-- the read key's injection: prompted under its pointer or its switch, and never otherwise (#1981 PR 2)"
# The injection cannot run whole here: it needs root, a terminal and docker. These cases run the SUT's
# own inject_scaleway_read_key, cut out of the redirected copy together with the functions it calls.
# Only its two writers are replaced, by stubs that record what they were asked to do: `install -o`
# needs root, and write_secret's 0400 file cannot be written by a non-root owner.
fn_source() {   # fn_source <file> <name>: the function's definition as the file writes it
  awk -v n="$2" '
    index($0, n "() {") == 1 { p = 1; print; if ($0 ~ /}[[:space:]]*$/) exit; next }
    p { print; if ($0 == "}") exit }' "$1"
}
read_key_lib() {
  local sut_copy lib="$TMPROOT/read-key-lib.sh" name
  sut_copy=$(make_sut_copy)
  {
    grep -E '^readonly (ENV_FILE|SECRETS_DIR|API_SECRETS_DIR|SCALEWAY_READ_SECRET_KEY|DIR_MODE|SECRETS_DIR_OWNER)=' "$sut_copy"
    for name in log die has_usable_content env_value scaleway_read_key_required inject_scaleway_read_key; do
      fn_source "$sut_copy" "$name"
    done
    printf '%s\n' 'install() { printf "INSTALL %s\n" "$*" >&2; }' \
      'write_secret() { printf "WROTE %s/%s\n" "$1" "$4" >&2; }'
  } > "$lib"
  for name in log die has_usable_content env_value scaleway_read_key_required inject_scaleway_read_key; do
    grep -q "^$name() {" "$lib" || { echo "FIXTURE BROKEN: $name() was not found in the SUT" >&2; exit 1; }
  done
  [ "$(grep -c '^readonly ' "$lib")" -eq 6 ] || { echo "FIXTURE BROKEN: a constant was not found in the SUT" >&2; exit 1; }
  printf '%s' "$lib"
}
run_read_key_injection() {   # run_read_key_injection <stdin> [VAR=value...]
  local input="$1" lib got=0
  shift
  lib=$(read_key_lib)
  printf '%s\n' "$input" | env -u JBL_INJECT_SCALEWAY_READ "$@" PATH="/usr/bin:/bin" \
    bash -c 'set -euo pipefail; source "$1"; inject_scaleway_read_key 4242 4343' _ "$lib" >"$TMPROOT/out" 2>&1 || got=$?
  printf '%s' "$got"
}
readonly READ_PROMPT="Value for $READ_KEY"

seed_delivering_box
got=$(run_read_key_injection "never-read")
if [ "$got" -eq 0 ] && ! grep -qF "$READ_PROMPT" "$TMPROOT/out" && ! grep -qF "WROTE" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   no pointer and no switch: no prompt, nothing written"
else
  fail=$((fail + 1)); echo "  FAIL the read key was prompted for or written with its gate off (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi
assert_output_has "INSTALL -d -m 0700 $API_SECRETS" "and the api-only directory is made to exist, closed"
assert_output_has "JBL_INJECT_SCALEWAY_READ=1" "and the switch that places it ahead of the pointer is named"

seed_delivering_box
mkdir -p "$API_SECRETS"
run_read_key_injection "never-read" >/dev/null
assert_output_lacks "INSTALL" "an existing api-only directory is left as it is while the gate is off"

seed_delivering_box
got=$(run_read_key_injection "fixture-read-key" JBL_INJECT_SCALEWAY_READ=1)
assert_output_has "$READ_PROMPT" "the switch prompts for the read key"
assert_output_has "INSTALL -d -m 0710 -o $SUT_SECRETS_DIR_OWNER -g 4343 $API_SECRETS" \
  "and grants the api image's group traversal of the api-only directory alone"
assert_output_has "WROTE $API_SECRETS/$READ_KEY" "and writes the key there, with the api image's ids"
assert_output_lacks "WROTE $SECRETS" "and never into the directory the worker mounts"

# The pointer alone prompts, which is what lists the key in the re-injection after a reboot.
seed_read_key_box none
run_read_key_injection "fixture-read-key" >/dev/null
assert_output_has "$READ_PROMPT" "the pointer alone prompts for the read key"

seed_read_key_box key
run_read_key_injection "never-read" >/dev/null
assert_output_lacks "$READ_PROMPT" "a key already in place is not prompted for again"
assert_output_has "$READ_KEY already present" "and the run says so"

seed_delivering_box
got=$(run_read_key_injection "   " JBL_INJECT_SCALEWAY_READ=1)
if [ "$got" -eq 1 ] && grep -qF "REFUSING: $READ_KEY was empty or whitespace-only" "$TMPROOT/out" && ! grep -qF "WROTE" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a whitespace-only read key is refused at the prompt, and nothing is written"
else
  fail=$((fail + 1)); echo "  FAIL a whitespace-only read key was not refused (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

echo "-- the DMARC mailbox password is conditional on its pointer, and lives in the worker's own directory (#1981 PR 4)"
# Bound to the password's own lines, never to the exit code alone, for the reason the read key's block gives. Each
# case starts from the delivering box and from NO worker-only directory: the box the password never reached.
readonly PASSWORD_FILE="Dmarc__Mailbox__Password"
readonly MAILBOX_POINTER="DMARC_MAILBOX_PASSWORD_FILE=/run/worker-secrets/$PASSWORD_FILE"
readonly WORKER_REFUSES="worker refuses to START"
readonly WORKER_SUMMARY="line above stops worker"
readonly UNREAD_SUMMARY="The BLANK line above is NOT a crash-loop"
# --check reads whether the file exists and whether it is blank. No line it prints may carry the value.
readonly SEEDED_PASSWORD="seeded-value-for-$PASSWORD_FILE"
seed_mailbox_box() {   # seed_mailbox_box <none|dir|password|blank|spaces>: the pointer set, and that much placed
  seed_delivering_box
  printf '%s\n' "$MAILBOX_POINTER" >> "$ENV_FIXTURE"
  [ "$1" = none ] && return 0
  mkdir -p "$WORKER_SECRETS"
  chmod 0710 "$WORKER_SECRETS" 2>/dev/null || true
  case "$1" in
  password) printf '%s' "$SEEDED_PASSWORD" > "$WORKER_SECRETS/$PASSWORD_FILE" ;;
  blank) : > "$WORKER_SECRETS/$PASSWORD_FILE" ;;
  spaces) printf ' \n\t \n' > "$WORKER_SECRETS/$PASSWORD_FILE" ;;
  esac
  return 0
}
assert_stops_worker_alone() {
  if grep -qF "$WORKER_SUMMARY" "$TMPROOT/out" && ! grep -qF "api and worker will crash-loop" "$TMPROOT/out" \
    && ! grep -qF "stops api alone" "$TMPROOT/out"; then
    pass=$((pass + 1)); echo "  ok   $1"
  else
    fail=$((fail + 1)); echo "  FAIL $1 — not summarised as stopping the worker alone" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
}

seed_delivering_box
run_check || true
if ! grep -qE "worker-secrets|DMARC_MAILBOX|Dmarc__" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   no pointer demands nothing for the mailbox password, neither its file nor its directory"
else
  fail=$((fail + 1)); echo "  FAIL a box without the mailbox password's pointer was asked for it" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

# A blank pointer is the not-configured state, and --check raises no alarm over it whatever the directory holds.
seed_delivering_box
printf '%s\n' "DMARC_MAILBOX_PASSWORD_FILE=" >> "$ENV_FIXTURE"
mkdir -p "$WORKER_SECRETS"
chmod 0700 "$WORKER_SECRETS" 2>/dev/null || true
: > "$WORKER_SECRETS/$PASSWORD_FILE"
run_check || true
assert_output_lacks "worker-secrets" "a blank pointer is not configured: no line about a closed directory or a blank file"
if [ "$MODE_ENFORCED" = "yes" ]; then
  expect_check 0 "and that box is a pass"
  seed_delivering_box
  expect_check 0 "and so is a box with no pointer and no worker-only directory at all"
else
  skipped=$((skipped + 2))
  echo "  SKIP the two gate-off passes for the mailbox password: this filesystem does not honour chmod."
fi

seed_mailbox_box dir
run_check || true
assert_output_has "MISSING: $WORKER_SECRETS/$PASSWORD_FILE" "the pointer alone demands $PASSWORD_FILE in the worker-only directory"
assert_output_has "$WORKER_REFUSES" "and names the consequence: the worker refuses to START"
if [ "$MODE_ENFORCED" = "yes" ]; then
  assert_stops_worker_alone "and it stops the worker alone, never api and never both"
  expect_check 1 "and it is a failure on the fault surface"
else
  skipped=$((skipped + 2))
  echo "  SKIP the worker-alone summary for the mailbox password: this filesystem does not honour chmod."
fi

seed_mailbox_box none
run_check || true
assert_output_has "MISSING: $WORKER_SECRETS (directory does not exist)" "the pointer with no worker-only directory names the directory"
assert_output_has "$WORKER_REFUSES" "and that the worker refuses to START"

# THE DIRECTORIES ARE NOT INTERCHANGEABLE: the password in a directory api mounts is the state this arrangement
# exists to prevent, and it must never read as present.
seed_mailbox_box dir
printf '%s' "$SEEDED_PASSWORD" > "$SECRETS/$PASSWORD_FILE"
mkdir -p "$API_SECRETS"
printf '%s' "$SEEDED_PASSWORD" > "$API_SECRETS/$PASSWORD_FILE"
run_check || true
assert_output_has "MISSING: $WORKER_SECRETS/$PASSWORD_FILE" "the password in the shared or the api-only directory does not satisfy the check"

# A BLANK FILE STARTS THE WORKER: the reader stores "" and the ingestion reads nothing. Reported, never as a refused
# start, and through a line that says only that the file is blank.
for shape in blank spaces; do
  seed_mailbox_box "$shape"
  run_check || true
  assert_output_has "BLANK: $WORKER_SECRETS/$PASSWORD_FILE" "a $shape password file is reported as blank"
  assert_output_has "$UNREAD_SUMMARY" "and summarised as a worker that starts and reads no mailbox"
  # Where chmod is ignored the directory's mode arm fires beside it, so the absences are measured only where the
  # fixture holds the production 0710.
  if [ "$MODE_ENFORCED" = "yes" ]; then
    assert_output_lacks "$WORKER_REFUSES" "and never as a refused worker start"
    assert_output_lacks "$WORKER_SUMMARY" "and never with the worker-stops summary"
    expect_check 1 "and a $shape file is a failure on the fault surface"
  else
    skipped=$((skipped + 3))
    echo "  SKIP the $shape file's absences and exit: this filesystem does not honour chmod."
  fi
done

if [ "$MODE_ENFORCED" = "yes" ]; then
  seed_mailbox_box password
  expect_check 0 "the pointer with its password in a 0710 worker-only directory is a pass"
  assert_output_lacks "$SEEDED_PASSWORD" "and no line carries the value"

  seed_mailbox_box password
  chmod 0700 "$WORKER_SECRETS"
  expect_check 1 "a 0700 worker-only directory (the worker cannot traverse it) is detected"
  assert_output_has "WRONG MODE: $WORKER_SECRETS" "and the failure names the worker-only directory's mode"
  assert_output_has "$WORKER_REFUSES" "and that the worker refuses to START on it"
  assert_stops_worker_alone "and that mode stops the worker alone"

  # Held to SECRETS_DIR_OWNER, so the seam moves every directory's expectation at once; this case asserts the
  # worker-only directory's own line and that no refusal fires. The posture flag is not attributable to it:
  # the shared directory's owner line sets the same flag in this case, and no fixture can chown one apart.
  seed_mailbox_box password
  SUT_SECRETS_DIR_OWNER="$NOT_FIXTURE_OWNER"
  expect_check 1 "a worker-only directory owned by anyone but root refuses"
  assert_output_has "WRONG OWNER: $WORKER_SECRETS" "and the line names the worker-only directory"
  assert_posture_summary "the worker-only directory's owner fault"
  assert_output_lacks "$WORKER_SUMMARY" "and it is not reported as stopping the worker"
  reset_owner_expectations
else
  skipped=$((skipped + 10))
  echo "  SKIP the worker-only directory's mode, owner and pass cases: this filesystem does not honour chmod."
fi

# NO NETWORK ACTION, the rule's other half: --check holds the pointer to a credential, and a login or a lookup made
# from root's context would use it outside its one holder. Every tool that could reach out is poisoned on PATH,
# and the case crosses the password's arm (the MISSING line proves it ran). A bash socket needs no tool, so the
# script is held to never naming one.
seed_mailbox_box dir
mkdir -p "$TMPROOT/netbin"
for tool in docker curl wget openssl nc ncat socat getent dig nslookup host ssh; do
  printf '#!/usr/bin/env bash\necho "NETWORK TOOL INVOKED: %s" >&2\nexit 97\n' "$tool" > "$TMPROOT/netbin/$tool"
  chmod +x "$TMPROOT/netbin/$tool"
done
PATH="$TMPROOT/netbin:/usr/bin:/bin" bash "$(make_sut_copy)" --check >"$TMPROOT/out" 2>&1 || true
assert_output_has "MISSING: $WORKER_SECRETS/$PASSWORD_FILE" "the poisoned-PATH run crossed the mailbox password's arm"
assert_output_lacks "NETWORK TOOL INVOKED" "and invoked no network tool"
if grep -qE '/dev/(tcp|udp)' "$SUT"; then
  fail=$((fail + 1)); echo "  FAIL the script names a bash network socket" >&2
else
  pass=$((pass + 1)); echo "  ok   and the script names no bash network socket"
fi

echo "-- the mailbox password's injection: under its pointer or its switch, owned by the WORKER image's ids (#1981 PR 4)"
# The read key's cut, with one difference: write_secret is the SUT's own here, so the bytes written and the line
# printed are the production ones. Replaced: `install`, which needs root and here records what it was asked and
# makes a directory it is asked for, and resolve_runtime_ids, which needs docker and the reconcile lock and here
# answers 5151:5252 for the worker image — deliberately unlike the api's 4242:4343 above.
mailbox_lib() {
  local sut_copy lib="$TMPROOT/mailbox-lib.sh" name
  local -a names=(log die has_usable_content env_value dmarc_mailbox_password_required scb_register_switch
    scb_register_key_required write_secret place_worker_secret inject_dmarc_mailbox_password inject_scb_register_key)
  sut_copy=$(make_sut_copy)
  {
    grep -E '^readonly (ENV_FILE|WORKER_SECRETS_DIR|DMARC_MAILBOX_PASSWORD|SCB_REGISTER_API_KEY|DIR_MODE|SECRETS_DIR_OWNER)=' "$sut_copy"
    for name in "${names[@]}"; do
      fn_source "$sut_copy" "$name"
    done
    printf '%s\n' \
      'install() { printf "INSTALL %s\n" "$*" >&2; if [[ $1 == -d ]]; then mkdir -p "${@: -1}"; fi; }' \
      'resolve_runtime_ids() { printf "RESOLVE %s\n" "$*" >&2; [[ -z "${JBL_TEST_RESOLVE_FAILS:-}" ]] || return 1; printf "5151\n5252\n"; }'
  } > "$lib"
  for name in "${names[@]}"; do
    grep -q "^$name() {" "$lib" || { echo "FIXTURE BROKEN: $name() was not found in the SUT" >&2; exit 1; }
  done
  [ "$(grep -c '^readonly ' "$lib")" -eq 6 ] || { echo "FIXTURE BROKEN: a constant was not found in the SUT" >&2; exit 1; }
  printf '%s' "$lib"
}
run_mailbox_injection() {   # run_mailbox_injection <stdin> [VAR=value...]
  local input="$1" lib got=0
  shift
  lib=$(mailbox_lib)
  printf '%s\n' "$input" | env -u JBL_INJECT_DMARC_MAILBOX -u JBL_TEST_RESOLVE_FAILS "$@" PATH="/usr/bin:/bin" \
    bash -c 'set -euo pipefail; source "$1"; inject_dmarc_mailbox_password' _ "$lib" >"$TMPROOT/out" 2>&1 || got=$?
  printf '%s' "$got"
}
readonly MAILBOX_PROMPT="Value for $PASSWORD_FILE"
readonly INJECTED_PASSWORD="fixture-mailbox-password"
written_is() { [ -f "$WORKER_SECRETS/$PASSWORD_FILE" ] && cmp -s <(printf '%s' "$1") "$WORKER_SECRETS/$PASSWORD_FILE"; }

seed_delivering_box
got=$(run_mailbox_injection "never-read")
if [ "$got" -eq 0 ] && ! grep -qF "$MAILBOX_PROMPT" "$TMPROOT/out" && ! grep -qF "RESOLVE" "$TMPROOT/out" \
  && [ ! -e "$WORKER_SECRETS/$PASSWORD_FILE" ]; then
  pass=$((pass + 1)); echo "  ok   no pointer and no switch: no prompt, no measurement, nothing written"
else
  fail=$((fail + 1)); echo "  FAIL the mailbox password was prompted for, measured or written with its gate off (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi
assert_output_has "INSTALL -d -m 0700 $WORKER_SECRETS" "and the worker-only directory is made to exist, closed"
assert_output_has "JBL_INJECT_DMARC_MAILBOX=1" "and the switch that places it ahead of the pointer is named"

seed_delivering_box
mkdir -p "$WORKER_SECRETS"
run_mailbox_injection "never-read" >/dev/null
assert_output_lacks "INSTALL" "an existing worker-only directory is left as it is while the gate is off"

seed_delivering_box
got=$(run_mailbox_injection "$INJECTED_PASSWORD" JBL_INJECT_DMARC_MAILBOX=1)
assert_output_has "$MAILBOX_PROMPT" "the switch prompts for the mailbox password"
assert_output_has "RESOLVE jobbliggaren-worker" "and measures the ids from the worker image"
assert_output_lacks "RESOLVE jobbliggaren-api" "and never from the api image"
assert_output_has "INSTALL -d -m 0710 -o $SUT_SECRETS_DIR_OWNER -g 5252 $WORKER_SECRETS" \
  "and grants the worker image's group traversal of the worker-only directory alone"
assert_output_has "INSTALL -m 0400 -o 5151 -g 5252 /dev/null $WORKER_SECRETS/$PASSWORD_FILE" \
  "and creates the file 0400 for the worker image's uid"
if [ "$got" -eq 0 ] && written_is "$INJECTED_PASSWORD"; then
  pass=$((pass + 1)); echo "  ok   and the file holds exactly the bytes typed, with no newline"
else
  fail=$((fail + 1)); echo "  FAIL the mailbox password was not written as typed (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi
assert_output_has "wrote $PASSWORD_FILE (mode 0400, owner 5151:5252)" "and the line it prints carries no length"
assert_output_lacks "$INJECTED_PASSWORD" "and no line carries the value"
assert_output_lacks "chars" "and no line counts its characters"
if [ ! -e "$SECRETS/$PASSWORD_FILE" ] && [ ! -e "$API_SECRETS/$PASSWORD_FILE" ]; then
  pass=$((pass + 1)); echo "  ok   and nothing lands in a directory api mounts"
else
  fail=$((fail + 1)); echo "  FAIL the mailbox password reached a directory api mounts" >&2
fi

# The pointer alone prompts, which is what lists the password in the re-injection after a reboot.
seed_mailbox_box none
run_mailbox_injection "$INJECTED_PASSWORD" >/dev/null
assert_output_has "$MAILBOX_PROMPT" "the pointer alone prompts for the mailbox password"

seed_mailbox_box password
run_mailbox_injection "never-read" >/dev/null
assert_output_lacks "$MAILBOX_PROMPT" "a password already in place is not prompted for again"
assert_output_has "$PASSWORD_FILE already present — skipping (remove the file first to replace it)" "and the run says how to replace it"
if written_is "$SEEDED_PASSWORD"; then
  pass=$((pass + 1)); echo "  ok   and the file is left as it was"
else
  fail=$((fail + 1)); echo "  FAIL a present mailbox password was overwritten" >&2
fi

# The remedy --check's BLANK line names: a blank file is not a present one, so the next run prompts over it.
seed_mailbox_box blank
run_mailbox_injection "$INJECTED_PASSWORD" >/dev/null
assert_output_has "$MAILBOX_PROMPT" "a blank file is prompted for again"
if written_is "$INJECTED_PASSWORD"; then
  pass=$((pass + 1)); echo "  ok   and the typed password replaces it"
else
  fail=$((fail + 1)); echo "  FAIL a blank mailbox password file was not replaced" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

seed_delivering_box
got=$(run_mailbox_injection "   " JBL_INJECT_DMARC_MAILBOX=1)
if [ "$got" -eq 1 ] && grep -qF "REFUSING: $PASSWORD_FILE was empty or whitespace-only" "$TMPROOT/out" \
  && [ ! -e "$WORKER_SECRETS/$PASSWORD_FILE" ]; then
  pass=$((pass + 1)); echo "  ok   a whitespace-only mailbox password is refused at the prompt, and nothing is written"
else
  fail=$((fail + 1)); echo "  FAIL a whitespace-only mailbox password was not refused (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

seed_delivering_box
got=$(run_mailbox_injection "$INJECTED_PASSWORD" JBL_INJECT_DMARC_MAILBOX=1 JBL_TEST_RESOLVE_FAILS=1)
if [ "$got" -eq 1 ] && grep -qF "REFUSING: the worker image's runtime ids could not be" "$TMPROOT/out" \
  && ! grep -qF "INSTALL" "$TMPROOT/out" && ! grep -qF "$MAILBOX_PROMPT" "$TMPROOT/out" \
  && [ ! -e "$WORKER_SECRETS" ]; then
  pass=$((pass + 1)); echo "  ok   an unmeasured worker image aborts before any directory, prompt or file"
else
  fail=$((fail + 1)); echo "  FAIL the injection went on without the worker image's ids (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi

# `-s` keeps the typed password off the terminal, which no fixture without a terminal can observe; held at the source.
if fn_source "$SUT" place_worker_secret | grep -qxF '  read -rs value'; then
  pass=$((pass + 1)); echo "  ok   the worker's own secrets are read with read -rs"
else
  fail=$((fail + 1)); echo "  FAIL the worker's own secrets are not read with read -rs" >&2
fi

echo "-- SCB's register key is conditional on its pointer or the sync's switch, in the worker's own directory (#2403)"
readonly SCB_KEY_FILE="ScbRegister__ApiKey"
readonly SCB_POINTER="SCB_REGISTER_API_KEY_FILE=/run/worker-secrets/$SCB_KEY_FILE"
readonly SCB_ON="SCB_REGISTER_ENABLED=true"
# Shaped like a key and derived from nothing: the injection refuses a value the worker would not accept.
readonly SEEDED_SCB_KEY="seeded-fixture-key-0000"
readonly INJECTED_SCB_KEY="typed-fixture-key-1111"
seed_scb_box() {   # seed_scb_box <none|dir|key|blank> [env line...]
  local placed="$1"
  shift
  seed_delivering_box
  [ $# -eq 0 ] || printf '%s\n' "$@" >> "$ENV_FIXTURE"
  [ "$placed" = none ] && return 0
  mkdir -p "$WORKER_SECRETS"
  chmod 0710 "$WORKER_SECRETS" 2>/dev/null || true
  case "$placed" in
  key) printf '%s' "$SEEDED_SCB_KEY" > "$WORKER_SECRETS/$SCB_KEY_FILE" ;;
  blank) : > "$WORKER_SECRETS/$SCB_KEY_FILE" ;;
  esac
  return 0
}

# THE DARK DEFAULT: the released script on a box whose .env was not touched says nothing about SCB and asks nothing.
seed_scb_box none
run_check || true
if ! grep -qiE "scb|worker-secrets" "$TMPROOT/out"; then
  pass=$((pass + 1)); echo "  ok   a box with neither line is asked for nothing about SCB"
else
  fail=$((fail + 1)); echo "  FAIL a box without the SCB lines was asked about SCB" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi
if [ "$MODE_ENFORCED" = "yes" ]; then
  expect_check 0 "and that box is a pass"
  for value in "" false False; do
    seed_scb_box none "SCB_REGISTER_API_KEY_FILE=" "SCB_REGISTER_ENABLED=$value"
    expect_check 0 "a blank pointer with SCB_REGISTER_ENABLED='$value' is a pass"
  done
else
  skipped=$((skipped + 4))
  echo "  SKIP the four sync-off passes: this filesystem does not honour chmod."
fi

seed_scb_box dir "$SCB_POINTER"
run_check || true
assert_output_has "MISSING: $WORKER_SECRETS/$SCB_KEY_FILE" "the pointer alone demands the key, with the sync still off"
assert_output_has "$WORKER_REFUSES" "and names the consequence"
assert_output_lacks "$PASSWORD_FILE" "and the mailbox password, whose pointer is unset, is not demanded with it"

seed_scb_box dir "$SCB_ON"
run_check || true
assert_output_has "MISSING: $WORKER_SECRETS/$SCB_KEY_FILE" "the switch alone demands the key"
assert_output_has "MISSING: SCB_REGISTER_API_KEY_FILE is unset" "and the pointer it cannot reach the worker without"

seed_scb_box none "$SCB_POINTER" "$SCB_ON"
run_check || true
assert_output_has "MISSING: $WORKER_SECRETS (directory does not exist)" "after a reboot emptied tmpfs, the directory is named"

seed_mailbox_box password
run_check || true
assert_output_lacks "$SCB_KEY_FILE" "the mailbox pointer does not demand the SCB key"

for value in 1 yes on; do
  seed_scb_box key "$SCB_POINTER" "SCB_REGISTER_ENABLED=$value"
  run_check || true
  assert_output_has "INVALID: SCB_REGISTER_ENABLED" "'$value' is a value the worker cannot parse, and is reported"
done

seed_scb_box key "${SCB_POINTER%__ApiKey}_ApiKey"
run_check || true
assert_output_has "INVALID: SCB_REGISTER_API_KEY_FILE" "a pointer to another path is reported, with the key in place"
assert_output_has "$WORKER_REFUSES" "and names the consequence"

seed_scb_box dir "$SCB_POINTER" "$SCB_ON"
printf '%s' "$SEEDED_SCB_KEY" > "$SECRETS/$SCB_KEY_FILE"
mkdir -p "$API_SECRETS"
printf '%s' "$SEEDED_SCB_KEY" > "$API_SECRETS/$SCB_KEY_FILE"
run_check || true
assert_output_has "MISSING: $WORKER_SECRETS/$SCB_KEY_FILE" "the key in the shared or the api-only directory does not satisfy the check"

if [ "$MODE_ENFORCED" = "yes" ]; then
  seed_scb_box blank "$SCB_POINTER"
  expect_check 1 "a blank key file with the sync off is a failure on the fault surface"
  assert_output_has "BLANK: $WORKER_SECRETS/$SCB_KEY_FILE" "and is named"
  assert_output_lacks "$WORKER_REFUSES" "but never as a refused worker start"

  seed_scb_box blank "$SCB_POINTER" "$SCB_ON"
  expect_check 1 "a blank key file with the sync on is a failure"
  assert_output_has "$WORKER_REFUSES" "and there it does refuse the worker start"
  assert_stops_worker_alone "and stops the worker alone"

  # The state between the injection and the switch: the key is reachable and nothing calls SCB.
  seed_scb_box key "$SCB_POINTER"
  expect_check 0 "the pointer with its key, and the sync off, is a pass"
  assert_output_lacks "$SEEDED_SCB_KEY" "and no line carries the value"
else
  skipped=$((skipped + 8))
  echo "  SKIP the blank and placed key cases: this filesystem does not honour chmod."
fi

run_scb_injection() {   # run_scb_injection <stdin> [VAR=value...]
  local input="$1" lib got=0
  shift
  lib=$(mailbox_lib)
  printf '%s\n' "$input" | env -u JBL_INJECT_SCB_REGISTER -u JBL_TEST_RESOLVE_FAILS "$@" PATH="/usr/bin:/bin" \
    bash -c 'set -euo pipefail; source "$1"; inject_scb_register_key' _ "$lib" >"$TMPROOT/out" 2>&1 || got=$?
  printf '%s' "$got"
}
readonly SCB_PROMPT="Value for $SCB_KEY_FILE"
scb_written_is() { [ -f "$WORKER_SECRETS/$SCB_KEY_FILE" ] && cmp -s <(printf '%s' "$1") "$WORKER_SECRETS/$SCB_KEY_FILE"; }

seed_scb_box none
got=$(run_scb_injection "never-read")
if [ "$got" -eq 0 ] && ! grep -qF "$SCB_PROMPT" "$TMPROOT/out" && ! grep -qF "RESOLVE" "$TMPROOT/out" \
  && [ ! -e "$WORKER_SECRETS/$SCB_KEY_FILE" ]; then
  pass=$((pass + 1)); echo "  ok   the sync off and no switch: no prompt, no measurement, nothing written"
else
  fail=$((fail + 1)); echo "  FAIL the SCB key was prompted for, measured or written with its gate off (exit $got)" >&2
  sed 's/^/       /' "$TMPROOT/out" >&2
fi
assert_output_has "JBL_INJECT_SCB_REGISTER=1" "and the switch that places it ahead of the .env edit is named"

# Each of the three gates prompts by itself. The last two are the re-injection after a reboot.
for gate in "JBL_INJECT_SCB_REGISTER=1" "$SCB_POINTER" "$SCB_ON"; do
  if [ "${gate%%=*}" = JBL_INJECT_SCB_REGISTER ]; then
    seed_scb_box none
    got=$(run_scb_injection "$INJECTED_SCB_KEY" "$gate")
  else
    seed_scb_box none "$gate"
    got=$(run_scb_injection "$INJECTED_SCB_KEY")
  fi
  assert_output_has "$SCB_PROMPT (worker only): " "${gate%%=*} prompts for the key"
  if [ "$got" -eq 0 ] && scb_written_is "$INJECTED_SCB_KEY" && [ ! -e "$SECRETS/$SCB_KEY_FILE" ] \
    && [ ! -e "$API_SECRETS/$SCB_KEY_FILE" ]; then
    pass=$((pass + 1)); echo "  ok   and writes exactly the bytes typed, in the worker's own directory alone"
  else
    fail=$((fail + 1)); echo "  FAIL the SCB key was not written as typed (exit $got)" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done
assert_output_has "RESOLVE jobbliggaren-worker" "the ids are measured from the worker image"
assert_output_has "INSTALL -m 0400 -o 5151 -g 5252 /dev/null $WORKER_SECRETS/$SCB_KEY_FILE" "the file is 0400 for the worker's uid"
assert_output_has "wrote $SCB_KEY_FILE (mode 0400, owner 5151:5252)" "and the line it prints carries no length"
assert_output_lacks "$INJECTED_SCB_KEY" "and no line carries the value"
assert_output_lacks "chars" "and no line counts its characters"

seed_scb_box key "$SCB_POINTER"
run_scb_injection "never-read" >/dev/null
assert_output_lacks "$SCB_PROMPT" "a key already in place is not prompted for again"
assert_output_has "$SCB_KEY_FILE already present — skipping (remove the file first to replace it)" "and the run says how to replace it"

# What the worker's options would refuse is refused at the prompt, and the refusal repeats none of it.
for typed in "   " "too-short" "has a space inside it" "$(printf 'x%.0s' {1..513})"; do
  seed_scb_box none
  got=$(run_scb_injection "$typed" JBL_INJECT_SCB_REGISTER=1)
  if [ "$got" -eq 1 ] && grep -qF "REFUSING: $SCB_KEY_FILE" "$TMPROOT/out" && ! grep -qF -- "$typed" "$TMPROOT/out" \
    && [ ! -e "$WORKER_SECRETS/$SCB_KEY_FILE" ]; then
    pass=$((pass + 1)); echo "  ok   an unusable key of ${#typed} characters is refused, unwritten and unrepeated"
  else
    fail=$((fail + 1)); echo "  FAIL an unusable key of ${#typed} characters was not refused cleanly (exit $got)" >&2
    sed 's/^/       /' "$TMPROOT/out" >&2
  fi
done

python3 -I - "$script_dir" "$TMPROOT" <<'PYLOCK'
import fcntl
from pathlib import Path
import subprocess
import sys
import time
import unittest

source, root = map(Path, sys.argv[1:])
root = root / "measurement"
root.mkdir()
lock = root / "lock"
calls = root / "calls"
docker = root / "docker"
docker.write_text('''#!/usr/bin/env bash
printf '%s\n' "$1" >> "${BASH_SOURCE[0]%/*}/calls"
if [[ $1 == compose ]]; then
  printf 'ghcr.io/klasolsson81/jobbliggaren-%s:applied\n' caddy web worker api migrate
  exit 0
fi
[[ $1 == run ]] || exit 1
printf '%s\n' "$*" >> "${BASH_SOURCE[0]%/*}/run-args"
if [[ -e ${BASH_SOURCE[0]%/*}/pause ]]; then
  touch "${BASH_SOURCE[0]%/*}/running"
  while [[ ! -e ${BASH_SOURCE[0]%/*}/continue ]]; do sleep 0.01; done
fi
printf '1654\n1655\n'
''')
docker.chmod(0o700)
ids = root / "ids"
ids.write_text((source / "jobbliggaren-runtime-ids.sh").read_text().replace('/usr/bin/docker', str(docker)))
ids.chmod(0o700)
sut = (source / 'jobbliggaren-inject-secrets.sh').read_text()
# Exercise the production resolution actor without the later terminal-input phase.
function = sut.split('resolve_runtime_ids() (\n', 1)[1].split('\n)\n', 1)[0]
function = 'resolve_runtime_ids() (\n' + function + '\n)\n'
function = function.replace('/run/jobbliggaren-reconcile.lock', str(lock))
script = root / "resolve"
script.write_text('set -euo pipefail\nPATH=' + str(root) + ':$PATH\nCOMPOSE_FILE=' + str(root / 'compose') +
                  '\nRUNTIME_IDS=' + str(ids) + '\ndie() { echo "$1" >&2; exit 1; }\n' +
                  function + 'resolve_runtime_ids "$@"\n')
retention = root / 'retention'
retention.write_text((source / 'jobbliggaren-image-retention.sh').read_text().replace(
    'readonly LOCK=/run/jobbliggaren-reconcile.lock', 'readonly LOCK=' + str(lock)))

class MeasurementLock(unittest.TestCase):
    def test_conflict_refuses_before_compose_or_container_creation(self):
        with lock.open('w+') as owner:
            fcntl.flock(owner, fcntl.LOCK_EX | fcntl.LOCK_NB)
            result = subprocess.run(['bash', str(script), 'jobbliggaren-api'], capture_output=True, text=True, timeout=3)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn('reconciliation is in progress', result.stderr)
            self.assertEqual(result.stdout, '')
            self.assertFalse(calls.exists())

    def test_measurement_excludes_retention_and_releases_before_secret_input(self):
        (root / 'pause').touch()
        process = subprocess.Popen(['bash', str(script), 'jobbliggaren-api'], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        try:
            deadline = time.monotonic() + 5
            while not (root / 'running').exists() and time.monotonic() < deadline:
                self.assertIsNone(process.poll())
                time.sleep(.01)
            self.assertTrue((root / 'running').exists())
            result = subprocess.run(['bash', str(retention), '--apply', '--receipt', str(root / 'absent')],
                                    capture_output=True, text=True, timeout=3)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn('lock overlap; skipped', result.stdout)
            (root / 'continue').touch()
            output, error = process.communicate(timeout=3)
            self.assertEqual(process.returncode, 0, error)
            self.assertEqual(output, '1654\n1655\n')
            self.assertEqual(calls.read_text().splitlines(), ['compose', 'run'])
            self.assertIn('ghcr.io/klasolsson81/jobbliggaren-api:applied', (root / 'run-args').read_text())
            with lock.open('r+') as competitor:
                fcntl.flock(competitor, fcntl.LOCK_EX | fcntl.LOCK_NB)
        finally:
            (root / 'continue').touch()
            if process.poll() is None:
                process.kill()
                process.communicate(timeout=3)

    # #1981 PR 4: the worker-only directory is owned by the worker image's ids, read out of that image, which the
    # compose listing above names before the api's. The names are a closed set, refused before anything runs.
    def test_unknown_name_is_refused_before_compose_or_container_creation(self):
        calls.unlink(missing_ok=True)
        result = subprocess.run(['bash', str(script), 'jobbliggaren-web'], capture_output=True, text=True, timeout=3)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("no runtime ids are measured from 'jobbliggaren-web'", result.stderr)
        self.assertEqual(result.stdout, '')
        self.assertFalse(calls.exists())

    def test_worker_name_measures_the_worker_image_and_never_the_api(self):
        calls.unlink(missing_ok=True)
        (root / 'run-args').unlink(missing_ok=True)
        result = subprocess.run(['bash', str(script), 'jobbliggaren-worker'], capture_output=True, text=True, timeout=3)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stdout, '1654\n1655\n')
        measured = (root / 'run-args').read_text()
        self.assertIn('ghcr.io/klasolsson81/jobbliggaren-worker:applied', measured)
        self.assertNotIn('jobbliggaren-api', measured)

unittest.main(argv=['injection-measurement-lock'], verbosity=2)
PYLOCK

echo
echo "passed: $pass   failed: $fail   skipped: $skipped"

# THE SKIP IS ACCOUNTED FOR, NOT MERELY ANNOUNCED. Without this, a run that skipped the
# directory-mode cases exits identically to one that ran them, and "they RUN in CI" would be a
# claim enforced by nothing. build.yml sets JBL_REQUIRE_MODE_CASES=1, so on the runner a skip
# is a failure rather than a line of prose.
if [ -n "${JBL_REQUIRE_MODE_CASES:-}" ] && [ "$skipped" -ne 0 ]; then
  echo "FAIL: JBL_REQUIRE_MODE_CASES is set but $skipped case(s) were skipped." >&2
  echo "      This environment must honour chmod; a skip here means the suite measured less" >&2
  echo "      than it reports." >&2
  exit 1
fi

[ "$fail" -eq 0 ]
