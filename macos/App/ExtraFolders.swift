import Foundation

struct ExtraFolder: Codable, Hashable, Sendable {
    let category: String
    let path: String

    static func decode(_ data: Data) -> [ExtraFolder] {
        (try? JSONDecoder().decode([ExtraFolder].self, from: data)) ?? []
    }

    static func valid(_ path: String) -> Bool {
        guard path.hasPrefix("/"), path != "/", !path.hasPrefix("//"),
              !path.unicodeScalars.contains(where: { CharacterSet.controlCharacters.contains($0) }) else { return false }
        return !path.split(separator: "/").contains(where: { $0 == "." || $0 == ".." })
    }

    static var choices: [Location] {
        Location.sources(includeDownloads: false).filter {
            switch $0.rule {
            case .cache, .firefox, .npm, .pip, .nuget, .uv, .homebrew, .steamShaders, .modules, .gpu: return true
            default: return false
            }
        }
    }

    static func environment(_ values: [String: String]) -> [ExtraFolder] {
        let keys = ["npm_config_cache": "npmCache", "NPM_CONFIG_CACHE": "npmCache",
                    "PIP_CACHE_DIR": "pip", "UV_CACHE_DIR": "uv", "NUGET_HTTP_CACHE_PATH": "NuGet",
                    "HOMEBREW_CACHE": "Homebrew"]
        return keys.compactMap { key, category in
            guard let path = values[key], valid(path) else { return nil }
            return ExtraFolder(category: category, path: path)
        }
    }

    func locations(defaults: [Location]) -> [Location] {
        guard Self.valid(path), let template = defaults.first(where: { $0.name == category }) else { return [] }
        let root = URL(fileURLWithPath: path, isDirectory: true)
        func build(_ source: Location, _ suffix: String = "", direct: Bool = false) -> Location {
            let url = suffix.isEmpty ? root : root.appending(path: suffix, directoryHint: .isDirectory)
            return Location(name: source.name, bundleID: source.bundleID, folder: url, rule: source.rule,
                            routes: direct ? [[]] : source.routes, processes: source.processes, extra: true)
        }
        func related(_ name: String, _ suffix: String) -> [Location] {
            defaults.first { $0.name == name }.map { [build($0, suffix)] } ?? []
        }
        switch template.rule {
        case .steamShaders:
            if root.lastPathComponent == "shadercache" && root.deletingLastPathComponent().lastPathComponent == "steamapps" {
                return [build(template)]
            }
            return [build(template, root.lastPathComponent == "steamapps" ? "shadercache" : "steamapps/shadercache")]
        case .npm:
            if root.lastPathComponent == "sha512" { return [build(template)] }
            return [build(template, "_cacache/content-v2/sha512")] + related("npm", "_logs")
        case .pip:
            if root.lastPathComponent == "http-v2" { return [build(template)] }
            return [build(template, "http-v2")] + related("pipWheels", "wheels")
        case .homebrew:
            return [build(template, root.lastPathComponent == "downloads" ? "" : "downloads")]
        case .modules:
            if root.lastPathComponent == "ModuleCache.noindex" { return [build(template)] }
            return [build(template, "ModuleCache.noindex")] + related("xcodeLogs", "")
        case .cache:
            if root.lastPathComponent == "Cache_Data" { return [build(template, direct: true)] }
            if root.lastPathComponent == "Cache" { return [build(template, "Cache_Data")] }
            var location = build(template)
            if !location.routes.contains([]) && !location.routes.contains(["Cache", "Cache_Data"]) {
                location.routes.append(["Cache", "Cache_Data"])
            }
            return [location] + related(category + " GPU", "")
        case .gpu:
            return [build(template, direct: ["GPUCache", "GrShaderCache", "ShaderCache"].contains(root.lastPathComponent))]
        case .firefox:
            if root.lastPathComponent == "entries" { return [build(template, direct: true)] }
            var location = build(template)
            location.routes.append(["cache2", "entries"])
            return [location]
        case .nuget, .uv: return [build(template)]
        default: return []
        }
    }
}

extension Location {
    static func configured(defaults: [Location], folders: [ExtraFolder], steamRoot: URL?) -> [Location] {
        var extras = folders
        if let steamRoot {
            extras += SteamFolders.read(steamRoot).map { ExtraFolder(category: "steamShaders", path: $0) }
        }
        var seen = Set<String>()
        return (defaults + extras.flatMap { $0.locations(defaults: defaults) }).filter {
            seen.insert($0.name + "\n" + $0.folder.path).inserted
        }
    }
}

enum SteamFolders {
    static func read(_ root: URL) -> [String] {
        ["steamapps", "config"].flatMap { subfolder -> [String] in
            let url = root.appending(path: subfolder + "/libraryfolders.vdf")
            let fd = open(url.path, O_RDONLY | O_NONBLOCK | O_NOFOLLOW_ANY | O_CLOEXEC)
            guard fd >= 0 else { return [] }
            let handle = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
            defer { try? handle.close() }
            var info = stat()
            let limit = 4 * 1024 * 1024
            guard fstat(fd, &info) == 0, info.st_mode & S_IFMT == S_IFREG, info.st_uid == geteuid(),
                  info.st_size <= limit, let data = try? handle.read(upToCount: limit + 1),
                  data.count == info.st_size, let text = String(data: data, encoding: .utf8) else { return [] }
            return paths(text)
        }
    }

    // Accept only numbered libraries in the top-level Valve KeyValues block.
    // Nested apps, unrelated path strings and malformed records grant no roots.
    static func paths(_ text: String) -> [String] {
        let input = Foundation.Scanner(string: text)
        input.charactersToBeSkipped = nil
        var stack = [String]()
        var paths = [String]()
        var finished = false
        func whitespace() {
            while true {
                _ = input.scanCharacters(from: .whitespacesAndNewlines)
                guard input.scanString("//") != nil else { return }
                _ = input.scanUpToCharacters(from: .newlines)
            }
        }
        func quoted() -> String? {
            guard input.scanString("\"") != nil else { return nil }
            var value = ""
            while let character = input.scanCharacter() {
                if character == "\"" { return value }
                if character == "\\" {
                    guard let escaped = input.scanCharacter(), escaped == "\\" || escaped == "\"" else { return nil }
                    value.append(escaped)
                } else {
                    value.append(character)
                }
            }
            return nil
        }
        _ = input.scanString("\u{feff}")
        while true {
            whitespace()
            if input.isAtEnd { return finished ? paths : [] }
            guard !finished else { return [] }
            if input.scanString("}") != nil {
                guard !stack.isEmpty else { return [] }
                stack.removeLast()
                finished = stack.isEmpty
                continue
            }
            guard let key = quoted()?.lowercased() else { return [] }
            whitespace()
            if input.scanString("{") != nil {
                guard stack.count < 32, !stack.isEmpty || key == "libraryfolders" else { return [] }
                stack.append(key)
            } else {
                guard !stack.isEmpty, let value = quoted() else { return [] }
                let legacy = stack.count == 1 && Int(key) != nil
                let modern = stack.count == 2 && Int(stack[1]) != nil && key == "path"
                if (modern || legacy) && ExtraFolder.valid(value) { paths.append(value) }
            }
        }
    }
}
