import SwiftUI

@MainActor
final class Updates: ObservableObject {
    enum Status { case idle, checking, current, ready, installing, failed(UpdateError) }
    @Published private(set) var status = Status.idle
    @Published private(set) var release: MacRelease?
    @Published var dismissed = false
    private var started = false

    var installing: Bool {
        if case .installing = status { return true }
        return false
    }

    var busy: Bool {
        if case .checking = status { return true }
        return installing
    }

    func startup(enabled: Bool) async {
        guard !started else { return }
        started = true
        if enabled { await check() }
    }

    func check(fetch: () async throws -> MacRelease? = ReleaseClient.check) async {
        guard !busy else { return }
        status = .checking
        release = nil
        do {
            release = try await fetch()
            status = release == nil ? .current : .ready
            dismissed = false
        } catch {
            status = .failed(error as? UpdateError ?? .network)
        }
    }

    func install() async {
        guard !busy, let release else { return }
        status = .installing
        do {
            try await UpdateInstaller.install(release)
            NSApplication.shared.terminate(nil)
        } catch {
            self.release = nil
            status = .failed(error as? UpdateError ?? .network)
        }
    }

    func message(_ t: (String, String) -> String) -> String {
        switch status {
        case .idle: return t("GitHub güncellemeleri", "GitHub updates")
        case .checking: return t("Güncellemeler denetleniyor…", "Checking for updates…")
        case .current: return t("Uygulama güncel.", "You’re up to date.")
        case .ready: return t("Yeni sürüm", "New version") + " " + (release?.version ?? "")
        case .installing: return t("Güncelleme indiriliyor ve doğrulanıyor…", "Downloading and verifying update…")
        case .failed(.unavailable): return t("Bu sürümde macOS paketi yok.", "No macOS package for this release.")
        case .failed(.invalid): return t("Güncelleme doğrulanamadı.", "Update verification failed.")
        case .failed(.install): return t("Kurulum başarısız. Yazma iznini kontrol et.", "Install failed. Check write access.")
        case .failed(.network): return t("GitHub’a ulaşılamadı. Tekrar dene.", "Could not reach GitHub. Try again.")
        }
    }
}
