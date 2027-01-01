# Antilop Cleaner for macOS

The native SwiftUI app targets macOS 13 or later on Apple silicon and Intel.
Open `AntilopCleaner.xcodeproj`, select the shared `AntilopCleaner` scheme and
My Mac, then press Command-R. The XCTest target requires macOS 14 or later.
Development was verified with Xcode 27.3 on Apple silicon. The Intel slice
was cross-compiled and has not been run on Intel hardware.

## Cleanup and history

Scan on demand. Every action starts unselected. The scanner accepts only
user-owned, single-link regular files in the specific paths and filename
patterns in `App/Scanner.swift`. Both creation and modification must be at
least 24 hours old. Enable Downloads separately for the 30-day rules.
Default locations remain enabled alongside additional locations.

### Relocated caches and Steam libraries

In Settings, choose Add folder, select the category, then choose its new
location. Repeat to scan multiple disks. Remove from list forgets the path
without touching files. Manually added paths are stored in local preferences.
Re-add a path if its drive is renamed or mounted elsewhere.

| Category | Folder to choose |
| --- | --- |
| Steam library | Library containing `steamapps`, or `steamapps` itself |
| Chromium browsers | Cache root containing profiles, profile cache root, `Cache` or `Cache_Data` |
| Firefox | Profiles folder, individual profile cache root or `cache2/entries` |
| GPU | Browser cache root or GPUCache, GrShaderCache or ShaderCache |
| Discord, VS Code | Relocated Cache_Data directory |
| Steam web, Epic Games | htmlcache or launcher cache root, or Cache_Data |
| npm | npm cache root containing `_cacache` and optionally `_logs` |
| pip | Cache root containing `http-v2` or `wheels` |
| NuGet, uv | HTTP cache or uv cache directory respectively |
| Homebrew | Homebrew cache root or its downloads directory |
| Xcode Module | DerivedData root or ModuleCache.noindex |

Two independent Settings toggles control discovery at scan time.

- Steam discovery reads modern and legacy `libraryfolders.vdf` records under
  Steam's `steamapps` and `config` directories. Only shader caches below
  `steamapps/shadercache` are eligible in additional libraries.
- Package discovery reads absolute paths from `npm_config_cache`,
  `NPM_CONFIG_CACHE`, `PIP_CACHE_DIR`, `UV_CACHE_DIR`,
  `NUGET_HTTP_CACHE_PATH` and `HOMEBREW_CACHE` in the app process environment.
  Use Add folder for settings only visible to a terminal shell.

Additional results show the scan root. Review and select files separately
for each location. Extra locations support Trash only, with uv remaining
read-only. Overlapping results count each eligible file once. A missing
or disconnected folder can be scanned again after reconnecting it.
History records the scan root for additional locations.

### Windows category coverage

| Windows rule | Mac scope and action |
| --- | --- |
| temp | Direct user temporary directory `.tmp` files, review for Trash |
| visual-studio | Windows installer-specific. Mac developer installers such as Xcode `.xip` archives fall under installers |
| npm | SHA-512 content blobs in npm's content-v2 cache, review for Trash |
| pip | HTTP v2 response bodies and cached wheels, review for Trash |
| uv | Read-only size under `~/.cache/uv`. Use [uv cache prune](https://docs.astral.sh/uv/concepts/cache/) separately for tool-managed maintenance |
| nuget | NuGet v3 HTTP cache data, review for Trash |
| shader | Chrome, Edge and Brave GPU and shader cache external entries, review for Trash |
| steam | Steam web cache, Trash or permanent deletion |
| steam-games | Steam shader files under numeric game IDs in configured libraries, review for Trash |
| epic | Epic Games Launcher webcache, Trash or permanent deletion |
| discord | Discord web cache, Trash or permanent deletion |
| chrome, edge, brave, opera | Chromium Simple Cache entries in recognized profiles, Trash or permanent deletion |
| firefox | Profile cache2 entries with 40-digit hexadecimal names, review for Trash |
| dumps | DiagnosticReports crash, hang and spin reports, review for Trash |
| ai | Direct `claude-*.tmp` and `codex-*.tmp` files in the user temporary directory, review for Trash |
| temp-project | Detect project markers in immediate temporary subfolders. Review in Finder only |
| installers | Downloads `.pkg`, `.dmg`, `.xip` and incomplete `.part`, `.crdownload`, `.opdownload` files aged 30 days or more, review for Trash |
| bin | Open Trash in Finder. Restoration and emptying remain separate Finder actions |

### Additional Mac options

- Review Homebrew download cache files, Xcode compiled module cache files,
  Xcode activity logs, CoreSimulator logs and archived user logs for Trash.
- VS Code Chromium cache entries support Trash or permanent deletion.
  npm debug logs support review for Trash.
- Each scan checks GUI bundle IDs and relevant command-line process names.
  Tool detection is conservative and may skip a cache while a related
  interpreter is running. Cancel stops remaining work.
- Clean opens a separate confirmation with totals for each action. The app
  rechecks allowed path components, parent and file identity, timestamps,
  ownership and links before each operation. Trash failures are reported
  and never retried as permanent deletion.
- History stores per-category counts, sizes, outcomes and names of reviewed
  items moved to Trash in
  `~/Library/Application Support/com.antilopgames.AntilopCleaner/History`.
  Tests use isolated folders and simulated Trash.
- Disk usage is read-only. It recursively totals logical file sizes per
  direct child, skips symlinks and counts hard links per path.

## Build and test

Run from `macos/`. The tests use temporary directories and synthetic dates.

```sh
xcodebuild -list -project AntilopCleaner.xcodeproj
xcodebuild -project AntilopCleaner.xcodeproj -scheme AntilopCleaner \
  -destination 'platform=macOS' -derivedDataPath build test
xcodebuild -project AntilopCleaner.xcodeproj -scheme AntilopCleaner \
  -configuration Release -destination 'generic/platform=macOS' \
  -derivedDataPath build ARCHS='arm64 x86_64' ONLY_ACTIVE_ARCH=NO build
app=build/Build/Products/Release/AntilopCleaner.app
lipo -archs "$app/Contents/MacOS/AntilopCleaner"
open "$app"
```

## GitHub releases and updates

Install macOS v1.9.3 manually once if you are upgrading from v1.9.2. Download both Mac assets
from the same release, verify the signature, then drag AntilopCleaner.app
into Applications. Run the installed copy from a writable location. Earlier
Developer ID-only preview builds cannot bootstrap this signing key.
The app uses an ad hoc code signature. Apple has not notarized this build,
so macOS may require explicit approval on first launch.

On launch the updater checks the 100 most recent GitHub releases anonymously.
It selects the highest newer stable Mac version from standalone `macos-vX.Y.Z`
and joint `vX.Y.Z` releases, skipping Windows-only releases. Settings
provides a persistent opt-out and a manual check. Later hides the notification
for the session. Downloads start only after Update. Offline cleanup still works.

For Mac-only builds use a stable `macos-vX.Y.Z` tag and publish with
`--latest=false`. Verify that `releases/latest` still points to a release
containing the matching Windows installer and signature. Attach both files:

- `Antilop-Cleaner-macOS-vX.Y.Z.dmg`
- `Antilop-Cleaner-macOS-vX.Y.Z.dmg.sig` (64 raw Ed25519 signature bytes over the complete final DMG)

The Mac client requires the GitHub SHA-256 asset digest, exact byte
count and a valid signature under the public key pinned in
`App/ReleaseClient.swift` before mounting the image. It checks the staged app's
code signature, bundle identity, platform and exact newer version, swaps it
into place and rolls back if macOS rejects relaunch. The update signature
authenticates the publisher independently of the ad hoc app signature.

### Verify a download

Use a trusted copy of the public key below. With OpenSSL 3, run these
commands in the download directory, adjusting the version to match the tag.

```sh
image=Antilop-Cleaner-macOS-v1.9.3.dmg
key=$(mktemp)
printf '%s' 'MCowBQYDK2VwAyEAihdFEBw2XNw7LTnU8ljmM2W+vDWIpaJzJFV2OmjCPrU=' | openssl base64 -d -A > "$key"
openssl pkeyutl -verify -pubin -keyform DER -inkey "$key" -rawin -in "$image" -sigfile "$image.sig"
rm "$key"
```

### Build a signed release on the signing Mac

The private key stays in the user's login Keychain under service
`com.antilopgames.AntilopCleaner.release`, account `ed25519`. Preserve a secure
backup of the signing key. Loss of the original key prevents existing
installations from accepting future updates. The separate signing utility
is excluded from the app. Its initialize command is for initial setup only.
The packaging script never creates or rotates keys and fails on a mismatch.

Set MARKETING_VERSION to the three-part Mac version and
increment CURRENT_PROJECT_VERSION for a new build. From `macos/` run:

```sh
xcodebuild -project AntilopCleaner.xcodeproj -scheme AntilopCleaner \
  -destination 'platform=macOS' -derivedDataPath build test
./Tools/package.sh
```

The script builds both architectures, checks the app, creates and verifies a
fresh DMG, signs it and prints checksums with the asset paths. Use both files
from the same `build/package.*/assets/` directory. Any change to the image
requires signing it again. Check both Mac assets before publishing a
stable release. Test an upgrade and relaunch on each supported architecture.
