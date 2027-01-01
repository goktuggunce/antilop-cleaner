import XCTest
import SwiftUI

final class ScannerTests: XCTestCase {
    private var root: URL!
    private let fm = FileManager.default

    override func setUpWithError() throws {
        let path = try XCTUnwrap(realpath(fm.temporaryDirectory.path, nil))
        defer { free(path) }
        root = URL(fileURLWithPath: String(cString: path)).appending(path: UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
    }

    override func tearDownWithError() throws {
        if let root { try fm.removeItem(at: root) }
    }

    func testBothTimestampsMustBeAtLeastOneDayOld() {
        let scanner = Scanner(now: Date(timeIntervalSince1970: 186400))
        let cutoff = timespec(tv_sec: 100000, tv_nsec: 0)
        let recent = timespec(tv_sec: 100001, tv_nsec: 0)
        XCTAssertTrue(scanner.isOldEnough(created: cutoff, modified: cutoff))
        XCTAssertFalse(scanner.isOldEnough(created: recent, modified: cutoff))
        XCTAssertFalse(scanner.isOldEnough(created: cutoff, modified: recent))
    }

    func testCacheAgeRunningAndRescan() throws {
        let file = root.appending(path: "1234567890abcdef_0")
        try Data([1, 2]).write(to: file)
        let now = Date()
        let future = Scanner(now: now.addingTimeInterval(90000))
        let locations = [Location(name: "Test", bundleID: "test", folder: root!)]
        XCTAssertEqual(try Scanner().cleanup(locations, running: []).first?.files, 0)
        XCTAssertEqual(try future.cleanup(locations, running: []).first?.bytes, 2)
        XCTAssertEqual(try future.cleanup(locations, running: ["test"]).first?.status, .running)
        try fm.setAttributes([.modificationDate: now.addingTimeInterval(80000)], ofItemAtPath: file.path)
        XCTAssertEqual(try future.cleanup(locations, running: []).first?.files, 0)
        XCTAssertEqual(try Data(contentsOf: file), Data([1, 2]))
    }

    func testSizesAndLinks() throws {
        let nested = root.appending(path: "folder")
        try fm.createDirectory(at: nested, withIntermediateDirectories: false)
        try Data([1, 2, 3]).write(to: nested.appending(path: "large"))
        try Data([1]).write(to: root.appending(path: "small"))
        let link = root.appending(path: "link")
        try fm.createSymbolicLink(at: link, withDestinationURL: nested)
        XCTAssertEqual(try Scanner().scan(root).map(\.bytes), [3, 1])
        XCTAssertThrowsError(try Scanner().scan(link))
    }

    func testEmptyMissingAndDenied() throws {
        let scanner = Scanner()
        XCTAssertTrue(try scanner.scan(root).isEmpty)
        let denied = root.appending(path: "denied")
        try fm.createDirectory(at: denied, withIntermediateDirectories: false)
        try fm.setAttributes([.posixPermissions: 0], ofItemAtPath: denied.path)
        defer { try? fm.setAttributes([.posixPermissions: 0o700], ofItemAtPath: denied.path) }
        XCTAssertEqual(try scanner.scan(root).first?.status, .inaccessible)
        let locations = [root!, denied, root.appending(path: "missing")].map {
            Location(name: $0.lastPathComponent, bundleID: "test", folder: $0)
        }
        XCTAssertEqual(try scanner.cleanup(locations, running: []).map(\.status), [.complete, .inaccessible, .missing])
    }

    func testCancellation() async {
        withUnsafeCurrentTask { $0?.cancel() }
        XCTAssertThrowsError(try Scanner().scan(root)) { XCTAssertTrue($0 is CancellationError) }
    }

    @MainActor func testMinimumLayout() throws {
        XCTAssertNotNil(ResourceBundle.icon)
        let suite = UUID().uuidString
        let defaults = try XCTUnwrap(UserDefaults(suiteName: suite))
        defer { defaults.removePersistentDomain(forName: suite) }
        for language in ["en", "tr"] {
            defaults.set(language, forKey: "language")
            for theme in ["light", "dark", "system"] {
                defaults.set(theme, forKey: "theme")
                for page in [ContentView.Page.cleanup, .disk, .history, .settings] {
                    let view = NSHostingView(rootView: ContentView(page: page).defaultAppStorage(defaults))
                    view.setFrameSize(NSSize(width: 760, height: 460))
                    view.layoutSubtreeIfNeeded()
                    XCTAssertLessThanOrEqual(view.fittingSize.width, 760)
                    XCTAssertLessThanOrEqual(view.fittingSize.height, 460)
                }
            }
        }
    }
}

extension ScannerTests {
    private var future: Date { Date().addingTimeInterval(31 * 86400) }
    private var cacheName: String { "abcdef1234567890_0" }

    private func scan(_ rule: Rule = .cache, folder: URL? = nil) throws -> Usage {
        let location = Location(name: "fixture", bundleID: "test", folder: folder ?? root, rule: rule)
        return try XCTUnwrap(Scanner(now: future).cleanup([location], running: []).first)
    }

    private func fixtureCleaner() -> Cleaner {
        Cleaner(isRunning: { _ in false }, moveToTrash: { url in
            let trash = self.root.appending(path: "fake-trash")
            try self.fm.createDirectory(at: trash, withIntermediateDirectories: true)
            try self.fm.moveItem(at: url, to: trash.appending(path: url.lastPathComponent))
        }, now: { self.future })
    }

    func testOnlyExplicitlySelectedReviewItemsGoToTrash() throws {
        for name in ["setup.pkg", "disk.dmg", "personal.pdf"] {
            try Data([1]).write(to: root.appending(path: name))
        }
        let row = try scan(.installers)
        XCTAssertEqual(row.files, 2)
        let young = Scanner(now: Date().addingTimeInterval(29 * 86400))
        XCTAssertEqual(try young.cleanup([XCTUnwrap(row.location)], running: []).first?.files, 0)
        XCTAssertNil(CleanupPlan(row, destination: .permanent, selected: ["setup.pkg"]))
        XCTAssertNil(CleanupPlan(row, destination: .trash))
        let plan = try XCTUnwrap(CleanupPlan(row, destination: .trash, selected: ["setup.pkg"]))
        XCTAssertEqual(fixtureCleaner().execute(plan).completed, 1)
        for name in ["fake-trash/setup.pkg", "disk.dmg", "personal.pdf"] {
            XCTAssertTrue(fm.fileExists(atPath: root.appending(path: name).path))
        }
    }

    func testCacheDeletionAndRetry() throws {
        for name in [cacheName, "Cookies", "notes.txt", "index"] {
            try Data([1]).write(to: root.appending(path: name))
        }
        let row = try scan()
        XCTAssertEqual(row.files, 1)
        XCTAssertNil(CleanupPlan(row, destination: .skip))
        let plan = try XCTUnwrap(CleanupPlan(row, destination: .permanent))
        var cleaner = fixtureCleaner()
        cleaner.isRunning = { _ in true }
        XCTAssertEqual(cleaner.execute(plan).skipped, 1)
        XCTAssertEqual(fixtureCleaner().execute(plan).completed, 1)
        XCTAssertEqual(fixtureCleaner().execute(plan).skipped, 1)
        XCTAssertEqual(Set(try fm.contentsOfDirectory(atPath: root.path)), ["Cookies", "notes.txt", "index"])
    }

    func testChangedFileLinksAndRedirectedRoot() throws {
        let folder = root.appending(path: "cache")
        try fm.createDirectory(at: folder, withIntermediateDirectories: false)
        let file = folder.appending(path: cacheName)
        try Data([1]).write(to: file)
        let plan = try XCTUnwrap(CleanupPlan(scan(folder: folder), destination: .permanent))
        try Data([2, 3]).write(to: file)
        XCTAssertEqual(fixtureCleaner().execute(plan).skipped, 1)
        let other = root.appending(path: "saved")
        try fm.moveItem(at: file, to: other)
        try fm.createSymbolicLink(at: file, withDestinationURL: other)
        XCTAssertEqual(fixtureCleaner().execute(plan).skipped, 1)
        XCTAssertEqual(try scan(folder: folder).files, 0)
        try fm.removeItem(at: file)
        try fm.moveItem(at: other, to: file)
        let fresh = try XCTUnwrap(CleanupPlan(scan(folder: folder), destination: .trash))
        try fm.moveItem(at: folder, to: other)
        try fm.createSymbolicLink(at: folder, withDestinationURL: other)
        XCTAssertEqual(fixtureCleaner().execute(fresh).skipped, 1)
        XCTAssertEqual(try Data(contentsOf: file), Data([2, 3]))
    }

    func testTrashFailureAndHistory() async throws {
        for name in ["one.tmp", "two.tmp", "notes.txt"] {
            try Data([1]).write(to: root.appending(path: name))
        }
        let row = try scan(.temporary)
        XCTAssertEqual(row.files, 2)
        let plan = try XCTUnwrap(CleanupPlan(row, destination: .trash, selected: ["one.tmp", "two.tmp"]))
        var cleaner = fixtureCleaner()
        let move = cleaner.moveToTrash
        cleaner.moveToTrash = { url in
            if url.lastPathComponent == "one.tmp" { throw POSIXError(.EACCES) }
            try move(url)
        }
        let result = cleaner.execute(plan)
        XCTAssertEqual(result.failed, 1)
        XCTAssertEqual(result.completed, 1)
        XCTAssertTrue(fm.fileExists(atPath: root.appending(path: "one.tmp").path))
        let folder = root.appending(path: "history")
        let history = History(folder: folder)
        let initial = try await history.load()
        XCTAssertTrue(initial.isEmpty)
        try await history.save([result])
        let loaded = try await History(folder: folder).load()
        XCTAssertEqual(loaded.first?.id, result.id)
        XCTAssertEqual(loaded.first?.failed, 1)
        XCTAssertEqual(loaded.first?.bytes, 1)
        XCTAssertEqual(loaded.first?.names, ["two.tmp"])
    }

    func testCancelledCleanup() async throws {
        let file = root.appending(path: cacheName)
        try Data([1]).write(to: file)
        let plan = try XCTUnwrap(CleanupPlan(scan(), destination: .permanent))
        withUnsafeCurrentTask { $0?.cancel() }
        XCTAssertEqual(fixtureCleaner().execute(plan).cancelled, 1)
        XCTAssertTrue(fm.fileExists(atPath: file.path))
    }
}

extension ScannerTests {
    func testGeneralRulesAndOptionalDownloads() throws {
        let sources = Location.sources(includeDownloads: false)
        XCTAssertFalse(sources.contains { $0.rule == .installers })
        XCTAssertTrue(Location.sources(includeDownloads: true).contains { $0.rule == .installers })
        for file in ["test.ips", "test.crash", "test-debug-0.log", "project.log", "notes.txt"] {
            try Data([1]).write(to: root.appending(path: file))
        }
        XCTAssertEqual(try scan(.reports).files, 2)
        XCTAssertEqual(try scan(.npmLogs).files, 1)
        XCTAssertEqual(try scan(.temporary).files, 0)
        XCTAssertFalse(Rule.cache.accepts("../abcdef1234567890_0"))
        XCTAssertFalse(Rule.installers.accepts(".hidden.dmg"))
    }

    func testRunningAppMidCleanupAndHardLinks() throws {
        let original = root.appending(path: cacheName)
        try Data([1]).write(to: original)
        try fm.linkItem(at: original, to: root.appending(path: "other"))
        XCTAssertEqual(try scan().files, 0)
        for name in ["1234567890abcdef_0", "1234567890abcdef_1"] {
            try Data([1]).write(to: root.appending(path: name))
        }
        let plan = try XCTUnwrap(CleanupPlan(scan(), destination: .permanent))
        var cleaner = fixtureCleaner()
        var checks = 0
        cleaner.isRunning = { _ in
            checks += 1
            return checks > 1
        }
        let result = cleaner.execute(plan)
        XCTAssertEqual(result.completed, 1)
        XCTAssertEqual(result.skipped, 1)
        XCTAssertTrue(result.names.isEmpty)
        XCTAssertTrue(fm.fileExists(atPath: original.path))
    }
}

extension ScannerTests {
    private func source(_ name: String) throws -> Location {
        let configured = try XCTUnwrap(Location.sources(includeDownloads: true).first { $0.name == name })
        return Location(name: name, bundleID: configured.bundleID, folder: root, rule: configured.rule,
                        routes: configured.routes, processes: configured.processes)
    }

    @discardableResult private func writeFixture(_ path: String) throws -> URL {
        let url = root.appending(path: path)
        try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data([1]).write(to: url)
        return url
    }

    func testCategoryRoutes() throws {
        let hash = String(repeating: "a", count: 64)
        let examples: [(String, String)] = [
            ("Brave", "Profile 2/Cache/Cache_Data/" + cacheName),
            ("Opera", "Cache/Cache_Data/" + cacheName),
            ("Firefox", "123abc.default-release/cache2/entries/" + String(hash.prefix(40))),
            ("Epic Games", "webcache_4430/Default/Cache/Cache_Data/" + cacheName),
            ("Steam", "Default/Cache/Cache_Data/" + cacheName),
            ("Google Chrome GPU", "Default/GPUCache/f_123abc"),
            ("steamShaders", "1234/fozpipelinesv6/steam_pipeline_cache.foz"),
            ("npmCache", "aa/bb/" + String(repeating: "c", count: 124)),
            ("pip", "a/b/c/d/e/" + String(hash.prefix(56)) + ".body"),
            ("pipWheels", "aa/bb/cc/" + String(hash.prefix(50)) + "/build.whl"),
            ("NuGet", hash + "$https_api.nuget.org_v3_index.json/list_package.dat"),
            ("Homebrew", hash + "--tool.bottle.tar.gz"),
            ("Xcode Module", "123ABCDEF/System-123.pcm"),
            ("xcodeLogs", "Demo-" + String(hash.prefix(28)) + "/Logs/Build/test.xcactivitylog"),
            ("simulator", UUID().uuidString + "/system.log"),
            ("rotatedLogs", "app.log.gz"),
            ("ai", "claude-old.tmp"),
            ("incomplete", "archive.crdownload")
        ]
        let scanner = Scanner(now: future)
        for (name, path) in examples {
            let file = try writeFixture(path)
            let location = try source(name)
            let row = try XCTUnwrap(scanner.cleanup([location], running: []).first)
            XCTAssertEqual(row.candidates.map(\.name), [path], name)
            if location.rule != .cache {
                XCTAssertNil(CleanupPlan(row, destination: .permanent, selected: [path]))
                XCTAssertNil(CleanupPlan(row, destination: .trash))
            }
            try fm.removeItem(at: file)
        }
    }

    func testNestedScopeAndReplacement() throws {
        let location = try source("Firefox")
        let filename = String(repeating: "A", count: 40)
        let first = try writeFixture("aaa.default/cache2/entries/" + filename)
        let second = try writeFixture("bbb.default/cache2/entries/" + filename)
        try writeFixture("aaa.default/sessionstore-backups/" + filename)
        try writeFixture("aaa.default/cache2/entries/credentials.json")
        let scan = Scanner(now: future)
        let row = try XCTUnwrap(scan.cleanup([location], running: []).first)
        XCTAssertEqual(row.files, 2)
        let plan = try XCTUnwrap(CleanupPlan(row, destination: .trash, selected: ["aaa.default/cache2/entries/" + filename]))
        XCTAssertEqual(plan.files.count, 1)
        let parent = root.appending(path: "aaa.default")
        let moved = root.appending(path: "moved")
        try fm.moveItem(at: parent, to: moved)
        try fm.createSymbolicLink(at: parent, withDestinationURL: moved)
        XCTAssertEqual(fixtureCleaner().execute(plan).skipped, 1)
        XCTAssertTrue(fm.fileExists(atPath: first.path))
        XCTAssertTrue(fm.fileExists(atPath: second.path))
        let fresh = try XCTUnwrap(scan.cleanup([location], running: []).first)
        XCTAssertEqual(fresh.files, 1)
        let allowed = try XCTUnwrap(CleanupPlan(fresh, destination: .trash, selected: Set(fresh.candidates.map(\.name))))
        XCTAssertEqual(fixtureCleaner().execute(allowed).completed, 1)
        XCTAssertTrue(fm.fileExists(atPath: first.path))
    }

    func testProtectedProjectAndUV() throws {
        try writeFixture("project/Package.swift")
        try writeFixture("project/file.tmp")
        let rows = try Scanner(now: future).cleanup([source("projects"), source("uv"), source("temporary")], running: [])
        XCTAssertEqual(rows[0].projects, ["project"])
        XCTAssertEqual(rows[1].files, 2)
        XCTAssertTrue(rows.allSatisfy { $0.candidates.isEmpty })
        XCTAssertFalse(Rule.temporary.accepts("codex-work.tmp"))
    }

    func testCommandLineGuardsAndAge() throws {
        XCTAssertNotNil(ActiveTools.names())
        let location = try source("pip")
        XCTAssertTrue(ActiveTools.matches(location, names: ["python3.13"]))
        XCTAssertTrue(ActiveTools.matches(location, names: nil))
        let rows = try Scanner().cleanup([location], running: [], tools: ["pip3"])
        XCTAssertEqual(rows.first?.status, .running)
        try writeFixture("partial.part")
        let incomplete = try source("incomplete")
        let young = Scanner(now: Date().addingTimeInterval(29 * 86400))
        XCTAssertEqual(try young.cleanup([incomplete], running: []).first?.files, 0)
        XCTAssertFalse(incomplete.allows([".."], leaf: true))
    }
}

extension ScannerTests {
    func testSteamRecordsAndInvalidPaths() {
        let vdf = #"""
        "LibraryFolders"
        {
            // "path" "/ignore"
            "0" { "path" "/Volumes/Games SSD/Steam" "apps" { "path" "/not-a-library" } }
            "1" "/Volumes/Legacy"
            "2" { "path" "relative/path" }
            "3" { "path" "/bad/../path" }
            "4" { "path" "/Volumes/Quoted\" Library" }
            "other" { "path" "/unrelated" }
        }
        """#
        XCTAssertEqual(SteamFolders.paths(vdf), ["/Volumes/Games SSD/Steam", "/Volumes/Legacy", "/Volumes/Quoted\" Library"])
        XCTAssertTrue(SteamFolders.paths(String(vdf.dropLast())).isEmpty)
        XCTAssertTrue(SteamFolders.paths(#""other" { "1" "/Volumes/Games" }"#).isEmpty)
    }

    func testExternalSteamLibraries() throws {
        let library = root.appending(path: "Steam Library")
        let steam = root.appending(path: "Steam")
        let shader = "steamapps/shadercache/987/fozpipelinesv6/test.foz"
        let protected = try writeFixture("Steam Library/steamapps/common/Game/test.foz")
        let external = try writeFixture("Steam Library/" + shader)
        let original = try writeFixture("Steam/" + shader)
        let vdf = try writeFixture("Steam/steamapps/libraryfolders.vdf")
        let text = #""libraryfolders" { "0" { "path" "\#(steam.path)" } "1" { "path" "\#(library.path)" } }"#
        try Data(text.utf8).write(to: vdf)
        let template = try source("steamShaders")
        let base = Location(name: template.name, bundleID: template.bundleID, folder: steam.appending(path: "steamapps/shadercache"),
                            rule: template.rule, routes: template.routes, processes: template.processes)
        let manual = ExtraFolder(category: base.name, path: library.path)
        let locations = Location.configured(defaults: [base], folders: [manual], steamRoot: steam)
        XCTAssertEqual(locations.count, 2)
        XCTAssertEqual(Location.configured(defaults: [base], folders: [], steamRoot: steam).count, 2)
        let scanner = Scanner(now: future)
        let rows = try scanner.cleanup(locations, running: [])
        XCTAssertEqual(rows.map(\.files), [1, 1])
        XCTAssertNotEqual(rows[0].id, rows[1].id)
        XCTAssertTrue(try scanner.cleanup(locations, running: [base.bundleID]).allSatisfy { $0.status == .running })
        let plan = try XCTUnwrap(CleanupPlan(rows[1], destination: .trash, selected: Set(rows[1].candidates.map(\.name))))
        let result = fixtureCleaner().execute(plan)
        XCTAssertEqual(result.completed, 1)
        XCTAssertEqual(result.folder, locations[1].folder.path)
        XCTAssertFalse(fm.fileExists(atPath: external.path))
        XCTAssertTrue(fm.fileExists(atPath: original.path))
        XCTAssertTrue(fm.fileExists(atPath: protected.path))
    }

    func testCustomCacheSettingsAndOverlap() throws {
        let path = "Relocated/Default/Cache/Cache_Data"
        let file = try writeFixture(path + "/" + cacheName)
        try writeFixture("Relocated/Default/Cookies")
        let first = ExtraFolder(category: "Google Chrome", path: root.appending(path: "Relocated").path)
        let second = ExtraFolder(category: first.category, path: file.deletingLastPathComponent().path)
        let saved = try JSONEncoder().encode([first, second])
        XCTAssertEqual(ExtraFolder.decode(saved), [first, second])
        let template = try source("Google Chrome")
        let locations = [first, second].flatMap { $0.locations(defaults: [template]) }
        let scanner = Scanner(now: future)
        let rows = try scanner.cleanup(locations, running: [])
        XCTAssertEqual(rows.map(\.files), [1, 0])
        let names = Set(rows[0].candidates.map(\.name))
        XCTAssertNil(CleanupPlan(rows[0], destination: .permanent, selected: names))
        XCTAssertNil(CleanupPlan(rows[0], destination: .trash))
        XCTAssertNotNil(CleanupPlan(rows[0], destination: .trash, selected: names))
        XCTAssertTrue(ExtraFolder(category: "temporary", path: root.path).locations(defaults: [try source("temporary")]).isEmpty)
    }

    func testPackageRootsMissingAndLinkedDirectories() throws {
        let defaults = Location.sources(includeDownloads: false)
        let paths = ExtraFolder.environment(["PIP_CACHE_DIR": root.path, "NPM_CONFIG_CACHE": "relative",
                                              "HOMEBREW_CACHE": "/", "OTHER": root.path])
        XCTAssertEqual(paths, [ExtraFolder(category: "pip", path: root.path)])
        let targets = paths.flatMap { $0.locations(defaults: defaults) }
        XCTAssertEqual(targets.map(\.rule), [.pip, .wheels])
        let body = String(repeating: "a", count: 56) + ".body"
        try writeFixture("http-v2/a/b/c/d/e/" + body)
        let scanner = Scanner(now: future)
        let rows = try scanner.cleanup(targets, running: [])
        XCTAssertEqual(rows[0].files, 1)
        XCTAssertEqual(rows[1].status, .missing)
        let plan = try XCTUnwrap(CleanupPlan(rows[0], destination: .trash, selected: Set(rows[0].candidates.map(\.name))))
        let directory = targets[0].folder
        let moved = root.appending(path: "moved")
        try fm.moveItem(at: directory, to: moved)
        try fm.createSymbolicLink(at: directory, withDestinationURL: moved)
        XCTAssertEqual(fixtureCleaner().execute(plan).skipped, 1)
        XCTAssertEqual(try scanner.cleanup(targets, running: []).first?.status, .inaccessible)
    }
}
