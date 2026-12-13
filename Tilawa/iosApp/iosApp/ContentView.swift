import Shared
import SwiftUI

struct ContentView: View {
    @State private var reciters: [com.hashem.tilawa.domain.model.Reciter] = []
    @State private var status: String? = "Loading reciters…"
    private let library = api.QuranLibrary()
    private let columns = [GridItem(.adaptive(minimum: 156, maximum: 220), spacing: 14)]

    var body: some View {
        NavigationStack {
            Group {
                if let status {
                    VStack(spacing: 16) {
                        if status.hasPrefix("Loading") {
                            ProgressView()
                        }
                        Text(status)
                            .multilineTextAlignment(.center)
                    }
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .padding()
                } else {
                    ScrollView {
                        LazyVGrid(columns: columns, spacing: 14) {
                            ForEach(reciters, id: \.self) { reciter in
                                ReciterCard(reciter: reciter)
                            }
                        }
                        .padding(16)
                    }
                    .background(Color(.systemGroupedBackground))
                }
            }
            .navigationTitle("Tilawa")
            .task { await loadReciters() }
        }
    }

    @MainActor
    private func loadReciters() async {
        do {
            let result = try await library.reciters()
            guard !Task.isCancelled else { return }
            if let failure = result.failure {
                status = failure.message
            } else {
                reciters = result.reciters
                status = nil
            }
        } catch is CancellationError {
            return
        } catch {
            status = "Could not load reciters: \(error.localizedDescription)"
        }
    }
}

private struct ReciterCard: View {
    let reciter: com.hashem.tilawa.domain.model.Reciter

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            ReciterTile(artworkName: reciter.artworkName)
                .aspectRatio(4 / 3, contentMode: .fit)
                .overlay(alignment: .bottom) {
                    Divider()
                }

            VStack(alignment: .leading, spacing: 2) {
                Text(reciter.name)
                    .font(.subheadline.weight(.semibold))
                    .lineLimit(1)
                if !reciter.arabicName.isEmpty {
                    Text(reciter.arabicName)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .environment(\.layoutDirection, .rightToLeft)
                }
            }
            .padding(.horizontal, 11)
            .padding(.vertical, 9)
        }
        .background(Color(.secondarySystemGroupedBackground))
        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(Color(.separator).opacity(0.45), lineWidth: 0.5)
        )
    }
}

private struct ReciterTile: View {
    let artworkName: String

    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.colorSchemeContrast) private var contrast

    private var isArabic: Bool {
        artworkName.unicodeScalars.first.map { (0x0600...0x06FF).contains($0.value) } ?? false
    }

    var body: some View {
        let wraps = artworkName.count > 12 && artworkName.contains(" ")
        let fontSize: CGFloat = wraps ? 36 : 48
        let washOpacity: Double = contrast == .increased
            ? (colorScheme == .dark ? 0.10 : 0.06)
            : (colorScheme == .dark ? 0.16 : 0.11)

        ZStack {
            Color(.secondarySystemGroupedBackground)
            Color.accentColor.opacity(washOpacity)
            Text(artworkName)
                .font(.custom("TilawaRuqaaInk-Regular", size: fontSize))
                .foregroundStyle(Color.accentColor)
                .multilineTextAlignment(.center)
                .lineSpacing(wraps ? -fontSize * 0.42 : 0)
                .lineLimit(wraps ? 2 : 1)
                .minimumScaleFactor(0.28)
                .allowsTightening(false)
                .padding(.horizontal, 14)
                .offset(y: -fontSize * 0.11)
                .environment(\.layoutDirection, isArabic ? .rightToLeft : .leftToRight)
        }
        .accessibilityHidden(true)
    }
}

struct ContentView_Previews: PreviewProvider {
    static var previews: some View {
        ContentView()
    }
}
