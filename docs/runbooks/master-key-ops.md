# Master-key operations — injection, rotation, recovery

**Scope:** the field-encryption master key and the three pseudonymisation peppers on the
production box. **This runbook owns itself** — #198 closed 2026-09-06 on Klas's decision. Its
decisions live in ADR 0049 `Amendment 2026-08-09` (ADR 0050 gates B-1, M-3, M-2); its
measurements in [`vps-deploy-stack.md`](vps-deploy-stack.md) §5 rows 21–27 and 32b.
**Host:** Netcup RS 1000 G12, Debian 13 (trixie), Nuremberg.
**Related:** [`vps-deploy-stack.md`](vps-deploy-stack.md) (the stack itself) ·
[`vps-base-hardening.md`](vps-base-hardening.md) §7–§8 (the memory hygiene this depends on).

---

## 1. The model, in one paragraph

The four crypto values live **only in RAM**: as files on `/run/jobbliggaren/secrets`
(tmpfs) and, from there, in the api and worker process memory. There is **no encrypted copy
on disk anywhere on this box**, and that is the decision rather than an omission. Every
reboot destroys them and an operator must re-inject.

> **ESCROW IS A HARD PREREQUISITE TO CUTOVER. ~~UNDECIDED AS OF 2026-08-09~~ — DECIDED BY KLAS
> 2026-08-12, in a form this runbook did not anticipate.** With no
> at-rest copy, an off-box escrow is the *only* recovery path: an operator who loses these
> values destroys every encrypted field and every pseudonymised lookup irreversibly. The
> senior-cto-advisor escalated the decision to Klas and bound it as a hard prerequisite — it is
> a risk acceptance, which CLAUDE.md §9.6 makes Klas's to grant and never a session's to claim.
>
> **The form: two plaintext copies on Klas's own devices. No password manager, and there will
> not be one for this.** Recorded in `vps-deploy-stack.md` row 26 with its ground and its
> expiry, and the concession — including that the age private key may share the device holding
> `jobbpilot_vps_ed25519`, over `security-auditor`'s objection — in **ADR 0129** (gitignored per
> §6.5, like every ADR from 0071; if it is absent from your checkout the decision and its ground
> are summarised in `vps-deploy-stack.md` rows 26 and 32, which are tracked). An earlier
> draft of this runbook stated the escrow as delivered fact when it was not; this one states it
> as decided, which it now is, and points at where the reasoning lives rather than restating it.
>
> Current recovery evidence is recorded under §5. The backup age identity's dated custody
> record belongs to [`backup-restore.md`](backup-restore.md) §1; neither historical record
> substitutes for a current recovery check.
>
> **One measured input for that decision, because it is new:** `OLD_KEY` in step 3 lives on
> tmpfs like everything else here. A reboot between step 4 and step 9 therefore destroys BOTH
> the retiring key and the live one — the live one is escrowed at step 4, the retiring one is
> not. If rows are still wrapped under the retiring key at that moment (a rollback at step 5, or
> a partial rotation), the loss is total. So an escrow that merely *replaces* on rotation
> reproduces the failure this runbook just repaired, one layer outside the box: it has to cover
> the rotation window — both generations, bytes and identity.

**Why not a sealed blob on disk.** Gate B-1's own text names two mechanisms — a TPM-bound
`systemd-creds` credential, or sops+age into tmpfs — and measurement on 2026-08-09 exhausted
both: `systemd-analyze has-tpm2` reports `partial` with no `/dev/tpm0` and no libtss2, and
`sops` is absent from apt on trixie. Without a TPM, a `systemd-creds` blob and
`/var/lib/systemd/credential.secret` travel together in any disk snapshot, so that branch is
obfuscation rather than encryption; an on-disk age key is the same thing with one more
supply-chain dependency. The gate's *requirement* is "never plaintext on disk", and keeping
the key only in RAM satisfies it more strongly than either named option would have.

**The box was already built for this.** `vps-base-hardening.md` §8 removed disk swap,
configured zram with no writeback device and discarded core dumps; §7 already recorded
"every reboot also destroys the RAM-held key and requires re-injection" as the operating
model, with `Automatic-Reboot "false"`.

**The cost, stated plainly.** After an **unplanned** reboot, api and worker crash-loop until
someone injects. `jobbliggaren-secrets-present.timer` puts that on `systemctl --failed`
within two minutes — the box's only alarm surface, since no log sink exists (#1175).

**That last sentence holds only once the timer is ENABLED — and since #1329 nothing outside this
runbook gates that.** The timer used to share one predicate with #197's host-only backup
credential, so its absence failed the whole check and the crypto alarm could not be armed until an
unrelated ops half landed. `--check` now answers for the crypto set alone, so §2 enables the timer
in the same visit as the install. Install **without** enabling and there is no path at all from a
fail-closed outage to a human: a crash-looping container never reaches `systemctl --failed` on its
own, and `jobbliggaren-heartbeat.sh`'s P1 — the box's only *outbound* channel — is precisely "that
list is clean". The cost above is then the crash-loop **without** the alarm.

---

## 2. Files and units

| Path | What |
|---|---|
| `/run/jobbliggaren/secrets/` | tmpfs staging dir. **`0700 root:root` at boot** (`/etc/tmpfiles.d/jobbliggaren.conf`), **raised to `0710 root:<container-gid>` by the injection script**. Two actors, two states — and with the `:` prefix tmpfiles can never produce the second one, so a `WRONG MODE` from `--check` **naming this directory** means the injection has not run (since #1320 the same run can also emit one naming `deploy/.env`). **A third actor reads it since #1295, and only reads:** `jobbliggaren-reconcile.service` re-asserts the ownership against the image it is about to apply, and refuses the apply rather than repairing anything |
| `…/FieldEncryption__LocalMasterKeyBase64` | the master key, `0400` |
| `…/FieldEncryption__LocalMasterKeyId` | key identity, not a secret — the rotation marker |
| `…/AuditPseudonymization__PepperBase64` | pepper |
| `…/CompanyWatchPseudonymization__PepperBase64` | pepper |
| `…/CvReviewFingerprintPseudonymization__PepperBase64` | pepper |
| `…/Email__Scaleway__SecretKey` | **the transactional-mail key, and the only secret here that DIES ON A DATE.** Scaleway caps an API key at one year and has no instance-role equivalent. **Current key: expires `2027-08-16`** (issued 2026-08-16, access key `…P9DRX`, bearer = the IAM *application* `Jobbliggaren`; read in the console 2026-08-16, #183 E4). Rotation is **`release-checklist.md` §2.5 point 1 leg (e) precondition 3**'s, not this runbook's. `EMAIL_SCALEWAY_KEY_EXPIRES_AT` in `deploy/.env` carries the same date and `--check` reads it: **expired** exits non-zero onto the fault surface, while the advance notice is a journal line at exit 0 — the split, and why a lead time may not latch that surface, is argued once in that script's `EXPIRY_NOTICE_DAYS` header. **So this row is a record and NOT a reminder with a reader:** nothing pages anyone before the key dies. That half is [#1267](https://github.com/klasolsson81/jobbliggaren/issues/1267)'s calendar-obligation class — this row satisfies its AC 1 (the date is registered); its AC 2, the reminder itself, is not built |
| `…/Email__Scaleway__ProjectId` | project selector, **not a secret and NOT on a rotation clock** — it changes only if the project does. Delivered through the same seam as the key above and therefore easy to sweep into one "rotate the Scaleway credentials" step; they are two lifecycles and the injection script's `SCALEWAY_SECRET_KEYS` comment is that distinction's home |
| `/run/jobbliggaren/api-secrets/Email__ScalewayRead__SecretKey` | **the read key for `/admin/e-post`** (#1981 PR 2, ADR 0179), in a directory only the api mounts. It also **dies on a date**: **current key expires `2027-10-20` 09:09 CEST** (issued 2026-10-20, bearer = the IAM *application* `jobbliggaren-tem-read`, read in the console by Klas 2026-10-20 when he generated it). It is **not** on the `--check` alarm surface: a dead read key answers 401, which `/admin/e-post` shows as its own line to its only reader. Rotation, with its step that re-reads the API for content-bearing reads, is `admin-email.md` "Placing, rotating and removing the read key". **This row is a record and NOT a reminder** |
| `/run/jobbliggaren/worker-secrets/Dmarc__Mailbox__Password` | **the password of `dmarc@jobbliggaren.se`** (#1981 PR 4a, ADR 0185), in a directory only the worker mounts (`0700 root:root` at boot, `0710 root:<worker gid>` once injected; the file `0400`, owned by the worker uid measured from the worker image). Holder: the worker only. Issued by Klas in STRATO's customer login (the date lives in his GO record); no provider expiry is recorded (unmeasured), so it is **not** on an expiry arm of `--check`. **Held in the key copy** (§3.0, Klas 2026-12-29) and in no other escrow; without the copy, recovery is a new password in STRATO and a new injection. It is the same credential as the mailbox's webmail and SMTP login, so it can send DMARC-passing mail as `dmarc@` and delete the reports (the residual ADR 0185 states). **Rotate on:** R1 a suspected compromise of the box, the worker image or any secret on it; R2 the value appearing in any transcript, chat, log or file other than the key copy; R3 a change in who operates the box or holds the STRATO customer login. **Procedure:** new password in STRATO → remove the file → Klas injects it from his own terminal (`JBL_INJECT_DMARC_MAILBOX=1`) → recreate the worker with `--force-recreate` under the reconcile lock → read the next run's `last_success_at` (`admin-email.md`). CC never types, reads or prints it, and Klas runs `scripts/box-restart.py` himself |
| `/run/jobbliggaren/worker-secrets/ScbRegister__ApiKey` | **SCB's register API key** (#2403, ADR 0198), personal to Klas, in the same directory with the same modes. Holder: the worker only. It **dies on a date**: **`2028-09-30`**, derived on 2026-12-22 from SCB's e-mail of 2026-09-30 and the two years SCB gives a key. ⚠ **SCB has not stated the date itself**, so it can be off by the days between issue and e-mail. **Reader:** Klas. `/admin` (Tjänster) warns him from 90 days before the date it is given in `SCB_REGISTER_KEY_EXPIRES_AT`. It is **not** on the `--check` alarm surface: `systemctl --failed` latches, so a key left unrenewed there would hide a new fault. **Renewal, and what to do on suspected exposure:** `scb-live-population.md` §10; this row and the `.env` line get the new date in the same sitting. Klas types the key himself, or lets `scripts/box-restart.py` inject it from the key copy (§3.0, Klas 2026-12-29), and runs that script himself; CC never types, reads, hashes or prints it |
| `/run/app-secrets` | the same directory as api and worker see it (read-only bind mount) |
| `/run/jobbliggaren/host-secrets/Backup__RcloneConfigBase64` | **#197, and mounted into no container.** `0400 root:root` in a `0700 root:root` directory. Injected by the same script, in the same run — but demanded by `--check-host` and by no other predicate, so its absence gates its **own** timer and nothing else (#1329). It also **dies on a date**: the rclone config carries a Scaleway API key, and **the current key expires `2027-12-01` 13:51 console time** (issued 2026-12-01, access key `…CHY2D`, bearer = the IAM *application* `jobbliggaren-backup`, preferred Object Storage Project `jobbliggaren-backup`; read in the console 2026-12-01, #197). A dead key stops the nightly upload. **Rotation:** generate the new key from IAM → Applications → `jobbliggaren-backup` → API keys, never from IAM → API keys (on 2026-12-01 an application bearer chosen there produced an OWNER key); an agent driving the console reads nothing on that tab (no find, page read or screenshot) from Generate until the key dialog is closed and the page reloaded, because the dialog's text stays in the page, and Klas copies the secret; read the new row's bearer and preferred Project before using it; rebuild the config (`backup-restore.md` §2 carries its shape), remove this file, re-inject, confirm by a yes/no hash comparison, run `jobbliggaren-backup.service` by hand, then delete the old key and re-read `vps-deploy-stack.md` row 27e′ in the same sitting. A new key needs no policy change and inherits the address lock: the bucket policy grants the IAM application, from the box's own addresses only (`backup-restore.md` §4 Retention), so the new key's run by hand is on the box and nowhere else; last, count the session's transcript files that hold the new secret (the value read inside the command, never printed), expecting 0. **This row is a record and NOT a reminder** |
| `jobbliggaren-inject-secrets.sh` | injection (interactive), `--check` (crypto absence + at-rest posture) and `--check-host` (host-only absence) — **two detectors, one per set, one per owner** |
| `jobbliggaren-secrets-present.{service,timer}` | runs `--check` at boot + every 10 min. Enabled in the same visit as the install below; it owes #197 nothing |
| `jobbliggaren-host-secrets-present.{service,timer}` | runs `--check-host` at boot + **hourly** — the resolution that matches "tonight's backup will not upload", not "the site is down". Installed with the pair above; **enabled only once the rclone config exists** |

**File names are .NET configuration keys** with `__` as the section delimiter. That is the
contract, not an implementation detail: it is what `AddKeyPerFile` expects, so the reader can
be swapped for the first-party package later without touching this box.

### Install (once)

```bash
sudo install -m 0644 /opt/jobbliggaren/deploy/systemd/jobbliggaren-tmpfiles.conf \
  /etc/tmpfiles.d/jobbliggaren.conf
sudo systemd-tmpfiles --create /etc/tmpfiles.d/jobbliggaren.conf
sudo install -m 0644 \
  /opt/jobbliggaren/deploy/systemd/jobbliggaren-secrets-present.service \
  /opt/jobbliggaren/deploy/systemd/jobbliggaren-secrets-present.timer \
  /opt/jobbliggaren/deploy/systemd/jobbliggaren-host-secrets-present.service \
  /opt/jobbliggaren/deploy/systemd/jobbliggaren-host-secrets-present.timer \
  /etc/systemd/system/
sudo systemctl daemon-reload
```

**Both pairs are installed here; the two are ENABLED at different moments, and which one waits is
the whole of #1329.** Each timer is armed by the set its own detector reads, and neither can be
enabled before that set exists: a timer enabled against an absent set fails on **every** fire.
`--check` demands the crypto secrets, their directory's mode **and owner**, `deploy/.env`'s **owner and mode** (both since #1320/#1319), and `deploy/.env`'s mail configuration
(an invalid `EMAIL_PROVIDER` — `Ses` and `Resend` among them, since both arms are gone and reach the
same `else throw`; `Resend`'s went in `3ee3d85c` (#1237) and `Ses`'s in `b71c14de` (#183 E1) — and,
under `Scaleway`, its two secrets **plus the region**, each named separately by the script). `--check-host` demands #197's
`Backup__RcloneConfigBase64`, and nothing else — which is why an absent backup credential no longer
holds the crypto alarm down.

**And a permanently failed unit is not merely an unread list.** Where `jobbliggaren-heartbeat.timer`
is enabled and reaching its expecter, P1 in `jobbliggaren-heartbeat.sh` is `systemctl --failed`
being *clean*, so a permanently failed unit holds that surface red and makes M-7's P1 vacuous for
as long as it stands — one page at the transition, then silence, never a page per run
(`jobbliggaren-heartbeat.sh` carries the grounding). The other failed units are still *listed* — `check_failed_units`
posts every name — but a predicate that is false continuously carries no information, which is the
same argument `jobbliggaren-heartbeat.sh` makes for its own exit contract. It records the same
sequencing for the same reason.

```bash
# After §3 has injected the CRYPTO secrets — which it always does, and first:
sudo systemctl enable --now jobbliggaren-secrets-present.timer

# After §3 has injected Backup__RcloneConfigBase64 — which an operator who does not hold the
# rclone config yet cannot do. Enable this one the day that file exists, and not before:
sudo systemctl enable --now jobbliggaren-host-secrets-present.timer
```

> **Only the second line can be deferred, and that is the point of the split.** §3 writes the
> crypto secrets before it prompts for anything host-only, so by the time you reach this block the
> crypto set is either complete or the run aborted — there is no state in which you have injected
> and the first line should wait. The unit files of a deferred pair are installed and inert (the
> service carries no `[Install]` section — only the timer does).
>
> **What deferring the HOST timer costs, in full, because a cost that is understated is not a
> decision:** an absent backup credential is on no surface at all. `jobbliggaren-backup.service`
> and `jobbliggaren-logship.service` both carry `ConditionPathExists` on that file and **skip**
> rather than fail — inactive, logged, not failed — deliberately, so they never latch. The skip is
> silent, so a box can go indefinitely without a working backup and nothing says so. That is what
> this timer exists to report, and it reports nothing until it is enabled.
>
> **What deferring it no longer costs:** the crypto alarm, `--check`'s other detections (wrong
> directory mode, invalid `EMAIL_PROVIDER`, SES boot refusal), and §7's unplanned-reboot series.
> All three ride the first line, which owes #197 nothing. Before #1329 they were held hostage to a
> credential whose absence means only that tonight's upload will not happen.
>
> **You are reminded by §3, not by a table.** The host enable step is repeated at the end of §3,
> where an operator stands when the credential finally is injected. `host-detection.md` §7's
> floor-set row is what must be **re-measured** once either timer is enabled — it is a dated
> measurement, not an instruction, and nothing in it will prompt you.

There is deliberately **no unit that starts the stack** and none that unseals anything — with
no at-rest copy there is nothing to unseal, so the `Before=docker.service` ordering problem
does not exist here.

---

## 3. After every reboot — inject

### 3.0 The script that does all of it

`scripts/box-restart.py`, run by Klas on his own computer, does this section and the Redis
recreate and reconcile that follow it. The rest of §3 is what it does by hand, for when it stops.

| Situation | Command |
|---|---|
| The box restarted by itself, or crashed and is up again | `python scripts/box-restart.py recover` |
| Planned restart, for a new kernel | `python scripts/box-restart.py restart` |
| netcup asks for a power cycle (a new KVM version) | `python scripts/box-restart.py restart --power-cycle`, then press Start in the panel when told to |
| Is everything ready? Changes nothing | `python scripts/box-restart.py check` |
| **After every key rotation or new key** | `python scripts/box-restart.py save-keys` |

- **The key copy** is `~/.jbl-escrow/box-keys/keys.json`, readable by Klas's account and SYSTEM only.
  After a crash the box has no keys left to compare with, so `recover` injects what the copy holds and
  prints when it was saved. ⚠ Only the master key's name is checked against the database: a pepper or a
  provider key rotated after that date goes in with its old value. `restart` refreshes the copy first.
- **What the copy holds:** every key file on the box, the DMARC password and SCB's key included (Klas's
  decision 2026-12-29: without them `recover` cannot finish alone). It is plaintext.
  ⚠ **If that computer or a backup of its disk is lost or stolen, every value in the copy is rotated**,
  together with the box's SSH key: the master key by §4, the others where §2 says.
  Except the three peppers: replacing one permanently breaks what is stored under it (§5.3), so Klas
  decides that separately.
- **Klas runs every command in the table himself**, `check` included: each one reads all key files.
- `save-keys` refuses while `OLD_KEY` is on the box, and when the key's name differs from the database.
  When the master key has changed it keeps the previous copy as `keys-before-<time>.json`, under the
  retirement predicate in §5.3.
- **The key identity** comes from the copy and is compared with `user_data_keys` before anything is
  written. If they differ it stops without injecting.
- `recover` can be run again at any point. Keys that are in place are never overwritten.
- A reboot from inside the box does not activate a new KVM version. Only a full stop and start does.
- It does not enable or disable any timer, the log archive's pair included. If that pair is enabled,
  read the warning below before running it.
- It cannot rebuild a lost disk or a new machine. That is [`backup-restore.md`](backup-restore.md).

First used 2026-12-29, when netcup power-cycled the box for a hypervisor security update: down 10:24,
applied and healthy 10:28.

### 3.1 By hand

⛔ **BEFORE YOU RUN THAT COMMAND — with the archive timers enabled, the injection IS the firing of
the log archive, and there is no second gate after it.** The injection creates
`Backup__RcloneConfigBase64`, both services' `ConditionPathExists` starts passing, and
`jobbliggaren-logship.timer` (`OnCalendar=*:17`, `Persistent=true`) fires within the hour with no
cursor — the whole-journal run.
**Re-measure the journal here.** The discharge recorded later in this section is dated and is never
inherited.

If it cannot be re-measured in this visit, disarm **both** timers before injecting:

```bash
sudo systemctl disable --now jobbliggaren-logship.timer jobbliggaren-logship-fresh.timer
```

⚠ A disarm takes down the archive and `-fresh`, its only staleness probe, in one command; re-arming
is #2359. ADR 0126's "What this decision does NOT do" names journal erasure among what local
detection cannot see; the off-box archive is that mitigation.

⚠ **Disarming the shipping timer alone is the trap, and it fails in the more dangerous direction.**
`-fresh` carries the same `ConditionPathExists`, so its shield lifts at the same injection; `--check`
then dies on the absent stamp (`shipping has never succeeded`) and lands in `systemctl --failed`,
i.e. M-7's **P1**, which the heartbeat puts into `/fail` every 15 minutes — the heartbeat's cadence,
not the probe's, since `-fresh` itself runs hourly. ⚠ A POST cadence, not a page cadence:
`systemctl --failed` **latches**, so the expecter notifies on the transition and a second genuine
fault inside the window changes only a body nobody reads. It stays latched because the hand-start that would clear it is not
available to you: mechanically it runs fine with the timer disabled, but it would ship the very
journal you disarmed for.

```bash
sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh
```

What it does, in order:

1. **Refuses a non-terminal stdin.** Piping a value in would put it in argv and in shell
   history; `/proc` is world-readable, so a secret on a command line is published to every
   local process.
2. **Measures the container runtime uid AND gid out of the api image** rather than hardcoding
   or deriving them. Group traversal is the container's only way into a `0710` directory, so
   an image where gid differs from uid would make the mount unreadable — and the app would
   then report a *missing key* rather than a permission problem.
3. **Asks for the key identity first**, defaulting to `local-v1`, and writes it before the
   key bytes. Identity and bytes are one unit: a v2 key stamped `local-v1` makes the next
   rotation's compare-and-swap skip exactly the rows it must not skip.
4. Prompts for each **crypto** secret with `read -rs`, validates that the master key decodes to
   32 bytes, and creates each file `0400` owned by the measured uid. The Scaleway credentials are
   prompted for only under the condition the script states (provider `Scaleway`, a `_FILE`
   pointer, or `JBL_INJECT_SCALEWAY=1`), and they are **two** secrets with separate rotation
   lifecycles — `Email__Scaleway__SecretKey` and `Email__Scaleway__ProjectId` — not two halves of
   one credential (#183).
5. **Prompts for `Backup__RcloneConfigBase64` last, unconditionally, and to a different
   destination** — `/run/jobbliggaren/host-secrets/`, `0400 root:root`, mounted into no
   container (#197). It is validated for base64 *decodability*, not for a byte length: it is the
   base64 **of** an rclone config file, produced with `base64 -w0 < rclone.conf`.

> **IF YOU DO NOT HAVE THE RCLONE CONFIG YET, READ THIS BEFORE RUNNING §3.** That prompt is not
> gated on anything, and an empty answer aborts the run: `REFUSING: Backup__RcloneConfigBase64
> was empty or whitespace-only`, exit 1, and the closing `Injected.` line is never printed. **The
> crypto secrets are already written at that point** — they are written first — so this is the
> expected shape of a deferred injection and not a failed one. Verify it that way instead:
>
> ```bash
> sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh --check
> # expect exit 0 and `all secrets present in /run/jobbliggaren/secrets` — NO MISSING line at all
> sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh --check-host
> # expect exit 1 and EXACTLY ONE MISSING line, naming
> #   /run/jobbliggaren/host-secrets/Backup__RcloneConfigBase64
> docker inspect -f '{{.State.Health.Status}}' jobbliggaren-api    # expect: healthy
> ```
>
> **THIS RECIPE INVERTED AT #1329, AND AN OPERATOR WORKING FROM MEMORY WILL READ IT BACKWARDS.**
> Until then one `--check` answered for both sets, so this state produced exit **1** with one
> `MISSING:` line — and that non-zero exit was the thing you confirmed. It is now exit **0** with
> no `MISSING:` line at all, because `--check` reads nothing that is absent here. A green `--check`
> in this state is the correct result and not a detector that has stopped working: the line naming
> the file moved to `--check-host`, which is where the deferral now lives.
>
> **Run both, and read the `MISSING:` line rather than only an exit code.** `--check-host` alone
> cannot tell a deferred injection from a failed one — it exits 1 in both, and only `--check` says
> whether the crypto half landed. Exit 0 from `--check`, one `MISSING:` line from `--check-host`
> naming the host-only path, and a healthy api: that is the whole verification.
>
> **DO enable `jobbliggaren-secrets-present.timer` in this state.** That is precisely what the
> split bought, and §2's first enable line has no other condition. Do **not** enable
> `jobbliggaren-host-secrets-present.timer` — its `--check-host` is the exit 1 above, so it would
> fail on every fire.

> **NEVER ACCEPT THE IDENTITY DEFAULT BLINDLY ON A ROTATED BOX.** After a rotation the box
> holds no record of which identity is in force — tmpfs was cleared by the reboot and `.env`
> no longer carries it. Pressing Enter would stamp `local-v1` onto v2 bytes, and the next
> rotation's `cmk_key_id == 'local-v2'` predicate would then skip precisely those rows, which
> become unrecoverable when the v2 key is discarded. **The answer is recoverable, so look it
> up rather than guessing:**
>
> ```bash
> docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc 'SELECT DISTINCT cmk_key_id FROM user_data_keys'
> ```
>
> For one returned identity, reconcile it with escrow before passing
> `sudo JBL_MASTER_KEY_ID=<value> …inject-secrets.sh`. Multiple identities require the
> partial-rotation recovery in §5; never pass a multi-line result as one identity. The
> identity is also part of what escrow must hold — **the bytes AND the identity**, not just the
> bytes.
>
> ⚠ **AN EMPTY RESULT DOES NOT MEAN THE DEFAULT IS CORRECT.** An earlier version of this line said it did.
> `user_data_keys` is empty
> whenever no DEK has been minted yet — which is true both before the first rotation *and* after
> a rotation performed while the table was empty. **This box has been rotated**: on 2026-08-15
> the identity in force became **`local-v2`** while the query returned nothing. It has been
> rotated again since: the identity in force is **`local-v3`**, and the query names it (read
> 2026-10-19 during the reboot recovery). (Stated by name and not as "the second state": the table
> below has its own numbering, and its second row is the branch that destroys data.) Accepting the default would stamp
> `local-v1` onto v2 bytes — the path `jobbliggaren-inject-secrets.sh` calls, in the comment above
> its identity block, *"a data-loss path, not an inconvenience"*: the next rotation's `cmk_key_id`
> predicate would skip exactly the rows it must not.
>
> So read the query as answering one question only: *which identity do existing DEK rows name?*
> **Empty means it cannot answer**, not that the default is safe. Then:
>
> | State | Identity to pass |
> |---|---|
> | Query returns exactly one value | that value, reconciled with escrow |
> | Query returns multiple values | stop; map every generation under §5 before starting writers |
> | Empty, and no rotation has ever been performed | the default (`local-v1`) |
> | **Empty, and a rotation has been performed** | **read it from escrow — never the default** |
>
Then verify, and do not skip this — the whole point of the model is that a partial injection
looks like a healthy box from the outside:

```bash
sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh --check       # expect exit 0
sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh --check-host  # expect exit 0
docker inspect -f '{{.State.Health.Status}}' jobbliggaren-api    # expect: healthy
```

**Both, after a complete injection.** `--check` alone is a green light over an absent backup
credential — that is the whole shape of the deferred state above, and after a run that reached
`Injected.` it is no longer the state you are in. Each detector answers for its own set and neither
can speak for the other.

api and worker recover on their own restart backoff (`restart: unless-stopped`). **No
`compose up` and no reconcile run is needed**, and neither should be used: a hand-typed
`docker compose up -d` takes no lock and runs no attestation
(`jobbliggaren-reconcile.sh` header).

> ✅ **THE PRECONDITION THIS STOP DEMANDS WAS MET 2026-08-16 — read the rest for the mechanism,
> not as an outstanding blocker.** [#1343](https://github.com/klasolsson81/jobbliggaren/issues/1343)
> is discharged: the journal was vacuumed and then re-measured against **all four** secrets — the
> master key and each of the three peppers, every one with its own positive control — at **0**.
> That is exactly the *"demonstrably free of plaintext key material"* this block asks for, and it
> is the discharge rather than a promise of one. **The stop still binds in one respect and it is
> not the same respect:** the condition expires the moment anything writes key material to the
> journal again, so re-measure before shipping rather than inheriting this line.
> ⚠ `docs/runbooks/log-sink.md` §2 carried the same precondition and had drifted from this one for
> two days; **corrected 2026-08-18** — it now cites this discharge rather than asserting the plaintext
> key as a present fact.
>
> The re-measurement this discharge demands is owed **before** the injection, not here — it is
> stated at the top of this section, where the operator is standing when it can still be acted on.
>
> ~~⛔ **STOP — THIS IS THE FIRST RUN THAT SHIPS, AND THE JOURNAL IS NOT CLEAN (#1343).**~~ The
> injection you just performed created `Backup__RcloneConfigBase64`, which is the file
> `jobbliggaren-logship.service`'s `ConditionPathExists` waits for. Every earlier firing was a
> *skip*, so no cursor exists in `/var/lib/jobbliggaren` — and `jobbliggaren-logship.sh` reads the
> journal from the beginning when there is none. **This command therefore ships the whole journal**,
> which at the time carried the master key in plaintext (discharged 2026-08-16, see above), to an offsite object with no age bound at all
> (`log-sink.md` §2 carries the mechanism and the numbers). Do not run it until the journal is
> demonstrably free of plaintext key material. A **vacuum** produces that state; a **further
> rotation** does not — it retires the generation and leaves its bytes where they are.
>
> This is repeated here rather than left in `log-sink.md` because §3 is where the operator is
> standing when the condition actually comes due — the same reason the host-timer enable step is
> repeated below.

**First bring the clone forward, or the start below runs whatever revision the box is standing
on.** `jobbliggaren-logship.service`'s `ExecStart` points straight into `/opt/jobbliggaren`, and
nothing advances that clone on its own: `jobbliggaren-reconcile.sh` invokes `git` zero times
(measured 2026-08-29), so it moves images and never the working tree. A logship repair merged to
main therefore reaches this box only when the clone is advanced to a release that contains it, and
nothing schedules that — which is why the step belongs at this visit rather than being left to be
remembered. Take it in `log-sink.md` §2's deliberate form, which carries the reason it is never
blind and is not repeated here:

```bash
sudo test -f /var/lib/jobbliggaren/applied-release.env || { echo "REFUSING: no release record has been applied on this box. Until vps-deploy-stack.md §3b Activation has run, its step 6 is the only advance of this checkout."; exit 1; }
sudo git -C /opt/jobbliggaren fetch origin main
sudo git -C /opt/jobbliggaren log --oneline HEAD..<release commit> -- deploy/
sudo flock /run/jobbliggaren-reconcile.lock git -C /opt/jobbliggaren merge --ff-only <release commit>
```

**Then start the archive by hand, once — MANDATORY, not tidiness, whenever
`jobbliggaren-logship.timer` is ENABLED**:

```bash
sudo systemctl start jobbliggaren-logship.service
```

Its `ConditionPathExists` skipped every hourly run while the credential was absent, so the
freshness stamp is now as old as the reboot and `jobbliggaren-logship-fresh` will report the
archive stale — correctly, but for a condition you just cleared. `Persistent=true` does not cover
this: the catch-up firing happened at boot, when there was still no credential. Without this line
the alarm stays lit until the next `:17`, up to an hour, which is exactly the always-lit surface
these units are written against.

**That alarm is a PAGE rather than a lit lamp.** The surface is **P1** (failed units), not the
floor: `check_floor_timers` reads `is-enabled`/`is-active` on TIMERS and is unmoved by a failed
service. `--check` dies on the absent stamp (`shipping has never succeeded`), `-fresh` fires
at `:00` **before** the shipping timer's `*:17`, and a failed unit puts M-7's P1 into /fail every 15
minutes until the first successful ship. This line is what closes that window.

**And enable the HOST absence detector, which is the one §2 lets you defer** (#1329):

```bash
sudo systemctl enable --now jobbliggaren-host-secrets-present.timer
systemctl is-active jobbliggaren-host-secrets-present.timer    # expect: active
```

This is the reminder §2 promised, and it is the only one there is: a deferral leaves no failed
unit, no timer and no row that re-reads itself. **`jobbliggaren-secrets-present.timer` is not in
this block on purpose** — it was enabled at §2 in the same visit as the install, because nothing
about the crypto set was ever deferred once `--check` stopped answering for #197's credential. If
it is somehow still disabled, `systemctl is-enabled jobbliggaren-secrets-present.timer` says so and
§2's first enable line is the fix.

Re-measure `host-detection.md` §7's floor-set row afterwards — a timer belongs in
`jobbliggaren-heartbeat.sh`'s `FLOOR_TIMERS` from the moment it is **enabled**, not from the moment
its unit files were installed, and there are now two of them with two different enable moments.

### If reconcile refuses because the ids moved — repair by re-owning, NEVER by re-injecting

Since #1295, `jobbliggaren-reconcile.service` re-measures the api image's uid/gid before every
apply and refuses when the injected secrets are not readable by the image it is about to run. The
refusal names the axis and prints both ids. It means a base-image bump moved them; it does **not**
mean the secrets are wrong.

**Do not `rm` the files and re-inject.** Re-injection means re-entering the key from escrow, and
it walks straight back into the identity trap above: after a rotation the box holds no record of
which identity is in force, and pressing Enter at the prompt stamps `local-v1` onto v2 bytes. The
values on tmpfs are correct — only their owner is stale. Change the owner:

**`chown -R` from the directory is the wrong tool and it fails silently.** It chowns the operand
itself, so `chown -R <uid>:<gid> /run/jobbliggaren/secrets` leaves the directory
`0710 <uid>:<gid>` instead of `0710 root:<gid>` — the container's own uid becomes its **owner**
and gains `rwx` on the directory holding the master key, where the design gives it `--x`. Nothing
on this box would then say so: `--check` reads the directory's mode and never its owner, and the
reconcile gate reads the directory's group and the files' owner. Both go green on the broken
posture.

**A `sudo … /run/jobbliggaren/secrets/*` GLOB IS NOT RUNNABLE BY THE OPERATOR IT IS WRITTEN FOR,
and the earlier form of this block was.** Your shell expands the glob *before* `sudo` elevates, and
`0710` gives the group `--x` — traverse, not read — so **every non-root user** is denied the
listing the glob needs, group members included. The pattern reaches the tool unexpanded and fails
with `No such file or directory`. Measured 2026-08-15 during row 32b's drill. `find` keeps the
whole expansion inside the privileged process, and `-mindepth 1` excludes the directory
structurally rather than by warning.

**Two forms, and they differ on purpose — do not "correct" one toward the other.** The *repair*
is `-mindepth 1 -maxdepth 1`, because the directory is root's and must not be chowned. The
*posture proof* below is `-maxdepth 1` alone, because the directory is exactly the operand it
exists to show.

```bash
# Both ids are in the refusal message; read them from there rather than re-deriving them.
sudo chown root:<gid> /run/jobbliggaren/secrets     # the directory: root keeps it
sudo find /run/jobbliggaren/secrets -mindepth 1 -maxdepth 1 \
  -exec chown <uid>:<gid> {} +                      # the files, and only the files
sudo systemctl start jobbliggaren-reconcile.service # apply now rather than waiting for :xx

# Prove the posture, because neither gate above reads the axis you just moved.
# NUMERIC %u:%g, never %U:%G. The container's uid/gid have no passwd/group entry on the host, so
# the name form renders them UNKNOWN — `root:UNKNOWN` on the directory, `UNKNOWN:UNKNOWN` on the
# files. The owner axis does survive in the name form, but the group does not, and reading one
# line in two vocabularies is how the axis gets missed. Measured same day.
# -maxdepth 1 WITHOUT -mindepth: unlike the repair above, the directory is the point.
sudo find /run/jobbliggaren/secrets -maxdepth 1 -exec stat -c '%n %u:%g %a' {} +
# expect: the directory 0:<gid> 710 — owner ROOT — and every file <uid>:<gid> 400
```

**The api-only directory `/run/jobbliggaren/api-secrets` (#1981 PR 2) takes the same repair once it holds the read key.**
The gate covers it then. Run the three repair lines and the posture proof again with that path in place of
`/run/jobbliggaren/secrets`. Empty, it stays `0700 root:root` and needs nothing.

The numbers are deliberately not written here. A live measured id in a tracked file decays within
a commit or two; the command that prints today's is what keeps.

---

## 4. Rotation (gate M-3)

**Cadence: at least annual, plus event-driven** — box compromise, offboarding of anyone with
box access, or any known exposure of the key.

A master-key rotation re-wraps the stored per-user DEKs under new key bytes. **Field data is
never touched, and `dek_version` never changes** (that is #501's separate axis;
`UserDataKeyStore.cs:44-45` draws the line). The operation is idempotent: it selects on
`cmk_key_id`, so a second run finds nothing and exits 0 — and that exit code is the
idempotence proof.

The mechanism is `migrate rewrap-master-key`. It selects rows by the retiring `cmk_key_id`,
unwraps each DEK with the retiring key, wraps the same bytes under the incoming key, and
compare-and-swaps the row. One transaction over all rows, then a post-commit pass that proves
every row unwraps under the new key.

```bash
sudo flock /run/jobbliggaren-reconcile.lock docker compose -f /opt/jobbliggaren/deploy/docker-compose.yml --profile ops run --rm --pull never \
  -e REWRAP_RETIRING_MASTER_KEY_FILE=/run/app-secrets/OLD_KEY \
  -e REWRAP_INCOMING_MASTER_KEY_FILE=/run/app-secrets/FieldEncryption__LocalMasterKeyBase64 \
  -e REWRAP_RETIRING_KEY_ID=local-v1 \
  -e REWRAP_INCOMING_KEY_ID=local-v2 \
  migrate-rewrap
```

The two `*_FILE` values are **paths**, never secrets — `MigrateEnv` resolves the suffix, the same
convention api and worker use. The two `*_KEY_ID` values are literal identities, not paths, and
not secret either. The dedicated `migrate-rewrap` service carries the secrets mount and runs
only under `--profile ops`; the `migrate` service that runs on every `up` receives no crypto
material at all.

**To run it against a COPY, override the connection string — not `MIGRATE_DB_NAME`.** That
variable feeds only the master-credential path, so overriding it would leave the tool pointed at
the live database while the operator believed otherwise, and the drill's throwaway key is deleted
at the end. Add `-e MIGRATE_APP_CONNECTION_STRING="…;Database=jobbliggaren_drill;…"`.

> **The FIRST rotation — the one in #198's cutover — needs none of it.** Measured 2026-08-09 with
> raw SQL on the box: `user_data_keys` holds **0 rows**. There is nothing to re-wrap, so rotating
> the master key today is simply injecting different bytes. **The B-1 cutover is therefore not
> blocked on PR-2.** Re-measure before assuming it still holds — one registered user creates the
> first row.

### Drill against a copy — required before any real rotation

Run against a **copy**, never production, and steer the copy with
`MIGRATE_APP_CONNECTION_STRING`. `MIGRATE_DB_NAME` reaches only the master-credential path,
so overriding *that* would leave the tool pointed at the live database while the operator
believed otherwise — and the drill's throwaway key is deleted at the end, which would make
the damage unrecoverable.

1. Copy the database inside the postgres container (no dump file on disk).
2. Generate a throwaway key straight into tmpfs.
3. Run the rewrap against the copy's connection string.
4. **Run it a second time** — expect 0 rows rewrapped.
5. Verify: every DEK unwraps under the new key, **and** an encrypted field still decrypts.
   The DEK-level check alone is not sufficient: a bug that generated a *fresh* DEK instead of
   re-wrapping the existing one passes every DEK-level assertion and destroys all field data.
6. Drop the copy; remove the throwaway key.

### Real rotation — the order is load-bearing

1. `sudo systemctl stop jobbliggaren-reconcile.timer` — a `*:47` tick would otherwise start
   api/worker in the middle of the rewrap.
2. `sudo flock /run/jobbliggaren-reconcile.lock docker stop jobbliggaren-api jobbliggaren-worker`.
3. **PRESERVE THE RETIRING KEY FIRST. It exists nowhere else.** Step 5 needs it, and step 4
   overwrites the only copy — with no at-rest copy on this box, and an escrow (§1) that holds
   whatever generation was last written to it and not this one,
   skipping this step means every DEK is permanently unopenable and every encrypted field
   permanently unreadable. An earlier draft of this runbook had steps 4 and 5 without this one;
   that ordering destroyed the input to its own next step.

   ```bash
   # uid/gid THROUGH the shared measurement, not a third hand-rolled copy of it. This block used
   # to inline its own `docker run`, described as "the same way the injection script does it" —
   # true when written, false from #1295, and without the argument guards, the containment flags
   # or the numeric validation the real one carries.
   ids=$(sudo flock /run/jobbliggaren-reconcile.lock /bin/bash -c '
     image=$(docker compose -f /opt/jobbliggaren/deploy/docker-compose.yml config --images | grep -m1 -F jobbliggaren-api) &&
       /opt/jobbliggaren/deploy/systemd/jobbliggaren-runtime-ids.sh "$image"')
   uid=$(echo "$ids" | head -1); gid=$(echo "$ids" | tail -1)

   sudo install -m 0400 -o "$uid" -g "$gid" \
     /run/jobbliggaren/secrets/FieldEncryption__LocalMasterKeyBase64 \
     /run/jobbliggaren/secrets/OLD_KEY
   ```
   A `sudo tee`-created file would be `root:root` and the container could not read it — the tool
   would then fail with a configuration error rather than a permission one.

4. Remove the old pair and inject the new one. The identity and the bytes are written together
   by one run, deliberately — the script refuses a master key without a matching identity,
   because a v2 key stamped `local-v1` makes the next rotation's compare-and-swap skip exactly
   the rows it must not skip:

   ```bash
   sudo rm -f /run/jobbliggaren/secrets/FieldEncryption__LocalMasterKeyBase64 \
              /run/jobbliggaren/secrets/FieldEncryption__LocalMasterKeyId
   sudo JBL_MASTER_KEY_ID=local-v2 \
     /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh
   ```
   ⚠ **This run also prompts for #197's `Backup__RcloneConfigBase64`, and answering it may be
   forbidden at that moment.** The script walks its host-only set after the crypto set, and prompts
   for any file that is absent — so a rotation performed while the backup credential has never been
   injected ends at a prompt this step never mentions. **Ctrl-C there is safe and is usually the
   right answer:** the master key and identity are already written by the time that prompt appears
   (verify with `--check`), and everything after the host loop is log output naming the verification
   commands. The credential is #197's to place, and `current-work.md` has held it back behind
   [#1343](https://github.com/klasolsson81/jobbliggaren/issues/1343) — shipping the journal before
   that was resolved would have landed the master key offsite. Measured 2026-08-16, where exactly
   this prompt appeared mid-rotation and was declined.

   Escrow **the new bytes and the new identity** in the same step (§1 — Klas's decision, and
   a prerequisite). The identity is not a secret, but losing track of it costs the next
   rotation its marker. ⚠ **Escrow all FOUR values, not only the one that changed.** The script
   skips files that already exist, so a master-key rotation leaves the three peppers untouched;
   an escrow written from this run alone would drop them. Carry them across from the outgoing
   escrow. Keep both generations, distinctly labelled, until the retirement predicate in
   §5.3 holds. The same predicate governs the outgoing escrow and the temporary `OLD_KEY`;
   an application read alone does not establish backup recoverability.

   ⚠ **Do not carry a pepper forward "verbatim" on the escrow's own authority — the box is the
   authority.** Row 26 records that the escrow↔box link is still operator-attested at both ends,
   so a value carried forward from an unverified escrow propagates the error through every future
   rotation, silently, and the peppers are irrecoverable: the company-watch pepper owns every
   org.nr token whose plaintext was destroyed in place, the CV-fingerprint pepper every
   Ignored/Resolved decision. Compare without exposing anything, and without breaking the argv
   discipline this section just established:

   ```bash
   sudo sha256sum /run/jobbliggaren/secrets/AuditPseudonymization__PepperBase64 \
                  /run/jobbliggaren/secrets/CompanyWatchPseudonymization__PepperBase64 \
                  /run/jobbliggaren/secrets/CvReviewFingerprintPseudonymization__PepperBase64
   ```

   Hash the escrowed values off-box **with `printf '%s' "$value" | sha256sum`, never
   `echo "$value" | …`**. The injection script writes with `printf '%s'` and says so — *"no
   trailing newline is written at all"* — so the file holds the bare base64 string. `echo` appends
   a `\n` and produces a different digest, which would report a **false mismatch on a correct
   escrow**. The failure direction is safe (it stops on a good escrow rather than passing a bad
   one), but the instruction below turns it into a halted rotation, so get the form right. A real
   mismatch means the escrow is not what the box runs, and that is a stop rather than a note.
5. Rewrap old → new, using `OLD_KEY` from step 3 (the command above). **Skip entirely when
   `user_data_keys` is empty** — there is nothing to re-wrap and the new bytes are already in
   force; the tool would report a no-op anyway.
6. Start the containers; confirm `healthy`.
7. **Read an encrypted field through the app.** A health probe decrypts nothing, and this is the
   box half of the gate ADR 0049 §5 names — the CI half is
   `Rewrap_FieldCiphertextStillDecrypts`.
8. **Take a fresh backup and verify it landed, BEFORE step 9 destroys `OLD_KEY` (#197).**

   ```bash
   sudo systemctl start jobbliggaren-backup.service
   journalctl -u jobbliggaren-backup.service -n 30    # expect a promoted DEK generation
   ```

   > **Every offsite DEK artefact taken before this rotation becomes unreadable the moment
   > `OLD_KEY` dies.** The re-wrap rewrites `wrapped_dek` in place, so the DEK artefacts already
   > offsite are wrapped under the retiring key and nothing else can open them. Skip this step
   > and the retention window (`backup-restore.md` §4 Retention) collapses to whatever this rotation produces next — the retained main
   > artefacts survive, but there is no key generation that pairs with them until the next
   > nightly run, and if THAT run fails there is none at all.
   >
   > Main artefacts are unaffected: they carry no keys. That asymmetry is why ADR 0125 splits
   > the dump — a single full dump would have made every pre-rotation artefact unrestorable
   > here, i.e. the entire retention window, once a year, by design.
   >
   > `dek_version` is untouched by a rotation, so the new DEK artefact pairs with **any**
   > retained main artefact, not only ones taken after it.

9. **Only after steps 7 and 8 succeed and §5.3 is verified:**
   `sudo rm -f /run/jobbliggaren/secrets/OLD_KEY`. Retire the outgoing escrow generation
   under the same predicate, preserving the unchanged peppers and current generation.

   > **If step 5, 7 or 8 fails, STOP and do NOT remove `OLD_KEY`.** It is the only way back:
   > step 4 already replaced the live key, so rows still wrapped under the retiring key can be
   > reached through nothing else. The re-wrap tool's own post-commit message says to re-run
   > rather than restore the old key — and re-running reads `OLD_KEY`.

10. `sudo systemctl start jobbliggaren-secrets-present.timer` if it was stopped, and re-arm the
    reconcile timer. **Use `enable --now` instead on any timer that was never enabled in the first
    place** — `start` on a never-enabled timer leaves it disabled, so it dies at the next reboot,
    silently, on the box's only alarm surface. Since #1329 the crypto timer is not the one that
    gets left behind: §2 enables it in the same visit as the install.
    `jobbliggaren-host-secrets-present.timer` is, because §2 lets that one wait for #197's
    credential. `systemctl is-enabled <timer>` tells the two states apart and `start` does not.

---

## 5. Independent recovery and cold-start checklist (#1760)

This section supplies key-recovery evidence to #197, #1761 and #1762. Use §3 for injection,
§4 for rewrap, and [`backup-restore.md`](backup-restore.md) §5–§6 for the data restore and
deletion reconciliation. #1766 owns Data Protection protection at rest. A rehearsal or a
passing check is not authorization to rotate keys, restart the host or restore live data.

### 5.1 Recovery matrix

Record the inventory privately against the reviewed commit and deployed image revision.
For each row, record its recovery owner, generation or provider credential identifier,
verification date, result and outstanding owner attestation. Keep values, escrow locations,
operator identities and operational evidence out of the public repository. The source column
names a recovery class, not a claim that an independent copy has been verified.

| Material and source | Dependency | Verification method | Remaining owner attestation |
|---|---|---|---|
| Field master key plus `FieldEncryption:LocalMasterKeyId`; independent escrow of each required generation | `user_data_keys.wrapped_dek`, owner binding, text fields and binary resume content | Fresh `LocalDataKeyProvider` unwraps an envelope produced before recovery; decrypt both text and binary content; reconcile all `cmk_key_id` values | Exact bytes and identity available outside the failed host; all generations still needed by §5.3 included |
| Current permitted DEK artefact and its `dek_version`; backup storage under #197 | Per-user keys needed by retained main artefacts | Follow backup §5–§6 pairing and deletion reconciliation; inventory `cmk_key_id` and `dek_version` separately | Retrieval access and deletion-safe artefact pair verified; do not retain obsolete DEK dumps as extra escrow, and a noncurrent `deks/` version the provider still holds is not escrow either |
| `AuditPseudonymization:PepperBase64`; independent escrow | Audit identifier correlation across recovery | A fresh `HmacIdentifierPseudonymizer` reproduces the prior synthetic identifier token | Exact pepper continuity, or an explicitly recorded correlation break |
| `CompanyWatchPseudonymization:PepperBase64`; independent escrow | Stored protected organisation-number tokens | A fresh `HmacProtectedIdentityTokenizer` reproduces the prior synthetic token | Exact pepper; replacement cannot reconstruct erased source identifiers |
| `CvReviewFingerprintPseudonymization:PepperBase64`; independent escrow | Stored finding-status fingerprints | A fresh `HmacFindingFingerprinter` reproduces the same rubric/verdict fingerprint | Exact pepper plus the matching rubric/canonicalisation version |
| API Data Protection keyring, application discriminator and any wrapping-key access required by #1766; recoverable keyring copy | Identity tokens and login-challenge payloads; separate from the field master key and Redis session identifiers | Fresh `AddApiDataProtection` registration unprotects a prior synthetic payload with the restored ring and the same purpose; verify wrong/missing ring and wrong discriminator refusal | All required key IDs, revocation metadata and any private wrapping material recoverable independently; assess outstanding-token loss separately |
| Backup age identity corresponding to the recorded public recipient; off-host escrow | Decryption of encrypted main/DEK artefacts | Backup §5 drill retrieves and decrypts the permitted pair; a recipient alone cannot decrypt | Private identity and any unlock material available without the failed host/workstation |
| Backup retrieval and upload credentials; provider recovery path and host-only injection | Retrieval, scheduled backup and log export | Backup runbook plus injection `--check-host`; verify retrieval with the intended recovery identity, which is the owner's: the upload key works from the box's addresses only | Recovery rights, retention/deletion controls and provider-account recovery; upload access alone is insufficient |
| `Email:Scaleway:SecretKey`, project and region; provider recovery path/escrow | Mail delivery and the API boot contract | §3 `--check`, current mail configuration and an authorized reserved-recipient delivery check | Credential validity/expiry and recovery access; no break-glass login is introduced here |
| Database role credentials; protected deployment configuration/provider recovery path | Database access before API/Worker composition and any separately authorized migration | Check intended role connection and grants under existing deployment/backup procedures | Recoverable role credentials; master/bootstrap access distinguished from application access |
| Redis connection credentials where configured; auth-store topology owned by #1735/#1759 | Sessions, cooldowns, challenge state and readiness | Use the current owners' connection/readiness and auth lifecycle tests | Correct service identities and access; do not restore volatile challenges or counters as escrow |
| SSH/provider rescue, registry access, edge, Seq and monitoring credentials; their respective recovery paths | Reach the host, obtain verified images, admit traffic and observe recovery | Existing deployment, hardening, log-sink and host-detection procedures | Access remains possible after host and normal-workstation loss, including MFA/unlock dependencies |

Peppers have no application generation selector. Give each a private inventory revision;
do not infer its bytes from a revision label. `cmk_key_id` identifies the wrapping master key,
`dek_version` identifies a user's DEK generation, and the envelope version identifies its
layout. They are three independent axes. The API's pinned Data Protection application name
is `jobbliggaren-api`; the Worker does not share that keyring.

### 5.2 Ordered rehearsal and cold start

1. Record the approved scope and current #1735/#1759/#1767 owners. Read the current §3
   prerequisites, including the effects of host-only credential injection on log export.
   Use a disposable destination and synthetic material for the rehearsal; retain live
   restart/restore as a separate authorized maintenance step.
2. Inventory metadata first: required filenames and access modes, every master generation
   referenced by the selected DEK artefact, `dek_version`, Data Protection key IDs and
   application name, provider credential IDs/expiry, reviewed commit and image revision.
   An empty DEK table cannot establish the active master-key identity.
3. Have the owner retrieve every required category through a path independent of the failed
   host and ordinary workstation. Check access, MFA and decryption dependencies too: two
   copies unlocked only by the same lost device do not prove independent recovery. Record
   attested, machine-verified and unverified results separately; never request values in chat.
4. Establish the destination's storage/memory posture, verified images, dependency services
   and file traversal/read permissions using the existing runbooks. For host loss, #197
   prepares the permitted main/DEK pair and deletion reconciliation before writers start. The
   pair is fetched with the owner's access, and the new host uploads nothing until the bucket
   policy's `aws:SourceIp` names its addresses (`backup-restore.md` §4 Retention).
   For an interrupted rotation, map every returned `cmk_key_id` to escrow and complete the
   §4 copy drill before deciding how to resume. The runtime provider loads one master key;
   do not start writers over an unresolved mixture or guess a generation from query order.
5. Restore the Data Protection ring and any protection dependencies under #1766's contract.
   Restore the exact field-key identity, bytes and peppers through §3's existing injection
   path. It writes sequentially and skips existing files: an aborted run can leave a partial
   set. Preserve verified entries and diagnose the missing category before resuming.
6. Run `--check` and, when the host-only category is in scope, `--check-host`. They answer
   different sets. A missing or unreadable `_FILE` target refuses configuration loading.
   Verify the configuration sources, not just file presence. Do not interpret either
   detector or options validation as proof that the key bytes match stored data.
7. Start a fresh test process/provider with no surviving DEK cache. Decrypt synthetic text
   and binary content written before recovery, reproduce all three pepper-derived values,
   and unprotect a prior Data Protection payload. Repeat with wrong bytes, missing material,
   a partial set and wrong Data Protection application identity. A well-formed wrong master
   key passes shape validation but fails old-ciphertext authentication. Correct bytes with
   an omitted/wrong master ID can decrypt while stamping the wrong future rewrap marker.
8. For an authorized live recovery, use the existing readiness, encrypted-field read and
   monitoring checks. Record checks not performed as outstanding. Close #1760 only when
   independent custody/access attestations and the required operational evidence are complete;
   a synthetic pass supplies mechanism evidence only.

Reproduce the isolated code checks without production configuration:

```powershell
dotnet test --project tests/Jobbliggaren.Application.UnitTests -- --filter-class '*ColdStartKeyRecoveryTests'
```

Run the existing `deploy/systemd/jobbliggaren-inject-secrets.test.sh` fixture in Linux with
`JBL_REQUIRE_MODE_CASES=1`. It verifies missing/partial sets and both detector contracts;
it does not perform the interactive injection, real escrow retrieval or a host reboot.
The code suite uses synthetic files, fresh providers and the production crypto/configuration
implementations; its pepper checks invoke the existing validators without booting API/Worker.

### 5.3 Retirement and permanent loss

Retire a master generation only after §4 steps 7 and 8 succeed **and** the selected permitted
DEK artefact has been verified with the new key against the retained main-artefact window
under backup §5–§6. No live or permitted recovery row may still require the outgoing master
generation. Resolve mixed `cmk_key_id` rows and any failed/partial rewrap first. Apply this
predicate to both `OLD_KEY` and the outgoing escrow; retain the unchanged peppers. Follow
#197's DEK retirement and deletion reconciliation, rather than preserving old DEK dumps to
make a key-recovery check pass.

If a required master generation is permanently lost, its wrapped DEKs and dependent fields
cannot be recovered by generating a replacement. Stop the affected recovery, preserve the
remaining evidence and record the affected generations/data with the owner. Loss of the
company-watch pepper breaks the stored-token lookup; loss of the CV pepper breaks finding
status continuity; audit-pepper replacement breaks correlation across the change. A missing
Data Protection key invalidates dependent tokens/payloads even when field decryption works.
Use the auth owners' expiry/reissue policy; do not relabel replacement material as recovered.
Record any data-loss response and owner decision privately.

---

## 6. What this runbook does not own

- **Key-access detection.** `--check` detects **absence**, not access, and the two must not be
  read as one. Access detection needs auditd (absent on this box, measured 2026-08-09), and
  under this model every illegitimate read of the tmpfs file is by construction a root action
  — a subset of host root-activity detection, which ADR 0050:574 assigns to #196/#1201. The
  disposition is recorded on [#1201](https://github.com/klasolsson81/jobbliggaren/issues/1201).
- **Backup encryption.** [`backup-restore.md`](backup-restore.md) (#197, ADR 0125). It consumed
  this model rather than rebuilding one, and the shape it took is worth knowing here: the
  **upload credential** rides the injection script, in a sibling directory
  (`/run/jobbliggaren/host-secrets`) that is mounted into no container — but the **age identity
  never reaches this box at all**. The box holds only the public recipient, so there is nothing
  to inject, nothing to escrow *here*, and nothing to steal that would read a backup.
  §4 step 8 is the one place the two runbooks are coupled, and it is a data-loss guard: a
  rotation makes every offsite DEK artefact unreadable, so a fresh verified backup must land
  before `OLD_KEY` is destroyed.
- **The database and edge credentials.** `POSTGRES_*` and `BASIC_AUTH_HASH` stay in
  `deploy/.env`. They are **not** B-1 subjects, and moving them is deliberately out of scope
  here — a named non-goal, not an oversight.
- **Granting the risk acceptances.** The key is plaintext in process memory and root reads it;
  ADR 0123 carries that threat model. ⚠ **Klas granted it 2026-08-16** — do not ask him again;
  read the status in the ADR, never here. Granting closes the acceptance, not the two mitigations
  the ADR names as unclosed — and it covers only the state **without** real user data, so it
  lapses by its own terms at the point #1201's M-7 is evaluated. `security-auditor` ruled
  2026-08-17 that **M-7 does convert**; see `release-checklist.md` §2.6 point 3.5 for what would
  actually discharge it.

## 7. Unmeasured, and named

- **Unplanned-reboot frequency. TRANSCRIBED 2026-08-15 BEFORE ANY JOURNAL VACUUM (#1343), because
  the instrument is the journal and a vacuum resets it.** `journalctl --list-boots` on that date:
  **2 boots** — `-1` spanning 2026-08-04 01:26 → 2026-08-15 21:02, and `0` from 2026-08-15 21:04.
  The single transition is the row-24 drill, so **0 unplanned reboots observed** over ~11.8 days.
  ⚠ Read that as the weaker measure it is: total reboots, planned and unplanned together — **not**
  this premise's own instrument, which §2's timer starts at `enable` — a date this session did not
  establish from the repo, so read that series as short rather than as any particular length. Journal at the same moment: 51.2 MB, oldest entry `2026-08-04T01:26:42`,
  `Storage=persistent`, `SystemMaxUse=4G`, no `MaxRetentionSec`. ⚠ **The journal's start predates
  nothing about the box** — the root filesystem was created **2026-07-30 14:22** and `/var/log/btmp`
  dates from 08-02, so the box is **four and a half days** older than its journal (4 d 11 h).
  A consequence worth stating rather than leaving to be re-derived: `--list-boots` cannot see
  any boot before that start, so the count above is a floor, not a census. Two explanations fit and this
  session could not separate them: the 2026-08-04 vacuum recorded in `vps-base-hardening.md`, or
  persistence being enabled that same day during hardening. Original note: `last reboot` returned no
  readable history on 2026-08-09.
  `jobbliggaren-secrets-present.timer` is the instrument that starts the series; until it has
  run for a while, the availability cost of the no-at-rest-copy model is bounded by nothing
  but "reboots are manual today". **The series does not begin at install but at `enable`** — §2
  now takes that step in the same visit as the install, so what this premise waits on is the
  cutover itself and no longer #197's ops half (#1329).
- **Whether any Netcup snapshot has been taken since 2026-08-05.** If one exists it contains
  the old plaintext key — which is one of the reasons the cutover rotates rather than relocates.
- **Whether Netcup's snapshot facility captures guest RAM.** If it does, no in-guest mechanism
  closes it; that is a hypervisor-level residual and applies to every branch equally.
- **Compose behaviour on v5.4.0.** The compose file's load-bearing behavioural notes were
  measured on 2.40.3; the box now runs v5.4.0.
- ~~**The ownership gate's real `docker run … 'id -u; id -g'` (#1295).**~~ **MEASURED 2026-08-15
  — this entry is discharged and kept struck rather than deleted, so a reader who remembers it as
  open can see what closed it.** CI stubs docker, as it stubs cosign, so the fixtures pin the
  comparison and never the production ownership triple. `vps-deploy-stack.md` row 32b ran the
  drill on the box after injection: the gate refused on a deliberately broken group, named the
  traversal axis and both ids, left the running containers up, and cleared on the repair. The
  production triple is recorded there. **One half is still owed and is named in that row rather
  than here:** the repair's *files* line was never load-bearing in the drill — only the
  directory's group was broken — so the `find` form that replaced the glob has not itself been
  run on the box by a non-root operator.
- **A uid or gid divergence BETWEEN our three images (#1295).** The gate measures the api image,
  because that is the image injection measured when it set the ownership. All three Dockerfiles
  declare `USER app` — but **no gate anywhere measures that they still agree**, in CI or on the
  box (measured 2026-08-12: `release-images.yml` contains no `uid`/`gid` check). A worker or
  migrate image that drifted alone would be caught by nothing.
- **Injection still runs an unattested image.** `jobbliggaren-inject-secrets.sh` measures the ids
  from the operator's tag, resolved out of the compose file before anything has been verified.
  After #1295, reconcile is clean on that axis — it measures the digest attestation just cleared
  — and this is the only place left on the box that executes an unattested image. Blast radius is
  an unprivileged container with `--network none`, `--cap-drop ALL`, `no-new-privileges`, no
  mounts and no environment, with the operator at the keyboard.
- **The measurement needs `sh` and `id` inside the image (#1295).** A chiseled or distroless base
  — the same event class the gate exists to catch — would make the helper exit non-zero, and the
  gate would then refuse the apply hourly as "cannot answer" rather than as a bad base image.
- **Five of the gate's own guards are unreachable by construction, and so unpinned (#1295;
  the last two #1319/#1320).** Reconcile's re-validation of the helper's numeric output, the
  `@sha256:` digest assertion, the mode arithmetic's failure branch, and — since the posture arms
  landed — `--check`'s two CANNOT ANSWER branches: a `stat` that fails on a directory `[[ -d ]]`
  has just accepted, and one that fails on a file `[[ -e ]]` has just accepted. Both need an I/O
  error or a race against a unit running as root. Each is a guard on a
  SEAM — a separate executable, a directory another actor writes — rather than on a state any
  path in `src/` or on this box produces today. They are deliberately not fixtured: a fixture
  would have to manufacture a state nothing produces, which is the test-premise class CLAUDE.md
  §5 rejects. Named here so a later change that makes one of them reachable knows it arrives
  without a pin. **A fourth entry stood here and was struck as false:** the file loop past its
  first element IS pinned wherever the mode case runs — measured, the fixture's glob order puts
  the chmod'd file second, so the refusal happens on the second iteration and a `break` fails
  the case. It is unpinned only where that case is skipped, which is not a repo-wide property.
