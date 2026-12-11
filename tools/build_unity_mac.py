#!/usr/bin/env python3
"""Build, ad-hoc sign and package the macOS game (universal: Apple Silicon + Intel, Mono, Metal).

Runs on the Windows build PC with the pinned Unity Editor and Mac Build Support (Mono).
There is no Mac here, so nothing Mac is started: the app is built, signed with rcodesign
(ad-hoc, no Apple developer account), inspected and zipped with Unix file modes.
The Windows build (tools/build_unity_probe.py) is not changed; this tool reuses its
project copy, identity and input tracking.

    python tools/build_unity_mac.py --editor ".../Unity.exe" --rcodesign ".../rcodesign.exe" --output <new folder>

The build happens in a disposable copy of the project, so switching the copy to the
macOS target never touches the checkout or the Windows build settings.
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import io
import json
import os
from pathlib import Path, PurePosixPath
import plistlib
import re
import stat
import struct
import subprocess
import sys
import time
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_unity_probe import (ROOT, EXPECTED_VERSION, EXPECTED_REVISION, PREVIEW_VERSION, PHASE,  # noqa: E402
                               ProbeError, require, sha256, read_json, check_editor, run_hidden,
                               _collect_build_input_data, read_git_blobs, disposable_build_directory)
from verify_unity_package import PackageError, validate_identity  # noqa: E402
from mac_release import link_problems  # noqa: E402

TARGET = "StandaloneOSX"
CLI_TARGET = "OSXUniversal"
METHOD = "BlueMapMigration.Editor.MacBuild.BuildMacUniversal"
APP_NAME = "BlueMapQuest.app"
EXECUTABLE = "BlueMapQuest"
BUNDLE_ID = "nl.bluemap.quest"
TOP_FOLDER = "BlueMapQuest"  # Every Mac zip holds BlueMapQuest/BlueMapQuest.app/...
INPUT_PREFIXES = ("unity/Assets/", "unity/Packages/", "unity/ProjectSettings/")
HELPERS = ("tools/build_unity_probe.py", "tools/verify_unity_package.py", "tools/build_unity_mac.py", "unity/.gdignore")
CUSTOM_SHADERS = ("BlueMap/Additive", "BlueMap/Multiply", "Hidden/BlueMapWarmStory",
                  "BlueMap/Source Premultiplied Sprite")
ZIP_TIME = (2026, 1, 1, 0, 0, 0)

# Mach-O constants (mach-o/loader.h, mach-o/fat.h).
FAT_MAGIC, FAT_MAGIC_64 = 0xCAFEBABE, 0xCAFEBABF
THIN_MAGICS = {0xFEEDFACE, 0xFEEDFACF, 0xCEFAEDFE, 0xCFFAEDFE}
CPU_NAMES = {0x01000007: "x86_64", 0x0100000C: "arm64", 7: "i386", 12: "arm"}


# ---------------------------------------------------------------- Unity process guard

def unity_processes(runner=subprocess.run) -> list[int]:
    """PIDs of running Unity.exe editors (Windows tasklist; no process is touched)."""
    result = runner(["tasklist", "/FI", "IMAGENAME eq Unity.exe", "/FO", "CSV", "/NH"],
                    capture_output=True, text=True, check=False)
    pids = []
    for row in csv.reader(io.StringIO(result.stdout or "")):
        if len(row) >= 2 and row[0].strip().lower() == "unity.exe" and row[1].strip().isdigit():
            pids.append(int(row[1]))
    return pids


def refuse_if_unity_running(runner=subprocess.run) -> None:
    pids = unity_processes(runner)
    require(not pids, "A Unity editor is already running (PID " + ", ".join(map(str, pids)) +
            "); only one Unity may run at a time. Close it and try again.")


# ---------------------------------------------------------------- Mach-O inspection

def macho_archs(data: bytes) -> list[str] | None:
    """Architectures of a Mach-O file (thin or fat), or None if it is not Mach-O."""
    if len(data) < 8:
        return None
    magic_be = struct.unpack_from(">I", data, 0)[0]
    if magic_be in (FAT_MAGIC, FAT_MAGIC_64):
        count = struct.unpack_from(">I", data, 4)[0]
        # Java class files share 0xCAFEBABE; their version field is far above any real slice count.
        if not 0 < count <= 16:
            return None
        size = 20 if magic_be == FAT_MAGIC else 32
        if len(data) < 8 + count * size:
            return None
        archs = []
        for index in range(count):
            cpu = struct.unpack_from(">i", data, 8 + index * size)[0] & 0xFFFFFFFF
            archs.append(CPU_NAMES.get(cpu, f"cpu-{cpu:#x}"))
        return archs
    if magic_be in THIN_MAGICS:
        little = magic_be in (0xCEFAEDFE, 0xCFFAEDFE)
        cpu = struct.unpack_from("<I" if little else ">I", data, 4)[0]
        return [CPU_NAMES.get(cpu, f"cpu-{cpu:#x}")]
    return None


def file_archs(path: Path) -> list[str] | None:
    with path.open("rb") as stream:
        head = stream.read(8 + 16 * 32)
    return macho_archs(head)


def require_universal(archs: list[str] | None, label: str) -> None:
    require(archs is not None, f"{label} is not a Mach-O binary")
    require({"arm64", "x86_64"} <= set(archs), f"{label} is not universal (has {archs}); need arm64 and x86_64")


# ---------------------------------------------------------------- ad-hoc signature check

CSMAGIC_EMBEDDED, CSMAGIC_CODEDIRECTORY = 0xFADE0CC0, 0xFADE0C02
LC_CODE_SIGNATURE = 0x1D
CS_ADHOC = 0x2


def only_empty_cms_problems(text: str) -> bool:
    problems = [line for line in text.splitlines() if re.match(r"^@\d+: ", line) or "error" in line.lower()]
    known = [line for line in problems if re.fullmatch(r"@\d+: CMS error: missing further values \(at position 0\)", line)]
    rest = [line for line in problems if line not in known and line.strip() != "Error: problems reported during verification"]
    return bool(known) and not rest


def macho_slices(data: bytes) -> list[bytes]:
    magic = struct.unpack_from(">I", data, 0)[0]
    if magic in (FAT_MAGIC, FAT_MAGIC_64):
        count, slices = struct.unpack_from(">I", data, 4)[0], []
        for index in range(count):
            if magic == FAT_MAGIC:
                _, _, offset, size, _ = struct.unpack_from(">iiIII", data, 8 + index * 20)
            else:
                _, _, offset, size, _, _ = struct.unpack_from(">iiQQII", data, 8 + index * 32)
            slices.append(data[offset:offset + size])
        return slices
    return [data]


def verify_adhoc_slice(data: bytes, info_plist: bytes | None = None, resources: bytes | None = None) -> dict:
    """Check one thin Mach-O: an ad-hoc CodeDirectory whose page hashes match the bytes."""
    magic = struct.unpack_from("<I", data, 0)[0]
    require(magic in (0xFEEDFACF, 0xFEEDFACE), "Only little-endian Mach-O slices are expected")
    header = 32 if magic == 0xFEEDFACF else 28
    cpu, ncmds = struct.unpack_from("<I", data, 4)[0], struct.unpack_from("<I", data, 16)[0]
    at, signature = header, None
    for _ in range(ncmds):
        cmd, size = struct.unpack_from("<II", data, at)
        if cmd == LC_CODE_SIGNATURE:
            signature = struct.unpack_from("<II", data, at + 8)
        at += size
    require(signature is not None, "Mach-O slice has no code signature")
    offset, size = signature
    blob = data[offset:offset + size]
    require(struct.unpack_from(">I", blob, 0)[0] == CSMAGIC_EMBEDDED, "Code signature superblob is invalid")
    count = struct.unpack_from(">I", blob, 8)[0]
    directory = None
    for index in range(count):
        kind, where = struct.unpack_from(">II", blob, 12 + index * 8)
        if kind == 0 and struct.unpack_from(">I", blob, where)[0] == CSMAGIC_CODEDIRECTORY:
            directory = blob[where:]
    require(directory is not None, "Code signature has no CodeDirectory")
    (_, _, version, flags, hash_offset, ident_offset, special, slots, limit,
     hash_size, hash_type, _, page_log) = struct.unpack_from(">IIIIIIIIIBBBB", directory, 0)
    require(hash_type == 2 and hash_size == 32, "CodeDirectory does not use SHA-256")
    require(flags & CS_ADHOC, "CodeDirectory is not ad-hoc")
    require(limit == offset, "CodeDirectory does not cover the whole slice up to the signature")
    page = 1 << page_log
    for index in range(slots):
        chunk = data[index * page:min((index + 1) * page, limit)]
        expected = directory[hash_offset + index * 32:hash_offset + (index + 1) * 32]
        require(hashlib.sha256(chunk).digest() == expected, f"Page {index} hash differs")

    def special_slot(number: int) -> bytes:
        return directory[hash_offset - number * 32:hash_offset - (number - 1) * 32]
    if info_plist is not None:
        require(special >= 1 and special_slot(1) == hashlib.sha256(info_plist).digest(), "Info.plist hash differs")
    if resources is not None:
        require(special >= 3 and special_slot(3) == hashlib.sha256(resources).digest(), "CodeResources hash differs")
    identifier = directory[ident_offset:directory.index(b"\0", ident_offset)].decode("utf-8")
    return {"arch": CPU_NAMES.get(cpu, f"cpu-{cpu:#x}"), "identifier": identifier, "adhoc": True,
            "pages": slots, "pagesVerified": True, "infoPlistBound": info_plist is not None,
            "resourcesBound": resources is not None}


def verify_code_resources(app: Path) -> dict:
    """Every file in Contents is sealed in CodeResources (hash2 = SHA-256, nested code by cdhash)."""
    with (app / "Contents/_CodeSignature/CodeResources").open("rb") as stream:
        sealed = plistlib.load(stream).get("files2")
    require(isinstance(sealed, dict) and sealed, "CodeResources has no files2 seal")
    contents, hashed, nested = app / "Contents", 0, 0
    own = {"Info.plist", "_CodeSignature/CodeResources"}
    for path in sorted(contents.rglob("*")):
        if not path.is_file() or path.is_symlink():
            continue
        relative = path.relative_to(contents).as_posix()
        if relative in own or relative.startswith("MacOS/"):
            continue
        entry = sealed.get(relative)
        require(isinstance(entry, dict), f"{relative} is not sealed in CodeResources")
        if "hash2" in entry:
            require(entry["hash2"] == hashlib.sha256(path.read_bytes()).digest(), f"{relative} differs from its seal")
            hashed += 1
        else:
            require("cdhash" in entry, f"{relative} has no hash in CodeResources")
            nested += 1
    return {"sealedFiles": len(sealed), "hashesChecked": hashed, "nestedCode": nested}


def verify_adhoc_signature(data: bytes, info_plist: bytes | None = None, resources: bytes | None = None) -> list[dict]:
    return [verify_adhoc_slice(part, info_plist, resources) for part in macho_slices(data)]


# ---------------------------------------------------------------- Info.plist

def check_info_plist(app: Path, preview_version: str = PREVIEW_VERSION) -> dict:
    plist_path = app / "Contents" / "Info.plist"
    require(plist_path.is_file(), "Info.plist is missing")
    with plist_path.open("rb") as stream:
        info = plistlib.load(stream)
    require(isinstance(info, dict), "Info.plist is not a dictionary")
    executable = info.get("CFBundleExecutable")
    require(isinstance(executable, str) and executable and "/" not in executable,
            "Info.plist has no valid CFBundleExecutable")
    require((app / "Contents" / "MacOS" / executable).is_file(), "CFBundleExecutable is not in Contents/MacOS")
    require(info.get("CFBundleIdentifier") == BUNDLE_ID,
            f"CFBundleIdentifier is {info.get('CFBundleIdentifier')!r}, expected {BUNDLE_ID}")
    require(info.get("CFBundleShortVersionString") == preview_version,
            f"CFBundleShortVersionString is {info.get('CFBundleShortVersionString')!r}, expected {preview_version}")
    keys = ("CFBundleExecutable", "CFBundleIdentifier", "CFBundleName", "CFBundleShortVersionString",
            "CFBundleVersion", "LSMinimumSystemVersion", "NSHighResolutionCapable", "LSApplicationCategoryType")
    return {key: info[key] for key in keys if key in info}


# ---------------------------------------------------------------- zip with Unix modes

def zip_mode(relative: str, is_macho: bool) -> int:
    """Permission bits for a file inside the .app (relative path below the .app, POSIX)."""
    parts = PurePosixPath(relative).parts
    in_macos = any(parts[i] == "Contents" and parts[i + 1] == "MacOS" for i in range(len(parts) - 1))
    if in_macos or is_macho or relative.endswith((".dylib", ".so")):
        return 0o755
    return 0o644


def bundle_entries(app: Path) -> list[tuple[str, Path, str]]:
    """(relative POSIX path, real path, kind) for everything in the bundle, sorted; kind is dir, file or link."""
    rows = []
    for current, dirs, files in os.walk(app, followlinks=False):
        here = Path(current)
        for name in sorted(dirs):
            path = here / name
            rows.append((path.relative_to(app).as_posix(), path, "link" if path.is_symlink() else "dir"))
        for name in sorted(files):
            path = here / name
            rows.append((path.relative_to(app).as_posix(), path, "link" if path.is_symlink() else "file"))
        dirs[:] = [name for name in dirs if not (here / name).is_symlink()]
    return sorted(rows)


def link_stays_inside(relative: str, target: str) -> bool:
    """A bundle symlink must be relative and resolve inside the bundle (like Versions/Current -> A)."""
    if not target or PurePosixPath(target).is_absolute() or ":" in target:
        return False
    depth = 0
    for part in (PurePosixPath(relative).parent / target).parts:
        if part == "..":
            depth -= 1
            if depth < 0:
                return False
        elif part != ".":
            depth += 1
    return True


def write_app_zip(app: Path, destination: Path, top: str = TOP_FOLDER) -> dict:
    """Deterministic zip: <top>/<App>.app/..., 0755 for executables and Mach-O, 0644 for the rest, links kept."""
    require(not destination.exists(), "Zip output already exists")
    counts = {"files": 0, "directories": 0, "symlinks": 0, "executables": 0}
    prefix = f"{top}/{app.name}"

    def info_for(name: str, mode: int) -> zipfile.ZipInfo:
        info = zipfile.ZipInfo(name, ZIP_TIME)
        info.create_system = 3  # Unix: macOS tools and the launcher read the modes from here.
        info.external_attr = (mode & 0xFFFF) << 16
        return info

    entries = bundle_entries(app)
    # Each link on its own stays inside (link_stays_inside below); together they may not form a chain that leads out either,
    # with the same rules as the Mac launcher (MacLauncherCore.CheckLinks).
    links = {relative: os.readlink(path).replace("\\", "/") for relative, path, kind in entries if kind == "link"}
    problems = link_problems(links, [relative for relative, _, _ in entries])
    require(not problems, "Symlinks in the bundle are unsafe: " + "; ".join(problems[:5]))
    with zipfile.ZipFile(destination, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for name in (f"{top}/", f"{prefix}/"):
            info = info_for(name, stat.S_IFDIR | 0o755)
            info.external_attr |= 0x10
            archive.writestr(info, b"")
            counts["directories"] += 1
        for relative, path, kind in entries:
            name = f"{prefix}/{relative}"
            if kind == "link":
                target = os.readlink(path).replace("\\", "/")
                require(link_stays_inside(relative, target), f"Symlink leaves the bundle: {relative}")
                info = info_for(name, stat.S_IFLNK | 0o755)
                archive.writestr(info, target.encode("utf-8"), compress_type=zipfile.ZIP_STORED)
                counts["symlinks"] += 1
            elif kind == "dir":
                info = info_for(name + "/", stat.S_IFDIR | 0o755)
                info.external_attr |= 0x10
                archive.writestr(info, b"")
                counts["directories"] += 1
            else:
                mode = zip_mode(relative, file_archs(path) is not None)
                info = info_for(name, stat.S_IFREG | mode)
                info.compress_type = zipfile.ZIP_DEFLATED
                with path.open("rb") as source, archive.open(info, "w") as target_stream:
                    for block in iter(lambda: source.read(1024 * 1024), b""):
                        target_stream.write(block)
                counts["files"] += 1
                counts["executables"] += mode == 0o755
    return counts


def inspect_zip_modes(path: Path) -> dict:
    """Read back the modes from a zip, for the receipt and the tests."""
    modes = {}
    with zipfile.ZipFile(path) as archive:
        for info in archive.infolist():
            modes[info.filename] = (info.create_system, info.external_attr >> 16)
    return modes


# ---------------------------------------------------------------- inputs

def collect_inputs(allow_uncommitted: bool, root: Path = ROOT) -> tuple[str, list[dict], str, dict[str, bytes], list[str]]:
    """Committed inputs (default, exactly as the Windows build) or, if allowed, the working tree."""
    def git(*arguments: str) -> bytes:
        return subprocess.check_output(["git", *arguments], cwd=root)
    if not allow_uncommitted:
        source_commit, inputs, fingerprint, files = _collect_build_input_data(root)
        tracked = git("ls-files", "--", "tools/build_unity_mac.py").strip()
        clean = subprocess.run(["git", "diff", "--quiet", "HEAD", "--", "tools/build_unity_mac.py"], cwd=root)
        require(bool(tracked) and clean.returncode == 0, "Commit tools/build_unity_mac.py before a traceable build")
        return source_commit, inputs, fingerprint, files, []
    source_commit = git("rev-parse", "HEAD").decode().strip()
    require(re.fullmatch(r"[0-9a-f]{40}", source_commit) is not None, "Invalid source commit")
    selected = [prefix.rstrip("/") for prefix in INPUT_PREFIXES] + list(HELPERS)
    names = sorted({name for name in git("ls-files", "-co", "--exclude-standard", "-z", "--", *selected)
                    .decode("utf-8").split("\0") if name})
    inputs, files = [], {}
    for name in names:
        path = root / name
        if not path.is_file():
            continue  # deleted in the working tree
        require(not path.is_symlink(), f"Linked build input: {name}")
        require("/Resources/BuildIdentity.json" not in name, "Generated build identity must not be in the tree")
        data = path.read_bytes()
        inputs.append({"path": name, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()})
        files[name] = data
    require(set(HELPERS) <= set(files), "Required build helpers are missing")
    changed = sorted(line[3:] for line in git("status", "--porcelain", "--untracked-files=all", "--", *selected)
                     .decode("utf-8").splitlines() if len(line) > 3)
    payload = json.dumps(inputs, sort_keys=True, separators=(",", ":")).encode("utf-8")
    return source_commit, inputs, hashlib.sha256(payload).hexdigest(), files, changed


def mac_identity(source_commit: str, fingerprint: str) -> dict:
    identity = {"schemaVersion": 1, "phase": PHASE, "previewVersion": PREVIEW_VERSION,
                "sourceCommit": source_commit, "inputFingerprint": fingerprint,
                "editorVersion": EXPECTED_VERSION, "editorRevision": EXPECTED_REVISION, "target": TARGET}
    validate_identity({**identity, "target": "StandaloneWindows64"})  # same pins as Windows, other target
    return identity


def package_name(identity: dict) -> str:
    return f"BlueMapUnityPreview-phase-{identity['phase']:02d}-{identity['sourceCommit'][:8]}-macOS-universal.zip"


def check_mac_support(editor: Path) -> None:
    variation = (editor.parent / "Data" / "PlaybackEngines" / "MacStandaloneSupport" / "Variations" /
                 "macos_x64arm64_player_nondevelopment_mono")
    require(variation.is_dir(), "Mac Build Support (Mono) with the universal player is not installed")


# ---------------------------------------------------------------- logs

def shader_metal_summary(log_text: str) -> dict:
    """For each custom shader: did the Editor log show it compiled, and with Metal programs?"""
    result = {}
    lines = log_text.splitlines()
    for shader in CUSTOM_SHADERS:
        compiled, metal = False, []
        for index, line in enumerate(lines):
            if (f"Compiled shader '{shader}'" in line or f'Compiling shader "{shader}"' in line
                    or line.startswith(f"Serialized binary data for shader {shader} ")):
                compiled = True
                for follow in lines[index + 1:index + 3]:
                    if follow.strip().lower().startswith("metal (") and follow.strip() not in metal:
                        metal.append(follow.strip())
        result[shader] = {"compiledInLog": compiled, "metalPrograms": metal}
    return result


def run_tool(command: list[str], log: Path, timeout: int = 900) -> subprocess.CompletedProcess:
    result = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace",
                            timeout=timeout, check=False, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    with log.open("a", encoding="utf-8") as stream:
        stream.write("$ " + " ".join(command) + f"\n[exit {result.returncode}]\n" + result.stdout + result.stderr + "\n")
    return result


# ---------------------------------------------------------------- main

def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--editor", required=True, type=Path)
    parser.add_argument("--rcodesign", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--allow-uncommitted", action="store_true",
                        help="Build the working tree instead of committed inputs (marked in the receipt)")
    parser.add_argument("--timeout", type=int, default=5400, help="Unity time limit in seconds")
    args = parser.parse_args()
    started = time.monotonic()
    refuse_if_unity_running()
    editor, output, rcodesign = args.editor.resolve(), args.output.resolve(), args.rcodesign.resolve()
    require(not output.is_relative_to(ROOT) and not ROOT.is_relative_to(output),
            "--output must be external to the repository and may not contain it")
    require(output != Path(output.anchor), "--output may not be a filesystem root")
    require(not output.exists() or (output.is_dir() and not any(output.iterdir())),
            "--output must be new or empty; previous results are never deleted")
    require(rcodesign.is_file(), "--rcodesign must point at rcodesign.exe")
    product_version = check_editor(editor)
    check_mac_support(editor)
    source_commit, inputs, fingerprint, files, changed = collect_inputs(args.allow_uncommitted)
    identity = mac_identity(source_commit, fingerprint)
    output.mkdir(parents=True, exist_ok=True)
    logs, player = output / "private-logs", output / "player"
    logs.mkdir()
    identity_path = output / "identity.json"
    identity_path.write_text(json.dumps(identity, indent=2) + "\n", encoding="utf-8")
    (output / "build-inputs.json").write_text(json.dumps(inputs, indent=2) + "\n", encoding="utf-8")
    print(f"Verified Unity {EXPECTED_VERSION}; building macOS universal {source_commit[:8]}"
          + (" (working tree)" if changed else "") + ".", flush=True)
    unity_started = time.monotonic()
    with disposable_build_directory() as temporary:
        project = Path(temporary) / "project"
        for entry in inputs:
            if entry["path"].startswith("unity/"):
                path = project / entry["path"][len("unity/"):]
                path.parent.mkdir(parents=True, exist_ok=True)
                data = files[entry["path"]]
                require(hashlib.sha256(data).hexdigest() == entry["sha256"], "Build input changed")
                path.write_bytes(data)
        refuse_if_unity_running()
        run_hidden([str(editor), "-batchmode", "-nographics", "-quit", "-projectPath", str(project),
                    "-buildTarget", CLI_TARGET, "-executeMethod", METHOD,
                    "-logFile", str(logs / "editor.log"), "--mac-build-output", str(player),
                    "--mac-build-identity", str(identity_path)], args.timeout, "Unity macOS build")
    unity_seconds = round(time.monotonic() - unity_started, 1)
    report = read_json(output / "build-report.json")
    require(report.get("target") == TARGET and report.get("editorVersion") == EXPECTED_VERSION and
            report.get("editorRevision") == EXPECTED_REVISION, "Build report version/target mismatch")
    require(report.get("identity") == identity, "Build identity differs from the inputs")
    require(report.get("buildResult") == "Succeeded" and report.get("totalErrors") == 0,
            "Unity did not report an error-free build")
    require(report.get("architecture") == "x64ARM64", "Unity did not build the universal architecture")
    app = player / APP_NAME
    require(app.is_dir(), f"{APP_NAME} is missing")
    info = check_info_plist(app)
    main_binary = app / "Contents" / "MacOS" / info["CFBundleExecutable"]
    require_universal(file_archs(main_binary), "Main binary")
    machos = []
    for relative, path, kind in bundle_entries(app):
        if kind == "file":
            archs = file_archs(path)
            if archs is not None:
                require_universal(archs, relative)
                machos.append({"path": relative, "archs": archs})
    log_text = (logs / "editor.log").read_text(encoding="utf-8", errors="replace")
    shaders = shader_metal_summary(log_text)
    require(all(row["metalPrograms"] for row in shaders.values()),
            "A custom shader has no Metal programs in the build log: " +
            ", ".join(name for name, row in shaders.items() if not row["metalPrograms"]))

    sign_log = logs / "rcodesign.log"
    signed = run_tool([str(rcodesign), "sign", str(app)], sign_log)
    require(signed.returncode == 0, "rcodesign sign failed; see private-logs/rcodesign.log")
    verified = []
    for row in machos:
        # rcodesign 0.29 "verify" is documented as buggy: an ad-hoc signature carries an empty CMS blob,
        # which it reports as "CMS error: missing further values". Accept only that message and check
        # every page hash, the Info.plist and CodeResources hashes ourselves.
        check = run_tool([str(rcodesign), "verify", str(app / row["path"])], sign_log)
        row["rcodesignVerify"] = "ok" if check.returncode == 0 else (
            "only-empty-cms-reported" if only_empty_cms_problems(check.stdout + check.stderr) else "failed")
        main = row["path"] == f"Contents/MacOS/{info['CFBundleExecutable']}"
        slices = verify_adhoc_signature((app / row["path"]).read_bytes(),
                                        info_plist=(app / "Contents/Info.plist").read_bytes() if main else None,
                                        resources=(app / "Contents/_CodeSignature/CodeResources").read_bytes() if main else None)
        row["slices"] = slices
        row["signatureVerified"] = row["rcodesignVerify"] != "failed" and all(s["pagesVerified"] for s in slices)
        verified.append(row["signatureVerified"])
    require(all(verified), "Signature verification failed; see private-logs/rcodesign.log")
    signature_info = run_tool([str(rcodesign), "print-signature-info", str(main_binary)], sign_log)
    require(signature_info.returncode == 0, "rcodesign print-signature-info failed")
    adhoc = "codesignatureflags(adhoc)" in signature_info.stdout.lower().replace(" ", "")
    require(adhoc, "The main binary is not ad-hoc signed")
    require((app / "Contents" / "_CodeSignature" / "CodeResources").is_file(), "Bundle resources were not sealed")
    seal = verify_code_resources(app)

    zip_path = output / package_name(identity)
    counts = write_app_zip(app, zip_path)
    modes = inspect_zip_modes(zip_path)
    main_entry = f"{TOP_FOLDER}/{APP_NAME}/Contents/MacOS/{info['CFBundleExecutable']}"
    require(modes.get(main_entry, (0, 0))[1] & 0o777 == 0o755, "Main binary is not 0755 in the zip")
    zip_sha = sha256(zip_path)
    receipt = {
        "schemaVersion": 1, "kind": "bluemap.mac-build", "phase": PHASE, "previewVersion": PREVIEW_VERSION,
        "success": True, "identity": identity, "sourceCommit": source_commit,
        "sourceTreeClean": not changed, "uncommittedInputs": changed,
        "editorVersion": EXPECTED_VERSION, "editorRevision": EXPECTED_REVISION,
        "editorProductVersion": product_version, "target": TARGET, "cliTarget": CLI_TARGET,
        "scriptingBackend": "Mono", "graphicsApi": "Metal", "architecture": report["architecture"],
        "archs": sorted(file_archs(main_binary)), "bundleIdentifier": BUNDLE_ID, "infoPlist": info,
        "buildResult": report["buildResult"], "totalErrors": report["totalErrors"],
        "totalWarnings": report["totalWarnings"], "unityBuildSeconds": report.get("durationSeconds"),
        "unityWallSeconds": unity_seconds, "machO": machos,
        "signature": {"tool": "rcodesign (apple-codesign 0.29.0)", "mode": "ad-hoc", "signed": True,
                      "verified": all(verified), "verifiedBy": "page, Info.plist and CodeResources hashes checked by this tool; rcodesign verify reports only its known empty-CMS message", "adhocReported": adhoc, "resourcesSealed": True, "codeResources": seal,
                      "notarized": False, "developerId": False},
        "customShaders": shaders,
        "zip": {"file": zip_path.name, "sha256": zip_sha, "bytes": zip_path.stat().st_size,
                "topFolder": f"{TOP_FOLDER}/{APP_NAME}", **counts},
        "gameStarted": False, "rawLogsPublished": False, "godotSavesUsed": False,
        "buildProjectWasDisposable": True, "temporaryCacheRemoved": not Path(temporary).exists(),
        "totalSeconds": round(time.monotonic() - started, 1),
    }
    (output / "receipt.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    sums = "".join(f"{sha256(path)}  {path.name}\n" for path in (zip_path, output / "receipt.json"))
    (output / "SHA256SUMS.txt").write_text(sums, encoding="utf-8")
    print(f"MAC BUILD OK: {zip_path.name} ({zip_path.stat().st_size} bytes), SHA256 {zip_sha}", flush=True)
    print(f"Archs {receipt['archs']}; ad-hoc signed and verified ({len(machos)} Mach-O files).", flush=True)


if __name__ == "__main__":
    try:
        main()
    except (ProbeError, PackageError, OSError, subprocess.SubprocessError, ValueError) as error:
        print(f"MAC BUILD FAILED: {error}", file=sys.stderr)
        raise SystemExit(1)
