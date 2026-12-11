#!/usr/bin/env python3
"""Write migration/launcher-mac.json from a built BlueMapLauncher-Mac.zip, for the Mac launcher release.

    python tools/write_mac_launcher_manifest.py --zip <launcher build>/BlueMapLauncher-Mac.zip [--version 1.0.0] [--no-news]

The Mac launcher reads this list to replace itself: it downloads packageUrl, which must be exactly
https://github.com/sjorswakka-sketch/bluemap/releases/download/launcher-mac-v<version>/BlueMapLauncher-Mac.zip, and checks the
size and SHA256 written here. The tool refuses a zip that is not that launcher version (Info.plist and
launcher-mac/Assets/Launcher/MacLauncherCore.cs must both say <version>), and checks the list with the launcher's own rules.

Unless --no-news, it also sets "macLauncherVersion" in migration/news.json, so a Mac launcher that cannot update itself shows its
"new launcher" link. The Windows key "launcherVersion" is left alone. migration/launcher.json (Windows) is never changed.

Order: upload the zip to release launcher-mac-v<version> first (tools/publish_mac_launcher.py), then commit and push these files.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from mac_release import (LAUNCHER_APP, LAUNCHER_BUNDLE_ID, LAUNCHER_NAME, LAUNCHER_PROGRAM, MAXIMUM_LAUNCHER_BYTES, ROOT,  # noqa: E402
                         ReleaseError, check_app_zip, launcher_download, launcher_manifest_problems, plist_value, require,
                         source_launcher_version)


def manifest_for(zip_path: Path, version: str, source_version: str) -> dict:
    require(re.fullmatch(r'[0-9]+\.[0-9]+\.[0-9]+', version) is not None, 'The version must look like 1.0.0')
    require(version == source_version, 'MacLauncherCore.cs says launcher ' + source_version + ', not ' + version)
    require(zip_path.name == LAUNCHER_NAME, 'The file must be named ' + LAUNCHER_NAME)
    data = zip_path.read_bytes()
    require(data[:4] == b'PK\x03\x04', str(zip_path) + ' is not a zip')
    require(0 < len(data) <= MAXIMUM_LAUNCHER_BYTES, 'The zip is larger than the Mac launcher accepts (300 MB)')
    inside = check_app_zip(zip_path, LAUNCHER_APP, LAUNCHER_PROGRAM)
    plist = inside['infoPlist']
    require(plist_value(plist, 'CFBundleIdentifier') == LAUNCHER_BUNDLE_ID, 'The app is not ' + LAUNCHER_BUNDLE_ID)
    built = plist_value(plist, 'CFBundleShortVersionString')
    require(built == version, 'The zip holds launcher ' + str(built) + ', not ' + version + '; build it again from this source')
    require(plist_value(plist, 'CFBundleExecutable') == 'BlueMapLauncher', 'The app does not start BlueMapLauncher')
    manifest = {'schemaVersion': 1, 'launcherVersion': version, 'packageName': LAUNCHER_NAME, 'packageUrl': launcher_download(version),
                'packageSha256': hashlib.sha256(data).hexdigest(), 'packageBytes': len(data)}
    problems = launcher_manifest_problems(manifest, source_version)
    require(not problems, 'The Mac launcher would refuse this list: ' + '; '.join(problems))
    return manifest


def set_news_version(path: Path, version: str) -> None:
    """Add or update "macLauncherVersion" right after "launcherVersion"; every other key and its order stay as they are."""
    news = json.loads(path.read_bytes())
    require(news.get('schemaVersion') == 1 and 'launcherVersion' in news, 'news.json is not schema 1 with launcherVersion')
    result = {}
    for key, value in news.items():
        if key == 'macLauncherVersion':
            continue
        result[key] = value
        if key == 'launcherVersion':
            result['macLauncherVersion'] = version
    path.write_bytes((json.dumps(result, ensure_ascii=False, indent=2) + '\n').encode('utf-8'))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--zip', type=Path, required=True)
    parser.add_argument('--version', help='defaults to LauncherVersion in MacLauncherCore.cs')
    parser.add_argument('--output', type=Path, default=ROOT / 'migration/launcher-mac.json')
    parser.add_argument('--news', type=Path, default=ROOT / 'migration/news.json')
    parser.add_argument('--no-news', action='store_true')
    args = parser.parse_args()
    try:
        require(args.output.name != 'launcher.json', 'launcher.json is the Windows list; the Mac list is launcher-mac.json')
        source_version = source_launcher_version()
        manifest = manifest_for(args.zip, args.version or source_version, source_version)
        args.output.write_bytes((json.dumps(manifest, indent=2) + '\n').encode('utf-8'))
        print('Wrote', args.output, manifest['launcherVersion'], manifest['packageBytes'], 'bytes', manifest['packageSha256'])
        if not args.no_news:
            set_news_version(args.news, manifest['launcherVersion'])
            print('Set macLauncherVersion', manifest['launcherVersion'], 'in', args.news)
        return 0
    except (OSError, ValueError, KeyError, ReleaseError) as error:
        print('MAC LAUNCHER MANIFEST FAILED:', error, file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
