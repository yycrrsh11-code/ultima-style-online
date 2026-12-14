import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PATCH = (ROOT / "apply-linux-patch.sh").read_text(encoding="utf-8")
INSTALL = (ROOT / "install.sh").read_text(encoding="utf-8")

class AccountPolicyTests(unittest.TestCase):
    def run_policy(self, original):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            cfg = root / "Config/Accounts.cfg"
            cfg.parent.mkdir()
            cfg.write_bytes(original)
            helper = PATCH.split("def read_text(p):", 1)[1].split("def normalize_newlines", 1)[0]
            policy = PATCH.split("def set_public_account_policy():", 1)[1].split("set_public_account_policy()\n", 1)[0]
            ns = {"root": root}
            exec("def read_text(p):" + helper + "\ndef set_public_account_policy():" + policy, ns)
            ns["set_public_account_policy"]()
            result = cfg.read_bytes()
            ns["set_public_account_policy"]()
            self.assertEqual(result, cfg.read_bytes())
            return result

    def test_existing_install_and_idempotence(self):
        self.assertEqual(self.run_policy(b"AutoCreateAccounts=False\nAccountsPerIp=1\nProtectPasswords=NewSecureCrypt\nPasswordCommandEnabled=False\n"),
                         b"AutoCreateAccounts=True\nAccountsPerIp=3\nProtectPasswords=NewSecureCrypt\nPasswordCommandEnabled=False\n")

    def test_fresh_install_and_crlf(self):
        self.assertEqual(self.run_policy(b"AutoCreateAccounts=True\r\nAccountsPerIp=1\r\nProtectPasswords=NewCrypt\r\n"),
                         b"AutoCreateAccounts=True\r\nAccountsPerIp=3\r\nProtectPasswords=NewSecureCrypt\r\n")

    def test_duplicate_rejected(self):
        with self.assertRaises(SystemExit):
            self.run_policy(b"AutoCreateAccounts=False\nAutoCreateAccounts=True\nAccountsPerIp=1\nProtectPasswords=NewCrypt\n")

    def test_install_policy_matches(self):
        self.assertIn("grep -q '^AutoCreateAccounts=True$'", INSTALL)
        self.assertIn("grep -q '^AccountsPerIp=3$'", INSTALL)
        self.assertIn("grep -q '^ProtectPasswords=NewSecureCrypt$'", INSTALL)
