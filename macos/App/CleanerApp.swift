import SwiftUI

@main
struct CleanerApp: App {
    init() {
        NSApplication.shared.applicationIconImage = ResourceBundle.icon
    }

    var body: some Scene {
        Window("Antilop Cleaner", id: "main") {
            ContentView()
        }
        .defaultSize(width: 900, height: 560)
        .windowResizability(.contentMinSize)
    }
}
