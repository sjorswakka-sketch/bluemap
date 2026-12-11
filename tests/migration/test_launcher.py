"""Guards for the launcher: it trusts only the game's own repository and checks a download before using it."""
from __future__ import annotations

import json
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
SOURCE = (ROOT / 'launcher/BlueMapLauncher.cs').read_text(encoding='utf-8')
PREFIX = 'https://github.com/sjorswakka-sketch/bluemap/releases/download/'
SOURCE_VERSION = re.search(r'LauncherVersion = "([0-9]+\.[0-9]+\.[0-9]+)"', SOURCE).group(1)
PLACEHOLDER_SHA = '0' * 64  # migration/launcher.json before the launcher release fills in the real file


def version_of(text: str) -> tuple[int, ...]:
    return tuple(int(part) for part in text.split('.'))


def section(start: str, end: str) -> str:
    return SOURCE.split(start)[1].split(end)[0]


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
        # A launcher older than the one named here tells its player to download the launcher again (the fallback, and how 1.x
        # learns about 2.0). Until the launcher release the news keeps naming the last released launcher, never a newer one;
        # tools/write_launcher_manifest.py sets it together with migration/launcher.json at the release.
        self.assertLessEqual(version_of(news['launcherVersion']), version_of(SOURCE_VERSION))
        launcher = json.loads((ROOT / 'migration/launcher.json').read_text(encoding='utf-8'))
        if launcher['packageSha256'] != PLACEHOLDER_SHA:
            self.assertEqual(news['launcherVersion'], launcher['launcherVersion'])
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

    def test_the_published_launcher_list_is_one_the_launcher_accepts(self) -> None:
        self.assertIn('LauncherManifestUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/launcher.json"', SOURCE)
        launcher = json.loads((ROOT / 'migration/launcher.json').read_text(encoding='utf-8'))
        self.assertEqual(set(launcher), {'schemaVersion', 'launcherVersion', 'packageName', 'packageUrl', 'packageSha256', 'packageBytes'})
        self.assertEqual(launcher['schemaVersion'], 1)
        # The list names exactly the launcher in this source, so a launcher never offers itself an older or unknown version.
        self.assertEqual(launcher['launcherVersion'], SOURCE_VERSION)
        self.assertEqual(launcher['packageName'], 'BlueMapLauncher.exe')
        self.assertEqual(launcher['packageUrl'], PREFIX + 'launcher-v' + SOURCE_VERSION + '/BlueMapLauncher.exe')
        self.assertRegex(launcher['packageSha256'], r'^[0-9a-f]{64}$')
        self.assertTrue(0 < launcher['packageBytes'] <= 20 * 1024 * 1024)
        self.assertIn('MaximumLauncherBytes = 20L * 1024 * 1024', SOURCE)
        tool = (ROOT / 'tools/write_launcher_manifest.py').read_text(encoding='utf-8')
        self.assertIn("'launcher-v' + version + '/' + NAME", tool)
        self.assertIn("data[:2] != b'MZ'", tool)

    def test_a_new_launcher_comes_only_from_the_github_releases(self) -> None:
        parse = section('public static Manifest ParseLauncherManifest(', 'public static Manifest FetchLauncherManifest(')
        # The address must be exactly the release of the announced version (review 2026-12-11: a prefix check let "../" reach other repositories).
        self.assertIn('manifest.PackageUrl != LauncherDownload(manifest.Version) || !ReleaseDownload(manifest.PackageUrl, LauncherFileName)', parse)
        self.assertIn('return DownloadPrefix + "launcher-v" + version + "/" + LauncherFileName;', SOURCE)
        # The game's packages follow the same strict rule, judged on the text as written and unchanged by Uri.
        game = section('public static Manifest ParseManifest(', 'static HttpWebRequest Request(')
        self.assertIn('if (!local && !ReleaseDownload(manifest.PackageUrl, manifest.PackageName))', game)
        rule = section('public static bool ReleaseDownload(', 'public static Manifest ParseManifest(')
        self.assertIn('!SafeName(match.Groups[1].Value, 120) || match.Groups[2].Value != fileName', rule)
        self.assertIn('parsed.AbsoluteUri == url', rule)
        self.assertIn('"([A-Za-z0-9._-]+)/([A-Za-z0-9._-]+)\\\\z"', SOURCE)
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        for sneaky in ("'../../../../attacker/repo/releases/download/v1/'", "'%2e%2e/%2e%2e/%2e%2e/%2e%2e/attacker/repo/releases/download/v1/'",
                       "PREFIX + '..\\\\..\\\\..\\\\..\\\\attacker/repo/releases/download/launcher-v'"):
            self.assertIn(sneaky, tool)
        self.assertIn('bool local = AllowLocalLauncher && ', parse)
        self.assertIn('!Hex64(manifest.Sha256) || manifest.Bytes <= 0 || manifest.Bytes > MaximumLauncherBytes', parse)
        update = section('public static SelfUpdateOutcome UpdateLauncher(', 'public static string InstalledVersion(')
        # The same download as the game: https from GitHub only, never more bytes than announced.
        self.assertIn('Download(manifest, next, ', update)
        download = section('static void Download(', 'static void Extract(')
        self.assertIn('if (allowLocal && File.Exists(manifest.PackageUrl))', download)
        self.assertIn('if (total > manifest.Bytes) throw', download)

    def test_a_new_launcher_is_checked_before_it_replaces_this_one(self) -> None:
        update = section('public static SelfUpdateOutcome UpdateLauncher(', 'public static string InstalledVersion(')
        download = update.index('Download(manifest, next, ')
        checksum = update.index('Sha256Of(next) != manifest.Sha256')
        program = update.index('!StartsWithMz(next)')
        version = update.index('AssemblyName.GetAssemblyName(next).Version')
        swap = update.index('File.Move(self, old)')
        self.assertLess(download, checksum)
        self.assertLess(checksum, swap)
        self.assertLess(program, swap)
        self.assertLess(version, swap)
        self.assertLess(swap, update.index('File.Move(next, self)'))
        self.assertLess(update.index('File.Move(next, self)'), update.index('Process.Start('))
        self.assertIn('[assembly: AssemblyVersion(BlueMapLauncher.Core.LauncherVersion)]', SOURCE)
        # Only a launcher that is really newer is fetched, and a run started by an update never updates again.
        self.assertIn('if (!IsNewer(manifest.Version, LauncherVersion)) return outcome;', update)
        self.assertLess(update.index('if (UpdatedFrom != null) { outcome.Result = SelfUpdateResult.Skipped;'), update.index('source()'))
        self.assertIn('line.Add("--updated-from"); line.Add(LauncherVersion);', SOURCE)

    def test_a_failed_update_puts_the_original_back(self) -> None:
        update = section('public static SelfUpdateOutcome UpdateLauncher(', 'public static string InstalledVersion(')
        rollback = update[update.rindex('catch (Exception error)'):]
        self.assertIn('if (swapped && File.Exists(old)) Retry(delegate { File.Delete(self); });', rollback)
        self.assertIn('if (moved && !File.Exists(self) && File.Exists(old)) File.Move(old, self);', rollback)
        finish = rollback[rollback.index('finally'):]
        self.assertIn('if (File.Exists(next)) File.Delete(next);', finish)
        # A folder the player cannot write in keeps the old way: the link to download the launcher by hand.
        self.assertIn('catch (Exception error)\n                {\n                    if (!(error is IOException || error is UnauthorizedAccessException)) throw;', update)
        # The swap cannot be cut off by closing the window, and the new file is checked again under its final name.
        self.assertLess(update.index('Thread.CurrentThread.IsBackground = false;'), update.index('File.Move(self, old)'))
        self.assertLess(update.index('File.Move(next, self); swapped = true;'), update.index('if (Sha256Of(self) != manifest.Sha256)'))
        self.assertLess(update.index('if (Sha256Of(self) != manifest.Sha256)'), update.index('Process.Start('))
        # A new launcher that crashes on start (no .ok note) is rolled back; a failed update is not downloaded again for a day.
        self.assertIn('if (started != null && !StartedWell(started, ok))', update)
        self.assertLess(update.index('if (FailedRecently(attempt))'), update.index('Download(manifest, next, '))
        self.assertIn('if (!cancelled()) RememberFailure(attempt);', update)
        self.assertIn('Download(manifest, next, delegate(long done, long all) { }, cancelled, AllowLocalLauncher);', update)
        self.assertIn('if (outcome.Result == SelfUpdateResult.Fallback) { newerVersion = outcome.Version; ShowNewer(newerVersion); }', SOURCE)
        self.assertIn('if (Core.LauncherOutdated(latest)) ShowNewer(latest.Launcher);', SOURCE)
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        for proof in ("'--test-fail-restart'", "untouched(r, 'Rollback after the swap')", "untouched(b, 'Bad checksum')", "deny_writing(e.parent, True)",
                      "untouched(f, 'Not a program')", "'self-update=none launcher='"):
            self.assertIn(proof, tool)

    def test_the_old_launcher_is_cleaned_up_on_every_start(self) -> None:
        clean = section('public static void CleanUpOldLauncher(', 'static string Quote(')
        self.assertIn('string old = SelfPath + ".old", next = SelfPath + ".new", ok = SelfPath + ".ok";', clean)
        # Only one launcher per program file cleans up or swaps at a time.
        self.assertIn('using (var turn = Turn.Take(patient ? 3000 : 0))', clean)
        self.assertIn('if (File.Exists(old)) File.Delete(old);', clean)
        main = section('public static int Main(', '\n    }\n}')
        self.assertLess(main.index('Core.CleanUpOldLauncher('), main.index('Core.UpdateLauncher('))
        # The launcher brings itself up to date before the game, in the window and without it.
        self.assertLess(main.index('Core.UpdateLauncher('), main.index('Core.Install('))
        window = section('void UpdateSelf()', 'void Continue()')
        self.assertLess(window.index('Core.CleanUpOldLauncher('), window.index('Core.UpdateLauncher('))
        self.assertIn('Continue();', window)
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        self.assertIn("'A leftover .old was not cleaned up", tool)

    def test_self_update_test_switches_cannot_replace_a_real_launcher(self) -> None:
        self.assertIn('if (selfPath != null && !custom) { Console.Error.WriteLine("--self-path needs --root"); return 2; }', SOURCE)
        self.assertIn('if (launcherFile != null && (!custom || selfPath == null))', SOURCE)
        self.assertIn('if (Core.FailRestartForTests && selfPath == null)', SOURCE)
        self.assertIn('Core.AllowLocalLauncher = launcherFile != null;', SOURCE)
        update = section('public static SelfUpdateOutcome UpdateLauncher(', 'public static string InstalledVersion(')
        # With --self-path nothing is restarted: the test only sees the restart line.
        self.assertIn('if (!SelfPathForTests && !cancelled())', update)
        # --self-path only inside the test's own root, always with a launcher list from disk, and any own root switches the self-update off.
        self.assertIn('{ Console.Error.WriteLine("--self-path must be inside --root"); return 2; }', SOURCE)
        self.assertIn('if (custom && selfPath == null) Core.SelfUpdateEnabled = false;', SOURCE)
        self.assertIn('if (selfPath != null && Core.SelfUpdateEnabled && launcherFile == null) { Console.Error.WriteLine("--self-path needs --launcher-manifest-file"); return 2; }', SOURCE)
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        self.assertIn("switch = () if self_update else ('--no-self-update',)", tool)

    def test_the_window_is_drawn_in_the_games_style(self) -> None:
        # Launcher 2.0 looks like the game (style 2, UI variant B: wood and parchment) and has an icon of its own.
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        self.assertIn("'/win32icon:' + str(ICON)", tool)
        self.assertIn("',icon.ico'", tool)
        for name in ('ui.png', 'ui.json', 'font-body.png', 'font-small.png', 'font.json'):
            self.assertIn("'" + name + "'", tool)
            self.assertTrue((ROOT / 'launcher' / name).is_file(), name)
        self.assertEqual((ROOT / 'launcher/icon.ico').read_bytes()[:4], b'\x00\x00\x01\x00')
        self.assertIn('Icon = Pixel.AppIcon();', SOURCE)
        # Whole game pixels only: nearest neighbour, no smoothing, and Windows must not stretch the window.
        prepare = section('public static void Prepare(Graphics g)', 'static void Blit(')
        self.assertIn('InterpolationMode.NearestNeighbor', prepare)
        self.assertIn('PixelOffsetMode.Half', prepare)
        self.assertIn('NativeMethods.SetProcessDPIAware();', SOURCE)
        # The buttons stay real buttons, so Tab, Enter, Esc and screen readers keep working.
        self.assertIn('public sealed class PixelButton : Button', SOURCE)
        self.assertIn('AcceptButton = play; CancelButton = close;', SOURCE)
        self.assertIn('screenshot_selftest(exe, work, source)', tool)

    def test_the_window_picture_switch_cannot_touch_a_real_installation(self) -> None:
        self.assertIn('if (screenshot != null && !custom) { Console.Error.WriteLine("--screenshot needs --root"); return 2; }', SOURCE)
        main = section('public static int Main(', '\n    }\n}')
        picture = main.index('LauncherForm.Screenshot(')
        # The picture is made and the launcher exits before anything is cleaned up, replaced, fetched, installed or started.
        for later in ('Core.CleanUpOldLauncher(', 'Core.UpdateLauncher(', 'Core.Install(', 'Core.Start(', 'Application.Run('):
            self.assertLess(picture, main.index(later), later)
        shot = section('public static int Screenshot(string path)', 'void UpdateSelf()')
        for word in ('Thread', 'Fetch', 'Install(', 'Start(', 'UpdateLauncher', 'ChooseLocation', 'CachedNews'):
            self.assertNotIn(word, shot)

    def test_it_builds_with_the_compiler_windows_ships(self) -> None:
        # C# 5 only: no string interpolation, null-conditional access or expression-bodied members.
        self.assertIsNone(re.search(r'\$"|\?\.|\)\s*=>\s*[A-Za-z(]', SOURCE))
        tool = (ROOT / 'tools/build_launcher.py').read_text(encoding='utf-8')
        self.assertIn("Framework64/v4.0.30319", tool)
        self.assertIn("'--no-start'", tool)


if __name__ == '__main__':
    unittest.main()
