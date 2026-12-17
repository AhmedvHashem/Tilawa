import Shared
import SwiftUI
import UIKit

@ViewBuilder
func reciterSection<Content: View, Header: View>(
    @ViewBuilder content: () -> Content,
    @ViewBuilder header: () -> Header
) -> some View {
    let section = Section {
        content()
            .buttonStyle(.plain)
            .listRowInsets(EdgeInsets())
            .listRowSeparator(.hidden)
            .listRowBackground(Color.clear)
    } header: {
        if #available(iOS 26, *) {
            // Restore the grouped list inset only for the heading, leaving cards free to scroll edge to edge.
            header().padding(.horizontal, 20)
        } else {
            header()
        }
    }
    .listSectionSeparator(.hidden)
    if #available(iOS 26, *) {
        section.listSectionMargins(.horizontal, 0)
    } else {
        section
    }
}

struct FavoriteReciterStrip: View {
    let reciters: [FavoriteReciter]

    var body: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(alignment: .top, spacing: 14) {
                ForEach(reciters, id: \.self) { favorite in
                    FavoriteReciterStripCard(favorite: favorite)
                }
            }
        }
        .scrollClipDisabled()
        .contentMargins(.horizontal, 16, for: .scrollContent)
    }
}

private struct FavoriteReciterStripCard: View {
    let favorite: FavoriteReciter
    @Environment(\.tilawaAccent) private var accent
    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator

    var body: some View {
        let reciter = catalog.reciter(of: favorite)
        let isUnavailable = catalog.isLoaded && reciter == nil
        let label = VStack(spacing: 7) {
            ReciterTile(
                artworkName: reciter?.artworkName ?? favorite.arabicName ?? favorite.name,
                size: 100,
                fontSize: 32,
                radius: 18
            )
            .opacity(isUnavailable ? 0.6 : 1)
            Text(favorite.displayName)
                .font(.footnote.weight(.medium))
                .foregroundStyle(isUnavailable ? Theme.labelSecondary : .primary)
                .lineLimit(2, reservesSpace: true)
                .multilineTextAlignment(.center)
                .frame(width: 100)
        }
        .contentShape(Rectangle())

        let open = reciter.map { reciter in { navigator.openReciter(reciter) } }
        let remove = { userLibrary.removeFavoriteReciter(favorite) }
        Button {
            open?()
        } label: {
            ReciterMenuLabel(
                label: label.environment(\.tilawaAccent, accent),
                open: open,
                isFavorite: true,
                toggleFavorite: remove
            )
            .fixedSize()
        }
        .buttonStyle(.plain)
        .accessibilityLabel(favorite.displayName)
        .accessibilityAction(named: Text("Remove from Favorites"), remove)
    }
}

/// Scope the native menu to a single card even in a List, where SwiftUI otherwise
/// promotes the first context menu to the entire horizontal row.
struct ReciterMenuLabel<Content: View>: UIViewRepresentable {
    let label: Content
    let open: (() -> Void)?
    var play: (() -> Void)? = nil
    let isFavorite: Bool
    let toggleFavorite: () -> Void

    private var configuration: some UIContentConfiguration {
        UIHostingConfiguration { label }.margins(.all, 0)
    }

    func makeUIView(context: Context) -> UIView {
        let view = configuration.makeContentView()
        view.addInteraction(UIContextMenuInteraction(delegate: context.coordinator))
        return view
    }

    func updateUIView(_ view: UIView, context: Context) {
        context.coordinator.card = self
        (view as? UIContentView)?.configuration = configuration
    }

    func makeCoordinator() -> Coordinator { Coordinator(card: self) }

    final class Coordinator: NSObject, UIContextMenuInteractionDelegate {
        var card: ReciterMenuLabel

        init(card: ReciterMenuLabel) { self.card = card }

        func contextMenuInteraction(
            _ interaction: UIContextMenuInteraction,
            configurationForMenuAtLocation location: CGPoint
        ) -> UIContextMenuConfiguration? {
            UIContextMenuConfiguration(identifier: nil, previewProvider: nil) { [card] _ in
                var actions: [UIAction] = []
                if let open = card.open {
                    actions.append(UIAction(
                        title: String(localized: "Go to Reciter"),
                        image: UIImage(systemName: "person")
                    ) { _ in open() })
                }
                if let play = card.play {
                    actions.append(UIAction(
                        title: String(localized: "Play"),
                        image: UIImage(systemName: "play")
                    ) { _ in play() })
                }
                actions.append(UIAction(
                    title: card.isFavorite ? String(localized: "Remove from Favorites") : String(localized: "Add to Favorites"),
                    image: UIImage(systemName: card.isFavorite ? "star.slash" : "star"),
                    attributes: card.isFavorite ? .destructive : []
                ) { _ in card.toggleFavorite() })
                return UIMenu(children: actions)
            }
        }
    }
}
