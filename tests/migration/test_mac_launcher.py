"""Guards for the Mac launcher: it trusts only the game's own repository, checks a download before unpacking it, never writes
outside its folder, never leaves the player without a launcher, and its test switches cannot touch a real installation.

Nothing here starts Unity, the launcher or a game; tools/build_mac_launcher.py proves the same rules by running them.
"""
from __future__ import annotations

import json
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / 'launcher-mac'
CORE = (PROJECT / 'Assets/Launcher/MacLauncherCore.cs').read_text(encoding='utf-8')
WINDOW = (PROJECT / 'Assets/Launcher/LauncherWindow.cs').read_text(encoding='utf-8')
BUILD = (PROJECT / 'Assets/Editor/BuildMacLauncher.cs').read_text(encoding='utf-8')
TOOL = (ROOT / 'tools/build_mac_launcher.py').read_text(encoding='utf-8')
PREFIX = 'https://github.com/sjorswakka-sketch/bluemap/releases/download/'
BRANCH = 'https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/'
VERSION = re.search(r'LauncherVersion = "([0-9]+\.[0-9]+\.[0-9]+)"', CORE).group(1)
PLACEHOLDER_SHA = '0' * 64


def section(start: str, end: str, text: str = CORE) -> str:
    return text.split(start, 1)[1].split(end, 1)[0]


class MacLauncherTests(unittest.TestCase):
    def test_the_core_has_no_unity_in_it(self) -> None:
        # The same file is compiled by the Windows C# compiler for the headless self-test.
        self.assertNotIn('using UnityEngine', CORE)
        self.assertNotIn('UnityEngine.', CORE)

    def test_it_reads_the_mac_lists_of_the_main_branch(self) -> None:
        self.assertIn('ManifestUrl = "' + BRANCH + 'preview-mac.json"', CORE)
        self.assertIn('NewsUrl = "' + BRANCH + 'news.json"', CORE)
        self.assertIn('LauncherManifestUrl = "' + BRANCH + 'launcher-mac.json"', CORE)
        self.assertIn('DownloadPrefix = "' + PREFIX + '"', CORE)
        self.assertIn('LauncherPackageName = "BlueMapLauncher-Mac.zip", LauncherAppName = "BlueMapLauncher.app", BundleId = "nl.bluemap.launcher"', CORE)
        self.assertIn('LauncherReleasePrefix = "launcher-mac-v"', CORE)
        self.assertIn('GamePackageSuffix = "-macOS-universal.zip"', CORE)
        # The Windows launcher keeps reading its own lists.
        windows = (ROOT / 'launcher/BlueMapLauncher.cs').read_text(encoding='utf-8')
        self.assertIn('migration/preview.json"', windows)
        self.assertIn('migration/launcher.json"', windows)

    def test_the_mac_version_list_names_only_a_mac_package(self) -> None:
        parse = section('public static Manifest ParseManifest(', 'static HttpWebRequest Request(')
        self.assertIn('!manifest.PackageName.EndsWith(GamePackageSuffix, StringComparison.Ordinal)', parse)
        self.assertIn('if (!local && (!named || !ReleaseDownload(manifest.PackageUrl, manifest.PackageName)))', parse)
        # The address must be exactly packageName in the unity-phase... release that releaseTag names.
        self.assertIn('bool named = SafeName(tag, 120) && tag.StartsWith(GameReleasePrefix, StringComparison.Ordinal) && manifest.PackageUrl == DownloadPrefix + tag + "/" + manifest.PackageName;', parse)
        self.assertIn('GameReleasePrefix = "unity-phase"', CORE)
        self.assertIn('!Hex64(manifest.Sha256) || manifest.Bytes <= 0 || manifest.Bytes > MaximumPackageBytes', parse)
        self.assertIn('schema != 1', parse)
        path = ROOT / 'migration/preview-mac.json'
        if path.exists():
            manifest = json.loads(path.read_text(encoding='utf-8'))
            self.assertEqual(manifest['schemaVersion'], 1)
            self.assertRegex(manifest['previewVersion'], r'^[A-Za-z0-9][A-Za-z0-9._-]{0,39}$')
            self.assertRegex(manifest['packageName'], r'^[A-Za-z0-9][A-Za-z0-9._-]{0,99}-macOS-universal\.zip$')
            self.assertEqual(manifest['packageUrl'], PREFIX + manifest['releaseTag'] + '/' + manifest['packageName'])
            self.assertRegex(manifest['packageSha256'], r'^[0-9a-f]{64}$')
            self.assertTrue(0 < manifest['packageBytes'] <= 600 * 1024 * 1024)

    def test_the_mac_launcher_list_names_only_the_mac_launcher(self) -> None:
        parse = section('public static Manifest ParseLauncherManifest(', 'public static string LauncherDownload(')
        self.assertIn('manifest.PackageName != LauncherPackageName', parse)
        self.assertIn('manifest.PackageUrl != LauncherDownload(manifest.Version) || !ReleaseDownload(manifest.PackageUrl, LauncherPackageName)', parse)
        self.assertIn('return DownloadPrefix + LauncherReleasePrefix + version + "/" + LauncherPackageName;', CORE)
        path = ROOT / 'migration/launcher-mac.json'
        if path.exists():
            launcher = json.loads(path.read_text(encoding='utf-8'))
            self.assertEqual(set(launcher), {'schemaVersion', 'launcherVersion', 'packageName', 'packageUrl', 'packageSha256', 'packageBytes'})
            self.assertEqual(launcher['launcherVersion'], VERSION)
            self.assertEqual(launcher['packageName'], 'BlueMapLauncher-Mac.zip')
            self.assertEqual(launcher['packageUrl'], PREFIX + 'launcher-mac-v' + VERSION + '/BlueMapLauncher-Mac.zip')
            self.assertRegex(launcher['packageSha256'], r'^[0-9a-f]{64}$')
            self.assertTrue(0 < launcher['packageBytes'] <= 300 * 1024 * 1024)
        news = json.loads((ROOT / 'migration/news.json').read_text(encoding='utf-8'))
        if 'macLauncherVersion' in news:
            self.assertLessEqual(tuple(int(p) for p in news['macLauncherVersion'].split('.')), tuple(int(p) for p in VERSION.split('.')))

    def test_only_github_serves_a_download(self) -> None:
        download = section('static void Download(', 'sealed class Unpacked')
        self.assertIn('response.ResponseUri.Scheme != "https"', download)
        self.assertIn('host == "github.com" || host.EndsWith(".github.com", StringComparison.Ordinal) || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal)', download)
        self.assertIn('if (total > manifest.Bytes) throw', download)
        rule = section('public static bool ReleaseDownload(', 'static Dictionary<string, object> Read(')
        self.assertIn('!SafeName(match.Groups[1].Value, 120) || match.Groups[2].Value != fileName', rule)
        self.assertIn('parsed.AbsoluteUri == url', rule)
        for sneaky in ("'%2e%2e/%2e%2e/%2e%2e/%2e%2e/attacker/repo/releases/download/v1/'", "'..\\\\..\\\\..\\\\..\\\\attacker/repo/releases/download/v1/'",
                       "'launcher-v' + bumped + '/' + PACKAGE", "'https://example.com/' + PACKAGE"):
            self.assertIn(sneaky, TOOL)

    def test_a_download_is_checked_before_it_is_unpacked(self) -> None:
        install = section('public static void Install(', 'public static bool Start(')
        check = install.index('Sha256Of(package) != manifest.Sha256')
        self.assertLess(install.index('Download(manifest, package'), check)
        self.assertLess(check, install.index('Extract(package, staging)'))
        self.assertLess(install.index('Extract(package, staging)'), install.index('Prepare(found, staging, "game")'))
        # The version in use is switched only after the new one is complete and runnable.
        self.assertLess(install.index('Prepare(found, staging, "game")'), install.index('File.Move(pointer, CurrentFile)'))
        self.assertIn("if (name != manifest.Version && name != previous) DeleteFolder(folder);", install)
        update = section('public static SelfUpdateOutcome UpdateLauncher(', 'public static int Headless(')
        check = update.index('Sha256Of(package) != manifest.Sha256')
        self.assertLess(update.index('Download(manifest, package, '), check)
        self.assertLess(check, update.index('Extract(package, unpacked)'))
        self.assertLess(update.index('AnnouncedLauncher(fresh, manifest.Version)'), update.index('SwapScript('))

    def test_nothing_is_unpacked_outside_its_folder(self) -> None:
        extract = section('static Unpacked Extract(', 'static void AddBatch(')
        self.assertIn('if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(name)) throw new LauncherException(Unsafe());', extract)
        self.assertIn("inner.IndexOf('\\\\') >= 0 || inner.IndexOf(':') >= 0", extract)
        # Links: relative, inside the folder, made only after unpacking, never where a real file or folder was unpacked.
        self.assertIn('link.StartsWith("/", StringComparison.Ordinal)', extract)
        self.assertIn('if (!(points + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw', extract)
        # Links are followed as the Mac follows them: nothing below a link, chains through other links, no "." or ".." links.
        self.assertIn('CheckLinks(found, root);', extract)
        links = section('static void CheckLinks(', '        static void AddBatch(')
        for rule in ('if (links.ContainsKey(Key(parts, count))) throw new LauncherException(Unsafe());', 'if (++hops > 40) throw',
                     'todo.InsertRange(0, Parts(through));', 'if (at.Count == 0 || above) throw new LauncherException(Unsafe());'):
            self.assertIn(rule, links)
        for proof in ("'BlueMap-chain'", "'BlueMap-framework'", "L2/../../../../../../escaped"):
            self.assertIn(proof, TOOL)
        self.assertIn('if (File.Exists(link.Key) || Directory.Exists(link.Key)) throw new LauncherException(Unsafe());', extract)
        self.assertIn('archive.Entries.Count > MaximumEntries', extract)
        self.assertIn('total > MaximumUnpackedBytes || written > entry.Length', extract)
        self.assertIn('FileMode.CreateNew', extract)
        # On the Mac a folder is removed with rm, which removes a link itself and never what it points at.
        self.assertIn('if (OnUnix && !PrintShell) { Shell("remove", "/bin/rm -rf " + ShellQuote(path) + "\\n"); return; }', CORE)
        for proof in ("'../../escaped.txt'", "(b'../../../../escaped', 0o120777)", "(b'/etc', 0o120777)", "'too many files'"):
            self.assertIn(proof, TOOL)

    def test_exec_bits_and_quarantine_are_restored(self) -> None:
        prepare = section('static void Prepare(', 'static void DeleteFolder(')
        self.assertIn('"/bin/chmod -R u+x,go+rx "', prepare)
        self.assertIn('AddBatch(script, "/bin/chmod +x", found.Executables);', prepare)
        self.assertIn("-type f -name '*.dylib' -exec /bin/chmod +x {} +", prepare)
        # -s: the quarantine flag is removed from a link itself, never from what it points at.
        self.assertIn('/usr/bin/xattr -d -r -s com.apple.quarantine ', prepare)
        self.assertIn('typeof(ZipArchiveEntry).GetProperty("ExternalAttributes")', CORE)
        # Every path reaches the shell inside single quotes, in a script file, never on a command line.
        self.assertIn('return "\'" + (word ?? "").Replace("\'", "\'\\\\\'\'") + "\'";', CORE)
        self.assertIn('new ProcessStartInfo("/bin/sh", file)', CORE)
        self.assertIn('/usr/bin/open -n " + ShellQuote(app)', CORE)

    def test_a_failed_swap_puts_the_original_back(self) -> None:
        script = section('public static string SwapScript(', 'public static SelfUpdateOutcome UpdateLauncher(')
        wait = script.index('while /bin/kill -0 \\"$pid\\"')
        move_old = script.index('if ! /bin/mv \\"$app\\" \\"$old\\"; then')
        move_new = script.index('if ! /bin/mv \\"$new\\" \\"$app\\"; then')
        start = script.index('/usr/bin/open -n \\"$app\\" --args')
        self.assertLess(wait, move_old)
        self.assertLess(move_old, move_new)
        self.assertLess(move_new, start)
        # A failed move, or a new launcher that never says it is up (.ok) and is not running, brings the original back and starts it.
        self.assertEqual(script.count('/bin/mv \\"$old\\" \\"$app\\"'), 2)
        self.assertIn('while [ ! -f \\"$ok\\" ]', script)
        self.assertIn('*\\"$app/Contents/MacOS/\\"*)', script)
        self.assertIn("trap '' HUP", script)
        update = section('public static SelfUpdateOutcome UpdateLauncher(', 'public static int Headless(')
        self.assertIn('if (UpdatedFrom != null) { outcome.Result = SelfUpdateResult.Skipped;', update)
        self.assertLess(update.index('if (UpdatedFrom != null)'), update.index('source()'))
        self.assertIn('if (!IsNewer(manifest.Version, LauncherVersion)) return outcome;', update)
        self.assertLess(update.index('if (FailedRecently(attempt))'), update.index('Download(manifest, package, '))
        self.assertIn('finally\n            {\n                if (!handedOver) DeleteFolder(stage);', update)
        self.assertIn('if (SelfPathForTests) Say("swap-script:\\n"', update)
        self.assertIn('line.Add("--updated-from"); line.Add(LauncherVersion);', CORE)
        # The launcher that the swap started confirms it, and does not remove what the swap still needs.
        self.assertIn('File.WriteAllText(SelfPath + ".ok", LauncherVersion', CORE)
        self.assertIn('if (string.IsNullOrEmpty(SelfPath) || UpdatedFrom != null) return;', CORE)
        for proof in ("run_swap(sh, script, work, 'a')", "untouched(r, 'Rollback after a crashed start')", "untouched(m, 'Rollback after a failed move')",
                      "'failed earlier today'", "deny_writing(e.parent, True)", "'Applications folder'"):
            self.assertIn(proof, TOOL)

    def test_test_switches_cannot_touch_a_real_installation(self) -> None:
        configure = section('public static Options Configure(', 'static Options Refuse(')
        for rule in ('if (!OnUnix && !o.Custom) return Refuse(errors, "on this system the launcher only runs with --root (test use)");',
                     'if (o.ManifestFile != null && !o.Custom) return Refuse(errors, "--manifest-file needs --root");',
                     'if (o.NewsFile != null && !(o.Custom && o.Headless)) return Refuse(errors, "--news-file needs --root and --headless");',
                     'if (o.SelfPath != null && !o.Custom) return Refuse(errors, "--self-path needs --root");',
                     'if (o.SelfPath != null && !Inside(Path.GetFullPath(o.SelfPath), Root)) return Refuse(errors, "--self-path must be inside --root");',
                     'if (o.Custom && o.SelfPath == null) SelfUpdateEnabled = false;',
                     'if (o.LauncherFile != null && (!o.Custom || o.SelfPath == null)) return Refuse(errors, "--launcher-manifest-file needs --root and --self-path");',
                     'if (o.Screenshot != null && !o.Custom) return Refuse(errors, "--screenshot needs --root");',
                     'AllowLocalPackage = o.ManifestFile != null;'):
            self.assertIn(rule, configure)
        # The real install goes to ~/Library/Application Support/BlueMapQuest; the game's saves live in BlueMapQuestUnity, apart from it.
        self.assertIn('Path.Combine(Path.Combine(Path.Combine(home ?? "", "Library"), "Application Support"), FolderName)', CORE)
        # The window takes the same switches as the headless test host, and quits on a refused combination.
        self.assertIn('options = Core.Configure(args, errors);', WINDOW)
        self.assertIn('if (options == null) { Debug.LogError("BlueMap launcher: " + errors); Application.Quit(2); return; }', WINDOW)
        # A test with its own root never points at the real launcher (its .old/.new would be cleaned up otherwise).
        self.assertIn('if (!Core.SelfPathForTests && !options.Custom)', WINDOW)

    def test_the_news_is_text_only_and_never_decides_what_is_fetched(self) -> None:
        parse = section('public static News ParseNews(', 'public static bool LauncherOutdated(')
        for word in ('PackageUrl', 'Process.Start', 'Install(', 'Download(', 'Shell('):
            self.assertNotIn(word, parse)
        # The news is shared with Windows: the Mac launcher reads only its own launcher version from it.
        self.assertIn('data.TryGetValue("macLauncherVersion", out value)', parse)
        self.assertNotIn('"launcherVersion"', parse)
        self.assertIn('HomePage = "https://github.com/sjorswakka-sketch/bluemap#readme"', CORE)
        self.assertIn('Application.OpenURL(Core.HomePage)', WINDOW)
        self.assertNotIn('FetchNews', section('void Fetch()', 'void Pretend()', WINDOW))

    def test_the_window_uses_the_shared_art_pixel_exact(self) -> None:
        art = PROJECT / 'Assets/Launcher/Art'
        for name in ('ui.png', 'ui.json', 'font-body.png', 'font-small.png', 'font.json', 'banner.png'):
            self.assertEqual((art / name).read_bytes(), (ROOT / 'launcher' / name).read_bytes(), name + ' differs from the Windows launcher art')
        for name in ('ui.png', 'font-body.png', 'font-small.png', 'banner.png', 'icon-1024.png'):
            meta = (art / (name + '.meta')).read_text(encoding='utf-8')
            for setting in ('enableMipMap: 0', 'filterMode: 0', 'nPOTScale: 0', 'textureCompression: 0'):
                self.assertIn(setting, meta, name)
        self.assertEqual((art / 'icon-1024.png').read_bytes()[16:24], (1024).to_bytes(4, 'big') * 2)
        self.assertIn('importer.filterMode = FilterMode.Point;', BUILD)
        self.assertIn('public const int ArtWidth = 334, ArtHeight = 340;', WINDOW)
        windows = (ROOT / 'launcher/BlueMapLauncher.cs').read_text(encoding='utf-8')
        self.assertIn('public const int ArtWidth = 334, ArtHeight = 340;', windows)
        self.assertTrue((PROJECT / '.gdignore').is_file())

    def test_the_build_makes_a_universal_mono_app(self) -> None:
        for needle in ('public static void BuildMac()', 'public static void BuildWindows()', 'BuildTarget.StandaloneOSX', 'ScriptingImplementation.Mono2x',
                       '"x64ARM64"', 'PlayerSettings.bundleVersion = Core.LauncherVersion;', 'PlayerSettings.SetApplicationIdentifier(standalone, Core.BundleId);',
                       'ManagedStrippingLevel.Disabled', 'PlayerSettings.resizableWindow = false;', 'PlayerSettings.SetIcons(NamedBuildTarget.Unknown'):
            self.assertIn(needle, BUILD)
        self.assertEqual((PROJECT / 'ProjectSettings/ProjectVersion.txt').read_text(encoding='utf-8'),
                         (ROOT / 'unity/ProjectSettings/ProjectVersion.txt').read_text(encoding='utf-8'))
        manifest = json.loads((PROJECT / 'Packages/manifest.json').read_text(encoding='utf-8'))
        self.assertIn('com.unity.modules.imgui', manifest['dependencies'])
        # The tool refuses to start Unity while an editor runs, signs ad hoc and zips with Unix modes.
        self.assertIn("require(not unity_running(), 'A Unity editor is running; only one Unity at a time.", TOOL)
        self.assertIn("[str(RCODESIGN), 'sign', str(app)]", TOOL)
        self.assertIn("(0o100755 if program else 0o100644) << 16", TOOL)


if __name__ == '__main__':
    unittest.main()
