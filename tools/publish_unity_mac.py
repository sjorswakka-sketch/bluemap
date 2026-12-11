#!/usr/bin/env python3
"""Publish one Mac game build (from tools/build_unity_mac.py) as its own GitHub pre-release in this repository.

    python tools/publish_unity_mac.py --build <mac build folder>                         # dry run: checks only, no network
    python tools/publish_unity_mac.py --build <folder> --publish --output <report.json>  # GH_TOKEN must be set

The release is tag unity-phase<NN>-mac-preview-<sha8>, title "Unity 0.75 — Mac-versie (Apple Silicon en Intel)", and holds
exactly three files: the macOS zip, SHA256SUMS.txt and receipt.json. It is a pre-release and never becomes "Latest", so the
launcher link releases/latest/download/... keeps pointing at the launcher release.

Publishing goes draft -> upload -> download every file back and compare SHA256 -> publish. A published release or asset is
never replaced. The build must come from a clean, pushed commit (a build made with --allow-uncommitted is refused).
Afterwards run tools/write_mac_preview_manifest.py to write migration/preview-mac.json from the published release.
The Windows release and its lists are not touched.
"""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from mac_release import (BRANCH, LATEST_PREFIX, LAUNCHER_NAME, REPO, GitHub, ReleaseError, asset_rows, branch_contains,  # noqa: E402
                         check_app_zip, file_digest, game_package_name, game_tag, game_title, plist_value, publish_release,
                         require, short_version, write_new_json)

AGENT = 'BlueMap-Mac-Publisher'
GUIDE = 'https://github.com/' + REPO + '/blob/' + BRANCH + '/launcher-mac/LEESMIJ.md'


def game_body(identity: dict, package: dict) -> str:
    short = short_version(identity['previewVersion'])
    source = identity['sourceCommit']
    return (
        f'**BlueMap Quest {short} voor de Mac** (Apple Silicon en Intel, macOS 12 of nieuwer)\n\n'
        f'Speel je op een Mac? Gebruik de Mac-launcher: [{LAUNCHER_NAME}]({LATEST_PREFIX}{LAUNCHER_NAME}). '
        f'Die haalt deze versie op, controleert hem, start hem en werkt hem later vanzelf bij. [Uitleg]({GUIDE}).\n\n'
        f'Liever zonder launcher? Pak `{package["file"]}` uit, zet `BlueMapQuest.app` in de map Apps en open hem de eerste keer met '
        f'rechtsklik > Open. Op macOS 15 en nieuwer: Systeeminstellingen > Privacy en beveiliging > Open toch.\n\n'
        f'Nieuw: deze Mac-versie is nog niet getest op een echte Mac. Het spel is hetzelfde als de Windows-versie {short}. '
        f'Ondertekend zonder Apple-ontwikkelaarsaccount (ad hoc). Meld wat je ziet via [Issues](https://github.com/{REPO}/issues).\n\n'
        f'Bron `{source}`. ZIP: {package["bytes"]:,} bytes, SHA256 `{package["sha256"]}`.\n\n'
        f'---\n\n'
        f'**BlueMap Quest {short} for the Mac** (Apple Silicon and Intel, macOS 12 or newer)\n\n'
        f'Playing on a Mac? Use the Mac launcher: [{LAUNCHER_NAME}]({LATEST_PREFIX}{LAUNCHER_NAME}). '
        f'It fetches this version, checks it, starts it and keeps it up to date.\n\n'
        f'Without the launcher: unzip `{package["file"]}`, move `BlueMapQuest.app` to Applications and open it the first time with '
        f'right-click > Open. On macOS 15 and newer: System Settings > Privacy & Security > Open Anyway.\n\n'
        f'New: this Mac version has not been tested on a real Mac yet. The game is the same as the Windows version {short}. '
        f'Signed without an Apple developer account (ad hoc).\n')


def read_sums(path: Path) -> dict[str, str]:
    sums = {}
    for line in path.read_text(encoding='utf-8').splitlines():
        if not line.strip():
            continue
        found = re.fullmatch(r'([0-9a-f]{64}) [ *]?(\S+)', line.strip())
        require(found is not None and found.group(2) not in sums, 'SHA256SUMS.txt has a line it cannot read: ' + line)
        sums[found.group(2)] = found.group(1)
    return sums


def check_build(build: Path) -> dict:
    """Everything that can be checked without the network. Returns the plan; plan['blockers'] lists what stops publishing."""
    receipt_path = build / 'receipt.json'
    require(receipt_path.is_file(), 'No receipt.json in ' + str(build))
    receipt = json.loads(receipt_path.read_bytes())
    identity = receipt.get('identity')
    require(receipt.get('kind') == 'bluemap.mac-build' and receipt.get('schemaVersion') == 1 and receipt.get('success') is True,
            'receipt.json is not a successful Mac build receipt')
    require(isinstance(identity, dict) and identity.get('target') == 'StandaloneOSX' and type(identity.get('phase')) is int,
            'The receipt is not for the macOS target')
    source = identity.get('sourceCommit', '')
    require(re.fullmatch('[0-9a-f]{40}', source) is not None and receipt.get('sourceCommit') == source, 'The receipt has no clear source commit')
    require(identity.get('previewVersion') == receipt.get('previewVersion') and identity.get('phase') == receipt.get('phase'),
            'The receipt contradicts its own identity')
    require({'arm64', 'x86_64'} <= set(receipt.get('archs', [])), 'The build is not universal (arm64 and x86_64)')
    require(receipt.get('scriptingBackend') == 'Mono' and receipt.get('graphicsApi') == 'Metal', 'The build is not Mono with Metal')
    signature = receipt.get('signature', {})
    require(signature.get('mode') == 'ad-hoc' and signature.get('signed') is True and signature.get('verified') is True,
            'The app is not ad-hoc signed and verified')
    require(receipt.get('gameStarted') is False and receipt.get('rawLogsPublished') is False, 'The receipt says the game ran or logs went public')
    package = receipt.get('zip', {})
    name = game_package_name(identity)
    require(package.get('file') == name, 'The zip is not named ' + name)
    path = build / name
    require(path.is_file() and not path.is_symlink(), 'The zip is missing: ' + str(path))
    require(path.stat().st_size == package.get('bytes') and file_digest(path) == package.get('sha256'), 'The zip differs from its receipt')
    inside = check_app_zip(path, 'BlueMapQuest/BlueMapQuest.app/', 'BlueMapQuest/BlueMapQuest.app/Contents/MacOS/BlueMapQuest')
    require(plist_value(inside['infoPlist'], 'CFBundleIdentifier') == 'nl.bluemap.quest', 'The app is not nl.bluemap.quest')
    require(plist_value(inside['infoPlist'], 'CFBundleShortVersionString') == identity['previewVersion'], 'The app has another version')
    sums_path = build / 'SHA256SUMS.txt'
    require(sums_path.is_file(), 'SHA256SUMS.txt is missing')
    receipt_sha = file_digest(receipt_path)
    require(read_sums(sums_path) == {name: package['sha256'], 'receipt.json': receipt_sha},
            'SHA256SUMS.txt does not name exactly the zip and receipt.json with their checksums')
    files = {}
    for asset_name, asset_path in ((name, path), ('SHA256SUMS.txt', sums_path), ('receipt.json', receipt_path)):
        files[asset_name] = (asset_path, asset_path.stat().st_size, file_digest(asset_path))
    blockers = []
    if receipt.get('sourceTreeClean') is not True:
        blockers.append('the build was made with uncommitted files (sourceTreeClean false: '
                        + ', '.join(receipt.get('uncommittedInputs', [])[:6]) + '); commit, push and build again')
    return {'tag': game_tag(identity), 'title': game_title(identity['previewVersion']), 'identity': identity, 'package': package,
            'receiptSha256': receipt_sha, 'files': files, 'blockers': blockers, 'body': game_body(identity, package)}


def publish(plan: dict, api, output: Path, log=print) -> dict:
    require(not plan['blockers'], 'Not publishable: ' + '; '.join(plan['blockers']))
    source = plan['identity']['sourceCommit']
    branch_contains(api, source)
    release, final = publish_release(api, tag=plan['tag'], commit=source, name=plan['title'], body=plan['body'],
                                     files=plan['files'], prerelease=True, log=log)
    result = {'schemaVersion': 1, 'kind': 'bluemap.mac-publication', 'success': True, 'releaseTag': plan['tag'],
              'releaseUrl': release['html_url'], 'releaseTitle': plan['title'], 'sourceCommit': source,
              'previewVersion': plan['identity']['previewVersion'], 'prerelease': True, 'publishedFromDraft': True,
              'verifiedByDownload': True, 'assets': asset_rows(final)}
    write_new_json(output, result)
    return result


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--build', required=True, type=Path, help='output folder of tools/build_unity_mac.py')
    parser.add_argument('--publish', action='store_true', help='really publish (needs GH_TOKEN); without it nothing leaves this PC')
    parser.add_argument('--output', type=Path, help='new file for the publication report (required with --publish)')
    parser.add_argument('--show-body', action='store_true', help='print the release text')
    args = parser.parse_args()
    try:
        plan = check_build(args.build)
        print('Release:', plan['tag'], '-', plan['title'])
        for asset_name, (_, size, sha) in plan['files'].items():
            print('  asset', asset_name, size, 'bytes', sha)
        if args.show_body:
            print('\n' + plan['body'])
        for blocker in plan['blockers']:
            print('BLOCKER:', blocker)
        if not args.publish:
            if plan['blockers']:
                print('MAC RELEASE CHECKED, NOT PUBLISHABLE YET; no API called')
                return 2
            print('MAC RELEASE VALIDATED; dry run, no API called')
            return 0
        require(args.output is not None and not args.output.exists(), '--output must name a new file')
        token = os.environ.get('GH_TOKEN', '')
        require(bool(token), 'Set GH_TOKEN in the environment to publish')
        result = publish(plan, GitHub(token, AGENT), args.output)
        print('MAC RELEASE PUBLISHED', result['releaseUrl'])
        return 0
    except (OSError, ValueError, KeyError, ReleaseError) as error:
        print('MAC RELEASE FAILED:', error, file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
