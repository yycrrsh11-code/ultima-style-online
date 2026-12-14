import json
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
DOWNLOAD_STATE = ROOT / "Assets/Scripts/States/DownloadState.cs"
DIRECTORY_DOWNLOADER = ROOT / "Assets/Scripts/DirectoryDownloader.cs"
CLILOC_LOADER = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Assets/ClilocLoader.cs"
SETTINGS = ROOT / "Assets/Resources/settings.json"


class KoreanFileDownloadTests(unittest.TestCase):
    def test_korean_cliloc_is_in_first_install_file_filter(self):
        source = DOWNLOAD_STATE.read_text(encoding="utf-8-sig")
        self.assertIn('".kor"', source)

    def test_existing_installs_request_only_missing_localization_assets(self):
        source = DOWNLOAD_STATE.read_text(encoding="utf-8-sig")
        self.assertIn("else if (serverConfiguration.AllFilesDownloaded)", source)
        self.assertIn("CheckForMissingKoreanFiles(port)", source)
        self.assertIn('new[] {"Cliloc.kor", "Cliloc.enu"}', source)
        self.assertIn('Enumerable.Range(0, 13)', source)
        self.assertIn('string.Equals(uri.Host, "210.204.157.145"', source)
        self.assertIn('port == 8080', source)

    def test_localization_downloads_use_temp_files_and_validate_before_install(self):
        source = DIRECTORY_DOWNLOADER.read_text(encoding="utf-8-sig")
        self.assertIn('filePath + ".localization-download"', source)
        self.assertIn("request.downloadedBytes", source)
        self.assertIn("downloadState.ValidateLocalizationFile(fileName, temporaryPath)", source)
        self.assertIn("File.Move(temporaryPath, finalPath)", source)
        self.assertIn("RecordLocalizationChecksum(finalPath)", source)

    def test_kor_default_and_english_id_fallback_are_configured(self):
        settings = json.loads(SETTINGS.read_text(encoding="utf-8"))
        self.assertEqual(settings["lang"], "KOR")
        loader = CLILOC_LOADER.read_text(encoding="utf-8-sig")
        self.assertIn('_cliloc = $"Cliloc.{lang.ToLowerInvariant()}";', loader)
        self.assertIn('string.Compare(_cliloc, "cliloc.enu"', loader)
        self.assertIn('ReadCliloc(enupath);', loader)


if __name__ == "__main__":
    unittest.main()
