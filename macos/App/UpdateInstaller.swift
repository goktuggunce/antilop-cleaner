import AppKit

enum UpdateInstaller {
    static let identifier = "com.antilopgames.AntilopCleaner"

    private static func run(_ tool: String, _ arguments: [String]) throws {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: tool)
        process.arguments = arguments
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        process.standardInput = FileHandle.nullDevice
        try process.run()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else { throw UpdateError.invalid }
    }

    static func verifyBundle(_ url: URL) throws {
        try run("/usr/bin/codesign", ["--verify", "--strict", "--all-architectures",
                                      "-R=identifier \"\(identifier)\"", url.path])
    }

    static func validateInfo(_ info: [String: Any], version: String, current: String) throws {
        guard info["CFBundleIdentifier"] as? String == identifier,
              info["CFBundleExecutable"] as? String == "AntilopCleaner",
              info["CFBundlePackageType"] as? String == "APPL",
              info["CFBundleSupportedPlatforms"] as? [String] == ["MacOSX"],
              info["CFBundleShortVersionString"] as? String == version,
              try MacRelease.components(current).lexicographicallyPrecedes(MacRelease.components(version))
        else { throw UpdateError.invalid }
    }

    static func stage(_ release: MacRelease, data: Data, signature: Data, destination: URL, current: String) throws {
        // Authenticate the complete image before writing it to disk or mounting it.
        try release.validate(data, signature: signature)
        guard try MacRelease.components(current).lexicographicallyPrecedes(MacRelease.components(release.version))
        else { throw UpdateError.invalid }
        let fm = FileManager.default
        let work = fm.temporaryDirectory.appending(path: UUID().uuidString)
        try fm.createDirectory(at: work, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        let disk = work.appending(path: release.filename)
        let mount = work.appending(path: "volume")
        defer {
            try? fm.removeItem(at: disk)
            // Never recursively remove a mount point if detach failed.
            rmdir(mount.path)
            rmdir(work.path)
        }
        try data.write(to: disk, options: .withoutOverwriting)
        try run("/usr/bin/hdiutil", ["attach", "-readonly", "-nobrowse", "-noautoopen", "-mountpoint", mount.path, disk.path])
        defer { try? run("/usr/bin/hdiutil", ["detach", mount.path]) }
        let source = mount.appending(path: "AntilopCleaner.app")
        let values = try source.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey])
        guard values.isDirectory == true, values.isSymbolicLink != true else { throw UpdateError.invalid }
        try fm.copyItem(at: source, to: destination)
        try verifyBundle(destination)
        try validateInfo(readInfo(destination), version: release.version, current: current)
    }

    private static func readInfo(_ app: URL) throws -> [String: Any] {
        let plist = app.appending(path: "Contents/Info.plist")
        guard let info = try PropertyListSerialization.propertyList(from: Data(contentsOf: plist), format: nil)
                as? [String: Any] else { throw UpdateError.invalid }
        return info
    }

    static func swap(_ live: URL, with staged: URL, launch: () async throws -> Void) async throws {
        guard renamex_np(live.path, staged.path, UInt32(RENAME_SWAP)) == 0 else { throw UpdateError.install }
        do {
            try await launch()
        } catch {
            guard renamex_np(live.path, staged.path, UInt32(RENAME_SWAP)) == 0 else { throw UpdateError.install }
            throw error
        }
    }

    static func install(_ release: MacRelease) async throws {
        let live = Bundle.main.bundleURL
        let fd = open(live.path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC)
        guard fd >= 0 else { throw UpdateError.install }
        defer { close(fd) }
        guard flock(fd, LOCK_EX | LOCK_NB) == 0 else { throw UpdateError.install }
        let signature = try await ReleaseClient.fetch(release.signatureURL, limit: 64)
        guard signature.count == 64 else { throw UpdateError.invalid }
        let data = try await ReleaseClient.fetch(release.url, limit: release.bytes)
        let fm = FileManager.default
        let work = live.deletingLastPathComponent().appending(path: ".antilop-" + UUID().uuidString)
        do {
            try fm.createDirectory(at: work, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        } catch { throw UpdateError.install }
        let staged = work.appending(path: "AntilopCleaner.app")
        var swapping = false
        defer { if !swapping { try? fm.removeItem(at: work) } }
        try stage(release, data: data, signature: signature, destination: staged, current: MacRelease.current)
        try Task.checkCancellation()
        var original = stat()
        var current = stat()
        guard try readInfo(live)["CFBundleShortVersionString"] as? String == MacRelease.current,
              fstat(fd, &original) == 0, lstat(live.path, &current) == 0,
              FileIdentity(original) == FileIdentity(current) else { throw UpdateError.install }
        swapping = true
        do {
            try await swap(live, with: staged) {
                try await relaunch(live)
            }
            swapping = false
        } catch {
            // Keep the backup if the installed directory could not be restored.
            swapping = lstat(live.path, &current) != 0 || FileIdentity(current) != FileIdentity(original)
            throw UpdateError.install
        }
    }

    @MainActor private static func relaunch(_ url: URL) async throws {
        let configuration = NSWorkspace.OpenConfiguration()
        configuration.createsNewApplicationInstance = true
        _ = try await NSWorkspace.shared.openApplication(at: url, configuration: configuration)
    }
}
