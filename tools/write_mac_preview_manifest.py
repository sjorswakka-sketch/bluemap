#!/usr/bin/env python3
"""Write migration/preview-mac.json (the Mac launcher's version list) from a published Mac release.

    python tools/write_mac_preview_manifest.py --build <mac build folder> --publication <report of publish_unity_mac.py>
    python tools/write_mac_preview_manifest.py --build <mac build folder> --from-github      # reads the public release, no token

Both ways check that the release is the one of this build: tag unity-phase<NN>-mac-preview-<sha8>, the zip and receipt.json
with the same size and SHA256 as the local files, and the download address exactly that release asset. The list is then checked
with the same rules as the Mac launcher (launcher-mac/Assets/Launcher/MacLauncherCore.cs ParseManifest) before it is written.

--update-docs also points the Mac row of migration/DOWNLOADS.md at this release. migration/preview.json (Windows) is never read
for writing or changed. Run this only after the release is published, then commit and push preview-mac.json.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from mac_release import (PREFIX, ROOT, ReleaseError, file_digest, game_package_name, game_tag, mac_manifest_problems,  # noqa: E402
                         public_release, require, short_version)

AGENT = 'BlueMap-Mac-Manifest'
DOWNLOADS_ROW = '| De Mac-versie (nieuw) |'


def release_from_github(tag: str) -> dict:
    release = public_release(tag, AGENT)
    require(release is not None, 'Release ' + tag + ' is not published (or not public)')
    require(release.get('draft') is False and release.get('prerelease') is True, 'Release ' + tag + ' is a draft or not a pre-release')
    return {'success': True, 'releaseTag': release['tag_name'], 'releaseUrl': release['html_url'],
            'assets': [{'name': a['name'], 'bytes': a['size'], 'sha256': (a.get('digest') or '').removeprefix('sha256:'),
                        'url': a['browser_download_url']} for a in release.get('assets', [])]}


def manifest_for(build: Path, publication: dict) -> dict:
    receipt_path = build / 'receipt.json'
    receipt = json.loads(receipt_path.read_bytes())
    identity = receipt['identity']
    require(receipt.get('kind') == 'bluemap.mac-build' and receipt.get('success') is True and identity.get('target') == 'StandaloneOSX',
            'Not a successful Mac build receipt')
    require(receipt.get('sourceTreeClean') is True, 'This build was made with uncommitted files; it is never published')
    package = receipt['zip']
    name = game_package_name(identity)
    tag = game_tag(identity)
    require(package['file'] == name, 'The zip is not named ' + name)
    require(publication.get('success') is True and publication.get('releaseTag') == tag, 'The publication is not release ' + tag)
    require(publication.get('sourceCommit', identity['sourceCommit']) == identity['sourceCommit'], 'The publication names another commit')
    assets = {row['name']: row for row in publication['assets']}
    require(len(assets) == len(publication['assets']) and set(assets) == {name, 'SHA256SUMS.txt', 'receipt.json'},
            'The release must hold exactly the zip, SHA256SUMS.txt and receipt.json')
    zip_row, receipt_row = assets[name], assets['receipt.json']
    require(zip_row['bytes'] == package['bytes'] and zip_row['sha256'] == package['sha256'], 'The released zip differs from this build')
    require(zip_row['url'] == PREFIX + tag + '/' + name, 'The released zip is not at its release address')
    require(receipt_row['sha256'] == file_digest(receipt_path) and receipt_row['url'] == PREFIX + tag + '/receipt.json',
            'The released receipt.json differs from this build')
    local = build / name
    if local.exists():
        require(local.stat().st_size == package['bytes'] and file_digest(local) == package['sha256'], 'The local zip differs from its receipt')
    manifest = {'schemaVersion': 1, 'phase': identity['phase'], 'previewVersion': identity['previewVersion'], 'platform': 'macOS-universal',
                'releaseTag': tag, 'releaseUrl': publication['releaseUrl'], 'sourceCommit': identity['sourceCommit'],
                'inputFingerprint': identity['inputFingerprint'], 'packageName': name, 'packageUrl': zip_row['url'],
                'packageSha256': package['sha256'], 'packageBytes': package['bytes'],
                'receiptUrl': receipt_row['url'], 'receiptSha256': receipt_row['sha256']}
    problems = mac_manifest_problems(manifest)
    require(not problems, 'The Mac launcher would refuse this list: ' + '; '.join(problems))
    require(manifest['releaseUrl'] == 'https://github.com/sjorswakka-sketch/bluemap/releases/tag/' + tag, 'Unexpected release address')
    return manifest


def update_downloads(path: Path, manifest: dict) -> None:
    """Point the one Mac row of DOWNLOADS.md at this release. The Windows rows are left exactly as they are."""
    text = path.read_bytes().decode('utf-8')
    require(text.count(DOWNLOADS_ROW) == 1, 'DOWNLOADS.md must have exactly one row starting ' + DOWNLOADS_ROW)
    start = text.index(DOWNLOADS_ROW)
    end = text.index('\n', start)
    row = text[start:end]
    cells = row.split(' | ')
    require(len(cells) == 3, 'The Mac row of DOWNLOADS.md must have three cells')
    label = 'Unity ' + short_version(manifest['previewVersion']) + ' voor Mac — ' + manifest['sourceCommit'][:8]
    cells[1] = '[' + label + '](' + manifest['releaseUrl'] + ')'
    path.write_bytes((text[:start] + ' | '.join(cells) + text[end:]).encode('utf-8'))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--build', required=True, type=Path)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument('--publication', type=Path, help='report written by tools/publish_unity_mac.py --publish')
    source.add_argument('--from-github', action='store_true', help='read the published release from GitHub (no token)')
    parser.add_argument('--output', type=Path, default=ROOT / 'migration/preview-mac.json')
    parser.add_argument('--update-docs', action='store_true', help='also point the Mac row of migration/DOWNLOADS.md at this release')
    parser.add_argument('--downloads', type=Path, default=ROOT / 'migration/DOWNLOADS.md')
    args = parser.parse_args()
    try:
        require(args.output.name != 'preview.json', 'preview.json is the Windows list; the Mac list is preview-mac.json')
        if args.publication:
            publication = json.loads(args.publication.read_bytes())
        else:
            identity = json.loads((args.build / 'receipt.json').read_bytes())['identity']
            publication = release_from_github(game_tag(identity))
        manifest = manifest_for(args.build, publication)
        args.output.write_bytes((json.dumps(manifest, ensure_ascii=False, indent=2) + '\n').encode('utf-8'))
        print('Wrote', args.output, manifest['previewVersion'], manifest['packageBytes'], 'bytes', manifest['packageSha256'])
        if args.update_docs:
            update_downloads(args.downloads, manifest)
            print('Pointed the Mac row of', args.downloads, 'at', manifest['releaseUrl'])
        return 0
    except (OSError, ValueError, KeyError, ReleaseError) as error:
        print('MAC MANIFEST FAILED:', error, file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
