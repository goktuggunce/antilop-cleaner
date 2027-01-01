import AppKit

struct FileIdentity: Hashable, Sendable {
    let device: dev_t
    let inode: ino_t
    let generation: UInt32

    init(_ info: stat) {
        device = info.st_dev
        inode = info.st_ino
        generation = info.st_gen
    }
}

struct Candidate: Equatable, Sendable {
    let parent: FileIdentity
    let directories: [String]
    let leaf: String
    var name: String { (directories + [leaf]).joined(separator: "/") }
    let identity: FileIdentity
    let bytes: Int64
    private let timestamps: [Int]

    init?(parent: stat, name: String, info: stat, scanner: Scanner, rule: Rule, directories: [String] = []) {
        guard rule.accepts(name),
              parent.st_uid == geteuid(), parent.st_dev == info.st_dev,
              info.st_uid == geteuid(), info.st_nlink == 1, info.st_mode & S_IFMT == S_IFREG,
              scanner.isOldEnough(created: info.st_birthtimespec, modified: info.st_mtimespec, days: rule.minimumDays) else { return nil }
        self.parent = FileIdentity(parent)
        identity = FileIdentity(info)
        self.directories = directories
        leaf = name
        bytes = info.st_size
        timestamps = [info.st_birthtimespec, info.st_mtimespec, info.st_ctimespec].flatMap { [$0.tv_sec, $0.tv_nsec] }
    }
}

enum Destination: String, Codable, Sendable { case skip, trash, permanent }

struct CleanupPlan: Sendable {
    let location: Location
    let files: [Candidate]
    let destination: Destination

    init?(_ row: Usage, destination: Destination, selected: Set<String>? = nil) {
        guard let location = row.location, !row.candidates.isEmpty, destination != .skip else { return nil }
        self.location = location
        guard destination == .trash || location.allowsPermanent else { return nil }
        if !location.allowsPermanent && selected == nil { return nil }
        files = row.candidates.filter { selected?.contains($0.name) ?? true }
        guard !files.isEmpty else { return nil }
        self.destination = destination
    }

    var bytes: Int64 { files.reduce(0) { $0 + $1.bytes } }
}

struct Receipt: Codable, Identifiable, Sendable {
    private(set) var id = UUID()
    let date: Date
    let category: String
    let destination: Destination
    var folder: String?
    var names: [String] = []
    var completed = 0
    var bytes: Int64 = 0
    var skipped = 0
    var failed = 0
    var cancelled = 0
}

struct Cleaner {
    var isRunning: (Location) -> Bool
    var moveToTrash: (URL) throws -> Void
    var now: () -> Date = Date.init

    func execute(_ plan: CleanupPlan) -> Receipt {
        var receipt = Receipt(date: Date(), category: plan.location.name, destination: plan.destination)
        if plan.location.extra { receipt.folder = plan.location.folder.path }
        for (index, file) in plan.files.enumerated() {
            if Task.isCancelled {
                receipt.cancelled = plan.files.count - index
                break
            }
            if isRunning(plan.location) {
                receipt.skipped += plan.files.count - index
                break
            }
            do {
                guard try apply(file, plan: plan) else {
                    receipt.skipped += 1
                    continue
                }
                if plan.location.rule != .cache { receipt.names.append(file.name) }
                receipt.completed += 1
                receipt.bytes += file.bytes
            } catch {
                receipt.failed += 1
            }
        }
        return receipt
    }

    private func apply(_ file: Candidate, plan: CleanupPlan) throws -> Bool {
        guard plan.location.allows(file.directories, leaf: true) else { return false }
        let folder = file.directories.reduce(plan.location.folder) { $0.appending(component: $1) }
        let fd = open(folder.path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW_ANY | O_CLOEXEC)
        guard fd >= 0 else { return false }
        defer { close(fd) }
        var parent = stat()
        var info = stat()
        guard fstat(fd, &parent) == 0,
              fstatat(fd, file.leaf, &info, AT_SYMLINK_NOFOLLOW) == 0,
              Candidate(parent: parent, name: file.leaf, info: info, scanner: Scanner(now: now()), rule: plan.location.rule,
                        directories: file.directories) == file,
              !Task.isCancelled else { return false }
        switch plan.destination {
        case .skip: return false
        case .trash:
            try moveToTrash(folder.appending(component: file.leaf))
        case .permanent:
            guard unlinkat(fd, file.leaf, 0) == 0 else { throw POSIXError(.EIO) }
        }
        return true
    }
}

actor History {
    static let local = History(folder: URL.applicationSupportDirectory
        .appending(path: "com.antilopgames.AntilopCleaner/History"))
    let folder: URL

    init(folder: URL) { self.folder = folder }

    func save(_ entries: [Receipt]) throws {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true,
                                                attributes: [.posixPermissions: 0o700])
        let url = folder.appending(path: UUID().uuidString + ".json")
        try JSONEncoder().encode(entries).write(to: url, options: .atomic)
    }

    func load() throws -> [Receipt] {
        let urls: [URL]
        do {
            urls = try FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)
        } catch CocoaError.fileReadNoSuchFile {
            return []
        }
        return try urls.filter { $0.pathExtension == "json" && UUID(uuidString: $0.deletingPathExtension().lastPathComponent) != nil }.flatMap {
            try JSONDecoder().decode([Receipt].self, from: Data(contentsOf: $0))
        }.sorted { $0.date > $1.date }
    }
}

extension Cleaner {
    static func runConfirmed(_ plans: [CleanupPlan]) async -> (entries: [Receipt], saved: Bool) {
        let cleaner = Cleaner(isRunning: { location in
            let id = location.bundleID
            if !id.isEmpty && !NSRunningApplication.runningApplications(withBundleIdentifier: id).isEmpty { return true }
            return !location.processes.isEmpty && ActiveTools.matches(location, names: ActiveTools.names())
        }, moveToTrash: { url in
            try FileManager.default.trashItem(at: url, resultingItemURL: nil)
        })
        let entries = plans.map(cleaner.execute)
        do {
            try await History.local.save(entries)
            return (entries, true)
        } catch {
            return (entries, false)
        }
    }
}
