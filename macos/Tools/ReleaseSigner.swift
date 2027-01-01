import CryptoKit
import Foundation
import Security

// This utility is compiled separately from the app and its test bundle.
typealias SigningKey = Curve25519.Signing.PrivateKey

func fail(_ message: String) -> Never {
    FileHandle.standardError.write(Data((message + "\n").utf8))
    exit(1)
}

func check(_ status: OSStatus) {
    if status != errSecSuccess {
        fail("Keychain error \(status). Check access to the original release key.")
    }
}

func key(create: Bool) throws -> SigningKey {
    let item: [CFString: Any] = [
        kSecClass: kSecClassGenericPassword,
        kSecAttrService: "com.antilopgames.AntilopCleaner.release",
        kSecAttrAccount: "ed25519"
    ]
    var query = item
    query[kSecReturnData] = true
    var result: CFTypeRef?
    let status = SecItemCopyMatching(query as CFDictionary, &result)
    if create && status == errSecItemNotFound {
        let signingKey = SigningKey()
        var newItem = item
        newItem[kSecAttrLabel] = "Antilop Cleaner macOS release signing (Ed25519)"
        newItem[kSecValueData] = signingKey.rawRepresentation
        check(SecItemAdd(newItem as CFDictionary, nil))
        return signingKey
    }
    check(status)
    guard let data = result as? Data else { fail("Unable to read release key.") }
    return try SigningKey(rawRepresentation: data)
}

do {
    let args = CommandLine.arguments
    if args.count == 2 && args[1] == "initialize" {
        print(try key(create: true).publicKey.rawRepresentation.base64EncodedString())
    } else if args.count == 4 && args[1] == "sign" {
        let signingKey = try key(create: false)
        let publicKey = signingKey.publicKey
        guard publicKey.rawRepresentation.base64EncodedString() == args[2] else {
            fail("The Keychain key does not match the app's pinned public key.")
        }
        let dmg = URL(fileURLWithPath: args[3])
        let data = try Data(contentsOf: dmg)
        guard dmg.pathExtension == "dmg", (1...104857600).contains(data.count) else { fail("Invalid image.") }
        let signature = try signingKey.signature(for: data)
        guard publicKey.isValidSignature(signature, for: data) else { fail("Signature self-check failed.") }
        try signature.write(to: dmg.appendingPathExtension("sig"), options: .withoutOverwriting)
    } else {
        fail("Usage: ReleaseSigner initialize | sign PUBLIC_KEY_BASE64 FILE.dmg")
    }
} catch {
    fail("Signing failed: \(error.localizedDescription)")
}
