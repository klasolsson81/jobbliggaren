#!/usr/bin/env bash
# jobbliggaren-backup — nightly encrypted offsite backup of the production database, and
# (--check) detection that a backup has stopped happening.
#
# ADR 0050 `Amendment 2026-08-04` §7 sets the requirements this discharges: age encryption
# client-side BEFORE upload regardless of target, EU jurisdiction, K4 retention that is
# demonstrable, a target whose failure domain is independent of both this box and the operator's
# workstation, and the age PRIVATE key never stored with the ciphertext. #197 owns the mechanism.
#
# THE BOX HOLDS NO PRIVATE KEY, AND THAT IS THE DESIGN RATHER THAN AN OMISSION. age encrypts to a
# public recipient, so requirement (b) is satisfied structurally: there is nothing here to steal
# that would read a backup. The cost is stated plainly — this script can produce a backup it
# cannot itself verify decrypts, so decryptability is proven by the restore drill and by nothing
# in this file. See docs/runbooks/backup-restore.md.
#
# TWO ARTEFACTS PER RUN, AND THE SPLIT IS THE POINT (senior-cto-advisor bind 2026-08-09, D2).
# The main artefact carries every table EXCEPT the contents of user_data_keys; the wrapped
# per-user DEKs travel as their own artefact of which exactly one verified generation is
# current; once the bucket is versioned, a replaced generation remains as a noncurrent version
# until the target's noncurrent rule removes it. A restore pairs any main artefact within the
# retention window with the CURRENT DEK artefact — so a user hard-deleted since that main
# artefact was taken has no DEK in it, and once the replaced generations have expired, none
# anywhere in what we hold: their field-encrypted columns are then unreadable by any combination
# of artefacts in our possession. A single full dump would carry the wrapped DEK beside the ciphertext it
# unwraps, which is the unwritten premise that makes ADR 0049 Beslut 2's claim, and the published
# sentence in content-legal.json, true or false.
#
# THE CREDENTIAL CANNOT DELETE, MEASURED 2026-12-01 against the Scaleway target
# (vps-deploy-stack.md §5 row 27d′): delete, abort and every bucket-level write are refused.
# CANNOT DELETE IS NOT CANNOT DESTROY. PutObject overwrites every
# name this script writes — security-auditor's open Major (2026-11-30), repaired by versioning.
#
# THE BOX APPENDS AND NEVER PRUNES (D5). Retention of main artefacts is the target's own
# lifecycle policy — a rule a third party enforces and we can export, which is what Art. 5(2)
# demonstrability asks for, and which a credential without DELETE keeps out of reach of a
# compromised box. The only object this script replaces is the DEK generation, and it does that
# by overwrite-after-verification rather than by deleting anything (the staged/verified
# promotion near the end of this file).
set -euo pipefail

readonly HOST_SECRETS_DIR=/run/jobbliggaren/host-secrets
readonly CREDENTIAL_FILE="${HOST_SECRETS_DIR}/Backup__RcloneConfigBase64"
readonly RECIPIENT_FILE=/opt/jobbliggaren/deploy/backup/age.recipient
readonly STAMP_FILE=/var/lib/jobbliggaren/last-successful-backup
readonly LOCK_FILE=/var/lock/jobbliggaren-backup.lock
# The main artefact's CIPHERTEXT waits here between the dump and its upload (see "Working state"
# below for why it is on disk at all). A directory of its own, because the run removes and
# recreates it whole: /var/lib/jobbliggaren itself holds the release, reconcile and backup stamps
# and logship's cursors, and nothing here may ever sweep those.
readonly SPOOL_DIR=/var/lib/jobbliggaren/backup-spool
# The run refuses to start a spool unless at least this much of SPOOL_DIR's filesystem is free to
# a NON-root writer. That filesystem is also Postgres's (docker's data root and /var/lib share the
# box's root disk), and Postgres writes as a non-root uid, so the root-only ext4 reserve this
# script could still write into is space Postgres cannot use. KEEP ABOVE the sum of what is already
# promised on that disk — `max_wal_size` on the postgres service (deploy/docker-compose.yml) and
# `SystemKeepFree` (journald-jobbliggaren-retention.conf) — plus the largest main artefact, whose
# size each run logs: journalctl -u jobbliggaren-backup.service | grep 'upload .*/main/'
readonly SPOOL_MIN_FREE_BYTES=$((10 * 1024 * 1024 * 1024))
# KEEP IN SYNC WITH `deploy/docker-compose.yml` — container_name, POSTGRES_DB and POSTGRES_USER
# on the postgres service. Same coupling, and the same house precedent, as
# jobbliggaren-reconcile.sh's UPSTREAM_ALLOWLIST. All three fail loudly at run time rather than
# silently (the container probe below, then pg_dump itself), so this is a maintenance note and
# not a guard.
readonly PG_CONTAINER=jobbliggaren-postgres
readonly PG_DATABASE=jobbliggaren
readonly PG_USER=postgres

# The DEK table, named once. It appears in two pg_dump invocations with opposite polarity, and a
# typo in either direction is silent: excluded from both leaves the DEKs unbacked-up, included in
# both reconstitutes the single-artefact shape this design exists to avoid.
readonly DEK_TABLE=user_data_keys

# The remote. The name before the colon must match a section header in the injected rclone
# config; everything after it is the bucket or directory. Region and endpoint live entirely in
# that config, so a vendor change is this constant plus a new credential, and no code — measured
# 2026-08-09 when OVHcloud was bound and nothing here moved.
readonly BACKUP_REMOTE="jbl-backup:jobbliggaren-backups"

# Object layout under that root. `staged` is the freshly uploaded DEK artefact whose round trip
# has not been checked yet; `verified` is the one a restore uses. Two names, never one: promoting
# by overwriting the single object a restore depends on would, on a failed write, leave zero
# readable DEK generations — and without a DEK generation every retained main artefact is
# permanently unreadable.
# KEEP IN SYNC WITH THE TARGET'S LIFECYCLE RULES (deploy/backup/scaleway-lifecycle.json, held by
# BackupTargetConfigPinTests). Change `MAIN_PREFIX` and the bucket policy refuses the upload (403).
# The invariant the rules encode: deks/ expiry > main/ expiry, so a live main artefact implies its
# key generation still exists.
readonly MAIN_PREFIX="main"
readonly DEK_STAGED="deks/staged.dump.age"
readonly DEK_VERIFIED="deks/verified.dump.age"

# The DEK generation's age, as a value a restore can COMPARE rather than a rule a runbook asks
# someone to remember. Written last, after the generation is promoted, and holding the run stamp
# of the DEK artefact now in place.
#
# WHY IT EXISTS. The pairing invariant is "the DEK artefact must never be older than the main
# artefact it is paired with", and the failure that makes it bite is not exotic: if the DEK leg
# fails after the main artefact has already uploaded, tonight's main sits offsite beside
# LAST night's DEK generation. Every user created since that generation is then in a main
# artefact whose key exists nowhere — and both objects are present and both decrypt, so the pair
# looks perfectly restorable. The stamp is what makes it checkable in one command; the runbook's
# §5 step 0 compares it against the stamp in the main artefact's own name, and refuses the pair.
readonly DEK_VERIFIED_STAMP="deks/verified.stamp"

# A backup older than this reads as a stopped backup. 26 h rather than 24 h: the nightly timer
# carries RandomizedDelaySec, and a threshold equal to the period alarms on ordinary jitter,
# which trains an operator to stop reading the only alarm surface there is (#1175).
readonly MAX_STAMP_AGE_SECONDS=$((26 * 3600))

# EXIT CONTRACT, three outcomes and they are never collapsed:
#   0  a backup was produced and the DEK generation is verified
#   1  the run refused or failed — no backup was produced
#   2  the environment could not be established (a tool or input is missing)
# Both non-zero codes fail the unit, which is the correct outcome for either; the distinction is
# for whoever reads the journal, and for the fixture suite. The reason 2 exists at all is the
# reconcile script's written lesson: a tool's ABSENCE must never read as its verdict.
readonly EXIT_FAILED=1
readonly EXIT_UNAVAILABLE=2

log() { printf '%s\n' "$*" >&2; }
die() { log "REFUSING: $*"; exit "$EXIT_FAILED"; }
die_unavailable() { log "CANNOT ANSWER: $*"; exit "$EXIT_UNAVAILABLE"; }

# ---------------------------------------------------------------------------------------------
# --check — the freshness probe.
#
# It lives here rather than in the unit so the stamp path has exactly one home, and it stats one
# file and nothing else: no docker, no network, no remote listing. That is what makes it safe to
# run at boot before dockerd, and it is also what keeps it honest — a probe that talked to the
# remote could report a backup as fresh because an OLD object is still there.
#
# WHAT IT DOES NOT SEE, NAMED: the stamp is written by this script, so the probe measures "the
# nightly run last succeeded", not "an artefact exists offsite and decrypts". The second is the
# drill's job and is owned by the runbook, not by any timer on this box.
# ---------------------------------------------------------------------------------------------
if [[ "${1:-}" == "--check" ]]; then
  # --check takes no further arguments. Without this line a caller could pass anything after it
  # and be silently ignored — and the fixture case that claimed to pin this was measuring the
  # missing-stamp branch instead, so it would have stayed green against a --check that honoured
  # an invented flag.
  [[ $# -eq 1 ]] || die "unknown argument '$2' (use --check on its own)"

  if [[ ! -f "$STAMP_FILE" ]]; then
    log "MISSING: $STAMP_FILE — no backup run has ever succeeded on this box."
    log "Run one by hand and read the journal:"
    log "  sudo systemctl start jobbliggaren-backup.service"
    log "  journalctl -u jobbliggaren-backup.service -n 50"
    exit "$EXIT_FAILED"
  fi

  stamp_mtime=$(stat -c '%Y' "$STAMP_FILE" 2>/dev/null) || die_unavailable "could not stat $STAMP_FILE"
  now=$(date +%s)
  age_seconds=$((now - stamp_mtime))

  # A stamp from the FUTURE is not fresh, it is a broken clock or a tampered file, and the
  # subtraction above would report it as comfortably recent. Fail rather than flatter.
  if [[ "$age_seconds" -lt 0 ]]; then
    log "STAMP IN THE FUTURE: $STAMP_FILE is dated $((-age_seconds))s ahead of now."
    exit "$EXIT_FAILED"
  fi

  if [[ "$age_seconds" -gt "$MAX_STAMP_AGE_SECONDS" ]]; then
    log "STALE: last successful backup was $((age_seconds / 3600))h ago (threshold $((MAX_STAMP_AGE_SECONDS / 3600))h)."
    log "The nightly backup has stopped. Read the journal for the last attempt:"
    log "  journalctl -u jobbliggaren-backup.service -n 50"
    exit "$EXIT_FAILED"
  fi

  log "backup is fresh: last success $((age_seconds / 3600))h ago"
  exit 0
fi

[[ $# -eq 0 ]] || die "unknown argument '$1' (use no arguments to run a backup, or --check)"
[[ ${EUID} -eq 0 ]] || die "must run as root (reads ${HOST_SECRETS_DIR} and talks to the docker socket)"

# ---------------------------------------------------------------------------------------------
# Preflight. Every input is checked BEFORE the first dump, so a run that cannot finish does not
# start — a half-run leaves a main artefact offsite with no matching DEK generation, and the
# ordering invariant below is what keeps such a pair from ever being restorable-looking.
# ---------------------------------------------------------------------------------------------
for tool in docker age rclone sha256sum flock; do
  command -v "$tool" >/dev/null 2>&1 \
    || die_unavailable "'$tool' is not installed. This run produces NO backup rather than an
unencrypted or unverified one. Install it (see docs/runbooks/backup-restore.md §2) and re-run."
done

[[ -r "$RECIPIENT_FILE" ]] || die_unavailable "age recipient not readable at ${RECIPIENT_FILE}.
The recipient is the PUBLIC half of the backup identity and is installed by the operator; the
private half must never be on this box (ADR 0050 Amendment 2026-08-04 §7 requirement b)."

recipient=$(tr -d '[:space:]' < "$RECIPIENT_FILE")
# Shape-checked, not merely non-empty. An X25519 age recipient is `age1` followed by bech32
# characters; a private key starts `AGE-SECRET-KEY-`, and rejecting that spelling here is the one
# cheap guard against requirement (b) being violated by a paste into the wrong file.
[[ "$recipient" == age1* ]] || die "recipient in ${RECIPIENT_FILE} does not start with 'age1'.
If it starts with AGE-SECRET-KEY- that is a PRIVATE key and it must not be on this box."
[[ "$recipient" =~ ^age1[0-9a-z]+$ ]] || die "recipient in ${RECIPIENT_FILE} is not a well-formed
age recipient: '${recipient}'"

[[ -r "$CREDENTIAL_FILE" ]] || die_unavailable "upload credential not readable at
${CREDENTIAL_FILE}. It lives on tmpfs and is re-injected after every boot:
  sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh"
[[ -s "$CREDENTIAL_FILE" ]] || die "upload credential at ${CREDENTIAL_FILE} is empty"

docker inspect -f '{{.State.Running}}' "$PG_CONTAINER" 2>/dev/null | grep -qx true \
  || die "container ${PG_CONTAINER} is not running — there is nothing to dump"

# ---------------------------------------------------------------------------------------------
# Working state. The rclone config is a credential, so it is materialised on the SAME tmpfs the
# injected secret already lives on and never on persistent disk. The trap removes it on every
# exit path including failure.
#
# The DEK ciphertext and the pairing stamp are staged on this tmpfs too: the DEK artefact's bytes
# must be re-read after upload to check the round trip, and at one row per user it is small.
#
# THE MAIN ARTEFACT IS NOT STREAMED TO THE TARGET, and the reason is the versioned bucket. After
# an upload of unstated length the box's rclone asks the target for the exact object VERSION it
# just wrote, which the box's key is refused by design, so the run fails after the object has
# landed (vps-deploy-stack.md §5 row 27d′). Stating the length up front with --s3-no-head is the
# one form that skips that request, and a stream has no length to state. So the main artefact's
# CIPHERTEXT is spooled under SPOOL_DIR, on the root disk and never on this tmpfs, then uploaded
# from the file. Its PLAINTEXT still exists only inside the pipe between pg_dump and age.
# ---------------------------------------------------------------------------------------------
WORKDIR=$(mktemp -d "${HOST_SECRETS_DIR}/backup.XXXXXX") \
  || die_unavailable "could not create a working directory under ${HOST_SECRETS_DIR} (is the
tmpfs mounted? has the injection script run since the last boot?)"
readonly WORKDIR
chmod 0700 "$WORKDIR"

# THE SIGNAL PATHS ARE SPELLED OUT RATHER THAN LEFT TO THE SHELL. This unit carries
# TimeoutStartSec=3600, and `systemctl stop` sends SIGTERM; either must still remove the DECODED
# upload credential and the DEK ciphertext, because `vps-deploy-stack.md` row 29 is written as an
# INSTRUMENT that says a survivor here is a real defect. The INT and TERM traps turn the signal
# into an `exit`, and an `exit` runs the EXIT trap in every bash. Whether a signal left at its
# default disposition does too is the shell's own behaviour — the box's bash does (measured
# 2026-12-06, bash 5.2: the EXIT trap ran on TERM, INT and HUP) — and the cleanup does not rest on
# it.
#
# The same trap removes tonight's spool file, which is on PERSISTENT disk, so a reboot would not
# clear it. It names that one file and only once the lock is held (spool_file stays empty until
# then): a run refused at the lock must never touch the spool of the run that holds it. What no
# trap survives — SIGKILL, a power cut — the next run sweeps once it holds the lock.
spool_file=""
cleanup() {
  rm -rf -- "$WORKDIR"
  [[ -z "$spool_file" ]] || rm -f -- "$spool_file"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

rclone_config="${WORKDIR}/rclone.conf"
install -m 0600 /dev/null "$rclone_config"
base64 -d < "$CREDENTIAL_FILE" > "$rclone_config" \
  || die "the upload credential is not valid base64. It is the base64 of a complete rclone
config file; see docs/runbooks/backup-restore.md §2."
[[ -s "$rclone_config" ]] || die "the decoded rclone config is empty"

# ONE MECHANISM, NOT TWO. An `export RCLONE_CONFIG` alongside this array would silently rescue a
# future rclone call that forgot the flags — which turns the flags into a guarantee that does not
# bear, and makes the fixture suite (which asserts on argv) blind to the omission. The array is
# the explicit form and every invocation below uses it.
#
# --log-level NOTICE keeps rclone's own output to the journal terse; it is not what keeps the
# config out of the log, which is simply that rclone does not print it.
readonly RCLONE_FLAGS=(--config "$rclone_config" --log-level NOTICE --retries 3)

# EVERY UPLOAD GOES THROUGH HERE, FROM A FILE, WITH ITS LENGTH STATED (see "Working state" for the
# versioned-bucket reason). The two flags stay out of RCLONE_FLAGS: --size belongs to rcat alone,
# and that array is shared with the read-back below. Nothing on this path checks the object after
# it lands — --s3-no-head is exactly the skipping of that request — so an upload's evidence is its
# exit status, and the DEK artefact's is the round trip further down.
# The explicit returns matter: errexit is off inside a function called as `upload_file … || die`.
upload_file() {
  local src="$1" object="$2" size
  size=$(stat -c '%s' -- "$src") || return 1
  [[ "$size" =~ ^[1-9][0-9]*$ ]] || {
    log "refusing to upload an empty or unreadable file to ${object}"
    return 1
  }
  log "upload ${object}: ${size} bytes"
  rclone rcat "${RCLONE_FLAGS[@]}" --size "$size" --s3-no-head "$object" < "$src"
}

# One run at a time. A second run overlapping the first would interleave two DEK generations
# through the staged/verified promotion below and could promote the older of the two — and would
# remove the first run's spool from under its upload, which is why the spool is swept only below.
exec 9>"$LOCK_FILE"
flock -n 9 || die "another jobbliggaren-backup run holds ${LOCK_FILE}"

run_stamp=$(date -u +%Y%m%dT%H%M%SZ)
readonly run_stamp
started_at=$(date +%s)

# THE SPOOL IS SWEPT AND RE-MADE ONLY HERE, UNDER THE LOCK. Removing the whole directory clears
# whatever a SIGKILLed or power-cut run left behind, and re-making it resets a mode someone has
# widened. The free-space check comes after the sweep, so a leftover does not count against it.
[[ ! -L "$SPOOL_DIR" ]] || die "${SPOOL_DIR} is a symlink; refusing to spool through it"
rm -rf -- "${SPOOL_DIR:?}"
install -d -m 0700 "$SPOOL_DIR"

free=$(stat -f -c '%a %S' -- "$SPOOL_DIR") \
  || die_unavailable "could not read the free space of the filesystem holding ${SPOOL_DIR}"
free_blocks=${free% *}
block_size=${free#* }
[[ "$free_blocks" =~ ^[0-9]+$ && "$block_size" =~ ^[0-9]+$ ]] \
  || die_unavailable "unreadable free-space answer for ${SPOOL_DIR}: '${free}'"
free_bytes=$((free_blocks * block_size))
[[ "$free_bytes" -ge "$SPOOL_MIN_FREE_BYTES" ]] || die "only ${free_bytes} bytes are free to a
non-root writer on the filesystem holding ${SPOOL_DIR}; the floor is ${SPOOL_MIN_FREE_BYTES}.
Postgres writes to the same filesystem, so this run will not spool into it. Nothing was dumped or
uploaded. Free space on the box's root disk and re-run this unit."

# ---------------------------------------------------------------------------------------------
# THE ORDER OF THE TWO DUMPS IS LOAD-BEARING AND IT IS NOT A STYLE CHOICE.
#
# Main first, DEKs second. A user who registers BETWEEN the two dumps then appears in the DEK
# artefact but not in the main one, which restores harmlessly: the staging-table INSERT in the
# restore procedure drops DEK rows whose owner is absent. Reversed, that same user would land in
# a main artefact with no DEK anywhere, and their fields would be permanently unreadable — silent
# data loss wearing erasure's clothes.
# ---------------------------------------------------------------------------------------------
main_object="${BACKUP_REMOTE}/${MAIN_PREFIX}/jobbliggaren-${run_stamp}.dump.age"
log "main artefact -> ${main_object}"

spool_file="${SPOOL_DIR}/jobbliggaren-${run_stamp}.dump.age"
install -m 0600 /dev/null "$spool_file"

# `docker exec` without -t: a TTY would translate line endings and corrupt a binary dump.
# --exclude-table-data, NOT --exclude-table: the table's DEFINITION must be restored (empty) so
# the DEK artefact has somewhere to land and so the schema is complete.
set +e
# `hangfire` is in the SAME database, is not EF-mapped, and so sits outside
# MappedPlaintextExposureRegistry entirely (#1285; security-auditor Major 1 on PR #1530).
#
# NEVER --schema, which is the one thing the line below cannot show: the allow-list form drops
# objects the selected schemas depend on. BackupDumpScopeParityTests holds both the reason and the
# set this must exclude.
#
# The DEK dump below needs no schema flag at all: its --table already restricts it to one table.
docker exec "$PG_CONTAINER" \
  pg_dump -U "$PG_USER" -d "$PG_DATABASE" -Fc --no-owner --no-privileges \
    --exclude-schema=hangfire \
    --exclude-table-data="$DEK_TABLE" \
    --exclude-table-data=public.feedback_screenshots \
  | age -r "$recipient" > "$spool_file"
main_status=("${PIPESTATUS[@]}")
set -e

# EVERY STAGE OF THE PIPE IS CHECKED, not just the last, and all of them BEFORE anything is
# uploaded. `set -o pipefail` alone would tell us that something failed and not what; worse, a
# pg_dump that dies partway still feeds age a truncated but perfectly well-formed stream, which
# encrypts happily. A silently truncated backup that reports success is the single failure this
# whole issue exists to prevent. A spool write that runs out of disk fails age's stage.
for i in "${!main_status[@]}"; do
  [[ "${main_status[$i]}" -eq 0 ]] || die "main artefact stage $((i + 1)) of 2 exited ${main_status[$i]}
(1=pg_dump 2=age). Nothing was uploaded: the upload starts only after both stages succeed.
No stamp is written and no DEK artefact is promoted."
done

[[ -s "$spool_file" ]] || die "the encrypted main artefact is empty. Nothing was uploaded."

# No claim here about what a failed upload leaves offsite: a multipart upload can fail after the
# target has already completed the object.
upload_file "$spool_file" "$main_object" \
  || die "upload of the main artefact failed. No stamp is written and no DEK artefact is promoted."

# The ciphertext has no further use on this box once it is offsite; removing it now rather than in
# the trap shortens the time it sits on persistent disk.
rm -f -- "$spool_file"

# FROM HERE ON, TONIGHT'S MAIN ARTEFACT IS OFFSITE AND EVERY REMAINING FAILURE LEAVES IT THERE.
#
# The box holds no DELETE on the target (see the header), and this script never deletes, so a
# failed DEK leg cannot be undone by removing what already uploaded. What it leaves is the one pairing the ordering
# invariant forbids: tonight's main artefact beside the PREVIOUS generation's DEK artefact. Every
# job_seeker created since that generation is then in a main artefact whose key exists in nothing
# we hold — and because both objects are present and both decrypt, the pair looks restorable.
#
# An earlier version of the messages below said the previous generation "still pairs with it". It
# does not, and saying so told the operator the opposite of the truth at the one moment the
# distinction costs data. The condition self-heals on the next successful run, and the unit sits
# in `systemctl --failed` until then — but the restore side needs something it can COMPARE, which
# is what deks/verified.stamp is for.
readonly UNPAIRED_MAIN_WARNING="The main artefact for ${run_stamp} IS offsite, and this run did
NOT promote a DEK generation for it. The newest verified DEK artefact is therefore OLDER than that
main artefact: any user created since it has no key in a restore from it. Do not pair them — see
docs/runbooks/backup-restore.md §5 step 0, which compares ${DEK_VERIFIED_STAMP} against the stamp
in the main artefact's own name. Re-run this unit; a successful run repairs the pairing."

# ---------------------------------------------------------------------------------------------
# The DEK artefact: dump, encrypt, hash locally, upload to `staged`, read it back, compare.
# ---------------------------------------------------------------------------------------------
dek_local="${WORKDIR}/deks.dump.age"
install -m 0600 /dev/null "$dek_local"

set +e
docker exec "$PG_CONTAINER" \
  pg_dump -U "$PG_USER" -d "$PG_DATABASE" -Fc --no-owner --no-privileges \
    --data-only --table="$DEK_TABLE" \
  | age -r "$recipient" > "$dek_local"
dek_status=("${PIPESTATUS[@]}")
set -e

for i in "${!dek_status[@]}"; do
  [[ "${dek_status[$i]}" -eq 0 ]] || die "DEK artefact stage $((i + 1)) of 2 exited ${dek_status[$i]}
(1=pg_dump 2=age). ${UNPAIRED_MAIN_WARNING}"
done

[[ -s "$dek_local" ]] || die "the encrypted DEK artefact is empty"

local_sha=$(sha256sum < "$dek_local" | cut -d' ' -f1)
log "DEK artefact: $(stat -c '%s' "$dek_local") bytes, sha256 ${local_sha}"

upload_file "$dek_local" "${BACKUP_REMOTE}/${DEK_STAGED}" \
  || die "upload of the staged DEK artefact failed. ${UNPAIRED_MAIN_WARNING}"

# THE ROUND TRIP IS THE VERIFICATION, and it is compared against the bytes we sent rather than
# against a size or a remote-reported hash. It proves the object is retrievable and intact; it
# does NOT prove it decrypts, because this box holds no private key by design. Decryptability is
# the drill's claim to make, and the runbook says so in those words.
#
# The compare, not the read's exit status, is what catches an EMPTY read-back: the box's rclone
# treats a refused metadata request on the object as absence and can exit 0 having printed
# nothing, and the hash of nothing never equals the hash of the artefact.
remote_sha=$(rclone cat "${RCLONE_FLAGS[@]}" "${BACKUP_REMOTE}/${DEK_STAGED}" | sha256sum | cut -d' ' -f1) \
  || die "could not read back the staged DEK artefact"

[[ "$remote_sha" == "$local_sha" ]] || die "the staged DEK artefact does not match what was
uploaded (local ${local_sha}, remote ${remote_sha}). NOT promoted. ${UNPAIRED_MAIN_WARNING}"

# Promotion writes the SAME LOCAL BYTES that were just verified, never a server-side copy of the
# staged object: a copy would be a second thing to go wrong between two objects we have already
# established agree with what we hold.
upload_file "$dek_local" "${BACKUP_REMOTE}/${DEK_VERIFIED}" \
  || die "promotion of the DEK artefact failed. ${DEK_STAGED} carries the same verified bytes and
a restore may use it instead (docs/runbooks/backup-restore.md §5). ${UNPAIRED_MAIN_WARNING}"

# THE STAMP IS DELIBERATELY NOT ENCRYPTED, and that is a decision rather than an oversight.
# A restore compares it BEFORE it decrypts anything — often on a machine that is fetching
# artefacts to work out which pair to use, and which may not hold the private key at that moment.
# An age-framed stamp would have to be decrypted to be read, which defeats the one job it has.
# It leaks nothing: the main artefacts' object NAMES already carry the same timestamps in clear,
# so an observer who can list the bucket already knows when backups run.
#
# The stamp goes up LAST and only on the success path, so it can never claim a generation that was
# not promoted. A stamp that lags its artefact is SAFE: it under-claims, so the restore refuses a
# pair it could have accepted, which is the fail-closed direction the rest of this design takes.
# A stamp that LEADS its artefact would do the opposite, and that is why it is written AFTER the
# promotion it describes. The write order is what makes leading unreachable — an earlier version
# of this line credited the absent DELETE instead, which was measured false on 2026-08-09 and was
# the weaker argument anyway: ordering holds whatever the credential can do.
stamp_local="${WORKDIR}/verified.stamp"
install -m 0600 /dev/null "$stamp_local"
printf '%s\n' "$run_stamp" > "$stamp_local"
upload_file "$stamp_local" "${BACKUP_REMOTE}/${DEK_VERIFIED_STAMP}" \
  || die "the DEK generation was promoted but its stamp did not upload. A restore cannot check the
pairing without it, and an ABSENT stamp is a REFUSAL rather than an unknown state (see
docs/runbooks/backup-restore.md §5 step 0). Re-run this unit before relying on tonight's artefacts."

install -d -m 0755 "$(dirname "$STAMP_FILE")"
printf '%s\n' "$run_stamp" > "$STAMP_FILE"

log "backup complete in $(( $(date +%s) - started_at ))s: main ${run_stamp}, DEK generation promoted"
