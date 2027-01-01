import Foundation

enum Rule: String, Sendable {
    case cache, temporary, reports, installers, npmLogs, incomplete, firefox
    case npm, pip, wheels, nuget, homebrew, xcodeLogs, simulator, rotatedLogs
    case steamShaders, gpu, ai, uv, projects, modules

    var bulkReview: Bool {
        [.npm, .pip, .wheels, .nuget, .homebrew, .firefox, .gpu, .steamShaders, .modules].contains(self)
    }
    var minimumDays: Int { self == .installers || self == .incomplete ? 30 : 1 }

    func accepts(_ name: String) -> Bool {
        guard safeComponent(name) else { return false }
        let lower = name.lowercased()
        switch self {
        case .cache:
            let chars = name.utf8
            return chars.count == 18 && chars.prefix(16).allSatisfy { (48...57).contains($0) || (97...102).contains($0) }
                && (name.hasSuffix("_0") || name.hasSuffix("_1") || name.hasSuffix("_s"))
        case .temporary: return lower.hasSuffix(".tmp") && !Rule.ai.accepts(name)
        case .ai: return (lower.hasPrefix("codex-") || lower.hasPrefix("claude-")) && lower.hasSuffix(".tmp")
        case .reports: return [".ips", ".crash", ".spin", ".hang"].contains(where: lower.hasSuffix)
        case .installers: return [".pkg", ".dmg", ".xip"].contains(where: lower.hasSuffix)
        case .incomplete: return [".crdownload", ".opdownload", ".part"].contains(where: lower.hasSuffix)
        case .npmLogs: return lower.hasSuffix("-debug-0.log")
        case .firefox: return name.utf8.count == 40 && name.allSatisfy(\.isHexDigit)
        case .npm: return name.utf8.count == 124 && name.allSatisfy(\.isHexDigit)
        case .pip: return name.utf8.count == 61 && name.hasSuffix(".body") && name.dropLast(5).allSatisfy(\.isHexDigit)
        case .wheels: return lower.hasSuffix(".whl")
        case .nuget: return lower.hasSuffix(".dat")
        case .homebrew:
            return name.utf8.count > 66 && name.prefix(64).allSatisfy(\.isHexDigit)
                && name.dropFirst(64).hasPrefix("--") && !lower.hasSuffix(".incomplete")
        case .modules: return lower.hasSuffix(".pcm")
        case .xcodeLogs: return lower.hasSuffix(".xcactivitylog")
        case .simulator: return lower.hasSuffix(".log") || lower.hasSuffix(".log.gz")
        case .rotatedLogs: return lower.hasSuffix(".log.gz") || lower.hasSuffix(".log.old")
        case .steamShaders: return lower.hasSuffix(".foz") || lower.hasSuffix(".toc")
        case .gpu: return name.hasPrefix("f_") && name.count == 8 && name.dropFirst(2).allSatisfy(\.isHexDigit)
        case .projects, .uv: return false
        }
    }
}

private func safeComponent(_ name: String) -> Bool {
    !name.isEmpty && !name.hasPrefix(".") && !name.contains("/") &&
        !name.unicodeScalars.contains { CharacterSet.controlCharacters.contains($0) }
}

struct Location: Sendable {
    let name: String
    let bundleID: String
    let folder: URL
    var rule: Rule = .cache
    // Each expression must match a complete directory component at that depth.
    var routes: [[String]] = [[]]
    var processes: [String] = []
    var extra = false
    var allowsPermanent: Bool { rule == .cache && !extra }

    func allows(_ directories: [String], leaf: Bool) -> Bool {
        guard directories.allSatisfy(safeComponent) else { return false }
        return routes.contains { route in
            guard leaf ? directories.count == route.count : directories.count <= route.count else { return false }
            return zip(directories, route).allSatisfy { value, pattern in
                value.range(of: "^(?:" + pattern + ")$", options: .regularExpression) != nil
            }
        }
    }

    static func sources(includeDownloads: Bool) -> [Location] {
        let support = URL.applicationSupportDirectory
        let caches = URL.cachesDirectory
        let library = URL.libraryDirectory
        let home = URL.homeDirectory
        let chromium = [["Default|Profile [0-9]+", "Cache", "Cache_Data"]]
        let hash = "[0-9a-f]{2}"
        let steam = "com.valvesoftware.steam"
        let xcode = "com.apple.dt.Xcode"
        var list = [
            Location(name: "Google Chrome", bundleID: "com.google.Chrome",
                     folder: caches.appending(path: "Google/Chrome"), routes: chromium),
            Location(name: "Microsoft Edge", bundleID: "com.microsoft.edgemac",
                     folder: caches.appending(path: "Microsoft Edge"), routes: chromium),
            Location(name: "Brave", bundleID: "com.brave.Browser",
                     folder: caches.appending(path: "BraveSoftware/Brave-Browser"), routes: chromium),
            Location(name: "Opera", bundleID: "com.operasoftware.Opera",
                     folder: caches.appending(path: "com.operasoftware.Opera"), routes: chromium + [["Cache", "Cache_Data"]]),
            Location(name: "Firefox", bundleID: "org.mozilla.firefox",
                     folder: caches.appending(path: "Firefox/Profiles"), rule: .firefox,
                     routes: [["[A-Za-z0-9_-]+[.].+", "cache2", "entries"]]),
            Location(name: "Visual Studio Code", bundleID: "com.microsoft.VSCode",
                     folder: support.appending(path: "Code/Cache/Cache_Data")),
            Location(name: "Discord", bundleID: "com.hnc.Discord",
                     folder: support.appending(path: "discord/Cache/Cache_Data")),
            Location(name: "Steam", bundleID: steam,
                     folder: support.appending(path: "Steam/config/htmlcache"), routes: chromium + [["Cache", "Cache_Data"]],
                     processes: ["steam_osx", "steamwebhelper"]),
            Location(name: "steamShaders", bundleID: steam,
                     folder: support.appending(path: "Steam/steamapps/shadercache"), rule: .steamShaders,
                     routes: [["[0-9]+"], ["[0-9]+", "fozpipelinesv[0-9]+"]], processes: ["steam_osx", "steamwebhelper"]),
            Location(name: "Epic Games", bundleID: "com.epicgames.EpicGamesLauncher",
                     folder: caches.appending(path: "com.epicgames.EpicGamesLauncher"),
                     routes: [["webcache(_[0-9]+)?", "Cache", "Cache_Data"],
                              ["webcache(_[0-9]+)?", "Default", "Cache", "Cache_Data"]],
                     processes: ["epicgameslauncher", "epicwebhelper"]),
            Location(name: "npm", bundleID: "", folder: home.appending(path: ".npm/_logs"), rule: .npmLogs, processes: ["node", "npm"]),
            Location(name: "npmCache", bundleID: "", folder: home.appending(path: ".npm/_cacache/content-v2/sha512"),
                     rule: .npm, routes: [[hash, hash]], processes: ["node", "npm"]),
            Location(name: "pip", bundleID: "", folder: caches.appending(path: "pip/http-v2"),
                     rule: .pip, routes: [Array(repeating: "[0-9a-f]", count: 5)], processes: ["pip", "python"]),
            Location(name: "pipWheels", bundleID: "", folder: caches.appending(path: "pip/wheels"),
                     rule: .wheels, routes: [[hash, hash, hash, "[0-9a-f]{50}"]], processes: ["pip", "python"]),
            Location(name: "NuGet", bundleID: "", folder: home.appending(path: ".local/share/NuGet/v3-cache"),
                     rule: .nuget, routes: [["[A-Za-z0-9_-]{20,}.*"]], processes: ["dotnet", "nuget", "msbuild"]),
            Location(name: "uv", bundleID: "", folder: home.appending(path: ".cache/uv"), rule: .uv, processes: ["uv"]),
            Location(name: "Homebrew", bundleID: "", folder: caches.appending(path: "Homebrew/downloads"),
                     rule: .homebrew, processes: ["brew", "ruby"]),
            Location(name: "Xcode Module", bundleID: xcode,
                     folder: library.appending(path: "Developer/Xcode/DerivedData/ModuleCache.noindex"),
                     rule: .modules, routes: [["[A-Z0-9]{5,}"]],
                     processes: ["xcodebuild", "xcbuildservice", "clang", "swift"]),
            Location(name: "xcodeLogs", bundleID: xcode, folder: library.appending(path: "Developer/Xcode/DerivedData"),
                     rule: .xcodeLogs, routes: [[".+-[a-z]{28}", "Logs", "Build|Test|Launch|Package|Localization"]],
                     processes: ["xcodebuild", "xcbuildservice"]),
            Location(name: "simulator", bundleID: "com.apple.iphonesimulator", folder: library.appending(path: "Logs/CoreSimulator"),
                     rule: .simulator, routes: [[], ["[0-9A-Fa-f-]{36}"]], processes: ["simulator", "xcodebuild"]),
            Location(name: "rotatedLogs", bundleID: "", folder: library.appending(path: "Logs"), rule: .rotatedLogs),
            Location(name: "reports", bundleID: "", folder: library.appending(path: "Logs/DiagnosticReports"), rule: .reports)
        ]
        for app in list where app.routes == chromium && app.folder.path.hasPrefix(caches.path + "/") {
            list.append(Location(name: app.name + " GPU", bundleID: app.bundleID, folder: app.folder,
                                 rule: .gpu, routes: [["Default|Profile [0-9]+", "GPUCache"], ["GrShaderCache"], ["ShaderCache"]]))
        }
        let temp = FileManager.default.temporaryDirectory.path
        if temp.hasPrefix("/var/folders/") || temp.hasPrefix("/private/var/folders/") {
            let path = temp.hasPrefix("/var/") ? "/private" + temp : temp
            let folder = URL(fileURLWithPath: path)
            list.append(Location(name: "temporary", bundleID: "", folder: folder, rule: .temporary))
            list.append(Location(name: "ai", bundleID: "", folder: folder, rule: .ai, processes: ["codex", "claude"]))
            list.append(Location(name: "projects", bundleID: "", folder: folder, rule: .projects))
        }
        if includeDownloads {
            list.append(Location(name: "installers", bundleID: "", folder: .downloadsDirectory, rule: .installers))
            list.append(Location(name: "incomplete", bundleID: "", folder: .downloadsDirectory, rule: .incomplete,
                                 processes: ["google chrome", "opera", "firefox", "brave browser", "microsoft edge", "safari"]))
        }
        return list
    }
}

struct ActiveTools {
    // GUI bundle IDs do not cover command-line package managers.
    static func names() -> Set<String>? {
        let count = proc_listallpids(nil, 0)
        guard count > 0 else { return nil }
        var pids = [pid_t](repeating: 0, count: Int(count) + 128)
        let bytes = pids.count * MemoryLayout<pid_t>.stride
        let used = proc_listpids(UInt32(PROC_UID_ONLY), geteuid(), &pids, Int32(bytes))
        guard used > 0, used < bytes else { return nil }
        var names = Set<String>()
        var buffer = [CChar](repeating: 0, count: 1024)
        for pid in pids.prefix(Int(used) / MemoryLayout<pid_t>.stride) where pid > 0 {
            if proc_name(pid, &buffer, UInt32(buffer.count)) > 0 {
                names.insert(String(cString: buffer).lowercased())
            }
        }
        return names
    }

    static func matches(_ location: Location, names: Set<String>?) -> Bool {
        guard !location.processes.isEmpty else { return false }
        guard let names else { return true }
        return location.processes.contains { prefix in names.contains { $0.hasPrefix(prefix) } }
    }
}

struct Usage: Identifiable, Sendable {
    enum Status { case complete, partial, inaccessible, missing, running }
    let name: String
    var id: String { location.map { name + "\n" + $0.folder.path } ?? name }
    var bytes: Int64 = 0
    var files = 0
    var status = Status.complete
    var location: Location?
    var projects: [String] = []
    var candidates: [Candidate] = []

    mutating func include(_ child: Usage) {
        bytes += child.bytes
        files += child.files
        if child.status != .complete { status = .partial }
    }
}

struct Scanner: Sendable {
    let now: Date
    init(now: Date = Date()) { self.now = now }

    func isOldEnough(created: timespec, modified: timespec, days: Int = 1) -> Bool {
        let cutoff = now.timeIntervalSince1970 - Double(days * 86400)
        return [created, modified].allSatisfy {
            $0.tv_sec > 0 && Double($0.tv_sec) + Double($0.tv_nsec) / 1e9 <= cutoff
        }
    }

    func cleanup(_ locations: [Location], running: Set<String>, tools: Set<String>? = []) throws -> [Usage] {
        var seen = Set<FileIdentity>()
        return try locations.map { location in
            try Task.checkCancellation()
            var result = Usage(name: location.name, location: location)
            if running.contains(location.bundleID) || ActiveTools.matches(location, names: tools) {
                result.status = .running
                return result
            }
            do {
                if location.rule == .uv {
                    for child in try scan(location.folder) { result.include(child) }
                    return result
                }
                let fd = open(location.folder.path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW_ANY | O_CLOEXEC)
                guard fd >= 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
                defer { close(fd) }
                try collect(location, fd: fd, path: [], result: &result)
                // A selected Cache_Data directory may already be covered by a profile rule.
                result.candidates.removeAll { !seen.insert($0.identity).inserted }
                result.files = result.candidates.count
                result.bytes = result.candidates.reduce(0) { $0 + $1.bytes }
                result.candidates.sort { $0.bytes > $1.bytes }
            } catch POSIXError.ENOENT {
                result.status = .missing
            } catch is POSIXError {
                result.status = .inaccessible
            }
            return result
        }
    }

    private func collect(_ location: Location, fd: Int32, path: [String], result: inout Usage) throws {
        var parent = stat()
        guard fstat(fd, &parent) == 0, parent.st_uid == geteuid() else { throw POSIXError(.EACCES) }
        let leaf = location.allows(path, leaf: true)
        let descend = location.routes.contains { $0.count > path.count }
        try entries(fd) { name in
            let matches = leaf && location.rule.accepts(name)
            let project = location.rule == .projects && safeComponent(name)
            guard matches || project || (descend && location.allows(path + [name], leaf: false)) else { return }
            var info = stat()
            guard fstatat(fd, name, &info, AT_SYMLINK_NOFOLLOW) == 0 else {
                result.status = .partial
                return
            }
            if info.st_mode & S_IFMT == S_IFDIR {
                guard project || (descend && location.allows(path + [name], leaf: false)),
                      info.st_dev == parent.st_dev, info.st_uid == geteuid() else { return }
                let child = openat(fd, name, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC)
                guard child >= 0 else { result.status = .partial; return }
                defer { close(child) }
                if project {
                    let markers = [".git", "Package.swift", "package.json", "Cargo.toml", "pyproject.toml", "project.pbxproj"]
                    var marker = stat()
                    if markers.contains(where: { fstatat(child, $0, &marker, AT_SYMLINK_NOFOLLOW) == 0 }) {
                        result.projects.append(name)
                    }
                } else {
                    do {
                        try collect(location, fd: child, path: path + [name], result: &result)
                    } catch is POSIXError {
                        result.status = .partial
                    }
                }
                return
            }
            if matches, let file = Candidate(parent: parent, name: name, info: info, scanner: self,
                                             rule: location.rule, directories: path) {
                result.candidates.append(file)
            }
        }
    }

    func scan(_ root: URL) throws -> [Usage] {
        try Task.checkCancellation()
        let fd = open(root.path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW_ANY | O_CLOEXEC)
        guard fd >= 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        var rows = [Usage]()
        try visit(fd) { rows.append($0) }
        return rows.sorted { $0.bytes == $1.bytes ? $0.name < $1.name : $0.bytes > $1.bytes }
    }

    // Each visit takes ownership of its descriptor. Resolve children relative to
    // the open parent so a replaced path cannot redirect traversal through a link.
    private func entries(_ fd: Int32, consume: (String) throws -> Void) throws {
        let fd = dup(fd)
        guard fd >= 0 else { throw POSIXError(.EIO) }
        guard let directory = fdopendir(fd) else {
            close(fd)
            throw POSIXError(.EIO)
        }
        defer { closedir(directory) }
        while true {
            try Task.checkCancellation()
            errno = 0
            guard let entry = readdir(directory) else {
                if errno != 0 { throw POSIXError(.EIO) }
                return
            }
            let name = withUnsafeBytes(of: &entry.pointee.d_name) {
                String(bytes: $0.prefix(Int(entry.pointee.d_namlen)), encoding: .utf8)
            }
            guard let name else { throw POSIXError(.EILSEQ) }
            if name == "." || name == ".." { continue }
            try consume(name)
        }
    }

    private func visit(_ fd: Int32, consume: (Usage) -> Void) throws {
        defer { close(fd) }
        try entries(fd) { name in
            var item = Usage(name: name)
            var info = stat()
            guard fstatat(fd, name, &info, AT_SYMLINK_NOFOLLOW) == 0 else {
                item.status = .inaccessible
                consume(item)
                return
            }
            switch info.st_mode & S_IFMT {
            case S_IFDIR:
                let child = openat(fd, name, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC)
                if child < 0 {
                    item.status = .inaccessible
                } else {
                    do {
                        try visit(child) { item.include($0) }
                    } catch is POSIXError {
                        item.status = .partial
                    }
                }
            case S_IFREG:
                item.files = 1
                item.bytes = info.st_size
            default:
                return
            }
            consume(item)
        }
    }
}
