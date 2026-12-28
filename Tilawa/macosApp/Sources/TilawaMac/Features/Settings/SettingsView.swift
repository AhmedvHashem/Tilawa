import SwiftUI

/// Tilawa › Settings (⌘,). General holds the interface language, the design's
/// Appearance and Accent tweaks, automatic updates when Sparkle is configured,
/// and crash reporting when this build can send reports. Storage holds what
/// downloads and imports keep on this Mac.
struct SettingsView: View {
    @Binding var appearance: AppearanceChoice
    @ObservedObject var updater: AppUpdater
    let downloads: Downloads
    let imports: Imports
    let router: AppRouter

    enum Tab: String {
        case general, storage
    }

    /// The open tab, which a "Storage Settings…" button elsewhere sets before it opens Settings.
    static let tabKey = "settingsTab"
    @AppStorage(SettingsView.tabKey) private var tab = Tab.general
    @AppStorage(AccentChoice.key) private var accent = AccentChoice.system
    @State private var language = LanguageChoice.saved
    @AppStorage(Diagnostics.consentKey) private var shareDiagnostics: Bool?

    var body: some View {
        TabView(selection: $tab) {
            Form {
                Section {
                    Picker("Language", selection: $language) {
                        ForEach(LanguageChoice.allCases, id: \.self) { Text($0.title).tag($0) }
                    }
                    .onChange(of: language) { $0.save() }
                } footer: {
                    if language != LanguageChoice.launched {
                        HStack {
                            Text("Tilawa changes language when it opens again.")
                                .font(.footnote)
                                .foregroundStyle(.secondary)
                            Spacer()
                            // A build run from the terminal is no app bundle to reopen.
                            if Bundle.main.bundleURL.pathExtension == "app" {
                                Button("Restart Now") { LanguageChoice.relaunch() }
                            }
                        }
                    }
                }

                Picker("Appearance", selection: $appearance) {
                    ForEach(AppearanceChoice.allCases, id: \.self) { Text($0.title).tag($0) }
                }
                .pickerStyle(.segmented)

                LabeledContent("Accent color") {
                    HStack(spacing: 16) {
                        ForEach(AccentChoice.allCases, id: \.self) { choice in
                            AccentSwatch(choice: choice, isSelected: accent == choice) { accent = choice }
                        }
                    }
                }

                if updater.isAvailable {
                    Section("Updates") {
                        Toggle("Automatically check for updates", isOn: Binding(
                            get: { updater.automaticallyChecksForUpdates },
                            set: { updater.setAutomaticallyChecksForUpdates($0) }
                        ))
                        Button("Check for Updates…", action: updater.checkForUpdates)
                            .disabled(!updater.canCheckForUpdates)
                    }
                }

                if Diagnostics.isAvailable {
                    Section {
                        Toggle("Share crash reports", isOn: Binding(
                            get: { shareDiagnostics == true },
                            set: { shareDiagnostics = $0; Diagnostics.apply(sharing: $0) }
                        ))
                    } header: {
                        Text("Privacy")
                    } footer: {
                        Text("Crash reports and anonymous launch counts, with your Mac’s model and macOS version. Never what you listen to or search for.")
                            .font(.footnote)
                            .foregroundStyle(.secondary)
                    }
                }
            }
            .formStyle(.grouped)
            .tabItem { Label("General", systemImage: "gearshape") }
            .tag(Tab.general)

            StorageSettings(downloads: downloads, imports: imports, router: router)
                .tabItem { Label("Storage", systemImage: "internaldrive") }
                .tag(Tab.storage)
        }
        .frame(width: 460)
        .fixedSize(horizontal: false, vertical: true)
        .tint(accent.color)
    }
}

/// One accent choice as a colored dot with its name, like System Settings.
private struct AccentSwatch: View {
    let choice: AccentChoice
    let isSelected: Bool
    let select: () -> Void

    var body: some View {
        Button(action: select) {
            VStack(spacing: 5) {
                Circle()
                    .fill(choice.color)
                    .frame(width: 18, height: 18)
                    .overlay {
                        if isSelected { Circle().fill(.white).frame(width: 6, height: 6) }
                    }
                    .padding(3)
                    .overlay(Circle().strokeBorder(isSelected ? choice.color : .clear, lineWidth: 1.5))
                Text(choice.title)
                    .font(.system(size: 11))
                    .foregroundStyle(isSelected ? .primary : .secondary)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(PressFeedback(.tab))
        .accessibilityLabel("\(choice.title) accent")
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}
