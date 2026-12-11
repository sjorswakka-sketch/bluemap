# Releasing the Mac version

Everything lives in this one repository. Windows and Mac differ only in their files and texts:

| | Windows | Mac |
|---|---|---|
| Game release | `unity-phaseNN-preview-<sha8>` (Windows zip + proofs) | `unity-phaseNN-mac-preview-<sha8>` (macOS zip, `SHA256SUMS.txt`, `receipt.json`), its own pre-release |
| Game list | `migration/preview.json` | `migration/preview-mac.json` |
| Launcher release | `launcher-v<x.y.z>` (`BlueMapLauncher.exe`, the "Latest" release) | `launcher-mac-v<x.y.z>` (`BlueMapLauncher-Mac.zip`, pre-release) **plus a copy on the Latest release** |
| Launcher list | `migration/launcher.json` | `migration/launcher-mac.json` |
| Stable link | `releases/latest/download/BlueMapLauncher.exe` | `releases/latest/download/BlueMapLauncher-Mac.zip` |
| News | `migration/news.json`, shared; key `launcherVersion` | same file; key `macLauncherVersion` |

Every Mac release is a pre-release, so "Latest" always stays the Windows launcher release. The Mac launcher only updates itself
from exactly `releases/download/launcher-mac-v<version>/BlueMapLauncher-Mac.zip`; the copy on Latest is only for the stable
download link.

All tools below do a dry run unless `--publish` is given. `--publish` reads `GH_TOKEN` from the environment (for example
`GH_TOKEN=$(gh auth token)`), uploads into a draft, downloads every file back and compares SHA256, and only then publishes.
A published release or asset is never replaced (except an older Mac launcher copy on Latest, only with `--replace-old-copy`).

Before anything: commit and push the Mac work, and check that no Unity editor is running (`tasklist | findstr Unity.exe`).

## The very first Mac release: order

Until `migration/preview-mac.json` is on the branch, a Mac launcher only shows "Er is nog geen Mac-versie gepubliceerd" (the list
gives 404). So the first time:

1. Publish the game (below) and push `migration/preview-mac.json`.
2. Publish the Mac launcher (below) and push `migration/launcher-mac.json` and `migration/news.json`.
3. Only then push the README, `migration/DOWNLOADS.md` and `launcher/LEESMIJ.md` texts that link to `BlueMapLauncher-Mac.zip`.

## Game (per game version, after the Windows release of that version)

```
python tools/build_unity_mac.py --editor "C:/Program Files/Unity/Hub/Editor/6000.3.26f1/Editor/Unity.exe" --rcodesign <rcodesign.exe> --output <new folder outside the repo>
python tools/publish_unity_mac.py --build <folder>                                    # dry run, must say VALIDATED
python tools/publish_unity_mac.py --build <folder> --publish --output <folder>/mac-publication.json
python tools/write_mac_preview_manifest.py --build <folder> --publication <folder>/mac-publication.json --update-docs
python -m unittest tests.migration.test_mac_launcher tests.migration.test_mac_release
```

Then commit and push `migration/preview-mac.json` and `migration/DOWNLOADS.md`. Never build with `--allow-uncommitted` for a
release: the publisher refuses a build whose receipt says `sourceTreeClean: false`. The build's commit must be on the main branch
on GitHub. `write_mac_preview_manifest.py --from-github` reads the published release instead of the report.

## Mac launcher (when `LauncherVersion` in `Assets/Launcher/MacLauncherCore.cs` changes)

```
python tools/build_mac_launcher.py --output <new folder outside the repo> --unity
python tools/publish_mac_launcher.py --zip <folder>/BlueMapLauncher-Mac.zip           # dry run, must say VALIDATED
python tools/publish_mac_launcher.py --zip <folder>/BlueMapLauncher-Mac.zip --publish --output <folder>/launcher-publication.json
python tools/write_mac_launcher_manifest.py --zip <folder>/BlueMapLauncher-Mac.zip
python -m unittest tests.migration.test_launcher tests.migration.test_mac_launcher tests.migration.test_mac_release
```

Then commit and push `migration/launcher-mac.json` and `migration/news.json` (now with `macLauncherVersion`). Upload first, push
the lists after, so no launcher is ever sent to a file that is not there yet.

The build writes `receipt.json` next to the zip (source commit, whether the source was clean, zip SHA256). The publisher refuses a
zip without it, a zip that differs from it, a build with uncommitted launcher files (`sourceTreeClean: false`), and a `--commit`
other than the receipt's: every Mac launcher updates itself to what is published, so it must be exactly a pushed commit. The zip
has fixed entry times, so building the same commit again gives the same zip.

`publish_mac_launcher.py --publish` makes pre-release `launcher-mac-v<version>` and copies the zip onto the current Latest release
(it must be a `launcher-v<x.y.z>` release holding `BlueMapLauncher.exe`). It then downloads the public link
`releases/latest/download/BlueMapLauncher-Mac.zip` and checks its SHA256. If Latest already holds an older Mac zip, that copy is kept
(it updates itself on first start) unless `--replace-old-copy` is given. With that flag the local zip is checked first; if the
upload then fails, the stable link is broken until a good copy is attached, and the tool prints how to recover
(`--attach-only --publish`).

## After every new Windows launcher release

A new `launcher-v<x.y.z>` becomes Latest without the Mac zip, so the stable Mac link would break. Copy the current Mac launcher onto it:

```
python tools/publish_mac_launcher.py --zip <current BlueMapLauncher-Mac.zip> --attach-only --publish --output <report.json>
```

`--attach-only` checks that `launcher-mac-v<version>` already holds exactly this zip before copying it.

## Not possible here

There is no Mac on the build PC: the apps are built, ad-hoc signed with rcodesign and inspected, never run. Gatekeeper, the first
open, the self-update swap on a real Mac, Retina and Metal output need a tester with a Mac. Players open the launcher once with
right-click > Open (macOS 15+: System Settings > Privacy & Security > Open Anyway). Files the launcher downloads itself get no
quarantine flag, so the game needs no extra step.

## For the Mac tester

Please report the macOS version, the Mac model (Apple Silicon or Intel) and, where asked, a screenshot.

1. First open: right-click > Open (macOS 15+: Open Anyway). Then **Hier installeren** on the first start must work.
2. Launcher window: a close-up screenshot. The pixel art and font must be sharp (Retina support is on and the window draws four
   screen pixels per game pixel on Retina). The window should be about 668 x 680 points.
3. Folder chooser (**Andere map…**): does it open in front of the window? Pick a folder in Documents: does macOS ask for access,
   and does the launcher show the "standaardmap of /Users/Shared" hint if you refuse?
4. Self-update: install launcher 1.0.0 in /Applications, publish 1.0.1 (or point a test build at it) and start 1.0.0. The new
   launcher must start by itself after the old one quits (the swap script outlives the launcher). If macOS says the launcher was
   "prevented from modifying apps", check whether **Privacy & Security > App Management** for BlueMapLauncher fixes it.
5. Started straight from Downloads (translocated): the window must say to move it to Apps (Programma's).
6. The game: does it start from the launcher without any extra step? Window size and frames per second in windowed mode and in
   fullscreen (fullscreen uses the panel's full resolution), on Apple Silicon and on Intel if possible.
7. Saves: a new game saves under `~/Library/Application Support/BlueMapQuestUnity`; **Opslag en import** finds a Godot save in
   `~/Library/Application Support/Godot/app_userdata/Bluemap Quest`.
