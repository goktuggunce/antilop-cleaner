import SwiftUI

final class ResourceBundle {
    static let icon = Bundle(for: ResourceBundle.self)
        .url(forResource: "icon", withExtension: "png")
        .flatMap { NSImage(contentsOf: $0) }
}


private struct Request: Identifiable {
    let id = UUID()
    let folder: URL?
    let includeDownloads: Bool
    let running: Set<String>
    let folders: [ExtraFolder]
    let discoverSteam: Bool
    let useEnvironment: Bool

    nonisolated func results() async throws -> [Usage] {
        let scanner = Scanner()
        if let folder { return try scanner.scan(folder) }
        let environment = useEnvironment ? ExtraFolder.environment(ProcessInfo.processInfo.environment) : []
        let steam = URL.applicationSupportDirectory.appending(path: "Steam")
        let locations = Location.configured(defaults: Location.sources(includeDownloads: includeDownloads),
                                            folders: folders + environment, steamRoot: discoverSteam ? steam : nil)
        return try scanner.cleanup(locations, running: running, tools: ActiveTools.names())
    }
}

struct ContentView: View {
    enum Page { case cleanup, disk, history, settings }
    @StateObject private var updates = Updates()
    @AppStorage("automaticUpdates") private var automaticUpdates = true
    @State var page: Page = .cleanup
    @AppStorage("language") private var language = Locale.preferredLanguages.first?.hasPrefix("tr") == true ? "tr" : "en"
    @AppStorage("theme") private var theme = "system"
    @Environment(\.accessibilityReduceTransparency) private var opaque
    @State private var request: Request?
    @State private var rows: [Usage]?
    @State private var folder: URL?
    @State private var failed = false

    @AppStorage("extraFolders") private var folderData = Data()
    @AppStorage("discoverSteam") private var discoverSteam = true
    @AppStorage("useEnvironment") private var useEnvironment = true
    @State private var folderError = false
    @State private var includeDownloads = false
    @State private var actions: [String: Destination] = [:]
    @State private var selections: [String: Set<String>] = [:]
    @State private var review: Usage?
    @State private var pending: [CleanupPlan] = []
    @State private var confirming = false
    @State private var job: Task<Void, Never>?
    @State private var receipts: [Receipt] = []
    @State private var trashError = false
    @State private var historyError = false

    private func t(_ tr: String, _ en: String) -> String { language == "tr" ? tr : en }
    private var cleanup: String { t("Temizlik", "Cleanup") }
    private var disk: String { t("Disk kullanımı", "Disk usage") }
    private var settings: String { t("Ayarlar", "Settings") }
    private var history: String { t("Geçmiş", "History") }
    private var title: String {
        switch page {
        case .settings: return settings
        case .cleanup: return cleanup
        case .disk: return disk
        case .history: return history
        }
    }

    var body: some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    if let icon = ResourceBundle.icon {
                        Image(nsImage: icon).resizable().frame(width: 36, height: 36)
                    }
                    Text("Antilop Cleaner").font(.headline)
                }.padding(.bottom, 24)
                link(.cleanup, cleanup, "sparkles")
                link(.disk, disk, "internaldrive")
                link(.history, history, "clock.arrow.circlepath")
                Button {
                    trashError = !NSWorkspace.shared.open(URL(fileURLWithPath: NSHomeDirectory()).appending(path: ".Trash", directoryHint: .isDirectory))
                } label: {
                    Label(trash, systemImage: "trash").padding(10)
                }.buttonStyle(.plain)
                    .help(t("Finder’da aç", "Open in Finder"))
                    .alert(t("Çöp Sepeti açılamadı", "Could not open Trash"), isPresented: $trashError) {
                        Button(t("Tamam", "OK")) {}
                    }
                Spacer()
                if updates.release != nil && !updates.dismissed && page != .settings {
                    VStack(alignment: .leading, spacing: 8) {
                        Text(updates.message(t)).font(.headline)
                        updateButton
                        Button(t("Daha sonra", "Later")) { updates.dismissed = true }.buttonStyle(.link)
                    }.padding(.leading, 10)
                }
                link(.settings, settings, "gearshape")
            }
            .disabled(job != nil).padding(16).frame(width: 194)
            .background(opaque ? AnyShapeStyle(Color(nsColor: .windowBackgroundColor)) : AnyShapeStyle(.regularMaterial))
            Divider()
            VStack(alignment: .leading, spacing: 18) {
                Text(title).font(.largeTitle.bold())
                if updates.installing {
                    ProgressView(updates.message(t))
                } else if let job {
                    ProgressView(t("Temizleniyor…", "Cleaning…"))
                    Button(cancel) { job.cancel() }
                } else if page == .history {
                    results
                } else if page == .settings {
                    ScrollView {
                        VStack(alignment: .leading, spacing: 14) {
                            updateSettings
                            Divider()
                            Picker(t("Dil", "Language"), selection: $language) {
                                Text("Türkçe").tag("tr")
                                Text("English").tag("en")
                            }
                            Picker(t("Tema", "Theme"), selection: $theme) {
                                Text(t("Sistem", "System")).tag("system")
                                Text(t("Açık", "Light")).tag("light")
                                Text(t("Koyu", "Dark")).tag("dark")
                            }.pickerStyle(.segmented)
                            Divider()
                            folderSettings
                        }.padding(3)
                    }
                } else {
                    scanPanel
                }
                Spacer(minLength: 0)
            }
            .padding(28).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        }
        .frame(minWidth: 760, minHeight: 460)
        .disabled(updates.installing)
        .task {
            if Bundle.main.bundleIdentifier == UpdateInstaller.identifier {
                await updates.startup(enabled: automaticUpdates)
            }
        }
        .tint(.purple)
        .preferredColorScheme(theme == "system" ? nil : theme == "dark" ? .dark : .light)
        .sheet(item: $review, content: reviewSheet)
        .alert(t("Seçimi onayla", "Confirm cleanup"), isPresented: $confirming) {
            Button(cancel, role: .cancel) { pending = [] }
            Button(t("Onayla", "Confirm"), role: .destructive) { run(pending) }
        } message: { Text(confirmation(pending)) }
        .task(id: page) {
            guard page == .history else { return }
            do {
                let saved = try await History.local.load()
                if !Task.isCancelled { receipts = saved }
            } catch {
                if !Task.isCancelled { historyError = true }
            }
        }
        .task(id: request?.id) {
            guard let active = request else { return }
            do {
                let result = try await active.results()
                guard !Task.isCancelled, request?.id == active.id else { return }
                if active.folder == nil {
                    rows = result.sorted { $0.bytes > $1.bytes }
                } else {
                    rows = result
                }
            } catch {
                guard !Task.isCancelled, request?.id == active.id else { return }
                failed = true
            }
            request = nil
        }
    }

    private var updateButton: some View {
        Button(t("Güncelle", "Update")) {
            guard job == nil, request == nil else { return }
            reset()
            page = .settings
            Task { await updates.install() }
        }
        .buttonStyle(.borderedProminent)
        .disabled(updates.busy || job != nil || request != nil)
    }

    private var updateSettings: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Text("v" + MacRelease.current).bold()
                Text(updates.message(t)).font(.callout).foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                Spacer()
                if updates.release != nil {
                    updateButton
                } else {
                    Button(t("Güncellemeleri denetle", "Check for updates")) {
                        Task { await updates.check() }
                    }.disabled(updates.busy)
                }
            }
            Toggle(t("Açılışta GitHub güncellemelerini denetle", "Check GitHub for updates at launch"),
                   isOn: $automaticUpdates)
        }
    }

    private var savedFolders: [ExtraFolder] { ExtraFolder.decode(folderData) }

    private var folderSettings: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text(t("Ek tarama konumları", "Additional scan locations")).font(.headline)
                Spacer()
                Menu(t("Klasör ekle…", "Add folder…")) {
                    ForEach(ExtraFolder.choices, id: \.name) { location in
                        Button(location.rule == .steamShaders ? t("Steam kütüphanesi", "Steam library") : category(location.name)) {
                            addFolder(location)
                        }
                    }
                }.fixedSize()
            }
            Toggle(t("Steam kütüphanelerini otomatik bul", "Discover Steam libraries automatically"), isOn: $discoverSteam)
            Toggle(t("Paket yöneticilerinin ortam değişkenlerini kullan", "Use package manager environment variables"),
                   isOn: $useEnvironment)
            if savedFolders.isEmpty {
                Text(t("Elle eklenen klasör yok.", "No manually added folders.")).foregroundStyle(.secondary)
            } else {
                ForEach(savedFolders, id: \.self) { item in
                    HStack {
                        VStack(alignment: .leading) {
                            Text(category(item.category))
                            Text(item.path).font(.caption).lineLimit(1).truncationMode(.middle).help(item.path)
                        }
                        Spacer()
                        Button(t("Listeden kaldır", "Remove from list")) {
                            saveFolders(savedFolders.filter { $0 != item })
                        }
                    }
                }
            }
        }
        .alert(t("Klasör eklenemedi", "Could not add folder"), isPresented: $folderError) {
            Button(t("Tamam", "OK")) {}
        } message: {
            Text(t("Listede olmayan, erişilebilir ve sembolik bağlantı içermeyen bir klasör seç.",
                   "Choose an accessible folder without symbolic links that is not already listed."))
        }
    }

    private func saveFolders(_ folders: [ExtraFolder]) {
        do {
            folderData = try JSONEncoder().encode(folders)
        } catch {
            folderError = true
        }
    }

    private func addFolder(_ location: Location) {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.resolvesAliases = false
        panel.title = category(location.name)
        switch location.rule {
        case .steamShaders:
            panel.message = t("steamapps klasörünü içeren Steam kütüphanesini seç.",
                              "Choose the Steam library containing steamapps.")
        case .modules:
            panel.message = t("Xcode DerivedData klasörünü seç.", "Choose the Xcode DerivedData folder.")
        case .npm, .pip, .homebrew:
            panel.message = t("Paket yöneticisinin önbellek kökünü seç.", "Choose the package manager’s cache root.")
        case .cache:
            panel.message = t("Önbellek kökünü veya Cache_Data klasörünü seç.", "Choose the cache root or Cache_Data directory.")
        default:
            panel.message = t("Taşınan klasörü seç", "Choose the relocated folder") + " · " + location.folder.lastPathComponent
        }
        guard panel.runModal() == .OK, let url = panel.url else { return }
        let item = ExtraFolder(category: location.name, path: url.path)
        let fd = open(url.path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW_ANY | O_CLOEXEC)
        defer { if fd >= 0 { close(fd) } }
        guard fd >= 0, ExtraFolder.valid(item.path), !savedFolders.contains(item) else {
            folderError = true
            return
        }
        saveFolders(savedFolders + [item])
    }

    private func link(_ target: Page, _ label: String, _ symbol: String) -> some View {
        Button {
            guard page != target else { return }
            reset()
            page = target
        } label: {
            Label(label, systemImage: symbol)
                .frame(maxWidth: .infinity, alignment: .leading).padding(10)
                .background(page == target ? Color.purple.opacity(0.18) : .clear, in: RoundedRectangle(cornerRadius: 9))
                .contentShape(Rectangle())
        }.buttonStyle(.plain)
    }

    @ViewBuilder private var scanPanel: some View {
        Text(page == .cleanup
             ? t("En az 24 saatlik önbellekleri, geçici dosyaları, günlükleri ve raporları tara.",
                 "Scan caches, temporary files, logs and reports at least 24 hours old.")
             : t("Bir klasör seçerek içeriğini boyuta göre sıralayın.", "Choose a folder to see its contents by size."))
            .foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
        HStack {
            if request != nil {
                ProgressView().controlSize(.small)
                Button(t("İptal", "Cancel")) { reset() }
            } else {
                Button(page == .cleanup ? t("Tara", "Scan") : t("Klasör seç…", "Choose folder…"), action: start)
                    .buttonStyle(.borderedProminent).controlSize(.large)
            }
            Spacer()
            if page == .cleanup {
                Toggle(t("İndirilenler · 30 gün ve üzeri", "Downloads · 30+ days"),
                       isOn: Binding(get: { includeDownloads }, set: {
                           reset()
                           includeDownloads = $0
                       })).disabled(request != nil)
            } else {
                Label(t("Salt okunur", "Read only"), systemImage: "lock").foregroundStyle(.secondary)
            }
        }
        if let folder {
            Text(folder.path).lineLimit(1).truncationMode(.middle).help(folder.path)
        }
        if !receipts.isEmpty {
            results
        } else if failed {
            Text(t("Klasör okunamadı.", "Could not read the folder."))
        } else if let rows {
            if rows.isEmpty {
                Text(t("Gösterilecek dosya veya klasör yok.", "No files or folders to display."))
            } else {
                List(rows) { row in
                    HStack {
                        if page == .cleanup {
                            cleanupRow(row)
                        } else {
                            Text(row.name).lineLimit(1).truncationMode(.middle).help(row.name)
                            Spacer()
                            Text(detail(row)).monospacedDigit().foregroundStyle(.secondary)
                        }
                    }.padding(.vertical, 6)
                }.listStyle(.inset)
                if page == .cleanup { summary }
            }
        } else if request == nil {
            Spacer()
            Image(systemName: page == .cleanup ? "sparkles" : "internaldrive")
                .font(.system(size: 58)).foregroundStyle(.purple)
                .frame(maxWidth: .infinity).accessibilityHidden(true)
        }
    }

    private func category(_ name: String) -> String {
        switch name {
        case "installers": return t("Eski kurulum paketleri", "Old installers")
        case "temporary": return t("Geçici dosyalar", "Temporary files")
        case "reports": return t("Tanılama raporları", "Diagnostic reports")
        case "incomplete": return t("Yarım kalan indirmeler", "Incomplete downloads")
        case "steamShaders": return t("Steam gölgelendirici önbelleği", "Steam shader cache")
        case "npmCache": return t("npm paket önbelleği", "npm package cache")
        case "pipWheels": return t("pip paket arşivleri", "pip wheel cache")
        case "xcodeLogs": return t("Xcode etkinlik günlükleri", "Xcode activity logs")
        case "simulator": return t("Simulator günlükleri", "Simulator logs")
        case "rotatedLogs": return t("Arşivlenmiş günlükler", "Archived logs")
        case "ai": return t("Claude ve Codex geçici dosyaları", "Claude and Codex temporary files")
        case "projects": return t("Geçici klasördeki projeler", "Projects in temporary storage")
        case "npm": return t("npm günlükleri", "npm logs")
        default: return name + t(" önbelleği", " cache")
        }
    }

    private var trash: String { t("Çöp Sepeti", "Trash") }
    private var permanent: String { t("Kalıcı sil", "Delete permanently") }
    private var cancel: String { t("İptal", "Cancel") }

    private func size(_ bytes: Int64) -> String {
        ByteCountFormatter.string(fromByteCount: bytes, countStyle: .file)
    }

    private var plans: [CleanupPlan] {
        (rows ?? []).compactMap { row in
            if row.location?.allowsPermanent == true {
                return CleanupPlan(row, destination: actions[row.id] ?? .skip)
            }
            guard let names = selections[row.id], !names.isEmpty else { return nil }
            return CleanupPlan(row, destination: .trash, selected: names)
        }
    }

    private func totals(_ plans: [CleanupPlan], _ destination: Destination) -> String {
        let matching = plans.filter { $0.destination == destination }
        let count = matching.reduce(0) { $0 + $1.files.count }
        let bytes = matching.reduce(Int64(0)) { $0 + $1.bytes }
        let action = destination == .trash ? trash : permanent
        return "\(action) · \(count) " + t("dosya", count == 1 ? "file" : "files") + " · " + size(bytes)
    }

    private func confirmation(_ plans: [CleanupPlan]) -> String {
        let lines = plans.map { plan in
            let action = plan.destination == .trash ? trash : permanent
            let path = plan.location.extra ? "\n" + plan.location.folder.path : ""
            return "\(category(plan.location.name)) · \(action) · \(plan.files.count)" + path
        }
        var message = lines.joined(separator: "\n") + "\n\n" + totals(plans, .trash)
        if plans.contains(where: { $0.destination == .permanent }) {
            message += "\n" + totals(plans, .permanent) + "\n" +
                t("Kalıcı silme geri alınamaz.", "Permanent deletion cannot be undone.")
        }
        return message
    }

    @ViewBuilder private func cleanupRow(_ row: Usage) -> some View {
        VStack(alignment: .leading, spacing: 3) {
            Text(category(row.name)).fontWeight(.medium)
            if let location = row.location, location.extra {
                Text(location.folder.path).font(.caption).lineLimit(1).truncationMode(.middle)
            }
            Text(detail(row)).foregroundStyle(.secondary).font(.caption)
        }.help(row.location?.folder.path ?? "")
        Spacer()
        if row.location?.rule == .uv && (row.status == .complete || row.status == .partial) {
            Text("uv cache prune").font(.body.monospaced()).textSelection(.enabled)
                .help(t("Salt okunur analiz. Bakım için Terminal’de uv kullan.", "Read-only analysis. Use uv in Terminal for maintenance."))
        } else if !row.projects.isEmpty {
            Button(t("Finder’da göster", "Show in Finder")) {
                guard let folder = row.location?.folder else { return }
                NSWorkspace.shared.activateFileViewerSelecting(row.projects.map { folder.appending(component: $0) })
            }
        } else if !row.candidates.isEmpty {
            if row.location?.allowsPermanent == true {
                Picker(category(row.name), selection: Binding(
                    get: { actions[row.id] ?? .skip }, set: { actions[row.id] = $0 }
                )) {
                    Text(t("Atla", "Skip")).tag(Destination.skip)
                    Text(trash).tag(Destination.trash)
                    Text(permanent).tag(Destination.permanent)
                }.labelsHidden().frame(width: 172)
            } else {
                Button {
                    review = row
                } label: {
                    Text(t("İncele", "Review") + " (\(selections[row.id]?.count ?? 0))")
                }
            }
        }
    }

    private func reviewSheet(_ row: Usage) -> some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(category(row.name)).font(.title2.bold())
            Text(row.location?.folder.path ?? "").font(.caption).textSelection(.enabled)
            Text(t("Seçtiğin dosyalar onaydan sonra Çöp Sepeti’ne taşınır.",
                   "Selected files will move to Trash after confirmation."))
            if row.location?.rule.bulkReview == true {
                let all = selections[row.id]?.count == row.candidates.count
                Button(all ? t("Seçimi kaldır", "Deselect all") : t("Tümünü seç", "Select all")) {
                    selections[row.id] = all ? [] : Set(row.candidates.map(\.name))
                }
            }
            List(row.candidates, id: \.name) { file in
                HStack {
                    Toggle(isOn: Binding(get: {
                        selections[row.id]?.contains(file.name) == true
                    }, set: { checked in
                        if checked {
                            selections[row.id, default: []].insert(file.name)
                        } else {
                            selections[row.id]?.remove(file.name)
                        }
                    })) {
                        Text(file.name).textSelection(.enabled)
                    }
                    Spacer()
                    Text(size(file.bytes)).foregroundStyle(.secondary)
                }
            }
            HStack {
                Text(totals(plans, .trash))
                Spacer()
                Button(t("Bitti", "Done")) { review = nil }.keyboardShortcut(.defaultAction)
            }
        }.padding(22).frame(width: 570, height: 410)
    }

    private var summary: some View {
        let selected = plans
        return HStack {
            VStack(alignment: .leading, spacing: 4) {
                Text(totals(selected, .trash))
                Text(totals(selected, .permanent))
                    .foregroundStyle(selected.contains { $0.destination == .permanent } ? Color.red : Color.secondary)
            }.font(.callout).monospacedDigit()
            Spacer()
            Button(t("Temizle…", "Clean…")) {
                pending = selected
                confirming = true
            }.buttonStyle(.borderedProminent).disabled(selected.isEmpty)
        }
    }

    private func run(_ confirmed: [CleanupPlan]) {
        guard job == nil, !confirmed.isEmpty else { return }
        reset()
        job = Task {
            let result = await Cleaner.runConfirmed(confirmed)
            receipts = result.entries
            historyError = !result.saved
            job = nil
        }
    }

    @ViewBuilder private var results: some View {
        if historyError {
            Text(page == .history ? t("Geçmiş okunamadı.", "Could not read history.")
                 : t("Sonuçlar geçmişe kaydedilemedi.", "Could not save results to history."))
                .foregroundStyle(.red)
        }
        if receipts.isEmpty && !historyError {
            Text(t("Henüz temizlik yapılmadı.", "No cleanup history yet.")).foregroundStyle(.secondary)
        } else {
            List(receipts) { entry in
                VStack(alignment: .leading, spacing: 5) {
                    HStack {
                        Text(category(entry.category)).bold()
                        Spacer()
                        Text(entry.date, style: .date)
                        Text(entry.date, style: .time)
                    }
                    if let folder = entry.folder {
                        Text(folder).font(.caption).lineLimit(1).truncationMode(.middle).help(folder)
                    }
                    let action = entry.destination == .trash ? t("Çöp Sepeti’ne taşındı", "Moved to Trash")
                        : t("Kalıcı silindi", "Permanently deleted")
                    Text("\(action) · \(entry.completed) · \(size(entry.bytes))")
                    if !entry.names.isEmpty {
                        DisclosureGroup(t("Dosyalar", "Files")) {
                            ForEach(entry.names, id: \.self) { name in
                                Text(name).textSelection(.enabled)
                            }
                        }
                    }
                    if entry.skipped + entry.failed + entry.cancelled > 0 {
                        Text(t("Atlanan \(entry.skipped) · Başarısız \(entry.failed) · İptal \(entry.cancelled)",
                               "Skipped \(entry.skipped) · Failed \(entry.failed) · Cancelled \(entry.cancelled)"))
                            .foregroundStyle(.orange)
                    }
                }.padding(.vertical, 5)
            }
        }
    }

    private func detail(_ row: Usage) -> String {
        if row.location?.rule == .projects && (row.status == .complete || row.status == .partial) {
            let prefix = row.status == .partial ? t("Kısmi · ", "Partial · ") : ""
            return prefix + t("\(row.projects.count) proje · Salt okunur", "\(row.projects.count) projects · Read only")
        }
        let size = ByteCountFormatter.string(fromByteCount: row.bytes, countStyle: .file)
        switch row.status {
        case .running: return t("Uygulama açık, atlandı", "App running, skipped")
        case .missing: return t("Klasör bulunamadı", "Folder not found")
        case .inaccessible: return t("Okunamadı", "Inaccessible")
        case .partial: return t("Kısmi", "Partial") + " · " + size
        case .complete: return "\(row.files) " + t("dosya", row.files == 1 ? "file" : "files") + " · " + size
        }
    }

    private func reset() {
        request = nil
        rows = nil
        actions = [:]
        selections = [:]
        pending = []
        receipts = []
        historyError = false
        folder = nil
        failed = false
    }

    private func start() {
        var selected: URL?
        if page == .disk {
            let panel = NSOpenPanel()
            panel.canChooseDirectories = true
            panel.canChooseFiles = false
            guard panel.runModal() == .OK, let url = panel.url else { return }
            selected = url
        }
        reset()
        folder = selected
        request = Request(folder: selected, includeDownloads: includeDownloads,
                          running: Set(NSWorkspace.shared.runningApplications.compactMap(\.bundleIdentifier)),
                          folders: savedFolders, discoverSteam: discoverSteam, useEnvironment: useEnvironment)
    }
}
