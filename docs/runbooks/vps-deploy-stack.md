# Runbook — the production deploy stack on the Netcup box

**Scope:** the container half of #196 — bringing the Compose stack up on the Netcup
RS 1000 G12, and the proofs that close ADR 0050's gates. The base host (SSH, nftables,
edge firewall, zram, unattended-upgrades) is delivered and documented separately in
[`vps-base-hardening.md`](./vps-base-hardening.md); nothing here repeats it. Opening
registration and creating the box's first accounts — the standing procedure that unblocks
row 23's second half — is [`registration-gate.md`](./registration-gate.md).

**Authority:** ADR 0050 and its `Amendment 2026-08-04` (host, capacity conditions, gates
M-5a/M-5b/M-6/M-7, decisions K1–K4) and the `Amendment 2026-07-18` (Option B, six
invariants). Where this runbook and an ADR disagree, the ADR wins and this file is wrong.

---

## 1. What the stack is

Nine services start with the Compose project (`deploy/docker-compose.yml`). Three more carry
`profiles: ["ops"]` and therefore never start with `up`; they are invoked by hand. All images are pulled from GHCR;
nothing is built on the box, which is capacity condition 1.

| Service | Role | Publishes |
|---|---|---|
| `caddy` | TLS termination, K2 basic-auth gate, reverse proxy to `web` | **80, 443 — wide** |
| `web` | Next.js. The only thing Caddy proxies to (Option B) | nothing |
| `api` | ASP.NET API. Reached only over the internal network | nothing |
| `worker` | Hangfire jobs | nothing |
| `migrate` | Oneshot; gates `api`/`worker` via `service_completed_successfully` | nothing |
| `postgres` | Data | nothing |
| `redis` | Sessions, landing-stats cache, and the company-register cache | nothing |
| `redis-volatile` | A Redis nothing can persist from: no AOF, no RDB, no volume, `/data` a sized tmpfs under a read-only root. Built for the login challenge's TTL-bounded keys (ADR 0142 D1). Only `api` is handed its connection string | nothing |
| `seq` | The queryable log sink (#1175, ADR 0128). No host port and no SSH tunnel — `AllowTcpForwarding no` — so it is reachable only from inside the project network | nothing |
| `migrate-rewrap` | `profiles: ["ops"]`, so **not started by `up`**. Operator-invoked one-shot for the master-key re-wrap; shares `migrate`'s image and the app-secrets mount | nothing |
| `cv-import-replay` | `profiles: ["ops"]`. The counts-only replay of the CV import (`cv-import-replay.md`) | nothing |
| `company-register-set` | `profiles: ["ops"]`. Measures or deletes stored register rows by set file (`scb-live-population.md` §9) | nothing |

**Why the edge publishes wide and everything else publishes nothing.** ACME HTTP-01
arrives on 80 and TLS-ALPN-01 on 443, both from the public internet: a loopback-bound
reverse proxy is an unreachable site *and* a certificate that can never issue. Every other
service stays off the host's interfaces entirely. That shape is enforced in CI by
`.github/scripts/compose-edge-publish-guard.sh`, which is **not** the loopback guard — it
gives the opposite verdict on purpose.

**Select the compose file by path, never by `COMPOSE_FILE`.** A `COMPOSE_FILE` entry in
the box's `.env` would override file resolution, and the compose guards are structurally
blind to that channel (#1217) — a green guard would then vouch for a file the deploy does
not run.

```bash
sudo flock /run/jobbliggaren-reconcile.lock docker compose -f /opt/jobbliggaren/deploy/docker-compose.yml <command>
```

---

## 2. Layout on the box

```
/opt/jobbliggaren/
  deploy/          # the tracked deploy/ directory, from a shallow clone of the repo
    .env           # root:root 0600 — DB + edge credentials. NEVER COMPOSE_FILE, and since
                   # #198 never the crypto values either.
  staging/         # transient only (corpus dump); emptied and shredded after use
/run/jobbliggaren/secrets/   # tmpfs — the four crypto values, RAM only, re-injected per boot
/etc/jobbliggaren/release-pin    # optional, root-owned: the release this box holds (§3b).
                                 # Absent = follow `dev`. Outside the clone, so git never touches it.
/var/lib/jobbliggaren/
  applied-release.env            # the receipt: the release the last successful apply applied
  last-successful-reconcile      # the stamp: when that was
  backup-spool/                  # 0700 — the backup's ciphertext between dump and upload
                                 # (backup-restore.md §2)
```

`deploy/.env.example` is the template and the required-key list for what remains in `.env`.
Every key there is a hard `:?` requirement: compose refuses to start rather than starting on
a default nobody chose.

**The crypto values are no longer in `.env`, and gate B-1's repair shipped in #198.** The
field-encryption master key and the three pseudonymisation peppers are files on
`/run/jobbliggaren/secrets` (tmpfs, RAM-backed), bind-mounted read-only into api and worker
as `/run/app-secrets`, and reaching configuration through the `<KEY>_FILE` seam. Both
measured plaintext-on-disk surfaces are addressed by that move: `deploy/.env` itself, and
Docker's own container state — `docker inspect` returned the value after the container had
exited (measured 2026-08-05).

**B-1's parenthetical is exhausted, and satisfying the gate by a mechanism it does not name
is not a deviation.** The gate text names "systemd-credentials TPM-bunden el. sops+age→tmpfs".
Measured 2026-08-09: this host has no TPM (`systemd-analyze has-tpm2` → `partial`, no
`/dev/tpm0`, no libtss2) and `sops` is absent from apt on trixie. Without a TPM a sealed blob
and its unsealing key travel in the same disk snapshot. The requirement is *never plaintext
on disk*; **no at-rest copy at all** meets it more strongly than either named option would.
Full rationale and the operator procedure: [`master-key-ops.md`](master-key-ops.md).

**B-1 is discharged when the verification rows exist, not when the PR merged.** The PR proves
the mechanism; the operator's injection proves the instance. Until the rows in §5 are filled
in against this box, treat the gate as owed.

What `memswap_limit == mem_limit` delivers is a **stronger B-1 posture**, which ADR 0050
`Amendment 2026-08-04` §2 condition 4 attributes to B-1 in as many words. It never closed the
gate and it is not what closed it now — but it stays load-bearing for the half that remains:
the key is plaintext in api/worker process memory for the process lifetime, and without
`memswap_limit` a container at its ceiling would page that memory into zram. That residual is
described in ADR 0049 `Amendment 2026-08-09` and its acceptance lives in ADR 0123, **granted by
Klas 2026-08-16**. Read its status there, not here.

---

## 3. First boot, in order

Prerequisite: Docker installed, `/etc/docker/daemon.json` written, and the nftables
`forward` delta applied — all in §4 below, all before anything here.

> **AND the crypto-secrets mechanism, before the first `up`.** Since #198 the four crypto
> values are not in `.env`, so compose no longer refuses to start when they are missing — it
> starts, and api/worker crash-loop instead. Two consequences the old `:?` guards used to make
> impossible:
>
> - **Install `/etc/tmpfiles.d/jobbliggaren.conf` first.** The secrets bind mount carries
>   `create_host_path: true` (measured), so without it Docker silently creates the directory
>   root-owned and un-traversable by the container — and the app then reports a *missing key*
>   rather than a permission problem.
> - **Install BOTH absence-timer pairs in the same step, and enable
>   `jobbliggaren-secrets-present.timer` as soon as the crypto secrets are injected.** A
>   crash-looping container never appears in `systemctl --failed`; that timer is what puts the
>   condition on the box's only alarm surface. Since #1329 its `--check` reads the crypto set
>   alone, so nothing about #197 holds it back. `jobbliggaren-host-secrets-present.timer` is the
>   one that waits: its `--check-host` demands `Backup__RcloneConfigBase64`, so enabling it before
>   that credential exists fails every fire and holds that surface red — one page, then a surface that
>   is deaf to the next fault. `jobbliggaren-heartbeat.sh` carries why.
>   `master-key-ops.md` §2 owns the ordering, the full grounding and what deferring costs; do not
>   restate them here.
>
> Both are the install block in [`master-key-ops.md`](master-key-ops.md) §2. Run it **before**
> the first `docker compose up`, then stage a release, then inject (§3 of that runbook), then
> confirm `--check` exits 0. On a box without the rclone config `--check-host` still exits 1 — that
> is the deferred state, and §3 says what it looks like — while the crypto timer is enabled **in**
> that state rather than after it. Nothing mechanical enforces this ordering; that is what these
> lines are.

> **Stage before you inject, and before any `up`.** Compose runs our images only as the local
> `:applied` tag, and the injection measures the
> secrets' owner from that api image — so on a box that has applied nothing, neither can run until a
> verified release is tagged. Run §3b's install block **up to, not including, enabling the timer**
> (a timer firing now would start the stack before the secrets exist), then:
>
> ```bash
> sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --stage
> ```
>
> It verifies the release `dev` names — or the one the pin file names — exactly as the unit does,
> tags its images `:applied`, and applies nothing; it refuses on a box that already holds a receipt.
> If it refuses on configuration it prints the command that advances the clone to that release:
> run it, then stage again. After the block below, enable the timer and start the unit (the last lines of §3b's install
> block): its first apply is a bootstrap that writes the receipt, and `--status` must then read
> `consistent`. **Every `up` below carries `--pull never`.**

```bash
cd /opt/jobbliggaren
C="sudo flock /run/jobbliggaren-reconcile.lock docker compose -f deploy/docker-compose.yml"

# 0. RE-ENTRY IS NOT FIRST BOOT. This block assumes empty certificate storage. On a box that
#    has already issued anything, list BOTH trees before starting —
#    `$C exec caddy ls /data/caddy/certificates/` — and read them deliberately:
#      · a STAGING tree present: step 1 would issue nothing and row 5 would tick on old work.
#        Discard it (step 2's own command) BEFORE step 1, not only between 1 and 2.
#      · a PRODUCTION tree present: step 3's "switching the issuer forces a fresh certificate"
#        no longer holds — storage is CA-scoped, so an existing prod tree is simply reused and
#        the final issuance evidence would tick on whatever produced it. compose defaults
#        ACME_CA to PRODUCTION, so this is reachable by a single boot before step 0's sed ever
#        ran. Establish where it came from and decide, rather than discovering it at step 3.
#    Measured 2026-08-08 on this box: staging tree present (discarded per the above),
#    production tree ABSENT — so step 3 issues for real.
#
# 0. STAGING FIRST, AND PROVE IT FROM THE CONTAINER. The block below forces issuance three
#    times; against production that is 3 of 5 weekly duplicate-certificate slots, and a FAILED
#    validation — the expected outcome when a path really is broken, which is why you are here —
#    locks issuance for an hour mid-cutover. compose defaults ACME_CA to PRODUCTION and the
#    template ships the key commented out, so nothing about a fresh .env is safe by default.
#    The sed matches the commented form too; an anchored ^ACME_CA= would silently no-op on it.
sed -i "s|^#*ACME_CA=.*|ACME_CA=https://acme-staging-v02.api.letsencrypt.org/directory|" deploy/.env
$C up -d --pull never --force-recreate caddy   # the staged release's caddy; the end-state check below refuses a pre-seam one
$C exec caddy printenv ACME_CA | grep -q acme-staging || { echo "REFUSING: not staging"; exit 1; }

# 1. HTTP-01 only (row 5). Read the counterfactual out of the RUNNING container, not the file.
#
#    DISCARD THE ACME ACCOUNT, NOT ONLY THE CERTIFICATE. Measured 2026-08-08: with the
#    certificate tree deleted and http01 selected, a certificate arrived in twelve seconds
#    over NO challenge at all — the CA still held a valid authorization for this identifier
#    from the previous issuance, and authorizations are cached per ACME ACCOUNT. The row
#    would have been ticked on a certificate that proves nothing. Deleting the account
#    directory makes Caddy register a new one, which holds no authorizations. Free on
#    staging; never on production, where a new account and order spend real rate limit.
sed -i "s|^#*ACME_CHALLENGE_MODE=.*|ACME_CHALLENGE_MODE=http01|" deploy/.env
S=acme-staging-v02.api.letsencrypt.org-directory
$C exec -T caddy rm -rf /data/caddy/certificates/$S /data/caddy/acme/$S
$C up -d --pull never --force-recreate caddy
sleep 30

#    HALF A — the issuance line must NAME the challenge type. "certificate obtained" alone
#    is exactly the evidence the paragraph above shows can be produced without a challenge.
$C logs caddy --since 2m | grep -iE 'challenge_type|served key authentication|obtained successfully'

#    HALF B — the counterfactual, on the policy whose subjects contain SITE_HOST. The adapted
#    config carries TWO automation policies (measured: one for the site, one catch-all with no
#    subjects and no challenges key), so `grep -o '"challenges"...'` is satisfied by either and
#    cannot answer this. Capture, then parse.
adapted=$($C exec -T caddy caddy adapt --config /etc/caddy/Caddyfile) ||
  { echo "REFUSING: adapt failed — nothing was measured"; exit 1; }
printf '%s' "$adapted" | python3 -c 'import json,sys
for p in json.load(sys.stdin)["apps"]["tls"]["automation"]["policies"]:
    print(p.get("subjects","(none)"), [i.get("challenges","(none)") for i in p.get("issuers",[])])'
#    Expected on the SITE_HOST policy: {"tls-alpn": {"disabled": true}}

# 2. TLS-ALPN-01 only (row 6). Step 1 left a VALID staging certificate AND a warm account, so
#    Caddy would issue nothing — or issue without a challenge. Discard both again.
sed -i "s|^#*ACME_CHALLENGE_MODE=.*|ACME_CHALLENGE_MODE=alpn01|" deploy/.env
$C exec -T caddy rm -rf /data/caddy/certificates/$S /data/caddy/acme/$S
$C up -d --pull never --force-recreate caddy
sleep 30
$C logs caddy --since 2m | grep -iE 'challenge_type|served key authentication|obtained successfully'
#    Same parse as half B above; expected mirror: {"http": {"disabled": true}}

# 3. Back to default, then production issuance ONCE. Storage is CA-scoped, so switching the
#    issuer is itself what forces a fresh production certificate — no rm belongs here, and one
#    would throw away a VALID production cert on any re-run and spend a duplicate slot.
sed -i "s|^#*ACME_CHALLENGE_MODE=.*|#ACME_CHALLENGE_MODE=both|" deploy/.env
sed -i "s|^#*ACME_CA=.*|#ACME_CA=|" deploy/.env
$C up -d --pull never --force-recreate caddy

#    AND PROVE THE CA FROM THE RUNNING CONTAINER BEFORE READING ANY LOG. Commenting the key
#    out means compose's default applies; that the default IS production is a fact about the
#    compose file, not about this container. Judge the container.
ca=$($C exec -T caddy printenv ACME_CA) || { echo "REFUSING: printenv failed"; exit 1; }
[ "$ca" = "https://acme-v02.api.letsencrypt.org/directory" ] ||
  { echo "REFUSING: running CA is [$ca], not production"; exit 1; }

# 3b. THE END STATE IS ITS OWN MEASUREMENT (verification-log row 6b). Rows 5 and 6 prove the
#     PROOF modes; nothing above proves the box was LEFT with both challenges live. A left-over
#     mode fails in a way no certificate reveals: it issues fine at cutover and kills the
#     RENEWAL about 60 days later.
#
#     CAPTURE, THEN JUDGE — never `adapt | grep && refuse || ok`. A pipeline's exit code is
#     grep's, not adapt's: with the container down or the config broken, stdout is empty, grep
#     returns 1, and the `||` arm prints OK on a run that measured NOTHING. That is the very
#     state the seam's own broken-default bug produced, reporting itself as a pass. `-T` is
#     deliberate — without it exec may allocate a TTY and put CR into the captured string.
adapted=$($C exec -T caddy caddy adapt --config /etc/caddy/Caddyfile) ||
  { echo "REFUSING: adapt failed — nothing was measured"; exit 1; }
$C exec -T caddy grep -q '^(challenge-both)' /etc/caddy/Caddyfile ||
  { echo "REFUSING: pre-seam image — rows 5 and 6 measured nothing"; exit 1; }
grep -q '"challenges"' <<<"$adapted" &&
  { echo "REFUSING: a challenge is disabled in the RUNNING config"; exit 1; }
echo "OK: both challenges live"

# 3c. THE CERTIFICATE IS ONLY PROVEN FROM OUTSIDE (verification-log row 6c). A curl on the box
#     shares the box's trust store and resolver, so it cannot speak for a browser. Run this from
#     the OPERATOR'S machine, and without -k — the whole point is that no flag is needed:
#       curl -sSI https://${SITE_HOST}
#       echo | openssl s_client -connect ${SITE_HOST}:443 -servername ${SITE_HOST}
#     Expected: no TLS error, and `Verify return code: 0 (ok)` against a public root.
```

---

## 3a. Rollback and the schema gate (#1236)

**Rollback is a release pin — for CODE. It is not a rollback for SCHEMA, and since
[#1236](https://github.com/klasolsson81/jobbliggaren/issues/1236) `migrate` refuses to pretend
it is.** Name an earlier release in `/etc/jobbliggaren/release-pin` and run the reconcile unit
(§3b, *Rollback*), and the four long-running services are back on the old build in seconds. But
`migrate` runs EF migrations before `api` and `worker` start, and EF applies only *pending*
(assembly minus applied) —
history rows an older assembly cannot name would pass **silently**, and this repo has measured
cases where the schema direction destroys data irreversibly (a computed column reverted to an
ordinary one; a `DROP COLUMN` taking its indexes silently). So `schema` mode now reads
`__EFMigrationsHistory` against its own assembly first and refuses before `MigrateAsync`:
**exit 3** for a pure backwards pin (overridable, below), **exit 4** for a diverged history —
the squash/re-baseline shape, never overridable. **The refusal travels in the image you pin
TO**, and every release a record can name carries it: records begin with #1238, long after
#1236 merged, and there is no record-based rollback to anything older (§3b).

**A pin is where this refusal happens.** Following the channel, the unit refuses — before
anything is stopped — a release that lacks an AppDbContext migration its receipt holds (§3b); a
pin skips that check on purpose, and `migrate` decides. **What its refusal leaves behind** — measured
2026-08-13 with a minimal compose fixture on local Docker Compose v2.40.3, when a pin was still an
`IMAGE_TAG`; **the box runs v5.4.0** (§5's verification log), so re-verify the exact aftermath
there before relying on it mid-incident. The mechanism, by construction: `api`, `worker` **and
`web`** all run images the release moves, so a release-changing `up -d` has already **stopped
and removed** all three when the migrate dependency fails, leaving their replacements `Created`
but never started; `caddy` gates on nothing and moves to the pinned release, and its only
upstream is `web` — **the public site answers 502/503, not just an api path**. Services whose
image did not change (postgres/redis/seq) are untouched, the failed oneshot's `docker logs`
survive, and the unit fails before the receipt and the stamp and puts `:applied` back to the
release it found — so `--status` reads INCONSISTENT until this is repaired. The journal carries
compose's own line naming the code — `service "migrate" didn't complete successfully: exit 3` —
and the full diagnosis lives in `docker logs jobbliggaren-migrate`: the unknown migration IDs and
three exits. (1) Roll forward: pin a release whose build contains those migrations, or remove the
pin to follow the channel again, and run the unit. (2) Treat it as a **restore**
problem — [`backup-restore.md`](./backup-restore.md) — never a deploy problem. (3) Deliberately
run the old code against the newer schema: set `MIGRATE_ALLOW_SCHEMA_AHEAD=<the exact refused
ID set>` in `deploy/.env` and re-run the unit — the refusal prints the exact line, the value is
never `1`, and it stops matching the moment a different pin produces different IDs
(`deploy/.env.example` documents the key). While the pin stands with no override, the unit
re-refuses every hour — that repetition is the alarm working, not a new fault. **Once the
override matches, the alarm goes quiet**: migrate exits 0 hourly and the box runs old code
against the newer schema indefinitely, with one Warning line per run as the only trace and
nothing in `systemctl --failed` — the ID set expires against the *next different* pin, not
against this one persisting, so removing the key after the incident is the operator's step.

**After a rollback across `AddNotificationMailConsentAndRetireMailPause`** (the refusal names
`20261215075944_AddNotificationMailConsentAndRetireMailPause`): `migrate` refuses a pin to any
release from before it with exit 3, and `api`, `worker` and `web` stay `Created`, so old code
sends no notification mail. The only ways on are exit (1), roll forward, and exit (2), restore
the pre-migration backup. **`MIGRATE_ALLOW_SCHEMA_AHEAD` must never name an ID set that
contains it**: the older code reads none of the e-mail consent keys, and the master pause it
did read has been purged, so it would mail accounts that had paused all mail and accounts
whose e-mail consent is off. Measured
2026-12-15 on local Docker Compose v5.8.1 with the pre-migration image at `b41c9f980`; the
box's v5.4.0 is not measured, so the caveat above holds.

**`MIGRATE_ALLOW_SCHEMA_AHEAD` must never name an ID set that contains
`20261223074449_KeepLastMatchConsentWithdrawalAndPurgeWithdrawnMatches`** (ADR 0208): the older
code cannot read a `Withheld` row, leaves the match rows in place when the consent is withdrawn,
and can mail the same ads again after a new grant. Roll forward or restore.

**`MIGRATE_ALLOW_SCHEMA_AHEAD` must never name an ID set that contains
`20261226122629_AddGoodMatchReportMail`** (#1665): the older code does not know the report's
switch, so it mails a user who has it off, and it drops that choice and an earlier no to Good
matches at the next preference write. Roll forward or restore.

**`MIGRATE_ALLOW_SCHEMA_AHEAD` must never name an ID set that contains
`20261226184124_AddTopMatchReportMail`** (#1665): the older code does not know the choice of Top
matches in the report and drops it, and an earlier no to them, at the next preference write. It
also does not read `reported_at`, so it takes a report that held only Top matches for no report.
Roll forward or restore.

**`20261227111443_WithdrawWatchMailConsentsWhileTheReportIsOff`** (#1665) ends the consents to mail
about followed companies and Branschbevakningar that stand while e-mail or the report is off. It
writes its counts to the database's own log, never to `jobbliggaren-migrate`'s, and fails unless
none is left:

```bash
docker logs jobbliggaren-postgres 2>&1 | grep 'LOG:  #1665 WithdrawWatchMailConsents'
```

After a rollback the older code can leave such a consent standing again. It mails nothing on it, so
`MIGRATE_ALLOW_SCHEMA_AHEAD` may name this ID, but the older code also keeps the first stamp at a
new yes to followed companies, so ads from before it can be mailed: roll forward soon. Count once
after the first release, and right after a roll forward: whoever turns the switch on again first is
not in the count, and that consent then stands with its old stamp. It must be 0. If it is not, the
same statement has to run again in a new migration:

```bash
docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
  "select count(*) from job_seekers where ((preferences->>'NotificationMailConsentEnabled')::boolean is not true or preferences->>'NotificationMailConsentWithdrawnAt' is not null or preferences->>'PeriodicReportMailOffAt' is not null) and (((preferences->>'FollowedCompanyNotificationsEnabled')::boolean is true and preferences->>'FollowedCompanyNotificationConsentWithdrawnAt' is null) or ((preferences->>'CriterionAdMailConsentEnabled')::boolean is true and preferences->>'CriterionAdMailConsentWithdrawnAt' is null));"
```

**Exit 4 today means an unexplained fork.** No migration squash or re-baseline has ever been
performed in this repo, so a diverged history has no innocent explanation: stop, establish the
cause, and write **nothing** to `__EFMigrationsHistory` until it is established. A deliberate
squash ships its own history-reconciliation procedure *before* it merges (ADR 0130, local).

A Netcup snapshot is **not** deploy rollback either: snapshots are copy-on-write, need 50 %
free disk, only *offline* ones are consistent, and one exportable snapshot remains. Their role
is **before a migration**, once real user data exists — which is precisely the boundary the
pin cannot cross.

---

## 3b. The reconcile unit

`release-images` publishes on an hourly schedule rather than on merge, because automerge
merges as a GitHub App and app-triggered events start no workflow runs (measured
counterfactual: #1107 app-merged, zero runs; #1108 human-merged, a run after 5 s). Nothing
tells the box a new image exists, so the box asks.

**What it applies: one release record, or nothing (#1238, ADR 0149).** A `release-images` run
builds the five images from one `main` commit. Only when all five are built, gated and attested
does it write a **release record** — `ghcr.io/klasolsson81/jobbliggaren-release:sha-<commit>`, a
scratch image holding the commit, the five image digests, a hash of the deployment files it was
released with and the migration ids — attest it, verify it, and then move `dev` to it. The unit
reads ONE record, `dev` or the release `/etc/jobbliggaren/release-pin` names, and applies exactly
that, under one lock, in this order:

1. **The record proves itself before a byte of it is copied out.** Its attestation must name our
   workflow on `main` of this repository; only then is it copied out, validated, and verified as
   built from the commit it names.
2. **It must have been released with this checkout's configuration.** `deploy/docker-compose.yml`
   (full-line comments and blank lines aside), Redis healthcheck and complete candidate/predecessor
   policies, plus the reconcile/policy-publication/verification helpers must hash to the
   record's value. Otherwise the run refuses and prints the exact command that advances the
   checkout to the release (*Advancing the checkout*, below).
3. **Following the channel never moves backwards.** A release older than the receipt's, or one
   lacking an AppDbContext migration the receipt holds, is refused. A pin skips those two checks;
   `migrate`'s AppDb gate decides (§3a). Actual Identity history must match the candidate for
   both ordinary and pinned apply; #1976's exact pending set uses explicit preparation (§3c).
4. **Each image is pulled by the digest the record names and verified as built from the
   record's commit.** One failure and nothing is applied.
5. **Then the gates, then the apply.** After #1295's secrets gate (below) and the Redis gate
   (`redis-service-boundaries.md`), it tags the five images `:applied`, runs
   `docker compose up -d --remove-orphans --pull never --wait --wait-timeout 600`, checks that every service runs exactly
   the release's image, and only then writes the receipt and the stamp. A failure after the tags
   moved puts `:applied` back to what the run found.

Refused means *nothing is applied*: the containers already running keep running. **Why a record
and not five tags:** the unit used to pull five mutable `latest` tags, each moved by its own
matrix cell, and an attestation binds who built an image, never which tree — so a pull between
two cells' moves installed a mixed set that verified end to end. A record names one commit, and
moving `dev` is one registry write.

**It refuses on another question too, and a deployer reading only the list above would be
surprised by it (#1295).** After attestation and before the apply, the wrapper checks that the
incoming api image can actually **read the injected secrets**. `jobbliggaren-inject-secrets.sh`
owned `/run/jobbliggaren/secrets` to the uid and gid of the image current at injection time —
the directory `0710 root:<gid>` so group traversal is the container's only way in, the files
`0400 <uid>` so the owner is the only reader — and an hourly pull can bring an image whose base
moved either id. The failure that produces is a crash-loop reporting a *missing master key*
rather than a permission problem, after an injection that succeeded and a `--check` that
passed.

So the refusal names the axis (traversal or owner), prints both ids, and carries the repair.
**Repair by re-owning, never by re-injecting** — see `master-key-ops.md` §3. The ordering is
deliberate: measuring the ids runs the image, so it happens only after that image has verified,
and the box never executes something it just refused.

On a box with **nothing injected** the check stats first, finds no regular file, logs one line
and applies. That is not a gap — if no secret has been injected there is nothing an image bump
can make unreadable, and a later injection measures the image the box is already running. Do
not read an absent refusal here as an absent gate; read the log line.

**cosign, and pinned to what Debian ships.** `apt install cosign` on trixie gives 2.5.0, which
is exactly the release that introduced `--new-bundle-format`, and Debian security-maintains it.
CI pins the same version (`sigstore/cosign-installer` with `cosign-release: v2.5.0`) so a
bundle-format divergence between CI and the box surfaces as a red job rather than as an hourly
refusal nobody sees. The alternative, `gh attestation verify`, was rejected: it needs gh ≥
2.97.0 (that release fixes a verification *bypass*), Debian ships 2.46.0, and GitHub's apt repo
serves only "latest" — so unattended-upgrades would move the gate's own binary underneath it.

**Install once** (order matters — the tool before the unit that requires it):

```bash
sudo apt-get update && sudo apt-get install -y cosign python3
cosign version   # expect 2.5.0 on trixie
/usr/bin/python3 --version   # the unit reads compose's model with it (`-I`) and refuses without it

# Fetch the Sigstore trust root ONCE, as root, before the unit ever runs. Verification is
# root's, and cosign caches the root under the invoking user's home — so leaving the first
# fetch to happen inside the first reconcile puts a network round trip and a cache write into
# a systemd unit whose environment (HOME, XDG dirs) this runbook does not establish. Do it
# here, where a failure is a prompt rather than a refused deploy.
sudo cosign initialize
sudo ls -la /root/.sigstore/root/  # the cached root, proving it landed for the right user

# The clone at the release the box is to apply, never at main's tip (Advancing the checkout, below).
sudo git -C /opt/jobbliggaren fetch origin main && sudo flock /run/jobbliggaren-reconcile.lock git -C /opt/jobbliggaren merge --ff-only <release commit>
cd /opt/jobbliggaren
sudo cp deploy/systemd/jobbliggaren-reconcile.{service,timer} /etc/systemd/system/
# FIVE scripts: the wrapper, verifier, record tool, runtime-id helper and image retention.
# A non-executable helper stops the apply with exit 2
# rather than failing loudly at install time. (git carries 100755 and CI gates it, so this line
# is belt-and-braces on a clone that lost it.)
sudo chmod 0755 deploy/systemd/jobbliggaren-reconcile.sh deploy/systemd/verify-image-attestation.sh \
  deploy/systemd/jobbliggaren-release-record.sh deploy/systemd/jobbliggaren-runtime-ids.sh \
  deploy/systemd/jobbliggaren-image-retention.sh
sudo systemctl daemon-reload
sudo systemctl enable --now jobbliggaren-reconcile.timer
systemctl list-timers jobbliggaren-reconcile            # Expected: one entry, next at :47
sudo systemctl start jobbliggaren-reconcile.service     # prove it runs at all, not just that it is scheduled
journalctl -u jobbliggaren-reconcile -n 40 --no-pager
sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status   # expect: verdict: consistent
```

`enable --now` schedules it; it does not run it. `list-timers` showing an entry proves
scheduling and nothing else — the one-shot `start` above is what proves the unit works,
and it is safe because re-applying the release already applied changes nothing.

**JUDGE THE JOURNAL, NOT THE EXIT CODE.** `systemctl start` returning 0 does not mean the
reconcile ran: if the timer fires in the same window (:47 plus up to `RandomizedDelaySec`), the
wrapper takes the lock-held branch and exits 0 **deliberately** — a benign overlap must not
land the unit in `systemctl --failed`, which is this box's only alarm surface. So the proof is
the journal carrying `verified N image(s)` followed by `reconcile complete`. A run that logged
`another reconcile holds` proved nothing and should simply be repeated.

**Install only after the first record is published and readable from the box.** Records begin
with the first `release-images` run after #1238 merged. Before one exists — or while the
`jobbliggaren-release` package is still private — the unit cannot pull `dev` and exits 2 every
hour, which reads as a broken install rather than as a working gate.

**Refusal is readable, and absence is not.** A refused run writes to the journal, and a journal
line nobody reads is indistinguishable from silence, so a successful apply also writes the receipt,
`/var/lib/jobbliggaren/applied-release.env`, and stamps
`/var/lib/jobbliggaren/last-successful-reconcile`. "When did this box last apply anything, and
what" is then one `stat` and one `--status` rather than an inference from missing output.

**`--status` reads what the box runs: read-only, no lock, no network.** It prints the selection
(the channel or the pin) and compares the receipt with the local `:applied` tags, the running
containers and the checkout's deployment files. Exit 0 is `verdict: consistent`; exit 1 is
`NOT APPLIED`, or `INCONSISTENT` with what differs; exit 2 means it could not answer. Every manual
exception below reads it first.

```bash
sudo test -f /var/lib/jobbliggaren/applied-release.env || { echo "REFUSING: no release record has been applied on this box. Until vps-deploy-stack.md §3b Activation has run, take this step from this runbook as the box's checkout holds it: sudo git -C /opt/jobbliggaren show HEAD:docs/runbooks/vps-deploy-stack.md"; exit 1; }
sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status
```

**Manual applies go through the unit.** `sudo systemctl start jobbliggaren-reconcile.service`,
never a hand-typed `docker compose up -d`. Compose names our images as the local
`:applied` tag with `pull_policy: never`, and only a
proven run moves that tag, so a hand-typed `up` re-creates from the last verified release — never
from something a refused run pulled.

**The one exception is a re-create that applies a `deploy/.env` change to a service whose image
is not moving** — `registration-gate.md` step 3 (opening the gate), step 7 (blanking the admin
knob) and step 10 (closing it). A container's environment is fixed at creation, so `.env` is
re-read only by a re-create; and the reconcile unit is the wrong instrument for it: it applies
whatever release the channel names at that second, so the blast radius of a one-variable config
change would depend on what GHCR holds then, and its lock branch reports success having applied
nothing. So these steps run:

```bash
sudo flock /run/jobbliggaren-reconcile.lock /bin/bash -c 'cd /opt/jobbliggaren/deploy && /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status && docker compose -f docker-compose.yml up -d --pull never api'
```

`--pull never` is not decoration: it says on the command line what `pull_policy: never` says in
the file, and the wrapper states the same argument at its own `up`.

**What the exception costs, in full:**

- **It re-creates from the checkout's compose file and the local `:applied` tag, so both must
  be the applied release's.** That is the precondition, and `--status` measures it:

  ```bash
  sudo test -f /var/lib/jobbliggaren/applied-release.env || { echo "REFUSING: no release record has been applied on this box. Until vps-deploy-stack.md §3b Activation has run, take this step from this runbook as the box's checkout holds it: sudo git -C /opt/jobbliggaren show HEAD:docs/runbooks/vps-deploy-stack.md"; exit 1; }
  sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status   # must end: verdict: consistent
  ```

  Anything else — `INCONSISTENT`, `NOT APPLIED`, exit 2 — means repairing through the unit first:
  a gate is not closed by re-creating from a state the unit has not vouched for.
- **It does not run #1295's secrets-ownership gate — and here there is nothing for that gate to
  catch.** It compares the *incoming* image's uid and gid against the injected secrets' ownership,
  against a base-image bump that moves them. These steps re-create from the image already running
  and already reading those secrets, so the comparison holds by construction. Recorded rather than
  omitted, so the exception is not read as wider than it is.

**Anything that moves an image is not this exception** — a rollback pin, a new publish, a
`postgres`/`redis`/`seq` tag bump — and goes through the unit. The second exception, an Identity
migration, is §3c.

**The timer fires at :47, offset from the publish run's :17.** Until #1238 that offset was the
only thing between a pull and a mixed set, and it closed nothing: each matrix cell allowed 30
minutes, so a slow `:17` run could still be pushing at `:47`. A unit that reads records sees the
previous release or the next one, whole, and the offset only keeps the two hourly jobs apart.
The box has run this unit since activation on 2026-10-04 (below); before it, the pre-#1238
consumer read the five `latest` tags, which the publisher moves one after another (ADR 0149 R10).

**Advancing the checkout is a deploy, and it goes to a release's commit — never to main's tip.**
The unit applies a release only with the configuration it was released with, so the clone
follows the releases (ADR 0149 R5). The commit is the one the unit names: a configuration refusal
prints the exact command, and `--status` prints the applied release's `source`. The box is
production (ADR 0154), and the session whose merge needs the advance runs it under Klas's
standing GO (A2, ADR 0154 §4) and verifies. **Not past a Redis-ACL change** that Klas has not yet
re-published from escrow: from that commit on, every reconcile refuses until he has.

```bash
sudo test -f /var/lib/jobbliggaren/applied-release.env || { echo "REFUSING: no release record has been applied on this box. Until vps-deploy-stack.md §3b Activation has run, its step 6 is the only advance of this checkout."; exit 1; }
sudo git -C /opt/jobbliggaren fetch origin main
sudo git -C /opt/jobbliggaren log --oneline HEAD..<release commit> -- deploy/   # read what it brings
sudo flock /run/jobbliggaren-reconcile.lock git -C /opt/jobbliggaren merge --ff-only <release commit>
sudo systemctl start jobbliggaren-reconcile.service && journalctl -u jobbliggaren-reconcile -n 40 --no-pager
```

The advance also delivers the systemd scripts and units at that commit, as a pull always did;
refresh an installed unit file whose source changed with the install block's `cp`, `chmod` and
`daemon-reload` lines, under the same standing GO. The units of the host sampler for the admin Backup card
(`jobbliggaren-observe*`, #1982) have their own install block in [`host-observations.md`](host-observations.md) §5:
its account, directory and `enable` are one-off writes and need Klas's GO. **Never advance past the release:**
`merge --ff-only` cannot move the clone back, and a checkout ahead of `dev` with a different
configuration refuses every release until `dev` catches up with it.

**Rollback is a release pin, with the schema gate above.** Name the release in the pin file —
one line, `sha-<40-hex commit>` or `sha256:<record digest>`, root-owned — and run the unit:

```bash
sudo test -f /var/lib/jobbliggaren/applied-release.env || { echo "REFUSING: no release record has been applied on this box. Until vps-deploy-stack.md §3b Activation has run, take this step from this runbook as the box's checkout holds it: sudo git -C /opt/jobbliggaren show HEAD:docs/runbooks/vps-deploy-stack.md"; exit 1; }
echo 'sha-<40-hex commit>' | sudo tee /etc/jobbliggaren/release-pin >/dev/null
sudo systemctl start jobbliggaren-reconcile.service && journalctl -u jobbliggaren-reconcile -n 40 --no-pager
```

A pin older than the newest release that added a key to Caddy's log filter runs a caddy image
without that deletion, while visitors still carry URLs with the key: their 5xx lines would log it
again. Such a pin is Klas's decision (#2366: release 1721 added `parkedOccupationGroup` and
`parkedOccupationName`).

The unit verifies the pinned release like any other and re-creates only what moved: seconds, and
the primary rollback path for the four long-running services. A pin holds until the file is
removed (`sudo rm /etc/jobbliggaren/release-pin`, then run the unit); a malformed file is refused,
never read as "follow the channel". **Across a configuration change** the pinned release refuses
this checkout's configuration, so check out its two bound files at its commit first —
`sudo git -C /opt/jobbliggaren checkout <its commit> -- deploy/docker-compose.yml deploy/redis/healthcheck.sh`
— and restore them with `checkout HEAD --` and the same two paths once the pin is removed, before
the unit runs again: a clone left dirty also blocks the next advance. **Across a migration
boundary** it is not a rollback at all — `migrate` refuses the apply (exit 3/4) instead of running
an older assembly silently; §3a carries the refusal anatomy and the exits
([#1236](https://github.com/klasolsson81/jobbliggaren/issues/1236)).

**The rollback window starts at the first record.** Every record published since is retained —
nothing deletes package versions automatically, and CI guards that; deleting one is Klas's
decision — and there is no record-based rollback to a build older than the first record.

**A record or a `dev` that does not prove itself is red, never overwritten, and the repair is
Klas's.** If `dev` names something that does not verify, the publisher refuses to move it and the
unit refuses to apply it: the box stays on its last release, serving. The repair is re-pointing
`dev` to a proven record, from a machine with `write:packages` —
`docker buildx imagetools create --prefer-index=false -t ghcr.io/klasolsson81/jobbliggaren-release:dev ghcr.io/klasolsson81/jobbliggaren-release@<proven digest>`.
A `sha-<commit>` record that does not prove itself keeps that commit red until the version is
deleted. Neither is repaired automatically, because the hourly schedule would otherwise fight,
silently, whoever moved it.

**Never re-run a `release-images` run from before #1238 — dispatch a new one.** A re-run executes
the workflow file of the original run, which moved `latest` per cell and knows nothing of records.
A dispatch on `main` runs today's file and, for a commit that already has a record, builds nothing.

**Activation — once, on Klas's GO, in this order. Done 2026-10-04, 20:30–20:36 UTC (sequence
1563)**; kept as the record of how a box first comes to apply records. Merging #1238 changed only
what GHCR holds; the box kept its old consumer until this:

1. Klas flips the `jobbliggaren-release` package to **public**. This cannot be undone; the
   package holds public metadata about a public repository.
2. From the box, read-only and anonymously — `DOCKER_CONFIG` pointing at an empty directory, so no
   stored login answers — the identity check of `release:dev`'s digest exits 0
   (`deploy/systemd/verify-image-attestation.sh ghcr.io/klasolsson81/jobbliggaren-release@<digest>`).
3. Measure that the box's Compose (v5.4.0) honours `pull_policy: never` for `pull`, `up` and `run`,
   with a throwaway project. If it does not, stop.
4. Stop the timer, then wait out any in-flight run: `sudo flock /run/jobbliggaren-reconcile.lock true`.
5. Remove `IMAGE_TAG` from `deploy/.env` if it is present — the unit refuses an `.env` that sets it.
6. Advance the clone to `release:dev`'s commit, at or after the #1238 merge — the `publish` job
   that moved `dev` names it in its log — and refresh the unit files if they changed.

   ```bash
   sudo git -C /opt/jobbliggaren fetch origin main
   sudo git -C /opt/jobbliggaren log --oneline HEAD..<release commit> -- deploy/
   sudo flock /run/jobbliggaren-reconcile.lock git -C /opt/jobbliggaren merge --ff-only <release commit>
   ```
7. Start the service once and read the journal: the selection, the release's digest and source,
   the verified images, the apply and `reconcile complete`. `--status` must read `consistent`.
   All five of our containers are re-created once, `:latest` → `:applied`.
8. Start the timer.

Before activation the box ran the pre-#1238 consumer on `latest`, and the pin, `--status` and the
receipt this section describes did not exist on it. **The old wrapper ignores its arguments:**
`--status` or `--stage` handed to it runs a full reconcile, so on a box that has not been activated,
run neither before step 6 has advanced the clone.

## 3c. Identity migrations: `bootstrap`

### Account-access preparation (#1976, ADR 0155)

`20261007074622_AddAccountAccessSuspension` uses the narrow manual
`jobbliggaren-reconcile.sh --prepare-identity sha256:<release-record-digest>` path.
Ordinary and pinned reconcile read the primary database's actual Identity history through
the verified candidate's `identity-history` mode. Any difference from the candidate manifest
refuses before service changes, `:applied` tags or an apply receipt. A pin cannot bypass this
gate. `--status` also compares actual Identity history with the receipt and reports an
unfinished preparation as inconsistent.

**Authority is specific to this transition.** Before `agents-done` or arming, obtain Klas's
concrete GO naming the final reviewed HEAD and tree, exactly
`{20261007074622_AddAccountAccessSuspension}`, and the prepare/drain/ACL/bootstrap/apply
procedure below. It must explicitly authorize the later published release whose provenance
matches that reviewed tree. Plan approval, CTO's architecture decisions and the standing GO
for earlier Identity migrations do not grant this permission. After merge, read back the
record's digest, source and all five image attestations against that authorization. Do not
substitute a newer release or another migration set.

Klas performs escrow-policy publication and signed-in live checks. The manual prepare
invocation publishes the candidate ACL with the **same seven escrow credentials**; it
does not rotate them. No credential goes on argv, in the PR, in logs or in a pasted command.
Keep the persistent volumes, crypto secrets and existing escrow intact.

Advance the box checkout to the authorized release commit while holding the reconcile lock
(§3b, ADR 0154 Amendment 2). Let the manual reconciler acquire the same lock for its entire
preparation; do not wrap it in an independent `flock` process that makes its own lock fail.
On the approved checkout, Klas runs:

```bash
sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --prepare-identity sha256:<verified-record-digest>
sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status
```

The first command performs the following sequence under one inherited descriptor-9 lock:

1. Select and verify the exact approved record, source, image digests and deployment-file
   hash. The hash includes candidate/predecessor ACL templates and the preparation helpers.
2. Require a verified predecessor receipt, exact predecessor Identity history and complete
   predecessor Redis policy. Validate credential/file posture and incoming API/Worker reader
   identities. Reject unknown, partial or drifted policies and incompatible live processes.
3. Compare **installed, mounted and active** ACLs with a full policy oracle using the actual
   Redis image, then run positive/negative v1/v2 `ACL DRYRUN` probes. Neither files nor PING
   alone establish this condition; probes never read application keys.
4. Stop API and Worker and verify they have drained. Persist the root-owned `0600`
   preparation checkpoint bound to this record/source/migration set.
5. Publish the complete candidate policy from the retained seven credentials, force-recreate
   both Redis services, and verify their actual active ACLs and authorization probes again.
6. Run `bootstrap` from the verified candidate migrate **digest**, never an older `:applied`
   image, with `--expect-history` bound to the checkpoint's predecessor identifiers and
   `--expect-migrations` bound to the exact approved additions. Bootstrap itself reads primary
   history and its compiled manifest before any schema/grant writes, using the same connection
   for validation, grants and migrations. Only exact predecessor or complete candidate history
   is admitted; read failure refuses. Read back exact history through `identity-history`.
7. Apply the same verified candidate, recreate API/Worker, wait for service health, check
   image postconditions, write the apply receipt and remove the preparation checkpoint.
   `--status` must report consistent; record both the successful ACL verification and health.

An interruption after ACL publication, Redis recreation or bootstrap resumes only through
the **same verified record**. The checkpoint must be complete and match exactly; installed,
mounted and active policy must be complete predecessor or candidate, actual Identity history
must be exactly predecessor or candidate, and any live application must be compatible.
Partial files, credential drift, another release or an unexplained schema history refuse.
Ordinary, channel, pinned and `--stage` mutations refuse under the reconcile lock whenever
any checkpoint entry exists, including a damaged link or directory. They cannot complete an
interrupted preparation or replace its bound release; only the exact preparation may resume.
Do not delete the checkpoint to defeat this check and do not automatically roll schema or
ACL back. Repair an unexplained state with Klas before resuming.

Read back only migration identifiers, schema shape and counts. The epoch singleton must
exist exactly once. After any suspension, reinstatement, actual verified address swap or
first inbox proof advances its value, **Down refuses**, even when every affected account
has later been erased. Old sessions/proofs remain invalid after reinstatement; delayed
cleanup removes only revisions older than the committed transition. This is a forward
recovery procedure, not permission to restore an older credential generation.

The session record contains the approved HEAD/tree and procedure, published record/source/
digests, actual history before/after, drain/ACL/bootstrap/apply results, health and consistent
status. It contains no addresses, credential contents or secret hashes. Klas's signed-in
checks verify suspension/reinstatement, the real refusal/receipt states and deletion continuity.

### Historical Identity runs before the account-access preparation boundary

The following standing-GO procedure records earlier migrations. It is not the execution
path for #1976 or a way around the candidate-history gate above.

`schema`, which every `up` runs, applies `AppDbContext` migrations only. A migration on
`AppIdentityDbContext` (the `identity` schema) is applied by `Jobbliggaren.Migrate bootstrap`, and
nothing runs that by itself: the session whose merge adds the migration runs it once the release is
applied, under Klas's standing GO (ADR 0154; Klas 2026-10-05: "Stående GO täcker §3c"). It is the **second**
sanctioned exception to *"manual applies go through the unit"* (§3b), and it has **no schema-ahead
gate** (§3a) on the historical images documented below. ADR 0155 candidates additionally enforce
the exact bound predecessor/additions before privileged writes. Bare `bootstrap` refuses on
those candidates. Initial provisioning explicitly uses `bootstrap --initial`, which requires
empty Identity history; partial initialization must use an explicitly bound migration set.

**The whole sequence runs under ONE lock**, so the hourly reconcile cannot re-create a
container underneath it. Hold it in a root shell and run the preconditions, the apply and the read-back
inside it; exiting the shell releases it. The wrapper takes the lock non-blocking, so a timer that
fires meanwhile logs `another reconcile holds` and exits 0.

```bash
sudo flock /run/jobbliggaren-reconcile.lock bash
cd /opt/jobbliggaren/deploy
```

**Preconditions, all five:**

1. **Authority.** Klas's standing GO covers this run (ADR 0154), for the Identity migrations the
   applied release adds and no others.
2. **One release.** `sudo test -f /var/lib/jobbliggaren/applied-release.env || { echo "REFUSING: no release record has been applied on this box. Until vps-deploy-stack.md §3b Activation has run, take this step from this runbook as the box's checkout holds it: sudo git -C /opt/jobbliggaren show HEAD:docs/runbooks/vps-deploy-stack.md"; exit 1; } && /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status` reads
   `verdict: consistent` (it takes no lock, so it runs inside this one): the checkout's deployment
   files, the local `:applied` tags, the receipt and the running containers all name one release,
   whose images the unit verified as built from its commit X — the receipt's `source`. The run
   below runs that release's `migrate` image, its `:applied` tag, and never pulls. X is on or after
   the commit that stopped mapping what the migration drops — for
   `20260917195454_DropAuthProviderColumns` that is `93a85abe`, which dropped the mapping and added
   the migration together. This one condition rules out both a mixed set and an older `migrate`
   image, whose older grant list could hand back a revoked grant.
3. **The exact pending set.** List the Identity migrations at X with git
   (`git ls-tree --name-only X src/Jobbliggaren.Infrastructure/Identity/Migrations/`) and diff them
   against `select migration_id from identity."__EFMigrationsHistory"` (the column is snake_case;
   `"MigrationId"` does not exist). Run only if what is pending is exactly the set this GO names
   **and** the history holds no id that X lacks.
4. **The migration's own pre-read.** For `DropAuthProviderColumns`:
   `select count(*) from identity."AspNetUsers" where provider <> 'Local' or provider_user_id is not null`
   must be 0.

   For 5b (`20260925172152_NullPasswordHashes`), two counts, recorded with the UTC time:

   ```bash
   docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
     "select count(*) from identity.\"AspNetUsers\";"
   docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
     "select count(*) from identity.\"AspNetUsers\" where password_hash is not null;"
   ```

   Call them T and N. No value of N blocks the run: N = 0 only means nothing is left to null. In the same
   visit, read who owns the accounts, by count and never by printing a row. Precondition 5 needs every one
   to be the controller's.
5. **Reversibility, or a signed decision that there is none.** Every migration in the set has a `Down` that
   restores the state the pre-read measured, and for those the `Down` script is the backup. The one exception
   is 5b (`20260925172152_NullPasswordHashes`), whose `Down` throws. Its backup decision, signed by `security-auditor` and recorded in
   ADR 0142's Amendment for part 5b (#1857), is that **no copy of any kind is made for it** — no dump, no Netcup snapshot, no
   copied table — because the hashes are what it exists to destroy. The decision holds only while every
   account is the controller's (precondition 4's reading). If one is not, 5b does not run until
   `security-auditor` signs again. 5b never shares a run: its GO names exactly `{20260925172152_NullPasswordHashes}`, so every
   reversible migration before it has been applied and read back first. **No dump is taken for any
   migration:** `pg_dump -n identity` would be a second mechanism and a plaintext copy of every address.

**The run, inside the same shell:**

For an ADR 0155 candidate, set `identity_predecessor` to the exact sorted, comma-separated
primary history established above and `identity_additions` to the exact sorted additions
named by the GO. These are migration identifiers, never credentials. Keep both values for
an acknowledged-complete retry: the candidate then reports no pending migrations.

```bash
out=$(exec </dev/null 2>&1
  docker compose -f docker-compose.yml run --rm -T --pull never --no-deps migrate bootstrap \
    --expect-history "$identity_predecessor" --expect-migrations "$identity_additions"
); rc=$?
echo "exit $rc"; [ "$rc" -eq 1 ] || printf '%s\n' "$out"; unset out
```

The output prints only on an exit other than 1 (CLAUDE.md §9.2's read rule); an exit 1 stops here and goes to Klas. Expected, for a one-migration set: `Mode: bootstrap`,
`Bootstrap Step 1` and its grants, `Bootstrap Step 2`, `Pending migrations: 1`, the id,
`applied 1 Identity-migration(s)`, the completion line, and exit 0 (measured
2026-09-25 against a throwaway compose project on the published image, where a fresh database
reported 5). A second run reports `Pending migrations: 0` and changes nothing.

**Credential hygiene.** `--rm` is mandatory. No secret goes on argv or through `-e`: the service
takes its environment from the compose file's substitution out of `deploy/.env`. Never run
`docker compose config`, which renders every secret, and never `docker inspect` the run
container. Read with `count(*)` and `information_schema`, nothing else.

**Read-back, inside the same shell:**

```bash
docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
  "select count(*) from identity.\"__EFMigrationsHistory\" where migration_id = '20260917195454_DropAuthProviderColumns';"
docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
  "select count(*) from information_schema.columns where table_schema = 'identity' and table_name = 'AspNetUsers' and column_name in ('provider', 'provider_user_id');"
docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
  "select count(*) from pg_indexes where schemaname = 'identity' and indexname = 'ix_asp_net_users_provider_provider_user_id';"
docker ps --filter name=jobbliggaren-api --filter name=jobbliggaren-worker --format '{{.Names}} {{.Status}}'
```

Expect `1`, `0`, `0`, and both containers `(healthy)`. **Never read
`docker logs jobbliggaren-migrate`:** that is the `schema` oneshot from the last `up`. The run
container is named `<project>-migrate-run-<id>` and is removed on exit (measured).

For 5b:

```bash
docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
  "select count(*) from identity.\"__EFMigrationsHistory\" where migration_id = '20260925172152_NullPasswordHashes';"
docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
  "select count(*) from identity.\"AspNetUsers\" where password_hash is not null;"
docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc \
  "select count(*) from identity.\"AspNetUsers\";"
docker ps --filter name=jobbliggaren-api --filter name=jobbliggaren-worker --format '{{.Names}} {{.Status}}'
```

Expect `1`, `0`, the T of the pre-read, and both containers `(healthy)`.

**Rollback.**

- **A failed apply:** the migration ran in a transaction and rolled back. Read back and stop.
- **After a successful apply:** generate the `Down` script from a checkout at X —
  `dotnet ef migrations script <id> <predecessor> --context AppIdentityDbContext --project src/Jobbliggaren.Infrastructure`
  — apply it over stdin to the postgres container under the same lock, and read back in reverse.
- **5b has no rollback after a successful apply, by decision** (ADR 0142, the Amendment for part 5b, #1857). Its `Down`
  throws. Never generate, edit or apply a script for it, and never rebuild a pre-image by hand. A failed 5b
  apply is the first bullet: read back, expect N unchanged, and stop.

**The run record** goes in the session log and ADR 0142's Implementation status, never in a PR
body.

## 3d. External login: activation and deactivation (#1744 Google, #1745 GitHub, #1746 LinkedIn)

A merge makes Google login **possible**; keys on this box make it **live**. Activation is Klas's step,
done with him, and it has no PR, so this section is its procedure (ADR 0142 D8 and the 6a PR G
amendment).

**Before the keys.** Three conditions, each read on the day, never inherited:

1. **Chapter V.** The server completes the login with Google LLC, USA, under the EU-US Data Privacy
   Framework (Art. 45). The PR G amendment
   records the dated readings. If any of its lapse conditions has fired since, the keys are not placed.
2. **The volatile ACL admits the flow store.** Compare the effective `ACL LIST` of `redis-volatile`
   against the rendered policy (redis-service-boundaries.md): the `api-volatile` user carries a
   selector for `~jobbliggaren:auth/oauth-state/v1/*` with `+set` and `+getdel`, and its budget selector
   names `~jobbliggaren:budget/external-login-starts/v1/*`. Without either, every start answers 503.
3. **The Google client** (security-auditor m-8). The box shares the Google client used on localhost, by
   Klas's answer of 2026-10-03, "(a) Ja, som GitHub och LinkedIn" (ADR 0142 Amendment (22), where the hash
   reading and the option's whole text are). If the local secret is rotated, the box's secret file is
   replaced too. Its authorized redirect URIs include exactly
   `https://${SITE_HOST}/api/auth/oauth/google/callback`. Probe every registered one on the day, with an
   unregistered control, and record by host whether this box serves it.

**Activation, in this order.** Inject before you edit: a client id without its secret file is a
refused api start.

```bash
sudo JBL_INJECT_GOOGLE=1 /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh
# then set, in deploy/.env:
#   AUTH_OAUTH_GOOGLE_CLIENT_ID=<the client id>
#   AUTH_OAUTH_GOOGLE_CLIENT_SECRET_FILE=/run/app-secrets/Auth__OAuth__Google__ClientSecret
sudo flock /run/jobbliggaren-reconcile.lock /bin/bash -c 'cd /opt/jobbliggaren/deploy && /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh --check && /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status && docker compose -f docker-compose.yml up -d --pull never api'
```

Re-create, never `docker restart`: the variables are read at container creation.

**The reading, dated, as a comment on #1732.** Counts, never printouts (lapse trigger 4 (e); CLAUDE.md §9.2's read rule):

- `Auth__RegistrationsOpen` in the running api container;
- the number of accounts, and whether every one is the controller's;
- `count(*)` of `identity."AspNetUserLogins"`, expected 0 before the first Google login;
- the web start: the document the start answers with, read as in row 14, targeting `https://accounts.google.com/o/oauth2/v2/auth` with exactly `client_id`,
  `code_challenge`, `code_challenge_method`, `prompt`, `redirect_uri`, `response_type`, `scope` and `state`:
  `prompt=select_account consent`, `scope=openid email`, S256, the box's callback and no `access_type`; and the
  flow cookie's attributes;
- the providers list, read from inside the web container, expected `["google","linkedin","github"]`.

The next amendment of ADR 0142 transcribes the comment.

**Expected on the first login.** The first successful login measures the type of `email_verified`: a
success means it was the JSON `true`. A refusal logs EventId 1023 with its cause class, never the address.

**Every login asks.** The request carries `prompt=select_account consent` (#1926), so every Google login shows
Google's account chooser and then its permission page. A Cancel on the permission page returns to `/logga-in` on
the host the flow started on, with "Inloggningen med Google slutfördes inte".

**Take the first successful Google login in Safari** (iOS or macOS). Landing signed in on `/oversikt`
is Apple WebKit's reading of the continuation hop, which no committed instrument measures (ADR 0142
Amendment 2026-09-26 (15)). Post a second dated comment on #1732 with the date, device, OS and Safari
version. With no Safari at hand, the comment says so and the residual stays open. If the login fails,
deactivate and file the defect.

**Deactivation.** Remove both lines from `deploy/.env` and re-create api. Starts are refused at once.
The web caches the providers list for up to 5 minutes, so the button can show that long, and a click
in that window is refused without a transfer to Google.

### GitHub login (#1745)

The same shape as Google's above: a merge makes GitHub login possible, and keys on this box make it
live. Two things differ. GitHub is never the mailbox, yet its address binds a login in one click
as Google's does, by Klas's decision over `security-auditor`'s M-1, which stands (ADR 0142 Amendment
(18)). And GitHub is a second transfer to a third country, with its own Chapter V entry.

**Before the keys.** Each condition is read on the day, never inherited:

1. **The box's git contains the merge.** Compose and `inject-secrets.sh` are read from the box's git,
   and the reconcile never moves it, so on an older tree `JBL_INJECT_GITHUB` is ignored and the `.env`
   lines wait for the next git step to apply them with no one present. On the box:
   `git -C /opt/jobbliggaren merge-base --is-ancestor <merge-commit> HEAD` exits 0.
2. **Chapter V.** The server completes the login with GitHub, Inc., USA, under the EU-US Data Privacy
   Framework (Art. 45). Klas accepted the consequence on 2026-09-26 ("(a) Ja, jag accepterar"): if
   GitHub is no longer certified, or the decision falls, the keys are removed. Read that day: GitHub
   on the DPF List (Active, Non-HR Data), (EU) 2023/1795 on EUR-Lex, C-703/25 P on InfoCuria, the
   GitHub Terms of Service's section H (the contracting party) and the GitHub Privacy Statement's
   sentence naming the controller. If any lapse condition in the register's GitHub entry has fired, the
   keys are not placed.
3. **The volatile ACL.** Nothing new: GitHub's flows use the flow-store and start-budget selectors
   Google's activation required, and its consent grants the grant selector Google's use. Diff
   `deploy/redis/*.acl.template` between the box's git and the merge commit; it is expected to be
   unchanged.
4. **The GitHub OAuth App** (security-auditor m-4). The box shares the OAuth App used on localhost, by
   Klas's acceptance on 2026-09-27: "varför kan jag inte använda samma nyckel som i appsettings ? Jag
   accepterar risken" (ADR 0142 Amendment (19), where the hash reading is). If the local secret is
   rotated, the box's secret file is replaced too. Read on the day:
   - **Where a refusal lands.** GitHub sends every refusal, a Cancel included, to the app's first redirect URI
     by order of entry, whatever the request named, and sends a request that names no redirect there too (ADR
     0142 Amendment (22)). By Klas's decision of 2026-10-03 the first is
     `https://jobbliggaren.se/api/auth/oauth/github/callback`, the host real users will register on (#734).
     Until the apex is this box, a Cancel on this box lands on a host that does not answer, so read that the
     apex completes no TLS handshake over IPv4 or IPv6; if it does, the apex stops being the first that day
     (Amendment (22)). Take one Cancel on GitHub's authorization page from this box and record the host it
     lands on: the order of entry is read from a Cancel, not from the page's list.
   - **"Allow wildcard matching" is unchecked on every redirect URI.** It would let a code be sent to any
     subdomain and any further path, and GitHub enables it for an app that had a single callback URL before
     2026-08-03. A redirect URI removed and added again is read again.
   - **"Enable Device Flow" is unchecked.** Nothing here uses it.
   - Whether the app issues expiring user tokens: GitHub does not document whether revoking a token also
     revokes its refresh token.

**Activation, in this order.** Inject before you edit.

```bash
sudo JBL_INJECT_GITHUB=1 /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh
# The GitHub secret is written before the host secrets are prompted for. At the prompt for
# Backup__RcloneConfigBase64 (#197), Ctrl+C: the GitHub file is already in place.
# then set, in deploy/.env:
#   AUTH_OAUTH_GITHUB_CLIENT_ID=<the client id>
#   AUTH_OAUTH_GITHUB_CLIENT_SECRET_FILE=/run/app-secrets/Auth__OAuth__GitHub__ClientSecret
sudo flock -n /run/jobbliggaren-reconcile.lock /bin/bash -c 'cd /opt/jobbliggaren/deploy && /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh --check && /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status && docker compose -f docker-compose.yml up -d --no-deps --pull never --wait api'
```

**The reading, dated, as a comment on #1732.** Counts, never printouts (CLAUDE.md §9.2's read rule):

- `Auth__RegistrationsOpen` in the running api container;
- the number of accounts, and whether every one is the controller's, counted against a hash of each
  account's whole normalised address, with the `+` tag stripped and the domain included, never the
  local part alone (security-auditor m-4 on #1882);
- `identity."AspNetUserLogins"` grouped by `login_provider`;
- the providers list, read from inside the web container, expected `["google","linkedin","github"]`;
- the web start: the document the start answers with, read as in row 14, targeting `https://github.com/login/oauth/authorize` with exactly `client_id`,
  `code_challenge`, `code_challenge_method`, `prompt`, `redirect_uri`, `scope` and `state`:
  `prompt=select_account`, `scope=user:email`, S256, no `offline_access`, the box's callback; and the flow
  cookie's attributes;
- the Chapter V readings above, and the OAuth App's settings in point 4.

If the reading does not show `github`, both `.env` lines are removed and api is re-created.
The next amendment of ADR 0142 transcribes the comment.

**Expected on the first login.** GitHub's primary, verified address names the account, as Google's
does, and no code is sent. If an account holds that address, the callback signs in and links GitHub:
`login_succeeded … Method=GitHub`, one `User.ExternalLoginLinked` row and one `github` row in
`AspNetUserLogins`. The next GitHub login finds the link. If no account holds the address, the callback
answers "registration closed" while registration is shut. Registration is never opened for this: that
is the M-7 flip, and opening it makes `security-auditor`'s Major 2 under Amendment (18) Blocker class.

**Every login asks.** The request carries `prompt=select_account` (#1926), and the token is revoked after each
login, so every GitHub login shows the account picker and then the authorization page. A Cancel on the
authorization page lands where point 4 says.

**Deactivation.** Remove both lines from `deploy/.env` and re-create api, as for Google.

### LinkedIn login (#1746)

The same shape as GitHub's above. Three things differ. LinkedIn's `email_verified` binds a login in one
click by Klas's decision over `security-auditor`'s M-1 (LinkedIn), which stands (ADR 0142 Amendment
(20)). Its web flow takes no PKCE, and LinkedIn echoes no nonce (measured on the box, 2026-09-29), so
nothing binds the code to the flow: the state cookie binds the flow to the browser, and code injection is a
declared residual (ADR 0142 Amendment (21)). And its subject ids are pairwise: each app gives a member a
different one.

**Before the keys.** Each condition is read on the day, never inherited, and Chapter V comes first:

1. **Chapter V.** LinkedIn's API Terms name LinkedIn Ireland Unlimited Company the contracting party,
   since the app's holder is an individual residing in a Designated Country, and for a member in the
   EU/EEA or Switzerland its Privacy Policy names it the controller, so the server's exchange stays
   inside the EEA and no Art. 45 decision is relied on (`security-auditor`, 2026-09-27). Read that day:
   the API Terms' party clause and the app holder's residence, the BD DPA's sections 4 and 10 and
   Schedule A.2, and the Privacy Policy's sentence naming the controller. If any lapse condition in the
   register's LinkedIn entry has fired, the keys are not placed.
2. **The box's git contains the merge**, read as for GitHub: `git -C /opt/jobbliggaren merge-base
   --is-ancestor <merge-commit> HEAD` exits 0. On an older tree `JBL_INJECT_LINKEDIN` is ignored.
3. **The volatile ACL.** Nothing new, as for GitHub: diff `deploy/redis/*.acl.template` between the
   box's git and the merge commit; it is expected to be unchanged.
4. **The LinkedIn app.** The box uses the local development client, by Klas's m-4 acceptance applied
   by analogy (ADR 0142 Amendment (20)). Its authorized redirect URLs include exactly
   `https://${SITE_HOST}/api/auth/oauth/linkedin/callback`; LinkedIn matches them exactly, at `www.linkedin.com` and at `api.linkedin.com` (ADR 0142 Amendment (23)); read both on the day, with controls on a host this box serves, never on a foreign one.
   The app carries the product "Sign In with LinkedIn using OpenID Connect".
5. **A new client id means new subject ids** (`dotnet-architect` N4). Before the client id changes,
   including a move to an app of the box's own, delete the `linkedin` rows:
   `DELETE FROM identity."AspNetUserLogins" WHERE login_provider = 'linkedin';`. Each member's next
   login links again through the address. The secret can be rotated freely.

**Activation, in this order.** Inject before you edit.

```bash
sudo JBL_INJECT_LINKEDIN=1 /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh
# The LinkedIn secret is written before the host secrets are prompted for. At the prompt for
# Backup__RcloneConfigBase64 (#197), Ctrl+C: the LinkedIn file is already in place.
# then set, in deploy/.env:
#   AUTH_OAUTH_LINKEDIN_CLIENT_ID=<the client id>
#   AUTH_OAUTH_LINKEDIN_CLIENT_SECRET_FILE=/run/app-secrets/Auth__OAuth__LinkedIn__ClientSecret
sudo flock -n /run/jobbliggaren-reconcile.lock /bin/bash -c 'cd /opt/jobbliggaren/deploy && /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh --check && /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status && docker compose -f docker-compose.yml up -d --no-deps --pull never --wait api'
```

**The reading, dated, as a comment on #1732.** Counts, never printouts (CLAUDE.md §9.2's read rule):

- `Auth__RegistrationsOpen` in the running api container;
- the number of accounts, and whether every one is the controller's, counted as for GitHub;
- `identity."AspNetUserLogins"` grouped by `login_provider`, and the links held by accounts in their
  restore window, expected 0 (`account-deletion.md` §3.3);
- `public.job_seekers` rows carrying the new `privacy_policy_version`;
- the providers list, read from inside the web container, expected `["google","linkedin","github"]`;
- the web start: the document the start answers with, read as in row 14, targeting `https://www.linkedin.com/oauth/v2/authorization` with exactly
  `response_type=code`, `client_id`, the box's callback as `redirect_uri`, `scope=openid email` and
  `state`, and neither `nonce` nor `code_challenge`; and the flow cookie's attributes;
- the Chapter V readings above, and the app's registered redirect URLs.

If the reading does not show `linkedin`, both `.env` lines are removed and api is re-created.
The next amendment of ADR 0142 transcribes the comment.

**Expected on the first login.** LinkedIn's verified address names the account, as Google's does, and
no code is sent. If an account holds that address, the callback signs in and links LinkedIn:
`login_succeeded … Method=LinkedIn`, one `User.ExternalLoginLinked` row and one `linkedin` row in
`AspNetUserLogins`. If no account holds the address, the callback answers "registration closed" while
registration is shut, and registration is never opened for this. The first login also measures what
the build could not: the form of `email_verified`, and that `sub` and `email` arrive under
`openid email`. Take it in Safari if one is at hand (Amendment (15)'s residual).

**If the first login fails on one of those.** EventId 1022 with `IdTokenSubjectUnusable`,
`SubjectUnusable` or `UserInfoRefused`, or 1023 with `AddressAbsent`, `FlagAbsent`, `FlagIsString` or
`FlagNotBoolean`: deactivate at once, and keep the keys out until the follow-up PR has merged. An active
row that never works is not left standing. Any other refusal at the first login: deactivate, and file
the defect, as for Google.

**A repeat login asks nothing.** A member with a grant is sent on without any LinkedIn page (documented, and
measured on the box on 2026-10-02). LinkedIn documents no parameter that asks again, and honoured none of
`prompt=login`, `prompt=consent` and `prompt=select_account` when probed on 2026-10-03 (ADR 0142 Amendment (22)).
Its undocumented api host asked, but made every login a fresh LinkedIn sign-in, so the
request left it (ADR 0142 Amendment (24), Klas's decision). Someone at a shared computer who wants another LinkedIn
account signs out of LinkedIn first. The web start and the api name the host together, so both images run the same
tag; one on each side of a host change refuses every LinkedIn start with the notice.

**A Cancel** on LinkedIn's sign-in page names the request's `redirect_uri`, this box's callback (read
2026-10-02, and on 2026-10-03 for a flow through the api host, on the local stack), and LinkedIn documents that a Cancel on its permission page goes to the request's `redirect_uri`.

**Deactivation.** Remove both lines from `deploy/.env` and re-create api, as for Google. The `linkedin`
rows can stay: they match only this app's subject ids.

**The read key for `/admin/e-post`** (#1981 PR 2, ADR 0179) is another api-only secret, but it lives in its own directory,
`/run/jobbliggaren/api-secrets`, which only api mounts. Placing, rotating and removing it are `admin-email.md`'s, not this
section's.

**The DMARC mailbox password** (#1981 PR 4a, ADR 0185) is a worker-only secret, in
`/run/jobbliggaren/worker-secrets`, which only the worker mounts. Placing, rotating and removing it, and the egress rule it
needs, are `admin-email.md`'s too.

**SCB's register API key** (#2403, ADR 0198) is the other worker-only secret, in the same directory. Placing, renewing and
removing it, and switching the sync on and off, are `scb-live-population.md` §10's. It needs no egress rule of its own:
`jbl-egress` already allows TCP 443 (`vps-base-hardening.md` §6.3).

## 3e. Image retention (#2016, ADR 0149)

Reconcile runs `jobbliggaren-image-retention.sh` under its existing lock before
new pulls when a receipt exists, and after the new receipt, restoration phase
and apply stamp have committed. Bootstrap has only the after pass.
`--stage`, `--status` and lock overlap never prune.

Each automatic pass has a 60-second monotonic budget, including subprocess
termination and reaping. SIGINT or SIGTERM stops the active client group before
releasing the lock and exits 2; an already submitted daemon operation may have
completed, so the next pass inventories again. An incomplete before pass is logged and does not
block release verification or repair. A complete after pass resolves that
failure. An incomplete after pass exits 2 without restoring the successful
deploy, its receipt or `:applied`. Ordinary deploy failures retain their
existing exit and tag restoration. Read both the deploy and retention lines:
a fresh apply stamp alone does not prove complete retention.

The protection union includes every container image (all states and projects),
every actual tag, all images in Compose's `--profile '*'` model, and the current
receipt's record plus five app images. The record tool's read-only
`protected-refs <receipt>` reuses its receipt validator and format keys.
Digest references appearing in `RepoTags` are not tags; a tagged digest reference
is protected. Unknown references are retained. Missing metadata or an
unresolvable protection reference stops the pass before deletion.

The complete inventory is validated first. Immediately before each deletion,
tags and all container references are read again. Only explicit full IDs are
passed to `docker image rm --no-prune`, without force or a fallback. A conflict
stops the pass. All manual Docker mutations on this host must hold
`/run/jobbliggaren-reconcile.lock`, including pulls, tag moves, container creation
and removal, and Compose commands. Fresh checks do not replace this lock:
an independent writer can otherwise add a tag between inspection and removal.

Standalone use defaults to preview:

```bash
sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-image-retention.sh \
  --dry-run --compose-file /opt/jobbliggaren/deploy/docker-compose.yml \
  --receipt /var/lib/jobbliggaren/applied-release.env --budget-seconds 1800
```

`--apply` selects deletion. `--lock-fd 9` is internal: the descriptor must
already hold the reconcile lock and name its inode. Missing receipts skip
retention; invalid receipts fail closed. Python runs with `-I`. Full Compose
configuration, image/container inspect data and subprocess stderr are never
logged. Candidate `logical_bytes` includes shared layers and is not an estimate
of reclaimed disk; measure `df -B1 /` and `docker system df` before and after.

### Reviewed one-off cleanup before activation

1. Commit the tested helper and record tool together. Obtain code/security
   verdicts and CTO approval on that exact HEAD before deletion. Export their
   committed bytes from the same archive and create a SHA-256 manifest. Record
   HEAD and hashes in the session evidence.
2. Stage only those two scripts and the manifest in a unique root-owned
   `mktemp -d /run/jobbliggaren-image-retention.XXXXXXXX` directory, mode 0700.
   Verify manifest hashes there; scripts are 0500, manifest 0400. This does not
   change the live checkout. Invoke staged scripts with /bin/bash because /run
   is mounted noexec. Pass the live Compose file and receipt explicitly.
3. Take one outer exclusive reconcile lock on FD 9. Measure disk, Docker
   storage, all container IDs/images/states, receipt bytes, protected reference
   resolutions, `:applied` and `--status`. Run the staged preview with
   `--lock-fd 9 --budget-seconds 1800`. Keep raw metadata in memory; record
   only the safe projections and hashes.
4. Probe one existing unprotected digest-only candidate from that preview:
   recheck its metadata and all container references, then remove its full ID
   with `docker image rm --no-prune`. A conflict stops further deletion and
   goes back to the CTO. Do not force, untag or use a digest-reference fallback.
   On success, run the staged helper's `--apply` under the same lock and budget.
5. Re-measure and verify all protected resolutions, container identities and
   states, receipt hash, `:applied`, and `--status = consistent`. Record
   actual disk delta, completed/partial result, elapsed time and any errors.
   Remove only the exact verified temporary directory after releasing the lock.

A timeout may leave a Docker daemon operation completed after its client died.
Exit 2 means an incomplete pass, not proof that no image was deleted.
The next pass inventories again; never replay an old candidate list.

Historical tagged images remain. Older removed digest images are pulled from
GHCR and verified during record-based rollback (§3b); local presence is not a
rollback requirement. Database and log growth are outside this retention
promise.

After merge, wait for a published verified release containing these scripts,
then advance the checkout to that record's source commit under the standing GO.
Recheck #2003 first: if merged, stop for Klas's escrow action before advancing.
No new unit or timer is installed.

Keep #2016 open and claimed until the journal shows complete retention and two
real release transitions have been observed, including removal of each previous
release's unprotected images. Those observations do not block urgent cleanup or
merge. Arrange an actual follow-up when observation requires later runs; do not
claim monitoring that has not been scheduled.

## 3f. The domain move: `dev.` → `jobbliggaren.se`, basic auth off (#1768, ADR 0154)

The box moves to the apex, `www` and `dev.` redirect to it, and the basic-auth gate comes off with
registration still closed. **It is a `deploy/.env` change, never a merge:** the edge already carries
both seams (`SITE_ALIASES`, `SITE_ADMISSION`), and their defaults are the edge as it was. The `.env`
edits and every DNS or provider change are outside A2 (ADR 0154 §4); Klas's "kör" in step 6 is the GO
for steps 7 and 11. Every agent read follows CLAUDE.md §9.2's read rule: anonymous requests from the
operator's machine, counts and single keys on the box, never signed in, never a log line.

**Two switches, not one.** Switch 1 moves the name with the gate still up, so a TLS, DNS or redirect
fault is found while nothing is public. Switch 2 opens admission: that is the public moment of
`release-checklist.md` §2.6, and it fires ADR 0132/0133 trigger (c). What stands after (c) is Klas's
decision of 2026-10-05, beside trigger (c) in `release-checklist.md` §2.5 point 1 precondition 5.

Shared by the box steps. The lock path is the unit's; a key is set or appended, and only the three
edge keys are ever printed:

```bash
E=/opt/jobbliggaren/deploy/.env
setkey() { sudo flock /run/jobbliggaren-reconcile.lock sh -c 'k=$1; v=$2; f=$3; if grep -q "^#*$k=" "$f"; then sed -i "s|^#*$k=.*|$k=$v|" "$f"; else printf "%s=%s\n" "$k" "$v" >> "$f"; fi' _ "$1" "$2" "$E"; }
preflight() {  # the edge must load the .env as it now stands; adapt's output holds the gate's hash
  sudo flock /run/jobbliggaren-reconcile.lock docker compose -f /opt/jobbliggaren/deploy/docker-compose.yml \
    run --rm --no-deps -T caddy caddy adapt --config /etc/caddy/Caddyfile >/dev/null 2>&1 \
    || { echo "REFUSING: the edge does not load this .env"; return 1; }
  sudo grep -E '^(SITE_HOST|SITE_ALIASES|SITE_ADMISSION)=' "$E"
}
apply() { sudo systemctl start jobbliggaren-reconcile.service; journalctl -u jobbliggaren-reconcile -n 40 --no-pager; \
  sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status; }
heads() { curl -sSI "$@" | grep -iE '^(HTTP|strict-transport-security|location|server)'; }  # operator's machine
```

`heads` prints the status line and three headers, never a body: a handler that leaked would otherwise
put personal data in the transcript. Count the `strict-transport-security` lines it prints: exactly
one on every HTTPS response, including Next-served and Caddy-owned responses (RFC 6797 §7.1).

**Before the visit — the session, no user-visible change**

| # | Who | Action | Expected | On failure |
|---|---|---|---|---|
| 1 | Session | The release carrying the seams is applied (A2, *Advancing the checkout*); `--status`; `heads https://dev.jobbliggaren.se/` | `verdict: consistent`; `401` with one HSTS line, `max-age=31536000` and nothing after it | Stop; the visit waits |
| 2 | Session | DNS baseline, the rollback values: `dig +short A jobbliggaren.se @shades02.rzone.de`, the same for `AAAA`, `www` and `dev.`, and again `@docks15.rzone.de` | Recorded in the session log (public DNS data) | — |
| 3 | Session + `security-auditor` | ADR 0050 §8's second review against the production configuration, basic auth still up, on the M-5b set below (column *before*) | No open Blocker | A Blocker stops the visit (STOPP to Klas); a new Major goes to Klas before step 11 |

**At the visit — before anything opens**

| # | Who | Action | Expected | On failure |
|---|---|---|---|---|
| 4 | Klas | Strato: 2FA on; read the zone in the panel (C6, ADR 0154 §5). The apex sends host-only HSTS from its first 401 — no `includeSubDomains`, no `preload` (Klas 2026-10-06, #1768) — so no other name's HTTPS is at stake | The zone holds the apex, `www`, `dev.`, the mail records and Strato's own `autoconfig`, and no other name | Stop: another name is a finding for Klas. `includeSubDomains` or `preload` first needs every name under `jobbliggaren.se` verified on HTTPS, and is his decision |
| 5 | Klas | Providers: add `https://jobbliggaren.se/api/auth/oauth/google/callback` (Google) and `…/linkedin/callback` (LinkedIn); GitHub's callback reads the apex and wildcard matching is unchecked; read Google's consent-screen publishing status. Keep the `dev.` callbacks until step 17 | Saved in each console | Stop |
| 6 | Klas | Strato: apex `A` → the box's IPv4 (the address `dev.` resolves to); apex `AAAA` deleted; `www` (a CNAME to the apex), `dev.`, MX and TXT untouched. Then "kör" | Both authoritative servers answer the box for `A` and nothing for `AAAA`; after ≥300 s (TTL 150 s, measured 2026-10-05) `8.8.8.8` and `1.1.1.1` agree, and `www` resolves to the box with no `AAAA` | Wait and re-read; never switch on a partial answer |

**Switch 1 — the name moves, the gate stays up**

| # | Who | Action | Expected | On failure |
|---|---|---|---|---|
| 7 | Session | `setkey SITE_HOST jobbliggaren.se; setkey SITE_ALIASES apex; sudo grep -qx 'SITE_ALIASES=apex' "$E" && preflight && apply` | The three keys print as set; `reconcile complete`; `verdict: consistent` | A refused key stays in `.env`, and the hourly reconcile applies it without a preflight: STOPP to Klas at once; fix forward, never back to `dev.` |
| 8 | Session, operator's machine | `heads https://jobbliggaren.se/`; `echo \| openssl s_client -connect jobbliggaren.se:443 -servername jobbliggaren.se`, and the same for `www`; `heads 'https://www.jobbliggaren.se/p?q=1'` and `heads 'https://dev.jobbliggaren.se/p?q=1'`, then the same two with `http://`; `heads http://jobbliggaren.se/`; a name the edge does not serve, against the box's address (`--resolve unknown.invalid:443:<IPv4>`) | Apex `401` with one HSTS line, `max-age=31536000` and nothing after it; `Verify return code: 0 (ok)` for both names (issuance can take a minute); `www` and `dev.` each `308` with `location: https://jobbliggaren.se/p?q=1` and one HSTS line of that value; their `http://` forms `308` straight to that same apex location in one hop, with no HSTS (ADR 0154 Amendment 2026-10-25); the apex's `http://` redirects to `https://` **without** HSTS, as RFC 6797 §7.2 requires — do not "fix" it; the unknown name gets no certificate | STOPP to Klas; fix forward, never back to `dev.` |

**Before Switch 2 — what the public moment rests on**

| # | Who | Action | Expected | On failure |
|---|---|---|---|---|
| 9 | Session + Klas | Re-read `vps-deploy-stack.md` row 36's five legs (step 6 edited the zone, and MX has been overwritten silently before); Klas sends to `kontakt@jobbliggaren.se` from an outside address and confirms receipt | All five legs as row 36 records them; the mail arrives | Switch 2 waits: precondition 5 does not hold |
| 10 | Session | Note `--status`'s `source`; `release-checklist.md` §2.6 point 2, then point 1, against that release | Every "planerat" row is still true | Switch 2 waits: a false row would be published (ADR 0090 D3) |
| — | Klas | Switch 2 lets anyone fire ADR 0133 trigger (d): the login form mails an address that has no account | Klas's 2026-10-06 decision stands beside trigger (d) in `release-checklist.md` §2.5 point 1 precondition 5 | Switch 2 waits |

**Switch 2 — admission opens (the public moment)**

| # | Who | Action | Expected | On failure |
|---|---|---|---|---|
| 11 | Session | `setkey SITE_ADMISSION open; sudo grep -qx 'SITE_ADMISSION=open' "$E" && preflight && apply` | `reconcile complete`; `verdict: consistent` on step 10's `source` | R1, then step 10 again: a release that landed in between opened on copy step 10 never read |
| 12 | Session, operator's machine | `curl -s -o /dev/null -w '%{http_code}\n'` on `https://jobbliggaren.se/` and `/kontaktperson-i-annons`, no credentials | `200` on both — M1's anonymous 200. **Only a 200 proves the switch:** a mistyped value keeps the gate, and its 401 is indistinguishable from never having switched | R1 if anything else |
| 13 | Session, operator's machine | Gate M-5a with admission open, on Caddy's own responses (C6): `heads` on the apex `/`, on `/.well-known/acme-challenge/probe`, on step 8's two `https://` redirects, and on a protected deep link (`/oversikt`) | `200` with one HSTS line; the ACME `404` with one HSTS line and `server: Caddy` (no Next headers); both `308` with path and query kept and one HSTS line; the deep link `3xx` to `/logga-in`. Every HSTS line reads `max-age=31536000` and nothing after it. A `503` while `web` is down is not induced live: `deploy/caddy/edge-modes.test.sh` proves it on the image, for this source and caddy v2.11.4 | R1 |
| 14 | Session, operator's machine | For `google`, `github` and `linkedin`: `curl -s -H 'Origin: https://jobbliggaren.se' --data '' https://jobbliggaren.se/api/auth/oauth/<p>/start \| grep -o 'redirect_uri=[^&]*' \| sort -u` — the parameter alone, read from the document the start answers with (a form post since #2397; a GET mints nothing and answers `303` to `/logga-in`) | `redirect_uri=https%3A%2F%2Fjobbliggaren.se%2Fapi%2Fauth%2Foauth%2F<p>%2Fcallback` (`SITE_HOST` → `Email__BaseUrl` → every `redirect_uri`) | R1, then step 5's console |
| 15 | Session | `registration-gate.md`'s refused-registration probe with its baseline counts; the same account count before and after Klas's step 17 | `HTTP 503`, `Auth.RegistrationsClosed`; counts identical | R1 and STOPP: the closed registration this move relies on is not closed |
| 16 | Session + `security-auditor` | Re-grade gate M-5b on the set below (column *after*) and N-1 arm (2) on its instrument below | No open Blocker. ADR 0050 §8's second review is not closed until this re-grade is recorded | A Blocker: R1 and STOPP to Klas, since it has no §9.6 route. A new Major: R1, and Klas decides |
| 17 | Klas | Sign in on the apex with each provider and cancel each once (#734 row 12); try one email code and one OAuth identity that is not linked, both with addresses he holds — any other address fires (d) | Signed in on `jobbliggaren.se`; cancel lands on the apex; the two unknown identities create no account (step 15's count) | R1, then the provider's console |

**M-5b's measurement set** (ADR 0050 §5; statuses and counts only, never a body):

| Point | Before opening (step 3) | After Switch 2 (step 16) |
|---|---|---|
| 1 K2 | Anonymous `401` on the apex `/`, `/integritetspolicy`, `/kontaktperson-i-annons`, `/api/health`; the ACME `404` from Caddy | Ends by Klas's decision (3); replaced by point 2's matrix, `SITE_ADMISSION` read by its key, and the CI matrix as R1's guarantee |
| 2 Option B + app auth | From `docker exec jobbliggaren-caddy` against `web:3000`: `/api/v1/{dev,admin,auth}/*` → `404`; BFF handlers `401`/`403`/`405` (`200` only for health, landing stats and OAuth start); protected prefixes and `/admin` → `3xx` | The same matrix, anonymously against the apex |
| 3 Per IP | Klas, with his credential: `429`/`503` from two networks differ; `count(distinct <ip column>)` in `audit_log` for his own events since t0 ≥ 2, the user id kept inside the command | The same two measurements |
| 4 forward/IPv6 | `nft` counts: forward `policy drop` ≥ 1, `policy accept` 0; Docker networks' `EnableIPv6`; v6 listeners | — |
| 5 Credential | `git log --all -p --no-color -- deploy \| grep -oE '[\]?[$]{1,2}2[aby][\]?[$]{1,2}[0-9]{2}[\]?[$]{1,2}[./A-Za-z0-9]{53}' \| awk -v sh="$(git rev-parse --is-shallow-repository)" '!s[$0]++{if(index($0,"Yq74328Mrsj/hVw45XkEi"))c++;else n++}END{print sh, c+0, n+0}'` = `false 1 0`, run from the root of a full clone: `false` proves the history is whole, `1` is `.env.example`'s declared synthetic example and proves the read happened, `0` is every other distinct bcrypt hash ever committed under `deploy/` on a ref the clone holds, spelled `$`, `$$` or `\$`, commented or not; `sudo grep -c '^BASIC_AUTH_HASH=.' "$E"` = 1, the value never read | The same (R1 needs it) |
| 6 `0.0.0.0` | From outside, to 5432, 6379, Seq, 8080, 3000 and 2019: connection refused; `docker ps` ports | — |
| 7 Caps and timeouts | `edge-modes.test.sh` and `scripts/edge-probe.mjs` on the image; caddy's memory limit read (metadata) for the `lb_try_duration` amplification with the gate open | Optionally live: an oversized body → `413` |

The synthetic body probe requires a completed 100-byte telemetry control, an identified one-byte
upload that aborts without completion, the bounded deadline, and normal-traffic recovery. It reports
wire status separately; an empty 200 remains the protocol-status anomaly tracked in [#2052](https://github.com/klasolsson81/jobbliggaren/issues/2052),
including when the independently measured abort/deadline invariant passes.

**N-1 arm (2)** (ADR 0050, gate N-1), on the running edge, counts only — after Switch 2 every 5xx entry
carries a visitor's `remote_ip`, so no line is ever printed:

```bash
sudo docker inspect -f '{{.State.StartedAt}}' jobbliggaren-caddy
sudo docker logs jobbliggaren-caddy 2>&1 | grep -c 'http.log.error'
sudo docker logs jobbliggaren-caddy 2>&1 | grep -ciE '([?&]|\\u0026)(token|email|uid|employer|q|userid|namn|eventtype|aggregatetype|prefix|code|state|hd|error_description|id|next|occupationgroup|occupationname|parkedoccupationgroup|parkedoccupationname)='   # 0
sudo docker logs jobbliggaren-caddy 2>&1 | grep -v '"logger":"admin.api"' | grep -c '"headers":'   # 0
sudo docker exec jobbliggaren-caddy wget -qO- http://127.0.0.1:2019/config/logging/logs/default/encoder
```

`127.0.0.1`, not `localhost`: inside the container `localhost` resolves to `::1`, while the admin API
binds `127.0.0.1:2019`, so the `localhost` form is refused (measured 2026-11-23, #2294).

The last line reads the running log filter through Caddy's admin API, a subtree that cannot hold the
gate's hash. Never read `/config/apps`, and never pipe `caddy adapt` to a filter the image lacks.

**Rollback**

- **R1 — admission only** (an open-mode finding): `setkey SITE_ADMISSION basic_auth && preflight && apply`;
  expect the apex `401` with one HSTS line; STOPP to Klas. It does not un-fire trigger (c).
- **R2 — RETIRED 2026-10-25** (ADR 0154 Amendment 2026-10-25): `dev.` now answers a permanent `308`
  that browsers cache, so a box moved back to `dev.` would be left at once, and the move was spent
  when the apex opened to real users. Never run it; kept as the record of the move.
  **R2 — the whole move** (TLS, DNS or redirect): `setkey SITE_ADMISSION basic_auth; setkey SITE_ALIASES none;
  setkey SITE_HOST dev.jobbliggaren.se && preflight && apply`; expect step 1's `401` on `dev.`; then Klas
  restores the apex `A` and `AAAA` from step 2's baseline. The `dev.` callbacks were kept for this.

**After the visit**

- Klas adds CAA naming the issuer the running edge uses: `sudo docker exec jobbliggaren-caddy printenv ACME_CA`.
- `NEXT_PUBLIC_SITE_URL=https://jobbliggaren.se` (Klas, repository variable) is a build input: a run on an
  already-released commit builds nothing, so it lands with the first release built after it is set. Then
  `sudo docker exec jobbliggaren-web node -e "fetch('http://127.0.0.1:3000/robots.txt').then(r=>r.text()).then(t=>console.log(t.match(/^Sitemap:.*$/m)?.[0]))"`
  names the apex.
- The next PR syncs what the move made stale: this runbook's rows 6c, 8 and 9, `registration-gate.md`'s
  `dev.` host and K2 lines, and `.env.example`'s `SITE_HOST` value.
- Klas removes the `dev.` callbacks at the providers now that R2 is retired. `dev.` never points anywhere else (ADR 0154 Amendment 2026-10-25).
- #1768 closes with a dated, sanitised summary.
- Unchanged by the move, before the first user who is not Klas: #734, #197, `release-checklist.md` §2.7,
  #734 row 10, and ADR 0132/0133 triggers (a) and (b).

## 3g. Feedback: switching on and off (#1979, ADR 0156)

Feedback opens only with `FEEDBACK_ENABLED=true`, a usable recipient and a delivering mail provider. **It is a
`deploy/.env` change, never a merge:** the release carrying #1979 PR3 passes both keys closed. The `.env` edit is
outside A2 (ADR 0154 §4), so it needs Klas's concrete GO. Agents never sign in on the box (CLAUDE.md §9.2): that
feedback is open is Klas's to see, on `/admin/feedback` and with his own submission; an agent reads keys by name,
health and counts. Uses §3f's `E`, `setkey` and `apply`.

| # | Who | Action | Expected | On failure |
|---|---|---|---|---|
| 1 | Session | `--status`; `sudo grep -c 'Feedback__Enabled:' /opt/jobbliggaren/deploy/docker-compose.yml` | `verdict: consistent`; `1` | Stop: the release with the keys is not applied |
| 2 | Session | `sudo git -C /opt/jobbliggaren diff --quiet HEAD -- deploy/systemd/jobbliggaren-backup.sh && sudo grep -c -- '--exclude-table-data=public.feedback_screenshots' /opt/jobbliggaren/deploy/systemd/jobbliggaren-backup.sh` | exit 0 and `1`: the installed script (the unit runs it from the checkout) excludes screenshot data | Stop: install per `backup-restore.md` |
| 3 | Session | `sudo docker exec jobbliggaren-web printenv APP_VERSION` | the `source` that `--status` prints | Stop: a submission would name the wrong consent label |
| 4 | Session | The processing register (local) carries the feedback entry | Present | Stop |
| 5 | Klas | GO naming both keys and the recipient | — | — |
| 6 | Session | `setkey FEEDBACK_NOTIFICATION_RECIPIENT kontakt@jobbliggaren.se; setkey FEEDBACK_ENABLED true; apply` | the reconcile completes; `verdict: consistent` | Switch off (below) |
| 7 | Session | `sudo docker exec jobbliggaren-api printenv Feedback__Enabled`; `sudo docker exec jobbliggaren-api sh -c 'printenv Feedback__NotificationRecipient \| wc -c'`, and the same length on `jobbliggaren-worker` | `true`; a length above 1, the address itself never printed | Switch off |
| 8 | Session | Counts before Klas's test: `sudo docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc "select (select count(*) from feedback_submissions), (select count(*) from feedback_screenshots);"` and `… -tAc "select state, count(*) from feedback_notifications group by state;"` | Recorded with the UTC time | — |
| 9 | Klas | `/admin/feedback` reads open; one submission signed in, with a rating, a comment, a screenshot and the device box ticked | The item with its image in the list; the notice in the recipient's mailbox | Switch off |
| 10 | Session | Row 8's counts again | One more submission and screenshot; one more notice, `Accepted` | Switch off; read the notice state before anything else |

**Switching off is one key:** `setkey FEEDBACK_ENABLED false; apply`. The recipient stays, so notices already
queued still go out; new submissions answer closed, and the prompt and the footer link disappear on the next full
page load. Removing the recipient as well would strand queued notices.

## 4. Host-side prerequisites

**Docker daemon.** Write `/etc/docker/daemon.json` **before the first `up`**: `json-file`
logging capped at `max-size: 10m` and `max-file: 3` — the same values the compose file sets, written here so a divergence can be seen. Nothing compares them automatically, and nothing needs to: every service sets `logging: *logging`, so the daemon default never reaches this stack, because no production log sink exists yet
(#1175) and rotation is the only thing standing between the stack and a full disk;
`live-restore: true`; pinned `default-address-pools` so an ad-hoc network cannot collide
with the stack's subnet. Never set `"iptables": false` — publishing needs Docker's DNAT,
and containment comes from the `forward` chain below, which is final regardless.

**The nftables `forward` chain is the decision this stack forces.** A published port is
DNAT'd in `nat/PREROUTING` and then traverses `forward`, not `input` — so the host's
`tcp dport {80,443} accept` in `input` does **not** admit a containerised Caddy, and
Docker's own ACCEPT rules in `ip filter` do not override a DROP in `inet filter`. "No
firewall change needed" is wrong.

The naive fix is the dangerous one: `forward policy accept` plus the edge default-deny is
currently what keeps M-6's "PG/Redis not public" true even against an accidental
`0.0.0.0` publish. Use targeted accepts and keep the policy at `drop`:

```
chain forward {
    type filter hook forward priority filter; policy drop;
    ct state established,related accept
    ct state invalid drop
    iifname "br-jbl" oifname "br-jbl" accept                       # intra-stack
    iifname "eth0"   oifname "br-jbl" tcp dport { 80, 443 } accept # DNAT'd edge only
    iifname "br-jbl" oifname "eth0"   accept                       # egress; the edge filters
}
```

The bridge is named `br-jbl` by the compose file's `driver_opts`, so these rules match a
stable interface rather than a generated one. Apply with the full §5 dead-man discipline
from the base-hardening runbook: back up with a leading `flush ruleset`, arm a
`systemd-run --on-active=10min` revert unit, verify from a **new** connection, then cancel
the timer.

**Measure the edge's IPv6 half BEFORE replacing `forward policy drop`.** While that policy
stands it covers v6 too; the moment it is replaced with targeted accepts, the edge becomes
the control on that family — and it is unmeasured. From mobile data:
`nc -6 -vz <box-v6> 22`. Timeout means the edge does not pass v6; **RST means the packet
reached the host**, and the accepts must then be scoped `meta nfproto ipv4` explicitly.

---

## 5. Cutover proofs

Every gate closes on a **response or a measurement**, never on a configuration file. That
rule is not stylistic: the dev compose file bound five of six ports to `0.0.0.0` for months
while its own comment claimed the opposite, and no reader caught it (#1198).

**ACME first, and on staging.** Caddy runs HTTP-01 *and* TLS-ALPN-01 by default and
chooses between them adaptively, so a shadowed HTTP-01 **falls back silently** — a `curl`
against the challenge path proves nothing. Set `ACME_CA` to the Let's Encrypt staging
directory and force issuance **once per challenge type** (one disabled at a time). Both
must succeed. Then confirm the prefix leaks nothing: an unknown path under
`/.well-known/acme-challenge/` must be answered BY CADDY — `Server: Caddy`, not the
upstream's own header. A 404 alone proves nothing, because Next answers 404 too: measured
2026-08-05 against an earlier form of the Caddyfile that merely exempted the prefix from
the gate, `GET /.well-known/acme-challenge/probe.txt` returned application content with no
credentials. The edge now owns the prefix with a `handle` block. Every other
path unauthenticated returns 401. Only then switch to production issuance — the production
limits are 5 duplicate certificates per week and 5 failed validations per hour, and a
mistake discovered there costs days. **Never configure TLS-ALPN-01 away without having
proven HTTP-01 for real.**

The seam is `ACME_CHALLENGE_MODE` in `deploy/.env`, selecting one of three snippets baked into
the edge image. Run all three modes — that the container starts in each **is** the measurement
that the import mechanism works, and needs no separate check.

**The sequence itself lives in §3 and has exactly one home.** An earlier revision of this file
carried a second copy here, and the two had drifted into contradicting each other: this copy
discarded the ENTIRE certificate tree where §3 discards only the staging one, ran an `rm -rf`
before production issuance that §3's own comment forbids in as many words ("no `rm` belongs
here, and one would throw away a VALID production cert on any re-run and spend a duplicate
slot"), used anchored `^ACME_CHALLENGE_MODE=` seds that §3 warns "would silently no-op" on the
commented form the template ships, never set `ACME_CA` to staging at all, and carried none of
§3's four REFUSING gates. Every one of those divergences pushes a one-way mistake against
production limits of 5 duplicate certificates per week and 5 failed validations per hour.
A one-way sequence with two written forms has no authority; **run §3's block, and only it.**

**`both` is an EMPTY snippet, and that is load-bearing rather than tidy.** The invariant is that
the default branch produces the configuration the stack had BEFORE the seam existed, and it is
measured as exactly that — `caddy adapt` on the pre-seam Caddyfile against `adapt` in mode
`both`, identical environment: **1401 bytes vs 1401 bytes, byte-identical**. The proof modes do
change behaviour (`http01` adds `"challenges":{"tls-alpn":{"disabled":true}}`, `alpn01` the
mirror); the default provably does not.

*An earlier version of this paragraph claimed instead that mode `both` emits no explicit issuer
at all. That was measured with `ACME_CA` unset — a state compose never produces, since it always
injects the directory URL — and with it set the global block emits an issuer regardless of the
seam. The number was true of its evidence and false of its subject. The diff above is the claim
that survives measurement, and it is the stronger one anyway.*

**Discarding the certificate does NOT force a challenge — discard the ACME ACCOUNT too.**
Measured 2026-08-08, and it silently produced a certificate that proved nothing. With
`ACME_CHALLENGE_MODE=http01` set and the staging certificate tree deleted, Caddy obtained a
certificate in **12 seconds** whose log carried `authorization finalized, authz_status: valid`
one second in and **no challenge line at all**: the CA still held a *valid authorization* for
this identifier from the previous day's TLS-ALPN-01 issuance, and an authorization is cached
per ACME **account**, not per certificate. Row 5 would have been ticked on a certificate
issued over no challenge whatsoever — the same shape as ticking row 6 on row 5's work, one
layer further out than the step-2 comment anticipates. Deleting
`/data/caddy/acme/<ca-directory>/` alongside the certificate tree makes Caddy register a new
account, which holds no authorizations, and the real challenge then runs and logs its type.
Free on staging; **never do this on production**, where a new account and a fresh order spend
real rate limit.

**The Caddyfile directive for the CA URL is `dir`, not `ca`.** `ca` is only what it adapts to in
the JSON config; writing it in a Caddyfile fails with `unrecognized ACME issuer property`. Both
snippets were validated against caddy 2 before shipping, because a mistake here surfaces at
cutover — in the window where rate limit is being spent.

### Verification log

Fill in as each is measured. Property · measured value · instrument · date — the same
shape as `vps-base-hardening.md` §9.1. A row without a date is a claim that cannot be told
from one that has decayed.

Two CI-side measurements belong here rather than in a session log, and were carried over from
2026-08-05 (they had no tracked home until this PR — a runbook line is not a docs-only PR when
it rides real scope):

- `compose-edge-publish-guard.sh` against the real `deploy/` project: **exit 0** — *"caddy
  publishes 80 443 and nothing else publishes (Compose 2.40.3-desktop.1)"*. The predicate judges
  the landed compose file, not only fixtures.
- `compose-edge-publish-guard.test.sh`: **30 passed, 0 failed**, including
  `real_deploy_project_by_default`.

**The box runs Compose v5.4.0** — three majors ahead of the 2.40.3 those numbers and this file's
behavioural comments were measured on. No divergence has been observed in the boot sequence,
the health-check semantics or `--force-recreate`, but the version belongs to every claim below
that came from the older one.
| # | Property (gate) | Instrument | Measured | Date |
|---|---|---|---|---|
| 1 | Per-service `mem_limit`/`memswap_limit` match the ADR 0122 table | `docker inspect` | caddy 128/256 · web 640/1280 · **api 1024/1024** · **worker 1024/1024** · postgres 2560/5120 · redis 512/1024 (MiB, mem/memswap) — the six long-running services, matching ADR 0122's table. `migrate` is **512/1024 and deliberately absent from that table**: it is a one-shot that exits before the stack serves, so it is not part of the 5 888 MiB steady-state sum. `memswap_limit == mem_limit` holds on exactly two services, and the condition naming them is **ADR 0050 `Amendment 2026-08-04` §2 condition 4**, not ADR 0122 — 0122 carries the limit table, the amendment carries the normative condition | 2026-08-06 |
| 2 | Redis runs `maxmemory` **and** `noeviction` | `redis-cli config get maxmemory*` | `maxmemory 419430400` (400 MiB) · `maxmemory-policy noeviction` — both set, which is the requirement: `noeviction` only engages when `maxmemory` is | 2026-08-06 |
| 2b | Redis has headroom under real traffic — `noeviction` means a full instance refuses writes, and the write that fails is the session store, so it surfaces as nobody being able to log in | `redis-cli info memory` — `used_memory` against `maxmemory` | **Baseline only, and the row's own condition is unmet.** `used_memory 1.58 MiB` (and `used_memory_peak` identical) against `maxmemory 400 MiB` — 0.4 %. There is no real traffic and no session load on this box, so this measures an empty instance, not headroom. What would close the row is the same thing that closes row 19: users. Owned by [#1235](https://github.com/klasolsson81/jobbliggaren/issues/1235) | 2026-08-08 (empty) |
| 2c | The K2 gate's hash is bcrypt cost 11, not the tool's default 14 — the gate pays the full hash on every WRONG password, and nothing upstream filters | `docker exec jobbliggaren-caddy printenv BASIC_AUTH_HASH \| cut -c1-7` prints `$2a$11$` and nothing more: the hash itself is offline-crackable, so do not put it in the cutover scrollback. Then time a wrong-password request against a right one — **from the box**, so network latency does not swamp the signal, and with **distinct** wrong passwords | **Both halves measured, and the second one qualifies the first.** Prefix: `$2a$11$` — cost 11, not the tool default 14. Timing, from the box (12 runs each): no credentials **9.4 ms** · a *distinct* wrong password **121.4 ms**, every single time · a *repeated* wrong password 125 ms once and then **9.5 ms**. So bcrypt costs **~112 ms of server CPU per distinct guess**, and Caddy caches the verdict per credential — meaning a naive flood of one wrong password amplifies nothing, while a guessing attacker, who by definition sends distinct values, pays full price on every one. **The denominator is one core, not four:** `caddy` runs under `cpus: 1.0` (measured on the running container, `NanoCpus=1000000000`), and the gate is inside caddy — so roughly **9 guesses/s saturates the quota**, not 36. That quota is also the containment: an attacker exhausts caddy's own share and the other five services keep their CPU, which is why the exposure is acceptable rather than merely small. Cost 14 would be about 8x worse on the same denominator. Measured externally the same run reads 106 ms wrong vs 190 ms right, which inverts the apparent conclusion — the 84 ms gap there is Next rendering the page behind a *correct* password, not bcrypt. An external instrument cannot see this | 2026-08-08 |
| 3 | Postgres steady-state RSS against the 2 560 MiB cap | cgroup `memory.peak` (which retains the high-water mark across the whole uptime, so it captures any 02:00 run without watching one) + `memory.stat` anon/file | **Steady state measured, the deciding workload NOT.** Over 2 days 7 h of uptime: `memory.peak` **151.8 MiB**, `memory.current` 138.6 MiB against a `memory.max` of 2 560 MiB — **5.9 % of the cap**, and the split is 11.8 MiB anon against 117.1 MiB file, i.e. almost entirely page cache the cgroup charges to Postgres. **The nightly dump job did not exist when this was measured**, so the peak reflects idle operation plus one 80-migration boot, not the workload ADR 0122 called the least certain number. The headroom is large enough that this is reassurance rather than a result. #197 merged the job on 2026-08-09 with a timer set to 02:15 UTC — but **merged is not installed**: rows 29–31 below are empty, so nothing has yet measured that the units are on the box, let alone that a dump has run. (Row 28 is measured as of 2026-08-10, but it measures the apt packages, not the units — it moves nothing here.) [#1235](https://github.com/klasolsson81/jobbliggaren/issues/1235) owns closing this, and what unblocks it is row 29 carrying a date, not the merge. `pg_dump` runs inside this container's own cgroup, so its cost will land here when it does | 2026-08-08 (idle only) |
| 4 | Postgres tuning is explicit, derived from the cap | `SHOW shared_buffers` etc. | `shared_buffers 640MB` · `effective_cache_size 1536MB` · `work_mem 8MB` · `maintenance_work_mem 192MB` · `autovacuum_work_mem 64MB` · `max_connections 60` · `max_wal_size 4GB` — every value explicit, none a default | 2026-08-06 |
| 5 | Certificate issues over HTTP-01 with the K2 gate live (M-5a) | `ACME_CHALLENGE_MODE=http01` on staging, then **the issuance log line naming the challenge type** **and** the counterfactual that the other was off (`caddy adapt` shows `"tls-alpn":{"disabled":true}` **on the policy whose `subjects` contain `SITE_HOST`** — the adapted config carries two automation policies and a bare substring match would be satisfied by either). BOTH halves: a certificate alone can be ticked on one ALPN issued — the silent fallback this proof exists to catch — and the counterfactual alone does not survive an operator confusing `http01` with `alpn01` | **Half A:** `"msg":"trying to solve challenge","challenge_type":"http-01"`, then **five** `"served key authentication","challenge":"http-01"` lines from five Let's Encrypt validation nodes (66.133.109.36, 51.20.52.251, 3.19.55.58, 54.185.127.228, 13.229.69.141), then `certificate obtained successfully`. Those five lines are also the strongest form of the M-5a gate: **the K2 basic-auth gate does not shadow the challenge path**, proven by external validators fetching through it, not by reading the Caddyfile. **Half B:** the adapted config carries **two** automation policies; the one whose `subjects` are `["dev.jobbliggaren.se"]` carries `{"tls-alpn":{"disabled":true}}` and the other carries no `challenges` key at all — which is precisely why this instrument names the SITE_HOST policy instead of substring-matching the document | 2026-08-08 |
| 6 | Certificate issues over TLS-ALPN-01 (the fallback path) | `ACME_CHALLENGE_MODE=alpn01` on staging; same two halves as row 5, mirrored (`"http":{"disabled":true}`) | **Half A:** `"challenge_type":"tls-alpn-01"`, then five `"served key authentication certificate","challenge":"tls-alpn-01"` lines from five validation nodes, then `certificate obtained successfully`. **Half B:** the SITE_HOST policy carries `{"http":{"disabled":true}}` — the exact mirror of row 5 | 2026-08-08 |
| 6b | The box was LEFT with both challenges live | `caddy adapt` **inside the running container** shows no `"challenges"` key at all. Rows 5 and 6 measure the PROOF modes; this measures the END state, and nothing else does — a left-over mode — plus a pre-seam image, which the gate detects separately by asserting the snippet exists, all issue a valid certificate at cutover and kill the RENEWAL ~60 days later | All four gates passed on the end state: `adapt` captured (1 542 bytes, exit 0 — judged after capture, never through a pipe); `/etc/caddy/challenge/both.caddy` present, so the running image is post-seam; **no `"challenges"` key anywhere in the adapted config**, so neither challenge is disabled; `adapt` additionally warns `Import file is empty` for `both.caddy`, which is the empty-snippet invariant announcing itself. `.env` left with both keys commented (`#ACME_CHALLENGE_MODE=both`, `#ACME_CA=`) | 2026-08-08 |
| 6c | The PRODUCTION certificate is trusted by a client that was told nothing — the cutover's actual end goal, and the only row a browser would agree with | `curl -sSI https://dev.jobbliggaren.se` **without `-k`** plus `openssl s_client` **from the operator's machine, not the box** — a box-side curl shares the box's trust store and its own resolver, so it cannot speak for a browser | `HTTP/1.1 401` with no TLS error, and the chain verifies to a public root: `depth=0 CN=dev.jobbliggaren.se` ← `depth=1 C=US, O=Let's Encrypt, CN=YE2` ← `depth=2 O=ISRG, CN=Root YE` ← `depth=3 ISRG Root X2`, `Verification: OK`, **`Verify return code: 0 (ok)`**. Issuance was `challenge_type: tls-alpn-01` against `https://acme-v02.api.letsencrypt.org/directory` on a newly created production account, spending **one** of the five weekly duplicate slots. The staging tree remains beside it — storage is CA-scoped, so it is inert | 2026-08-08 |
| 7 | The edge OWNS the ACME prefix (nothing under it proxies) | `curl -sI` unknown challenge path → 404 **and `Server: Caddy`**, never the upstream's own `Server`/`Via` | `404` **and `Server: Caddy`** on `/.well-known/acme-challenge/nonexistent`; no `Via`, no upstream `Server`. The edge answers, nothing proxies | 2026-08-06 |
| 8 | HSTS on the **unauthenticated 401** (M-5a) | `curl -sI https://dev.jobbliggaren.se/` — over **HTTPS**, which is the only scheme the header is emitted on and the only one a browser would honour it from | `HTTP/1.1 401` + `Strict-Transport-Security: max-age=31536000; includeSubDomains` + `Server: Caddy`. The header is on the FIRST response a browser meets, before Next is reached | 2026-08-06 |
| 9 | HSTS on a Next-served 200 (M-5a, complement) | `curl -sI -u <K2-user>:<pw> https://dev.jobbliggaren.se/` — same scheme and host as row 8, past the gate this time | `HTTP/1.1 200` + the same header value. **Emitted TWICE** — Caddy's site header and `buildSecurityHeaders` both fire, so both response paths carry it (which is the gate) but the Next-served response carries it twice. Values byte-identical; noted rather than silently accepted | 2026-08-06 |
| 10 | The four container ports this stack could expose do not answer from outside, and 80/443 do (M-5b p6) | external TCP probe per container port, **IPv4** | 3000 / 8080 / 5432 / 6379 → **Connection timed out** from 3 external nodes each. **Control: 80 and 443 → CONNECTED from 3 nodes each** — without it a broken probe service reads as containment. **Two scope limits, both deliberate:** the claim covers the four ports probed, not every port on the box (a port sweep is a different instrument and was not run); and every probe was IPv4, so the v6 family is row 14's, not this row's | 2026-08-06 |
| 11 | The BFF `/api/*` handlers resolve to Next (Option B) | cutover curl matrix, **all 12 enumerated** by `find src/app/api -name route.ts` rather than counted from a document | **12 of 12.** Nine answered with application statuses (200 health, 200 landing-stats, 400 suggest/facet-counts on missing params, 401 recent-searches, 405 on the four POST-only surfaces). The **three parameterised CV routes** — `/api/cv/[id]/preview`, `/api/cv/[id]/ats-text`, `/api/cv/parsed/[parsedId]/preview` — each answered `401 {"error":"unauthorized"}` on a synthetic id: their own handler's JSON, not a framework page. **The counterfactual is what makes that evidence, and it was measured:** a route that does not exist (`/api/definitely-not-a-route`) returns `307` instead, because it falls through to the `(app)` layout's auth gate. Different shape, different producer. No 404 anywhere, no ASP.NET signature. **The 12-vs-11 discrepancy is resolved:** ADR 0050 counted 11 and was right when written; the twelfth is `/api/health`, added **2026-08-05** by this stack's own compose health check (`git log --diff-filter=A`) | 2026-08-08 |
| 12 | `/api/v1/dev` and `/api/v1/admin/*` unreachable from outside | the edge's own structure, read on the box — not a response code | **Three structural facts, each measured on the running box:** `reverse_proxy` occurrences in the Caddyfile = **1** (a single upstream, and it is `web`); services publishing a host port = **only caddy** (80, 443); `127.0.0.1:8080` from the host = **closed**. There is no path from outside to ASP.NET. **The 307 that an earlier version of this row cited proves nothing** and is withdrawn: `/api/v1/dev`, `/api/v1/admin/jobs/recurring` and `/api/v1/auth/login` do return `307 → /logga-in`, but so do `/zzz-nonexistent-path` and `/helt-pahittad` — the redirect comes from the auth gate in `src/app/(app)/layout.tsx:42` (`if (!user) redirect("/logga-in")`), which catches every unmatched route. It was a property of unauthenticated routing, not of API reachability | 2026-08-06 |
| 13 | `forward` keeps `policy drop` with targeted accepts (M-5b p4) | `nft list chain inet filter forward` | `policy drop` with targeted `iifname`/`oifname` accepts, each explicitly `meta nfproto ipv4`. **What that scoping does and does not buy** (measured 2026-08-08, and worth stating because the natural reading is wrong): it does **not** keep IPv6 away from the *published* ports. `userland-proxy` is unset in `/etc/docker/daemon.json`, so it defaults on, and `docker-proxy` accepts 80/443 as a host process through the `input` chain — `forward` is never traversed for them. The containment of everything else comes from those services having no host port mapping at all. Setting `userland-proxy: false` would move published traffic onto the DNAT+`forward` path and change what this row means; do not flip it without re-measuring. Dead-man discipline: backup with leading `flush ruleset` dry-run-verified loadable, 10-min revert unit armed, verified from a NEW connection, timer stopped and `journalctl` confirms it never fired | 2026-08-06 |
| 14 | The edge's IPv6 behaviour | an external `nc -6 -vz <box-v6> 22` is the direct instrument and still needs a v6-capable client (the operator's machine has **no v6 egress** — its "Network is unreachable" measures the prober, not the box, and reading it as containment is the failure row 10's control exists to prevent). Structural instruments meanwhile: `ip -6 addr`, `nft list chain inet filter input`, `ss -tlnp6`, `docker ps` port bindings | **The box is v6-reachable in principle and exposes exactly the v4 port set — no more.** It holds a global address (`2a0a:4cc0:c2:afe5:…:8fa4/64`) though DNS publishes **no AAAA**; the host `input` chain is **family-agnostic** (`tcp dport 22 accept`, `tcp dport { 80, 443 } accept` — no `meta nfproto` scoping), so v6 is admitted on those three ports; `docker-proxy` binds `[::]:80` and `[::]:443`, so the published ports do answer over v6; and **nothing else is published to the host at all** (web 3000, api 8080, redis 6379, postgres 5432 carry no host mapping), which closes them in both families for a reason that has nothing to do with address family. The remaining external probe would confirm the mechanism, not change the exposure, and is parked in [#1235](https://github.com/klasolsson81/jobbliggaren/issues/1235) | 2026-08-08 |
| 15 | api/worker/migrate/web run as a non-root uid (`app`, `app`, `app`, `node`); postgres and redis drop privileges in their own entrypoints (`gosu` / `setpriv`); **caddy runs as root and is a named exception** — it binds 80/443 and its image sets no `USER`; every service carries `no-new-privileges` | `docker inspect -f '{{.Config.User}}'` for the declared user + **`docker top` cross-checked against `/proc/1/status`** for the uid the main process actually runs as + `docker inspect -f '{{.HostConfig.SecurityOpt}}'`. The two instruments answer different questions and the row needs both: `Config.User` is what was *declared*, `/proc/1/status` is what is *running* | api 1654 · worker 1654 · web 1000 (`node`; `docker top` prints the host name for that uid) · **postgres 999 · redis 999** (`/proc/1/status`, after their entrypoints drop) · **caddy root, the named exception** · **migrate `Config.User=app`**, exited 0 after applying 80 migrations. `no-new-privileges:true` on all six plus migrate. NOTE: `docker exec <c> id` is the WRONG instrument and is not used here — it spawns a NEW process as the container's configured user and reported root for postgres and redis | 2026-08-06 |
| 16 | `DOTNET_gcServer=0` reaches api and worker | `docker exec ... printenv DOTNET_gcServer` | `DOTNET_gcServer=0` present in api and in worker | 2026-08-06 |
| 17 | Swap is zram only, no disk swap (B-1) | `swapon --show` | `/dev/zram0`, 3.9 G, priority 100, 0 B used. No disk swap anywhere; `backing_dev` = `none` | 2026-08-06 |
| 18 | Per-IP rate limiting partitions on the real client IP | two known client IPs; one exhausts the login budget, the other still authenticates; plus a spoof probe — a client-supplied `X-Forwarded-For` must not reach the partition. Driven through the **no-JS login form** (the `$ACTION_REF` fields the page already renders), because `/api/v1/auth/*` is not reachable from outside under Option B and the limiter only counts what arrives at the API | **Partitioned, and spoofing does not work.** The operator machine exhausted `AuthWrite` at attempt 20 of 20/60 s; **within the same window** the box's own public address still authenticated (three attempts, all reaching the API's 401). Reverse control run first: exhausting from the box and then probing from the operator machine. The spoof probe, sent from the already-exhausted address, stayed blocked while claiming `6.6.6.6`, `1.2.3.4, 5.6.7.8` and `127.0.0.1` — Caddy overwrites the inbound header with the TCP peer, so a forged chain never reaches the partition. **This measurement first FAILED, and the reason is the finding:** both clients shared one bucket until the box was updated. The running `web` image had been built 2026-08-05 **20:49** UTC and #1231's relay landed on main at **23:00** the same evening, so the box was serving a Next bundle from before the fix — for three days, while `release-images` published a corrected one hourly and nothing pulled it. The code was right; the box was stale. That is precisely the gap the reconcile unit closes, and it argues for installing it more strongly than any test could | 2026-08-08 |
| 19 | Hot-path latency against the ADR 0045 budgets after `gcServer=0` | NBomber | Not measured — needs load, and load needs users. Owned by [#1235](https://github.com/klasolsson81/jobbliggaren/issues/1235) together with rows 2b and 3, which resolve on the same trigger | |
| 20 | Reconcile-pull runs and applies a digest change | `systemctl list-timers` + journal of a real run | **Installed and proven on a run that actually moved every digest**, 2026-08-08 17:20 UTC. The journal — not the exit code, which is 0 on the lock branch by design — carries `verified 5 image(s), skipped 2 upstream; applying`, preceded by one `verified:` line per ghcr image naming its digest, and `skipping postgres:18.3 / redis:8.6-alpine (upstream, on the allowlist)`. Compose then **recreated all six services**, so this was a digest change applied end to end and not a no-op tick. `Result=success`, `ExecMainStatus=0`, stamp written to `/var/lib/jobbliggaren/last-successful-reconcile`. The site was re-checked afterwards: 401 with HSTS unauthenticated, 200 and `<title>Jobbliggaren</title>` past the gate, `/api/health` 200, certificate chain still `Verify return code: 0`. Timer armed for :47+jitter | 2026-08-08 |
| 20b | The attestation gate answers correctly on the box, with real cosign and a real bundle | `verify-image-attestation.sh` against published digests, run **on the box** — the fixture suite stubs cosign and so cannot speak for Debian's build, GHCR's referrer layout, or the bundle format | **Five polarities, all as designed.** **Positive: exit 0** — `cosign 2.5.0-2+b4` from Debian main read an `actions/attest-build-provenance@v4` bundle out of GHCR's referrer tags and verified it. That is the one load-bearing joint the fixtures cannot reach, and it holds. Negatives, each exit 1: a pre-#196 digest (`no valid bundles exist in registry`) · a wrong signer workflow · a wrong repository owner · and — the sharpest — **the same bundle against a different ref**, refused with `expected SAN … @refs/heads/main, got … @refs/heads/feat/…`. **Why the production identity could not be the positive case yet:** the OIDC token is minted from the ref the *run* executes on, not from `inputs.ref`, so a dispatch from this branch attests under the branch's ref even when it builds `main`'s tree. Only a run on `main` can produce `@refs/heads/main` — and that run has since happened. **Measured after the merge, with the unmodified verifier from `main`:** a freshly published image verifies `built by .github/workflows/release-images.yml on refs/heads/main in klasolsson81/jobbliggaren`, exit 0. The positive case against the PRODUCTION identity is therefore no longer owed | 2026-08-08 |

### Rows 21–27 — gate B-1's own subject (#198)

<!-- This heading said "21–25" from the day rows 26 and 27 were appended under it, which is the
     drift a range in a heading invites: the table grew, the label did not, and a reader looking
     for the escrow gate by heading would not have found it. Corrected 2026-08-09 while adding
     the backup rows, which live in their own section below rather than extending this one —
     they belong to a different gate (M-4) and a different issue. -->


**These were written UNMEASURED, as a checklist for the cutover, deliberately** — before it
rather than reconstructed after it, because `deploy/` gets no integration coverage from `ci`
and the cutover happens once. Until #198 nothing in this log measured B-1's actual subject:
row 17 measures swap hygiene, which prepares the gate without discharging it.

**The 2026-08-15 cutover moved all seven in its FIRST pass, into four different states, and collapsing them
into "closed" is the misreading this table is most prone to.** Every row carries its own
qualifier in its Date cell; this list indexes them, it does not substitute for them.

**A SECOND PASS THE SAME EVENING MOVED FIVE OF THEM AGAIN, and the caveats this list carried are
mostly gone.** Klas rotated at the row-24 reboot rather than deferring the question, which is what
turned three "vacuous" or "short" cells into attested ones.

**A THIRD PASS ON 2026-08-16 MOVED THE TWO THAT WERE HOLDING B-1** — the
[#734](https://github.com/klasolsson81/jobbliggaren/issues/734) registration-gate visit, which
folded in [#1343](https://github.com/klasolsson81/jobbliggaren/issues/1343)'s journal sanitation
because a master-key rotation is free only while `user_data_keys` is 0, and that visit was what
ended it. Order mattered in both directions: the vacuum ran **before** the rotation so its effect
could be measured against the live key, and the rotation ran **before** the first encrypted write
so §4's shortcut was still available. The states now:

- **Closed outright — 21 and 25.** Property, instrument and measurement agree. 21 was
  **re-measured** against the rotated generation, because a row about the retired key says
  nothing about the one injected after it.
- **22 is now a clean tick, as of 2026-08-16.** ~~Its Property was measured FALSE~~ — its own
  instrument set had written the key into the persistent journal via `sudo`'s command logging.
  [#1343](https://github.com/klasolsson81/jobbliggaren/issues/1343) is **discharged**: the journal
  was vacuumed **6 → 0** while `local-v2` was still on the box (so the removal is measured rather
  than inferred), and the generation was then rotated to **`local-v3`**, which retires anything a
  vacuum could not reach. All three instruments were re-run against the new generation, with the
  pattern file's non-emptiness and a positive control both checked first. Only the **first** of
  those is the fail-open mode the Instrument column names; the positive control is new, and the
  column still does not prescribe it.
- **27 is still operator-attested, not measured.** The identity binds to the master
  key alone, so it says nothing about the peppers, and "carry-forward was impossible by
  construction" was **withdrawn**: tmpfs rules out surviving *files*, not an operator re-entering
  retired values from escrow. ⚠ **The 2026-08-16 rotation did not re-open it and did not advance
  it either:** only the master key was replaced, because `jobbliggaren-inject-secrets.sh` skips
  files that already exist, so the three peppers on the box are **unchanged** from the `local-v2`
  generation. The escrow written for `local-v3` therefore carries three values forward by design —
  the opposite of the `0 of 4` this row measured for the previous rotation, and a difference to
  read before reusing that number.
- **Measured outright — 24, as of 2026-08-16.** ~~The crash being the *designed* refusal is
  inferred from correlation~~ — api's own log now carries the refusal by name
  (`InvalidOperationException` naming the absent master-key file and the remedy), obtained with a
  targeted stop-rename-start rather than a reboot, which had become the more expensive instrument
  once the box held an encrypted field. **`139` remains SIGSEGV and is now filed as a defect in its
  own right** ([#1355](https://github.com/klasolsson81/jobbliggaren/issues/1355)) — the row itself
  predicted that consequence if it proved reproducible, and it did.
- **Both halves measured — 23, with one property still owed**, as of 2026-08-16. ~~Second half
  needs data this box has none of~~ — the [#734](https://github.com/klasolsson81/jobbliggaren/issues/734)
  visit created the first accounts, a cover letter was written and read back through the app,
  `user_data_keys` went **0 → 1** under `cmk_key_id` `local-v3`, and the stored column was
  confirmed to hold no plaintext. That last check is what separates the measurement from an echo
  of the request. ⚠ **It is NOT the fresh-DEK re-wrap case the Instrument column names** — that
  needs a field written under generation N and read under N+1, and here nothing was re-wrapped
  (`user_data_keys` was 0 at the rotation) and the letter post-dates `local-v3`. Owed until the
  next rotation over a non-empty table.
- **Gate re-done twice — 26.** It expired at the 2026-08-12 injection and again at this rotation,
  by its own terms both times. The cell records the second re-doing and the escrow's structure.
- **Measured, with one half owed — 32b**, in its own section below: the gate fires and clears,
  but the `find` repair that replaced the glob has never run on the box.

~~**BOTH ROWS THAT HELD B-1 MOVED ON 2026-08-16 — AND B-1 IS NOT THEREBY CLOSED.**~~ **Superseded
the same day: B-1 IS closed — see the ✅ paragraph below, which is the current statement.** The
three paragraphs that follow are kept as the reasoning that led there and are struck where they
have gone false; read them as history, not as status. Its predicate is
§5's closing notes: B-1 is discharged when rows **21–25** carry measurements. Read that predicate
carefully, because **"carries a measurement" is satisfied by a NEGATIVE one and the gate is not** —
which is precisely why 22 held it while carrying one. That is resolved: 22's Property is now
measured **true** ([#1343](https://github.com/klasolsson81/jobbliggaren/issues/1343) discharged),
and 23 carries **both** halves. So 21, 22, 23 and 25 all stand.

~~**What remains is 24**~~ — **settled 2026-08-16.** Its Property is *"reboot survival is the
DESIGNED failure"*. Self-heal and the detector were measured at the drill; ~~that the crash-loop is
the designed refusal rather than an unrelated fault is inferred from correlation~~ — api's own log
now names the refusal, so it is measured. ~~The row owes one line at the next reboot to settle
it~~; that line was taken without a reboot. What survives from this paragraph is its last clause:
`139` **is** reproducible, and is filed as a defect in its own right
([#1355](https://github.com/klasolsson81/jobbliggaren/issues/1355)).

⚠ **THE PREDICATE STOPPED HOLDING THE GATE BEFORE THE GATE CLOSED, AND THAT ORDER IS WORTH
KEEPING.** *"Rows 21–25 carry measurements"* became **literally satisfied by all five** while the
objection to 24 was still live — because that objection was about the measurement's
**interpretation**, which the predicate does not reach. For a few hours the gate was held by
judgement alone rather than by anything readable off the text. ~~It no longer does.~~ That window
is what the ✅ paragraph below closed, by settling the interpretation rather than by re-reading the
predicate.

✅ **ROW 24'S INFERENCE WAS SETTLED 2026-08-16, AND KLAS CLOSED B-1 THE SAME DAY.** The imperative
this section carried — *"do not close B-1 until row 24's inference is settled or Klas accepts it"*,
itself replacing the older *"do not close B-1 on row 23 alone"* — is **discharged on its first
clause**: api's own log names the refusal, so nothing rests on correlation any more.

**All five of rows 21–25 now carry measurements, and the Properties hold.** B-1 is **CLOSED**
(Klas, 2026-08-16).

⛔ **CLOSING B-1 DISCHARGES B-1. IT DOES NOT RELEASE THE CORPUS, AND IT DOES NOT AUTHORISE
`JobTech__IngestEnabled=true`.**

**The gate that bites at the corpus load is Art. 28, and it is not one condition but a SET.**
⚠ **The count and the membership live at the home, not here** — this outline once carried "six" while
the home's own list was a different six (it counts `ACME_EMAIL`; this one counted the sign-off
separately). Two enumerations agreeing on a total by coincidence is worse than one, so the number is
gone from here per `release-checklist.md`'s own ETT HEM PER TAL rule.
`release-checklist.md`'s corpus gate is the home — read it there, it is not restated here — and it
names every leg with its adjudicator. ⚠ **Discharging its legs is not release, and neither is
discharging everything else.** What stands in front of `JobTech__IngestEnabled=true` is **Klas's
explicit written GO** — a decision, not a derivable state, whose home is that file's §2.6
**point 3.5**. #1201 and #1199 are context for an informed GO, **not a condition set that can be
exhausted**: enumerating them here as the things "still standing in front" is precisely the
state-shaped form that failed open four times on 2026-08-16. In outline, so a reader knows what they opened: **a signed data-processing
agreement with netcup**, which ⚠ **does NOT apply automatically** (measured first-hand
2026-08-09 — it is the exception among this stack's processors, so never generalise from Scaleway's
or the AWS era's); the generator's *"circle of affected persons"* naming **recruiter contact
persons**, since they are Art. 14 non-users and a narrower declaration makes the contract narrower
than the processing; the annex's **sub-processor list read before the load**, because netcup
publishes none and the annex is the only measurement of that chain; updated ROPA entries; the
`recruiterNotice` re-examined as the Art. 14 notice for the population the load creates; and a
**security-auditor sign-off — given 2026-08-16 (SIGNED), covering the ROPA leg and closing the
`recruiterNotice` leg**. ✅ **`ACME_EMAIL` is confirmed too** — `klasolsson81@gmail.com`, read off
the box by Klas 2026-08-16; it is the controller's own address, so no processor row is owed. ⚠ **Do
not re-derive that from this file:** the value cannot be measured from the repo, so a sweep finds
only an empty placeholder in `deploy/.env.example` and concludes wrongly. The record lives in
`release-checklist.md`'s point 3 leg list with its adjudicator and date. **This sentence claimed
the opposite until 2026-08-17, and it was made false by the very commit that created the record.**

Two further gates are open beside it: **#1199** and **#1201**, whose detection mechanism is
installed but whose **heartbeat is not** — it needs a Healthchecks check that is Klas's to create,
and that issue's AC 4 does not close before it exists.

`appsettings.Production.json` **said**, until the sentence was removed on 2026-08-16, that the flip
*"belongs to the same change that closes B-1"*. It named **which change would carry the flip**
while B-1 was the live gate; it never meant that discharging B-1 permits it, and once B-1 closed
it could only be read the wrong way — so it was deleted at its source rather than glossed here.
This paragraph keeps the quotation as history because the misreading is the thing worth
remembering, not the sentence. An earlier draft of
this paragraph read it the second way and wrote *"and therefore `JobTech__IngestEnabled=true` …
and nothing else"*, which inverted the only control this document provides over 51 347 recruiter
contact records. Corrected 2026-08-16; recorded because the failure was to turn a gate's discharge
into a licence, and this paragraph is where a reader would have believed it.

⚠ **Read what B-1 did NOT gate, because the temptation is to bundle it.** `company_register` has
**no** encrypted column and, per ADR 0091, holds registered legal entities' business data rather
than personal data — sole traders are excluded twice. B-1 never gated it in either direction, and
closing B-1 does not authorise anything there. Its own path is decided separately
(`senior-cto-advisor`, 2026-08-16: one-time load, no sync on the box).

**This paragraph is no longer an enforcement and should not be read as one.** It is the record of a
gate that closed and of what closing it did and did not permit. **§5's closing notes carry the same
correction and name this paragraph in turn; if the two ever disagree again, that disagreement is
itself the defect — and it has already happened once, in the direction of updating this paragraph
and leaving §5 stale.** (The heading spans 21–27 because 26 and
27 are the gate's *subject* while 21–25 are what discharge it — two ranges answering different
questions, not a typo.)

⚠ **THIS PARAGRAPH USED TO SAY "greps with `-F "$K"`, so the value transits operator-shell RAM
only and never scrollback". IT WAS MEASURED FALSE 2026-08-15 and the commands below are changed
accordingly.** `sudo` writes every command it runs — arguments included — to the journal, so a
key passed as an argument to a **`sudo`'d** grep is published to persistent disk by the act of
checking. The rule is therefore: **the key's VALUE may reach the argv of an unprivileged tool
only; a privileged tool receives its PATH.** In practice that is `grep -F -f <the tmpfs file>`,
which reads the pattern from the file. Row 21's commands are unaffected and are deliberately not
swept — `sudo cat` and `sudo docker inspect` never carry the key, and its `grep -cF "$K"` runs
unprivileged, so nothing logs it. **`unset K` when the check is done**: row 21 is now the only
instrument that still captures the value, and the variable outlives the check otherwise. Verified on the box: the corrected forms return the same
answers and add **zero new journal entries carrying the key**. They are still `sudo`
commands, so `sudo` still records each invocation — with the **path** as its argument, which
is the whole of the change. Measured: one new entry naming the path, zero matching the value.
Procedure and rationale:
[`master-key-ops.md`](master-key-ops.md).

| # | Property | Instrument | Measured | Date |
|---|---|---|---|---|
| 21 | `docker inspect` returns the key on **no** container, including exited ones | `K=$(sudo cat /run/jobbliggaren/secrets/FieldEncryption__LocalMasterKeyBase64)` then `sudo docker inspect $(sudo docker ps -aq) \| grep -cF "$K"` — expect `0`. `ps -aq`, **not** `ps -q`: the measured 2026-08-05 leak was state surviving container *exit*, so an inspect over running containers only would re-measure the wrong set. Structural half: `sudo docker inspect -f '{{.Name}}: {{range .Config.Env}}{{println .}}{{end}}' $(sudo docker ps -aq) \| grep -i -e MasterKey -e Pepper \| grep -vc '_FILE=/run/app-secrets/'` — expect `0`. Its positive control, so the zero cannot be a pipeline that matched nothing: the same pipeline with `grep -c '_FILE=/run/app-secrets/'` in place of `grep -vc` — expect **not 0** | **Both halves zero.** `docker inspect $(sudo docker ps -aq) \| grep -cF "$K"` over every container, running plus the exited `migrate` → **0**. Structural half: the count of `MasterKey`/`Pepper` env lines that are *not* a `_FILE=/run/app-secrets/…` **path** is **0** — api and worker each carry five path lines and no value. The key was captured into the box's own root shell and `unset` there; it reached no scrollback and no operator machine. ✅ **RE-MEASURED against the `local-v2` generation later the same day**, because a row about *this* key says nothing about a key injected after it: both halves are **0** again — the new master key appears on no container including the exited `migrate`, and the count of `MasterKey`/`Pepper` env lines that are not a `_FILE=/run/app-secrets/…` path is 0. Same capture discipline, same `unset`. ✅ **RE-MEASURED A THIRD TIME 2026-08-16 against `local-v3`** — the same sweep over every container including the exited `migrate` → **0**. That run is also transcribed inside row 22's cell, which is where a reader looking for "the rotated generation" will otherwise land on a moved referent: as of today that phrase means `local-v3`, not the `local-v2` this cell was first written against ✅ **POSITIVE CONTROL 2026-10-06: 10** — five `_FILE=/run/app-secrets/` path lines each on api and worker, with the structural half reading 0 in the same pass (counts only) | 2026-10-06 (positive control and structural half); 2026-08-16 (re-measured against `local-v3`; the 2026-08-15 measurement against `local-v2` is the historical one this cell describes) |
| 22 | No plaintext copy on persistent disk | `KF=/run/jobbliggaren/secrets/FieldEncryption__LocalMasterKeyBase64` then `sudo grep -rIlF -f "$KF" /opt /etc /root /home /var/lib/jobbliggaren /var/lib/docker/containers` — expect no output. **Confirm the pattern file is non-empty first — `sudo test -s "$KF"`** — because this form trades a loud failure for a quiet one: `grep -F ""` matched everything, while `grep -f` on a zero-byte file matches nothing and reads here as a clean pass. A missing file is still loud (exit 2); only the empty one is silent. **`-f "$KF"`, never `-F "$K"`:** under `sudo` the value would be logged to the journal by sudo itself, which is this row's own Property violated by its own instrument (measured 2026-08-15). `grep -c '^FIELD_ENCRYPTION_MASTER_KEY=' /opt/jobbliggaren/deploy/.env` — expect `0`, line **deleted** and not blanked. `sudo sh -c 'journalctl --no-pager \| grep -cF -f /run/jobbliggaren/secrets/FieldEncryption__LocalMasterKeyBase64'` — expect `0`. ⚠ **RUN THE JOURNAL SWEEP FOR ALL FOUR SECRETS, NOT ONLY THE MASTER KEY.** This Property is unqualified, and the three peppers — `AuditPseudonymization__PepperBase64`, `CompanyWatchPseudonymization__PepperBase64`, `CvReviewFingerprintPseudonymization__PepperBase64` — are **not** covered by the master key's sweep. They are also the weaker case: a rotation replaces only the master key (the injection script skips files that already exist), so a pepper reaching the journal is live and un-retired, with no second remedy behind the vacuum. The 2026-08-16 pass narrowed to the master key silently before this line existed. ⚠ **And run a POSITIVE CONTROL before believing any zero** — the same pipeline against a string known to be present (`grep -cF pam_unix`), non-zero. The empty-pattern-file trap above is one fail-open mode; a dead pipe is the other, and it is invisible without this. **Not `journalctl --grep "$K"`**, which has no `-f` and would put the value in a `sudo`'d argv — the exact form that contaminated this row; the whole pipeline runs privileged instead, because the operator cannot read the 0400 file. **Named scope limits:** `/var/lib/docker/overlay2` is excluded (a box-generated key cannot be in an image layer — `.dockerignore:35-49`); and freed SSD blocks that once held the old `.env` line are unreachable by any grep, **which is why the cutover rotates the key rather than relocating it** — rotation makes those remnants worthless | **All three instruments zero — the Property holds. The row's RATIONALE does not, and the generation is decidable rather than unknowable.** `sudo grep -rIlF "$K" /opt /etc /root /home /var/lib/jobbliggaren /var/lib/docker/containers` → **0 files**. `grep -c '^FIELD_ENCRYPTION_MASTER_KEY=' deploy/.env` → **0**, deleted and not blanked. Name sweep for `MASTER\|PEPPER\|KEY` over the box's `.env`: the only hit is `POSTGRES_MASTER_PASSWORD`, so none of the four has a residual home there — note this diverges from `.env.example`, which also carries `SEQ_INGEST_API_KEY`; the box has no such line (`grep -c` → 0), consistent with Seq not yet being wired as a sink. `sudo journalctl --grep "$K"` → **empty**. ⚠ **The two commands in this paragraph are a RECORD OF WHAT WAS RUN and are no longer the prescribed forms — the Instrument column above is.** Both passed the key in a `sudo`'d argv, which is the contamination this row later measured, so do not copy them. **And that makes this `empty` a result to distrust rather than a clean measurement:** the same form returned hits when re-run in the evening, all of them `sudo`'s own records, so either this morning's invocation had not yet had its journald entry committed when it queried, or a durable entry was missed. Which of the two is **not measured** — the retired key is no longer on the box to re-test with. ⚠ **The rationale above turns on a ROTATION, and the evidence points AGAINST one having happened.** `FieldEncryption__LocalMasterKeyId` = **`local-v1`** (2026-08-15) — and `local-v1` is `jobbliggaren-inject-secrets.sh`'s own `DEFAULT_KEY_ID:94`. That is the discriminator this repo defines for the question (`deploy/docker-compose.yml`'s `x-app-secrets` block calls the identity "not a secret … the re-wrap operation's idempotency marker" — named by anchor, because a bare line number into a file is the self-invalidating pointer #1338 measured), and it is one `cat` away, not a comparison against the deleted `.env` lines. It is **evidence, not proof**: the identity is operator-asserted at the prompt, so an operator could have accepted the default while injecting fresh bytes. **Forward obligation, and it is the point of the rationale:** if the generation was never rotated, the freed SSD blocks that held the old `.env` line still hold live key material, and `master-key-ops.md` §4's first rotation is free only while `user_data_keys` = 0. Rotate before the first real user and before the recruiter corpus lands (§5's closing notes gate that corpus on B-1). ✅ **THE FORWARD OBLIGATION WAS DISCHARGED THE SAME DAY, and the rationale is no longer short.** Klas rotated at the row-24 reboot: four freshly generated values injected under `JBL_MASTER_KEY_ID=local-v2`, and `FieldEncryption__LocalMasterKeyId` now reads **`local-v2`** — a value the script's `DEFAULT_KEY_ID` cannot produce, which is exactly the discriminator `local-v1` failed to be. The freed `.env` blocks therefore hold a **retired** generation, which is what this row wanted and could not previously say. **Read the reach precisely:** the identity is still operator-asserted, so `local-v2` establishes that the operator declared a new generation and not that the bytes differ — but the bytes were generated in front of the injection from `RandomNumberGenerator`, escrowed, and are not the values `.env` held. Free at the time it was done: `user_data_keys` **0**, so §4 step 5's re-wrap was skipped by the runbook's own instruction rather than omitted. **RE-MEASURED against the rotated generation, because the instruments above ran against the retired one and a row about that key says nothing about this one** (the principle row 21 states and applies): instrument 1 → **no output** across `/opt /etc /root /home /var/lib/jobbliggaren /var/lib/docker/containers`, and the same sweep repeated for each of the three peppers → **0** files each; instrument 2 → **0**. ⚠ **INSTRUMENT 3 RETURNED A HIT, AND THE INSTRUMENT ITSELF PUT IT THERE.** `sudo journalctl --grep "$K"` passes the key as an argument to a `sudo`'d command, and **`sudo` logs every command it runs, arguments included, to the journal**. Three entries matched, `SYSLOG_IDENTIFIER=sudo` on every one — the audit records of the check's own invocations. Instrument 1 has the same defect for the same reason; it reported cleanly only because it greps files, not the journal, while still writing the key there on its way past. **So this row's Property is FALSE on this box right now, and its own instrument set is what falsified it:** `/var/log/journal` exists and `Storage=auto`, so the journal is persistent disk. The instruments are corrected above to `grep -F -f <the tmpfs file>`, which never puts the value in argv — verified, 0 hits. **The existing journal entries are not cleaned by this PR**: journald cannot delete individual records, so the options are a vacuum that discards journal history or a further rotation that retires the exposed generation, and both are Klas's ([#1343](https://github.com/klasolsson81/jobbliggaren/issues/1343)). ✅ **#1343 IS DISCHARGED AND THIS PROPERTY IS MEASURED TRUE, 2026-08-16.** Klas took **both** remedies rather than choosing between them. **The vacuum ran FIRST, and the order was the point:** while `local-v2` was still on the box its removal could be *measured* with this row's own instrument, whereas rotating first would have left only the inference "the journal looks empty now" — the value would no longer exist to grep for. `sudo journalctl --rotate` then `sudo journalctl --vacuum-time=1s`, with `sudo sh -c 'journalctl --no-pager \| grep -cF -f <the tmpfs file>'` reading **6 → 0** across it; and the oldest readable entry moved from 2026-08-04 to the same day. **Two size figures, two instruments, and they do not subtract** — `--vacuum-time`'s own report says **45.7 MB freed**, while `--disk-usage` read **51.2 MB before and 16 MB after**, because the second measures a journal that already contains a freshly created active file. Neither is wrong; comparing them is. **Two fail-open modes were closed before the zero was believed, and only ONE of them is the trap this row's Instrument column names.** (1) The column's own: an empty pattern file, which makes `grep -f` match nothing and read as a clean pass — checked with `sudo test -s` (a bare exit status; the **44 bytes** is `sudo stat -c %s`, a second command, because `test -s` prints nothing and cannot report a size). Base64 of 32 is exactly 44 with no trailing newline, so no empty second pattern could match every line. (2) **New here, and the stronger of the two:** the identical pipeline run against a string known to be present (`grep -cF pam_unix` → **23**), which is what separates a zero from a dead pipe. The column does not prescribe that control; it should. **Then the rotation:** `local-v2` → **`local-v3`**, injected under `JBL_MASTER_KEY_ID` with api and worker stopped and `user_data_keys` re-measured **0** at that moment. **§4 step 5 was skipped by the runbook's own instruction** (*"Skip entirely when `user_data_keys` is empty"*); **step 3 was skipped by operator inference** — it is written unconditionally (*"PRESERVE THE RETIRING KEY FIRST"*) and carries no skip clause. Safe with nothing wrapped under the retiring key, but it was a judgement, and an earlier draft of this cell widened a true claim about step 5 into a false one about both. **Steps 1 and 10 were both performed and are named here because omitting either is silent:** `jobbliggaren-reconcile.timer` was stopped before the rotation (a `*:47` tick would otherwise start api and worker mid-injection) and re-armed after, verified `active` **and** `enabled` — `start` on a never-enabled timer leaves it disabled and it dies at the next reboot, on the box's only alarm surface. **All three instruments re-run against `local-v3`**, because a row about the retired key says nothing about the one injected after it: disk sweep → **no output**; `grep -c '^FIELD_ENCRYPTION_MASTER_KEY=' deploy/.env` → **0**; journal → **0** with the positive control at 91. Row 21's instrument re-run over every container including exited → **0**. A survivor in freed SSD blocks therefore holds a generation that is now retired twice over. ⚠ **THE PEPPERS NEEDED THEIR OWN JOURNAL MEASUREMENT AND NEARLY DID NOT GET ONE.** The `local-v2` pass swept instrument 1 across all four values; the first `local-v3` pass narrowed silently back to the master key while still stamping this row's Property — which is unqualified and covers all four. The asymmetry is material rather than pedantic: the master key has defence in depth here, **vacuum and rotation**, while the peppers have **only the vacuum**, because `jobbliggaren-inject-secrets.sh` skips files that already exist and the rotation left all three untouched. Anything of theirs surviving in the journal would therefore be live and un-retired. **Measured 2026-08-16 rather than narrowed:** each pepper file confirmed non-empty (44 bytes each), each with its own positive control on the identical pipeline (`grep -cF pam_unix` → 534 / 543 / 552, growing because the checks add their own `sudo` records), and each → **0**. The Property holds for all four. ⚠ **What the vacuum cost, recorded so the next reader does not read it as a defect:** it collapsed the journal history ADR 0126 **Decision 4** deliberately widened (`SystemKeepFree=2G`), and that ADR's **"What this decision does NOT do"** names journal erasure among the actions its detection cannot see. (That ADR has no numbered sections; `Decision N` is the repo's own citation form for it.) Two things make it the right trade anyway — the erased window is what held the master key, and the journal carries sshd source addresses, so shortening it is an Art. 5(1)(e) gain. **The control that would have made it a Blocker holds:** the GDPR audit trail lives in the database and not the journal (`AuditBehavior` writes in the same transaction), so Art. 5(2)'s evidence was untouched | 2026-08-16 (**#1343 discharged** — journal vacuumed 6 → 0 against the live key, then rotated to `local-v3`; all three instruments re-measured against the new generation, **and the journal instrument additionally run against each of the three un-rotated peppers → 0**) |
| 23 | The app boots and decrypts from the file-sourced key | `docker inspect -f '{{.State.Health.Status}}' jobbliggaren-api` → `healthy`. This **is** key evidence rather than a liveness check: an unreadable or invalid key is a boot failure — by **three** gates, not one, and this cell named only the last of them until 2026-08-16: an **absent or unreadable** file is refused during *configuration building* (`EnvFileSecretsConfigurationProvider`, before DI exists), an **invalid** one by `FieldEncryptionOptionsValidator` under `.ValidateOnStart()`, and the `LocalDataKeyProvider` constructor is a documented **re-guard behind** that validator rather than the thing that fires in a hosted boot. A fourth case is deliberately *not* the configuration provider's: an **empty or whitespace** file passes it, because the options validator owns the "missing secret" verdict and the provider declines to duplicate it, so a healthy api has parsed and validated the file. Then read one encrypted field through the app (any page showing CV or profile data) — the DEK-level check alone cannot catch a re-wrap that generated a fresh DEK | **First half measured, second half BLOCKED on the absence of data rather than deferred by choice.** `docker inspect -f '{{.State.Health.Status}}' jobbliggaren-api` → **`healthy`** on 2026-08-15, ⚠ **superseded the same evening — the continuity this cell relied on was broken deliberately, and the replacement is stronger.** Row 24's reboot took api down to a crash-loop and a fresh injection brought it back to `healthy` under the rotated `local-v2` key. A container that *survives a cold boot and parses a key it has never seen before* evidences this row's first half better than one that had merely kept running, so read the measurement as **2026-08-15 post-reboot** rather than as uptime. Original wording, now historical: having run continuously since its 2026-08-13 start with the `_FILE` seam live and `.env` holding none of the four (regenerate the span with `docker inspect -f '{{.State.StartedAt}} {{.State.Health.Status}}' jobbliggaren-api` rather than reading an uptime written here, which decays) — which is the row's own argument that a healthy api has parsed and validated a file-sourced key, since an unreadable or invalid key is a boot failure — by **three** gates, not one, and this cell named only the last of them until 2026-08-16: an **absent or unreadable** file is refused during *configuration building* (`EnvFileSecretsConfigurationProvider`, before DI exists), an **invalid** one by `FieldEncryptionOptionsValidator` under `.ValidateOnStart()`, and the `LocalDataKeyProvider` constructor is a documented **re-guard behind** that validator rather than the thing that fires in a hosted boot. A fourth case is deliberately *not* the configuration provider's: an **empty or whitespace** file passes it, because the options validator owns the "missing secret" verdict and the provider declines to duplicate it. Worker likewise up on the same mount. **The second half cannot be run today:** it requires reading an encrypted field through the app, and `identity.AspNetUsers` = 0, `job_seekers` = 0, `user_data_keys` = 0 — there is no CV or profile data on this box to read, so the re-wrap-with-a-fresh-DEK case this half exists to catch has no subject. It resolves on the same trigger as rows 2b and 19: a real user. **And it is NOT locked behind B-1** — the trigger is the first registered test user, not the recruiter corpus that §5's closing notes gate on B-1, so there is no deadlock here even though B-1 and this row both wait on data. Do not tick this row on the health status alone. ✅ **SECOND HALF MEASURED 2026-08-16**, at the [#734](https://github.com/klasolsson81/jobbliggaren/issues/734) registration-gate visit that created the box's first accounts — the trigger this cell itself named. Written through the app: `POST /api/v1/applications/` carrying a `coverLetter`, which is the field `EncryptedFieldRegistry` lists; a profile field would have measured nothing, because `JobSeeker` has no encrypted column at all → **`HTTP 201`**, id `32c7079b-…` (truncated deliberately: a full object id is the hard half of an IDOR probe and the row's evidence does not need it — the same convention #1349 uses for its user id). Read back in a **separate** request: `GET /api/v1/applications/32c7079b-…` → **`HTTP 200`**, the letter byte-identical with `åäö ÅÄÖ –` intact, so UTF-8 survived the round trip as well. `user_data_keys` **0 → 1**, `cmk_key_id` = **`local-v3`** — the generation rotated earlier in the same visit. ⚠ **That performs `master-key-ops.md` §4 step 7 literally and does NOT discharge it substantively, and an earlier draft of this cell claimed it did.** Step 7 is the box half of the re-wrap gate ADR 0049 §5 names — its CI half is `Rewrap_FieldCiphertextStillDecrypts`, and §4's drill states the purpose outright: *"a bug that generated a fresh DEK instead of re-wrapping the existing one passes every DEK-level assertion and destroys all field data."* Same premise as below, same conclusion: **no re-wrap ran here at all**. So step 7 stands owed alongside the re-wrap case, on the same trigger. ⚠ **The control that makes this more than an echo:** the API could have handed back what it was given without encrypting anything, so the stored column was read directly — `select cover_letter like '%Rad 23-verifiering%'` → **false**, and length **251**, which is structurally right rather than merely large: the wire format is `"v1:" + base64(nonce(12) ‖ ct ‖ tag(16))`, so 251 = 3 + 248 and 248 is a legal base64 length. **The structural check is the load-bearing one; do not compare 251 against a character count** — the letter carries `åäö ÅÄÖ –`, so its character and byte lengths differ and the naive comparison misleads. ⚠ **WHAT THIS DOES *NOT* ESTABLISH, and an earlier draft of this cell claimed it did.** The Instrument column names the case as *"a re-wrap that generated a fresh DEK"*. Catching **that** needs a field encrypted under generation N and read under N+1. Neither held here: `user_data_keys` was **0** at the rotation, so §4 step 5 was skipped and **no re-wrap ran at all**, and the letter was written **after** `local-v3` was already in force. Write and read therefore sit under **one** DEK, created at the write. What is established — and it is real — is that encrypt-on-write and decrypt-on-read work end to end under the live generation, and that the column holds ciphertext rather than the input. **The re-wrap case remains owed** until a field written under generation N is read back under N+1, which the next rotation with a non-empty `user_data_keys` will finally make testable. **Named limit:** the calls ran against `http://api:8080` from inside the project network (curl in the caddy container), so this evidences the API half of the path and not Next's rendering of it. The browser half was walked at the same visit and is **operator-attested, not measured** — no instrument, no artefact, recorded here as the weaker thing it is | 2026-08-16 (both halves; **second half evidences encrypt/decrypt under the live key, NOT the fresh-DEK re-wrap case, which is still owed** — see the cell) |
| 24 | Reboot survival is the DESIGNED failure, and self-heal works | `sudo systemctl reboot`. Expect: api `restarting` (crash-loop, fail-closed — no fallback key), `jobbliggaren-secrets-present.service` in `systemctl --failed` within ~2 min naming the missing files. **This row measures two properties and since #1329 BOTH are measurable in one visit.** The detector half presupposes the timer is ENABLED, and that used to be conditional on #197's `Backup__RcloneConfigBase64` being injectable — one `--check` answered for both sets, so an absent backup credential held the crypto alarm down. It no longer does: `--check` reads the crypto set alone and `master-key-ops.md` §2 enables the timer in the same visit as the install, so **do not defer this row on a box that is merely waiting for the rclone config.** And read the right instrument: what proves the detector fired is `jobbliggaren-secrets-present.service` **appearing in** `systemctl --failed`, not the list being non-empty. If it is absent from that list, that is now a real negative and not a deferral — check `systemctl is-enabled jobbliggaren-secrets-present.timer` before concluding either way, and do not tick on the silence. Then inject and expect api `healthy` within one restart-backoff interval **with no `compose up` and no reconcile run**. Closes two unmeasured premises at once: the crash-loop-then-self-heal behaviour, and that the absence detector actually fires | **DRILL RUN — the first time this row has carried a measurement at all.** Reboot issued 21:04, box back at boot stamp `2026-08-15 21:04:16`, verified by `uptime -s` changing rather than by a reconnect. **Failure on absence:** `/run/jobbliggaren/secrets` **0 files** (`/run` is `tmpfs`, measured with `findmnt`, so the wipe is the filesystem's property and not an assumption); `jobbliggaren-api` and `jobbliggaren-worker` both `Restarting (139)`, api `unhealthy`, 16 restarts, while postgres, redis, web, caddy and seq came up normally. ⚠ **That the crash-loop is the DESIGNED refusal is an inference here, not a measurement, and the Property says "designed".** `139` is `128+11`, i.e. **SIGSEGV** — which is not the shape of a managed `ValidateOnStart` abort in `LocalDataKeyProvider`, and not the `137` an OOM against `mem_limit` would give. What is established is the *correlation*: only the two secret-consuming services fell, and both returned to `healthy` on injection with nothing else changed. What is missing is api's own log line naming the absent master key, and **it can no longer be recovered** — reconcile recreated the container after the injection (`RestartCount 0`, fresh `StartedAt`), so the crash-loop output is gone. **Owed next reboot, one line:** `docker logs jobbliggaren-api 2>&1 \| tail -5` during the loop. **If `139` proves reproducible it is a defect in its own right** — fail-closed should be a refusal, not a segfault — and this row is where that was first noticed. **Detector:** `jobbliggaren-secrets-present.service` entered `failed` at **21:06:28**, i.e. `OnBootSec=2min` after boot, and named all five files individually. It also emitted `WRONG MODE: … is 700, expected 710`, an unpredicted state its own message anticipates verbatim (*"After a reboot this is expected"*) — the directory is recreated `700` at boot and the injection sets `0710`. **Self-heal:** after Klas's injection api and worker returned to `healthy` with **no operator action beyond the injection**, and the detector cleared on re-run (exit 0). The alarm surface was therefore observed firing AND clearing in the same visit, unstaged: `heartbeat: FAILING — failed-units=1:jobbliggaren-secrets-present.service`, then `heartbeat: all predicates hold`. All three timers were `enabled` **and** `active` after the reboot, which is the `enable`-not-`start` distinction proving itself across a boot ✅ **THE OWED LINE WAS TAKEN 2026-08-16, AND THE INFERENCE IS NOW A MEASUREMENT.** The cell asked for `docker logs jobbliggaren-api \| tail -5` during the loop; it was obtained without a reboot, which had become the more expensive instrument once `user_data_keys` was no longer 0. Targeted equivalent: `docker stop`, the master-key file **renamed aside on the same tmpfs** (never deleted — the bytes stay recoverable throughout, and the escrow is the fallback), `docker start`, read, restore. `status=restarting exitcode=139 restarts=7`, and api's own log carries a purpose-written refusal naming the file and the remedy: `System.InvalidOperationException: Secret file for 'FieldEncryption__LocalMasterKeyBase64_FILE' could not be read: '/run/app-secrets/…' (FileNotFoundException). The value is a file path, not a secret; check that the file exists and is readable by the process user.` **So the crash-loop IS the designed refusal, and this row's Property is measured rather than correlated.** Restoration verified end to end: key back at 44 bytes `1654:1654 400`, api `healthy` with `restarts=0`, the reconcile timer **stopped before the operation** (a `*:47` tick runs `compose up` and would have raced it — the same step 1 row 22's rotation cell names) and re-armed after, verified `active` **and** `enabled`, and — the check that matters now that the box holds an encrypted field — the row-23 cover letter still decrypts through the app with `åäö ÅÄÖ` intact. ⚠ **The refusal fires EARLIER than row 23's Instrument column says.** The stack is `EnvFileSecretsConfiguration.cs:205` ← `Program.cs:46`, i.e. in **configuration building**, before DI is composed and before `ValidateOnStart` exists to run. Row 23 named *"`ValidateOnStart` plus the `LocalDataKeyProvider` constructor"*; the conclusion survives — a healthy api has read and validated the key — but the mechanism is **three** gates, and **row 23 has been corrected in place** rather than from here, because a correction written beside an error instead of on it is the defect this session repeated four times. ⚠ **`139` is reproducible, and this row's own prediction therefore fires:** *"if `139` proves reproducible it is a defect in its own right."* Filed as [#1355](https://github.com/klasolsson81/jobbliggaren/issues/1355). An unhandled managed exception on Linux normally terminates via `abort()` → 134; **why this is SIGSEGV is NOT measured**, and the diagnosis is printed in full before the process dies, so it is an exit-code defect and not a lost-diagnosis one | **2026-08-16** (both properties measured — detector and self-heal 2026-08-15, the *designed*-refusal half settled by api's own log 2026-08-16; exit-code shape filed as #1355) |
| 25 | The hourly reconcile is unaffected | after the cutover, one `systemctl start jobbliggaren-reconcile.service` → `Result=success`, stamp written, and the journal shows no interpolation error. The key is no longer referenced by the compose file, so there is nothing left to interpolate and **no `:?` guard for it remains anywhere** (measured: two references repo-wide, both removed by #198) | **Measured on two real runs the same day, the second being the cutover's own apply.** Journal: `verified 5 image(s), skipped 3 upstream; applying`, then `injected secrets are readable by the incoming image (uid 1654, gid 1654)` (#1295's ownership gate passing against the live tmpfs), then `Container jobbliggaren-migrate Recreated` — the compose change landing on exactly the one service it touches — then `reconcile complete; stamped /var/lib/jobbliggaren/last-successful-reconcile` and `Deactivated successfully`. **Zero** lines matching `error\|warn\|interpolat\|variable is not set` across the window, which is this row's actual predicate. Note `skipped 3` and not the `skipped 2` row 20 recorded: `seq` has joined `postgres` and `redis` on the upstream allowlist | 2026-08-15 |
| 26 | **Escrow exists off-box for all four secrets — a GATE, not a report, and it RE-OPENS AT CUTOVER** | Klas confirms the four values are held off-box **in whatever form he has accepted** — the instrument is mechanism-independent deliberately, because ~~"in the password manager"~~ was a spec nobody was going to meet and a cell that contradicts its own instrument makes it impossible to tell a gate that was *met* from one that was *waived* (corrected 2026-08-12; there is no password manager and there will not be one for this) — and records the date here. **Do not cut over on an empty cell here, and re-open it at injection.** With no at-rest copy this is the only recovery path, and losing a value is as final as rotating it after rows exist: the master key takes every encrypted field, the company-watch pepper every org.nr token (its plaintext was destroyed in place), the CV-fingerprint pepper every Ignored/Resolved decision. (The audit pepper is the fourth and the exception: nothing reads back against it, so losing it costs only the ability to link erasure-audit records to one another across the gap.) ~~**Undecided as of 2026-08-09**~~ — **DECIDED by Klas 2026-08-12, and the cell records what was actually done rather than this row's own wording.** There is **no password manager**: the four values are held as two plaintext copies on Klas's own devices (his workstation, plus a phone copy — the directory is deliberately not named in a tracked file, for the reason `backup-restore.md` §1 gives). **The ground for accepting that form:** escrow's job here is *durability*, not confidentiality, and the workstation already holds `~/.ssh/jobbpilot_vps_ed25519` — root on the box, therefore the four values. **Read the reach precisely, because it changes at cutover and an earlier draft of this cell got it wrong in both directions.** *Today (measured 2026-08-12, `grep -c` → 4):* they are in `deploy/.env`, because the box still runs the pre-#198 compose. *After cutover:* row 22 expects that count to be **0** and the values live on `/run/jobbliggaren/secrets/` (tmpfs, `0400`), which root still reads — **but only while the box is running post-injection**, and not at all after a reboot before injection. So the key's reach is permanent today and **transient and conditional** afterwards, while the escrow copy is permanent and at rest either way. The "opens no exposure class" argument is therefore strongest now and weakest after cutover, which is a second reason this cell expires there. What does not weaken: two independent devices is real durability, and durability is what the no-at-rest-copy model actually needs. **`security-auditor` reported the condition as narrower than the risk** — it covers the phone's *storage* but not the transport that put the values there, not ordinary device backup, and not the workstation copy at all. **Klas declined to widen it, 2026-08-12 — an accepted risk recorded in ADR 0129, which is gitignored per §6.5; her finding is reproduced immediately above, so a checkout without the ADR loses nothing of it.** **AND THIS CELL EXPIRES AT CUTOVER:** what is escrowed today is the PRE-cutover generation, and §4's first rotation replaces the bytes — an escrow of a retired key is worse than none, because the holder believes they have it. Re-do this row at injection | Klas, off-box, two devices — **re-done at injection 2026-08-15, which is what this row's own "RE-OPENS AT CUTOVER" required.** Klas confirms the four values now on `/run/jobbliggaren/secrets` are the ones he holds off-box, same two devices, same accepted form (ADR 0129). The generation's **identity** is `local-v1` (`FieldEncryption__LocalMasterKeyId`, measured 2026-08-15) — recorded here because `master-key-ops.md` §3 requires escrow to hold the bytes **and** the identity, and an escrow that cannot name its generation is the failure this row exists to prevent. ⚠ **What this re-confirmation does NOT settle, and it is deliberately left open rather than resolved by inference:** it establishes that the escrowed copy MATCHES tmpfs, not that tmpfs differs from what `deploy/.env` held before #198. `local-v1` is the injection script's default, so the evidence leans toward "no rotation" — in which case row 27's Property is *false* rather than merely unproven, and this cell still holds a current escrow of a never-rotated generation. **Klas owns that question**; it is not a docs-layer call. ✅ **KLAS ANSWERED IT THE SAME DAY, AND THIS CELL IS RE-DONE AGAINST THE ROTATED GENERATION.** He rotated at the row-24 reboot rather than deferring: four fresh values generated on his workstation from `RandomNumberGenerator` (a CSPRNG — `Get-Random` was explicitly ruled out), escrowed **before** the reboot, then injected under `JBL_MASTER_KEY_ID=local-v2`. Same accepted form as 2026-08-12 — two devices, workstation plus phone, ADR 0129 — and the escrow file carries the **identity** alongside the bytes, as this cell already requires above. Its structure was verified before the reboot without reading any value back: five `key = value` lines, all four secrets valid base64 decoding to exactly 32 bytes, all four **distinct** (no duplicate paste), identity `local-v2`. ⚠ **The retired `local-v1` copy may now be destroyed — but NOT on row 27's `0 of 4`, and the distinction is the point.** That number closes link C (the two escrow files differ) and this copy hedges link B (that the box actually runs what was escrowed), which row 27 records as still operator-attested. Had the old values been re-entered at the rotation, it is the *v1* bytes running, and destroying this file would destroy the escrow of the live generation — precisely what link C cannot rule out. **What does carry the decision:** nothing is encrypted under any generation. `user_data_keys`, `resume_finding_statuses`, `company_watches`, `job_seekers` and `identity.AspNetUsers` were all measured **0** the same day (row 27), so losing either escrow costs no data today. On that ground the copy should go, since this row's own warning is that an escrow of a retired key is worse than none. ⚠ **Destroying it does cost the ability to re-run row 27's comparison** — the method is written down, the input is not. Accepted for the same reason: the retired generation protects nothing | **2026-08-15** (re-done at the rotation; four new values + identity `local-v2`, two devices; **re-opens again if a further rotation is chosen as remediation — re-escrow BEFORE destroying the outgoing generation**) |
| 27 | The peppers were replaced, not carried forward | **Re-measure AFTER `docker stop jobbliggaren-api jobbliggaren-worker`** (`master-key-ops.md` §4 step 2), never merely "before cutover": while the old stack runs the write path is open, and a single `company_watches` row landing between the measurement and the injection locks that pepper permanently without the rotation noticing. Stopping the containers first makes measurement and rotation atomic with respect to new rows. Then, with raw SQL inside the postgres container (not through EF — soft-delete filters hide rows): `resume_finding_statuses`, `company_watches`, `user_data_keys` all 0. Measured 2026-08-09: all three were 0, `audit_log` 13 (its pepper is rotatable regardless — see row 26's note). Confirm the new values landed with `jobbliggaren-inject-secrets.sh --check` plus `sudo find /run/jobbliggaren/secrets -maxdepth 1 -exec stat -c '%n %u:%g %a' {} +` — the files are 0400, so do not try to read them back. **Not a `sudo … /*` glob and not `%U:%G`, and both halves were measured broken 2026-08-15:** the glob is expanded by the operator's shell before `sudo` elevates and `0710` denies them the read, and the name form renders the container's uid/gid as UNKNOWN — `root:UNKNOWN` on the directory, `UNKNOWN:UNKNOWN` on the files — because they have no host `passwd`/`group` entry; the owner axis survives it, the group does not | **The three pepper-locked tables are empty, so the property holds — but VACUOUSLY, and this is not the atomic measurement the instrument specifies.** `resume_finding_statuses` **0**, `company_watches` **0**, `user_data_keys` **0**; `audit_log` **40 as measured 2026-08-15** (13 on 2026-08-09 — its pepper is rotatable regardless, row 26's note). That one grows, so read it as a dated observation and not a current value; regenerate with `docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc 'select count(*) from audit_log;'`. Upstream of all of it: `identity.AspNetUsers` **0** and `job_seekers` **0**, so no user exists that could write a pepper-locked row. ⚠ **`docker stop jobbliggaren-api jobbliggaren-worker` was NOT run.** Measurement and rotation were therefore not made atomic with respect to new rows — but that requirement guards a rotation being performed *in the same visit*, and the injection this cell measures against happened **2026-08-12**, three days earlier, so there was no window left for this session to close. **THIS ROW'S PROPERTY IS THE ONE THING NOT MEASURED, which is what separates it from row 22.** Row 22's Property ("no plaintext copy on persistent disk") *is* discharged by its three instruments and only its rationale is short. Here the Property is *"the peppers were replaced, not carried forward"*, and replacement is exactly what no instrument on this box establishes: `FieldEncryption__LocalMasterKeyId` = `local-v1`, the injection script's own default (row 22), which is evidence **against** a rotation rather than for one. **So read this row as vacuously safe, never as a tick:** nothing is locked to any pepper because no row exists to lock, and that stays true whether the values were replaced or carried forward. Confirmation half, both instruments: `--check` → `all secrets present in /run/jobbliggaren/secrets`, exit 0, zero `MISSING:` lines; `stat` → directory `0710 root:1654`, every one of the five files `0400 1654:1654`. ✅ **THE PROPERTY IS NOW OPERATOR-ATTESTED — a real advance on vacuous, and NOT the same thing as measured.** Klas replaced **all four** values at the row-24 reboot: freshly generated on his workstation from `RandomNumberGenerator`, escrowed, then injected under `JBL_MASTER_KEY_ID=local-v2`. Post-injection: `--check` exit 0 with zero `MISSING:`, identity **`local-v2`**, ownership triple `0:1654 710` on the directory and all five files `1654:1654 400`, and the pepper-locked tables re-measured **0** (`resume_finding_statuses`, `company_watches`, `user_data_keys`) with `identity.AspNetUsers` **0** and `job_seekers` **0** upstream. ⚠ **READ THE REACH EXACTLY, because two earlier drafts of this cell overstated it in different directions.** (1) **`local-v2` is a MASTER-KEY discriminator and says nothing about the peppers.** `jobbliggaren-inject-secrets.sh` writes the identity only inside `if ! has_usable_content "$master_key_file"`; the three peppers go through the `SECRET_KEYS` loop with **no identity marker of any kind**. There is no pepper discriminator on this box, not even a weak one. (2) **"Impossible by construction" was too strong and is withdrawn.** tmpfs closes one carry-forward path — that old *files* survived — and cannot close the other: an operator re-entering the retired values from escrow, which row 26 says is deliberately still available. What actually rules that out is Klas's generation of four fresh values, i.e. the same operator assertion the identity rests on. **What IS measured**: the four escrowed values are pairwise distinct and each decodes to 32 bytes (verified before the reboot without reading any back), and no old file survived. ✅ **RUN 2026-08-15, and it closes the ONE link of three that was previously unmeasured — not the whole chain.** Read the chain before the number, because an earlier draft of this cell wrote the number as if it discharged all three. (A) what the box held before the rotation ≡ the retired escrow file — **operator-attested**, row 26. (B) what the box holds now ≡ the rotated escrow file — **operator-attested**, row 26; injection is `read -rs` at a prompt and no instrument compares tmpfs against escrow. (C) the two escrow files are disjoint — **MEASURED, here.** So the ⚠ note above stands rather than being superseded by this one: what rules out a deliberate re-entry of the old values is still Klas's own account of generating four fresh ones. What is no longer possible is that they were replaced *by accident with the same bytes*, or that the escrow itself carried the old generation forward. The two escrow generations were compared offline on the workstation by SHA-256 of each value — no box touched, no value printed, only truncated digests compared: retired (2026-08-12, `local-v1`) **4 values, 4 distinct**; rotated (2026-08-15, `local-v2`) **4 values, 4 distinct**; **values carried forward: 0 of 4.** Every escrowed value differs, the peppers included. **Truncation cannot have manufactured that result**: a shortened digest can only produce false *matches*, never false non-matches, so "0 of 4" is stronger than its 12-hex-character prefixes suggest. `no box touched` is a security property of the instrument **and** its limit, and both halves are meant. ⚠ **The comparison instrument was itself wrong three times before it measured anything** — base64 padding contains `=` and defeated a `label = value` regex, a non-ASCII path did not survive the script's encoding, and worst, the reader returned its own "MISSING" string as *data*, so an unreadable file counted as one value and the comparison reported a clean 0-overlap against a set of one. It now aborts unless both files yield exactly 4. Recorded because a fail-open verifier is the defect class this whole section is about, and it appeared here in the instrument written to close it. Separately, the instrument's `docker stop jobbliggaren-api jobbliggaren-worker` was not run *as such* — the reboot stopped them, which is strictly stronger for atomicity | **2026-08-15** (escrow generations MEASURED disjoint, 0 of 4; escrow↔tmpfs still operator-attested at both ends — identity `local-v2`) |


### Rows 27b′–32 — the target's provisioning (27b′–27e′) and gate M-4 (28–32) (#197)

**Mixed on purpose, and the split is worth reading before the table.** **27b′–27f′ are properties of
the TARGET** (Scaleway, chosen 2026-12-01), measured against the live bucket: 27c′, 27d′ and 27e′
are measured; 27b′ and 27f′ are scheduled gates, 27f′ the versioning switch and its effect. **28–32 are the drill on the BOX**; 28, 28a, 29 and 30
are measured, 31 is written as a
checklist deliberately — `deploy/` gets no integration coverage from `ci`, so the box is where they
are decided.

Rows 28–31 close **gate M-4**. Row 32 is a gate and Klas's, inheriting row 26's wording. A row
without a date is a claim that cannot be told from one that has decayed.

| # | Property (gate) | Instrument | Measured | Date |
|---|---|---|---|---|
| 27b′ | **The target's lifecycle actually removes objects, measured as an EFFECT and not as a rule** | Scheduled gate, no pre-gate. **Due 2027-01-02** (32 days after the first upload on 2026-12-01; the rules are evaluated at midnight). **Reader: Klas**, in the console with the owner's access and **versions shown** — the box's key cannot list `main/`. Expect the current `main/` listing to show nothing older than 30 days: the three canaries 27d′ left under `main/` (`main/canary-27d-*`, 2026-12-01: two from its first pass, one from its `ListBucket` re-test) and `main/jobbliggaren-20261201T131116Z.dump.age` no longer current. Expect each of them as a delete marker over its prior version, because an expiry on a versioned bucket demotes rather than removes, and their removal is row 27f′'s reading (3). Expect the Incomplete MPU tab to show nothing older than the 1-day abort window. **A plain `deks/` listing proves nothing** ([#1292](https://github.com/klasolsson81/jobbliggaren/issues/1292)): three constant names are overwritten nightly and each overwrite resets `LastModified`; the `deks/` versions are row 27f′'s instrument. The OVH-era 27b–27d (2026-08-09) are in git history | | |
| 27c′ | **The bucket is EU and without Object Lock, carries exactly the tracked prefix-filtered rules with `deks/` outliving `main/`, and exactly the reviewed policy** | The owner's console, never the box's key: the bucket list (region, Project), Settings (versioning, Object Lock), Lifecycle rules (expand each rule), Incomplete MPU, and Bucket policies → the policy's JSON compared **order-normalised** with `deploy/backup/scaleway-bucket-policy.json` (its two principal ids are placeholders there) and the rules with `deploy/backup/scaleway-lifecycle.json`, because Scaleway sorts arrays when it stores a policy | **Measured 2026-12-01.** Region `fr-par`, Project `jobbliggaren-backup`, visibility Private, server-side encryption off (age is the control). Versioning never enabled, Object Lock `Disabled`. Lifecycle, all `Enabled`, no tag filter: `k4-main-artefacts-30-days` (`main/`, expire 30 days), `deks-outlive-main-90-days` (`deks/`, expire 90 days), `abort-incomplete-multipart-1-day` (all objects, abort after 1 day; `security-auditor`'s bound is at most 30). Policy `jobbliggaren-backups-197`: version `2023-04-17`, three statements, two principals (the box's application and the owner's user), equal to the applied JSON. No incomplete upload. Objects land as Standard Multi-AZ. **Re-measured 2026-12-06 after the address lock:** The policy was edited at 07:16:40Z in the owner's console; before the edit it was still the one measured 2026-12-01. Read back, it is version `2023-04-17`, three statements and the same two principals, and its JSON order-normalised equals `deploy/backup/scaleway-bucket-policy.json` apart from the two principal placeholders: both box statements carry `IpAddress` `aws:SourceIp` with the box's two addresses, one IPv4 `/32` and one IPv6 `/128`. Those are the addresses the box sends from: `ip route get` to the endpoint returns exactly them as `src` in each family, and the IPv6 address is the box's only global one and static (`valid_lft forever`; `use_tempaddr`, `accept_ra` and `autoconf` all 0). Versioning still never enabled, Object Lock still absent (`404 ObjectLockConfigurationNotFoundError`), the lifecycle still the three rules above with no noncurrent or delete-marker action, no incomplete upload. The box's key from the escrow copy, used from the workstation a minute after the edit: `GetObject` and `ListObjectsV2` on `deks/` returned `403 AccessDenied`; `HeadObject` returned `403` with no code, since a HEAD response has no body | 2026-12-01, 2026-12-06 |
| 27d′ | **The box's key cannot delete, abort, re-tag, re-ACL, list beyond `deks/`, write outside `main/` and `deks/`, name a version, or change any bucket setting, and works from the box's own addresses only — measured as EFFECTS** | The box's key from the workstation **before injection**. **Since the address lock** the key is refused everywhere but the box, so its refusals are measured on a disposable **versioned** bucket in the same Project whose policy is the tracked one minus `IpAddress` (P0, compared order-normalised): the policy grammar is allow-only, so an address condition can only take grants away and a refusal measured without it stands with it (security-auditor 2026-12-05). Only `403 AccessDenied` counts as a refusal; every code is recorded as `<status> <Code>`, against real version and upload ids from the owner's listing. The address arms run on the same bucket: the box's addresses alone refuse the workstation, and the workstation added first or last is admitted. Uploads go through the production rclone remote (`rclone/rclone:1.60.1`, the box's version), refusals through `aws s3api`. The disposable bucket is deleted afterwards. **Since the ciphertext spool (#197)** the night unit's own script is measured the same way, in a Debian container with the box's `rclone` and `age` packages: the tracked script with only its remote and its log level rewritten (`DEBUG` with the request headers dumped, since `NOTICE` with a dump exits before any request), a synthetic payload in place of `pg_dump`, and the box's key from the escrow copy, on a fresh disposable versioned bucket under P0. Expect exit 0 from every run, and no request in the dump that names a version | **Measured 2026-12-01, every arm as expected.** Real bucket: `rcat` of a small object and of a 40 MiB stream (multipart and the post-upload HEAD) → ok; `head-object` → ok; `delete-object` and `rclone deletefile` → refused; `put-object` under `hostlogs/` and at the bucket root → 403; `put-object-acl`, `put-object-tagging` → 403. **`rclone cat` of one object was REFUSED until `s3:ListBucket` was granted where `s3:prefix` = `deks/`:** `cat` lists the object's parent. With that grant, `cat` under `deks/` → ok, while listing `main/`, the whole bucket or any other prefix → 403. Disposable bucket: `put-bucket-lifecycle-configuration`, `put-bucket-versioning Enabled`, `put-bucket-policy`, `put-object-lock-configuration Enabled`, `delete-bucket` → 403; `create-multipart-upload` → ok, `abort-multipart-upload` → 403; read back afterwards: no rule, versioning never enabled, Object Lock disabled. **Write "cannot delete", never "cannot destroy":** `PutObject` overwrites every name the box can produce, which is `security-auditor`'s open Major (2026-11-30). **Re-measured 2026-12-06** on the disposable versioned bucket `jobbliggaren-versioning-gate` (Project `jobbliggaren-backup`; its policy P0 equals the tracked one, compared order-normalised, but for the two `IpAddress` blocks), the box's key from the escrow copy: `put-object` and `rcat` under `main/` and `deks/` → 200, the owner sees each version; `head-object` without a version → 200. **Every refusal arm → `403 AccessDenied`:** `delete-object` with and without `--version-id`, `get-object` and `head-object` with `--version-id` (HEAD carries no code), `list-object-versions` with no prefix, `main/` and `deks/`, `put-bucket-versioning Suspended`, `put-`, `get-` and `delete-bucket-lifecycle`, `put-` and `delete-bucket-policy`, `put-object-lock-configuration`, `abort-multipart-upload` with a real upload id, `put-object` under `hostlogs/`, object ACL, object tagging, bucket ACL, `delete-objects` with and without a version, `copy-object` from a prior version onto the same key, and `delete-bucket`. Read back afterwards: versioning `Enabled`, the lifecycle and the policy unchanged, Object Lock `Disabled`, both version lists intact with no delete marker, and the multipart upload still there until the owner aborted it. After 1 005 writes of one key the bucket still holds all 1 005, the first included. **`rclone rcat` (1.60.1) against the versioned bucket writes the object (PUT 200, the owner sees the version) and then exits 1:** its post-upload `HEAD ?versionId=` is refused, for a small object and for a 40 MiB stream alike. `--s3-no-head` skips that HEAD only at a known size; `--size N --s3-no-head` from a file exits 0, single-part and multipart. Address arms on the same bucket: the box's addresses alone → `403 AccessDenied` from the workstation for put, `deks/` list and get; the workstation added → 200 for put and `deks/` list. Scaleway stores the `aws:SourceIp` list sorted, so the written position cannot be read back. **The night script, measured 2026-12-06** on the disposable versioned bucket `jobbliggaren-uploader-gate` under P0: `deploy/systemd/jobbliggaren-backup.sh` at blob `62f2e57c56372de7bdba4cac1d5ec6232df0beb1` (`git hash-object`), three runs on synthetic payloads of 1 MiB, 734 MB and 260 MiB, each exit 0 with its four uploads, the DEK round trip and no spool or working directory left. The third run's dump holds 17 requests, every one answered 200, none naming a version; its one `HEAD` and its `GET` are the round trip's, on the current object. The first two runs' request counts measured nothing: the dumped request line carries the log prefix and ends CRLF. The owner sees three versions of each `deks/` object and all three `main/` objects | 2026-12-01, 2026-12-06 |
| 27e′ | **The e-mail keys cannot reach the backup, and no other Scaleway credential is on the box** | Console, names and permission sets only: IAM → Policies (both e-mail policies) and Applications (group membership), plus 27c′'s principal list. On the box, file names only (CLAUDE.md §9.2 (a)): `sudo ls -1` over `/run/jobbliggaren/{secrets,api-secrets,worker-secrets,host-secrets}`. **Nothing watches this automatically:** Scaleway IAM has no Deny, so a later wrong grant cannot be countered. **Reader: Klas**, at the yearly key rotation (`master-key-ops.md`) and at every edit to an IAM or bucket policy | **Measured 2026-12-01.** `jobbliggaren-tem-send` (application `Jobbliggaren`): `TransactionalEmailDomainReadOnly`, `TransactionalEmailEmailApiCreate`. `jobbliggaren-tem-read` (application `jobbliggaren-tem-read`): `TransactionalEmailEmailReadOnly`, `TransactionalEmailOfferSubscriptionReadOnly`. Both are scoped to the default Project `Jobbliggaren` only, and neither application is in a group. `jobbliggaren-backup` (application `jobbliggaren-backup`): `ObjectStorageObjectsRead`, `ObjectStorageObjectsWrite`, Project `jobbliggaren-backup`. On the box after injection, three Scaleway credentials by name: `Email__Scaleway__SecretKey`, `Email__ScalewayRead__SecretKey`, `Backup__RcloneConfigBase64`. **Re-read 2026-12-06, at the address lock:** Console: the three IAM policies are unchanged, each one rule with no condition. `jobbliggaren-tem-send` (application `Jobbliggaren`) and `jobbliggaren-tem-read` (application `jobbliggaren-tem-read`) hold the same permission sets as above on Project `Jobbliggaren`; `jobbliggaren-backup` holds `ObjectStorageObjectsRead` and `ObjectStorageObjectsWrite` on Project `jobbliggaren-backup`. No application is in a group, each holds one API key, and no policy names the built-in `All Applications` group. 27c′'s principal list is the same two. On the box, the same three Scaleway credentials by name: `Email__Scaleway__SecretKey`, `Email__ScalewayRead__SecretKey`, `Backup__RcloneConfigBase64`. **Re-read 2026-12-14, after the disposable gate bucket `jobbliggaren-versioning-gate` was deleted:** unchanged. The same three IAM policies hold the same permission sets on the same Projects, each one rule with no condition. No application is in a group, each holds one API key, and no policy names `All Applications`. 27c′'s principal list is the same two. On the box, the same three Scaleway credentials by name | 2026-12-01, 2026-12-06, 2026-12-14 |
| 27f′ | **The bucket is versioned, and the versioning takes EFFECT: a replaced object leaves what we hold on the published schedule** | Scheduled gate in three readings, all in the owner's console with **versions shown**, since the box's key is refused every call that names a version (27d′). **(1) Switch day**, in daytime and away from 00:00Z and the 01:15Z run, only after the privacy text stating the bounds is live and read anonymously, only after a disposable versioned bucket has shown at its second lifecycle run the versions replaced before its first — a pre-versioning one included — removed by a `NoncurrentVersionExpiration` rule and an object never replaced kept (`security-auditor`'s G2b), and only after every rclone call the night unit makes, as checked out on the box that day, has exited 0 against a versioned bucket with the box's key — `sudo git -C /opt/jobbliggaren hash-object --no-filters deploy/systemd/jobbliggaren-backup.sh` equals the blob 27d′ measured, a different blob is measured again first, and row 29 has been read once on the box at that blob (a hand run on Klas's GO, or the night run's journal under CLAUDE.md §9.2 (a)), with `df -B1 --output=avail,target /var/lib/jobbliggaren` read before the checkout advance that brings it; more than 24 h after the later of the last two is a STOPP to Klas. The sitting: the whole tracked lifecycle file first (refused: stop, never `Enabled` first); then `HeadObject` on one object under each prefix, whose `x-amz-expiration` names `k4-main-artefacts-30-days` under `main/` and `deks-outlive-main-90-days` under `deks/`, dated 30 and 90 days after the object's creation rounded up to the next 00:00Z — if either shows another rule or another date, the owner puts the three 2026-12-01 rules back in the same sitting and stops; then versioning `Enabled`; read back versioning `Enabled`, the rules as tracked, the policy as tracked (order-normalised) and Object Lock `Disabled`. **(2) After night 4:** no `deks/` noncurrent version older than 4 days, and no null version left under `deks/`. **(3) About 2027-01-12:** no data version left for the 2026-12-01 `main/` objects (27b′'s), and at least one `main/` key whose delete marker is 3 to 6 days old still has its data version behind it. The second half shows that `NoncurrentDays` counts from when a version became noncurrent and not from its creation, which is not measured yet. If that data version is gone, or no such marker exists, the reading goes back to `security-auditor` and Klas. **Never "exactly one version per key."** If (2) fails, the owner deletes those versions by id the same day and the reading goes back to `security-auditor`. Her 2026-11-30 Major closes on (2) and both halves of (3), not on fewer. **Reader: Klas**, with the session that switches | **Read 2026-12-06** on the disposable versioned bucket `jobbliggaren-versioning-gate`, which then carried a fourth, whole-bucket rule `Expiration { ExpiredObjectDeleteMarker: true }`: `x-amz-expiration` on its current objects named that rule, with the first 00:00Z after their creation as the date, and not the `main/` or `deks/` rule. What a lifecycle run does with it was not measured; the tracked file carries no such rule, and `BackupTargetConfigPinTests` L8 refuses one. **(1) read 2026-12-15, the switch, in the owner's console with Klas signed in.** The conditions were re-read 08:11–08:12Z: the privacy text was live anonymously on `/integritet` in sv and en; the blob was 27d′'s; and eight night runs had succeeded at it, the last at 01:20:20Z. G2b: read 2026-12-14 17:40–17:43Z on `jobbliggaren-versioning-semantics`; gone by then: `b/`'s pre-versioning version and `c/`'s replaced version; kept: `c/`'s current version and `a/`. `df -B1 --output=avail,target /var/lib/jobbliggaren`: 2026-12-07 05:35Z, immediately before the advance to `bd17ba36d`, 237 342 380 032 B on `/`. This row's 24 h STOPP, answered by Klas 2026-12-14 ~19:10Z: "Mät, byt i morgon". **The order deviated from this row.** The console renders the noncurrent-expiry card disabled on an unversioned bucket. Klas answered the STOPP: "Versionering först". `security-auditor` signed the changed order with conditions: no Suspend in any fallback, a 22:00Z deadline, and versions read as counts. Versioning was `Enabled` at 08:22:58Z. The noncurrent clauses (7 d `main/`, 1 d `deks/`) were saved at 08:24:58Z and 08:25:29Z. The `GET ?lifecycle` read-back at 08:25:30Z equals the tracked file, order-normalised. `HeadObject` at 08:25:42Z, with the box's key, named `k4-main-artefacts-30-days` dated 2027-01-15 00:00Z on the 2026-12-15 `main/` artefact (created 01:20:18Z) and `deks-outlive-main-90-days` dated 2027-03-16 00:00Z on `deks/verified.stamp` (created 01:20:20Z). Read back: versioning `Enabled`; the policy as tracked (order-normalised, one application and one user principal); `GET ?object-lock` 404 and Object Lock `Disabled`. Versions at 08:26–08:27Z: `main/` 20 keys and `deks/` 3 keys, with no noncurrent version, no delete marker, no `null` version id and no truncation. Objects written before the switch carry numeric version ids. **(2) read 2026-12-21 23:52Z and 2026-12-22 00:07Z, in the owner's console with Klas signed in: holds** (`security-auditor` 2026-12-22). It was due 2026-12-19 and was read late, after six night runs since the switch. `deks/`, three keys: at 23:52Z the oldest noncurrent version was written 2026-12-19 01:18Z, at 00:07Z 2026-12-20 01:17Z. The generation written before the switch was gone. No `null` version id, no delete marker, no truncation. `main/` at 00:08Z: 26 keys, 26 versions, no delete marker. These listings cannot show what `NoncurrentDays` counts from: a `deks/` version becomes noncurrent one day after it is created, so both ways of counting can give the same listing. `main/` decides it in (3) | 2026-12-06, 2026-12-15, 2026-12-21/22 |
| 28 | `age` and `rclone` are installable from apt on trixie, and the versions are recorded | `apt-cache policy age rclone`, then `age --version` / `rclone version`. **If either is absent this is a STOPP to security-auditor and Klas, not an improvised binary fetch** — `sops` was measured absent from trixie for #198, so this class of absence is live on this box rather than hypothetical | **Both present in `trixie/main`, so this row's STOPP branch is closed and the `sops` precedent did not repeat.** `apt-cache policy` → `age` candidate `1.2.1-1+b5`, `rclone` candidate `1.60.1+dfsg-4`, both from `debian trixie/main amd64`. Installed, then self-reported: `age --version` → `1.2.1`, `rclone version` → `rclone v1.60.1-DEV`. **Record both spellings, because they disagree and only one of them is a version:** Debian builds rclone without upstream's version metadata, so the binary says `-DEV` while the package is an ordinary release build — a reader checking the tool's own output against an upstream advisory would otherwise read a release as a pre-release and dismiss it. *(Mechanism, not inference: upstream stamps the version at link time via `-ldflags -X github.com/rclone/rclone/fs.Version=…` in its own release workflow, and a build without that flag reports the source default, which carries the `-DEV` suffix — [rclone build.yml](https://github.com/rclone/rclone/blob/master/.github/workflows/build.yml) and [packages.debian.org/trixie/rclone](https://packages.debian.org/trixie/rclone), both read 2026-08-10. Row 28a consumes this version against advisories — it carries the owner, the triggers and the dated reading ([#1289](https://github.com/klasolsson81/jobbliggaren/issues/1289)).)* | 2026-08-10 |
| 28a | **Row 28's versions have an OWNER and a TRIGGER SET, and the reachability argument that makes them safe has a mechanical consumer** ([#1289](https://github.com/klasolsson81/jobbliggaren/issues/1289)) | Advisory side: OSV, keyed on the **package version**, never the binary's self-report — `curl -sS -X POST https://api.osv.dev/v1/query -H 'Content-Type: application/json' -d '{"package":{"name":"github.com/rclone/rclone","ecosystem":"Go"},"version":"1.60.1"}' \| jq -r '[.vulns[].aliases[]? \| select(startswith("CVE"))] \| unique \| length'` (same query with `filippo.io/age` @ `1.2.1` for age). Box side: `systemctl list-unit-files 'jobbliggaren-*'` + `systemctl list-timers` + `systemctl status jobbliggaren-logship.service`. Invocation side: `.github/scripts/rclone-invocation-guard.sh`, blocking in `ci` | **OWNER: Klas** — not a new assignment; `security-auditor` named him in #1289's body (*"CVE research is Klas's task and not hers"*). This row is where that assignment is written down and given triggers. **⚠ NOTHING DETECTS A LAPSE OF THIS ROW AUTOMATICALLY** — the guard watches the repo's invocation surface and is structurally blind to the box; the versions below can drift with `ci` green throughout. **`age` 1.2.1: 0 CVEs**, measured 2026-08-30 on two independent instruments (Debian tracker page: zero CVE references; OSV `filippo.io/age@1.2.1`: zero). **`rclone` 1.60.1: 19 version-exact CVEs, 3 CRITICAL / 4 HIGH.** ⚠ **The Debian tracker OVER-REPORTS and must not be used alone** — it flagged CVE-2026-79775 whose own text reads *"versions >= v1.72.0"*, above ours; OSV is the version-exact instrument. And key any query on the **package's upstream version** — `1.60.1`, the number inside `1.60.1+dfsg-4`, which is what the OSV command above passes, never the binary's `v1.60.1-DEV` self-report — row 28 records why that suffix is a Debian build artefact. **REACHABILITY, graded by `security-auditor` 2026-08-30 (`docs/reviews/2026-08-30-1289-security-auditor.md`): 16 of 19 CLOSED, 3 conditional, and NO CRITICAL and NO HIGH is reachable.** All three CRITICALs need `rclone rcd`; every HIGH needs a subcommand or backend never invoked. Her closing grounds are stronger than a flag absence: `rcat` has **no local write side at all**, no `RCLONE_*` is exported so none can be inherited, object names are `readonly` constants, and `rclone.conf` carries backend options only — it **cannot** set a global flag or start a daemon. **Still conditional, on one box-side read only Klas can take:** CVE-2026-79782 (LOW, `X-Amz-Security-Token` on a same-host HTTPS→HTTP redirect) and CVE-2026-79780 (SSE-C keys, same family) turn on whether the injected `rclone.conf` sets `session_token` / `sse_customer_*`; CVE-2026-71310 (MODERATE) turns on a proxy being set. Until that read, write **"at most three, conditional, LOW/MODERATE"** — never "zero reachable". **The read was taken 2026-12-01, at T-inject, and all three close for the injected config:** it sets no `session_token`, no `sse_customer_*` key and no proxy; the backup unit has no `Environment=` or `EnvironmentFile=`; and neither `/etc/environment` nor systemd's manager environment names a proxy. A new config re-opens this, because T-inject is per injection. **⚠ THERE IS NO `apt` REMEDY, AND THIS IS THE SENTENCE THAT SAVES THE NEXT READER A DAY:** trixie ships `1.60.1+dfsg-4`, **sid ships `1.69.3+dfsg-3`**, and the fixes land in `1.74.4`/`1.75.0` (upstream released `v1.75.0` 2026-07-31) — so **no Debian suite carries a patched rclone at all**, and six trixie rows are marked `(no DSA)`, which `vps-base-hardening.md` §7's origin-pinned `unattended-upgrades` (`trixie-security` only) can therefore **never** deliver. If reachability ever fails, the remedy is **an upstream binary off-apt, or dropping rclone for another transport** — both rewrite ADR 0125 and are Klas's call, pre-registered as E1 in `docs/reviews/2026-08-30-1289-cto.md`. **BOX STATE, measured 2026-08-30 ~07:39 CEST, and it corrects row 32:** all backup and logship units **are** installed (`static`); `jobbliggaren-logship.timer` and `-fresh.timer` are **`enabled` and firing hourly** (last trigger 07:18:07 CEST, next 08:17:11); backup timers `disabled`. `rclone` nonetheless does not execute — `jobbliggaren-logship.service` carries `ConditionPathExists=/run/jobbliggaren/host-secrets/Backup__RcloneConfigBase64` and systemd recorded *"start condition unmet … was not met"*, so the unit is **skipped, inactive, not failed**, which is why its journal reads "No entries". ⚠ **Instrument limit, stated rather than implied:** that absence rests on **systemd's own Condition evaluation**, not a directory listing (`/run/jobbliggaren/host-secrets/` was `Permission denied` to the SSH user), and it measures absence **at 07:18:07**, not continuously. **So the exposure is ARMED AND DORMANT, not absent** — one injected credential away from hourly execution. **TRIGGERS — the check is owed at each of these, and T-inject is the one #1289 was actually missing:** **T-inject** — at credential injection, because that is the step that arms hourly execution; pointer placed in `backup-restore.md` §3. **T-token** — the conditional read above becomes available at exactly that moment; until taken it is written *unavailable*, never *clean*. **T-golive** — before first real data (#1289's own `mvp` ground). **T-backstop** — quarterly, covering only the residual case of a box that never reboots, since injection is required after every one; a faster cadence buys no faster repair when the remedy is off-apt in every branch, and only trains the reader to ignore the channel. **T-surface** — mechanically, on a subcommand other than `rcat` or `cat`, a forbidden flag (`--links`, `--metadata`) or the binary bound to a variable: `rclone-invocation-guard.sh` fails the build, and its red message says re-measure and update this row rather than widen the allowlist. **Any other new flag passes the guard green**, so its reachability is graded by `security-auditor` in the PR that adds it. **2026-12-06 (#197, the ciphertext spool):** every `rcat` in `jobbliggaren-backup.sh` gained `--size <bytes>` and `--s3-no-head`, both of them flags the guard passes | **2026-08-30**; T-inject 2026-12-01 |
| 29 | A real nightly run produces both artefacts, and the box holds no plaintext afterwards | `systemctl start jobbliggaren-backup.service`, then `journalctl -u jobbliggaren-backup.service`. After a change to the address lock, the run follows it at once, and `ss -tn` filtered inside the command to the endpoint's addresses (each IPv6 one in brackets, `dst [addr]`) prints the address family and local address only — never unfiltered, since visitors' addresses are personal data (CLAUDE.md §9.2 (b)). Expect `Result=success`, a `main/jobbliggaren-<stamp>.dump.age` object, and a promoted DEK generation. Then `sudo find /run /var/lib/jobbliggaren /tmp -newermt '-1 hour' -type f` — expect no dump-shaped file. The working directory is on tmpfs and the main artefact's ciphertext is spooled in `/var/lib/jobbliggaren/backup-spool/`. The trap removes both on every exit the shell sees; after one it cannot see, the next run empties the spool once it holds the lock. So after a run that ended on its own, a survivor in either place is a real defect. The journal's `backup complete in <N>s` line is read against the unit's `TimeoutStartSec` | **Measured 2026-12-01, the first run, started by hand at 13:11Z.** `Result=success` in 98 s. `main/jobbliggaren-20261201T131116Z.dump.age` (664.32 MB, read in the console, since the box's key cannot list `main/`), a DEK artefact of 11 268 bytes promoted, and `deks/{staged,verified}.dump.age` plus `deks/verified.stamp` present. rclone states its own cap: 32 MiB chunks give a 31.25 GiB maximum (Scaleway's 1 000 parts). `find` shows no dump-shaped file and no working directory left in tmpfs; it also lists `observations/backup.json` and the backup lock file, both expected and neither dump-shaped. `--check` reads fresh. **After the address lock, 2026-12-06:** Started by hand at 07:17:51Z, a minute after the policy edit. `Result=success` in 79 s and no error in the journal. `main/jobbliggaren-20261206T071751Z.dump.age` (687 007 155 bytes, read in the console), a DEK artefact of 12 031 bytes promoted, and `deks/{staged,verified}.dump.age` plus `deks/verified.stamp` rewritten at 07:19Z. `find` at 07:20Z shows no dump-shaped file and no working directory left in tmpfs; besides other units' files it lists `observations/backup.json`, the backup lock file and `last-successful-backup`, all expected and none dump-shaped. `--check` reads fresh. The `ss` sample printed nothing: as run, its filter named the endpoint's IPv6 addresses without brackets, which this `ss` (iproute2 6.15.0) rejects, and the loop discarded its errors. This run therefore did not observe the address family; it shows only that the lock admits the address the box sent from. **At the spooling script, the night runs of 2026-12-08 to 2026-12-14**, read 2026-12-14 from the journal (CLAUDE.md §9.2 (a)): checkout `bd17ba36d`, and `hash-object --no-filters` of the script = `62f2e57c56372de7bdba4cac1d5ec6232df0beb1`, 27d′'s blob. Seven runs, each ending `backup complete in <N>s: main <stamp>, DEK generation promoted`, in 89–115 s against `TimeoutStartSec=3600`; the last `Result=success`. The 2026-12-14 main artefact was uploaded at 719 114 573 bytes. `--check` reads fresh. The spool and `/run/jobbliggaren/host-secrets/backup.*` are empty, and no dump-shaped file is newer than the night | 2026-12-01, 2026-12-06, 2026-12-14 |
| 30 | The freshness probe fires AND clears — both halves, because a probe that cannot clear is worse than none | Move the stamp back 27 h (`touch -d '27 hours ago'`), run `jobbliggaren-backup-fresh.service`, expect it in `systemctl --failed` naming a stale backup. Then run a real backup and expect the next firing to take it **off** the list with no operator action. The clearing half is the one #198's timer got wrong (`OnUnitActiveSec` on a `Type=oneshot`, systemd#21600) | **Both halves measured 2026-12-01, and read at the expecter.** Fires: the stamp was moved back 27 h at 13:19Z, `jobbliggaren-backup-fresh.service` failed and stood in `systemctl --failed`, the heartbeat at 13:30:02Z journalled `FAILING — failed-units=1:jobbliggaren-backup-fresh.service`, and Healthchecks.io's DOWN notification arrived 13:30:06Z with that string as its stored Last Ping Body (read in Klas's mailbox, on his word). Clears: a real backup ran 13:30Z (success, 95 s); the next hourly firing, 14:00:02Z, read `backup is fresh`, `systemctl --failed` emptied, the heartbeat at 14:00:03Z journalled `all predicates hold`, and the UP notification arrived 14:00:08Z (downtime 30 min 0 s). Nothing was done by hand between the real backup and the clear | 2026-12-01 |
| 31 | **The restore drill (M-4).** A real artefact, decrypted off-box, restored, and read through the application — and the crypto-erasure semantics measured rather than asserted | `backup-restore.md` §5 end to end against a real object from the real target, on a synthetic user manufactured through production paths and then hard-deleted. Record the counts from step 5, and record **(b2)** as the erasure result — *not* (b). DEK rows are created lazily — on a user's first request carrying `IRequiresFieldEncryptionKey`, which is the trigger spelled out at the end of this row and is not the same as writing — so (b) "restored users with no key" also counts users who never made such a request and never had a key; (b2) counts users who have ciphertext but no key, which is the erased-user signature. Reporting (b) would overstate the drill. **And record (b2) with its scope beside it**, because this row is where the number is protocolled and a later reader reads the row rather than the runbook: (b2)'s `EXISTS` inspects `applications.cover_letter` alone, while `EncryptedFieldRegistry` carries **six** encrypted columns — a user whose only ciphertext was a note, a follow-up, a resume version or a parsed CV is invisible to it. It is an **existential** proof (one confirmed case proves the mechanism; a zero is a prompt to investigate), not a census. Also record that a non-deleted user's encrypted field decrypts through the app — without that, "unreadable" is indistinguishable from "the restore broke". **AND RECORD THE TWO STAMPS BESIDE THE COUNTS, because without them this row cannot prove its own precondition ([#1287](https://github.com/klasolsson81/jobbliggaren/issues/1287)):** (b2) is an erasure count *only if step 0 passed*. Under a reversed pairing — a DEK generation older than the main artefact, which is exactly what a run whose DEK leg failed after its main upload leaves offsite — a user whose **first key-creating request** fell between the two generations, and who has cover-letter ciphertext in the main artefact, also has ciphertext and no key — byte-identical to what (b2) counts. **Read that trigger precisely, because two likelier readings are both wrong.** It is not *registration*: no encrypted column sits on `job_seekers`, so a merely-registered user has no ciphertext at all and falls in (b), which is the very distinction (b2) exists to draw. Nor is it *writing*: the DEK row is minted by `FieldEncryptionKeyPrefetchBehavior` on the first request carrying `IRequiresFieldEncryptionKey`, and many of those are **read-only queries** — opening an application or a CV is enough. So the false-positive class includes a user who registered long before the DEK generation and merely *read* something in the window, and any wording narrower than that under-counts it. So write down `deks/verified.stamp` and the `<STAMP>` in the main artefact's own file name, and a later reader can check `stamp(deks) >= stamp(main)` for themselves instead of trusting that someone did. With the stamps absent, **a one is as much a prompt to investigate as a zero is** — the number would otherwise carry a meaning that rests on something this row never recorded. **Two limits on the stamps themselves, so this row is not read as more than it is:** a stamp that does not exist offsite is §5 step 0's REFUSAL branch and not a licence to run the drill and record the number anyway — go take a fresh pair; and the stamp carries no cryptographic integrity, being plaintext and writable by the same credential the box holds, so it is a check against operational error and never a tamper control. **Since #197's versioning (row 27f′):** the fetch is the owner's, in the console, because the box's key works from the box only; after the synthetic user's hard delete the owner also reads the `deks/` versions and records the version id of each `deks/` object used, and one restore exercises §5's noncurrent branch with its version pairing | | |
| 32 | **The age private key exists in escrow, off-box — a GATE, not a report, and THIS is the escrow row still to be executed** | Klas confirms the identity is held off-box **in whatever form he has accepted** — mechanism-independent for the reason row 26 gives, and ~~"in the password manager"~~ is struck here for the same reason it was struck there (corrected 2026-08-12; this row is the OPEN one, so a cell contradicting its own instrument would be run wrong rather than merely read wrong) — and records the date. The box holds only the public recipient by design, so escrow is the **only** path from ciphertext back to data, and a lost age key makes every retained artefact permanently unreadable — the same finality as row 26, with a wider blast radius. **Undecided as of 2026-08-09; still OPEN, and it is the one of the two escrow rows that is not closed by row 26's decision.** **Klas decided 2026-08-12 that the same form — including the SAME device as `jobbpilot_vps_ed25519` — is acceptable here, over `security-auditor`'s objection. Accepted risk, recorded in ADR 0129 (gitignored per §6.5, like every ADR from 0071; if it is absent from your checkout, her objection and his ground are reproduced in this cell).** Her objection in her own terms, because row 26's argument does **not** reach this key: the SSH key grants root, therefore the upload credential, therefore *download* of every artefact — but **not decryption**, and the age key is the only thing that gives that. On one device a single compromise yields plaintext out of every retained artefact, including the leg `jobbliggaren-logship.sh` calls *"THE ONLY LEG CARRYING DATA-SUBJECT PERSONAL DATA"*; and `backup-restore.md` §5's callout on where decryption happens reserves this choice for her once real data exists. What is independent of all of it: ~~the identity has not been located~~ — **IT EXISTS SINCE 2026-08-12, AND KLAS CONFIRMED THE ESCROW THE SAME DAY.** The 2026-08-09 identity was found, and its private half was exposed in a chat transcript the same day; it is **REVOKED and must never be reinstalled** (still reachable from git history, so "replaced" is not enough to say about it). A fresh identity was generated 2026-08-12 and its recipient is committed at `deploy/backup/age.recipient` — **do not generate another**, the earlier directive to do so is discharged and acting on it would orphan the second. The rotation was free because nothing was encrypted to the old one: measured 2026-08-12, the box carried only the heartbeat and reconcile units — **no backup unit was installed at all on that date, so nothing could have run** — and rows 29/30/31 are all empty. (`/run/jobbliggaren/host-secrets` also holds **0** files, but read that as *no credential is injected now*, not as "none ever was": `/run` is tmpfs and a reboot empties it, so the count is consistent with a credential injected and lost. The absent unit is the load-bearing evidence; the empty directory is corroboration.) ⚠ **That reading is DATED PROVENANCE, not a live claim, and it has since changed: re-measured 2026-08-30, all backup and logship units ARE installed and the logship timers are `enabled` and firing hourly (row 28a).** The rotation argument above is unaffected — it rests on the 2026-08-12 state and on zero registered users, both of which were true then. **The container listing that closes the premise from OVH's side was taken by Klas 2026-08-12: the container is EMPTY.** Both listings are PRESENT-TENSE and share a null hypothesis, so they corroborate rather than prove: neither can separate "never written" from "written and removed". What proves it is upstream of both — **zero registered users** (see ADR 0050's N-1 row — not this row, which carries the count nowhere), so no personal data existed to be in any artefact. On that ground nothing was ever encrypted to the retired identity, the rotation cost nothing, and no Art. 4(12) personal-data breach arises (so no Art. 33 clock). The instrument was the whole container without a prefix argument, form before name, because a prefix listing only finds the prefixes someone remembered. After the first backup lands, a rotation stops being free and becomes a permanent loss of every retained artefact, which is what this gate protects. Do not treat the offsite artefacts as a recovery path on an empty cell here. Backups may be *taken* meanwhile; encryption needs only the recipient | Klas confirms the identity is held off-box, in the accepted form (ADR 0129): plaintext on his own devices, beside the four crypto values. Confirmed 2026-08-12 | **2026-08-12** (the 2026-08-12 identity; the 2026-08-09 one is REVOKED) |
| 32b | **The secrets-ownership gate fires AND clears (#1295)** — both halves, for row 30's reason: a gate that cannot clear itself is worse than none, because the operator learns to ignore the surface it lands on. This is also the ONLY place the real `docker run … 'id -u; id -g'` is exercised; CI stubs it, as it stubs cosign | Runs **after** injection, so it belongs to the cutover and not before it. Break the group deliberately — `sudo chgrp 0 /run/jobbliggaren/secrets` — then `sudo systemctl start jobbliggaren-reconcile.service`. Expect: the unit in `systemctl --failed`, its journal naming the **traversal** axis and printing both ids, and `sudo docker compose -f /opt/jobbliggaren/deploy/docker-compose.yml ps` **unchanged** (stale but serving). Then run the repair the message itself carries — re-own, never re-inject — start the unit again, and expect the apply to proceed and `systemctl --failed` to be empty with no further operator action. **Record both halves; a fired-but-never-cleared gate is a half-measured one.** **AND RECORD THE POSTURE, not only that the gate cleared** — `sudo find /run/jobbliggaren/secrets -maxdepth 1 -exec stat -c '%n %u:%g %a' {} +`, expecting the directory `0:<gid> 710` and every file `<uid>:<gid> 400`. **That form is a find and is numeric for two separately measured reasons (2026-08-15, this row's own drill):** a `sudo … /run/jobbliggaren/secrets/*` glob is expanded by the operator's shell before `sudo` elevates, and `0710` denies an operator outside the container group the read, so it fails with `No such file or directory`; and `%U:%G` renders the container's uid/gid as UNKNOWN — `root:UNKNOWN` on the directory, `UNKNOWN:UNKNOWN` on the files — because they have no `passwd`/`group` entry on the host, so the group axis is unreadable in the name form even where the owner axis is not. The earlier form of this cell had both, so the posture line this row calls load-bearing could be neither run nor read. The production ownership triple is measured HERE and nowhere else: the CI fixture runs unprivileged in a directory it owns, so it pins the comparison and never the ownership | **BOTH HALVES RUN, and the drill produced a defect of its own.** **Fires:** `sudo chgrp 0 /run/jobbliggaren/secrets` (posture `0:0 710`) → `jobbliggaren-reconcile.service` **`failed`**, journal `REFUSING: the incoming api image cannot TRAVERSE /run/jobbliggaren/secrets. directory group is 0; the image runs as gid 1654` — the traversal axis and **both** ids, as the row requires — followed by `Nothing is applied; the running containers stay up`. `docker compose ps` **unchanged** (api `Up 5 minutes (healthy)`, whole stack up) and the site still answered, i.e. stale but serving. **Clears:** → `reconcile complete; stamped`, `systemctl --failed` **empty**, `heartbeat: all predicates hold`, with no operator action beyond the repair. **Posture, the axis no gate reads:** directory `0:1654 710` — owner **root**, not 1654 — and all five files `1654:1654 400`. So the `chown -R` trap this row exists to catch was not sprung. ⚠ **SCOPE OF THE CLEAR, because "run the repair the message carries" is only half true here.** The drill broke the directory's **group** and nothing else, so the files never needed re-owning: the message's *directory* line alone was load-bearing, and it is the line that cleared the gate. **The files line was never exercised** — which matters, because that is the line the drill found defective. ⚠ **The refusal message's own repair was not runnable by the operator it addresses:** its files line was `sudo chown 1654:1654 /run/jobbliggaren/secrets/*`, and the glob is expanded by the operator's shell before `sudo` elevates — `0710` grants the group `--x`, traverse without read, so **every non-root user** is denied the listing the glob needs, and `ls` on that directory is `Permission denied` for the account that runs these drills. The pattern reaches `chown` unexpanded. It had six homes: both refusal branches, both copies in `master-key-ops.md`, and the instrument cells of rows 27 and 32b. **The two fixes are different forms and must not be collapsed** — the *repair* commands are now `find -mindepth 1 -maxdepth 1 -exec chown … {} +`, which excludes the directory structurally; the *posture proofs* are `find -maxdepth 1 -exec stat … {} +` **without** `-mindepth`, because there the directory is precisely the operand the line exists to show. ⚠ **Owed, and it is the reason this row is not a clean tick:** the `find` repair form has **never been run on the box** by a non-root operator. The glob form was measured broken; the replacement is measured only in the fixture suite, where it is now pinned in all three arms by `assert_no_secrets_glob` and `assert_bounded_find_repair` (both mutation-verified to fail when the defect returns). One no-op run next visit — `sudo find /run/jobbliggaren/secrets -mindepth 1 -maxdepth 1 -exec chown 1654:1654 {} +`, exit 0, posture unchanged — closes it | **2026-08-15** (fires and clears, posture recorded; the *files* repair line is unexercised) |

### Rows 33–38 — outbound email (#183)

⚠ **ROWS 33–34 AND 37–38 ARE RETIRED WITH THE PROVIDER THEY MEASURED (#183, 2026-08-15). ROWS 35 AND
36 ARE LIVE.** Row 35's property was never SES-specific and it now carries a runnable
Scaleway-console instrument; row 36 was never about SES at all. AWS refused production access
permanently
(2026-08-14), the SES arm was deleted rather than repointed (E1, `b71c14de`), and
`docs/runbooks/email-ses-setup.md` — which this block used to cite for procedure and rationale —
**was deleted in E2 rather than edited**: a stale operational runbook is more dangerous than none,
because it reads as current (Klas decision 2026-08-15, #183 decision 4). **Its replacement is E4's
and is written out of the steps Klas actually performs at the flip; nobody invents Scaleway console
steps here, and no row below has been repointed at Scaleway.**

**Rows 33 and 34 are kept as measured history, not as instruments.** They record that the domain was
DKIM-verified at AWS on 2026-08-10 — true when written, about a provider that is gone. Do not run
them, and do not read a green cell as coverage of anything shipping now. ⚠ **Row 35 left this set
on 2026-08-16 and is LIVE again** (#183 FU-2): its property was never SES-specific, and it now
carries a runnable Scaleway-console instrument instead of a dead `aws sesv2` call. *(This paragraph
said "rows 33–35" and named the configuration-set measurement as history until then. Read row 35's
own cells; this line is not its status.)* **Row 37 was open and is now moot in that form**: its instrument is an `aws sesv2` call against a
deleted arm, and E4's replacement row carries it. **Row 38 is measured** (2026-10-24, its own cells).

**ROW 36 SURVIVES BECAUSE ITS SUBJECT WAS NEVER SES.** It is a **control** row: the risk in this
work was never to the new sender but to the old one — the domain publishes `p=reject`, and Klas's
ordinary STRATO mail survives it through DKIM alignment. That property is provider-independent, it
is owed **after every DNS change** and not once, and the 2026-08-15 DNS change made it sharper
rather than obsolete. ⚠ **ONE of its five legs now has an expectation that is measured FALSE — the
apex TXT — and it is recorded here rather than repaired, because that repair is a DNS decision and
DNS is E0, Klas's.** ⚠ **THE MX LEG'S DEFERRAL ENDED 2026-09-04:** Klas moved apex-MX off the
blackhole, so the row's original expectation measures **TRUE** again; the reading is in the Measured
cell. Measured against 8.8.8.8 on 2026-08-15, and kept as the dated record of the window it opened:
the apex MX **was** `blackhole.tem.scaleway.com` and no longer `smtp.rzone.de`, so
`kontakt@jobbliggaren.se` received no mail; and the apex TXT carried `v=spf1 include:_spf.tem.scaleway.com -all` where the row
expects none at all, which put Klas's own STRATO envelope in SPF **hard fail** under
`p=reject`, saved by `strato-dkim-0002`/`-0003` alone. ⚠ **THAT SECOND HALF IS SPENT.** Klas added STRATO's include
on 2026-08-28, so his envelope now passes SPF **and** DKIM and no longer hangs on the two
selectors alone (`security-auditor` Minor 2, discharged). The record itself lives in this row's
Measured cell and is not repeated here. **The
leg itself stays open** — the row still expects no TXT at all, so the expectation is measured
false in a second way. **Read that leg as an open question for E0, never as a
deviation to "repair" toward the old expectation** — and read the three legs (the two
STRATO DKIM selectors, and `_dmarc` for `p=reject` as **exactly one** record) as fully live, because
they are the mechanism carrying his mail today. The row was open for a second reason, and it is now
discharged: the 2026-08-10 measurement covered two of its five legs, and a control row whose
instrument under-reaches its own property reads as coverage it does not have. ✅ **All five
legs were read on 2026-08-28 in one pass** — see the row's own Measured cell. Read that as the
standard for this row rather than as a one-off: a partial reading here is the failure mode, so
re-run all five or record none.

| # | Property (gate) | Instrument | Measured | Date |
|---|---|---|---|---|
| 33 | **RETIRED (SES era — history, not an instrument), and the records are GONE, not merely unused.** The three Easy DKIM CNAMEs resolve **from outside**, with the token repeated on both sides | `nslookup -type=CNAME <token>._domainkey.jobbliggaren.se 8.8.8.8` for each of the three tokens. **The tokens themselves went with the deleted runbook and are not reproduced here, deliberately — they are recoverable from git history and nothing outstanding needs them: all three were measured NXDOMAIN on 2026-08-15 (dotnet-architect, PR #1341), so no DNS cleanup is owed.** Query a public resolver, never the registrar's own panel — what matters is what SES can see. The failure this catches is STRATO appending the domain to a prefix that already carried it, which yields `…jobbliggaren.se.jobbliggaren.se` and is invisible for up to 72 h | **All three resolve, each to `<same token>.dkim.amazonses.com.`** Read against public DNS (Google DoH), never out of STRATO's panel. **The token identity was checked, not assumed:** the three published tokens were compared against the ones in the API response *before* publication, so this row proves the records carry SES's tokens and not a plausible-looking transcription. The double-append failure mode did not occur | 2026-08-10 |
| 34 | **RETIRED (SES era — history, not an instrument).** SES itself considers the domain verified — the only authority on that question | `aws sesv2 get-email-identity --email-identity jobbliggaren.se --profile jobbpilot --region eu-north-1`, read for `DkimAttributes.{Status,SigningEnabled,SigningHostedZone}` and top-level `VerifiedForSendingStatus`. Expect `SUCCESS` / `true` / `dkim.amazonses.com`, and `true`. **Unprojected deliberately:** this row is the authority, and the same response carries row 35's `ConfigurationSetName` absence — one call, two rows, which is also why 2026-08-10's re-read of row 35 came free with this one. (§3 step 5 reads the same four fields through a projection; that is the convenience form.) The narrow two-field `--query` this row carried until 2026-08-10 could not return the two signing fields the Measured cell reports. The identity and its tokens are per-Region, so the region flag is part of the measurement, not decoration. Until this row is green the identity exists but cannot sign, and every send fails | **`DkimAttributes.Status SUCCESS`, `VerifiedForSendingStatus true`, `SigningEnabled true`** (`PENDING`/`false` before), `SigningHostedZone` unchanged. It turned in under half an hour against the 72 h AWS reserves — which is a fact about this publication, not a propagation rule to plan the next one on. **This row is the authority and row 33 is not:** records that resolve for us can still be records SES has not re-read. **What it does not establish:** the account remains in the sandbox (quotas and recipient count were `get-account`'s and `list-email-identities`' to report, not this row's), no message has been sent (row 37), and `Email:Provider` is unset — signing capability is not the flip. **The sandbox is why this row is retired rather than superseded: AWS refused to lift it permanently on 2026-08-14, which is what ended the SES lane** | 2026-08-10 |
| 35 | **RE-INSTRUMENTED 2026-08-16 (#183 FU-2) — the PROPERTY was always provider-independent and now has an instrument that can actually be run.** No open/click tracking arises on the sending identity — #183's ROPA acceptance criterion, and `security-auditor`'s own condition on a processor swap. `ConfigurationSetName` was the AWS *form* of this property and has no Scaleway analogue; the property is unchanged. `release-checklist.md` §2.5 point 1 precondition 4 is the gate and owns the status — read it there, not from this cell | ~~`aws sesv2 get-email-identity … --region eu-north-1`~~ names a deleted arm and an AWS-only attribute; it is kept **struck, as provenance**, exactly as row 37 keeps its own. **The live instrument is a console reading, and it is Klas's:** open the Scaleway console → *Transactional Email* → the `jobbliggaren.se` domain, and read the project's **provider-side state** — no tracking configuration on the sending identity, `Webhooks`, `Blocklist`, and `Settings → Activity report`. **The console is authoritative and the product changelog is not** — release notes are an inference about features, and the 2026-08-16 reading proves the point empirically: it found an enabled setting no changelog entry announced. **Never substitute the changelog for the console.** Two things this instrument cannot do, stated so nobody reads more into a green cell: it is **provider-side state that no test in the repo can pin** (the request-level absence was pinned by `SesEmailSenderTests`, deleted with the arm in E1, and `ScalewayEmailSenderTests` carries no equivalent because there is no request field left to assert), and it is **a reading of a day, not a redemption** — re-run it when leg (e) is signed, and after any identity or project edit | ✅ **Read 2026-08-16 (Klas).** **The property holds: no recipient-level tracking configuration exists** — TEM has no open/click tracking at all, no send-API field and no configuration-set analogue, and the capability sits as an open feature request with the provider. ⚠ **But the absence claim does NOT hold, and that is why this cell is worth its length:** `Settings → Activity report` is **ON, weekly**, delivered to the controller's own mailbox. **What it carries is aggregate per domain and never recipient-level**, so the property survives it — but *"no provider-side configuration exists"* would have been **false**. **The field enumeration and the Datakategori condition that governs a change to it live in the ROPA, which is that post's home; this cell records the verdict and not the contents.** Also read: `Webhooks` **0** (empty; TEM allows one per domain, so the surface is known and bounded), `Blocklist` **0** (empty), `Team access` **1** member (OWNER, the controller's own address), region **PAR** (`fr-par`), DNS **Verified**, and `Processed 4 / Delivered 4 / Rejected 0` — aggregate delivery statistics per domain, which nobody should read as tracking. **The webhook and blocklist counts are measured on the provider's side deliberately**: a `git grep` over our source proves only that *we* ship no webhook, never that none exists, since one is registered in the console without a line of code changing. ⚠ **Retention of the Activity report's own content is unmeasured and is NOT covered by ADR 0133** — that acceptance reaches leg (c)'s subject, *message content and recipient-bearing metadata*, and the report is neither (it is per-domain aggregate to the controller's own mailbox). An earlier form of this cell cited ADR 0133 over it, which widened an acceptance by citation; the ADR forbids that move in its own words (*"Neither ground survives a widening"*). Materially harmless while the report carries no recipient-level data — **and if its content ever changes to something recipient-bearing, that is a ROPA Datakategori change and is owed there before the setting is left on** | 2026-08-16 (console; SES-era cells 2026-08-09/2026-08-10 are history) |
| 36 | **CONTROL — the existing STRATO mail path is untouched by the transactional-email work. Provider-independent: its subject is Klas's own outbound business mail, which was never sent by SES and is not sent by Scaleway.** *(Two rows in this block are live, on different grounds: this one because its subject was never the provider, row 35 because its property never was.)* | `nslookup -type=TXT strato-dkim-0002._domainkey.jobbliggaren.se 8.8.8.8` and `-0003` (both still `v=DKIM1`), `nslookup -type=MX jobbliggaren.se 8.8.8.8` (⚠ **expectation measured FALSE 2026-08-15: `blackhole.tem.scaleway.com`, not `smtp.rzone.de`** — `kontakt@jobbliggaren.se` therefore received no mail through that window, and that address is `EmailTemplates.ContactAddress`, the Reply-To on every send and the published Art. 12 contact. Klas deferred this on 2026-08-15 pending the STRATO email package; the escalation schedule has ONE home — `release-checklist.md` §2.5 point 1 leg (e) precondition 5 — and this row cites it rather than restating it. ⚠ **The clause this row carried until 2026-08-16 ("BLOCKER at the first real user or at the flip, whichever comes first") is spent in its second half: the flip HAPPENED on 2026-08-16 and the ruling is NO Blocker.** Read the live schedule there, never here. Do NOT restore the old expectation as a "repair" — record what resolves. ⚠ **This row is not the precondition set and does not reproduce one. Do not move MX on this row alone:** read #183's **apex-MX** leg list in `gdpr-processing-register.md` (gitignored, main checkout only) and confirm every leg first. The list is not restated here, and a leg that looks discharged on this surface has not been read. ⚠ **The order is not cosmetic, and NO mechanism enforces it:** the copy-flip PR carries `automerge` at creation, **`agents-done` withheld**, and **`blocked`** — the label §6.5 defines as a §9.6 STOPP to Klas, and the only one of that section's four diagnoses whose prescribed action is not to clear the state. Without it a withheld `agents-done` is indistinguishable from *armed-but-gated by design*, which every session is told to resolve by waiting the agents in. Intent is not permission (#836), and a PR that merges before the move asserts a processing that is not happening. **Klas moves MX; CC never does.** After the move, the session that ran the panel re-measures this leg, verifies HEAD is unchanged, and only then sets `agents-done`; `blocked` comes off in that same step and never before it. ⚠ **The merge does not close the window** — publication is a separate mechanism with its own home, and what bounds the harm meanwhile is the `basic_auth` block in `deploy/caddy/Caddyfile`, which owns that conclusion), `nslookup -type=TXT _dmarc.jobbliggaren.se 8.8.8.8` (**still carries `p=reject`, and still EXACTLY ONE record**. Read it that way and not as byte-equality: row 38 adds `rua=` through this same control, and §4 states that is purely additive, so a `rua=` present here is row 38 working rather than a deviation. Getting that wrong is the expensive direction — an operator who has just read §4's warning that `_dmarc` is destructive to touch would "repair" the mismatch by deleting `rua=`, silently undoing row 38 with no row going red. This leg was added 2026-08-10 because the row's Property covers the policy governing Klas's mail path while its instrument did not read it, and the two ways to lose that policy are both silent: STRATO's DMARC control set to "Ingen" deletes it, and a second **DMARC** record makes DMARC not apply at all per RFC 7489 §6.6.3, which discards anything not starting with `v=DMARC1` and only then terminates on a surviving set of more than one — hence the two-part expectation. Reading for exactly one TXT record here is stricter than the RFC needs, and deliberately so: on a control row an over-strict test fires when nothing is wrong, never the reverse. The mechanism, kept here because the runbook that owned it is deleted: STRATO's DMARC control set to "Ingen" deletes the record outright, and both losses are silent), and `nslookup -type=TXT jobbliggaren.se 8.8.8.8` (⚠ **expectation measured FALSE: this row expects no TXT at all, and the apex carries one. The record is in the Measured cell and is not restated here.** **SPF is evaluated against the ENVELOPE (MAIL FROM) domain, never the From header** (RFC 7208 §2.4) — that is the whole of why this leg exists, and it is the sentence the deleted runbook's §5 carried. Klas's ordinary STRATO mail has an envelope on `@jobbliggaren.se`, so it IS governed by this record) | **Five legs, all read against 8.8.8.8 in one pass.** `strato-dkim-0002` = `v=DKIM1; k=rsa` and `strato-dkim-0003` = `v=DKIM1; k=ed25519`, both **TXT and not CNAME**, one record each; the key material is public DNS data and is deliberately not reproduced here — record the property, per row 33's precedent. `MX` = **`5 smtp.rzone.de`**, ⚠ **CHANGED 2026-09-04 — Klas moved apex-MX off Scaleway's blackhole**, read against 8.8.8.8 **and** against the authoritative `shades02.rzone.de`, so it is not a cache artefact. The row's original expectation holds again. ⚠ **THIS LEG DOES NOT MEASURE WHETHER THE MAILBOX RECEIVES, and the two must not be run together.** Routing and acceptance are separate facts and only the first is read here; §2.5 precondition 5 names the instrument for the second. **Klas confirmed on 2026-08-28 that sending FROM that mailbox worked while receiving did not, and the two were not in tension:** outbound never consults MX and inbound is routed by nothing else, so a working send proves nothing about the leg this row measures. `_dmarc` = **`v=DMARC1; p=reject`, exactly one TXT record**, still no `rua=` (row 38) — as read 2026-09-04; see the 2026-10-24 re-read below. Apex `TXT` = **`v=spf1 include:_spf.tem.scaleway.com include:_spf.strato.com -all`**, changed 2026-08-28 by Klas. **All five legs re-read 2026-09-04** after Klas moved apex-MX; only the MX leg's value changed, and the other four are unchanged. **Catch-all half read 2026-09-05 (Klas, from an outside address): a send to a non-existent local part BOUNCED — `550 5.1.2 No such mailbox`, returned by the remote server within twelve seconds. No silent acceptance.** **All five legs re-read 2026-10-24 against 8.8.8.8 in one pass:** both DKIM selectors, the MX and the SPF record are unchanged; `_dmarc` = **`v=DMARC1; p=reject; rua=mailto:dmarc@jobbliggaren.se`, still exactly one TXT record** (`rua=` is row 38's, published 2026-10-17); the apex now carries **two** TXT records, the SPF record above and a `google-site-verification` token. | 2026-10-24 |
| 37 | **RETIRED IN THIS FORM (SES era) — the PROPERTY survives and is E4's to re-instrument.** A real message is accepted with an **aligned** signature — DNS resolving is not delivery | ~~`aws sesv2 send-email`~~ names a deleted arm and an account AWS confined to sandbox permanently. The property is unchanged and E4 re-states it against Scaleway: send a real message, then read `Authentication-Results` in the received original. Required: `dkim=pass header.d=jobbliggaren.se` **and** `dmarc=pass`. Record `header.d`, not merely the word "pass" — a `dkim=pass` on some other domain is not alignment and would not survive `p=reject` | | |
| 38 | **MEASURED 2026-10-24.** DMARC aggregate reports actually arrive, which the record's presence does not establish | Klas reads `dmarc@jobbliggaren.se` in STRATO's webmail and reports the count and the reporting organisations only, never a report's content. ⚠ Aggregate reports carry a `source_ip` for **every** sending source, spoofers included, and an IP address can be personal data (C-582/14 *Breyer*). The legal basis (Art. 6(1)(f), recital 49), the mailbox's retention and STRATO as recipient are recorded in `gdpr-processing-register.md` (gitignored, main checkout), and the privacy policy describes the reports since #2217; ingesting them into the app is ADR 0185's. The address **must** be on `jobbliggaren.se`: RFC 7489 §7.1 (RFC 9990 §4 since May 2026) makes an off-domain destination conditional on a `<policy-domain>._report._dmarc.<destination>` record, and `jobbliggaren.se._report._dmarc.gmail.com` was measured NXDOMAIN 2026-08-09 — a Gmail `rua=` would look correct and collect nothing | `rua=mailto:dmarc@jobbliggaren.se` published 2026-10-17 (row 36's `_dmarc` leg, re-read 2026-10-24). Klas, 2026-10-24: 8 messages in the mailbox, all aggregate reports from Google, the first received 2026-10-19 | 2026-10-24 |

- **Backup and restore** — [`backup-restore.md`](backup-restore.md) (#197): the nightly job,
  the split-dump model, retention, and the restore procedure. **The target is Scaleway Object
  Storage (chosen and measured 2026-12-01): bucket `jobbliggaren-backups` in Project
  `jobbliggaren-backup`, region `fr-par`** — rows 27b′–27e′; the processor's Art. 28 evidence is in
  the register. The first backup ran 2026-12-01 and the three timers are enabled. **Escrow of the age private key is ~~the same gate as row 26 above and equally
  undecided~~ — the two separated on 2026-08-12: row 26 is decided and dated, row 32's FORM is
  decided (ADR 0129, same device permitted) and the identity exists since 2026-08-12, so the
  row was open on nothing but Klas's escrow confirmation — which he gave 2026-08-12, so ROW 32 IS
  CLOSED AND DATED and both escrow rows are now shut. The 2026-08-09 identity is REVOKED.**
- **Master-key operations** — [`master-key-ops.md`](master-key-ops.md) (#198): the injection
  procedure, the per-boot re-injection this model requires, rotation and its drill, and
  recovery. Key-**access** detection is not there either: it is dispositioned to #1201, and
  what #198 delivers is **absence** detection — since #1329 in two units, one per set:
  `jobbliggaren-secrets-present.timer` (crypto) and `jobbliggaren-host-secrets-present.timer`
  (#197's host-only credential).
- **Host detection and alerting (gate M-7)** — the obligation and its `Hemvist` are
  [#1201](https://github.com/klasolsson81/jobbliggaren/issues/1201); the host-level half
  (auditd or equivalent, file-integrity monitoring, log shipping off the box, something
  that pages a human) was re-homed there by Klas 2026-08-06 rather than being carried by
  #196's closure. **The mechanism and its own verification log now live in
  [`host-detection.md`](./host-detection.md)** — auditd watch rules, a journal retention
  floor, and a heartbeat that reads `systemctl --failed` on a cadence and pings a dead-man
  expecter. **Log shipping is deliberately NOT part of it** and stays with #1175.
- **The production log sink** — #1175, unbuilt and unowned. Docker's log rotation above is
  a disk control, not a log sink. **What changed 2026-08-10:** M-7 took the *cadenced
  reader* half that this file and `backup-restore.md` had informally annexed to #1175 —
  a heartbeat **will read** the failure list every fifteen minutes **once it is installed on the
  box**, which has not happened yet — the rows in [`host-detection.md`](./host-detection.md) §7
  are what discharge it, not this merge. #1175 still owns the sink,
  the off-box corpus, and the retention that would survive a root attacker.
- **Gate B-1's cutover.** ⚠ **The corpus no longer waits for it** — it was loaded 2026-08-17
  (`release-checklist.md` §2.6 point 3.5). #198 shipped the repair (see §2
  and [`master-key-ops.md`](master-key-ops.md)), but **shipping a mechanism is not closing a
  gate**: the key is not moved on this box until the operator performs the cutover, and B-1 is
  discharged only when rows 21–25 in §5 carry measurements. **The cutover HAS since been
  performed — 2026-08-12 injection, 2026-08-15 reboot drill and rotation to `local-v2` — so the
  first clause is history; the second still binds. ~~TWO rows hold it, not one: row 23's second
  half is unmeasured, and row 22 carries a measurement that says its Property is FALSE.~~
  **BOTH OF THOSE WERE DISCHARGED 2026-08-16** at the [#734](https://github.com/klasolsson81/jobbliggaren/issues/734)
  visit: row 22's journal is clean for all four secrets and the generation is rotated to
  `local-v3` ([#1343](https://github.com/klasolsson81/jobbliggaren/issues/1343) closed), and row
  23 carries both halves. **Read what that does and does not settle.** The predicate as written —
  *"rows 21–25 carry measurements"* — is now **literally satisfied by all five**, because row 24
  does carry one. ~~The reservation against 24 is about that measurement's interpretation~~ —
  **that reservation is gone as of 2026-08-16.** api's own log names the refusal
  (`InvalidOperationException` naming the absent master-key file and the remedy), obtained with a
  targeted stop-rename-start rather than a reboot, so the *designed*-refusal half rests on the
  application's own words instead of on correlation. `139` is still SIGSEGV and is filed as its own
  defect ([#1355](https://github.com/klasolsson81/jobbliggaren/issues/1355)) — a defect in the exit
  code, not in the refusal.

  **B-1 IS CLOSED (Klas, 2026-08-16).** All five rows carry measurements and the Properties hold.

  ⛔ **That discharges B-1 and releases nothing on its own**, and
  `JobTech__IngestEnabled=true` is **not** authorised by it. The gate that bites at the corpus load
  is **Art. 28** — `release-checklist.md`'s corpus gate is its single home; read the state there,
  never here. ⚠ **Discharging it releases nothing on its own** — the
  same misreading this paragraph exists to prevent applies to it exactly as it applied to B-1. **#1199** and **#1201** are open beside it. ⚠ **#1199 is where the Netcup DPA lives** — it is
  that issue's fifth acceptance criterion, the blocking Klas-owned one, and the DPA has **no
  separate issue**. #1199 is *broader* than the DPA (policy copy, ROPA, `BUILD.md`, the parity
  test), which is the trap: it can close on those and leave the blocking leg untracked if a reader
  assumes the DPA is filed somewhere of its own. An earlier draft of this paragraph said exactly
  that, and it was measured false.

  ⚠ **#1201 is not an equal third at this moment, and that is a grading, not an opinion.** It is
  gate **M-7**, graded `Major` by `security-auditor` 2026-08-04 with a conditional escalation
  written into the issue: *"M-7 becomes a `Blocker` if ADR 0123 is still ungranted **or
  unmitigated** at first real user data."* ⚠ **That is a disjunction of two arms, and only the
  first is discharged — and discharging it buys less than it looks.** Klas **granted ADR 0123 on
  2026-08-16**, which closes `ungranted` **literally**. ⚠ **Functionally it gives no coverage at
  the moment M-7 is evaluated:** the acceptance holds expressly only *"while the box carries no
  real user data"*, and M-7 is evaluated **at** first real user data — so it lapses by its own
  terms exactly where the condition is read, which is the act this paragraph governs.
  `unmitigated` is measured **OPEN** besides — neither the separate automation key nor the
  `Cmnd_Alias` narrowing is built, and that file's own provisioning step still sets
  `jpadmin ALL=(ALL) NOPASSWD:ALL`. ⚠ **And it cannot be closed by building them:** both are void
  as written, measured 2026-08-17. The derivation has one home —
  `vps-base-hardening.md` §11.
  ⛔ **`security-auditor`'s ruling 2026-08-17: M-7 DOES convert at first real user data**; see
  `release-checklist.md` §2.6 point 3.5 for what would actually discharge it. ⚠ **Do not enumerate
  it here** — she restated requirement (1) the same day, and the earlier enumeration named as
  necessary work the two mechanisms she now expressly excludes. The condition rests on the
  CAPABILITY, never issue numbers (#196 has been closed since 2026-08-08; both legs are homed at
  #1201). Hers to grade, not a later reader's to
  derive. Both of #1201's detection legs are still unverified on
  `host-detection.md`'s verification rows. ⚠ **Whether the second arm is discharged is `security-auditor`'s to say and
  never a later reader's to derive** — #1201 states that of this grading in as many words, and
  CLAUDE.md §9.6 puts severity with the reporting agent. Do not read the grant as closing M-7.

  This paragraph is the reader for all of that: **if it and the rows ever disagree, the
  disagreement is the defect.**

  ⚠ `company_register` is a separate question and this closure says nothing about it either: it has
  no encrypted column and holds registered legal entities' business data — ADR 0091 says *"not `personuppgift` **in the ordinary case**"*, and that hedge is its own, kept because a registered name can carry a natural person's — with sole traders excluded
  twice (SCB-side `Juridisk form ≠ 10`, plus an `IsPersonnummerShaped` guard at persist). The
  defensible claim is **"no personnummer by design"** rather than "not personal data" — the erasure
  cascade files its columns under `SeparateProcessing`, not `NotRecruiterData`. **The rows 21–27 index paragraph in §5 carries this
  same correction and names this point in turn; if the two ever disagree again, that disagreement
  is itself the defect — and it has already happened once, in the direction of updating the row
  paragraph and leaving this one stale.** **Klas confirmed the sequencing
  2026-08-05: the stack may be deployed and every cutover proof taken with the key as it was,
  because the box holds no user data — but the recruiter contact records must not land
  ~~until B-1 is closed~~ ~~until `release-checklist.md`'s CORPUS GATE is ticked~~ ~~until **#1240**
  is closed~~ until **Klas gives an explicit written GO**.** ⚠ **Corrected FOUR times on 2026-08-16,
  each time by the previous correction's own
  success.** First: B-1 closed and the corpus gate had not, so *"until B-1"* read as satisfied and
  would have permitted the very load it was written to prevent. Then the Art. 28 conditions were
  discharged the same day, and *"until the CORPUS GATE is ticked"* inherited the identical defect
  within hours. Then *"until the item authorises it"* inherited it again, because the item has one
  binary and no `authorises` state to read. Then *"until #1240 is closed"* — better, because a
  superset cannot be satisfied by one leg discharging, but still a **state**: an issue closes as
  duplicate, superseded or by a sibling PR's squash without any legal gate moving.
  **The durable form is not a state at all.** Klas's GO is a **decision**
  (`release-checklist.md` §2.6 point 3.5, Klas 2026-08-16): no discharge, tick, closure or
  measurement can satisfy it by inference. Nothing mechanical enforces it; this
  paragraph is the reader. Beside Art. 28 the corpus also waits on **#1199** — the policy/host
  row — whose fifth acceptance criterion **is** the signed Netcup DPA (blocking, Klas-owned; it has no issue of its own),
  and on **#1201**, whose M-7 grading can still convert to Blocker at first real data: Klas
  granted ADR 0123 on 2026-08-16, but that escalation is **two-armed** and the mitigation arm is
  open (see the rows 21–27 paragraph, which carries that reasoning and is its single home).
- **The edge binary is ours, not upstream's, and the scanned image must be the published
  one.** `deploy/caddy/Dockerfile` compiles caddy rather than taking it from the published
  tag, so "we run stock caddy 2.11.4" is no longer true when reading an upstream bug report.
  It is also non-deterministic in three ways — a floating builder tag, `apk upgrade`, and
  live Go module resolution — which means **a rebuild is a different artefact than the one
  trivy approved**. Whatever publishes must promote the image it scanned (scan and push the
  same loaded image, or push by digest), never rebuild from the Dockerfile for the push.
- **Publishing the images this stack pulls** — `.github/workflows/release-images.yml`,
  delivered by #1225 and no longer owed. It builds, Trivy-gates and pushes the five images
  hourly (`sha-<short>`), then publishes one release record for them and moves `dev` and
  `latest` to it (§3b, ADR 0149), because automerge merges as a GitHub App and
  app-triggered events start no workflow runs. Named here because an earlier
  revision of this bullet said it was "not built yet" and that a `docker compose pull`
  would find no tags — false since #1225, and a reader acting on it would conclude §3
  cannot run.
- **That Trivy gate speaks once, at build time, and a second workflow is what speaks after**
  (#1519). `release-images.yml` skips build, scan and push entirely when the current `main` SHA
  already has a release record that proves itself, so a published image was never rescanned: no GitHub Actions event fires on a published advisory, Dependabot proposes
  nothing for a floating base tag, and the only thing producing a new image was a merge for some
  unrelated reason. `.github/workflows/rescan-images.yml` runs daily at 05:05 UTC and scans the
  **published digests** — `latest`, which follows `dev`: what an *unpinned* box applies — with
  the same parameters
  (`HIGH,CRITICAL`, `ignore-unfixed`), so the claim it makes is *"this artefact would not pass
  today the gate it passed when it was built"*. **Under a release pin it is not scanning what
  you are running**: the rollback procedure in §3b pins an older release, and the rescan still
  measures `latest`, which is then a *newer* image than the one on the box. There is no fix for
  that in CI, which cannot read this box's pin file — so during a pinned rollback, treat a green
  rescan as saying nothing about the running containers. It **detects and does not
  repair**: the repair is a merge, which yields a new SHA and sends the image down the existing
  publish path. It carries **no** write permission of any kind and is deliberately **not** in
  `ci`'s required set. Its intended reader is the scheduled-run failure notification; that link
  is not yet measured, and the workflow's own header says so.
