#!/usr/bin/env python3
"""Publish the Mac launcher (BlueMapLauncher-Mac.zip) in this repository, next to the Windows launcher.

    python tools/publish_mac_launcher.py --zip <launcher build>/BlueMapLauncher-Mac.zip              # dry run, no network
    python tools/publish_mac_launcher.py --zip <zip> --publish --output <report.json>              # GH_TOKEN must be set
    python tools/publish_mac_launcher.py --zip <zip> --attach-only --publish --output <report.json>

Two places, one file:
1. Its own pre-release launcher-mac-v<version>. That exact address is what migration/launcher-mac.json names and the only one
   a Mac launcher accepts for updating itself. Being a pre-release, it never becomes "Latest".
2. A copy on the current "Latest" release, which is the Windows launcher release launcher-v<x.y.z>, so the stable link
   https://github.com/sjorswakka-sketch/bluemap/releases/latest/download/BlueMapLauncher-Mac.zip works next to
   .../latest/download/BlueMapLauncher.exe. After every new Windows launcher release, run again with --attach-only.

Each upload goes draft (for 1) -> upload -> download back and compare SHA256 -> publish. Nothing published is replaced, except that
--replace-old-copy may swap an older BlueMapLauncher-Mac.zip on the Latest release; without it an older copy stays (it updates
itself on first start) and the tool says so. The Windows launcher's own files and lists are never touched.
The zip must come with the receipt.json that tools/build_mac_launcher.py --unity writes next to it: same SHA256 and size, built
from a clean source tree, and the release tag points at exactly that source commit (--commit may only repeat it). Every Mac
launcher updates itself to what is published here, so a build from edited or uncommitted files is never published.
Afterwards: python tools/write_mac_launcher_manifest.py --zip <zip>, then commit and push migration/launcher-mac.json and news.json.
"""
from __future__ import annotations

import argparse
import json
import os
import re
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from mac_release import (BRANCH, LATEST_PREFIX, LAUNCHER_NAME, LAUNCHER_RELEASE_PREFIX, REPO, ROOT, WINDOWS_LAUNCHER_TAG,  # noqa: E402
                         GitHub, ReleaseError, asset_matches, asset_rows, branch_contains, file_digest, find_release, public_download,
                         publish_release, require, source_launcher_version, tag_commit, verify_by_download, write_new_json)
from write_mac_launcher_manifest import manifest_for  # noqa: E402

AGENT = 'BlueMap-Mac-Launcher-Publisher'
GUIDE = 'https://github.com/' + REPO + '/blob/' + BRANCH + '/launcher-mac/LEESMIJ.md'


def launcher_title(version: str) -> str:
    return 'Mac-launcher ' + version + ' (Apple Silicon en Intel)'


def launcher_body(version: str, sha: str, size: int) -> str:
    return (
        f'**BlueMap Quest-launcher {version} voor de Mac** (Apple Silicon en Intel, macOS 12 of nieuwer)\n\n'
        f'Download altijd de nieuwste via [{LAUNCHER_NAME}]({LATEST_PREFIX}{LAUNCHER_NAME}). Pak hem uit, zet `BlueMapLauncher.app` '
        f'in de map Apps en open hem de eerste keer met rechtsklik > Open. Op macOS 15 en nieuwer: Systeeminstellingen > '
        f'Privacy en beveiliging > Open toch. Daarna haalt de launcher de game op en werkt hij zichzelf en de game vanzelf bij. '
        f'[Uitleg]({GUIDE}).\n\n'
        f'Nieuw: nog niet getest op een echte Mac. Ondertekend zonder Apple-ontwikkelaarsaccount (ad hoc). Deze release is het adres '
        f'waar Mac-launchers hun update ophalen. Voor Windows is er `BlueMapLauncher.exe`.\n\n'
        f'`{LAUNCHER_NAME}`: {size:,} bytes, SHA256 `{sha}`.\n\n'
        f'---\n\n'
        f'**BlueMap Quest launcher {version} for the Mac** (Apple Silicon and Intel, macOS 12 or newer)\n\n'
        f'Always get the newest via [{LAUNCHER_NAME}]({LATEST_PREFIX}{LAUNCHER_NAME}). Unzip it, move `BlueMapLauncher.app` to '
        f'Applications and open it the first time with right-click > Open. On macOS 15 and newer: System Settings > Privacy & Security > '
        f'Open Anyway. New: not yet tested on a real Mac.\n')


def read_receipt(zip_path: Path, version: str, manifest: dict) -> dict:
    """The build receipt next to the zip (tools/build_mac_launcher.py --unity): it must describe exactly this zip."""
    path = zip_path.parent / 'receipt.json'
    require(path.is_file(), 'No receipt.json next to ' + str(zip_path) + '; build with tools/build_mac_launcher.py --unity')
    receipt = json.loads(path.read_bytes())
    require(isinstance(receipt, dict) and receipt.get('kind') == 'bluemap.mac-launcher-build' and receipt.get('schemaVersion') == 1
            and receipt.get('success') is True, 'receipt.json is not a successful Mac launcher build receipt')
    require(receipt.get('launcherVersion') == version, 'The receipt is for launcher ' + str(receipt.get('launcherVersion')) + ', not ' + version)
    require(re.fullmatch('[0-9a-f]{40}', str(receipt.get('sourceCommit', ''))) is not None, 'The receipt has no clear source commit')
    package = receipt.get('zip', {})
    require(isinstance(package, dict) and package.get('file') == LAUNCHER_NAME and package.get('sha256') == manifest['packageSha256']
            and package.get('bytes') == manifest['packageBytes'], 'The zip differs from its receipt')
    return receipt


def plan_for(zip_path: Path, commit: str | None) -> dict:
    """Everything checked without the network. plan['blockers'] lists what stops publishing (a dry run still reports)."""
    version = source_launcher_version()
    manifest = manifest_for(zip_path, version, version)
    receipt = read_receipt(zip_path, version, manifest)
    source = receipt['sourceCommit']
    require(commit is None or commit == source, '--commit ' + str(commit)[:8] + ' is not the commit the launcher was built from (' + source[:8] + ')')
    blockers = []
    if receipt.get('sourceTreeClean') is not True:
        blockers.append('the launcher was built with uncommitted files (sourceTreeClean false: '
                        + ', '.join(receipt.get('uncommittedInputs', [])[:6]) + '); commit, push and build again')
    tag = LAUNCHER_RELEASE_PREFIX + version
    files = {LAUNCHER_NAME: (zip_path, manifest['packageBytes'], manifest['packageSha256'])}
    return {'version': version, 'tag': tag, 'title': launcher_title(version), 'commit': source, 'manifest': manifest, 'files': files,
            'blockers': blockers, 'body': launcher_body(version, manifest['packageSha256'], manifest['packageBytes'])}


def windows_latest(api) -> tuple[dict, list]:
    """The Latest release, which must be a published Windows launcher release launcher-v<x.y.z> holding BlueMapLauncher.exe."""
    latest = api.call('GET', '/releases/latest')
    require(latest is not None and WINDOWS_LAUNCHER_TAG.fullmatch(latest.get('tag_name', '')) is not None and not latest.get('draft'),
            'The Latest release is not a Windows launcher release launcher-v<x.y.z>; fix that first')
    assets = api.call('GET', '/releases/' + str(latest['id']) + '/assets?per_page=100') or []
    require('BlueMapLauncher.exe' in {asset['name'] for asset in assets}, 'The Latest release has no BlueMapLauncher.exe')
    return latest, assets


def attach_to_latest(api, plan: dict, replace_old: bool, log=print) -> dict:
    """Put the same zip on the Latest release, which must be a Windows launcher release holding BlueMapLauncher.exe."""
    path, size, sha = plan['files'][LAUNCHER_NAME]
    latest, assets = windows_latest(api)
    names = {asset['name']: asset for asset in assets}
    old = names.get(LAUNCHER_NAME)
    if old is not None and asset_matches(old, size, sha):
        log('Latest release ' + latest['tag_name'] + ' already holds this ' + LAUNCHER_NAME)
        verify_by_download(api, old, size, sha, log)
        return {'tag': latest['tag_name'], 'state': 'already-there'}
    if old is not None:
        if not replace_old:
            log('Latest release ' + latest['tag_name'] + ' holds an older ' + LAUNCHER_NAME + '; kept (it updates itself). '
                'Use --replace-old-copy to swap it.')
            return {'tag': latest['tag_name'], 'state': 'older-copy-kept'}
        # Check the local file before the old copy goes: from here until the upload is checked the stable link gives 404.
        require(file_digest(path) == sha and path.stat().st_size == size, LAUNCHER_NAME + ' changed; the older copy was kept')
        api.call('DELETE', '/releases/assets/' + str(int(old['id'])))
        log('Removed the older ' + LAUNCHER_NAME + ' from ' + latest['tag_name'])
    try:
        require(file_digest(path) == sha, LAUNCHER_NAME + ' changed just before the upload')
        asset = api.upload(latest, LAUNCHER_NAME, path)
        require(asset_matches(asset, size, sha), 'Uploaded copy differs from the local file')
        verify_by_download(api, asset, size, sha, log)
    except (OSError, ReleaseError):
        if old is not None:
            log('RECOVER: the stable link ' + LATEST_PREFIX + LAUNCHER_NAME + ' is broken until a good copy is on ' + latest['tag_name']
                + '. Delete any bad ' + LAUNCHER_NAME + ' there by hand, then run again with --attach-only --publish '
                '(the Mac release ' + plan['tag'] + ' itself is complete and Mac launchers keep updating from it).')
        raise
    log('Copied ' + LAUNCHER_NAME + ' to the Latest release ' + latest['tag_name'])
    return {'tag': latest['tag_name'], 'state': 'replaced' if old is not None else 'added'}


def publish(plan: dict, api, output: Path, attach_only: bool, replace_old: bool, public_check=public_download, log=print) -> dict:
    require(not plan['blockers'], 'Not publishable: ' + '; '.join(plan['blockers']))
    path, size, sha = plan['files'][LAUNCHER_NAME]
    windows_latest(api)  # checked before anything is made, so a wrong Latest stops the whole run
    if attach_only:
        release = find_release(api, plan['tag'])
        require(release is not None and not release['draft'], 'Release ' + plan['tag'] + ' is not published yet; publish it first')
        assets = api.call('GET', '/releases/' + str(release['id']) + '/assets?per_page=100') or []
        require(len(assets) == 1 and assets[0]['name'] == LAUNCHER_NAME and asset_matches(assets[0], size, sha),
                'Release ' + plan['tag'] + ' does not hold exactly this ' + LAUNCHER_NAME)
        final = assets
    else:
        branch_contains(api, plan['commit'])
        release, final = publish_release(api, tag=plan['tag'], commit=plan['commit'], name=plan['title'], body=plan['body'],
                                         files=plan['files'], prerelease=True, log=log)
    latest = attach_to_latest(api, plan, replace_old, log)
    public = None
    if latest['state'] != 'older-copy-kept':
        got_sha, got_size = public_check(LATEST_PREFIX + LAUNCHER_NAME, AGENT)
        require(got_sha == sha and got_size == size, 'The public latest link does not give this ' + LAUNCHER_NAME + ' yet')
        public = LATEST_PREFIX + LAUNCHER_NAME
        log('Public link verified: ' + public)
    result = {'schemaVersion': 1, 'kind': 'bluemap.mac-launcher-publication', 'success': True, 'launcherVersion': plan['version'],
              'releaseTag': plan['tag'], 'releaseUrl': release['html_url'], 'sourceCommit': tag_commit(api, plan['tag']),
              'prerelease': True, 'latestRelease': latest, 'latestLinkVerified': public, 'manifest': plan['manifest'],
              'assets': asset_rows(final)}
    write_new_json(output, result)
    return result


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--zip', type=Path, required=True, help='BlueMapLauncher-Mac.zip from tools/build_mac_launcher.py --unity')
    parser.add_argument('--commit', help='commit the release tag points at (default and only allowed value: the one in receipt.json); must be on the main branch on GitHub')
    parser.add_argument('--publish', action='store_true', help='really publish (needs GH_TOKEN); without it nothing leaves this PC')
    parser.add_argument('--attach-only', action='store_true', help='only copy the zip to the current Latest (Windows launcher) release')
    parser.add_argument('--replace-old-copy', action='store_true', help='swap an older BlueMapLauncher-Mac.zip on the Latest release')
    parser.add_argument('--output', type=Path, help='new file for the publication report (required with --publish)')
    args = parser.parse_args()
    try:
        plan = plan_for(args.zip, args.commit)
        print('Mac launcher', plan['version'], '->', plan['tag'], '-', plan['title'], '- source', plan['commit'][:8])
        print('  asset', LAUNCHER_NAME, plan['manifest']['packageBytes'], 'bytes', plan['manifest']['packageSha256'])
        print('  copy on the Latest release, stable link', LATEST_PREFIX + LAUNCHER_NAME)
        if plan['blockers']:
            for blocker in plan['blockers']:
                print('  BLOCKED:', blocker)
            print('MAC LAUNCHER RELEASE NOT READY; nothing published')
            return 2
        if not args.publish:
            print('MAC LAUNCHER RELEASE VALIDATED; dry run, no API called')
            return 0
        require(args.output is not None and not args.output.exists(), '--output must name a new file')
        token = os.environ.get('GH_TOKEN', '')
        require(bool(token), 'Set GH_TOKEN in the environment to publish')
        result = publish(plan, GitHub(token, AGENT), args.output, args.attach_only, args.replace_old_copy)
        print('MAC LAUNCHER PUBLISHED', result['releaseUrl'])
        return 0
    except (OSError, ValueError, KeyError, ReleaseError) as error:
        print('MAC LAUNCHER RELEASE FAILED:', error, file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
