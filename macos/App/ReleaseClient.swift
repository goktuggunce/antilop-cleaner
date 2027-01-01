import Foundation
import CryptoKit

enum UpdateError: Error { case invalid, unavailable, install, network }

struct MacRelease: Equatable, Sendable {
    // Pinned across releases. Never accept a replacement key from release metadata.
    static let signingKeyBase64 = "ihdFEBw2XNw7LTnU8ljmM2W+vDWIpaJzJFV2OmjCPrU="
    static let repository = "goktuggunce/antilop-cleaner"
    static let feed = URL(string: "https://api.github.com/repos/\(repository)/releases?per_page=100")!
    static let current = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? ""
    let tag: String
    let version: String
    let bytes: Int
    let digest: String
    var filename: String { "Antilop-Cleaner-macOS-v\(version).dmg" }
    var url: URL { URL(string: "https://github.com/\(Self.repository)/releases/download/\(tag)/\(filename)")! }

    var signatureURL: URL { url.appendingPathExtension("sig") }

    private struct Metadata: Decodable {
        struct Asset: Decodable {
            let name: String
            let size: Int
            let digest: String?
        }
        let tag_name: String
        var macOnly: Bool { tag_name.hasPrefix("macos-v") }
        var version: String { String(tag_name.dropFirst(macOnly ? "macos-v".count : 1)) }
        let draft: Bool
        let prerelease: Bool
        let assets: [Asset]
    }

    static func components(_ value: String) throws -> [Int] {
        let parts = value.split(separator: ".", omittingEmptySubsequences: false)
        guard parts.count == 3 else { throw UpdateError.invalid }
        return try parts.map { part in
            guard part.count <= 5, let number = Int(part), number >= 0, String(number) == part else {
                throw UpdateError.invalid
            }
            return number
        }
    }

    // Windows still uses releases/latest. Select a Mac asset by version, independent
    // of release order and the repository-wide Latest flag.
    static func newest(_ data: Data, current: String) throws -> MacRelease? {
        let releases = try JSONDecoder().decode([Metadata].self, from: data)
        var highest = try components(current)
        var selected: Metadata?
        for release in releases where !release.draft && !release.prerelease {
            guard release.macOnly || release.tag_name.hasPrefix("v") else { continue }
            let version = release.version
            guard let parts = try? components(version), highest.lexicographicallyPrecedes(parts) else { continue }
            guard release.macOnly || release.assets.contains(where: { $0.name == "Antilop-Cleaner-macOS-v\(version).dmg" }) else {
                continue
            }
            highest = parts
            selected = release
        }
        guard let selected else { return nil }
        return try parse(selected, current: current)
    }

    static func parse(_ data: Data, current: String) throws -> MacRelease? {
        try parse(JSONDecoder().decode(Metadata.self, from: data), current: current)
    }

    private static func parse(_ release: Metadata, current: String) throws -> MacRelease? {
        guard !release.draft, !release.prerelease else { return nil }
        guard release.macOnly || release.tag_name.hasPrefix("v") else { throw UpdateError.invalid }
        let version = release.version
        guard try components(current).lexicographicallyPrecedes(components(version)) else { return nil }
        let matches = release.assets.filter { $0.name == "Antilop-Cleaner-macOS-v\(version).dmg" }
        guard !matches.isEmpty else { throw UpdateError.unavailable }
        guard matches.count == 1, let asset = matches.first, (1...104857600).contains(asset.size),
              let digest = asset.digest, digest.hasPrefix("sha256:"), digest.utf8.count == 71,
              digest.dropFirst(7).allSatisfy(\.isHexDigit) else { throw UpdateError.invalid }
        let signatures = release.assets.filter { $0.name == asset.name + ".sig" }
        guard signatures.count == 1, signatures.first?.size == 64 else { throw UpdateError.invalid }
        return MacRelease(tag: release.tag_name, version: version, bytes: asset.size, digest: String(digest.dropFirst(7)).lowercased())
    }

    func validate(_ data: Data, signature: Data) throws {
        guard let keyData = Data(base64Encoded: Self.signingKeyBase64) else { throw UpdateError.invalid }
        try validate(data, signature: signature, publicKey: keyData)
    }

    func validate(_ data: Data, signature: Data, publicKey: Data) throws {
        guard data.count == bytes, signature.count == 64,
              let key = try? Curve25519.Signing.PublicKey(rawRepresentation: publicKey),
              key.isValidSignature(signature, for: data),
              SHA256.hash(data: data).map({ String(format: "%02x", $0) }).joined() == digest else {
            throw UpdateError.invalid
        }
    }
}

final class ReleaseClient: NSObject, URLSessionTaskDelegate {
    static func allowed(_ url: URL) -> Bool {
        url.scheme == "https" && (url.port == nil || url.port == 443) && url.user == nil && url.password == nil &&
            ["github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com"].contains(url.host)
    }

    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        guard let url = request.url, Self.allowed(url), task.originalRequest?.url != MacRelease.feed else {
            completionHandler(nil)
            return
        }
        completionHandler(request)
    }

    static func fetch(_ url: URL, limit: Int) async throws -> Data {
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieStorage = nil
        config.urlCredentialStorage = nil
        config.urlCache = nil
        config.timeoutIntervalForRequest = 15
        config.timeoutIntervalForResource = url == MacRelease.feed ? 20 : 180
        let session = URLSession(configuration: config, delegate: ReleaseClient(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        var request = URLRequest(url: url)
        request.setValue("AntilopCleaner-macOS/\(MacRelease.current)", forHTTPHeaderField: "User-Agent")
        let (stream, response) = try await session.bytes(for: request)
        guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw UpdateError.network }
        guard response.expectedContentLength <= limit else { throw UpdateError.invalid }
        var data = Data()
        for try await byte in stream {
            guard data.count < limit else { throw UpdateError.invalid }
            data.append(byte)
        }
        return data
    }

    static func check() async throws -> MacRelease? {
        let data = try await fetch(MacRelease.feed, limit: 8 * 1024 * 1024)
        return try MacRelease.newest(data, current: MacRelease.current)
    }
}
