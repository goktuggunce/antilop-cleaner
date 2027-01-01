import XCTest
import CryptoKit

final class UpdateTests: XCTestCase {
    private let content = Data("fixture".utf8)

    private func metadata(_ tag: String = "v1.10.0", asset: String? = nil,
                          preview: Bool = false, draft: Bool = false, size: Int = 7, digest: String? = nil,
                          signatureSizes: [Int] = [64]) throws -> Data {
        let name = asset ?? "Antilop-Cleaner-macOS-\(tag).dmg"
        let hash = digest ?? "sha256:" + SHA256.hash(data: content).map { String(format: "%02x", $0) }.joined()
        var assets: [[String: Any]] = [["name": name, "size": size, "digest": hash]]
        for length in signatureSizes { assets.append(["name": name + ".sig", "size": length]) }
        let json: [String: Any] = ["tag_name": tag, "prerelease": preview, "draft": draft,
                                   "assets": assets]
        return try JSONSerialization.data(withJSONObject: json)
    }

    func testStableNumericVersionAndDigest() throws {
        let release = try XCTUnwrap(MacRelease.parse(metadata(), current: "1.9.2"))
        XCTAssertEqual(release.url.absoluteString,
                       "https://github.com/goktuggunce/antilop-cleaner/releases/download/v1.10.0/Antilop-Cleaner-macOS-v1.10.0.dmg")
        XCTAssertEqual(release.signatureURL.absoluteString, release.url.absoluteString + ".sig")
        let key = Curve25519.Signing.PrivateKey()
        let signature = try key.signature(for: content)
        let publicKey = key.publicKey.rawRepresentation
        try release.validate(content, signature: signature, publicKey: publicKey)
        XCTAssertThrowsError(try release.validate(content, signature: signature))
        XCTAssertThrowsError(try release.validate(Data("changed".utf8), signature: signature, publicKey: publicKey))
        XCTAssertThrowsError(try release.validate(content, signature: signature.dropLast(), publicKey: publicKey))
        var modified = signature
        modified[0] ^= 1
        XCTAssertThrowsError(try release.validate(content, signature: modified, publicKey: publicKey))
        let wrongDigest = try XCTUnwrap(MacRelease.parse(metadata(digest: "sha256:" + String(repeating: "a", count: 64)), current: "1.0.0"))
        XCTAssertThrowsError(try wrongDigest.validate(content, signature: signature, publicKey: publicKey))
        XCTAssertNil(try MacRelease.parse(metadata(), current: "1.10.0"))
        XCTAssertNil(try MacRelease.parse(metadata(), current: "2.0.0"))
        XCTAssertNil(try MacRelease.parse(metadata(preview: true), current: "1.9.2"))
        XCTAssertNil(try MacRelease.parse(metadata(draft: true), current: "1.9.2"))
    }

    func testRejectsMissingDuplicateAndMalformedSignatures() throws {
        for sizes in [[], [64, 64], [63], [65], [384]] {
            XCTAssertThrowsError(try MacRelease.parse(metadata(signatureSizes: sizes), current: "1.0.0"))
        }
    }

    func testInvalidPackageAndTag() throws {
        for tag in ["v01.2.3", "v2.0", "2.0.0", "v2.0.0-beta", "v2.0.-1", "v1.2.3/other"] {
            XCTAssertThrowsError(try MacRelease.parse(metadata(tag), current: "1.0.0"))
        }
        for data in try [metadata(size: 0), metadata(size: 104857601), metadata(digest: "sha256:abc"),
                         metadata(asset: "Antilop-Cleaner-Setup-v1.10.0.exe"), metadata(asset: "wrong.dmg")] {
            XCTAssertThrowsError(try MacRelease.parse(data, current: "1.9.2"))
        }
    }

    func testRedirectPolicy() throws {
        XCTAssertTrue(ReleaseClient.allowed(try XCTUnwrap(URL(string: "https://release-assets.githubusercontent.com/file"))))
        for address in ["http://github.com", "https://github.com.example.com", "https://github.com:8080",
                        "https://user@github.com", "file:///tmp/update"] {
            XCTAssertFalse(ReleaseClient.allowed(try XCTUnwrap(URL(string: address))))
        }
    }

    func testAppIdentityAndVersion() throws {
        let info: [String: Any] = ["CFBundleIdentifier": UpdateInstaller.identifier, "CFBundleExecutable": "AntilopCleaner",
                                  "CFBundlePackageType": "APPL", "CFBundleSupportedPlatforms": ["MacOSX"],
                                  "CFBundleShortVersionString": "1.10.0"]
        try UpdateInstaller.validateInfo(info, version: "1.10.0", current: "1.9.2")
        for key in info.keys {
            var wrong = info
            wrong[key] = "different"
            XCTAssertThrowsError(try UpdateInstaller.validateInfo(wrong, version: "1.10.0", current: "1.9.2"))
        }
        XCTAssertThrowsError(try UpdateInstaller.validateInfo(info, version: "1.10.0", current: "2.0.0"))
        XCTAssertThrowsError(try UpdateInstaller.verifyBundle(Bundle(for: Self.self).bundleURL))
    }

    func testSwapAndRestoreOnFailedLaunch() async throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appending(path: UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: root) }
        let live = root.appending(path: "old.app")
        let staged = root.appending(path: "new.app")
        for folder in [live, staged] {
            try fm.createDirectory(at: folder, withIntermediateDirectories: false)
            try Data(folder.lastPathComponent.utf8).write(to: folder.appending(path: "version"))
        }
        let marker = live.appending(path: "version")
        do {
            try await UpdateInstaller.swap(live, with: staged) {
                XCTAssertEqual(try String(contentsOf: marker, encoding: .utf8), "new.app")
                throw UpdateError.install
            }
            XCTFail("Expected launch failure")
        } catch UpdateError.install {}
        XCTAssertEqual(try String(contentsOf: marker, encoding: .utf8), "old.app")
        try await UpdateInstaller.swap(live, with: staged) {}
        XCTAssertEqual(try String(contentsOf: marker, encoding: .utf8), "new.app")
    }

    @MainActor func testDisabledStartupManualCheckAndRetry() async throws {
        let updates = Updates()
        await updates.startup(enabled: false)
        guard case .idle = updates.status else { return XCTFail("Unexpected automatic check") }
        await updates.check { throw UpdateError.network }
        XCTAssertFalse(updates.busy)
        let release = try XCTUnwrap(MacRelease.parse(metadata(), current: "1.9.2"))
        await updates.check { release }
        XCTAssertEqual(updates.release, release)
        updates.dismissed = true
        await updates.startup(enabled: true)
        XCTAssertTrue(updates.dismissed)
        await updates.check { nil }
        XCTAssertNil(updates.release)
        guard case .current = updates.status else { return XCTFail("Expected current version") }
    }
}
