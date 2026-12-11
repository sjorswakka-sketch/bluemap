#!/usr/bin/env python3
"""Prove the Mac launcher's rules on Windows, and (with --unity) build, sign and pack BlueMapLauncher.app.

(a) Always: compile launcher-mac/Assets/Launcher/MacLauncherCore.cs with a tiny console host (launcher-mac/TestHost) using the C#
    compiler that ships with Windows, and prove its update rules on fake packages in a temporary folder of its own: checksum and
    size, unsafe paths and links, exec bits, the version switch and clean-up, the news, the launcher self-update (the swap script is
    printed by the launcher and then run here under Git's sh with stand-ins for the Mac's open and ps), and that the test switches
    cannot touch a real installation. Nothing is downloaded, nothing Mac is run and the game is never started.
(b) --unity: build the Mac app with Unity in batch mode (refused while a Unity editor runs), sign it ad hoc with rcodesign, check it
    and zip it as BlueMapLauncher-Mac.zip with Unix modes (0755 for programs). Prints size and SHA256.
(c) --unity-windows-smoke: build a Windows copy of the same Unity project and run it headless on fake packages in a temporary root.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import stat
import struct
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / 'launcher-mac'
CORE = PROJECT / 'Assets/Launcher/MacLauncherCore.cs'
HOST = PROJECT / 'TestHost/MacLauncherTestHost.cs'
FRAMEWORK = Path('C:/Windows/Microsoft.NET/Framework64/v4.0.30319')
REFERENCES = ('System.dll', 'System.Core.dll', 'System.IO.Compression.dll')
PREFIX = 'https://github.com/sjorswakka-sketch/bluemap/releases/download/'
UNITY_PATHS = (Path('C:/Program Files/Unity/Hub/Editor/6000.3.26f1/Editor/Unity.exe'),)
RCODESIGN = ROOT.parent / 'unity-migration/tools/rcodesign/apple-codesign-0.29.0-x86_64-pc-windows-msvc/rcodesign.exe'
SH_PATHS = (Path('C:/Program Files/Git/bin/sh.exe'), Path('C:/Program Files/Git/usr/bin/sh.exe'))
BUNDLE_ID = 'nl.bluemap.launcher'
APP = 'BlueMapLauncher.app'
PACKAGE = 'BlueMapLauncher-Mac.zip'
GAME_SUFFIX = '-macOS-universal.zip'
# A folder name with everything /bin/sh treats specially that Windows still allows in a name.
TRICKY = "Bob's games $HOME `x` & ; (1)"
# Fixed entry times, as in the game zip (tools/build_unity_mac.py): the same app gives the same zip, byte for byte.
ZIP_TIME = (2026, 1, 1, 0, 0, 0)


class LauncherBuildError(RuntimeError):
    pass


def require(condition, message):
    if not condition:
        raise LauncherBuildError(message)


def source_version() -> str:
    found = re.search(r'LauncherVersion = "([0-9]+\.[0-9]+\.[0-9]+)"', CORE.read_text(encoding='utf-8'))
    require(found is not None, 'LauncherVersion is missing from MacLauncherCore.cs')
    return found.group(1)


def compile_host(output: Path) -> Path:
    compiler = FRAMEWORK / 'csc.exe'
    require(compiler.is_file(), 'The Windows C# compiler is missing')
    output.mkdir(parents=True, exist_ok=True)
    exe = output / 'MacLauncherTest.exe'
    command = [str(compiler), '/nologo', '/target:exe', '/platform:anycpu', '/optimize+', '/warnaserror+', '/codepage:65001', '/out:' + str(exe)]
    command += ['/reference:' + str(FRAMEWORK / name) for name in REFERENCES] + [str(CORE), str(HOST)]
    run = subprocess.run(command, capture_output=True, text=True, encoding='utf-8', errors='replace')
    require(run.returncode == 0 and exe.is_file(), 'The Mac launcher core does not compile: ' + (run.stdout + run.stderr)[-3000:])
    return exe


def unity_typecheck(output: Path) -> str:
    """Compile the Unity side (window, art, editor build script) with the C# compiler that ships inside Unity, against .NET Standard 2.1
    and Unity's module assemblies, as Unity would. This starts no Unity editor; it only proves the files compile together."""
    data = UNITY_PATHS[0].parent / 'Data'
    dotnet, compiler = data / 'NetCoreRuntime/dotnet.exe', data / 'DotNetSdkRoslyn/csc.dll'
    if not dotnet.is_file() or not compiler.is_file():
        return 'skipped (Unity 6000.3.26f1 compiler not found)'
    output.mkdir(parents=True, exist_ok=True)
    managed = data / 'Managed/UnityEngine'
    engine, editor = sorted(managed.glob('UnityEngine*.dll')), sorted(managed.glob('UnityEditor*.dll'))
    base = [str(dotnet), str(compiler), '-nologo', '-target:library', '-langversion:9', '-nostdlib', '-warnaserror+',
            '-r:' + str(data / 'NetStandard/ref/2.1.0/netstandard.dll')]
    runtime = output / 'BlueMapMacLauncher.Runtime.dll'
    sources = [str(PROJECT / 'Assets/Launcher' / name) for name in ('MacLauncherCore.cs', 'PixelArt.cs', 'LauncherWindow.cs')]
    run = subprocess.run(base + ['-r:' + str(p) for p in engine] + ['-out:' + str(runtime)] + sources, capture_output=True, text=True, encoding='utf-8', errors='replace')
    require(run.returncode == 0, 'The launcher window does not compile for Unity:\n' + (run.stdout + run.stderr)[-3000:])
    run = subprocess.run(base + ['-r:' + str(p) for p in engine + editor] + ['-r:' + str(runtime), '-out:' + str(output / 'BlueMapMacLauncher.Editor.dll'),
                                                                        str(PROJECT / 'Assets/Editor/BuildMacLauncher.cs')],
                         capture_output=True, text=True, encoding='utf-8', errors='replace')
    require(run.returncode == 0, 'The launcher build script does not compile for Unity:\n' + (run.stdout + run.stderr)[-3000:])
    return 'ok (runtime and editor scripts compile against .NET Standard 2.1 and Unity 6000.3.26f1)'


def find_sh() -> Path | None:
    for path in SH_PATHS:
        if path.is_file():
            return path
    found = shutil.which('sh')
    return Path(found) if found else None


# ---------------------------------------------------------------------------------------------------- fake packages

def package(folder: Path, name: str, files: dict) -> Path:
    """A zip as a Mac build makes it: every entry carries a Unix mode (value = bytes, or (bytes, mode))."""
    path = folder / name
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as archive:
        for member, value in files.items():
            data, mode = value if isinstance(value, tuple) else (value, 0o100644)
            info = zipfile.ZipInfo(member, (2026, 12, 11, 12, 0, 0))
            info.create_system = 3
            info.external_attr = mode << 16
            info.compress_type = zipfile.ZIP_DEFLATED
            archive.writestr(info, data)
    return path


def plist(identifier: str, version: str, program: str) -> bytes:
    return ('<?xml version="1.0" encoding="UTF-8"?>\n<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">\n'
            '<plist version="1.0">\n<dict>\n\t<key>CFBundleExecutable</key>\n\t<string>' + program + '</string>\n'
            '\t<key>CFBundleIdentifier</key>\n\t<string>' + identifier + '</string>\n'
            '\t<key>CFBundleShortVersionString</key>\n\t<string>' + version + '</string>\n</dict>\n</plist>\n').encode('utf-8')


def game_files(extra: dict | None = None) -> dict:
    files = {
        'BlueMapQuest.app/Contents/Info.plist': plist('nl.bluemap.quest', '0.76', 'BlueMapQuest'),
        'BlueMapQuest.app/Contents/MacOS/BlueMapQuest': (b'not a real program', 0o100755),
        'BlueMapQuest.app/Contents/Frameworks/UnityPlayer.dylib': (b'not a real library', 0o100755),
        'BlueMapQuest.app/Contents/Resources/Data/level0': (b'data', 0o100644),
    }
    files.update(extra or {})
    return files


def manifest(folder: Path, version: str, zip_path: Path, **changes) -> Path:
    data = {'schemaVersion': 1, 'previewVersion': version, 'packageName': zip_path.name, 'packageUrl': str(zip_path),
            'packageSha256': hashlib.sha256(zip_path.read_bytes()).hexdigest(), 'packageBytes': zip_path.stat().st_size}
    data.update(changes)
    path = folder / ('manifest-' + str(len(list(folder.glob('manifest-*')))) + '.json')
    path.write_text(json.dumps(data), encoding='utf-8')
    return path


def launcher_package(folder: Path, name: str, version: str, identifier: str = BUNDLE_ID, extra: dict | None = None, top: str = APP) -> Path:
    files = {top + '/Contents/Info.plist': plist(identifier, version, 'BlueMapLauncher'),
             top + '/Contents/MacOS/BlueMapLauncher': (b'launcher ' + version.encode(), 0o100755),
             top + '/Contents/Frameworks/UnityPlayer.dylib': (b'player', 0o100755),
             top + '/Contents/Resources/Data/level0': (b'scene', 0o100644)}
    files.update(extra or {})
    (folder / name).mkdir(parents=True, exist_ok=True)
    return package(folder / name, PACKAGE, files)


def launcher_manifest(folder: Path, version: str, zip_path: Path, **changes) -> Path:
    data = {'schemaVersion': 1, 'launcherVersion': version, 'packageName': PACKAGE, 'packageUrl': str(zip_path),
            'packageSha256': hashlib.sha256(zip_path.read_bytes()).hexdigest(), 'packageBytes': zip_path.stat().st_size}
    data.update(changes)
    path = folder / ('launcher-' + str(len(list(folder.glob('launcher-*')))) + '.json')
    path.write_text(json.dumps(data), encoding='utf-8')
    return path


def launch(exe: Path, *arguments: str, self_update: bool = False) -> tuple[int, str]:
    # Without its own --self-path a test launcher would look online for a newer launcher, so that is switched off there.
    switch = () if self_update else ('--no-self-update',)
    run = subprocess.run([str(exe), '--headless', '--no-start', '--english', *switch, *arguments], capture_output=True, text=True,
                         encoding='utf-8', errors='replace', timeout=180)
    return run.returncode, run.stdout + run.stderr


def block(text: str, start: str, end: str) -> str:
    require(start in text and end in text, 'Missing ' + start + ' in the output\n' + text)
    return text.split(start, 1)[1].split(end, 1)[0].strip('\n')


def deny_writing(folder: Path, deny: bool) -> None:
    """Make one of the test's own folders unwritable for this user, and undo it again."""
    user = subprocess.run(['whoami'], capture_output=True, text=True, check=True).stdout.strip()
    change = ['/deny', user + ':(WD,AD)'] if deny else ['/remove:d', user]
    run = subprocess.run(['icacls', str(folder), *change], capture_output=True, text=True, encoding='utf-8', errors='replace')
    require(run.returncode == 0, 'icacls failed: ' + run.stdout + run.stderr)


def posix(path: Path) -> str:
    text = str(path.resolve()).replace('\\', '/')
    return '/' + text[0].lower() + text[2:] if len(text) > 1 and text[1] == ':' else text


def q(word: str) -> str:
    return "'" + word.replace("'", "'\\''") + "'"


# ---------------------------------------------------------------------------------------------------- (a) the rules on fake packages

def install_selftest(exe: Path, work: Path) -> int:
    checks = 0
    root = work / 'install'
    v1 = package(work, 'BlueMap-v1' + GAME_SUFFIX, game_files())
    v2 = package(work, 'BlueMap-v2' + GAME_SUFFIX, game_files({'BlueMapQuest.app/Contents/Resources/new.txt': b'two'}))
    v3 = package(work, 'BlueMap-v3' + GAME_SUFFIX, game_files({'BlueMapQuest.app/Contents/Resources/new.txt': b'three'}))

    def run(manifest_path, expect, *needles, absent=(), at=root):
        nonlocal checks
        code, text = launch(exe, '--root', str(at), '--manifest-file', str(manifest_path))
        require(code == expect and all(n in text for n in needles) and not any(a in text for a in absent),
                'Mac launcher test failed: ' + str(needles) + '\n' + text)
        checks += 1
        return text

    out = run(manifest(work, '1.0.0-test', v1), 0, 'installed=1.0.0-test', 'game=' + str(root / 'versions/1.0.0-test/BlueMapQuest.app'))
    require((root / 'current.txt').read_text().strip() == '1.0.0-test', 'Current version was not recorded')
    require((root / 'versions/1.0.0-test/BlueMapQuest.app/Contents/Resources/Data/level0').read_bytes() == b'data', 'The .app was not unpacked whole')
    # Exec bits come back after unpacking: all of Contents/MacOS, and every file the zip marked executable, nothing else.
    prepare = block(out, 'shell prepare-game:\n', '\nshell-end')
    staging = root / 'versions/1.0.0-test.new'
    require('/bin/chmod -R u+x,go+rx ' + q(str(staging / 'BlueMapQuest.app/Contents/MacOS')) + ' || fail=1' in prepare, 'Contents/MacOS is not made runnable\n' + prepare)
    marked = [line for line in prepare.splitlines() if line.startswith('/bin/chmod +x ')]
    require(len(marked) == 1 and q(str(staging / 'BlueMapQuest.app/Contents/MacOS/BlueMapQuest')) in marked[0]
            and q(str(staging / 'BlueMapQuest.app/Contents/Frameworks/UnityPlayer.dylib')) in marked[0] and 'level0' not in marked[0],
            'The files the zip marked executable are not exactly the ones made runnable\n' + prepare)
    require('/usr/bin/xattr -d -r -s com.apple.quarantine ' + q(str(staging)) + ' 2>/dev/null || true' in prepare and 'exit $fail' in prepare,
            'The quarantine flag is not removed\n' + prepare)
    require("-name '*.dylib'" not in prepare, 'The fallback for zips without modes ran on a zip with modes\n' + prepare)
    checks += 1
    run(manifest(work, '1.0.0-test', v1), 0, 'up to date')
    run(manifest(work, '2.0.0-test', v2), 0, 'installed=2.0.0-test')
    require((root / 'versions/1.0.0-test').is_dir() and (root / 'versions/2.0.0-test/BlueMapQuest.app/Contents/Resources/new.txt').read_bytes() == b'two',
            'Previous version must be kept')
    run(manifest(work, '3.0.0-test', v3), 0, 'installed=3.0.0-test')
    require(not (root / 'versions/1.0.0-test').exists() and (root / 'versions/2.0.0-test').is_dir(), 'Only the previous version is kept')
    # A package with one wrapper folder around the .app is unpacked without the wrapper; the .app itself is never dropped.
    # The real Mac zip (tools/build_unity_mac.py) holds BlueMapQuest/BlueMapQuest.app/..., with links kept.
    wrapped = package(work, 'BlueMap-wrapped' + GAME_SUFFIX, {'BlueMapQuest/' + k: v for k, v in game_files({'BlueMapQuest.app/Contents/Frameworks/Current': (b'../MacOS', 0o120755)}).items()})
    run(manifest(work, '3.1.0-test', wrapped), 0, 'installed=3.1.0-test', 'game=' + str(root / 'versions/3.1.0-test/BlueMapQuest.app'))
    run(manifest(work, '3.0.0-test', v3), 0, 'installed=3.0.0-test')
    # A zip without Unix modes (made on Windows): Contents/MacOS and every .dylib are made runnable instead.
    plain = work / ('BlueMap-plain' + GAME_SUFFIX)
    with zipfile.ZipFile(plain, 'w') as archive:
        for member, value in game_files().items():
            info = zipfile.ZipInfo(member, (2026, 12, 11, 12, 0, 0))
            info.create_system, info.external_attr = 0, 0x20  # only the MS-DOS archive bit, no Unix mode
            archive.writestr(info, value[0] if isinstance(value, tuple) else value)
    out = run(manifest(work, '3.2.0-test', plain), 0, 'installed=3.2.0-test')
    require("/usr/bin/find " + q(str(root / 'versions/3.2.0-test.new')) + " -type f -name '*.dylib' -exec /bin/chmod +x {} + || fail=1" in out,
            'A zip without modes does not get its libraries made runnable\n' + out)
    run(manifest(work, '3.0.0-test', v3), 0, 'installed=3.0.0-test')
    # A package that does not match its checksum is thrown away and the installed version stays.
    run(manifest(work, '4.0.0-test', v1, packageSha256='0' * 64), 1, 'checksum', 'installed=3.0.0-test', absent=('shell prepare',))
    require(not (root / 'versions/4.0.0-test').exists() and not (root / 'versions/4.0.0-test.new').exists() and not (root / 'download.part').exists(),
            'A refused download left files behind')
    run(manifest(work, '4.0.0-test', v1, packageBytes=5), 1, 'installed=3.0.0-test', absent=('shell prepare',))
    run(manifest(work, '4.0.0-test', v1, packageBytes=v1.stat().st_size + 1), 1, 'checksum', 'installed=3.0.0-test')
    # Packages that try to write outside their own folder are refused: "..", absolute paths, drive letters, backslashes, links out.
    for number, evil in enumerate(({'../../escaped.txt': b'no'}, {'/escaped.txt': b'no'}, {'C:/escaped.txt': b'no'}, {'a\\..\\..\\escaped.txt': b'no'},
                                   {'BlueMapQuest.app/Contents/out': (b'../../../../escaped', 0o120777)},
                                   {'BlueMapQuest.app/Contents/out': (b'/etc', 0o120777)},
                                   {'BlueMapQuest.app/Contents/fifo': (b'', 0o010644)})):
        bad = package(work, 'BlueMap-evil' + str(number) + GAME_SUFFIX, game_files(evil))
        run(manifest(work, '5.0.0-test', bad), 1, 'unsafe path', 'installed=3.0.0-test', absent=('shell prepare',))
    require(not (work / 'escaped.txt').exists() and not (root.parent / 'escaped.txt').exists() and not Path('C:/escaped.txt').exists(),
            'A file escaped the version folder')
    require(not (root / 'versions/5.0.0-test.new').exists(), 'A refused package left its unpacked files behind')
    # Links are judged as the Mac follows them, not only as written: a chain of "." links that walks out, an entry below a link,
    # a link to its own folder, and a link that only escapes when the Mac goes through another link of the same zip are all refused.
    c = 'BlueMapQuest.app/Contents/'
    chains = ({c + 'p1': (b'.', 0o120777), c + 'p1/p2': (b'.', 0o120777), c + 'p1/p2/x/y/q': (b'../../../..', 0o120777),
               c + 'p1/p2/x/y/q/LaunchAgents/evil.plist': (b'../../../../../escaped', 0o120777), c + 'x/y/f': (b'file', 0o100644)},
              {c + 'self': (b'.', 0o120777)},
              {c + 'up': (b'..', 0o120777)},
              {c + 'Frameworks/Current': (b'../MacOS', 0o120777), c + 'Frameworks/Current/evil': (b'no', 0o100644)},
              {c + 'a/b/c/L2': (b'../../../q', 0o120777), c + 'a/b/c/L1': (b'L2/../../../../../../escaped', 0o120777)},
              {c + 'loop1': (b'loop2', 0o120777), c + 'loop2': (b'loop1/x', 0o120777)})
    for number, chain in enumerate(chains):
        bad = package(work, 'BlueMap-chain' + str(number) + GAME_SUFFIX, game_files(chain))
        run(manifest(work, '5.0.1-test', bad), 1, 'unsafe path', 'installed=3.0.0-test', absent=('shell prepare',))
    require(not (root / 'versions/5.0.1-test.new').exists() and not (root / 'versions/5.0.1-test').exists(), 'A refused chain left files behind')
    # A framework-style chain that stays inside (Versions/Current -> A, F -> Versions/Current/F) is fine.
    framework = c + 'Frameworks/F.framework/'
    fine = package(work, 'BlueMap-framework' + GAME_SUFFIX, game_files({framework + 'Versions/A/F': (b'lib', 0o100755), framework + 'Versions/Current': (b'A', 0o120777),
                                                                     framework + 'F': (b'Versions/Current/F', 0o120777)}))
    out = run(manifest(work, '5.0.2-test', fine), 0, 'installed=5.0.2-test')
    require("/bin/ln -s 'Versions/Current/F' " in out and "/bin/ln -s 'A' " in out, 'The links of a framework were not made\n' + out)
    run(manifest(work, '3.0.0-test', v3), 0, 'installed=3.0.0-test')
    # A link that stays inside the folder is made after unpacking, with ln.
    linked = package(work, 'BlueMap-link' + GAME_SUFFIX, game_files({'BlueMapQuest.app/Contents/Frameworks/Current': (b'../MacOS', 0o120777)}))
    out = run(manifest(work, '5.1.0-test', linked), 0, 'installed=5.1.0-test')
    require("/bin/ln -s '../MacOS' " + q(str(root / 'versions/5.1.0-test.new/BlueMapQuest.app/Contents/Frameworks/Current')) + ' || fail=1' in out,
            'A link inside the package was not made\n' + out)
    require(not (root / 'versions/5.1.0-test/BlueMapQuest.app/Contents/Frameworks/Current').exists(), 'A link was written as a file')
    # A link where a real folder was unpacked is refused (ln would write into that folder).
    clash = package(work, 'BlueMap-clash' + GAME_SUFFIX, game_files({'BlueMapQuest.app/Contents/Frameworks': (b'../MacOS', 0o120777)}))
    run(manifest(work, '5.2.0-test', clash), 1, 'unsafe path', 'installed=5.1.0-test')
    run(manifest(work, '3.0.0-test', v3), 0, 'installed=3.0.0-test')
    empty = package(work, 'BlueMap-empty' + GAME_SUFFIX, {'readme.txt': b'no game here'})
    run(manifest(work, '6.0.0-test', empty), 1, 'does not hold the game', 'installed=3.0.0-test')
    windows_only = package(work, 'BlueMap-win' + GAME_SUFFIX, {'BlueMapPreview/BlueMapQuest.exe': b'MZ', 'BlueMapPreview/BlueMapQuest_Data/level0': b'x'})
    run(manifest(work, '6.1.0-test', windows_only), 1, 'does not hold the game', 'installed=3.0.0-test')
    # Too many entries is refused before anything is unpacked.
    crowd = work / ('BlueMap-crowd' + GAME_SUFFIX)
    with zipfile.ZipFile(crowd, 'w', zipfile.ZIP_STORED) as archive:
        for i in range(40001):
            archive.writestr('BlueMapQuest.app/Contents/Resources/f' + str(i), b'')
    run(manifest(work, '6.2.0-test', crowd), 1, 'too many files', 'installed=3.0.0-test')
    require(not (root / 'versions/6.2.0-test.new/BlueMapQuest.app').exists(), 'A crowded package was unpacked')
    # The Mac list may only name the Mac package; anything but the game's own downloads is refused before a byte is fetched.
    run(manifest(work, '7.0.0-test', v1, packageName='BlueMapUnityPreview-phase-79-992125a7-Windows-x64.zip'), 1, 'invalid name')
    run(manifest(work, '7.0.0-test', v1, packageUrl='https://example.com/BlueMap-v1' + GAME_SUFFIX), 1, 'does not point at the BlueMap Quest downloads')
    run(manifest(work, '7.0.0-test', v1, packageUrl=PREFIX + 'x/other' + GAME_SUFFIX), 1, 'does not point at the BlueMap Quest downloads')
    run(manifest(work, '7.0.0-test', v1, packageUrl='http://github.com/sjorswakka-sketch/bluemap/releases/download/v1/' + v1.name), 1, 'does not point at')
    for sneaky in ('../../../../attacker/repo/releases/download/v1/', '..\\..\\..\\..\\attacker/repo/releases/download/v1/',
                   '%2e%2e/%2e%2e/%2e%2e/%2e%2e/attacker/repo/releases/download/v1/', './', 'v1/../v1/', '.hidden/'):
        run(manifest(work, '7.0.0-test', v1, packageUrl=PREFIX + sneaky + v1.name), 1, 'does not point at the BlueMap Quest downloads')
    run(manifest(work, '7.0.0-test', v1, packageUrl=PREFIX + 'v1/' + v1.name + '\n'), 1, 'does not point at the BlueMap Quest downloads')
    # The address must be exactly the package of the game release the list names, and that is a unity-phase... release.
    good_tag = 'unity-phase79-mac-preview-abcd1234'
    for tag in (None, 'unity-phase79-mac-preview-other', 'launcher-mac-v1.0.0', '../unity-phase79'):
        changes = {'packageUrl': PREFIX + good_tag + '/' + v1.name}
        if tag is not None:
            changes['releaseTag'] = tag
        run(manifest(work, '7.0.0-test', v1, **changes), 1, 'does not point at the BlueMap Quest downloads')
    run(manifest(work, '7.0.0-test', v1, packageUrl=PREFIX + 'launcher-mac-v1.0.0/' + v1.name, releaseTag='launcher-mac-v1.0.0'), 1,
        'does not point at the BlueMap Quest downloads')
    run(manifest(work, '../7', v1), 1, 'invalid name')
    run(manifest(work, '7.0.0-test', v1, schemaVersion=2), 1, 'newer launcher')
    run(manifest(work, '7.0.0-test', v1, schemaVersion='1'), 1, 'newer launcher')
    run(manifest(work, '7.0.0-test', v1, packageBytes='5'), 1, 'misses the size')
    run(manifest(work, '7.0.0-test', v1, packageBytes=700 * 1024 * 1024), 1, 'invalid checksum or size')
    for broken_text in ('{not json', '[]', '{"schemaVersion": 1, "schemaVersion": 1}', '{"a": 1} extra'):
        broken = work / ('broken-' + str(checks) + '.json')
        broken.write_text(broken_text, encoding='utf-8')
        run(broken, 1, 'version list')
    require((root / 'current.txt').read_text().strip() == '3.0.0-test', 'The installed version changed during refusals')
    # The player may put the game in another folder: it gets a folder of its own there and the choice is remembered.
    home, other = work / 'home', work / 'other disk'
    other.mkdir()

    def choose(manifest_path, expect, extra, *needles):
        nonlocal checks
        code, text = launch(exe, '--root', str(home), '--manifest-file', str(manifest_path), *extra)
        require(code == expect and all(n in text for n in needles), 'Mac launcher folder test failed: ' + str(needles) + '\n' + text)
        checks += 1

    place = other / 'BlueMapQuest'
    choose(manifest(work, '1.0.0-test', v1), 0, ('--choose', str(other)), 'folder=' + str(place), 'installed=1.0.0-test')
    require((place / 'versions/1.0.0-test').is_dir() and (place / 'current.txt').is_file() and not (home / 'versions').exists(), 'The game did not land in the chosen folder')
    require((home / 'location.txt').read_text(encoding='utf-8').strip() == str(place) and (home / 'launcher.log').is_file(), 'The chosen folder was not remembered')
    choose(manifest(work, '2.0.0-test', v2), 0, (), 'folder=' + str(place), 'installed=2.0.0-test')
    taken = work / 'taken'
    (taken / 'BlueMapQuest/versions/my-own-files').mkdir(parents=True)
    choose(manifest(work, '3.0.0-test', v3), 1, ('--choose', str(taken)), 'other files', 'installed=2.0.0-test')
    require((taken / 'BlueMapQuest/versions/my-own-files').is_dir() and (home / 'location.txt').read_text(encoding='utf-8').strip() == str(place), 'A refused folder was touched')
    choose(manifest(work, '3.0.0-test', v3), 1, ('--choose', 'not-a-full-path'), 'not a valid folder')
    # First start: the launcher's own folder already holds its log and news before the player clicks "Install here". It is
    # the default choice, so it must be accepted, and so is any BlueMapQuest folder that holds only the launcher's own notes.
    first = work / 'first' / 'BlueMapQuest'
    first.mkdir(parents=True)
    (first / 'news.json').write_text('{}', encoding='utf-8')
    (first / 'launcher.log').write_text('earlier\n', encoding='utf-8')
    code, text = launch(exe, '--root', str(first), '--manifest-file', str(manifest(work, '1.0.0-test', v1)), '--choose', str(first))
    require(code == 0 and 'folder=' + str(first) in text and 'installed=1.0.0-test' in text and (first / 'versions/1.0.0-test').is_dir(),
            'The default folder was refused on a first start\n' + text)
    checks += 1
    notes_only = work / 'notes-only'
    (notes_only / 'BlueMapQuest').mkdir(parents=True)
    (notes_only / 'BlueMapQuest/launcher.log').write_text('x', encoding='utf-8')
    choose(manifest(work, '1.0.0-test', v1), 0, ('--choose', str(notes_only)), 'folder=' + str(notes_only / 'BlueMapQuest'), 'installed=1.0.0-test')
    # ... but a folder with one file of the player's next to those notes is still refused.
    mixed = work / 'mixed'
    (mixed / 'BlueMapQuest').mkdir(parents=True)
    (mixed / 'BlueMapQuest/launcher.log').write_text('x', encoding='utf-8')
    (mixed / 'BlueMapQuest/my-notes.txt').write_text('mine', encoding='utf-8')
    choose(manifest(work, '1.0.0-test', v1), 1, ('--choose', str(mixed)), 'other files')
    require((mixed / 'BlueMapQuest/my-notes.txt').read_text(encoding='utf-8') == 'mine', 'A refused folder was touched')
    # A folder the launcher may not write in (on a Mac also Documents, Desktop or iCloud without permission) gets a clear hint.
    denied = work / 'denied'
    denied.mkdir()
    deny_writing(denied, True)
    try:
        choose(manifest(work, '1.0.0-test', v1), 1, ('--choose', str(denied)), 'may not write in that folder', '/Users/Shared')
    finally:
        deny_writing(denied, False)
    # A folder with spaces and quotes: every path reaches the shell quoted.
    tricky = work / TRICKY
    tricky.mkdir()
    code, text = launch(exe, '--root', str(home), '--manifest-file', str(manifest(work, '3.0.0-test', v3)), '--choose', str(tricky))
    require(code == 0 and 'installed=3.0.0-test' in text and q(str(tricky / 'BlueMapQuest/versions/3.0.0-test.new/BlueMapQuest.app/Contents/MacOS')) in text,
            'A folder with quotes in its name was not quoted for the shell\n' + text)
    checks += 1
    return checks


def news_selftest(exe: Path, work: Path) -> int:
    checks = 0
    v1 = package(work, 'BlueMap-news' + GAME_SUFFIX, game_files())
    fresh = work / 'news-root'

    def tell(data, *needles, absent=()):
        nonlocal checks
        path = work / ('news-' + str(checks) + '.json')
        path.write_text(data if isinstance(data, str) else json.dumps(data), encoding='utf-8')
        code, text = launch(exe, '--root', str(fresh), '--manifest-file', str(manifest(work, '1.0.0-test', v1)), '--news-file', str(path))
        require(code == 0 and 'game=' in text and all(n in text for n in needles) and not any(a in text for a in absent),
                'Mac launcher news test failed: ' + str(needles) + '\n' + text)
        checks += 1

    update = {'version': '0.1', 'date': '1 jan', 'text': {'nl': 'Nederlandse tekst', 'en': 'English text'}}
    tell({'schemaVersion': 1, 'macLauncherVersion': '1.0.0', 'working': {'nl': 'Bezig', 'en': 'Busy with the forest'}, 'updates': [update]},
         'news=1 outdated=False', 'WORKING ON NOW', 'Busy with the forest', 'LATEST UPDATES', '0.1  -  1 jan', 'English text', absent=('Nederlandse',))
    # The news is shared with Windows: its launcherVersion names the Windows launcher and never makes the Mac launcher look outdated.
    tell({'schemaVersion': 1, 'launcherVersion': '99.0.0', 'updates': [update] * 30}, 'news=8 outdated=False')
    tell({'schemaVersion': 1, 'macLauncherVersion': '99.0.0', 'updates': [update]}, 'news=1 outdated=True')
    tell({'schemaVersion': 1, 'macLauncherVersion': '../9', 'updates': [{'version': '0.2', 'text': {'nl': 'x' * 900 + 'TAIL'}}, 'junk', {'version': 5}]},
         'news=1 outdated=False', absent=('TAIL',))
    tell({'schemaVersion': 2, 'updates': [update]}, 'news=none')
    tell('{not json', 'news=none')
    # The real news file of this branch is one the Mac launcher reads.
    tell((ROOT / 'migration/news.json').read_text(encoding='utf-8'), 'outdated=False', 'LATEST UPDATES')
    return checks


def run_swap(sh: Path, script: str, work: Path, name: str, crash: bool = False) -> list[str]:
    """Run the swap script the launcher printed under Git's sh, with stand-ins for the Mac's open (it 'starts' the app: writes its
    .ok note, unless crash) and ps (nothing running). Returns what open was asked to start."""
    stubs = work / ('stubs-' + name)
    stubs.mkdir()
    record = stubs / 'opened.txt'
    (stubs / 'open').write_text('#!/bin/sh\nprintf \'%s|\' "$@" >> ' + q(posix(record)) + '\nprintf \'\\n\' >> ' + q(posix(record)) + '\n'
                                + ('' if crash else 'case "$2" in *.app) : > "$2.ok" ;; esac\n'), encoding='utf-8', newline='\n')
    (stubs / 'ps').write_text('#!/bin/sh\nexit 0\n', encoding='utf-8', newline='\n')
    text = script.replace('/usr/bin/open ', posix(stubs / 'open') + ' ').replace('/bin/ps ', posix(stubs / 'ps') + ' ')
    text = re.sub(r'^pid=[0-9]+$', 'pid=999999999', text, flags=re.M).replace('[ "$n" -lt 300 ]', '[ "$n" -lt 5 ]')
    require(text.count(posix(stubs / 'open')) >= 4 and 'pid=999999999' in text, 'The swap script does not look as expected\n' + script)
    path = stubs / 'swap.sh'
    path.write_text(text, encoding='utf-8', newline='\n')
    run = subprocess.run([str(sh), str(path)], capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=120)
    require(not path.exists(), 'The swap script did not remove itself\n' + run.stdout + run.stderr)
    return record.read_text(encoding='utf-8').splitlines() if record.exists() else []


def selfupdate_selftest(exe: Path, work: Path, sh: Path | None) -> tuple[int, list[str]]:
    """Prove the self-update on copies of the launcher in the test's own folder; the swap script runs under sh when there is one."""
    checks, notes = 0, []
    version = source_version()
    parts = version.split('.')
    bumped = '.'.join(parts[:-1] + [str(int(parts[-1]) + 1)])
    offer = launcher_package(work, 'offer', bumped)
    game = manifest(work, '1.0.0-test', package(work, 'BlueMap-self' + GAME_SUFFIX, game_files()))
    original = plist(BUNDLE_ID, version, 'BlueMapLauncher')

    def place(name: str, parent: str = '') -> Path:
        # The copy sits inside the test's own root (<name>/launcher/BlueMapLauncher.app, root <name>): --self-path must be inside --root.
        app = work / name / parent / 'launcher' / APP
        (app / 'Contents/MacOS').mkdir(parents=True)
        (app / 'Contents/Info.plist').write_bytes(original)
        (app / 'Contents/MacOS/BlueMapLauncher').write_bytes(b'launcher ' + version.encode())
        return app

    def root_of(app: Path) -> Path:
        return app.parent.parent

    def update(app: Path, launcher_json: Path, expect: int, *needles: str, absent=(), extra=(), root: Path | None = None) -> str:
        nonlocal checks
        code, out = launch(exe, '--root', str(root or root_of(app)), '--manifest-file', str(game), '--launcher-manifest-file', str(launcher_json),
                           '--self-path', str(app), *extra, self_update=True)
        require(code == expect and all(n in out for n in needles) and not any(a in out for a in absent),
                'Mac launcher self-update test failed: ' + str(needles) + '\n' + out)
        checks += 1
        return out

    def untouched(app: Path, why: str) -> None:
        require((app / 'Contents/Info.plist').read_bytes() == original, why + ': the launcher was changed')
        for leftover in ('.new', '.old'):
            require(not Path(str(app) + leftover).exists(), why + ': ' + leftover + ' was left behind')

    # (a) A newer launcher is downloaded next to the app, checked, unpacked and handed to the swap script with --updated-from.
    a = place(TRICKY)
    out = update(a, launcher_manifest(work, bumped, offer), 0, 'self-update=restarting launcher=' + version + ' newest=' + bumped,
                 'restart=' + str(a) + ' --headless --no-start --english', '--updated-from ' + version, absent=('installed=', 'newest=1.0.0'))
    script = block(out, 'swap-script:\n', '\nswap-script-end')
    fresh = Path(str(a) + '.new') / 'unpacked' / APP
    require((fresh / 'Contents/Info.plist').read_bytes() == plist(BUNDLE_ID, bumped, 'BlueMapLauncher') and not (Path(str(a) + '.new') / 'unpacked/download.zip').exists()
            and not (Path(str(a) + '.new') / 'download.zip').exists(), 'The new launcher was not unpacked next to the app\n' + out)
    require((a / 'Contents/Info.plist').read_bytes() == original and not Path(str(a) + '.old').exists(), 'The running launcher was touched before the swap')
    prepare = block(out, 'shell prepare-launcher:\n', '\nshell-end')
    require(q(str(fresh / 'Contents/MacOS')) in prepare and q(str(fresh / 'Contents/Frameworks/UnityPlayer.dylib')) in prepare, 'The new launcher is not made runnable\n' + prepare)
    # Every path in the script is quoted for sh, whatever the folder is called.
    for needle in ('app=' + q(str(a)), 'new=' + q(str(fresh)), 'stage=' + q(str(a) + '.new'), 'old=' + q(str(a) + '.old'), 'ok=' + q(str(a) + '.ok'),
                   "trap '' HUP", 'while /bin/kill -0 "$pid"', 'if ! /bin/mv "$app" "$old"; then', 'if ! /bin/mv "$new" "$app"; then',
                   '/bin/mv "$old" "$app"', "--args '--headless' '--no-start' '--english'", "'--updated-from' " + q(version), '/bin/rm -f "$0"'):
        require(needle in script, 'The swap script misses ' + needle + '\n' + script)
    require(re.search(r'^pid=[0-9]+$', script, re.M) is not None, 'The swap script does not wait for the launcher process\n' + script)
    timeout = [line for line in script.splitlines() if '-gt 600' in line]
    require(len(timeout) == 1 and timeout[0].endswith('/bin/rm -rf "$stage"; /bin/rm -f "$0"; exit 1; fi'),
            'The swap script leaves its files behind when the old launcher does not quit\n' + script)
    checks += 1
    if sh is not None:
        opened = run_swap(sh, script, work, 'a')
        require((a / 'Contents/Info.plist').read_bytes() == plist(BUNDLE_ID, bumped, 'BlueMapLauncher'), 'The swap did not put the new launcher in place')
        require(not Path(str(a) + '.old').exists() and not Path(str(a) + '.new').exists() and not Path(str(a) + '.ok').exists(), 'The swap left files behind')
        require(len(opened) == 1 and opened[0].startswith('-n|' + str(a) + '|--args|--headless|--no-start|--english|') and opened[0].endswith('--updated-from|' + version + '|'),
                'The new launcher was not started as expected: ' + str(opened))
        checks += 1
        # (d) The new launcher, started as the swap does it, says it is up (.ok), says it was updated and does not update again.
        new_list = launcher_manifest(work, '99.0.0', offer)
        out = update(a, new_list, 0, 'launcher-updated=' + version, 'self-update=skipped', 'installed=1.0.0-test', extra=('--updated-from', version))
        require(Path(str(a) + '.ok').is_file() and not (root_of(a) / 'launcher-update.txt').exists(), 'The restarted launcher did not confirm its start\n' + out)
        Path(str(a) + '.ok').unlink()
    else:
        notes.append('swap script not run: no sh found (Git for Windows)')
    # A leftover .old, start note and unfinished download from an earlier run are removed on the next normal start.
    c0 = place('self-clean')
    Path(str(c0) + '.old').mkdir()
    Path(str(c0) + '.ok').write_text('x')
    Path(str(c0) + '.new').mkdir()
    update(c0, launcher_manifest(work, version, offer), 0, 'self-update=none', 'installed=1.0.0-test')
    require(not Path(str(c0) + '.old').exists() and not Path(str(c0) + '.ok').exists() and not Path(str(c0) + '.new').exists(), 'Leftovers were not cleaned up')
    # ... but not an update that is busy right now (a fresh busy note), and not while the swap script still needs them (--updated-from).
    Path(str(c0) + '.new').mkdir()
    Path(str(c0) + '.new/busy.txt').write_text('1')
    update(c0, launcher_manifest(work, bumped, offer), 0, 'self-update=fallback', 'Another launcher is already updating itself', 'installed=1.0.0-test')
    require(Path(str(c0) + '.new/busy.txt').is_file(), 'A busy update was removed')
    shutil.rmtree(str(c0) + '.new')
    Path(str(c0) + '.old').mkdir()
    update(c0, launcher_manifest(work, bumped, offer), 0, 'self-update=skipped', extra=('--updated-from', version))
    require(Path(str(c0) + '.old').is_dir(), 'A launcher started by the swap removed what the swap still needs')
    shutil.rmtree(str(c0) + '.old')
    # The swap goes wrong: the new launcher does not start (no .ok, not running). The original goes back and is started again.
    r = place('self-r')
    out = update(r, launcher_manifest(work, bumped, offer), 0, 'self-update=restarting')
    if sh is not None:
        opened = run_swap(sh, block(out, 'swap-script:\n', '\nswap-script-end'), work, 'r', crash=True)
        untouched(r, 'Rollback after a crashed start')
        require(len(opened) == 2 and opened[1] == '-n|' + str(r) + '|', 'The original launcher was not started again: ' + str(opened))
        # That launcher is not fetched again today: the player gets the link instead.
        update(r, launcher_manifest(work, bumped, offer), 0, 'self-update=fallback', 'failed earlier today', 'installed=1.0.0-test')
        untouched(r, 'Failed earlier today')
        checks += 1
    # The new app cannot be moved in (here: it vanished): the original goes back under its own name.
    m = place('self-m')
    out = update(m, launcher_manifest(work, bumped, offer), 0, 'self-update=restarting')
    if sh is not None:
        shutil.rmtree(Path(str(m) + '.new') / 'unpacked' / APP)
        opened = run_swap(sh, block(out, 'swap-script:\n', '\nswap-script-end'), work, 'm')
        untouched(m, 'Rollback after a failed move')
        require(opened == ['-n|' + str(m) + '|'], 'The original launcher was not started again: ' + str(opened))
        checks += 1
    # Loop guard: a run started by an update never updates again, even when the list names something newer still.
    update(m, launcher_manifest(work, '99.0.0', offer), 0, 'self-update=skipped', 'installed=1.0.0-test', extra=('--updated-from', version))
    # (b) A wrong checksum: nothing is unpacked, the download is removed, and the game update still runs.
    b = place('self-b')
    update(b, launcher_manifest(work, bumped, offer, packageSha256='0' * 64), 0, 'self-update=fallback', 'checksum', 'installed=1.0.0-test', absent=('swap-script',))
    untouched(b, 'Bad checksum')
    update(b, launcher_manifest(work, bumped, offer, packageSha256='0' * 64), 0, 'self-update=fallback', 'failed earlier today', 'installed=1.0.0-test', absent=('checksum',))
    require('failed earlier today' in (root_of(b) / 'launcher.log').read_text(encoding='utf-8'), 'The skipped launcher update was not logged')
    update(b, launcher_manifest(work, bumped, offer, packageBytes=5), 0, 'self-update=fallback', 'installed=1.0.0-test', absent=('swap-script',))
    untouched(b, 'Wrong size')
    # Only the announced launcher replaces this one: right bundle id, right version, one app at the top named BlueMapLauncher.app.
    for name, wrong in (('ver', launcher_package(work, 'wrong-ver', '98.0.0')), ('id', launcher_package(work, 'wrong-id', bumped, identifier='nl.example.other')),
                        ('two', launcher_package(work, 'wrong-two', bumped, extra={'Extra.app/Contents/Info.plist': b'x'})),
                        ('name', launcher_package(work, 'wrong-name', bumped, top='Other.app')),
                        ('noexe', launcher_package(work, 'wrong-noexe', bumped, extra={})),
                        ('escape', launcher_package(work, 'wrong-escape', bumped, extra={APP + '/../../../escaped.txt': b'no'}))):
        if name == 'noexe':
            with zipfile.ZipFile(wrong, 'w') as archive:
                info = zipfile.ZipInfo(APP + '/Contents/Info.plist')
                archive.writestr(info, plist(BUNDLE_ID, bumped, 'BlueMapLauncher'))
                archive.writestr(zipfile.ZipInfo(APP + '/Contents/MacOS/'), b'')
        e = place('self-wrong-' + name)
        needle = 'unsafe path' if name == 'escape' else 'not the announced launcher'
        update(e, launcher_manifest(work, bumped, wrong), 0, 'self-update=fallback', needle, 'installed=1.0.0-test', absent=('swap-script',))
        untouched(e, 'Wrong launcher ' + name)
    require(not (work / 'escaped.txt').exists(), 'A file escaped the launcher download')
    # (c) Not newer: nothing happens at all.
    c = place('self-c')
    update(c, launcher_manifest(work, version, offer), 0, 'self-update=none launcher=' + version + ' newest=' + version, 'installed=1.0.0-test', absent=('restart=',))
    update(c, launcher_manifest(work, '0.9.9', offer), 0, 'self-update=none', 'installed=1.0.0-test', absent=('restart=',))
    untouched(c, 'Not newer')
    # (e) A folder the player may not write in: the download link is the fallback, nothing changes.
    e = place('self-e')
    deny_writing(e.parent, True)
    try:
        update(e, launcher_manifest(work, bumped, offer), 0, 'self-update=fallback', 'not writable', 'installed=1.0.0-test')
    finally:
        deny_writing(e.parent, False)
    untouched(e, 'Read-only folder')
    # An app started straight from Downloads runs translocated (read-only): the player is asked to move it to Applications first.
    t = place('self-t', 'AppTranslocation')
    update(t, launcher_manifest(work, bumped, offer), 0, 'self-update=fallback', 'Applications folder', 'installed=1.0.0-test', root=t.parent.parent.parent)
    untouched(t, 'Translocated')
    # Only this repository's Mac launcher releases are accepted outside tests, and a bad list is ignored.
    g = place('self-g')
    refused = 'does not point at the BlueMap Quest downloads'
    for changes, needle in (({'packageUrl': 'https://example.com/' + PACKAGE}, refused),
                            ({'packageUrl': PREFIX + 'x/' + PACKAGE}, refused),
                            ({'packageUrl': PREFIX + 'launcher-mac-v9.9.9/' + PACKAGE}, refused),
                            # The Windows launcher's release is not the Mac launcher's.
                            ({'packageUrl': PREFIX + 'launcher-v' + bumped + '/' + PACKAGE}, refused),
                            ({'packageUrl': PREFIX + '../../../../attacker/repo/releases/download/launcher-mac-v' + bumped + '/' + PACKAGE}, refused),
                            ({'packageUrl': PREFIX + '..\\..\\..\\..\\attacker/repo/releases/download/launcher-mac-v' + bumped + '/' + PACKAGE}, refused),
                            ({'packageUrl': PREFIX + '%2e%2e/%2e%2e/%2e%2e/%2e%2e/attacker/repo/releases/download/launcher-mac-v' + bumped + '/' + PACKAGE}, refused),
                            ({'packageUrl': PREFIX + 'launcher-mac-v' + bumped + '/' + PACKAGE + '\n'}, refused),
                            ({'packageName': 'BlueMapLauncher.exe'}, 'invalid name'), ({'launcherVersion': '../9'}, 'invalid name'),
                            ({'packageBytes': 400 * 1024 * 1024}, 'invalid checksum or size'), ({'schemaVersion': 2}, 'does not know')):
        update(g, launcher_manifest(work, bumped, offer, **changes), 0, 'self-update=none', needle, 'installed=1.0.0-test')
    untouched(g, 'Refused list')
    # The test switches cannot replace a real launcher or touch a real installation.
    x = work / 'x'
    for arguments, needle in ((('--self-path', str(g)), 'only runs with --root'),
                              (('--root', str(x), '--launcher-manifest-file', str(work / 'launcher-0.json')), 'needs --root and --self-path'),
                              (('--manifest-file', str(game)), 'only runs with --root'),
                              (('--root', str(x), '--self-path', str(g), '--launcher-manifest-file', str(work / 'launcher-0.json')), 'must be inside --root'),
                              (('--root', str(root_of(g)), '--self-path', str(g)), 'needs --launcher-manifest-file')):
        code, out = launch(exe, *arguments, self_update=True)
        require(code == 2 and needle in out and not x.exists(), 'A test switch was accepted on its own: ' + str(arguments) + '\n' + out)
        checks += 1
    untouched(g, 'Test switches')
    # Without --root nothing runs on this system at all (the real install would be ~/Library/Application Support/BlueMapQuest).
    run = subprocess.run([str(exe), '--headless', '--no-start'], capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=60)
    require(run.returncode == 2 and 'only runs with --root' in run.stdout + run.stderr, 'The test host ran without its own root\n' + run.stdout + run.stderr)
    checks += 1
    # Any run with its own root leaves the running launcher alone, even when the caller forgets --no-self-update: nothing is fetched.
    alone = work / 'alone'
    code, out = launch(exe, '--root', str(alone), '--manifest-file', str(game), self_update=True)
    require(code == 0 and 'self-update=off' in out and 'installed=1.0.0-test' in out and 'swap-script' not in out, 'A test root let the self-update run\n' + out)
    checks += 1
    # A --report copy of the output, for the headless smoke test of a Unity build.
    report = work / 'report.txt'
    code, out = launch(exe, '--root', str(alone), '--manifest-file', str(game), '--report', str(report))
    require(code == 0 and 'up to date' in report.read_text(encoding='utf-8'), 'The report file was not written\n' + out)
    checks += 1
    return checks, notes


def quote_selftest(exe: Path, sh: Path | None) -> tuple[int, list[str]]:
    """The C# quoting gives back exactly the same words through a real sh."""
    words = ['plain', "it's", 'a b', '$HOME', '`id`', '$(id)', 'back\\slash', '"double"', 'new\nline', '', "'", "''", 'tab\there', '* ?', 'é ü', ';&|<>']
    run = subprocess.run([str(exe), 'quote', *words], capture_output=True, encoding='utf-8', errors='replace', timeout=60)
    require(run.returncode == 0, 'quote failed: ' + run.stdout + run.stderr)
    quoted = run.stdout
    if sh is None:
        return 0, ['quoting not run through sh: no sh found']
    script = 'for w in ' + quoted + '; do printf "[%s]" "$w"; done\n'
    back = subprocess.run([str(sh), '-c', script], capture_output=True, encoding='utf-8', errors='replace', timeout=60)
    expected = ''.join('[' + w + ']' for w in words)
    require(back.stdout == expected, 'Quoting for sh is not exact:\n' + repr(back.stdout) + '\n' + repr(expected))
    return 1, []


def selftest(exe: Path) -> int:
    sh = find_sh()
    with tempfile.TemporaryDirectory(prefix='bluemap-mac-launcher-test-') as temp:
        work = Path(temp)
        checks = install_selftest(exe, work)
        print('install rules:', checks)
        news = news_selftest(exe, work)
        print('news rules:', news)
        self_checks, notes = selfupdate_selftest(exe, work, sh)
        print('self-update rules:', self_checks)
        quote_checks, quote_notes = quote_selftest(exe, sh)
        print('shell quoting:', quote_checks)
        total = checks + news + self_checks + quote_checks
        for note in notes + quote_notes:
            print('NOTE:', note)
    print('MAC LAUNCHER OK: core compiled and', total, 'rules proven on fake packages and launcher copies (swap script run under',
          str(sh) if sh else 'nothing', '); nothing downloaded, nothing Mac run, game never started')
    return total


# ---------------------------------------------------------------------------------------------------- (b) and (c): Unity builds

def unity_exe() -> Path:
    for path in UNITY_PATHS:
        if path.is_file():
            return path
    raise LauncherBuildError('Unity 6000.3.26f1 not found')


def unity_running() -> bool:
    run = subprocess.run(['tasklist', '/FI', 'IMAGENAME eq Unity.exe', '/NH'], capture_output=True, text=True, encoding='utf-8', errors='replace')
    return 'unity.exe' in run.stdout.lower()


def unity_build(method: str, target: str, output: Path, log: Path) -> None:
    require(not unity_running(), 'A Unity editor is running; only one Unity at a time. Close it and try again.')
    output.mkdir(parents=True, exist_ok=True)
    command = [str(unity_exe()), '-batchmode', '-quit', '-nographics', '-projectPath', str(PROJECT), '-buildTarget', target,
               '-executeMethod', method, '-output', str(output), '-logFile', str(log)]
    print('Unity:', ' '.join(command))
    run = subprocess.run(command, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=3600)
    tail = log.read_text(encoding='utf-8', errors='replace')[-4000:] if log.exists() else run.stdout[-4000:]
    require(run.returncode == 0, 'The Unity build failed (exit ' + str(run.returncode) + '); log ' + str(log) + '\n' + tail)


def plist_keys(path: Path) -> dict[str, str]:
    return {k: v.strip() for k, v in re.findall(r'<key>([A-Za-z]+)</key>\s*<string>([^<]{0,200})</string>', path.read_text(encoding='utf-8'))}


MACHO = {b'\xfe\xed\xfa\xce', b'\xfe\xed\xfa\xcf', b'\xce\xfa\xed\xfe', b'\xcf\xfa\xed\xfe', b'\xca\xfe\xba\xbe', b'\xbe\xba\xfe\xca'}


def fat_architectures(path: Path) -> set[str]:
    data = path.read_bytes()[:4096]
    require(data[:4] == b'\xca\xfe\xba\xbe', str(path) + ' is not a universal (fat) Mach-O program')
    count = struct.unpack('>I', data[4:8])[0]
    names = {0x01000007: 'x86_64', 0x0100000C: 'arm64'}
    return {names.get(struct.unpack('>I', data[8 + 20 * i:12 + 20 * i])[0], hex(struct.unpack('>I', data[8 + 20 * i:12 + 20 * i])[0])) for i in range(count)}


def check_app(app: Path, version: str) -> Path:
    keys = plist_keys(app / 'Contents/Info.plist')
    require(keys.get('CFBundleIdentifier') == BUNDLE_ID, 'Wrong bundle id: ' + str(keys.get('CFBundleIdentifier')))
    require(keys.get('CFBundleShortVersionString') == version, 'Wrong version in Info.plist: ' + str(keys.get('CFBundleShortVersionString')))
    program = app / 'Contents/MacOS' / keys.get('CFBundleExecutable', '')
    require(keys.get('CFBundleExecutable') == 'BlueMapLauncher' and program.is_file(), 'The launcher program is missing: ' + str(program))
    arches = fat_architectures(program)
    require({'x86_64', 'arm64'} <= arches, 'The launcher is not universal: ' + str(arches))
    return program


def sign(app: Path, program: Path) -> dict:
    """Sign ad hoc with rcodesign and check the result. rcodesign 0.29 "verify" reports every ad-hoc signature as
    "CMS error: missing further values" (the CMS blob is empty by design), so that one message is accepted and every page hash,
    the Info.plist and CodeResources slots and every sealed file are checked here instead, with the game build's own checker."""
    sys.path.insert(0, str(ROOT / 'tools'))
    import build_unity_mac as mac  # noqa: E402  (same checks as the game's Mac build)
    require(RCODESIGN.is_file(), 'rcodesign is missing: ' + str(RCODESIGN))
    # No identity given: rcodesign signs ad hoc, which is what Apple Silicon needs to run it. Nested code is signed too.
    run = subprocess.run([str(RCODESIGN), 'sign', str(app)], capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=1800)
    require(run.returncode == 0, 'rcodesign sign failed:\n' + (run.stdout + run.stderr)[-4000:])
    resources = app / 'Contents/_CodeSignature/CodeResources'
    require(resources.is_file(), 'The app has no signed resources (Contents/_CodeSignature/CodeResources)')
    rows = []
    for path in sorted(p for p in app.rglob('*') if p.is_file() and not p.is_symlink()):
        data = path.read_bytes()
        if data[:4] not in MACHO:
            continue
        check = subprocess.run([str(RCODESIGN), 'verify', str(path)], capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=600)
        verdict = 'ok' if check.returncode == 0 else ('only-empty-cms-reported' if mac.only_empty_cms_problems(check.stdout + check.stderr) else 'failed')
        require(verdict != 'failed', 'rcodesign verify failed on ' + str(path) + ':\n' + (check.stdout + check.stderr)[-3000:])
        main = path == program
        try:
            slices = mac.verify_adhoc_signature(data, info_plist=(app / 'Contents/Info.plist').read_bytes() if main else None,
                                                resources=resources.read_bytes() if main else None)
        except mac.ProbeError as error:
            raise LauncherBuildError('Signature check failed on ' + str(path) + ': ' + str(error))
        rows.append({'path': path.relative_to(app).as_posix(), 'rcodesignVerify': verdict, 'archs': [s['arch'] for s in slices],
                     'adhoc': all(s['adhoc'] for s in slices), 'pagesVerified': all(s['pagesVerified'] for s in slices)})
    require(any(r['path'] == program.relative_to(app).as_posix() for r in rows), 'The launcher program was not checked')
    info = subprocess.run([str(RCODESIGN), 'print-signature-info', str(program)], capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=600)
    require(info.returncode == 0 and 'codesignatureflags(adhoc)' in info.stdout.lower().replace(' ', ''), 'The launcher program is not ad-hoc signed')
    seal = mac.verify_code_resources(app)
    return {'mode': 'ad-hoc', 'machO': rows, 'codeResources': seal}


def zip_app(app: Path, target: Path) -> Path:
    """Zip the .app with Unix modes: 0755 for programs (Mach-O files, Contents/MacOS, scripts), 0644 for the rest."""
    with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for path in sorted([app, *app.rglob('*')]):
            name = APP + ('/' + path.relative_to(app).as_posix() if path != app else '')
            require(not path.is_symlink(), 'A link in the built app: ' + str(path))
            stamp = ZIP_TIME
            if path.is_dir():
                info = zipfile.ZipInfo(name + '/', stamp)
                info.create_system, info.external_attr = 3, (0o40755 << 16) | 0x10
                archive.writestr(info, b'')
                continue
            data = path.read_bytes()
            program = data[:4] in MACHO or data[:2] == b'#!' or path.parent == app / 'Contents/MacOS'
            info = zipfile.ZipInfo(name, stamp)
            info.create_system, info.external_attr, info.compress_type = 3, (0o100755 if program else 0o100644) << 16, zipfile.ZIP_DEFLATED
            archive.writestr(info, data)
    return target


def build_mac(output: Path, version: str) -> None:
    build = output / 'mac-build'
    unity_build('BlueMapMacLauncher.EditorTools.BuildMacLauncher.BuildMac', 'OSXUniversal', build, output / 'unity-mac.log')
    app = build / APP
    require(app.is_dir(), 'Unity did not make ' + str(app))
    program = check_app(app, version)
    signature = sign(app, program)
    (output / 'signature.json').write_text(json.dumps(signature, indent=2) + '\n', encoding='utf-8')
    print('signature: ad hoc,', len(signature['machO']), 'Mach-O files checked,', signature['codeResources'])
    target = zip_app(app, output / PACKAGE)
    with zipfile.ZipFile(target) as archive:
        names = archive.namelist()
        require(all(n.startswith(APP + '/') for n in names), 'The zip holds more than the app')
        mode = (archive.getinfo(APP + '/Contents/MacOS/BlueMapLauncher').external_attr >> 16) & 0o777
        require(mode == 0o755, 'The launcher program is not 0755 in the zip')
    data = target.read_bytes()
    digest, size = hashlib.sha256(data).hexdigest(), len(data)
    require(size <= 300 * 1024 * 1024, 'The zip is larger than the launcher accepts (300 MB)')
    proposal = {'schemaVersion': 1, 'launcherVersion': version, 'packageName': PACKAGE,
                'packageUrl': PREFIX + 'launcher-mac-v' + version + '/' + PACKAGE, 'packageSha256': digest, 'packageBytes': size}
    (output / 'launcher-mac.json').write_text(json.dumps(proposal, indent=2) + '\n', encoding='utf-8')
    commit, changed = source_state()
    receipt = {'schemaVersion': 1, 'kind': 'bluemap.mac-launcher-build', 'success': True, 'launcherVersion': version,
               'bundleIdentifier': BUNDLE_ID, 'sourceCommit': commit, 'sourceTreeClean': not changed, 'uncommittedInputs': changed,
               'archs': sorted(fat_architectures(program)), 'signature': {'mode': 'ad-hoc', 'machO': len(signature['machO']),
                                                                         'codeResources': signature['codeResources']},
               'zip': {'file': PACKAGE, 'sha256': digest, 'bytes': size}}
    (output / 'receipt.json').write_text(json.dumps(receipt, indent=2) + '\n', encoding='utf-8')
    print('Mac launcher:', target, size, 'bytes', digest)
    print('receipt:', output / 'receipt.json', '(source ' + commit[:8] + (', clean' if not changed else ', NOT clean: ' + ', '.join(changed[:4])) + ')')
    print('launcher-mac.json for release launcher-mac-v' + version + ':', output / 'launcher-mac.json')


# What the launcher is built from: the Unity project and the tools that build and check it.
SOURCE_INPUTS = ('launcher-mac', 'tools/build_mac_launcher.py', 'tools/build_unity_mac.py', 'tools/mac_release.py')


def source_state() -> tuple[str, list[str]]:
    """The commit the build comes from and which of its inputs differ from that commit (untracked files included)."""
    head = subprocess.run(['git', 'rev-parse', 'HEAD'], cwd=ROOT, capture_output=True, text=True, timeout=60)
    require(head.returncode == 0 and re.fullmatch('[0-9a-f]{40}', head.stdout.strip()) is not None, 'git rev-parse HEAD failed')
    status = subprocess.run(['git', 'status', '--porcelain', '--untracked-files=all', '--', *SOURCE_INPUTS], cwd=ROOT,
                            capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=120)
    require(status.returncode == 0, 'git status failed')
    return head.stdout.strip(), sorted(line[3:] for line in status.stdout.splitlines() if len(line) > 3)


def windows_smoke(output: Path) -> None:
    build = output / 'win-build'
    unity_build('BlueMapMacLauncher.EditorTools.BuildMacLauncher.BuildWindows', 'Win64', build, output / 'unity-win.log')
    exe = build / 'BlueMapLauncher.exe'
    require(exe.is_file(), 'Unity did not make ' + str(exe))
    with tempfile.TemporaryDirectory(prefix='bluemap-mac-launcher-smoke-') as temp:
        work = Path(temp)
        game = manifest(work, '1.0.0-test', package(work, 'BlueMap-smoke' + GAME_SUFFIX, game_files()))
        report = work / 'report.txt'
        run = subprocess.run([str(exe), '-batchmode', '-nographics', '-logFile', str(work / 'player.log'), '--headless', '--no-start', '--english',
                              '--root', str(work / 'root'), '--manifest-file', str(game), '--report', str(report)],
                             capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=300)
        text = report.read_text(encoding='utf-8') if report.exists() else ''
        require(run.returncode == 0 and 'installed=1.0.0-test' in text and 'shell prepare-game:' in text,
                'The Unity build did not pass the headless smoke test (exit ' + str(run.returncode) + ')\n' + text)
        # A picture of the window with made-up state, once in Dutch and once in English. Nothing is installed or started.
        shots = []
        for language, switch in (('nl', ('--dutch',)), ('en', ('--english',))):
            shot, root = output / ('window-' + language + '.png'), work / ('shot-root-' + language)
            run = subprocess.run([str(exe), '-screen-fullscreen', '0', '-logFile', str(work / ('shot-' + language + '.log')), *switch,
                                  '--root', str(root), '--screenshot', str(shot)], capture_output=True, text=True, timeout=300)
            require(shot.is_file() and not (root / 'versions').exists() and not (root / 'current.txt').exists(),
                    'The window picture was not made, or something was installed (exit ' + str(run.returncode) + ')')
            shots.append(shot)
        print('Windows smoke test OK:', exe, '; window pictures', *shots)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--output', type=Path, help='folder for the test host and, with --unity, the build and zip (default: a temporary folder)')
    parser.add_argument('--unity', action='store_true', help='also build, sign and zip the Mac app with Unity (never while a Unity editor runs)')
    parser.add_argument('--unity-windows-smoke', action='store_true', help='also build a Windows copy and run it headless on fake packages')
    parser.add_argument('--no-selftest', action='store_true')
    args = parser.parse_args()
    try:
        with tempfile.TemporaryDirectory(prefix='bluemap-mac-launcher-host-') as temp:
            output = args.output.resolve() if args.output else Path(temp)
            exe = compile_host(output / 'host')
            print('unity typecheck:', unity_typecheck(output / 'typecheck'))
            if not args.no_selftest:
                selftest(exe)
            version = source_version()
            if args.unity:
                build_mac(output, version)
            if args.unity_windows_smoke:
                windows_smoke(output)
    except (LauncherBuildError, OSError, subprocess.SubprocessError) as error:
        print('MAC LAUNCHER FAILED:', error, file=sys.stderr)
        return 1
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
