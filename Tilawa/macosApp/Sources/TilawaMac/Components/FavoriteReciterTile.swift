import Shared
import SwiftUI

/// A favorite reciter in Favorites: opens their page, and the star removes
/// them. One that has left the catalog keeps its saved name.
struct FavoriteReciterTile: View {
    let favorite: FavoriteReciter

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.tilawaAccent) private var accent
    @State private var isHovered = false

    var body: some View {
        let reciter = catalog.reciter(of: favorite)
        Button {
            if let reciter { navigator.open(.reciter(reciter)) }
        } label: {
            HStack(spacing: 12) {
                ReciterTile(
                    artworkName: reciter?.artworkName ?? favorite.artworkName,
                    size: 48, fontSize: 20, radius: 10
                )
                VStack(alignment: .leading, spacing: 3) {
                    Text(reciter?.displayName ?? favorite.displayName)
                        .font(.system(size: 13, weight: .semibold))
                    if let reciter {
                        Text(catalog.editions(of: reciter).map(\.displayStyle).uniqued.joined(separator: " · "))
                            .font(.system(size: 11))
                            .foregroundStyle(Theme.labelSecondary)
                    } else {
                        Text("Unavailable").font(.system(size: 11)).foregroundStyle(Theme.labelSecondary)
                    }
                }
                .lineLimit(1)
                Spacer(minLength: 36)
            }
            .padding(10)
            .card(raised: isHovered && reciter != nil)
            .contentShape(Rectangle())
        }
        .buttonStyle(PressFeedback(.card))
        .disabled(reciter == nil)
        .overlay(alignment: .trailing) {
            Button {
                withAnimation(reduceMotion ? nil : .snappy(duration: 0.25)) { userLibrary.removeFavoriteReciter(favorite) }
            } label: {
                Image(systemName: "star.fill")
                    .font(.system(size: 12))
                    .foregroundStyle(accent)
                    .frame(width: 28, height: 28)
                    .contentShape(Rectangle())
            }
            .buttonStyle(PressFeedback(.favorite))
            .padding(.trailing, 8)
            .help("Remove from Favorites")
            .accessibilityLabel("Remove \(reciter?.displayName ?? favorite.displayName) from Favorites")
        }
        .onHover { isHovered = $0 }
        .accessibilityLabel(reciter?.displayName ?? String(localized: "\(favorite.displayName), unavailable"))

        .accessibilityHint("Show this reciter’s recordings")
    }
}

private extension Sequence where Element: Hashable {
    /// Distinct elements in their first-seen order.
    var uniqued: [Element] {
        var seen = Set<Element>()
        return filter { seen.insert($0).inserted }
    }
}
