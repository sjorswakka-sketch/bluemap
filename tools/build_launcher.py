#!/usr/bin/env python3
"""Build BlueMapLauncher.exe with the C# compiler that ships with Windows and prove its update rules on fake packages.

Nothing is downloaded and no real installation is touched: every test runs in its own new folder with a manifest and
packages made on the spot. The game is never started (--no-start). The self-update is proven on copies of the launcher in
that folder (--self-path); the launcher that runs the tests is never replaced and nothing is restarted.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import struct
import tempfile
import zipfile
import zlib

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'launcher/BlueMapLauncher.cs'
BANNER = ROOT / 'launcher/banner.png'
ICON = ROOT / 'launcher/icon.ico'
# The game's own style-2 art, built into the program: interface pieces, pixel font and banner (see launcher/ui.json and font.json).
ART = ('ui.png', 'ui.json', 'font-body.png', 'font-small.png', 'font.json')
FRAMEWORK = Path('C:/Windows/Microsoft.NET/Framework64/v4.0.30319')
REFERENCES = ('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.IO.Compression.dll',
              'System.IO.Compression.FileSystem.dll', 'System.Web.Extensions.dll')
PREFIX = 'https://github.com/sjorswakka-sketch/bluemap/releases/download/'


class LauncherBuildError(RuntimeError):
    pass


def require(condition, message):
    if not condition:
        raise LauncherBuildError(message)


def source_version(source: Path = SOURCE) -> str:
    found = re.search(r'LauncherVersion = "([0-9]+\.[0-9]+\.[0-9]+)"', source.read_text(encoding='utf-8'))
    require(found is not None, 'LauncherVersion is missing from the source')
    return found.group(1)


def window_size(source: Path = SOURCE) -> tuple[int, int]:
    """The window in game pixels, as the source lays it out."""
    found = re.search(r'ArtWidth = ([0-9]+), ArtHeight = ([0-9]+);', source.read_text(encoding='utf-8'))
    require(found is not None, 'The window size is missing from the source')
    return int(found.group(1)), int(found.group(2))


def png_pixels(path: Path) -> tuple[int, int, list[bytes]]:
    """Read an 8-bit RGB or RGBA PNG without extra libraries: width, height and one RGBA row per line."""
    data = path.read_bytes()
    require(data[:8] == b'\x89PNG\r\n\x1a\n', 'Not a PNG: ' + str(path))
    position, chunks, header = 8, [], None
    while position < len(data):
        length, kind = struct.unpack('>I4s', data[position:position + 8])
        body = data[position + 8:position + 8 + length]
        if kind == b'IHDR':
            header = struct.unpack('>IIBBBBB', body)
        elif kind == b'IDAT':
            chunks.append(body)
        position += 12 + length
    require(header is not None and header[2] == 8 and header[3] in (2, 6) and header[6] == 0, 'Unexpected PNG format')
    width, height, channels = header[0], header[1], 4 if header[3] == 6 else 3
    raw, stride, rows, previous = zlib.decompress(b''.join(chunks)), width * channels, [], bytearray(width * channels)
    for y in range(height):
        kind, line = raw[y * (stride + 1)], bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for i in range(stride):
            left = line[i - channels] if i >= channels else 0
            up, corner = previous[i], previous[i - channels] if i >= channels else 0
            if kind == 1:
                line[i] = (line[i] + left) & 255
            elif kind == 2:
                line[i] = (line[i] + up) & 255
            elif kind == 3:
                line[i] = (line[i] + (left + up) // 2) & 255
            elif kind == 4:
                guess = left + up - corner
                a, b, c = abs(guess - left), abs(guess - up), abs(guess - corner)
                line[i] = (line[i] + (left if a <= b and a <= c else up if b <= c else corner)) & 255
        rows.append(bytes(line) if channels == 4 else b''.join(bytes(line[i:i + 3]) + b'\xff' for i in range(0, stride, 3)))
        previous = line
    return width, height, rows


def build(output: Path, source: Path = SOURCE) -> Path:
    compiler = FRAMEWORK / 'csc.exe'
    require(compiler.is_file(), 'The Windows C# compiler is missing')
    output.mkdir(parents=True, exist_ok=True)
    exe = output / 'BlueMapLauncher.exe'
    command = [str(compiler), '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/warnaserror+', '/out:' + str(exe),
               '/win32icon:' + str(ICON), '/resource:' + str(BANNER) + ',banner.png', '/resource:' + str(ICON) + ',icon.ico']
    command += ['/resource:' + str(ROOT / 'launcher' / name) + ',' + name for name in ART]
    command += ['/reference:' + str(FRAMEWORK / name) for name in REFERENCES] + [str(source)]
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


def launch(exe: Path, *arguments: str, self_update: bool = False) -> tuple[int, str]:
    # Without its own --self-path a test launcher would look online for a newer launcher, so that is switched off there.
    switch = () if self_update else ('--no-self-update',)
    run = subprocess.run([str(exe), '--headless', '--no-start', '--english', *switch, *arguments], capture_output=True, text=True,
                         encoding='utf-8', errors='replace', timeout=120)
    return run.returncode, run.stdout + run.stderr


def launcher_manifest(folder: Path, version: str, exe_path: Path, **changes) -> Path:
    data = {'schemaVersion': 1, 'launcherVersion': version, 'packageName': 'BlueMapLauncher.exe', 'packageUrl': str(exe_path),
            'packageSha256': hashlib.sha256(exe_path.read_bytes()).hexdigest(), 'packageBytes': exe_path.stat().st_size}
    data.update(changes)
    path = folder / ('launcher-' + str(len(list(folder.glob('launcher-*')))) + '.json')
    path.write_text(json.dumps(data), encoding='utf-8')
    return path


def deny_writing(folder: Path, deny: bool) -> None:
    """Make one of the test's own folders unwritable for this user (like Program Files), and undo it again."""
    user = subprocess.run(['whoami'], capture_output=True, text=True, check=True).stdout.strip()
    change = ['/deny', user + ':(WD,AD)'] if deny else ['/remove:d', user]
    run = subprocess.run(['icacls', str(folder), *change], capture_output=True, text=True, encoding='utf-8', errors='replace')
    require(run.returncode == 0, 'icacls failed: ' + run.stdout + run.stderr)


def selfupdate_selftest(exe: Path, work: Path, v1: Path, source: Path) -> int:
    """Prove the self-update on copies of the launcher in the test's own folder."""
    checks = 0
    version = source_version(source)
    parts = version.split('.')
    bumped_version = '.'.join(parts[:-1] + [str(int(parts[-1]) + 1)])
    # A second launcher, identical except for its version: the 'newer launcher' on offer.
    bumped_source = work / 'bumped' / 'BlueMapLauncher.cs'
    bumped_source.parent.mkdir()
    text = source.read_text(encoding='utf-8')
    require(text.count('LauncherVersion = "' + version + '"') == 1, 'Cannot bump the launcher version')
    bumped_source.write_text(text.replace('LauncherVersion = "' + version + '"', 'LauncherVersion = "' + bumped_version + '"'), encoding='utf-8')
    offer = build(work / 'offer', bumped_source)
    original, newer = exe.read_bytes(), offer.read_bytes()
    require(original != newer, 'The bumped launcher is the same file')
    game = manifest(work, '1.0.0-test', v1)

    def place(name: str) -> Path:
        # The copy sits inside the test's own root (<name>/launcher/BlueMapLauncher.exe, root <name>): --self-path must be inside --root.
        folder = work / name / 'launcher'
        folder.mkdir(parents=True)
        target = folder / 'BlueMapLauncher.exe'
        shutil.copyfile(exe, target)
        return target

    def update(self_exe: Path, launcher_json: Path, expect: int, *needles: str, absent=(), runner: Path = exe, extra=()) -> str:
        nonlocal checks
        code, out = launch(runner, '--root', str(self_exe.parent.parent), '--manifest-file', str(game), '--launcher-manifest-file', str(launcher_json),
                           '--self-path', str(self_exe), *extra, self_update=True)
        require(code == expect and all(needle in out for needle in needles) and not any(word in out for word in absent),
                'Launcher self-update test failed: ' + str(needles) + '\n' + out)
        checks += 1
        return out

    def untouched(self_exe: Path, why: str) -> None:
        require(self_exe.is_file() and self_exe.read_bytes() == original, why + ': the launcher is missing or was changed')
        for leftover in ('.new', '.old'):
            require(not Path(str(self_exe) + leftover).exists(), why + ': ' + leftover + ' was left behind')

    # (a) A newer launcher is downloaded next to the program, checked, swapped in and restarted with --updated-from.
    a = place('self-a')
    out = update(a, launcher_manifest(work, bumped_version, offer), 0, 'self-update=restarting launcher=' + version + ' newest=' + bumped_version,
                 'restart=' + str(a) + ' ', '--updated-from ' + version, absent=('installed=',))
    require(a.read_bytes() == newer and Path(str(a) + '.old').read_bytes() == original and not Path(str(a) + '.new').exists(),
            'The newer launcher was not swapped in correctly\n' + out)
    # (d) The new launcher, started as the restart would, removes the old one, says it was updated and does not update again.
    out = update(a, launcher_manifest(work, bumped_version, offer), 0, 'launcher-updated=' + bumped_version, 'Launcher updated to ' + bumped_version,
                 'self-update=skipped', 'installed=1.0.0-test', runner=a, extra=('--updated-from', version))
    require(not Path(str(a) + '.old').exists() and a.read_bytes() == newer, 'The old launcher was not cleaned up\n' + out)
    # The restarted launcher says it is up (.ok), so the launcher it replaced knows it did not crash on start.
    require(Path(str(a) + '.ok').is_file(), 'The restarted launcher did not confirm its start\n' + out)
    # A leftover .old (and start note) from an earlier run is removed on the next normal start too, even with the self-update switched off.
    Path(str(a) + '.old').write_bytes(b'old launcher')
    code, out = launch(a, '--root', str(a.parent.parent), '--manifest-file', str(game), '--self-path', str(a))
    require(code == 0 and 'self-update=off' in out and not Path(str(a) + '.old').exists() and not Path(str(a) + '.ok').exists(),
            'A leftover .old was not cleaned up\n' + out)
    checks += 1
    # The swap went through but the new launcher does not start: the original goes back under its own name.
    r = place('self-r')
    update(r, launcher_manifest(work, bumped_version, offer), 0, 'self-update=fallback', 'does not start', 'installed=1.0.0-test', absent=('restart=',),
           extra=('--test-fail-restart',))
    untouched(r, 'Rollback after the swap')
    # Loop guard: a run started by an update never updates again, even when the list names something newer still.
    update(a, launcher_manifest(work, '99.0.0', offer), 0, 'self-update=skipped', 'installed=1.0.0-test', runner=a, extra=('--updated-from', version))
    require(a.read_bytes() == newer and not Path(str(a) + '.old').exists(), 'The loop guard let an update through')
    # (b) A wrong checksum: nothing is swapped, the download is removed, and the game update still runs.
    b = place('self-b')
    update(b, launcher_manifest(work, bumped_version, offer, packageSha256='0' * 64), 0, 'self-update=fallback', 'checksum', 'installed=1.0.0-test')
    untouched(b, 'Bad checksum')
    # The same failed launcher is not downloaded again on every start: for a day the player only gets the link.
    update(b, launcher_manifest(work, bumped_version, offer, packageSha256='0' * 64), 0, 'self-update=fallback', 'failed earlier today', 'installed=1.0.0-test',
           absent=('checksum',))
    require('failed earlier today' in (b.parent.parent / 'launcher.log').read_text(encoding='utf-8'), 'The skipped launcher update was not logged')
    untouched(b, 'Failed earlier today')
    update(b, launcher_manifest(work, bumped_version, offer, packageBytes=5), 0, 'self-update=fallback', 'installed=1.0.0-test')
    untouched(b, 'Wrong size')
    # A launcher whose real version is not the announced one is refused (this also stops update loops).
    update(b, launcher_manifest(work, '98.0.0', offer), 0, 'self-update=fallback', 'not the announced launcher', 'installed=1.0.0-test')
    untouched(b, 'Wrong version')
    # (c) Not newer: nothing happens at all.
    c = place('self-c')
    update(c, launcher_manifest(work, version, offer), 0, 'self-update=none launcher=' + version + ' newest=' + version, 'installed=1.0.0-test', absent=('restart=',))
    update(c, launcher_manifest(work, '1.9.9', offer), 0, 'self-update=none', 'installed=1.0.0-test', absent=('restart=',))
    untouched(c, 'Not newer')
    # (e) A folder the player may not write in (like Program Files): the old download link is the fallback, nothing changes.
    e = place('self-e')
    deny_writing(e.parent, True)
    try:
        update(e, launcher_manifest(work, bumped_version, offer), 0, 'self-update=fallback', 'not writable', 'installed=1.0.0-test')
    finally:
        deny_writing(e.parent, False)
    untouched(e, 'Read-only folder')
    # (f) A file that is not a program is refused, even with the right checksum and size.
    fake = work / 'fake' / 'BlueMapLauncher.exe'
    fake.parent.mkdir()
    fake.write_bytes(b'this is not a program at all')
    f = place('self-f')
    update(f, launcher_manifest(work, bumped_version, fake), 0, 'self-update=fallback', 'not the announced launcher', 'installed=1.0.0-test')
    untouched(f, 'Not a program')
    mz = work / 'fake-mz' / 'BlueMapLauncher.exe'
    mz.parent.mkdir()
    mz.write_bytes(b'MZ but not a .NET launcher')
    update(f, launcher_manifest(work, bumped_version, mz), 0, 'self-update=fallback', 'not a launcher', 'installed=1.0.0-test')
    untouched(f, 'Not a launcher')
    # Only this repository's release downloads are accepted outside tests, and a bad list is ignored.
    g = place('self-g')
    refused = 'does not point at the BlueMap Quest downloads'
    for changes, needle in (({'packageUrl': 'https://example.com/BlueMapLauncher.exe'}, refused),
                            ({'packageUrl': PREFIX + 'x/Other.exe'}, refused),
                            # Only the release of the announced version, written exactly; Windows would fold "..", "\\" and "%2e" into another repository.
                            ({'packageUrl': PREFIX + 'launcher-v9.9.9/BlueMapLauncher.exe'}, refused),
                            ({'packageUrl': PREFIX + '../../../../attacker/repo/releases/download/launcher-v' + bumped_version + '/BlueMapLauncher.exe'}, refused),
                            ({'packageUrl': PREFIX + '..\\..\\..\\..\\attacker/repo/releases/download/launcher-v' + bumped_version + '/BlueMapLauncher.exe'}, refused),
                            ({'packageUrl': PREFIX + '%2e%2e/%2e%2e/%2e%2e/%2e%2e/attacker/repo/releases/download/launcher-v' + bumped_version + '/BlueMapLauncher.exe'}, refused),
                            ({'packageUrl': PREFIX + 'launcher-v' + bumped_version + '/BlueMapLauncher.exe\n'}, refused),
                            ({'packageName': 'Other.exe'}, 'invalid name'), ({'launcherVersion': '../9'}, 'invalid name'),
                            ({'packageBytes': 30 * 1024 * 1024}, 'invalid checksum or size'), ({'schemaVersion': 2}, 'does not know')):
        update(g, launcher_manifest(work, bumped_version, offer, **changes), 0, 'self-update=none', needle, 'installed=1.0.0-test')
    untouched(g, 'Refused list')
    # The test switches cannot replace a real launcher.
    for arguments in (('--self-path', str(g)), ('--root', str(work / 'x'), '--test-fail-restart'), ('--root', str(work / 'x'), '--launcher-manifest-file', str(work / 'launcher-0.json'))):
        code, out = launch(exe, *arguments, self_update=True)
        require(code == 2 and 'needs --root' in out, 'A self-update test switch was accepted on its own\n' + out)
        checks += 1
    # --self-path may only name a copy inside the test's own root, never the player's launcher elsewhere.
    outside = work / 'x'
    code, out = launch(exe, '--root', str(outside), '--self-path', str(g), '--launcher-manifest-file', str(work / 'launcher-0.json'), self_update=True)
    require(code == 2 and 'must be inside --root' in out and not outside.exists(), 'A --self-path outside the root was accepted\n' + out)
    checks += 1
    # A copy to replace always comes with its own launcher list from disk, so a test never asks the internet.
    code, out = launch(exe, '--root', str(g.parent.parent), '--self-path', str(g), self_update=True)
    require(code == 2 and 'needs --launcher-manifest-file' in out, '--self-path was accepted without a launcher list from disk\n' + out)
    checks += 1
    # Any run with its own root leaves the running launcher alone, even when the caller forgets --no-self-update: nothing is fetched.
    alone = work / 'alone'
    code, out = launch(exe, '--root', str(alone), '--manifest-file', str(game), self_update=True)
    require(code == 0 and 'self-update=off' in out and 'installed=1.0.0-test' in out and exe.read_bytes() == original, 'A test root let the self-update run\n' + out)
    checks += 1
    # The release tool only writes a launcher list for an exe that really is that version (else every 2.x would download and refuse it).
    sys.path.insert(0, str(ROOT / 'tools'))
    import write_launcher_manifest
    require(write_launcher_manifest.manifest_for(exe, version)['packageSha256'] == hashlib.sha256(original).hexdigest(), 'The release tool refused the built launcher')
    try:
        write_launcher_manifest.manifest_for(offer, version)
    except ValueError as error:
        require('is launcher ' + bumped_version in str(error), 'The release tool gave the wrong reason: ' + str(error))
    else:
        raise LauncherBuildError('The release tool accepted an exe of another version')
    checks += 2
    return checks


def screenshot_selftest(exe: Path, work: Path, source: Path) -> int:
    """The window is drawn in the game's style at a whole zoom: a picture of it with made-up state, nothing installed or started."""
    checks = 0
    root, shots = work / 'shot-root', work / 'shots'
    shots.mkdir()
    wide, high = window_size(source)
    for language in ('--dutch', '--english'):
        picture = shots / ('window' + language + '.png')
        code, out = launch(exe, '--root', str(root), '--screenshot', str(picture), language)
        require(code == 0 and picture.is_file() and 'screenshot=' in out, 'The window picture was not made\n' + out)
        width, height, rows = png_pixels(picture)
        require((width, height) == (wide * 2, high * 2), 'The window picture has size ' + str((width, height)) + ', not ' + str((wide * 2, high * 2)))
        # Every game pixel is a clean 2x2 block of screen pixels: nearest neighbour, no smoothing, no blurred text.
        for y in range(0, height, 2):
            top, under = rows[y], rows[y + 1]
            require(top == under, 'The window picture is blurred in row ' + str(y))
            require(all(top[x:x + 4] == top[x + 4:x + 8] for x in range(0, len(top), 8)), 'The window picture is blurred in row ' + str(y))
        colours = {rows[y][x:x + 4] for y in range(0, height, 2) for x in range(0, len(rows[y]), 8)}
        for name, rgb in (('parchment', 'e6dac0'), ('paper', 'fbf4e2'), ('dark wood', '4c2e22'), ('ink', '2e1c18'), ('gold', 'dcac44')):
            require(bytes.fromhex(rgb) + b'\xff' in colours, 'The window picture misses the ' + name + ' of the game')
        checks += 1
    require(not (root / 'versions').exists() and not (root / 'current.txt').exists(), 'Making the window picture installed something')
    code, out = launch(exe, '--screenshot', str(shots / 'no-root.png'))
    require(code == 2 and 'needs --root' in out and not (shots / 'no-root.png').exists(), 'A window picture was made without its own root\n' + out)
    return checks + 1


def selftest(exe: Path, source: Path = SOURCE) -> int:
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
        # Windows folds "..", "\\" and "%2e" in an address into another repository, so those are refused as written.
        for sneaky in ('../../../../attacker/repo/releases/download/v1/', '..\\..\\..\\..\\attacker/repo/releases/download/v1/',
                       '%2e%2e/%2e%2e/%2e%2e/%2e%2e/attacker/repo/releases/download/v1/', './', 'v1/../v1/', '.hidden/'):
            run(manifest(work, '7.0.0-test', v1, packageUrl=PREFIX + sneaky + v1.name), 1, 'does not point at the BlueMap Quest downloads')
        run(manifest(work, '7.0.0-test', v1, packageUrl=PREFIX + 'v1/' + v1.name + '\n'), 1, 'does not point at the BlueMap Quest downloads')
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
        checks += screenshot_selftest(exe, work, source)
        checks += selfupdate_selftest(exe, work, v1, source)
    print('LAUNCHER OK: built and', checks, 'update rules proven on fake packages and launcher copies; nothing downloaded, game never started')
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
