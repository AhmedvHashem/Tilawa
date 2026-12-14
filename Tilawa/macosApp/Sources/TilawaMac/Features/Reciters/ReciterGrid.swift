import Shared
import SwiftUI

/// Reciter cards in the design's portrait layout, four across at the default width.
struct ReciterGrid: View {
    let reciters: [Reciter]
    /// While filtering, the recording each card opens and plays in place of the reciter's default.
    var filteredEdition: (@MainActor (Reciter) -> RecitationEdition?)? = nil

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator
    @Environment(\.playbackActions) private var playback

    private let columns = [GridItem(.adaptive(minimum: 200, maximum: 280), spacing: 20)]

    var body: some View {
        LazyVGrid(columns: columns, alignment: .leading, spacing: 20) {
            ForEach(reciters, id: \.self) { reciter in
                let actions = ReciterCardActions(
                    reciter: reciter, filtered: filteredEdition?(reciter),
                    preferred: catalog.preferredEdition(of: reciter), navigator: navigator,
                    play: { playback.play(catalog.queue($0)) }
                )
                ReciterCard(
                    reciter: reciter,
                    styles: catalog.styles(of: reciter),
                    hasSync: catalog.hasSync(of: reciter),
                    open: actions.open
                )
                .contextMenu {
                    if let play = actions.play {
                        Button(actions.isComplete ? LocalizedStringKey("Play Complete Muṣḥaf") : LocalizedStringKey("Play available surahs"), action: play)
                        Button("Download") {}.disabled(true) // A placeholder until downloads exist.
                    }
                }
            }
        }
    }
}

private struct ReciterCard: View {
    let reciter: Reciter
    let styles: String
    let hasSync: Bool
    let open: () -> Void

    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var isHovered = false

    var body: some View {
        let isFavorite = userLibrary.isFavorite(reciter)
        Button(action: open) {
            VStack(alignment: .leading, spacing: 0) {
                ReciterTile(artworkName: reciter.artworkName)
                    .aspectRatio(4 / 3, contentMode: .fit)
                    .overlay(alignment: .bottom) { Theme.hairline.frame(height: 0.5) }

                VStack(alignment: .leading, spacing: 3) {
                    Text(reciter.displayName)
                        .font(.system(size: 13, weight: .semibold))
                    HStack(spacing: 6) {
                        Text(styles)
                            .font(.system(size: 11))
                            .foregroundStyle(Theme.labelSecondary)
                        if hasSync { Tag(title: "Sync", symbol: "waveform") }
                    }
                    .padding(.top, 1)
                }
                .lineLimit(1)
                .padding(.horizontal, 12)
                .padding(.top, 11)
                .padding(.bottom, 12)
            }
            .card(raised: isHovered)
            .offset(y: isHovered && !reduceMotion ? -2 : 0)
            .animation(reduceMotion ? nil : .easeOut(duration: 0.15), value: isHovered)
            .contentShape(Rectangle())
        }
        .buttonStyle(PressFeedback(.card))
        // Beside the card's button, not inside it: the star shows on hover
        // and stays while the reciter is a favorite.
        .overlay(alignment: .topTrailing) {
            if isHovered || isFavorite {
                ReciterFavoriteButton(reciter: reciter, controlSize: .small)
                    .padding(8)
                    .offset(y: isHovered && !reduceMotion ? -2 : 0)
                    .transition(.opacity)
            }
        }
        .onHover { isHovered = $0 }
        .contextMenu {
            Button(isFavorite ? "Remove from Favorites" : "Add to Favorites") { userLibrary.toggleFavorite(reciter) }
        }
        .accessibilityLabel(reciter.displayName)
        .accessibilityValue(hasSync ? String(localized: "\(styles), Verse Sync") : styles)

        .accessibilityHint("Show riwayat and recording styles")
        .accessibilityAction(named: isFavorite ? "Remove from Favorites" : "Add to Favorites") {
            userLibrary.toggleFavorite(reciter)
        }
    }
}
