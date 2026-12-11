"""Guards for the Mac release tools: the lists they write are lists the Mac launcher accepts, the publishers only publish
a clean, checked build through a draft that is downloaded back first, and the texts keep Windows and Mac apart in wording only.

Nothing here uses the network: GitHub is an in-memory stand-in.
"""
from __future__ import annotations

import contextlib
import hashlib
import io
import json
from pathlib import Path
import re
import shutil
import sys
import tempfile
import unittest
from unittest import mock
import zipfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))

import mac_release  # noqa: E402
import publish_mac_launcher  # noqa: E402
import publish_unity_mac  # noqa: E402
import write_mac_launcher_manifest  # noqa: E402
import write_mac_preview_manifest  # noqa: E402

CORE = (ROOT / 'launcher-mac/Assets/Launcher/MacLauncherCore.cs').read_text(encoding='utf-8')
WINDOWS = (ROOT / 'launcher/BlueMapLauncher.cs').read_text(encoding='utf-8')
PREFIX = mac_release.PREFIX
VERSION = mac_release.source_launcher_version()
SOURCE = 'ab' * 20


def plist(identifier: str, version: str, program: str) -> bytes:
    return ('<?xml version="1.0" encoding="UTF-8"?>\n<plist version="1.0"><dict>\n'
            f'<key>CFBundleExecutable</key>\n<string>{program}</string>\n'
            f'<key>CFBundleIdentifier</key>\n<string>{identifier}</string>\n'
            f'<key>CFBundleShortVersionString</key>\n<string>{version}</string>\n</dict></plist>\n').encode('utf-8')


def write_zip(path: Path, entries: dict[str, tuple[bytes, int]]) -> None:
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as archive:
        for name, (data, mode) in entries.items():
            info = zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            info.create_system, info.external_attr = 3, mode << 16
            archive.writestr(info, data)


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def make_game_build(folder: Path, clean: bool = True, source: str = SOURCE) -> Path:
    identity = {'schemaVersion': 1, 'phase': 79, 'previewVersion': '0.75.0-phase79', 'sourceCommit': source,
                'inputFingerprint': 'cd' * 32, 'editorVersion': '6000.3.26f1', 'editorRevision': 'de8167e7440c', 'target': 'StandaloneOSX'}
    name = mac_release.game_package_name(identity)
    top = 'BlueMapQuest/BlueMapQuest.app/Contents/'
    write_zip(folder / name, {top + 'Info.plist': (plist('nl.bluemap.quest', '0.75.0-phase79', 'BlueMapQuest'), 0o100644),
                              top + 'MacOS/BlueMapQuest': (b'\xca\xfe\xba\xbe' + b'\0' * 60, 0o100755),
                              top + 'Resources/data.unity3d': (b'data' * 100, 0o100644)})
    receipt = {'schemaVersion': 1, 'kind': 'bluemap.mac-build', 'phase': 79, 'previewVersion': '0.75.0-phase79', 'success': True,
               'identity': identity, 'sourceCommit': source, 'sourceTreeClean': clean,
               'uncommittedInputs': [] if clean else ['tools/build_unity_mac.py'], 'target': 'StandaloneOSX',
               'scriptingBackend': 'Mono', 'graphicsApi': 'Metal', 'archs': ['arm64', 'x86_64'],
               'signature': {'mode': 'ad-hoc', 'signed': True, 'verified': True},
               'zip': {'file': name, 'sha256': sha(folder / name), 'bytes': (folder / name).stat().st_size},
               'gameStarted': False, 'rawLogsPublished': False}
    (folder / 'receipt.json').write_text(json.dumps(receipt, indent=2) + '\n', encoding='utf-8')
    (folder / 'SHA256SUMS.txt').write_text(f'{receipt["zip"]["sha256"]}  {name}\n{sha(folder / "receipt.json")}  receipt.json\n',
                                           encoding='utf-8')
    return folder / name


def make_launcher_zip(folder: Path, version: str = VERSION, identifier: str = 'nl.bluemap.launcher', clean: bool = True,
                      source: str = 'ef' * 20) -> Path:
    """A launcher zip with the receipt tools/build_mac_launcher.py --unity writes next to it."""
    path = folder / 'BlueMapLauncher-Mac.zip'
    top = 'BlueMapLauncher.app/Contents/'
    write_zip(path, {top + 'Info.plist': (plist(identifier, version, 'BlueMapLauncher'), 0o100644),
                     top + 'MacOS/BlueMapLauncher': (b'\xca\xfe\xba\xbe' + b'\0' * 60, 0o100755)})
    receipt = {'schemaVersion': 1, 'kind': 'bluemap.mac-launcher-build', 'success': True, 'launcherVersion': version,
               'sourceCommit': source, 'sourceTreeClean': clean, 'uncommittedInputs': [] if clean else ['launcher-mac/Assets/Launcher/MacLauncherCore.cs'],
               'zip': {'file': path.name, 'sha256': sha(path), 'bytes': path.stat().st_size}}
    (folder / 'receipt.json').write_text(json.dumps(receipt, indent=2) + '\n', encoding='utf-8')
    return path


class FakeGitHub:
    """Just enough of the GitHub release API, in memory."""

    def __init__(self, branch_has_commit: bool = True):
        self.releases: list[dict] = []
        self.tags: dict[str, str] = {}
        self.blobs: dict[int, bytes] = {}
        self.latest: int | None = None
        self.next_id = 100
        self.branch_has_commit = branch_has_commit
        self.corrupt_download = False
        self.calls: list[tuple[str, str]] = []

    def _id(self) -> int:
        self.next_id += 1
        return self.next_id

    def add_release(self, tag: str, commit: str, assets: dict[str, bytes], draft=False, prerelease=False, name='', body='') -> dict:
        release = {'id': self._id(), 'tag_name': tag, 'target_commitish': commit, 'name': name, 'body': body, 'draft': draft,
                   'prerelease': prerelease, 'html_url': 'https://github.com/' + mac_release.REPO + '/releases/tag/' + tag,
                   'upload_url': mac_release.UPLOADS + 'releases/0/assets{?name,label}', 'assets': []}
        release['upload_url'] = mac_release.UPLOADS + 'releases/' + str(release['id']) + '/assets{?name,label}'
        self.releases.append(release)
        if not draft:
            self.tags[tag] = commit
        for asset_name, data in assets.items():
            self._store(release, asset_name, data)
        return release

    def _store(self, release: dict, name: str, data: bytes) -> dict:
        asset = {'id': self._id(), 'name': name, 'size': len(data), 'digest': 'sha256:' + hashlib.sha256(data).hexdigest(),
                 'browser_download_url': PREFIX + release['tag_name'] + '/' + name}
        self.blobs[asset['id']] = data
        release['assets'].append(asset)
        return asset

    def _release(self, release_id: int) -> dict:
        return next(r for r in self.releases if r['id'] == release_id)

    def call(self, method, endpoint, body=None, content_type='application/json'):
        self.calls.append((method, endpoint))
        if method == 'GET' and endpoint.startswith('/git/ref/tags/'):
            tag = endpoint.split('/git/ref/tags/')[1]
            return {'object': {'type': 'commit', 'sha': self.tags[tag]}} if tag in self.tags else None
        if method == 'GET' and endpoint.startswith('/compare/'):
            return {'status': 'ahead' if self.branch_has_commit else 'diverged'}
        if method == 'GET' and endpoint.startswith('/releases/tags/'):
            tag = endpoint.split('/releases/tags/')[1]
            found = [r for r in self.releases if r['tag_name'] == tag and not r['draft']]
            return dict(found[0]) if found else None
        if method == 'GET' and endpoint.startswith('/releases?'):
            return [dict(r) for r in self.releases] if 'page=1' in endpoint else []
        if method == 'GET' and endpoint == '/releases/latest':
            return dict(self._release(self.latest)) if self.latest else None
        if method == 'GET' and re.fullmatch(r'/releases/[0-9]+/assets\?per_page=100', endpoint):
            return [dict(a) for a in self._release(int(endpoint.split('/')[2]))['assets']]
        if method == 'POST' and endpoint == '/releases':
            assert body['draft'] is True and body['make_latest'] == 'false'
            return dict(self.add_release(body['tag_name'], body['target_commitish'], {}, draft=True, prerelease=body['prerelease'],
                                         name=body['name'], body=body['body']))
        if method == 'PATCH' and endpoint.startswith('/releases/'):
            release = self._release(int(endpoint.split('/')[2]))
            assert body['make_latest'] == 'false'
            release['draft'], release['prerelease'] = body['draft'], body['prerelease']
            if not release['draft']:
                self.tags[release['tag_name']] = release['target_commitish']
            return dict(release)
        if method == 'DELETE' and endpoint.startswith('/releases/assets/'):
            asset_id = int(endpoint.split('/')[-1])
            for release in self.releases:
                release['assets'] = [a for a in release['assets'] if a['id'] != asset_id]
            return {}
        raise AssertionError('unexpected call ' + method + ' ' + endpoint)

    def upload(self, release, name, path):
        self.calls.append(('UPLOAD', name))
        return dict(self._store(self._release(release['id']), name, Path(path).read_bytes()))

    def download_asset(self, asset_id):
        data = self.blobs[asset_id] + (b'x' if self.corrupt_download else b'')
        return hashlib.sha256(data).hexdigest(), len(data)

    def public(self, url, agent):
        assert url == mac_release.LATEST_PREFIX + 'BlueMapLauncher-Mac.zip'
        asset = next(a for a in self._release(self.latest)['assets'] if a['name'] == 'BlueMapLauncher-Mac.zip')
        return self.download_asset(asset['id'])


def quiet(*_):
    pass


class ManifestRuleTests(unittest.TestCase):
    """The Python checks are the Mac launcher's checks (MacLauncherCore.cs)."""

    def good(self, **changes):
        manifest = {'schemaVersion': 1, 'previewVersion': '0.75.0-phase79', 'releaseTag': 'unity-phase79-mac-preview-abababab',
                    'packageName': 'BlueMapUnityPreview-phase-79-abababab-macOS-universal.zip', 'packageSha256': 'a' * 64,
                    'packageBytes': 1000}
        manifest['packageUrl'] = PREFIX + manifest['releaseTag'] + '/' + manifest['packageName']
        manifest.update(changes)
        return manifest

    def test_the_limits_are_the_launchers_limits(self) -> None:
        self.assertIn('GamePackageSuffix = "' + mac_release.GAME_SUFFIX + '"', CORE)
        self.assertIn('MaximumLauncherBytes = 300L * 1024 * 1024', CORE)
        self.assertIn('MaximumPackageBytes = 600L * 1024 * 1024', CORE)
        self.assertIn('LauncherPackageName = "' + mac_release.LAUNCHER_NAME + '"', CORE)
        self.assertIn('LauncherReleasePrefix = "' + mac_release.LAUNCHER_RELEASE_PREFIX + '"', CORE)
        self.assertIn('DownloadPrefix = "' + PREFIX + '"', CORE)
        self.assertIn('BundleId = "' + mac_release.LAUNCHER_BUNDLE_ID + '"', CORE)

    def test_a_good_mac_list_is_accepted(self) -> None:
        self.assertEqual(mac_release.mac_manifest_problems(self.good()), [])

    def test_bad_mac_lists_are_refused(self) -> None:
        windows_zip = 'BlueMapUnityPreview-phase-79-992125a7-Windows-x64.zip'
        bad = [self.good(schemaVersion=True), self.good(schemaVersion=2), self.good(packageBytes=True), self.good(packageBytes=0),
               self.good(packageBytes=600 * 1024 * 1024 + 1), self.good(packageSha256='A' * 64), self.good(previewVersion='.hidden'),
               self.good(packageName=windows_zip, packageUrl=PREFIX + 'unity-phase79-mac-preview-abababab/' + windows_zip),
               self.good(packageUrl=PREFIX + '%2e%2e/BlueMapUnityPreview-phase-79-abababab-macOS-universal.zip'),
               self.good(packageUrl='https://github.com/other/repo/releases/download/x/BlueMapUnityPreview-phase-79-abababab-macOS-universal.zip'),
               self.good(releaseTag='unity-phase79-preview-abababab'),
               self.good(releaseTag='launcher-mac-v1.0.0', packageUrl=PREFIX + 'launcher-mac-v1.0.0/BlueMapUnityPreview-phase-79-abababab-macOS-universal.zip'),
               'not a dict']
        for manifest in bad:
            self.assertTrue(mac_release.mac_manifest_problems(manifest), manifest)

    def test_the_launcher_list_names_only_its_own_release(self) -> None:
        good = {'schemaVersion': 1, 'launcherVersion': VERSION, 'packageName': 'BlueMapLauncher-Mac.zip',
                'packageUrl': PREFIX + 'launcher-mac-v' + VERSION + '/BlueMapLauncher-Mac.zip', 'packageSha256': 'b' * 64, 'packageBytes': 5}
        self.assertEqual(mac_release.launcher_manifest_problems(good, VERSION), [])
        for change in ({'packageUrl': PREFIX + 'launcher-v2.0.0/BlueMapLauncher-Mac.zip'}, {'packageName': 'BlueMapLauncher.exe'},
                       {'launcherVersion': '9.9.9'}, {'packageBytes': 300 * 1024 * 1024 + 1}, {'extra': 1}, {'schemaVersion': '1'}):
            self.assertTrue(mac_release.launcher_manifest_problems({**good, **change}, VERSION), change)

    def test_the_names_follow_the_build(self) -> None:
        identity = {'phase': 79, 'sourceCommit': SOURCE, 'previewVersion': '0.75.0-phase79'}
        self.assertEqual(mac_release.game_tag(identity), 'unity-phase79-mac-preview-abababab')
        self.assertEqual(mac_release.game_package_name(identity), 'BlueMapUnityPreview-phase-79-abababab-macOS-universal.zip')
        self.assertEqual(mac_release.game_title('0.75.0-phase79'), 'Unity 0.75 — Mac-versie (Apple Silicon en Intel)')
        # The Windows tag never matches the Mac tag, so neither release can be mistaken for the other.
        self.assertNotEqual(mac_release.game_tag(identity), 'unity-phase79-preview-abababab')


class GameReleaseTests(unittest.TestCase):
    def setUp(self) -> None:
        self.folder = Path(tempfile.mkdtemp(prefix='bluemap-mac-release-test-'))
        self.addCleanup(shutil.rmtree, self.folder, True)

    def test_a_clean_build_is_ready_and_the_dry_run_calls_nothing(self) -> None:
        make_game_build(self.folder)
        plan = publish_unity_mac.check_build(self.folder)
        self.assertEqual(plan['blockers'], [])
        self.assertEqual(plan['tag'], 'unity-phase79-mac-preview-abababab')
        self.assertEqual(set(plan['files']), {'BlueMapUnityPreview-phase-79-abababab-macOS-universal.zip', 'SHA256SUMS.txt', 'receipt.json'})
        for word in (SOURCE, 'rechtsklik > Open', 'nog niet getest op een echte Mac', 'Open toch', 'BlueMapLauncher-Mac.zip'):
            self.assertIn(word, plan['body'])
        with mock.patch.object(sys, 'argv', ['publish_unity_mac.py', '--build', str(self.folder)]), \
                mock.patch.object(publish_unity_mac, 'GitHub', side_effect=AssertionError('no network in a dry run')), \
                contextlib.redirect_stdout(io.StringIO()) as out:
            self.assertEqual(publish_unity_mac.main(), 0)
        self.assertIn('dry run, no API called', out.getvalue())

    def test_a_build_with_uncommitted_files_is_never_published(self) -> None:
        make_game_build(self.folder, clean=False)
        plan = publish_unity_mac.check_build(self.folder)
        self.assertTrue(plan['blockers'])
        with mock.patch.object(sys, 'argv', ['publish_unity_mac.py', '--build', str(self.folder)]), contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(publish_unity_mac.main(), 2)
        with self.assertRaises(mac_release.ReleaseError):
            publish_unity_mac.publish(plan, FakeGitHub(), self.folder / 'report.json', quiet)

    def test_a_changed_zip_or_checksum_file_is_refused(self) -> None:
        package = make_game_build(self.folder)
        (self.folder / 'SHA256SUMS.txt').write_text('0' * 64 + '  ' + package.name + '\n', encoding='utf-8')
        with self.assertRaises(mac_release.ReleaseError):
            publish_unity_mac.check_build(self.folder)
        package = make_game_build(self.folder)
        with package.open('ab') as stream:
            stream.write(b'!')
        with self.assertRaises(mac_release.ReleaseError):
            publish_unity_mac.check_build(self.folder)

    def test_a_zip_without_a_runnable_program_is_refused(self) -> None:
        package = make_game_build(self.folder)
        top = 'BlueMapQuest/BlueMapQuest.app/Contents/'
        write_zip(package, {top + 'Info.plist': (plist('nl.bluemap.quest', '0.75.0-phase79', 'BlueMapQuest'), 0o100644),
                            top + 'MacOS/BlueMapQuest': (b'\xca\xfe\xba\xbe', 0o100644)})
        with self.assertRaises(mac_release.ReleaseError):
            mac_release.check_app_zip(package, 'BlueMapQuest/BlueMapQuest.app/', top + 'MacOS/BlueMapQuest')

    def test_links_and_odd_files_in_the_zip_are_checked(self) -> None:
        package = make_game_build(self.folder)
        top = 'BlueMapQuest/BlueMapQuest.app/Contents/'
        base = {top + 'Info.plist': (plist('nl.bluemap.quest', '0.75.0-phase79', 'BlueMapQuest'), 0o100644),
                top + 'MacOS/BlueMapQuest': (b'\xca\xfe\xba\xbe', 0o100755)}
        program = top + 'MacOS/BlueMapQuest'
        for extra in ({top + 'p1': (b'.', 0o120777), top + 'p1/p2': (b'.', 0o120777), top + 'p1/p2/x/y/q': (b'../../../..', 0o120777)},
                      {top + 'up': (b'..', 0o120777)}, {top + 'out': (b'../../../../x', 0o120777)}, {top + 'abs': (b'/etc', 0o120777)},
                      {top + 'a/b/c/L2': (b'../../../q', 0o120777), top + 'a/b/c/L1': (b'L2/../../../../../../x', 0o120777)},
                      {top + 'fifo': (b'', 0o010644)}, {top + 'dev': (b'', 0o020644)}):
            write_zip(package, {**base, **extra})
            with self.assertRaises(mac_release.ReleaseError, msg=str(extra)):
                mac_release.check_app_zip(package, 'BlueMapQuest/BlueMapQuest.app/', program)
        framework = top + 'Frameworks/F.framework/'
        write_zip(package, {**base, framework + 'Versions/A/F': (b'lib', 0o100755), framework + 'Versions/Current': (b'A', 0o120777),
                            framework + 'F': (b'Versions/Current/F', 0o120777)})
        mac_release.check_app_zip(package, 'BlueMapQuest/BlueMapQuest.app/', program)

    def test_publishing_goes_through_a_draft_and_downloads_everything_back(self) -> None:
        make_game_build(self.folder)
        plan = publish_unity_mac.check_build(self.folder)
        api = FakeGitHub()
        result = publish_unity_mac.publish(plan, api, self.folder / 'report.json', quiet)
        release = api.releases[0]
        self.assertTrue(release['prerelease'] and not release['draft'])
        self.assertEqual(release['name'], 'Unity 0.75 — Mac-versie (Apple Silicon en Intel)')
        self.assertEqual(api.tags[plan['tag']], SOURCE)
        self.assertEqual(len(result['assets']), 3)
        # Draft first, every upload before the release is made public.
        order = [call[0] for call in api.calls]
        self.assertLess(order.index('POST'), order.index('UPLOAD'))
        self.assertLess(max(i for i, c in enumerate(order) if c == 'UPLOAD'), order.index('PATCH'))
        self.assertTrue((self.folder / 'report.json').exists())
        # The report is evidence: never written over.
        with self.assertRaises(FileExistsError):
            publish_unity_mac.publish(plan, FakeGitHub(), self.folder / 'report.json', quiet)

    def test_a_bad_download_back_leaves_the_release_a_draft(self) -> None:
        make_game_build(self.folder)
        plan = publish_unity_mac.check_build(self.folder)
        api = FakeGitHub()
        api.corrupt_download = True
        with self.assertRaises(mac_release.ReleaseError):
            publish_unity_mac.publish(plan, api, self.folder / 'report.json', quiet)
        self.assertTrue(api.releases[0]['draft'])
        self.assertNotIn(plan['tag'], api.tags)

    def test_an_unpushed_commit_or_a_different_release_is_refused(self) -> None:
        make_game_build(self.folder)
        plan = publish_unity_mac.check_build(self.folder)
        with self.assertRaises(mac_release.ReleaseError):
            publish_unity_mac.publish(plan, FakeGitHub(branch_has_commit=False), self.folder / 'a.json', quiet)
        api = FakeGitHub()
        api.add_release(plan['tag'], SOURCE, {}, prerelease=True, name=plan['title'], body='other text')
        with self.assertRaises(mac_release.ReleaseError):
            publish_unity_mac.publish(plan, api, self.folder / 'b.json', quiet)

    def test_the_mac_list_is_written_from_the_published_release(self) -> None:
        make_game_build(self.folder)
        plan = publish_unity_mac.check_build(self.folder)
        result = publish_unity_mac.publish(plan, FakeGitHub(), self.folder / 'report.json', quiet)
        manifest = write_mac_preview_manifest.manifest_for(self.folder, result)
        self.assertEqual(mac_release.mac_manifest_problems(manifest), [])
        self.assertEqual(manifest['packageUrl'], PREFIX + plan['tag'] + '/' + plan['package']['file'])
        self.assertEqual(manifest['packageSha256'], plan['package']['sha256'])
        # The same tests the repository runs on migration/preview-mac.json pass for it.
        self.assertRegex(manifest['packageName'], r'^[A-Za-z0-9][A-Za-z0-9._-]{0,99}-macOS-universal\.zip$')
        self.assertEqual(manifest['packageUrl'], PREFIX + manifest['releaseTag'] + '/' + manifest['packageName'])
        broken = json.loads(json.dumps(result))
        broken['assets'][0]['sha256'] = '0' * 64
        with self.assertRaises(mac_release.ReleaseError):
            write_mac_preview_manifest.manifest_for(self.folder, broken)

    def test_the_mac_list_never_replaces_the_windows_list(self) -> None:
        make_game_build(self.folder)
        argv = ['write_mac_preview_manifest.py', '--build', str(self.folder), '--publication', str(self.folder / 'x.json'),
                '--output', str(ROOT / 'migration/preview.json')]
        before = (ROOT / 'migration/preview.json').read_bytes()
        with mock.patch.object(sys, 'argv', argv), contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(write_mac_preview_manifest.main(), 1)
        self.assertEqual((ROOT / 'migration/preview.json').read_bytes(), before)

    def test_the_downloads_page_gets_only_its_mac_row_changed(self) -> None:
        copy = self.folder / 'DOWNLOADS.md'
        shutil.copyfile(ROOT / 'migration/DOWNLOADS.md', copy)
        manifest = {'previewVersion': '0.76.0-phase80', 'sourceCommit': SOURCE,
                    'releaseUrl': 'https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase80-mac-preview-abababab'}
        write_mac_preview_manifest.update_downloads(copy, manifest)
        before = (ROOT / 'migration/DOWNLOADS.md').read_text(encoding='utf-8').split('\n')
        after = copy.read_text(encoding='utf-8').split('\n')
        changed = [(a, b) for a, b in zip(before, after) if a != b]
        self.assertEqual(len(before), len(after))
        self.assertEqual(len(changed), 1)
        self.assertTrue(changed[0][1].startswith('| De Mac-versie (nieuw) | [Unity 0.76 voor Mac — abababab](' + manifest['releaseUrl'] + ') | '))


class LauncherReleaseTests(unittest.TestCase):
    def setUp(self) -> None:
        self.folder = Path(tempfile.mkdtemp(prefix='bluemap-mac-launcher-release-test-'))
        self.addCleanup(shutil.rmtree, self.folder, True)

    def windows_latest(self, api: FakeGitHub, extra: dict | None = None) -> dict:
        release = api.add_release('launcher-v2.0.0', 'cd' * 20, {'BlueMapLauncher.exe': b'MZ' + b'\0' * 100, **(extra or {})},
                                  name='Launcher 2.0.0')
        api.latest = release['id']
        return release

    def test_the_launcher_list_comes_from_the_zip_and_this_source(self) -> None:
        zip_path = make_launcher_zip(self.folder)
        manifest = write_mac_launcher_manifest.manifest_for(zip_path, VERSION, VERSION)
        self.assertEqual(mac_release.launcher_manifest_problems(manifest, VERSION), [])
        self.assertEqual(manifest['packageSha256'], sha(zip_path))
        self.assertEqual(manifest['packageUrl'], PREFIX + 'launcher-mac-v' + VERSION + '/BlueMapLauncher-Mac.zip')
        stale = make_launcher_zip(self.folder, version='0.0.1')
        with self.assertRaises(mac_release.ReleaseError):
            write_mac_launcher_manifest.manifest_for(stale, VERSION, VERSION)
        with self.assertRaises(mac_release.ReleaseError):
            write_mac_launcher_manifest.manifest_for(make_launcher_zip(self.folder, identifier='nl.bluemap.quest'), VERSION, VERSION)

    def test_the_news_gets_the_mac_version_and_keeps_the_windows_one(self) -> None:
        copy = self.folder / 'news.json'
        shutil.copyfile(ROOT / 'migration/news.json', copy)
        write_mac_launcher_manifest.set_news_version(copy, VERSION)
        before = json.loads((ROOT / 'migration/news.json').read_bytes())
        after = json.loads(copy.read_bytes())
        self.assertEqual(after['macLauncherVersion'], VERSION)
        self.assertEqual({k: v for k, v in after.items() if k != 'macLauncherVersion'}, {k: v for k, v in before.items() if k != 'macLauncherVersion'})
        self.assertEqual(list(after)[:3], ['schemaVersion', 'launcherVersion', 'macLauncherVersion'])
        write_mac_launcher_manifest.set_news_version(copy, VERSION)
        self.assertEqual(json.loads(copy.read_bytes()), after)

    def test_the_windows_launcher_list_is_never_written(self) -> None:
        argv = ['write_mac_launcher_manifest.py', '--zip', str(make_launcher_zip(self.folder)), '--output', str(ROOT / 'migration/launcher.json')]
        before = (ROOT / 'migration/launcher.json').read_bytes()
        with mock.patch.object(sys, 'argv', argv), contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(write_mac_launcher_manifest.main(), 1)
        self.assertEqual((ROOT / 'migration/launcher.json').read_bytes(), before)

    def test_publishing_makes_its_own_prerelease_and_a_copy_on_latest(self) -> None:
        zip_path = make_launcher_zip(self.folder)
        api = FakeGitHub()
        latest = self.windows_latest(api)
        plan = publish_mac_launcher.plan_for(zip_path, 'ef' * 20)
        result = publish_mac_launcher.publish(plan, api, self.folder / 'report.json', False, False, api.public, quiet)
        own = next(r for r in api.releases if r['tag_name'] == 'launcher-mac-v' + VERSION)
        self.assertTrue(own['prerelease'] and not own['draft'])
        self.assertEqual([a['name'] for a in own['assets']], ['BlueMapLauncher-Mac.zip'])
        self.assertEqual(sorted(a['name'] for a in latest['assets']), ['BlueMapLauncher-Mac.zip', 'BlueMapLauncher.exe'])
        self.assertEqual(api.latest, latest['id'])  # Latest stays the Windows launcher release
        self.assertEqual(result['latestRelease'], {'tag': 'launcher-v2.0.0', 'state': 'added'})
        self.assertEqual(result['latestLinkVerified'], mac_release.LATEST_PREFIX + 'BlueMapLauncher-Mac.zip')

    def test_an_older_copy_on_latest_is_kept_unless_asked(self) -> None:
        zip_path = make_launcher_zip(self.folder)
        api = FakeGitHub()
        latest = self.windows_latest(api, {'BlueMapLauncher-Mac.zip': b'old launcher'})
        plan = publish_mac_launcher.plan_for(zip_path, 'ef' * 20)
        result = publish_mac_launcher.publish(plan, api, self.folder / 'a.json', False, False, api.public, quiet)
        self.assertEqual(result['latestRelease']['state'], 'older-copy-kept')
        self.assertIn(b'old launcher', [api.blobs[a['id']] for a in latest['assets']])
        result = publish_mac_launcher.publish(plan, api, self.folder / 'b.json', True, True, api.public, quiet)
        self.assertEqual(result['latestRelease']['state'], 'replaced')
        self.assertNotIn(b'old launcher', [api.blobs[a['id']] for a in latest['assets']])
        self.assertIn('BlueMapLauncher.exe', [a['name'] for a in latest['assets']])

    def test_only_a_clean_receipted_build_is_published(self) -> None:
        zip_path = make_launcher_zip(self.folder, clean=False)
        plan = publish_mac_launcher.plan_for(zip_path, None)
        self.assertTrue(plan['blockers'])
        self.assertEqual(plan['commit'], 'ef' * 20)
        api = FakeGitHub()
        self.windows_latest(api)
        with self.assertRaises(mac_release.ReleaseError):
            publish_mac_launcher.publish(plan, api, self.folder / 'r.json', False, False, api.public, quiet)
        self.assertEqual([r['tag_name'] for r in api.releases], ['launcher-v2.0.0'])  # nothing was made
        with mock.patch.object(sys, 'argv', ['publish_mac_launcher.py', '--zip', str(zip_path)]), contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(publish_mac_launcher.main(), 2)
        # The tag may only point at the commit the launcher was built from.
        zip_path = make_launcher_zip(self.folder)
        with self.assertRaises(mac_release.ReleaseError):
            publish_mac_launcher.plan_for(zip_path, 'cd' * 20)
        # A zip that is not the one in its receipt, or no receipt at all, is refused.
        with zip_path.open('ab') as stream:
            stream.write(b'!')
        with self.assertRaises(mac_release.ReleaseError):
            publish_mac_launcher.plan_for(zip_path, None)
        zip_path = make_launcher_zip(self.folder)
        (self.folder / 'receipt.json').unlink()
        with self.assertRaises(mac_release.ReleaseError):
            publish_mac_launcher.plan_for(zip_path, None)

    def test_a_changed_zip_never_removes_the_older_copy(self) -> None:
        zip_path = make_launcher_zip(self.folder)
        api = FakeGitHub()
        latest = self.windows_latest(api, {'BlueMapLauncher-Mac.zip': b'old launcher'})
        plan = publish_mac_launcher.plan_for(zip_path, 'ef' * 20)
        publish_mac_launcher.publish(plan, api, self.folder / 'a.json', False, False, api.public, quiet)
        with zip_path.open('ab') as stream:
            stream.write(b'!')
        with self.assertRaises(mac_release.ReleaseError):
            publish_mac_launcher.publish(plan, api, self.folder / 'b.json', True, True, api.public, quiet)
        self.assertIn(b'old launcher', [api.blobs[a['id']] for a in latest['assets']])

    def test_a_failed_copy_after_removing_the_old_one_says_how_to_recover(self) -> None:
        zip_path = make_launcher_zip(self.folder)
        api = FakeGitHub()
        self.windows_latest(api, {'BlueMapLauncher-Mac.zip': b'old launcher'})
        plan = publish_mac_launcher.plan_for(zip_path, 'ef' * 20)
        publish_mac_launcher.publish(plan, api, self.folder / 'a.json', False, False, api.public, quiet)
        api.corrupt_download = True
        lines = []
        with self.assertRaises(mac_release.ReleaseError):
            publish_mac_launcher.publish(plan, api, self.folder / 'b.json', True, True, api.public, lines.append)
        self.assertTrue(any(line.startswith('RECOVER:') and '--attach-only --publish' in line for line in lines), lines)

    def test_latest_must_be_a_windows_launcher_release(self) -> None:
        zip_path = make_launcher_zip(self.folder)
        api = FakeGitHub()
        game = api.add_release('unity-phase79-preview-992125a7', 'cd' * 20, {'x.zip': b'1'})
        api.latest = game['id']
        plan = publish_mac_launcher.plan_for(zip_path, 'ef' * 20)
        with self.assertRaises(mac_release.ReleaseError):
            publish_mac_launcher.publish(plan, api, self.folder / 'r.json', False, False, api.public, quiet)
        self.assertEqual([a['name'] for a in game['assets']], ['x.zip'])
        self.assertEqual([r['tag_name'] for r in api.releases], ['unity-phase79-preview-992125a7'])  # nothing was made

    def test_attach_only_needs_the_published_mac_release(self) -> None:
        zip_path = make_launcher_zip(self.folder)
        api = FakeGitHub()
        self.windows_latest(api)
        plan = publish_mac_launcher.plan_for(zip_path, 'ef' * 20)
        with self.assertRaises(mac_release.ReleaseError):
            publish_mac_launcher.publish(plan, api, self.folder / 'r.json', True, False, api.public, quiet)

    def test_the_dry_run_calls_nothing(self) -> None:
        argv = ['publish_mac_launcher.py', '--zip', str(make_launcher_zip(self.folder)), '--commit', 'ef' * 20]
        with mock.patch.object(sys, 'argv', argv), \
                mock.patch.object(publish_mac_launcher, 'GitHub', side_effect=AssertionError('no network in a dry run')), \
                contextlib.redirect_stdout(io.StringIO()) as out:
            self.assertEqual(publish_mac_launcher.main(), 0)
        self.assertIn('dry run, no API called', out.getvalue())


class TextTests(unittest.TestCase):
    """Windows and Mac are separated in the wording only; the Windows release texts keep their anchors."""

    def test_the_front_page_has_one_line_per_launcher(self) -> None:
        readme = (ROOT / 'README.md').read_text(encoding='utf-8')
        self.assertEqual(readme.count('**[Download de launcher voor Windows](' + mac_release.LATEST_PREFIX + 'BlueMapLauncher.exe)**'), 1)
        mac = [line for line in readme.split('\n') if line.startswith('**[Download de launcher voor Mac](' + mac_release.LATEST_PREFIX + 'BlueMapLauncher-Mac.zip)**')]
        self.assertEqual(len(mac), 1)
        self.assertIn('rechtsklik > Open', mac[0])
        self.assertIn('launcher-mac/LEESMIJ.md', mac[0])
        # finalize_docs.py swaps the current Windows release address in place, so it must appear exactly once.
        windows_url = json.loads((ROOT / 'migration/preview.json').read_bytes())['releaseUrl']
        self.assertEqual(readme.count(windows_url), 1)

    def test_the_downloads_page_has_a_windows_and_a_mac_row(self) -> None:
        downloads = (ROOT / 'migration/DOWNLOADS.md').read_text(encoding='utf-8')
        self.assertEqual(downloads.count('| De launcher voor Windows (aanbevolen) | [BlueMapLauncher.exe]'), 1)
        self.assertEqual(downloads.count('| De launcher voor Mac (nieuw) | [BlueMapLauncher-Mac.zip]'), 1)
        self.assertEqual(downloads.count(write_mac_preview_manifest.DOWNLOADS_ROW), 1)
        self.assertIn('nog niet getest op een echte Mac', downloads)
        # The release script finds the current Windows row by this start and keeps it first among the versions.
        self.assertEqual(downloads.count('| De actuele technische Unity-preview |'), 1)
        windows_url = json.loads((ROOT / 'migration/preview.json').read_bytes())['releaseUrl']
        row = downloads[downloads.index('| De actuele technische Unity-preview |'):].split('\n', 1)[0]
        self.assertIn(windows_url, row)
        self.assertLess(downloads.index(write_mac_preview_manifest.DOWNLOADS_ROW), downloads.index('| De actuele technische Unity-preview |'))

    def test_the_player_guides(self) -> None:
        windows = (ROOT / 'launcher/LEESMIJ.md').read_text(encoding='utf-8')
        self.assertIn('## Op een Mac', windows)
        self.assertIn('../launcher-mac/LEESMIJ.md', windows)
        mac = (ROOT / 'launcher-mac/LEESMIJ.md').read_text(encoding='utf-8')
        for words in ('releases/latest/download/BlueMapLauncher-Mac.zip', 'rechtsklik > Open', 'Open toch', 'map **Apps**',
                      "**Programma's**", '~/Library/Application Support/BlueMapQuest', '~/Library/Application Support/BlueMapQuestUnity',
                      'Opslag en import', 'nog niet getest op een echte Mac', '../launcher/LEESMIJ.md'):
            self.assertIn(words, mac)
        self.assertTrue((ROOT / 'launcher-mac/RELEASE-MAC.md').is_file())

    def test_the_shared_news_stays_readable_for_the_windows_launcher(self) -> None:
        news = json.loads((ROOT / 'migration/news.json').read_bytes())
        self.assertEqual(news['schemaVersion'], 1)
        # The Windows launcher reads only these keys; anything else, like macLauncherVersion, it ignores.
        self.assertIn('data.TryGetValue("launcherVersion", out value)', WINDOWS)
        self.assertNotIn('macLauncherVersion', WINDOWS)
        self.assertTrue(set(news) <= {'schemaVersion', 'launcherVersion', 'macLauncherVersion', 'working', 'updates'})
        self.assertEqual(news['launcherVersion'], json.loads((ROOT / 'migration/launcher.json').read_bytes())['launcherVersion'])


if __name__ == '__main__':
    unittest.main()
