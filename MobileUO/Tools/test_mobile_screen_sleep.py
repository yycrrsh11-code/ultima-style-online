import unittest
from pathlib import Path


class MobileScreenSleepTests(unittest.TestCase):
    def setUp(self):
        root = Path(__file__).resolve().parents[1]
        self.source = (root / "Assets/Scripts/ClientRunner.cs").read_text(encoding="utf-8-sig")

    def method(self, name):
        start = self.source.index(name)
        end = self.source.index("\n\t}", start) if "\n\t}" in self.source[start:] else len(self.source)
        return self.source[start:end]

    def test_only_connected_foreground_mobile_game_keeps_display_awake(self):
        source = self.method("private void UpdateGameScreenSleep()")
        for required in (
            "Application.isMobilePlatform", "isActiveAndEnabled",
            "!applicationPaused", "Client.Game?.Scene is GameScene",
            "NetClient.Socket.IsConnected",
            "previousSleepTimeout = Screen.sleepTimeout",
            "Screen.sleepTimeout = SleepTimeout.NeverSleep",
            "RestoreGameScreenSleep();",
        ):
            self.assertIn(required, source)
        self.assertLess(source.index("previousSleepTimeout = Screen.sleepTimeout"),
                        source.index("Screen.sleepTimeout = SleepTimeout.NeverSleep"))

    def test_prior_timeout_not_overwritten_on_repeated_updates(self):
        source = self.method("private void UpdateGameScreenSleep()")
        self.assertLess(source.index("if (keepingGameScreenAwake)"),
                        source.index("previousSleepTimeout = Screen.sleepTimeout"))
        restore = self.method("private void RestoreGameScreenSleep()")
        self.assertIn("if (!keepingGameScreenAwake)", restore)
        self.assertIn("Screen.sleepTimeout = previousSleepTimeout", restore)
        self.assertIn("keepingGameScreenAwake = false", restore)

    def test_game_lifecycle_rechecks_or_releases_display(self):
        self.assertIn("UpdateGameScreenSleep();", self.method("private void Update()"))
        self.assertIn("applicationPaused = paused;", self.method("private void OnApplicationPause(bool paused)"))
        self.assertIn("UpdateGameScreenSleep();", self.method("private void OnApplicationPause(bool paused)"))
        self.assertIn("RestoreGameScreenSleep();", self.method("private void OnDisable()"))
        self.assertIn("private void OnApplicationQuit()\n    {\n\t    RestoreGameScreenSleep();", self.source)
        self.assertIn("private void OnGameExiting(object sender, EventArgs e)\n    {\n\t    RestoreGameScreenSleep();", self.source)
        self.assertIn("private void OnSceneChanged()\n    {\n\t    UpdateGameScreenSleep();", self.source)


if __name__ == "__main__":
    unittest.main()
