"""Guards for the launcher: it trusts only the game's own repository and checks a download before using it."""
from __future__ import annotations

import json
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
SOURCE = (ROOT / 'launcher/BlueMapLauncher.cs').read_text(encoding='utf-8')
PREFIX = 'https://github.com/sjorswakka-sketch/bluemap/releases/download/'


class LauncherTests(unittest.TestCase):
    def test_it_reads_the_version_list_of_the_main_branch(self) -> None:
        self.assertIn('"https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/preview.json"', SOURCE)
        self.assertIn('DownloadPrefix = "' + PREFIX + '"', SOURCE)

    def test_the_published_version_list_is_one_the_launcher_accepts(self) -> None:
        manifest = json.loads((ROOT / 'migration/preview.json').read_text(encoding='utf-8'))
        self.assertEqual(manifest['schemaVersion'], 1)
        self.assertRegex(manifest['previewVersion'], r'^[A-Za-z0-9][A-Za-z0-9._-]{0,39}$')
        self.assertRegex(manifest['packageName'], r'^[A-Za-z0-9][A-Za-z0-9._-]{0,115}\.zip$')
        self.assertTrue(manifest['packageUrl'].startswith(PREFIX) and manifest['packageUrl'].endswith('/' + manifest['packageName']))
        self.assertRegex(manifest['packageSha256'], r'^[0-9a-f]{64}$')
        self.assertTrue(0 < manifest['packageBytes'] <= 600 * 1024 * 1024)

    def test_a_download_is_checked_before_it_is_unpacked(self) -> None:
        install = SOURCE.split('public static void Install(')[1].split('public static bool Start(')[0]
        check = install.index('Sha256Of(package) != manifest.Sha256')
        self.assertLess(install.index('Download(manifest, package'), check)
        self.assertLess(check, install.index('Extract(package, staging)'))
        # The version in use is switched only after the new one is complete.
        self.assertLess(install.index('Extract(package, staging)'), install.index('File.Move(pointer, CurrentFile)'))

    def test_nothing_is_unpacked_outside_the_version_folder(self) -> None:
        extract = SOURCE.split('static void Extract(')[1].split('static void DeleteFolder(')[0]
        self.assertIn('if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw', extract)
        self.assertIn('entry.ExtractToFile(full, false)', extract)

    def test_only_github_serves_the_package(self) -> None:
        download = SOURCE.split('static void Download(')[1].split('static void Extract(')[0]
        self.assertIn('response.ResponseUri.Scheme != "https"', download)
        self.assertIn('host.EndsWith(".githubusercontent.com"', download)

    def test_test_switches_cannot_touch_a_real_installation(self) -> None:
        self.assertIn('if (manifestFile != null && !custom)', SOURCE)
        self.assertIn('Core.AllowLocalPackage = manifestFile != null;', SOURCE)

    def test_the_player_chooses_where_the_game_goes(self) -> None:
        # Asked by a tester: the game must be installable on another drive.
        self.assertIn('if (Core.LocationChosen) { ShowWhere(); Begin(); return; }', SOURCE)
        self.assertIn('new FolderBrowserDialog', SOURCE)
        choose = SOURCE.split('public static void ChooseLocation(')[1].split('public static void Log(')[0]
        # Updates delete old versions inside the folder, so a folder with someone else's files is refused before anything is written.
        self.assertLess(choose.index('Directory.GetFileSystemEntries(target).Length > 0'), choose.index('Directory.CreateDirectory(target)'))
        self.assertIn('string.Equals(Path.GetFileName(full), FolderName', SOURCE)
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        self.assertIn("'--choose', str(other)", tool)

    def test_the_news_is_text_only_and_never_decides_what_is_fetched(self) -> None:
        self.assertIn('NewsUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/news.json"', SOURCE)
        parse = SOURCE.split('public static News ParseNews(')[1].split('public static News FetchNews(')[0]
        for word in ('PackageUrl', 'Process.Start', 'Install(', 'Download('):
            self.assertNotIn(word, parse)
        # The one link in the window is fixed in the program; the news cannot point it elsewhere.
        self.assertIn('HomePage = "https://github.com/sjorswakka-sketch/bluemap#readme"', SOURCE)
        self.assertIn('Process.Start(Core.HomePage)', SOURCE)
        # Unreadable or unreachable news never stops the game from being fetched or started.
        self.assertNotIn('FetchNews', SOURCE.split('void Fetch()')[1].split('public static class Program')[0])
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        self.assertIn("'--news-file'", tool)
        self.assertIn("',banner.png'", tool)
        self.assertEqual((ROOT / 'launcher/banner.png').read_bytes()[:8], b'\x89PNG\r\n\x1a\n')

    def test_the_published_news_is_news_the_launcher_shows(self) -> None:
        news = json.loads((ROOT / 'migration/news.json').read_text(encoding='utf-8'))
        self.assertEqual(news['schemaVersion'], 1)
        # A launcher older than this one tells its player to download the launcher again.
        self.assertIn('LauncherVersion = "' + news['launcherVersion'] + '"', SOURCE)
        texts = [news['working']] + [update['text'] for update in news['updates']]
        self.assertTrue(1 <= len(news['updates']) <= 8)
        for text in texts:
            for language in ('nl', 'en'):
                self.assertTrue(0 < len(text[language]) <= 400, text)
        for update in news['updates']:
            self.assertRegex(update['version'], r'^[0-9]+\.[0-9]+$')
            self.assertTrue(0 < len(update['date']) <= 20)
        # The news is brought up to date with every release.
        preview = json.loads((ROOT / 'migration/preview.json').read_text(encoding='utf-8'))['previewVersion']
        self.assertTrue(preview.startswith(news['updates'][0]['version'] + '.'), preview)

    def test_it_builds_with_the_compiler_windows_ships(self) -> None:
        # C# 5 only: no string interpolation, null-conditional access or expression-bodied members.
        self.assertIsNone(re.search(r'\$"|\?\.|\)\s*=>\s*[A-Za-z(]', SOURCE))
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        self.assertIn("Framework64/v4.0.30319", tool)
        self.assertIn("'--no-start'", tool)


if __name__ == '__main__':
    unittest.main()
