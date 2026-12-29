#!/usr/bin/env python3
"""The parts of box-restart.py that can break without anyone running it. Needs no box."""
import importlib.util
from pathlib import Path
import re
import unittest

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


if __name__ == "__main__":
    unittest.main()
