import unittest
from pathlib import Path


UPDATE = Path(__file__).resolve().parents[1] / "update.sh"


class UpdateSafetyTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = UPDATE.read_text(encoding="utf-8")

    def test_graceful_stop_and_verified_saves_backup_precede_changes(self):
        stop = self.source.index("systemctl stop servuo.service")
        stopped_check = self.source.index("if [[ \"$STOPPED\" -ne 1 ]]")
        saves_backup = self.source.index('tar -czf "$WORLD_ARCHIVE"')
        source_backup = self.source.index('tar --exclude=')
        checksum_verification = self.source.index('sha256sum -c "$CHECKSUMS"')
        patch = self.source.index('"$PATCHER" "$SERVUO_DIR"')
        build = self.source.index('dotnet" build ServUO.sln')

        self.assertLess(stop, stopped_check)
        self.assertLess(stopped_check, saves_backup)
        self.assertLess(saves_backup, source_backup)
        self.assertLess(source_backup, checksum_verification)
        self.assertLess(checksum_verification, patch)
        self.assertLess(patch, build)
        self.assertIn("Saves Config/Accounts.cfg", self.source)

    def test_failure_path_restores_source_and_build_then_restarts_stopped_service(self):
        self.assertIn("trap rollback EXIT", self.source)
        self.assertIn('tar -xzf "$SOURCE_ARCHIVE" -C "$SERVUO_DIR"', self.source)
        self.assertIn('cp -a "$artifact" "$SERVUO_DIR/"', self.source)
        self.assertIn('if [[ "$STOPPED" -eq 1 ]]; then', self.source)
        self.assertIn("systemctl start servuo.service || true", self.source)

    def test_lock_released_and_build_children_do_not_inherit_it(self):
        self.assertIn("flock -u 9", self.source)
        self.assertIn("exec 9>&-", self.source)
        self.assertEqual(self.source.count("-nodeReuse:false -v:minimal 9>&-"), 2)
        self.assertIn("restore ServUO.sln --ignore-failed-sources 9>&-", self.source)

    def test_failed_new_process_stops_before_restoring_files(self):
        rollback = self.source[self.source.index("rollback() {"):self.source.index("trap rollback EXIT")]
        self.assertLess(rollback.index("systemctl stop servuo.service"), rollback.index('tar -xzf "$SOURCE_ARCHIVE"'))
        self.assertIn("MainPID", rollback)
        self.assertIn("automatic rollback aborted", rollback)
        self.assertIn("NEW_START_ATTEMPTED=1", self.source)

    def test_stop_failure_does_not_continue_to_backup(self):
        self.assertNotIn("systemctl stop servuo.service || true", self.source)
        self.assertIn("Graceful stop failed", self.source)

    def test_update_never_runs_world_creation(self):
        self.assertNotIn("CreateWorld", self.source)
        self.assertNotIn("rm -rf /srv/servuo", self.source)


if __name__ == "__main__":
    unittest.main()
