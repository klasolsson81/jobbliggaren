#!/usr/bin/env python3
"""Restart the production box, or bring it back after a crash, from Klas's workstation.

    python scripts/box-restart.py check                    read-only: is everything ready?
    python scripts/box-restart.py save-keys                refresh the key copy on this computer
    python scripts/box-restart.py restart                  planned restart, no clicks
    python scripts/box-restart.py restart --power-cycle    planned stop; press Start in netcup's panel
    python scripts/box-restart.py recover                  after an unplanned restart or a crash

The box keeps its keys in RAM only, so every boot loses them (docs/runbooks/master-key-ops.md §3).
This script answers the box's own injection scripts, prompt by prompt, from a key copy that lives
outside the repository. It holds no key itself and never prints one.

HOW A KEY TRAVELS: file on this computer -> this process -> ssh -> the terminal the injection script
reads. Never an argument, an environment variable or a shell history, which is what the injection
script's terminal check protects. The terminal's echo is off before the script starts, and output is
shown only after every known value has been masked.
"""
import argparse
import getpass
import hashlib
import hmac
import json
import os
from pathlib import Path
import queue
import re
import secrets
import shlex
import subprocess
import sys
import threading
import time
import urllib.request
import webbrowser

SYSTEMD = "/opt/jobbliggaren/deploy/systemd"
INJECT = f"{SYSTEMD}/jobbliggaren-inject-secrets.sh"
COMPOSE = "/opt/jobbliggaren/deploy/docker-compose.yml"
LOCK = "/run/jobbliggaren-reconcile.lock"
IDENTITY = "FieldEncryption__LocalMasterKeyId"
MASTER_KEY = "FieldEncryption__LocalMasterKeyBase64"
PANEL = "https://www.servercontrolpanel.de/"
SERVICES = ("web", "api", "worker", "postgres", "redis", "redis-volatile")
BACKUP_MAX_AGE_HOURS = 26
# What the two injection scripts print when they want a value, and when another run holds the lock.
# scripts/box-restart.test.py reads both scripts and fails when either sentence changes.
PROMPT = re.compile(r"(?:Value for|Independent 64-hex credential for) ([A-Za-z0-9_-]+)(?: \([^)\n]*\))?: $")
LOCK_HELD = "reconciliation is in progress"

# Runs as root on the box through `python3 -I -`. MODE and NONCE are prepended. In "fingerprint" mode
# no value leaves the box: each is answered as an HMAC under a nonce used once.
READ_KEYS = r'''
import hashlib, hmac, json
from pathlib import Path
root = Path("/run/jobbliggaren")
found = {"inject": {}, "redis": {}}
for name in ("secrets", "api-secrets", "worker-secrets", "host-secrets"):
    folder = root / name
    if folder.is_dir():
        for path in folder.iterdir():
            if path.is_file():
                value = path.read_text()
                if value.strip():
                    found["inject"][path.name] = value
redis = root / "redis"
def put(user, path):
    if path.is_file():
        found["redis"][user] = path.read_text().rpartition(",password=")[2]
for user in ("api-persistent", "api-volatile", "worker-persistent"):
    put(user, redis / user / "connection")
for store in ("persistent", "volatile"):
    put("health-" + store, redis / store / "health-password")
    put("operator-" + store, redis / "operator" / (store + "-password"))
if MODE == "fingerprint":
    for group in found.values():
        for name in group:
            group[name] = hmac.new(bytes.fromhex(NONCE), group[name].encode(), hashlib.sha256).hexdigest()
print(json.dumps(found))
'''


class Stop(Exception):
    """A step that must not be continued past. The text is shown to Klas."""


def say(text=""):
    print(text, flush=True)


def step(text):
    say(f"\n[{time.strftime('%H:%M:%S')}] {text}")


def mask(text, values):
    for value in sorted({v for v in values if v}, key=len, reverse=True):
        text = text.replace(value, "[dolt]")
    return text


class Box:
    def __init__(self, host, ssh_config=None):
        self.base = ["ssh"] + (["-F", ssh_config] if ssh_config else []) + [
            "-o", "BatchMode=yes", "-o", "ConnectTimeout=10"]
        self.host = host

    def run(self, command, stdin=None, timeout=120, check=True):
        try:
            done = subprocess.run([*self.base, self.host, command], input=stdin, capture_output=True,
                                  text=True, encoding="utf-8", errors="replace", timeout=timeout,
                                  **({} if stdin is not None else {"stdin": subprocess.DEVNULL}))
        except subprocess.TimeoutExpired:
            raise Stop(f"Servern svarade inte inom {timeout} sekunder.") from None
        if check and done.returncode != 0:
            raise Stop(f"Ett steg på servern misslyckades (kod {done.returncode}):\n"
                       + (done.stderr or done.stdout).strip()[-1500:])
        return done

    def boot_id(self):
        """The id of the running boot, or None while the box cannot be reached."""
        try:
            done = self.run("cat /proc/sys/kernel/random/boot_id", timeout=25, check=False)
        except Stop:
            return None
        return done.stdout.strip() if done.returncode == 0 else None

    def read_keys(self, mode, nonce="00"):
        script = f"MODE = {mode!r}\nNONCE = {nonce!r}\n{READ_KEYS}"
        done = self.run("sudo -n /usr/bin/python3 -I -", stdin=script, check=False)
        if done.returncode != 0:
            raise Stop("Kunde inte läsa nyckelfilerna på servern.")  # never the output: it may hold values
        return json.loads(done.stdout)

    def answer_prompts(self, script_command, answers, env=None, quiet_timeout=180):
        """Run an injection script on a terminal and answer each prompt it prints, once."""
        assignments = " ".join(f"{k}={shlex.quote(v)}" for k, v in (env or {}).items())
        inner = shlex.quote(f"stty -echo; exec {script_command}")
        # `-e none`: a value that starts with ~ must not be read as an ssh escape.
        command = [*self.base, "-tt", "-e", "none", self.host, f"sudo -n env {assignments} bash -c {inner}"]
        process = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                   stderr=subprocess.STDOUT, bufsize=0)
        chunks = queue.Queue()

        def pump():
            while data := process.stdout.read(4096):
                chunks.put(data)
            chunks.put(None)

        threading.Thread(target=pump, daemon=True).start()
        output, pending, answered = "", "", set()
        try:
            while True:
                try:
                    data = chunks.get(timeout=quiet_timeout)
                except queue.Empty:
                    raise Stop("Nyckelskriptet på servern slutade svara.") from None
                if data is None:
                    break
                text = data.decode("utf-8", "replace")
                output += text
                pending = (pending + text)[-400:]
                match = PROMPT.search(pending)
                if not match:
                    continue
                name = match.group(1)
                if name in answered:
                    raise Stop(f"Servern frågade efter {name} två gånger. Avbryter.")
                if name not in answers:
                    raise Stop(f"Servern vill ha {name}, som saknas i nyckelkopian på din dator.")
                answered.add(name)
                pending = ""
                process.stdin.write(answers[name].encode() + b"\n")
                process.stdin.flush()
            code = process.wait(timeout=30)
        finally:
            if process.poll() is None:
                process.kill()
        return code, mask(output, answers.values()).replace("\r", "")


# --- the key copy on this computer -------------------------------------------------------------

def lock_folder(folder):
    """Only this user and SYSTEM may read the folder. Anything else inherited is removed."""
    folder.mkdir(parents=True, exist_ok=True)
    if os.name != "nt":
        folder.chmod(0o700)
        return
    account = f"{os.environ['USERDOMAIN']}\\{getpass.getuser()}"
    done = subprocess.run(["icacls", str(folder), "/inheritance:r", "/grant:r", f"{account}:(OI)(CI)F",
                           "*S-1-5-18:(OI)(CI)F"], capture_output=True)
    listed = subprocess.run(["icacls", str(folder)], capture_output=True, text=True, errors="replace")
    grants = re.findall(r"\S+:\((?:OI|CI|I|F|R|M|W)", listed.stdout)
    if done.returncode != 0 or len(grants) != 2:
        raise Stop(f"Kunde inte låsa mappen {folder} så att bara du kommer åt den.")


def problems_with(keys):
    """What makes a key copy unusable, as sentences without values."""
    found = []
    inject, redis = keys.get("inject", {}), keys.get("redis", {})
    for name in (IDENTITY, MASTER_KEY, "Backup__RcloneConfigBase64"):
        if not inject.get(name):
            found.append(f"{name} saknas")
    if len(redis) != 7:
        found.append(f"{len(redis)} av 7 Redis-lösenord finns")
    # `read` in the injection script trims and stops at a line break, so such a value would arrive changed.
    for name, value in {**inject, **redis}.items():
        if value != value.strip() or not value.isprintable():
            found.append(f"{name} har blanksteg eller radbrytning som inte går att mata in")
    return found


def load_keys(path):
    if not path.exists():
        raise Stop(f"Det finns ingen nyckelkopia i {path}.\nKör först: python scripts/box-restart.py save-keys")
    keys = json.loads(path.read_text(encoding="utf-8"))
    if bad := problems_with(keys):
        raise Stop("Nyckelkopian går inte att använda: " + "; ".join(bad))
    return keys


def compare(box, keys):
    """(names the box has with another value than the copy, names the box lacks). No value leaves the box."""
    nonce = secrets.token_hex(32)
    live = box.read_keys("fingerprint", nonce)
    other, absent = [], []
    for group in ("inject", "redis"):
        mine = {name: hmac.new(bytes.fromhex(nonce), value.encode(), hashlib.sha256).hexdigest()
                for name, value in keys[group].items()}
        other += [name for name in sorted(live[group]) if live[group][name] != mine.get(name)]
        absent += sorted(mine.keys() - live[group].keys())
    return other, absent


def keep_previous_generation(path, keys):
    """An older backup opens only with the master key of its time (master-key-ops.md §5.3)."""
    if not path.exists():
        return
    old = json.loads(path.read_text(encoding="utf-8")).get("inject", {})
    if all(old.get(name) == keys["inject"][name] for name in (IDENTITY, MASTER_KEY)):
        return
    kept = path.with_name(f"keys-before-{time.strftime('%Y%m%d-%H%M%S')}.json")
    os.replace(path, kept)
    say(f"Huvudnyckeln har bytts. Den förra kopian finns kvar som {kept.name}.")


def save_keys(box, path):
    step("Sparar en aktuell kopia av serverns nycklar på din dator")
    checked = box.run(f"sudo -n {INJECT} --check && sudo -n {INJECT} --check-host", check=False)
    if checked.returncode != 0:
        raise Stop("Servern saknar själv någon nyckel, så kopian lämnas som den är:\n" + checked.stderr[-1500:])
    keys = box.read_keys("values")
    if bad := problems_with(keys):
        raise Stop("Kopian sparades inte: " + "; ".join(bad))
    if "OLD_KEY" in keys["inject"]:
        raise Stop("Ett nyckelbyte pågår (OLD_KEY ligger kvar på servern). Gör klart det först, se "
                   "master-key-ops.md §4. Kopian lämnas som den är.")
    # A key stamped with the wrong name runs without a sign until the next boot. Found here, the box is
    # still up and the good copy is still there.
    confirm_identity(box, keys)
    keys["saved"] = time.strftime("%Y-%m-%d %H:%M")
    lock_folder(path.parent)
    fresh = path.with_suffix(".new")
    try:
        fresh.write_text(json.dumps(keys, indent=1), encoding="utf-8")
        if any(compare(box, json.loads(fresh.read_text(encoding="utf-8")))):
            raise Stop("Den sparade kopian stämde inte med servern. Den gamla ligger kvar.")
        keep_previous_generation(path, keys)
        os.replace(fresh, path)
    finally:
        fresh.unlink(missing_ok=True)
    say(f"Klart: {len(keys['inject'])} nycklar och {len(keys['redis'])} Redis-lösenord, kontrollerade mot servern.")
    return keys


# --- the state of the box ----------------------------------------------------------------------

def container_states(box):
    done = box.run("sudo -n docker ps -a --format '{{.Names}}|{{.Status}}'")
    return dict(line.split("|", 1) for line in done.stdout.splitlines() if "|" in line)


def unhealthy(states):
    return [name for name in SERVICES if "(healthy)" not in states.get(f"jobbliggaren-{name}", "")]


def failed_units(box):
    done = box.run("systemctl --failed --no-legend --plain", check=False)
    return [line.split()[0] for line in done.stdout.splitlines() if line.strip()]


def timers(box):
    return box.run("systemctl list-unit-files 'jobbliggaren*.timer' --no-legend | awk '{print $1, $2}'").stdout


def site_answers(url):
    try:
        with urllib.request.urlopen(url, timeout=15) as response:
            return response.status == 200
    except OSError:
        return False


def readiness(box, site):
    """Reasons not to take the box down now."""
    reasons = []
    if down := unhealthy(container_states(box)):
        reasons.append("Fungerar inte just nu: " + ", ".join(down))
    if units := failed_units(box):
        reasons.append("Felmarkerade tjänster: " + ", ".join(units))
    age = box.run("echo $(( ($(date +%s) - $(stat -c %Y /var/lib/jobbliggaren/last-successful-backup)) / 3600 ))",
                  check=False).stdout.strip()
    if not age.isdigit() or int(age) > BACKUP_MAX_AGE_HOURS:
        reasons.append(f"Senaste backupen är för gammal eller går inte att läsa ({age or '?'} timmar)")
    busy = box.run("systemctl is-active jobbliggaren-backup.service jobbliggaren-reconcile.service", check=False)
    if "activating" in busy.stdout:
        reasons.append("En backup eller uppdatering pågår. Vänta några minuter")
    if not site_answers(site):
        reasons.append("Sajten svarar inte utifrån")
    return reasons


def kernel_line(box):
    done = box.run("uname -r; test -e /var/run/reboot-required && echo wait || echo none")
    kernel, waiting = done.stdout.split()
    return f"Linuxkärna {kernel}, " + ("uppdateringar väntar på omstart" if waiting == "wait" else "inget väntar på omstart")


def wait_until(probe, seconds, every=5):
    deadline = time.monotonic() + seconds
    while True:
        if result := probe():
            return result
        if time.monotonic() >= deadline:
            return None
        time.sleep(every)


# --- the commands ------------------------------------------------------------------------------

def check(box, path, site):
    step("Kontrollerar servern (ändrar ingenting)")
    say(kernel_line(box))
    reasons = readiness(box, site)
    try:
        keys = load_keys(path)
        other, absent = compare(box, keys)
        if changed := other + absent:
            reasons.append("Nyckelkopian stämmer inte för: " + ", ".join(changed) + ". Kör save-keys")
        else:
            say(f"Nyckelkopian från {keys['saved']} stämmer med servern.")
    except Stop as stop:
        reasons.append(str(stop))
    for reason in reasons:
        say(f"  - {reason}")
    say("\nAllt är redo." if not reasons else "\nInte redo än, se punkterna ovan.")
    return 0 if not reasons else 1


def confirm_identity(box, keys):
    """The key's name must be the one the stored rows were locked with (master-key-ops.md §3)."""
    query = ("sudo -n docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc "
             "'SELECT DISTINCT cmk_key_id FROM user_data_keys'")
    answer = wait_until(lambda: (r := box.run(query, check=False)).returncode == 0 and r, 300)
    if not answer:
        raise Stop("Databasen startade inte, så nyckelns namn kunde inte kontrolleras.")
    rows = answer.stdout.split()
    if rows and rows != [keys["inject"][IDENTITY]]:
        raise Stop(f"Databasen använder nyckeln {', '.join(rows)} men kopian har {keys['inject'][IDENTITY]}. "
                   "Ingenting är ändrat. Ta hjälp av Claude innan du går vidare.")


def inject(box, script_command, answers, env=None):
    for _ in range(40):
        code, output = box.answer_prompts(script_command, answers, env)
        if code == 0:
            return
        if LOCK_HELD not in output:
            raise Stop(f"Nycklarna kunde inte läggas in (kod {code}):\n" + output.strip()[-1500:])
        time.sleep(15)
    raise Stop("En uppdatering på servern blockerade nycklarna i tio minuter.")


def recover(box, path, site, timers_before=None):
    keys = load_keys(path)
    if not wait_until(box.boot_id, 60):
        raise Stop("Servern går inte att nå med SSH. Kontrollera i netcups panel att den är igång.\n"
                   "Är den det kan din hemadress på nätet ha bytts, och då släpper brandväggen inte in dig.")

    say(f"Använder nyckelkopian från {keys['saved']}. Nycklar som har bytts efter det finns inte i den.")
    other, absent = compare(box, keys)
    if other:
        raise Stop("Servern har redan andra värden än kopian för: " + ", ".join(other)
                   + ".\nIngenting är ändrat. Fungerar servern är det kopian som är gammal: kör save-keys."
                   "\nFungerar den inte: ta hjälp av Claude.")
    if absent:
        step("Kontrollerar att nyckeln hör ihop med databasen")
        confirm_identity(box, keys)
        step("Lägger in nycklarna")
        answers = {name: value for name, value in keys["inject"].items() if name != IDENTITY}
        inject(box, INJECT, answers, {"JBL_MASTER_KEY_ID": keys["inject"][IDENTITY]})
        inject(box, f"{INJECT} --redis", keys["redis"])
        other, absent = compare(box, keys)
        if other:
            raise Stop("Dessa nycklar blev fel på servern: " + ", ".join(other) + ". Ta hjälp av Claude.")
        # Both injection scripts ended well, so everything the box asks for is there.
        if absent:
            say("Servern bad inte om: " + ", ".join(absent) + ". Det stoppar ingenting.")
        say("Alla nycklar som servern behöver är på plats och kontrollerade.")
    else:
        say("Nycklarna ligger redan på plats.")

    if {"redis", "redis-volatile"} & set(unhealthy(container_states(box))):
        step("Startar Redis")
        box.run(f"sudo -n flock {LOCK} /usr/bin/docker compose -f {COMPOSE} up -d --no-deps --force-recreate "
                "--pull never redis redis-volatile", timeout=600)
        if not wait_until(lambda: not {"redis", "redis-volatile"} & set(unhealthy(container_states(box))), 180):
            raise Stop("Redis startade inte som det ska.")

    if unhealthy(container_states(box)):
        step("Startar resten av Jobbliggaren")
        started = box.run("sudo -n systemctl start jobbliggaren-reconcile.service", timeout=1500, check=False)
        if started.returncode != 0:
            say("Den vanliga starten misslyckades. Startar samma program som kördes före omstarten i stället.")
            box.run(f"sudo -n flock {LOCK} docker start jobbliggaren-api jobbliggaren-worker jobbliggaren-web", timeout=300)
        if not wait_until(lambda: not unhealthy(container_states(box)), 420, every=10):
            raise Stop("Startade inte: " + ", ".join(unhealthy(container_states(box))))

    return verify(box, keys, site, timers_before)


def verify(box, keys, site, timers_before=None):
    step("Kontrollerar att allt fungerar")
    # The two absence detectors failed at boot, as designed, and stay marked until they run again.
    box.run("sudo -n systemctl start jobbliggaren-secrets-present.service jobbliggaren-host-secrets-present.service",
            check=False)
    left = []
    if down := unhealthy(container_states(box)):
        left.append("Fungerar inte: " + ", ".join(down))
    if units := failed_units(box):
        left.append("Felmarkerade tjänster: " + ", ".join(units))
    if wrong := compare(box, keys)[0]:
        left.append("Nycklar som inte stämmer: " + ", ".join(wrong))
    firewall = box.run("systemctl is-active nftables; sudo -n nft list ruleset", check=False).stdout
    if not firewall.startswith("active") or not re.search(r"hook input priority filter; policy drop", firewall):
        left.append("Brandväggen ser inte ut som väntat")
    if timers_before is not None and timers(box) != timers_before:
        left.append("Schemalagda jobb är inte inställda som före omstarten")
    if not wait_until(lambda: site_answers(site), 120):
        left.append("Sajten svarar inte utifrån")
    say(kernel_line(box))
    for item in left:
        say(f"  - {item}")
    say("\nKlart. Jobbliggaren är igång igen." if not left else "\nServern är uppe, men punkterna ovan behöver ses över.")
    return 0 if not left else 1


def restart(box, path, site, power_cycle):
    step("Kontrollerar att det är läge att starta om")
    say(kernel_line(box))
    if reasons := readiness(box, site):
        raise Stop("Ingen omstart nu:\n  - " + "\n  - ".join(reasons))
    save_keys(box, path)
    timers_before, old_boot = timers(box), box.boot_id()
    if not old_boot:
        raise Stop("Tappade kontakten med servern. Inget är omstartat.")

    say("\nNu stängs jobbliggaren.se av en stund.")
    if power_cycle:
        say("Du behöver göra en sak: trycka på Start i netcups panel när skriptet säger till.")
    if input("Skriv STARTA OM för att fortsätta: ").strip() != "STARTA OM":
        raise Stop("Avbrutet. Inget är omstartat.")

    step("Stänger av servern" if power_cycle else "Startar om servern")
    # The connection dies with the box, and may hang instead of closing. Neither says anything about the
    # restart; the boot id does.
    try:
        box.run(f"sudo -n systemctl {'poweroff' if power_cycle else 'reboot'}", timeout=60, check=False)
    except Stop:
        pass
    if power_cycle:
        if not wait_until(lambda: box.boot_id() is None, 180):
            raise Stop("Servern stängdes inte av. Kontrollera i netcups panel.")
        time.sleep(20)  # ssh stops first; the containers and the disks follow
        say(f"\n>>> Öppna {PANEL}, välj servern, vänta tills den visas som avstängd och tryck på Start. <<<")
        webbrowser.open(PANEL)
    if not wait_until(lambda: (now := box.boot_id()) and now != old_boot, 1800 if power_cycle else 900):
        raise Stop("Servern har inte kommit tillbaka. Titta i netcups panel under Screen.\n"
                   "När den är igång: python scripts/box-restart.py recover")
    say("Servern är igång igen.")
    return recover(box, path, site, timers_before)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=("check", "save-keys", "restart", "recover"))
    parser.add_argument("--power-cycle", action="store_true", help="full stop and start, for a new KVM version")
    parser.add_argument("--host", default="jp-vps")
    parser.add_argument("--ssh-config")
    parser.add_argument("--keys", type=Path, default=Path.home() / ".jbl-escrow" / "box-keys" / "keys.json")
    parser.add_argument("--site", default="https://jobbliggaren.se/api/health")
    args = parser.parse_args(argv)
    if args.power_cycle and args.command != "restart":
        parser.error("--power-cycle hör till restart")
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    box = Box(args.host, args.ssh_config)
    try:
        if args.command == "check":
            return check(box, args.keys, args.site)
        if args.command == "save-keys":
            save_keys(box, args.keys)
            return 0
        if args.command == "restart":
            return restart(box, args.keys, args.site, args.power_cycle)
        return recover(box, args.keys, args.site)
    except Stop as stop:
        say(f"\nSTOPP: {stop}")
        return 2
    except KeyboardInterrupt:
        say("\nAvbrutet. Är servern omstartad: kör recover.")
        return 2


if __name__ == "__main__":
    sys.exit(main())
