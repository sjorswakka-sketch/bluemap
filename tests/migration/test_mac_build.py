"""The macOS build: per-platform save folders, zip modes, the universal check and the Unity guard.

Nothing here starts Unity, a game or rcodesign; there is no Mac on the build PC.
"""

from __future__ import annotations

import os
from pathlib import Path
import plistlib
import stat
import struct
import subprocess
import sys
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
import build_unity_mac as mac  # noqa: E402
import build_unity_probe as windows  # noqa: E402


def fat(*cpus: int, magic: int = mac.FAT_MAGIC) -> bytes:
    size = 20 if magic == mac.FAT_MAGIC else 32
    data = struct.pack(">II", magic, len(cpus))
    for cpu in cpus:
        data += struct.pack(">iiIII", cpu, 0, 4096, 16, 12) + (b"\0" * (size - 20))
    return data + b"\0" * 64


def thin(cpu: int) -> bytes:
    return struct.pack("<IIi", 0xFEEDFACF, cpu, 3) + b"\0" * 64


class Completed:
    def __init__(self, stdout: str) -> None:
        self.stdout, self.returncode = stdout, 0


class PathsPerPlatform(unittest.TestCase):
    def setUp(self) -> None:
        self.store = (ROOT / "unity/Assets/BlueMapPersistence/Runtime/Store/PersistenceStore.cs").read_text(encoding="utf-8")

    def test_windows_folders_are_unchanged(self) -> None:
        self.assertIn('Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Godot","app_userdata","Bluemap Quest")', self.store)
        self.assertIn('Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BlueMapQuestUnity","Profiles")', self.store)

    def test_mac_uses_application_support(self) -> None:
        self.assertIn('RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX)', self.store)
        # Older Mono calls a Mac plain Unix; the Mac's own system folder decides then. Never true on Windows ('\\' separator).
        self.assertIn("(Path.DirectorySeparatorChar=='/'&&Directory.Exists(\"/System/Library/CoreServices\"))", self.store)
        self.assertIn('Path.Combine(home,"Library","Application Support")', self.store)
        self.assertIn('IsMac?Path.Combine(MacApplicationSupport,"Godot","app_userdata","Bluemap Quest")', self.store)
        self.assertIn('IsMac?Path.Combine(MacApplicationSupport,"BlueMapQuestUnity","Profiles")', self.store)

    def test_identity_accepts_both_targets(self) -> None:
        probe = (ROOT / "unity/Assets/BlueMapProbe/Runtime/Phase2Probe.cs").read_text(encoding="utf-8")
        self.assertIn('target != "StandaloneWindows64" && !(target == "StandaloneOSX" && MacTargetAllowed)', probe)
        # A Windows player still refuses a Mac identity; the Editor (which makes the Mac build) and a Mac player accept it.
        self.assertIn('MacTargetAllowed => Application.isEditor || Application.platform == RuntimePlatform.OSXPlayer;', probe)

    def test_editor_entry_builds_universal_metal_mono(self) -> None:
        source = (ROOT / "unity/Assets/BlueMapProbe/Editor/MacBuild.cs").read_text(encoding="utf-8")
        for needle in ('BuildTarget.StandaloneOSX', 'ScriptingImplementation.Mono2x', 'GraphicsDeviceType.Metal',
                       '"x64ARM64"', 'BundleIdentifier = "nl.bluemap.quest"', 'AppName = "BlueMapQuest.app"',
                       'public static void BuildMacUniversal()'):
            self.assertIn(needle, source)
        self.assertNotIn('--probe-automated', source)
        self.assertEqual(mac.METHOD, "BlueMapMigration.Editor.MacBuild.BuildMacUniversal")
        meta = (ROOT / "unity/Assets/BlueMapProbe/Editor/MacBuild.cs.meta").read_text(encoding="utf-8")
        self.assertIn("guid: 581348ca3a430df1a1c92e2191557e01", meta)

    def test_windows_build_is_untouched(self) -> None:
        build = (ROOT / "unity/Assets/BlueMapProbe/Editor/Phase2Build.cs").read_text(encoding="utf-8")
        self.assertIn('PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });', build)
        self.assertIn('PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "nl.bluemap.migration.probe");', build)
        self.assertEqual(windows.TARGET, "StandaloneWindows64")
        self.assertEqual((mac.PREVIEW_VERSION, mac.PHASE), (windows.PREVIEW_VERSION, windows.PHASE))


class Identity(unittest.TestCase):
    def test_mac_identity_and_name(self) -> None:
        identity = mac.mac_identity("ab" * 20, "cd" * 32)
        self.assertEqual(identity["target"], "StandaloneOSX")
        self.assertEqual(mac.package_name(identity),
                         f"BlueMapUnityPreview-phase-{mac.PHASE:02d}-abababab-macOS-universal.zip")

    def test_placeholder_commit_is_refused(self) -> None:
        with self.assertRaises(Exception):
            mac.mac_identity("0" * 40, "cd" * 32)


class ZipModes(unittest.TestCase):
    def test_mode_rules(self) -> None:
        self.assertEqual(mac.zip_mode("Contents/MacOS/BlueMapQuest", False), 0o755)
        self.assertEqual(mac.zip_mode("Contents/Frameworks/UnityPlayer.dylib", False), 0o755)
        self.assertEqual(mac.zip_mode("Contents/PlugIns/x.bundle/Contents/MacOS/x", False), 0o755)
        self.assertEqual(mac.zip_mode("Contents/Resources/Data/tool", True), 0o755)
        self.assertEqual(mac.zip_mode("Contents/Info.plist", False), 0o644)
        self.assertEqual(mac.zip_mode("Contents/Resources/Data/globalgamemanagers", False), 0o644)

    def test_link_must_stay_inside(self) -> None:
        self.assertTrue(mac.link_stays_inside("Contents/Frameworks/A.framework/Versions/Current", "A"))
        self.assertTrue(mac.link_stays_inside("Contents/Frameworks/A.framework/A", "Versions/Current/A"))
        self.assertFalse(mac.link_stays_inside("Contents/x", "../../../etc"))
        self.assertFalse(mac.link_stays_inside("Contents/x", "/usr/lib/x"))

    def test_link_chains_are_followed(self) -> None:
        # The same rules as the Mac launcher: a chain of "." links, entries below a link, links to their own folder or above,
        # and a link that only escapes through another link are all refused; a framework chain is fine.
        self.assertTrue(mac.link_problems({"p1": ".", "p1/p2": ".", "p1/p2/x/y/q": "../../../.."}, ["p1", "p1/p2", "p1/p2/x/y/q", "x/y/f"]))
        self.assertTrue(mac.link_problems({"Contents/up": ".."}, ["Contents/up"]))
        self.assertTrue(mac.link_problems({"C/a/b/c/L2": "../../../q", "C/a/b/c/L1": "L2/../../../../../escaped"},
                                          ["C/a/b/c/L2", "C/a/b/c/L1"]))
        self.assertTrue(mac.link_problems({"a": "b", "b": "a/x"}, ["a", "b"]))
        self.assertEqual(mac.link_problems({"F.framework/Versions/Current": "A", "F.framework/F": "Versions/Current/F"},
                                           ["F.framework/Versions/A/F", "F.framework/Versions/Current", "F.framework/F"]), [])

    def test_zip_layout_and_modes(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            app = Path(folder) / "BlueMapQuest.app"
            (app / "Contents/MacOS").mkdir(parents=True)
            (app / "Contents/Frameworks").mkdir()
            (app / "Contents/Resources/Data").mkdir(parents=True)
            (app / "Contents/MacOS/BlueMapQuest").write_bytes(fat(0x01000007, 0x0100000C))
            (app / "Contents/Frameworks/UnityPlayer.dylib").write_bytes(fat(0x01000007, 0x0100000C))
            (app / "Contents/Resources/Data/helper").write_bytes(thin(0x0100000C))
            (app / "Contents/Resources/Data/level0").write_bytes(b"data")
            with (app / "Contents/Info.plist").open("wb") as stream:
                plistlib.dump({"CFBundleExecutable": "BlueMapQuest"}, stream)
            target = Path(folder) / "out.zip"
            counts = mac.write_app_zip(app, target)
            modes = mac.inspect_zip_modes(target)
            top = "BlueMapQuest/BlueMapQuest.app/"
            self.assertTrue(all(name.startswith("BlueMapQuest/") for name in modes))
            self.assertEqual(modes[top + "Contents/MacOS/BlueMapQuest"], (3, stat.S_IFREG | 0o755))
            self.assertEqual(modes[top + "Contents/Frameworks/UnityPlayer.dylib"], (3, stat.S_IFREG | 0o755))
            self.assertEqual(modes[top + "Contents/Resources/Data/helper"], (3, stat.S_IFREG | 0o755))
            self.assertEqual(modes[top + "Contents/Resources/Data/level0"], (3, stat.S_IFREG | 0o644))
            self.assertEqual(modes[top + "Contents/Info.plist"], (3, stat.S_IFREG | 0o644))
            self.assertEqual(modes[top + "Contents/"], (3, stat.S_IFDIR | 0o755))
            self.assertEqual(counts["executables"], 3)
            first = target.read_bytes()
            again = Path(folder) / "again.zip"
            mac.write_app_zip(app, again)
            self.assertEqual(first, again.read_bytes(), "zip must be reproducible")
            with zipfile.ZipFile(target) as archive:
                self.assertEqual(archive.read(top + "Contents/Resources/Data/level0"), b"data")

    @unittest.skipUnless(hasattr(os, "symlink"), "no symlinks")
    def test_symlinks_stay_symlinks(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            app = Path(folder) / "BlueMapQuest.app"
            versions = app / "Contents/Frameworks/A.framework/Versions"
            (versions / "A").mkdir(parents=True)
            try:
                os.symlink("A", versions / "Current", target_is_directory=True)
            except OSError:
                self.skipTest("symlinks need extra rights on this Windows account")
            target = Path(folder) / "out.zip"
            counts = mac.write_app_zip(app, target)
            self.assertEqual(counts["symlinks"], 1)
            name = "BlueMapQuest/BlueMapQuest.app/Contents/Frameworks/A.framework/Versions/Current"
            self.assertEqual(stat.S_IFMT(mac.inspect_zip_modes(target)[name][1]), stat.S_IFLNK)
            with zipfile.ZipFile(target) as archive:
                self.assertEqual(archive.read(name), b"A")


class MachO(unittest.TestCase):
    def test_fat_header(self) -> None:
        self.assertEqual(mac.macho_archs(fat(0x01000007, 0x0100000C)), ["x86_64", "arm64"])
        self.assertEqual(mac.macho_archs(fat(0x0100000C, 0x01000007, magic=mac.FAT_MAGIC_64)), ["arm64", "x86_64"])
        mac.require_universal(mac.macho_archs(fat(0x01000007, 0x0100000C)), "fake")

    def test_thin_and_other_files(self) -> None:
        self.assertEqual(mac.macho_archs(thin(0x0100000C)), ["arm64"])
        with self.assertRaises(mac.ProbeError):
            mac.require_universal(mac.macho_archs(thin(0x0100000C)), "thin")
        with self.assertRaises(mac.ProbeError):
            mac.require_universal(mac.macho_archs(b"MZ" + b"\0" * 100), "exe")
        java = struct.pack(">IHH", 0xCAFEBABE, 0, 52) + b"\0" * 64
        self.assertIsNone(mac.macho_archs(java))
        self.assertIsNone(mac.macho_archs(b"\xca\xfe"))

    def test_file_archs_reads_from_disk(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "bin"
            path.write_bytes(fat(0x01000007, 0x0100000C))
            self.assertEqual(mac.file_archs(path), ["x86_64", "arm64"])


class InfoPlist(unittest.TestCase):
    def make(self, folder: str, **values) -> Path:
        app = Path(folder) / "BlueMapQuest.app"
        (app / "Contents/MacOS").mkdir(parents=True)
        (app / "Contents/MacOS/BlueMapQuest").write_bytes(b"x")
        info = {"CFBundleExecutable": "BlueMapQuest", "CFBundleIdentifier": mac.BUNDLE_ID,
                "CFBundleShortVersionString": mac.PREVIEW_VERSION, **values}
        with (app / "Contents/Info.plist").open("wb") as stream:
            plistlib.dump(info, stream)
        return app

    def test_good_plist(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(mac.check_info_plist(self.make(folder))["CFBundleIdentifier"], "nl.bluemap.quest")

    def test_wrong_values_fail(self) -> None:
        for values in ({"CFBundleIdentifier": "nl.bluemap.migration.probe"},
                       {"CFBundleShortVersionString": "0.1"}, {"CFBundleExecutable": "Missing"}):
            with tempfile.TemporaryDirectory() as folder, self.assertRaises(mac.ProbeError):
                mac.check_info_plist(self.make(folder, **values))


class UnityGuard(unittest.TestCase):
    def test_refuses_when_unity_runs(self) -> None:
        running = lambda *a, **k: Completed('"Unity.exe","4242","Console","1","2.000.000 K"\n')
        self.assertEqual(mac.unity_processes(running), [4242])
        with self.assertRaises(mac.ProbeError) as caught:
            mac.refuse_if_unity_running(running)
        self.assertIn("4242", str(caught.exception))

    def test_runs_when_no_unity(self) -> None:
        idle = lambda *a, **k: Completed("INFO: No tasks are running which match the specified criteria.\n")
        self.assertEqual(mac.unity_processes(idle), [])
        mac.refuse_if_unity_running(idle)

    def test_main_checks_before_anything_else(self) -> None:
        source = (ROOT / "tools/build_unity_mac.py").read_text(encoding="utf-8")
        body = source.split("def main() -> None:")[1]
        self.assertLess(body.index("refuse_if_unity_running()"), body.index("check_editor(editor)"))
        self.assertLess(body.index("refuse_if_unity_running()", body.index("disposable_build_directory")),
                        body.index("run_hidden("))


class ShaderLog(unittest.TestCase):
    def test_metal_lines_are_found(self) -> None:
        log = ("Compiled shader 'BlueMap/Additive' in 0.20s\n"
               "    metal (total internal programs: 2, unique: 2)\n"
               "Compiled shader 'Hidden/BlueMapWarmStory' in 0.30s\n")
        summary = mac.shader_metal_summary(log)
        self.assertEqual(summary["BlueMap/Additive"]["metalPrograms"], ["metal (total internal programs: 2, unique: 2)"])
        self.assertTrue(summary["Hidden/BlueMapWarmStory"]["compiledInLog"])
        self.assertEqual(summary["Hidden/BlueMapWarmStory"]["metalPrograms"], [])
        self.assertFalse(summary["BlueMap/Multiply"]["compiledInLog"])

    def test_unity6_log_format(self) -> None:
        log = ('Compiling shader "BlueMap/Multiply"\n  Pass "" (vp)\n    Target graphics API: metal\n'
               "Serialized binary data for shader BlueMap/Multiply in 0.00s\n"
               "    metal (total internal programs: 2, unique: 2)\n")
        summary = mac.shader_metal_summary(log)
        self.assertTrue(summary["BlueMap/Multiply"]["compiledInLog"])
        self.assertEqual(summary["BlueMap/Multiply"]["metalPrograms"], ["metal (total internal programs: 2, unique: 2)"])


def signed_slice(info: bytes = b"plist", resources: bytes = b"seal", adhoc: bool = True) -> bytes:
    """A tiny thin arm64 Mach-O with an ad-hoc CodeDirectory over 4096-byte pages."""
    import hashlib
    limit = 5000
    body = bytearray(struct.pack("<IIIIIIII", 0xFEEDFACF, 0x0100000C, 0, 2, 1, 16, 0, 0))
    body += struct.pack("<IIII", 0x1D, 16, limit, 0)  # LC_CODE_SIGNATURE dataoff/datasize patched below
    body += bytes(range(256)) * ((limit - len(body)) // 256 + 1)
    body = body[:limit]
    ident = b"test\0"
    count = (limit + 4095) // 4096
    body[32 + 12:32 + 16] = struct.pack("<I", 20 + 40 + len(ident) + 32 * (3 + count))
    pages = [bytes(body[i:i + 4096]) for i in range(0, limit, 4096)]
    special = [hashlib.sha256(resources).digest(), b"\0" * 32, hashlib.sha256(info).digest()]  # slots 3, 2, 1
    hash_offset = 40 + len(ident) + 32 * len(special)
    directory = struct.pack(">IIIIIIIIIBBBB", 0xFADE0C02, 0, 0x20400, 2 if adhoc else 0, hash_offset, 40,
                            len(special), len(pages), limit, 32, 2, 0, 12)
    directory += ident + b"".join(special) + b"".join(hashlib.sha256(page).digest() for page in pages)
    blob = struct.pack(">III", 0xFADE0CC0, 0, 1) + struct.pack(">II", 0, 20) + directory
    assert struct.unpack_from("<I", body, 32 + 12)[0] == len(blob)
    return bytes(body) + blob


class AdhocSignature(unittest.TestCase):
    def test_good_signature(self) -> None:
        rows = mac.verify_adhoc_signature(signed_slice(), b"plist", b"seal")
        self.assertEqual(rows[0]["arch"], "arm64")
        self.assertTrue(rows[0]["pagesVerified"] and rows[0]["infoPlistBound"] and rows[0]["resourcesBound"])
        self.assertEqual(rows[0]["identifier"], "test")

    def test_changed_byte_fails(self) -> None:
        data = bytearray(signed_slice())
        data[4500] ^= 1
        with self.assertRaises(mac.ProbeError):
            mac.verify_adhoc_signature(bytes(data))

    def test_wrong_plist_or_seal_fails(self) -> None:
        with self.assertRaises(mac.ProbeError):
            mac.verify_adhoc_signature(signed_slice(), info_plist=b"other")
        with self.assertRaises(mac.ProbeError):
            mac.verify_adhoc_signature(signed_slice(), resources=b"other")

    def test_not_adhoc_fails(self) -> None:
        with self.assertRaises(mac.ProbeError):
            mac.verify_adhoc_signature(signed_slice(adhoc=False))

    def test_rcodesign_empty_cms_message_only(self) -> None:
        known = ("@0: CMS error: missing further values (at position 0)\n"
                 "@1: CMS error: missing further values (at position 0)\n"
                 "Error: problems reported during verification\n")
        self.assertTrue(mac.only_empty_cms_problems(known))
        self.assertFalse(mac.only_empty_cms_problems(known + "@0: code digest mismatch for slot 3\n"))
        self.assertFalse(mac.only_empty_cms_problems(""))


if __name__ == "__main__":
    unittest.main()
