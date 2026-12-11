"""Shared rules for the Mac releases: the list checks the Mac launcher makes, and a small, careful GitHub release client.

Used by tools/publish_unity_mac.py, tools/write_mac_preview_manifest.py, tools/write_mac_launcher_manifest.py and
tools/publish_mac_launcher.py. Nothing here touches the Windows release, its lists or its launcher.

The validators mirror launcher-mac/Assets/Launcher/MacLauncherCore.cs (ParseManifest, ParseLauncherManifest, ReleaseDownload,
SafeName): a list these tools write is a list the Mac launcher accepts.

The GitHub client only talks to api.github.com / uploads.github.com for this repository, never follows a redirect with the
token attached, and never replaces or deletes a published asset unless a caller asks for exactly that one asset by name.
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
import re
import stat
import urllib.error
import urllib.parse
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]
REPO = 'sjorswakka-sketch/bluemap'
BRANCH = 'claude/affectionate-mendel-vc1idx'
API = 'https://api.github.com/repos/' + REPO
UPLOADS = 'https://uploads.github.com/repos/' + REPO + '/'
PREFIX = 'https://github.com/' + REPO + '/releases/download/'
LATEST_PREFIX = 'https://github.com/' + REPO + '/releases/latest/download/'
CORE = ROOT / 'launcher-mac/Assets/Launcher/MacLauncherCore.cs'

GAME_SUFFIX = '-macOS-universal.zip'
GAME_RELEASE_PREFIX = 'unity-phase'
GAME_TOP = 'BlueMapQuest/BlueMapQuest.app/'
GAME_PROGRAM = GAME_TOP + 'Contents/MacOS/BlueMapQuest'
MAXIMUM_PACKAGE_BYTES = 600 * 1024 * 1024
LAUNCHER_NAME = 'BlueMapLauncher-Mac.zip'
LAUNCHER_APP = 'BlueMapLauncher.app/'
LAUNCHER_PROGRAM = LAUNCHER_APP + 'Contents/MacOS/BlueMapLauncher'
LAUNCHER_BUNDLE_ID = 'nl.bluemap.launcher'
LAUNCHER_RELEASE_PREFIX = 'launcher-mac-v'
MAXIMUM_LAUNCHER_BYTES = 300 * 1024 * 1024
WINDOWS_LAUNCHER_TAG = re.compile(r'launcher-v[0-9]+\.[0-9]+\.[0-9]+\Z')
LAUNCHER_KEYS = {'schemaVersion', 'launcherVersion', 'packageName', 'packageUrl', 'packageSha256', 'packageBytes'}


class ReleaseError(RuntimeError):
    pass


def require(ok, message: str) -> None:
    if not ok:
        raise ReleaseError(message)


def file_digest(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open('rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            digest.update(block)
    return digest.hexdigest()


# ------------------------------------------------------------------ the Mac launcher's own rules

def safe_name(text, limit: int) -> bool:
    """MacLauncherCore.SafeName: ASCII letters/digits, '.', '-', '_'; not empty, not too long, never starting with '.'."""
    if not isinstance(text, str) or not text or len(text) > limit:
        return False
    if any(not ((c.isalnum() and ord(c) < 128) or c in '._-') for c in text):
        return False
    return not text.startswith('.')


_RELEASE_URL = re.compile('^' + re.escape(PREFIX) + r'([A-Za-z0-9._-]+)/([A-Za-z0-9._-]+)\Z')


def release_download(url, file_name: str) -> bool:
    """MacLauncherCore.ReleaseDownload: exactly one release name and one file name of this repository, as written."""
    if not isinstance(url, str):
        return False
    match = _RELEASE_URL.match(url)
    return bool(match) and safe_name(match.group(1), 120) and match.group(2) == file_name


def whole(value) -> bool:
    return type(value) is int  # JSON true/false are not sizes


def hex64(value) -> bool:
    return isinstance(value, str) and re.fullmatch('[0-9a-f]{64}', value) is not None


def dotnet_version(text) -> bool:
    """System.Version.TryParse for what the launcher accepts: 2 to 4 numeric parts."""
    return isinstance(text, str) and re.fullmatch(r'[0-9]{1,9}(\.[0-9]{1,9}){1,3}', text) is not None


def mac_manifest_problems(manifest) -> list[str]:
    """Why the Mac launcher would refuse this migration/preview-mac.json (empty list: it accepts it)."""
    if not isinstance(manifest, dict):
        return ['the list is not a JSON object']
    problems = []
    if not whole(manifest.get('schemaVersion')) or manifest.get('schemaVersion') != 1:
        problems.append('schemaVersion must be 1')
    if not safe_name(manifest.get('previewVersion'), 40):
        problems.append('previewVersion is not a safe name')
    name = manifest.get('packageName')
    if not safe_name(name, 120) or not name.endswith(GAME_SUFFIX):
        problems.append('packageName must be a safe name ending in ' + GAME_SUFFIX)
    if not hex64(manifest.get('packageSha256')):
        problems.append('packageSha256 must be 64 lowercase hex digits')
    size = manifest.get('packageBytes')
    if not whole(size) or not 0 < size <= MAXIMUM_PACKAGE_BYTES:
        problems.append('packageBytes must be a whole number from 1 to 600 MB')
    if not release_download(manifest.get('packageUrl'), name):
        problems.append('packageUrl is not a download of this repository\'s releases named packageName')
    tag = manifest.get('releaseTag')
    if not safe_name(tag, 120) or not tag.startswith(GAME_RELEASE_PREFIX) or manifest.get('packageUrl') != PREFIX + str(tag) + '/' + str(name):
        problems.append('packageUrl must be exactly the asset packageName of release releaseTag (unity-phase...)')
    return problems


def launcher_manifest_problems(manifest, source_version: str | None = None) -> list[str]:
    """Why the Mac launcher would refuse this migration/launcher-mac.json (empty list: it accepts it)."""
    if not isinstance(manifest, dict):
        return ['the list is not a JSON object']
    problems = []
    if set(manifest) != LAUNCHER_KEYS:
        problems.append('the launcher list must hold exactly ' + ', '.join(sorted(LAUNCHER_KEYS)))
    if not whole(manifest.get('schemaVersion')) or manifest.get('schemaVersion') != 1:
        problems.append('schemaVersion must be 1')
    version = manifest.get('launcherVersion')
    if not safe_name(version, 20) or not dotnet_version(version):
        problems.append('launcherVersion must look like 1.0.0')
    if source_version is not None and version != source_version:
        problems.append('launcherVersion ' + str(version) + ' is not the launcher in this source (' + source_version + ')')
    if manifest.get('packageName') != LAUNCHER_NAME:
        problems.append('packageName must be ' + LAUNCHER_NAME)
    if not hex64(manifest.get('packageSha256')):
        problems.append('packageSha256 must be 64 lowercase hex digits')
    size = manifest.get('packageBytes')
    if not whole(size) or not 0 < size <= MAXIMUM_LAUNCHER_BYTES:
        problems.append('packageBytes must be a whole number from 1 to 300 MB')
    if manifest.get('packageUrl') != launcher_download(str(version)) or not release_download(manifest.get('packageUrl'), LAUNCHER_NAME):
        problems.append('packageUrl must be exactly ' + launcher_download(str(version)))
    return problems


def launcher_download(version: str) -> str:
    return PREFIX + LAUNCHER_RELEASE_PREFIX + version + '/' + LAUNCHER_NAME


def source_launcher_version(core: Path = CORE) -> str:
    found = re.search(r'LauncherVersion = "([0-9]+\.[0-9]+\.[0-9]+)"', core.read_text(encoding='utf-8'))
    require(found is not None, 'LauncherVersion is missing from ' + str(core))
    return found.group(1)


def game_tag(identity: dict) -> str:
    return 'unity-phase' + str(identity['phase']) + '-mac-preview-' + identity['sourceCommit'][:8]


def game_package_name(identity: dict) -> str:
    return 'BlueMapUnityPreview-phase-%02d-%s%s' % (identity['phase'], identity['sourceCommit'][:8], GAME_SUFFIX)


def short_version(preview_version: str) -> str:
    """'0.75.0-phase79' -> '0.75'."""
    found = re.fullmatch(r'([0-9]+)\.([0-9]+)\.[0-9]+(-[A-Za-z0-9.]+)?', preview_version)
    require(found is not None, 'Unexpected preview version: ' + preview_version)
    return found.group(1) + '.' + found.group(2)


def game_title(preview_version: str) -> str:
    return 'Unity ' + short_version(preview_version) + ' — Mac-versie (Apple Silicon en Intel)'


def plist_value(data: bytes, key: str):
    found = re.search(r'<key>' + re.escape(key) + r'</key>\s*<string>([^<]{0,200})</string>', data.decode('utf-8', 'replace'))
    return found.group(1).strip() if found else None


def zip_mode(info: zipfile.ZipInfo) -> int:
    return (info.external_attr >> 16) & 0o777


def zip_kind(info: zipfile.ZipInfo) -> int:
    """The file type in the Unix mode (stat.S_IFREG, S_IFDIR, S_IFLNK, ...); 0 when the zip names none."""
    return (info.external_attr >> 16) & 0o170000


def _parts(path: str) -> list[str]:
    return [part for part in path.split('/') if part]


def link_problems(links: dict[str, str], entries) -> list[str]:
    """MacLauncherCore.CheckLinks: links as the Mac follows them, not only as written.

    links: {path of the link: its target}, entries: every path in the zip (links included), all relative to one folder, '/'-separated.
    (1) Nothing lies below a link. (2) Each link, followed through the other links (at most 40 steps), ends inside the folder and never
    on the folder itself, the link's own folder or a folder above it. Case is ignored, as on a usual Mac disk.
    """
    problems = []
    keys = {}
    for path, target in links.items():
        key = '/'.join(_parts(path)).lower()
        if key in keys:
            problems.append('two links at ' + path)
        keys[key] = target
        if not target or target.startswith('/') or '\\' in target or ':' in target or '\0' in target:
            problems.append('link ' + path + ' is not a plain relative link')
    if problems:
        return problems
    for entry in entries:
        parts = _parts(entry)
        for count in range(1, len(parts)):
            if '/'.join(parts[:count]).lower() in keys:
                problems.append(entry + ' lies below the link ' + '/'.join(parts[:count]))
                break
    for path, target in links.items():
        folder = _parts(path)[:-1]
        at, todo, hops, bad = list(folder), _parts(target), 0, False
        while todo:
            part = todo.pop(0)
            if part == '.':
                continue
            if part == '..':
                if not at:
                    bad = True
                    break
                at.pop()
                continue
            at.append(part)
            through = keys.get('/'.join(at).lower())
            if through is None:
                continue
            hops += 1
            if hops > 40:
                bad = True
                break
            at.pop()
            todo[0:0] = _parts(through)
        above = len(at) <= len(folder) and all(a.lower() == b.lower() for a, b in zip(at, folder))
        if bad or not at or above:
            problems.append('link ' + path + ' -> ' + target + ' leaves its folder or points at itself or above')
    return problems


def check_app_zip(path: Path, top: str, program: str) -> dict:
    """The zip holds one app under `top`, the program is 0755 and nothing escapes the folder."""
    with zipfile.ZipFile(path) as archive:
        infos = archive.infolist()
        require(infos, 'The zip is empty: ' + str(path))
        names = [info.filename for info in infos]
        require(len(set(names)) == len(names), 'The zip names a file twice')
        for name in names:
            require(name.startswith(top.split('/')[0] + '/') and '\\' not in name and '..' not in name.split('/') and not name.startswith('/'),
                    'The zip holds something outside ' + top + ': ' + name)
        require(any(name.startswith(top) for name in names), 'The zip has no ' + top)
        require(program in names, 'The zip has no program ' + program)
        require(zip_mode(archive.getinfo(program)) == 0o755, 'The program is not 0755 in the zip: ' + program)
        # The file type counts too: no devices or pipes, and links only as the Mac launcher accepts them.
        links = {}
        for info in infos:
            kind = zip_kind(info)
            require(kind in (0, stat.S_IFREG, stat.S_IFDIR, stat.S_IFLNK), 'The zip holds a device or pipe: ' + info.filename)
            if kind == stat.S_IFLNK:
                require(info.file_size <= 1024, 'The zip holds an overlong link: ' + info.filename)
                links[info.filename] = archive.read(info).decode('utf-8', 'replace')
        problems = link_problems(links, [name.rstrip('/') for name in names])
        require(not problems, 'The zip holds an unsafe link: ' + '; '.join(problems[:5]))
        plist = top + 'Contents/Info.plist'
        require(plist in names, 'The zip has no ' + plist)
        info_plist = archive.read(plist)
        require(archive.testzip() is None, 'The zip fails its CRC check')
    return {'files': sum(not n.endswith('/') for n in names), 'infoPlist': info_plist}


# ------------------------------------------------------------------ GitHub

class GitHub:
    """Only this repository's API and upload host, token never sent anywhere else, never printed."""

    def __init__(self, token: str, user_agent: str):
        require(bool(token), 'GH_TOKEN is empty')
        self._token = token
        self._agent = user_agent

        class NoRedirect(urllib.request.HTTPRedirectHandler):
            def redirect_request(self, req, fp, code, msg, headers, newurl):
                return None

        self._opener = urllib.request.build_opener(NoRedirect())

    def _request(self, method, url, data=None, content_type='application/json', accept='application/vnd.github+json'):
        require(url.startswith(API + '/') or url.startswith(UPLOADS), 'Unexpected GitHub API host or repository')
        return urllib.request.Request(url, data=data, method=method, headers={
            'Authorization': 'Bearer ' + self._token, 'Accept': accept, 'X-GitHub-Api-Version': '2022-11-28',
            'User-Agent': self._agent, 'Content-Type': content_type})

    def call(self, method: str, endpoint: str, body=None, content_type: str = 'application/json'):
        url = endpoint if endpoint.startswith(UPLOADS) else API + endpoint
        raw = json.dumps(body).encode('utf-8') if isinstance(body, dict) else body
        try:
            with self._opener.open(self._request(method, url, raw, content_type), timeout=600) as response:
                text = response.read()
                return json.loads(text) if text else {}
        except urllib.error.HTTPError as error:
            if error.code == 404 and method == 'GET':
                return None
            raise ReleaseError('GitHub ' + method + ' failed: HTTP ' + str(error.code)) from None

    def upload(self, release: dict, name: str, path: Path) -> dict:
        url = release['upload_url'].split('{', 1)[0] + '?name=' + urllib.parse.quote(name)
        require(url.startswith(UPLOADS), 'Unexpected upload address')
        return self.call('POST', url, path.read_bytes(), 'application/octet-stream')

    def download_asset(self, asset_id: int) -> tuple[str, int]:
        """Fetch an asset back (also from a draft) and return its SHA256 and size. The redirect is followed without the token."""
        request = self._request('GET', API + '/releases/assets/' + str(int(asset_id)), accept='application/octet-stream')
        try:
            response = self._opener.open(request, timeout=600)
        except urllib.error.HTTPError as error:
            if error.code not in (301, 302, 303, 307, 308):
                raise ReleaseError('Asset download failed: HTTP ' + str(error.code)) from None
            location = error.headers.get('Location', '')
            parsed = urllib.parse.urlparse(location)
            host = parsed.hostname or ''
            require(parsed.scheme == 'https' and (host.endswith('.githubusercontent.com') or host == 'github.com'),
                    'Asset download was sent to an unexpected host')
            response = urllib.request.urlopen(urllib.request.Request(location, headers={'User-Agent': self._agent}), timeout=600)
        return stream_digest(response)


def stream_digest(response) -> tuple[str, int]:
    digest, size = hashlib.sha256(), 0
    with response:
        for block in iter(lambda: response.read(1024 * 1024), b''):
            digest.update(block)
            size += len(block)
    return digest.hexdigest(), size


def public_download(url: str, agent: str) -> tuple[str, int]:
    """Download a public link the way a player does (no token), only from GitHub hosts."""
    require(url.startswith('https://github.com/' + REPO + '/releases/'), 'Not a release link of this repository')
    response = urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': agent}), timeout=600)
    host = urllib.parse.urlparse(response.geturl()).hostname or ''
    require(host == 'github.com' or host.endswith('.githubusercontent.com'), 'The public link ended on an unexpected host')
    return stream_digest(response)


def public_release(tag: str, agent: str):
    """The published release named tag, read without a token (drafts are not visible this way)."""
    url = API + '/releases/tags/' + urllib.parse.quote(tag)
    try:
        with urllib.request.urlopen(urllib.request.Request(url, headers={
                'User-Agent': agent, 'Accept': 'application/vnd.github+json'}), timeout=60) as response:
            return json.load(response)
    except urllib.error.HTTPError as error:
        if error.code == 404:
            return None
        raise ReleaseError('GitHub release lookup failed: HTTP ' + str(error.code)) from None


def tag_commit(api, tag: str):
    ref = api.call('GET', '/git/ref/tags/' + tag)
    if ref is None:
        return None
    target = ref['object']
    for _ in range(5):
        if target['type'] == 'commit':
            return target['sha']
        require(target['type'] == 'tag', 'Tag ' + tag + ' references an unexpected Git object')
        target = api.call('GET', '/git/tags/' + target['sha'])['object']
    raise ReleaseError('Tag nesting exceeds bound')


def branch_contains(api, commit: str) -> None:
    """The commit is on the main branch on GitHub (the branch head is that commit or newer)."""
    compare = api.call('GET', '/compare/' + commit + '...' + urllib.parse.quote(BRANCH, safe=''))
    require(compare is not None and compare.get('status') in {'ahead', 'identical'},
            'Commit ' + commit[:8] + ' is not on ' + BRANCH + ' on GitHub; push it first')


def find_release(api, tag: str):
    release = api.call('GET', '/releases/tags/' + tag)
    if release is not None:
        return release
    # A draft is not found by tag; recover it from the authenticated list instead of making a second one.
    for page in range(1, 6):
        rows = api.call('GET', '/releases?per_page=100&page=' + str(page)) or []
        matches = [row for row in rows if row['tag_name'] == tag]
        require(len(matches) <= 1, 'Two releases use tag ' + tag + '; look at them by hand')
        if matches:
            return matches[0]
        if len(rows) < 100:
            break
    return None


def asset_matches(asset: dict, size: int, sha: str) -> bool:
    return asset.get('size') == size and asset.get('digest') == 'sha256:' + sha


def verify_by_download(api, asset: dict, size: int, sha: str, log) -> None:
    got_sha, got_size = api.download_asset(asset['id'])
    require(got_sha == sha and got_size == size, 'Downloaded ' + asset['name'] + ' differs from the local file')
    log('Downloaded back and verified: ' + asset['name'] + ' ' + str(size) + ' bytes')


def publish_release(api, *, tag: str, commit: str, name: str, body: str, files: dict, prerelease: bool, log=print) -> tuple[dict, list]:
    """Draft first, upload every file, download each back and compare SHA256, only then publish. Never makes it Latest.

    files: {asset name: (path, bytes, sha256)}. A published release is never changed; a draft left by an earlier try is finished.
    """
    existing_tag = tag_commit(api, tag)
    require(existing_tag is None or existing_tag == commit, 'Tag ' + tag + ' already points at another commit')
    release = find_release(api, tag)
    if release is None:
        release = api.call('POST', '/releases', {'tag_name': tag, 'target_commitish': commit, 'name': name, 'body': body,
                                                 'draft': True, 'prerelease': prerelease, 'make_latest': 'false'})
        log('Draft made: ' + tag)
    require(release['tag_name'] == tag and release['name'] == name and bool(release['prerelease']) == prerelease and release['body'] == body,
            'Release ' + tag + ' exists with other title, text or kind; never overwrite published content')
    assets = api.call('GET', '/releases/' + str(release['id']) + '/assets?per_page=100') or []
    present = {asset['name']: asset for asset in assets}
    require(len(present) == len(assets) and set(present) <= set(files), 'Release ' + tag + ' has unexpected assets')
    for asset_name, asset in present.items():
        _, size, sha = files[asset_name]
        require(asset_matches(asset, size, sha), 'Release asset ' + asset_name + ' differs; never overwrite an asset')
    require(release['draft'] or set(present) == set(files), 'Published release ' + tag + ' is incomplete; do not change it')
    for asset_name, (path, size, sha) in files.items():
        if asset_name in present:
            continue
        require(file_digest(path) == sha and path.stat().st_size == size, asset_name + ' changed just before the upload')
        asset = api.upload(release, asset_name, path)
        require(asset_matches(asset, size, sha), 'Uploaded ' + asset_name + ' differs from the local file')
        present[asset_name] = asset
        log('Uploaded: ' + asset_name + ' ' + str(size) + ' bytes')
    for asset_name, (path, size, sha) in files.items():
        verify_by_download(api, present[asset_name], size, sha, log)
    if release['draft']:
        release = api.call('PATCH', '/releases/' + str(release['id']), {'draft': False, 'prerelease': prerelease, 'make_latest': 'false'})
        log('Published: ' + tag)
    require(not release['draft'] and bool(release['prerelease']) == prerelease and tag_commit(api, tag) == commit,
            'Published release or tag differs')
    final = api.call('GET', '/releases/' + str(release['id']) + '/assets?per_page=100') or []
    require({asset['name'] for asset in final} == set(files) and len(final) == len(files), 'Published asset set differs')
    for asset in final:
        _, size, sha = files[asset['name']]
        require(asset_matches(asset, size, sha), 'Published asset differs: ' + asset['name'])
    return release, final


def asset_rows(final: list) -> list[dict]:
    return [{'name': asset['name'], 'bytes': asset['size'], 'sha256': asset['digest'].removeprefix('sha256:'),
             'url': asset['browser_download_url'], 'id': asset['id']} for asset in sorted(final, key=lambda a: a['name'])]


def write_new_json(path: Path, data: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open('x', encoding='utf-8', newline='\n') as stream:
        json.dump(data, stream, ensure_ascii=False, indent=2)
        stream.write('\n')
