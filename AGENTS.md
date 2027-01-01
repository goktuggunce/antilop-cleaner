# Antilop Cleaner

This guide applies to the whole repository. Read [README.md](README.md) for shipped features and commands. The notes in `docs/` describe earlier designs. Check the current implementation before relying on them.

## Working across platforms

- The shipping app is a Windows x64 WPF application targeting .NET Framework 4.8. Keep `src/`, `tests/`, `installer/`, and `tools/` in place. Moving them to a new directory would break existing build paths.
- The macOS app is planned. When asked to build it, use native Swift and SwiftUI under `macos/` in this repository. Keep its app, test targets, resources, and packaging scripts together. Keep Windows changes out of macOS-only work.
- Use the Windows app as a reference for behavior and terminology. Implement file access, permissions, running-app detection, Trash, signing, and updates with platform-specific APIs. Share small test fixtures or specifications where useful.
- Keep repository documentation and release notes in English. Ship both Turkish and English UI strings, including errors, confirmation dialogs, and accessibility labels.

## Starting on a Mac

1. Check `git status -sb`, `sw_vers`, `xcode-select -p`, `xcodebuild -version`, and `swift --version`. Inspect any existing Mac project before creating a target. Record the chosen minimum macOS version and supported architectures.
2. Start with a runnable app and a read-only scan using temporary fixtures. Keep discovery, selection, and deletion separate. Add safety tests before enabling any destructive operation.
3. Build toward Cleanup, Disk usage, History, and Settings. Keep scanning off the main thread, support cancellation, and clearly distinguish inaccessible folders from empty ones.
4. Once the project exists, document the actual Xcode project or workspace, shared scheme, build and test commands, and DMG packaging steps in `macos/README.md`. Use `xcodebuild -list` to discover schemes. Run the Mac tests and launch the app on a Mac before claiming it works.
5. Treat Apple silicon and Intel as distribution targets. Report which architectures were built and which were actually tested. Keep signing credentials out of the repository. Verify signing and notarization separately before describing a DMG as ready for public distribution.

## Product and interface

Preserve the Antilop Games identity, purple accents, and translucent surfaces. The current icon is [icon.png](src/AntilopCleaner.App/Assets/icon.png). Use native macOS window controls and materials with appropriate fallbacks. Keep the Windows traffic-light buttons on the right.

Keep Settings at the lower left, with persistent language and System, Light, and Dark options. Respect reduced motion and reduced transparency. Check both languages and themes at the smallest supported window size. Keep the selection summary visible without covering results. Show permanent deletion separately from moving items to Trash.

## File safety

- Scanning and disk usage are read-only. Never delete files at launch, during a scan, or without explicit confirmation of the selected items.
- Only known, regenerable data may be preselected for permanent deletion. Leave uncertain items unchecked and move them to Trash or the Recycle Bin after review. If that operation fails, report the failure. Never fall back to permanent deletion.
- Emptying Trash is a separate irreversible choice. Never empty the user's real Trash or Recycle Bin during testing.
- Exclude recently created or modified items from ordinary cleanup. Use the later timestamp and a minimum age of 24 hours. Preserve stricter category rules such as 30 days for old installers.
- Immediately before acting, verify each item's identity, location under the allowed root, timestamps, and link-free path. Skip changed, inaccessible, redirected, or ambiguous items. Do not assume Windows rename or file-lock behavior on macOS.
- Skip caches of running apps. Never force-quit an app. Target specific cache directories only. Protect profiles, cookies, sessions, credentials, save games, projects, and personal documents.
- On macOS, request only the access a feature needs. Avoid broad deletion rules for Library, Downloads, or developer directories. Never treat an entire folder as disposable based on its name alone.
- Test with isolated temporary roots and a simulated Trash. Cover recent files, symlinks, changes after scanning, denied access, running apps, cancellation, and partial failures. Keep cleanup history local.

## Windows checks

Run from the repository root on Windows when changing the Windows app.

```powershell
dotnet build src/AntilopCleaner.App -c Release -p:DebugType=none -o dist
dotnet test tests/AntilopCleaner.Tests
```

See [Rules.cs](src/AntilopCleaner.Core/Rules.cs) for cleanup categories and [UpdateTests.cs](tests/AntilopCleaner.Tests/UpdateTests.cs) for release checks. The Windows core compiles into the app. The `tools/Probe` clean scenario touches the real Recycle Bin. Avoid it for routine verification.

## Updates and releases

- Keep update checks anonymous and optional for normal operation. No GitHub CLI, login, or embedded token should be required. A network failure must leave local cleanup usable. Only start installation after the user chooses Update.
- The [Windows updater](src/AntilopCleaner.App/ReleaseClient.cs) reads GitHub's latest stable release. It expects a numeric `vX.Y.Z` tag, `Antilop-Cleaner-Setup-vX.Y.Z.exe`, and its matching `.exe.sig`. A Mac-only latest release would break Windows update discovery. Publish both platforms together or design and test separate release feeds first.
- Keep Windows signature, certificate, digest, product, and version checks intact. Verify Mac updates against the expected Mac publisher and app identity. Reject missing or invalid signatures, wrong-platform packages, and downgrades.
- Keep private keys, tokens, certificates with private keys, local account details, and build artifacts out of Git. Use the contributor's GitHub noreply address for commits. Check the local Git identity on a fresh clone.
- Respect protected branches and tags. Do not force-push, change repository protections, or publish releases as part of ordinary development. Report the tests actually run and any platform checks still outstanding.
