#!/usr/bin/env python3
"""The parts of box-restart.py that can break without anyone running it. Needs no box."""
import hashlib
import hmac
import importlib.util
import json
from pathlib import Path
import re
import subprocess
import tempfile
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("box_restart", ROOT / "scripts" / "box-restart.py")
box_restart = importlib.util.module_from_spec(spec)
spec.loader.exec_module(box_restart)

SCRIPTS = {name: (ROOT / "deploy" / "systemd" / f"jobbliggaren-{name}.sh").read_text(encoding="utf-8")
           for name in ("inject-secrets", "redis-secrets")}
GOOD = {"inject": {"FieldEncryption__LocalMasterKeyId": "test-v1",
                   "FieldEncryption__LocalMasterKeyBase64": "a", "Backup__RcloneConfigBase64": "b"},
        "redis": {str(number): "c" for number in range(7)}}


class Contract(unittest.TestCase):
    def test_every_hidden_prompt_is_recognised(self):
        for name, script in SCRIPTS.items():
            # A hidden read is the line after its prompt, in both scripts.
            prompts = re.findall(r"printf '([^']*)'[^\n]*\n\s*read -rs ", script)
            self.assertEqual(len(prompts), script.count("read -rs value"), name)
            self.assertGreater(len(prompts), 0, name)
            for prompt in prompts:
                match = box_restart.PROMPT.search(prompt.replace("%s", "Some__Secret-Name"))
                self.assertIsNotNone(match, prompt)
                self.assertEqual(match.group(1), "Some__Secret-Name")

    def test_the_lock_message_is_the_one_both_scripts_print(self):
        for name, script in SCRIPTS.items():
            self.assertIn(box_restart.LOCK_HELD, script, name)

    def test_every_redis_identity_is_read_back(self):
        users = re.search(r"USERS=\(([^)]*)\)", SCRIPTS["redis-secrets"]).group(1).split()
        self.assertEqual(len(users), 7)
        for user in users:
            prefix, store = user.split("-")
            wanted = f'"{user}"' if prefix in ("api", "worker") else f'"{prefix}-" + store'
            self.assertIn(wanted, box_restart.READ_KEYS)


class KeyCopy(unittest.TestCase):
    def test_a_complete_copy_is_accepted(self):
        self.assertEqual(box_restart.problems_with(GOOD), [])

    def test_a_copy_that_would_arrive_changed_or_incomplete_is_refused(self):
        def changed(**inject):
            return {**GOOD, "inject": {**GOOD["inject"], **inject}}
        for keys in (changed(X="two\nlines"), changed(X=" space"), changed(Backup__RcloneConfigBase64=""),
                     {**GOOD, "redis": {}}, {}):
            self.assertNotEqual(box_restart.problems_with(keys), [])

    def test_a_refusal_never_shows_the_value(self):
        keys = {**GOOD, "inject": {**GOOD["inject"], "X": "hemlig "}}
        self.assertNotIn("hemlig", " ".join(box_restart.problems_with(keys)))

    def test_output_is_masked_longest_first(self):
        self.assertEqual(box_restart.mask("abcd ab", ["ab", "abcd", ""]), "[dolt] [dolt]")


class FakeBox:
    """Answers with the keys it was given. No ssh."""
    def __init__(self, inject, identities=("test-v1",), on_run=None):
        self.keys = {"inject": dict(inject), "redis": dict(GOOD["redis"])}
        self.identities, self.on_run = identities, on_run

    def run(self, command, **_):
        if self.on_run:
            self.on_run(command)
        return subprocess.CompletedProcess(command, 0, "\n".join(self.identities), "")

    def boot_id(self):
        return "boot"

    def read_keys(self, mode, nonce="00"):
        keys = json.loads(json.dumps(self.keys))
        if mode == "fingerprint":
            for group in keys.values():
                for name, value in group.items():
                    group[name] = hmac.new(bytes.fromhex(nonce), value.encode(), hashlib.sha256).hexdigest()
        return keys


class SavingAndRecovering(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.path = Path(folder.name) / "keys.json"
        for name in ("say", "lock_folder"):
            patcher = mock.patch.object(box_restart, name)
            patcher.start()
            self.addCleanup(patcher.stop)

    def files(self):
        return sorted(path.name for path in self.path.parent.iterdir())

    def test_a_key_stamped_with_the_wrong_name_never_replaces_the_good_copy(self):
        box_restart.save_keys(FakeBox(GOOD["inject"]), self.path)
        before = self.path.read_text(encoding="utf-8")
        wrong = {**GOOD["inject"], box_restart.IDENTITY: "test-v0"}
        with self.assertRaises(box_restart.Stop):
            box_restart.save_keys(FakeBox(wrong), self.path)
        self.assertEqual(self.path.read_text(encoding="utf-8"), before)

    def test_a_rotation_in_progress_is_not_saved(self):
        with self.assertRaises(box_restart.Stop):
            box_restart.save_keys(FakeBox({**GOOD["inject"], "OLD_KEY": "x"}), self.path)
        self.assertEqual(self.files(), [])

    def test_a_new_master_key_keeps_the_previous_copy_and_another_key_does_not(self):
        box_restart.save_keys(FakeBox(GOOD["inject"]), self.path)
        box_restart.save_keys(FakeBox({**GOOD["inject"], "Other": "new"}), self.path)
        self.assertEqual(self.files(), ["keys.json"])
        rotated = {**GOOD["inject"], box_restart.IDENTITY: "test-v2", box_restart.MASTER_KEY: "z"}
        box_restart.save_keys(FakeBox(rotated, ("test-v2",)), self.path)
        self.assertEqual(len(self.files()), 2)

    def test_a_lost_connection_leaves_no_half_saved_copy(self):
        with mock.patch.object(box_restart, "compare", side_effect=box_restart.Stop("lost")):
            with self.assertRaises(box_restart.Stop):
                box_restart.save_keys(FakeBox(GOOD["inject"]), self.path)
        self.assertEqual(self.files(), [])

    def test_recover_changes_nothing_on_a_box_that_has_newer_keys(self):
        box_restart.save_keys(FakeBox({**GOOD["inject"], "Other": "old"}), self.path)
        commands = []
        with self.assertRaisesRegex(box_restart.Stop, "save-keys"):
            box_restart.recover(FakeBox({**GOOD["inject"], "Other": "new"}, on_run=commands.append), self.path, "")
        self.assertEqual(commands, [])

    def test_a_hanging_reboot_command_does_not_stop_the_recovery(self):
        def hang(command):
            if "reboot" in command:
                raise box_restart.Stop("timeout")
        box = FakeBox(GOOD["inject"], on_run=hang)
        boots = iter(["old", "new"])
        box.boot_id = lambda: next(boots)
        with mock.patch.multiple(box_restart, readiness=lambda *_: [], kernel_line=lambda _: "",
                                 recover=mock.DEFAULT), mock.patch("builtins.input", return_value="STARTA OM"):
            box_restart.restart(box, self.path, "", False)
            box_restart.recover.assert_called_once()


if __name__ == "__main__":
    unittest.main()
