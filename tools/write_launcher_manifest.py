#!/usr/bin/env python3
"""Write migration/launcher.json from a built BlueMapLauncher.exe, for the launcher release.

The launcher (2.0 and newer) reads this file to replace itself: it downloads packageUrl, checks the size and SHA256 written
here and that the program really is launcherVersion, and only then swaps it in. The same version is written into
migration/news.json (launcherVersion) so 1.x launchers show their "download a newer launcher" link; skip that with --no-news.

Run it on the exact file that is uploaded to the release launcher-v<version> (the tool refuses an exe whose own version is not
<version>). Upload the release asset first, then push launcher.json and news.json, so no launcher is ever sent to a missing file.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'launcher/BlueMapLauncher.cs'
PREFIX = 'https://github.com/sjorswakka-sketch/bluemap/releases/download/'
NAME = 'BlueMapLauncher.exe'
MAXIMUM_BYTES = 20 * 1024 * 1024


def exe_version(data: bytes) -> str | None:
    """The launcher's own version, read from the version resource the compiler writes (AssemblyVersion), without running it."""
    key = 'Assembly Version'.encode('utf-16-le') + b'\x00\x00'
    at = data.find(key)
    if at < 0:
        return None
    at += len(key)
    while at % 2 or data[at:at + 2] == b'\x00\x00':  # padding to the next 32-bit boundary
        at += 1
    end = at
    while end + 1 < len(data) and data[end:end + 2] != b'\x00\x00':
        end += 2
    value = data[at:end].decode('utf-16-le', errors='replace')
    parts = value.split('.')
    while len(parts) > 3 and parts[-1] == '0':
        parts.pop()
    return '.'.join(parts)


def manifest_for(exe: Path, version: str) -> dict:
    data = exe.read_bytes()
    if data[:2] != b'MZ':
        raise ValueError(str(exe) + ' is not a Windows program')
    if not 0 < len(data) <= MAXIMUM_BYTES:
        raise ValueError(str(exe) + ' is larger than the launcher may be')
    if not re.fullmatch(r'[0-9]+\.[0-9]+\.[0-9]+', version):
        raise ValueError('The version must look like 2.0.0')
    found = re.search(r'LauncherVersion = "([0-9.]+)"', SOURCE.read_text(encoding='utf-8'))
    if found is None or found.group(1) != version:
        raise ValueError('The source says launcher ' + (found.group(1) if found else '?') + ', not ' + version)
    # The exe itself must be that version too: a list naming a stale or other build makes every 2.x launcher download and refuse it.
    built = exe_version(data)
    if built != version:
        raise ValueError(str(exe) + ' is launcher ' + (built or '?') + ', not ' + version + '; build it again from this source')
    return {'schemaVersion': 1, 'launcherVersion': version, 'packageName': NAME,
            'packageUrl': PREFIX + 'launcher-v' + version + '/' + NAME,
            'packageSha256': hashlib.sha256(data).hexdigest(), 'packageBytes': len(data)}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--exe', type=Path, required=True)
    parser.add_argument('--version', required=True)
    parser.add_argument('--output', type=Path, default=ROOT / 'migration/launcher.json')
    parser.add_argument('--news', type=Path, default=ROOT / 'migration/news.json')
    parser.add_argument('--no-news', action='store_true')
    args = parser.parse_args()
    try:
        manifest = manifest_for(args.exe, args.version)
    except (OSError, ValueError) as error:
        print('LAUNCHER MANIFEST FAILED:', error, file=sys.stderr)
        return 1
    args.output.write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8', newline='\n')
    print('Wrote', args.output, manifest['launcherVersion'], manifest['packageBytes'], 'bytes', manifest['packageSha256'])
    if not args.no_news:
        text = args.news.read_bytes().decode('utf-8')
        changed, count = re.subn(r'"launcherVersion": "[^"]*"', '"launcherVersion": "' + args.version + '"', text, count=1)
        if count != 1:
            print('LAUNCHER MANIFEST FAILED: no launcherVersion in', args.news, file=sys.stderr)
            return 1
        args.news.write_bytes(changed.encode('utf-8'))
        print('Set launcherVersion', args.version, 'in', args.news)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
