import SwiftUI
import UIKit

/// Settings sheet presented from Home's gear button (or iPad sidebar):
/// Appearance, Accent color (live), Language shortcut to iOS Settings, Privacy (DSN-gated), and About.
struct SettingsView: View {
    /// Opened for a download that ran out of room.
    var showsStorage = false
    @AppStorage(AppearanceChoice.key) private var appearance = AppearanceChoice.system
    @AppStorage(AccentChoice.key) private var accent = AccentChoice.system
    @AppStorage(Diagnostics.consentKey) private var shareDiagnostics: Bool?
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            ScrollViewReader { scroll in
                Form {
                    Section("Appearance") {
                        Picker("Appearance", selection: $appearance) {
                            ForEach(AppearanceChoice.allCases, id: \.self) { choice in
                                Text(choice.title).tag(choice)
                            }
                        }

                        HStack {
                            Text("Accent color")
                            Spacer()
                            HStack(spacing: 4) {
                                ForEach(AccentChoice.allCases, id: \.self) { choice in
                                    AccentSwatch(choice: choice, isSelected: accent == choice) {
                                        TilawaHaptics.impact(.light)
                                        accent = choice
                                    }
                                }
                            }
                        }
                    }

                    Section {
                        Button {
                            if let url = URL(string: UIApplication.openSettingsURLString) {
                                UIApplication.shared.open(url)
                            }
                        } label: {
                            HStack {
                                Text("Language")
                                    .foregroundStyle(.primary)
                                Spacer()
                                Text(Interface.currentLanguageDisplayName)
                                    .foregroundStyle(Theme.labelSecondary)
                                Image(systemName: "arrow.up.right")
                                    .font(.caption.weight(.semibold))
                                    .foregroundStyle(Theme.labelSecondary)
                            }
                        }
                    } header: {
                        Text("Language")
                    } footer: {
                        Text("Opens iOS Settings, where Tilawa’s language is set.")
                    }

                    StorageSettings()

                    if Diagnostics.isAvailable {
                        Section {
                            Toggle("Share crash reports", isOn: Binding(
                                get: { shareDiagnostics == true },
                                set: {
                                    shareDiagnostics = $0
                                    Diagnostics.apply(sharing: $0)
                                }
                            ))
                        } header: {
                            Text("Privacy")
                        } footer: {
                            Text("Crash reports, release sessions, and time to first audio, with app and iOS versions and your device’s model. Never what you listen to or search for.")
                        }
                    }

                    Section("About") {
                        LabeledContent("Version", value: appVersion)
                        NavigationLink("Acknowledgements") {
                            AcknowledgementsView()
                        }
                    }
                }
                .onAppear { if showsStorage { scroll.scrollTo(StorageSettings.anchor, anchor: .top) } }
            }
            .navigationTitle("Settings")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button {
                        dismiss()
                    } label: {
                        Image(systemName: "checkmark")
                    }
                    .tint(.primary)
                    .accessibilityLabel("Done")
                }
            }
        }
        .presentationDetents([.large])
    }

    private var appVersion: String {
        let raw = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0.2.0"
        return raw.localizedDigits
    }
}

private struct AccentSwatch: View {
    let choice: AccentChoice
    let isSelected: Bool
    let select: () -> Void

    var body: some View {
        Button(action: select) {
            Circle()
                .fill(choice.color)
                .frame(width: 28, height: 28)
                .overlay {
                    if isSelected {
                        Circle()
                            .strokeBorder(.background, lineWidth: 2.5)
                            .padding(2)
                    }
                }
                .overlay {
                    if isSelected {
                        Circle()
                            .strokeBorder(Theme.labelTertiary, lineWidth: 1.5)
                    }
                }
                .frame(minWidth: 44, minHeight: 44)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel("\(choice.accessibilityName) accent")
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}

private struct AcknowledgementsView: View {
    var body: some View {
        List {
            Section("Quran Data") {
                Text("All recitations are streamed from MP3Quran.")
                    .font(.subheadline)
                    .foregroundStyle(Theme.labelSecondary)
            }

            // Each bundled font and the notice file that ships beside it.
            ForEach([("TilawaRuqaaInk", "OFL"), ("surah-name-v4", "NOTICE"), ("uthmanic_hafs_v20", "NOTICE")], id: \.0) { font, kind in
                if let notice = readBundledNotice(name: "\(font)-\(kind)") {
                    Section {
                        Text(notice)
                            .font(.caption)
                            .foregroundStyle(Theme.labelSecondary)
                    } header: {
                        Text(verbatim: font)
                    }
                }
            }
        }
        .navigationTitle("Acknowledgements")
        .navigationBarTitleDisplayMode(.inline)
    }

    private func readBundledNotice(name: String) -> String? {
        guard let url = Bundle.main.url(forResource: name, withExtension: "txt"),
              let content = try? String(contentsOf: url, encoding: .utf8) else { return nil }
        return content.trimmingCharacters(in: .whitespacesAndNewlines)
    }
}
