#!/usr/bin/env python3
"""Build BlueMapLauncher.exe with the C# compiler that ships with Windows and prove its update rules on fake packages.

Nothing is downloaded and no real installation is touched: every test runs in its own new folder with a manifest and
packages made on the spot. The game is never started (--no-start).
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'launcher/BlueMapLauncher.cs'
BANNER = ROOT / 'launcher/banner.png'
FRAMEWORK = Path('C:/Windows/Microsoft.NET/Framework64/v4.0.30319')
REFERENCES = ('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.IO.Compression.dll',
              'System.IO.Compression.FileSystem.dll', 'System.Web.Extensions.dll')
PREFIX = 'https://github.com/sjorswakka-sketch/bluemap/releases/download/'


class LauncherBuildError(RuntimeError):
    pass


def require(condition, message):
    if not condition:
        raise LauncherBuildError(message)


def build(output: Path) -> Path:
    compiler = FRAMEWORK / 'csc.exe'
    require(compiler.is_file(), 'The Windows C# compiler is missing')
    output.mkdir(parents=True, exist_ok=True)
    exe = output / 'BlueMapLauncher.exe'
    command = [str(compiler), '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/warnaserror+', '/out:' + str(exe),
               '/resource:' + str(BANNER) + ',banner.png']
    command += ['/reference:' + str(FRAMEWORK / name) for name in REFERENCES] + [str(SOURCE)]
    run = subprocess.run(command, capture_output=True, text=True, encoding='utf-8', errors='replace')
    require(run.returncode == 0 and exe.is_file(), 'Launcher does not compile: ' + (run.stdout + run.stderr)[-3000:])
    return exe


def package(folder: Path, name: str, files: dict[str, bytes]) -> Path:
    path = folder / name
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as archive:
        for member, data in files.items():
            archive.writestr(member, data)
    return path


def manifest(folder: Path, version: str, zip_path: Path, **changes) -> Path:
    data = {'schemaVersion': 1, 'previewVersion': version, 'packageName': zip_path.name, 'packageUrl': str(zip_path),
            'packageSha256': hashlib.sha256(zip_path.read_bytes()).hexdigest(), 'packageBytes': zip_path.stat().st_size}
    data.update(changes)
    path = folder / ('manifest-' + str(len(list(folder.glob('manifest-*')))) + '.json')
    path.write_text(json.dumps(data), encoding='utf-8')
    return path


def launch(exe: Path, *arguments: str) -> tuple[int, str]:
    run = subprocess.run([str(exe), '--headless', '--no-start', '--english', *arguments], capture_output=True, text=True,
                         encoding='utf-8', errors='replace', timeout=120)
    return run.returncode, run.stdout + run.stderr


def selftest(exe: Path) -> int:
    checks = 0
    with tempfile.TemporaryDirectory(prefix='bluemap-launcher-test-') as temp:
        work = Path(temp)
        root = work / 'install'
        game = {'BlueMapPreview/BlueMapQuest.exe': b'not a real program', 'BlueMapPreview/BlueMapQuest_Data/level0': b'data'}
        v1 = package(work, 'BlueMap-v1.zip', game)
        v2 = package(work, 'BlueMap-v2.zip', {**game, 'BlueMapPreview/new.txt': b'two'})
        v3 = package(work, 'BlueMap-v3.zip', {**game, 'BlueMapPreview/new.txt': b'three'})

        def run(manifest_path, expect, *needles):
            nonlocal checks
            code, text = launch(exe, '--root', str(root), '--manifest-file', str(manifest_path))
            require(code == expect and all(needle in text for needle in needles), 'Launcher test failed: ' + str(needles) + '\n' + text)
            checks += 1
            return text

        run(manifest(work, '1.0.0-test', v1), 0, 'installed=1.0.0-test', 'BlueMapQuest.exe')
        require((root / 'current.txt').read_text().strip() == '1.0.0-test', 'Current version was not recorded')
        run(manifest(work, '1.0.0-test', v1), 0, 'up to date')
        run(manifest(work, '2.0.0-test', v2), 0, 'installed=2.0.0-test')
        require((root / 'versions/1.0.0-test').is_dir() and (root / 'versions/2.0.0-test/new.txt').read_bytes() == b'two', 'Previous version must be kept')
        run(manifest(work, '3.0.0-test', v3), 0, 'installed=3.0.0-test')
        require(not (root / 'versions/1.0.0-test').exists() and (root / 'versions/2.0.0-test').is_dir(), 'Only the previous version is kept')
        # A package that does not match its checksum is thrown away and the installed version stays.
        run(manifest(work, '4.0.0-test', v1, packageSha256='0' * 64), 1, 'checksum', 'installed=3.0.0-test')
        require(not (root / 'versions/4.0.0-test').exists() and not (root / 'download.part').exists(), 'A refused download left files behind')
        run(manifest(work, '4.0.0-test', v1, packageBytes=5), 1, 'installed=3.0.0-test')
        # A package that tries to write outside its own folder is refused.
        evil = package(work, 'BlueMap-evil.zip', {'../../escaped.txt': b'no', 'BlueMapPreview/BlueMapQuest.exe': b'x'})
        run(manifest(work, '5.0.0-test', evil), 1, 'unsafe path', 'installed=3.0.0-test')
        require(not (work / 'escaped.txt').exists() and not (root.parent / 'escaped.txt').exists(), 'A file escaped the version folder')
        empty = package(work, 'BlueMap-empty.zip', {'readme.txt': b'no game here'})
        run(manifest(work, '6.0.0-test', empty), 1, 'does not hold the game', 'installed=3.0.0-test')
        # Anything but the game's own downloads is refused before a byte is fetched.
        run(manifest(work, '7.0.0-test', v1, packageUrl='https://example.com/BlueMap-v1.zip'), 1, 'does not point at the BlueMap Quest downloads')
        run(manifest(work, '7.0.0-test', v1, packageUrl=PREFIX + 'x/other.zip'), 1, 'does not point at the BlueMap Quest downloads')
        run(manifest(work, '../7', v1), 1, 'invalid name')
        run(manifest(work, '7.0.0-test', v1, schemaVersion=2), 1, 'newer launcher')
        broken = work / 'broken.json'
        broken.write_text('{not json', encoding='utf-8')
        run(broken, 1, 'unreadable')
        # A manifest from disk may never touch a real installation.
        code, text = launch(exe, '--manifest-file', str(manifest(work, '8.0.0-test', v1)))
        require(code == 2, 'A test manifest was accepted without its own root')
        checks += 1
        require((root / 'current.txt').read_text().strip() == '3.0.0-test', 'The installed version changed during refusals')
        # The player may put the game on another drive: it gets a folder of its own there and the choice is remembered.
        home, other = work / 'home', work / 'other drive'
        other.mkdir()

        def choose(manifest_path, expect, extra, *needles):
            nonlocal checks
            code, text = launch(exe, '--root', str(home), '--manifest-file', str(manifest_path), *extra)
            require(code == expect and all(needle in text for needle in needles), 'Launcher folder test failed: ' + str(needles) + '\n' + text)
            checks += 1

        place = other / 'BlueMapQuest'
        choose(manifest(work, '1.0.0-test', v1), 0, ('--choose', str(other)), 'folder=' + str(place), 'installed=1.0.0-test')
        require((place / 'versions/1.0.0-test').is_dir() and (place / 'current.txt').is_file() and not (home / 'versions').exists(), 'The game did not land in the chosen folder')
        require((home / 'location.txt').read_text(encoding='utf-8').strip() == str(place) and (home / 'launcher.log').is_file(), 'The chosen folder was not remembered')
        choose(manifest(work, '2.0.0-test', v2), 0, (), 'folder=' + str(place), 'installed=2.0.0-test')
        # A folder that already holds something else is refused, because updates clean up inside it.
        taken = work / 'taken'
        (taken / 'BlueMapQuest/versions/my-own-files').mkdir(parents=True)
        choose(manifest(work, '3.0.0-test', v3), 1, ('--choose', str(taken)), 'other files', 'installed=2.0.0-test')
        require((taken / 'BlueMapQuest/versions/my-own-files').is_dir() and (home / 'location.txt').read_text(encoding='utf-8').strip() == str(place), 'A refused folder was touched')
        choose(manifest(work, '3.0.0-test', v3), 1, ('--choose', 'not-a-full-path'), 'not a valid folder')
        # News is text for the window only: it is cut to size, and bad news never stops the game from being installed.
        fresh = work / 'news-root'

        def tell(data, *needles, absent=()):
            nonlocal checks
            path = work / ('news-' + str(checks) + '.json')
            path.write_text(data if isinstance(data, str) else json.dumps(data), encoding='utf-8')
            code, text = launch(exe, '--root', str(fresh), '--manifest-file', str(manifest(work, '1.0.0-test', v1)), '--news-file', str(path))
            require(code == 0 and 'game=' in text and all(needle in text for needle in needles) and not any(word in text for word in absent),
                    'Launcher news test failed: ' + str(needles) + '\n' + text)
            checks += 1

        update = {'version': '0.1', 'date': '1 jan', 'text': {'nl': 'Nederlandse tekst', 'en': 'English text'}}
        tell({'schemaVersion': 1, 'launcherVersion': '1.0.0', 'working': {'nl': 'Bezig', 'en': 'Busy with the forest'}, 'updates': [update]},
             'news=1 outdated=False', 'WORKING ON NOW', 'Busy with the forest', 'LATEST UPDATES', '0.1  -  1 jan', 'English text', absent=('Nederlandse',))
        tell({'schemaVersion': 1, 'launcherVersion': '99.0.0', 'updates': [update] * 30}, 'news=8 outdated=True')
        tell({'schemaVersion': 1, 'launcherVersion': '../9', 'updates': [{'version': '0.2', 'text': {'nl': 'x' * 900 + 'TAIL'}}, 'junk', {'version': 5}]},
             'news=1 outdated=False', absent=('TAIL',))
        tell({'schemaVersion': 2, 'updates': [update]}, 'news=none')
        tell('{not json', 'news=none')
        code, text = launch(exe, '--news-file', str(work / 'news-0.json'))
        require(code == 2, 'A test news file was accepted without its own root')
        checks += 1
    print('LAUNCHER OK: built and', checks, 'update rules proven on fake packages; nothing downloaded, game never started')
    return checks


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--no-selftest', action='store_true')
    args = parser.parse_args()
    try:
        exe = build(args.output)
        if not args.no_selftest:
            selftest(exe)
        print('Launcher:', exe, exe.stat().st_size, 'bytes', hashlib.sha256(exe.read_bytes()).hexdigest())
    except (LauncherBuildError, OSError, subprocess.SubprocessError) as error:
        print('LAUNCHER FAILED:', error, file=sys.stderr)
        return 1
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
