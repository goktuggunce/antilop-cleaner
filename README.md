# Antilop Cleaner

**Download** · [Windows x64 v1.9.2 (.exe)](https://github.com/goktuggunce/antilop-cleaner/releases/download/v1.9.2/Antilop-Cleaner-Setup-v1.9.2.exe) · [macOS v1.9.3 for Apple silicon & Intel (.dmg)](https://github.com/goktuggunce/antilop-cleaner/releases/download/macos-v1.9.3/Antilop-Cleaner-macOS-v1.9.3.dmg) · [All releases](https://github.com/goktuggunce/antilop-cleaner/releases)

Antilop Cleaner is a lightweight disk cleaner for Windows and macOS. It finds temporary files, old installers, and caches that take up disk space. You choose what to delete. The interface is available in English and Turkish.

- **Cleanup** lists temporary files, browser caches, game caches, package manager caches, and old installers. Windows also lists the contents of the Recycle Bin.
- **Disk usage** sorts folders from largest to smallest. On macOS, choose a folder to see what takes up space inside it. This view is read-only.
- **History** shows what you deleted and when.

## Installation

### Windows 10 and 11 (x64)

Download the setup `.exe` and run it. The installer sets up Antilop Cleaner for your Windows account only. On the last screen, you can create a desktop shortcut and launch the app. You can also run the portable executable directly.

The app uses .NET Framework 4.8 on Windows 10 and 11. It runs without administrator privileges and connects to GitHub to check for and download updates.

Open **Settings** in the lower-left corner to change the language or theme. You can also uninstall the app from there. **Confirming removal deletes your local settings and cleanup history.**

### macOS 13 or later (Apple silicon and Intel)

Download the DMG and its [Ed25519 signature](https://github.com/goktuggunce/antilop-cleaner/releases/download/macos-v1.9.3/Antilop-Cleaner-macOS-v1.9.3.dmg.sig). [Verify the download](macos/README.md#verify-a-download), open the DMG and drag **AntilopCleaner.app** into **Applications**. Eject the disk image and launch the installed copy. Apple has not notarized this build, so macOS may ask for approval on first launch.

**Upgrading from macOS v1.9.2?** Quit the app and replace it with v1.9.3 manually once. This restores the Antilop icon in Finder and Spotlight. Starting with v1.9.3, the app checks for Mac releases independently of Windows.

## Updates

Antilop Cleaner checks GitHub for stable updates at startup. You can also select **Settings → Check for updates**. No GitHub account, GitHub CLI installation, or access token is required. Cleanup still works offline.

- **Windows** downloads the installer and its signature file. The app verifies the file size, SHA-256 digest, signing certificate fingerprint, package signature, product name, and version. Once verification succeeds, the app closes and the setup wizard opens.
- **macOS** verifies the DMG against its Ed25519 signature and SHA-256 digest after you click **Update**. It checks the app identity and version before replacing the installed copy and relaunching.
- **Later** hides the notification for the rest of the session.

### Upgrading Windows from v1.9.0 or v1.9.1

Download the [latest installer](https://github.com/goktuggunce/antilop-cleaner/releases/latest) and run it over your existing installation. For a manual upgrade, you only need the `.exe` file.

The in-app updater in v1.9.1 requires an authenticated GitHub CLI session and an Antilop Games certificate trusted by Windows.

## Development

For the native SwiftUI app, see the [macOS build and test instructions](macos/README.md#build-and-test).

### Build the Windows app

Install the .NET SDK (tested with 11.0.100). Run the following commands from the repository root.

```powershell
dotnet build src/AntilopCleaner.App -c Release -p:DebugType=none -o dist
```

The portable app needs only `dist/AntilopCleaner.exe`. For distribution, rename it to `Antilop Cleaner.exe`. The version number is in [AntilopCleaner.App.csproj](src/AntilopCleaner.App/AntilopCleaner.App.csproj).

### Build the installer

After building the app in Release mode, compile the installer with Inno Setup 6.

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer/Antilop.iss
```

The output is `dist/Antilop Cleaner Setup.exe`. The installer registers the app in Windows Settings so you can uninstall it there. Silent installations create a desktop shortcut by default. Pass `/DESKTOP=0` to skip it.

### Run the tests

```powershell
dotnet test tests/AntilopCleaner.Tests
```

File operations in the tests use temporary folders created by the tests themselves. If you see “No test is available,” the project path may be too long. Try a shorter output path such as `-o C:\t`.

### Repository layout

| Path | Contents |
| --- | --- |
| [`macos/`](macos/) | Native SwiftUI app, tests and release tools. |
| `src/AntilopCleaner.Core` | Scanning, deletion, disk usage, and history. The app compiles these files directly to produce a single executable. |
| `src/AntilopCleaner.Core/Rules.cs` | Cleanup rules. Add new cleanup categories here. |
| `src/AntilopCleaner.Core/KnownPlaces.cs` | Folder descriptions for the Disk usage view. |
| `src/AntilopCleaner.App` | WPF interface. See `Texts.cs` for translations and `Theme.cs` for colors. |
| `tests` | Unit tests. |
| `tools/Probe` | Development tool for capturing screenshots and testing deletion in temporary folders. The `clean` scenario leaves a 1 MB file named `antilop-test-kurulum.exe` in the Recycle Bin. |
| `docs` | Design notes from the first release. This README describes the current behavior. |

### Windows cleanup safety rules

Preserve these rules when changing the app. The test suite covers most of them.

1. Scanning never deletes files.
2. **OK to delete** includes only files that applications recreate. These items are selected by default and permanently deleted after confirmation.
3. **Check before deleting** includes anything the user may still need. These items start unchecked. Selected files go to the Recycle Bin. Selecting the Recycle Bin itself permanently empties it.
4. Exclude files created or modified in the last 24 hours. Use the later of the two timestamps.
5. Recheck each path immediately before deletion. It must still be under its original root, contain no intervening links, and remain unchanged since the scan.
6. Rename folders before deleting them. If an open file prevents Windows from renaming a folder, leave the entire folder intact.
7. Leave a running application's cache alone. Never force an application to close.
8. In browser profiles, delete only explicitly named cache folders. Leave adjacent cookies and session data untouched.

## Publishing a release

For a [Mac-only release](macos/README.md#github-releases-and-updates), use `macos-vX.Y.Z` and leave GitHub’s **Latest** flag on the Windows-compatible release.

For a joint release:

1. Set the same three-part version in both app projects.
2. Build and sign the Windows installer using the script below. [Build and sign the macOS package](macos/README.md#build-a-signed-release-on-the-signing-mac).
3. Create a draft GitHub release with the matching tag, such as `v1.9.4`. Attach `Antilop-Cleaner-Setup-v1.9.4.exe`, `Antilop-Cleaner-macOS-v1.9.4.dmg` and the corresponding `.exe.sig` and `.dmg.sig` files.
4. Verify all four assets, publish the stable release and update the versioned download links above.

### Sign with the Antilop Games certificate

You need the Windows SDK, Inno Setup 6, and the Antilop Games code-signing certificate in the current user's Windows certificate store. Replace `CERTIFICATE_THUMBPRINT` with the certificate's thumbprint.

```powershell
./installer/Sign-Release.ps1 -Thumbprint CERTIFICATE_THUMBPRINT
```

The script builds the app, signs the executable and installer with SHA-256, adds DigiCert timestamps, verifies the signatures, and creates the detached `.sig` file. The private key stays in the Windows certificate store.

The updater checks the fingerprint of the current Antilop Games certificate. Before switching certificates, publish a transition release that recognizes the new certificate and sign that release with the old certificate.

## Known limitations

- The installer uses a self-signed Antilop Games certificate. Windows may display a security warning on other computers.
- The app has not been tested on Windows 10 or on a system that boots from a hard disk drive (HDD).
- **Disk usage** lists folders that require administrator privileges separately because it cannot measure them. It may count some files in the Windows folder twice.

## Roadmap

- Switch to a publicly trusted code-signing certificate.

## License

[MIT](LICENSE) © 2027 Antilop Games
