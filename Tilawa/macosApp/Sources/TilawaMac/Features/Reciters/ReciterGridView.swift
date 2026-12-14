import Shared
import SwiftUI

/// The whole catalog, with search and filters. Featured reciters live on Home.
struct ReciterGridView: View {
    let isActive: Bool
    let query: String
    let clearQuery: () -> Void

    @EnvironmentObject private var catalog: Catalog

    @State private var riwayahId: Int32?
    @State private var style: String?
    @State private var syncOnly = false
    @State private var matchCache = MatchCache()

    private final class MatchCache {
        var catalogLoaded = false
        var reciterCount = -1
        var query = ""
        var riwayahId: Int32?
        var style: String?
        var syncOnly = false
        var matches: [Reciter] = []
        var hasComputed = false
    }

    var body: some View {
        CatalogGate {
            ScrollView {
                VStack(alignment: .leading, spacing: 0) {
                    let matches = resolvedMatches()
                    SectionHeading(title: "All reciters", detail: String(localized: "\(matches.count) of \(catalog.reciters.count)"))
                        .padding(.bottom, 14)
                    filterBar.padding(.bottom, 20)
                    if matches.isEmpty {
                        StateMessage(
                            symbol: "magnifyingglass",
                            title: "No reciters match",
                            message: "Try another name, or clear the filters.",
                            actionTitle: "Clear Filters",
                            action: clear
                        )
                    } else {
                        ReciterGrid(reciters: matches, filteredEdition: isFiltering ? matchingEdition : nil)
                    }
                }
                .padding(.horizontal, 32)
                .padding(.top, 26)
                .padding(.bottom, 32)
            }
        }
    }

    // MARK: - Filters

    /// One row when it fits; otherwise the riwayah chips get a row of their own.
    private var filterBar: some View {
        ViewThatFits(in: .horizontal) {
            HStack(spacing: 10) {
                riwayahPicker
                Divider().frame(height: 18)
                otherFilters
            }
            VStack(alignment: .leading, spacing: 10) {
                riwayahPicker
                HStack(spacing: 10) { otherFilters }
            }
        }
        .font(.system(size: 12))
    }

    private var riwayahPicker: some View {
        FilterChips(
            title: "Riwayah",
            options: [(Int32?.none, String(localized: "All riwayat"))] + catalog.riwayahOptions.map { (Int32?.some($0.id), $0.name) },
            more: catalog.moreRiwayahOptions.map { (Int32?.some($0.id), $0.name) },
            selection: $riwayahId
        )
    }

    @ViewBuilder
    private var otherFilters: some View {
        FilterChips(
            title: "Recitation style",
            options: [(String?.none, String(localized: "All recordings"))] + catalog.styleOptions.map { (String?.some($0.style), $0.name) },
            more: catalog.moreStyleOptions.map { (String?.some($0.style), $0.name) },
            selection: $style
        )

        Divider().frame(height: 18)

        FilterToggle(title: "Verse Sync", symbol: "waveform", isOn: $syncOnly)
            .help("Reciters with ayah timing on at least one recording")

        Button("Clear", action: clear)
            .buttonStyle(PressFeedback(.link))
            .fixedSize()
            .disabled(!isFiltering)
    }

    private func resolvedMatches() -> [Reciter] {
        if !isActive && matchCache.hasComputed {
            return matchCache.matches
        }
        let count = catalog.reciters.count
        if matchCache.hasComputed
            && matchCache.catalogLoaded == catalog.isLoaded
            && matchCache.reciterCount == count
            && matchCache.query == query
            && matchCache.riwayahId == riwayahId
            && matchCache.style == style
            && matchCache.syncOnly == syncOnly
        {
            return matchCache.matches
        }

        let queryKey = catalog.searchKey(for: query)
        let filtered = catalog.reciters.filter { self.matches($0, queryKey: queryKey) }
        matchCache.catalogLoaded = catalog.isLoaded
        matchCache.reciterCount = count
        matchCache.query = query
        matchCache.riwayahId = riwayahId
        matchCache.style = style
        matchCache.syncOnly = syncOnly
        matchCache.matches = filtered
        matchCache.hasComputed = true
        return filtered
    }

    private var isFiltering: Bool { riwayahId != nil || style != nil || syncOnly }

    private func clear() {
        riwayahId = nil
        style = nil
        syncOnly = false
        clearQuery()
    }

    /// Filters combine: a reciter matches when one edition satisfies all of them.
    private func matches(_ reciter: Reciter, queryKey: String) -> Bool {
        guard catalog.matches(reciter, queryKey: queryKey) else { return false }
        return !isFiltering || matchingEdition(reciter) != nil
    }

    private func matchingEdition(_ reciter: Reciter) -> RecitationEdition? {
        let selectedRiwayah = riwayahId.map { String($0) }
        return catalog.editions(of: reciter).first { edition in
            Catalog.rules.matchesEdition(riwayah: edition.riwayah.id.map(String.init) ?? "",
                                         style: edition.style, timed: edition.hasTiming,
                                         selectedRiwayah: selectedRiwayah,
                                         selectedStyle: style, syncOnly: syncOnly)
        }
    }

}

/// Reciter cards in the design's portrait layout, four across at the default width.
struct ReciterGrid: View {
    let reciters: [Reciter]
    var filteredEdition: ((Reciter) -> RecitationEdition?)? = nil

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator
    @Environment(\.playbackActions) private var playback

    private let columns = [GridItem(.adaptive(minimum: 200, maximum: 280), spacing: 20)]

    var body: some View {
        LazyVGrid(columns: columns, alignment: .leading, spacing: 20) {
            ForEach(reciters, id: \.self) { reciter in
                let selected = filteredEdition?(reciter)
                ReciterCard(
                    reciter: reciter,
                    styles: catalog.styles(of: reciter),
                    hasSync: catalog.hasSync(of: reciter),
                    open: {
                        if let selected { navigator.openRecording(selected, of: reciter) }
                        else { navigator.open(.reciter(reciter)) }
                    }
                )
                .contextMenu {
                    if let edition = selected ?? catalog.preferredEdition(of: reciter), edition.availableSurahCount > 0 {
                        Button(edition.availableSurahCount == 114 ? LocalizedStringKey("Play Complete Muṣḥaf") : LocalizedStringKey("Play available surahs")) { playback.play(catalog.queue(edition)) }
                        Button("Download") {}.disabled(true) // A placeholder until downloads exist.
                    }
                }
            }
        }
    }
}

/// Shows the catalog's content once loaded, and its loading and failure states until then.
struct CatalogGate<Content: View>: View {
    @EnvironmentObject private var catalog: Catalog
    @ViewBuilder let content: Content

    var body: some View {
        if catalog.isLoaded && catalog.reciters.isEmpty {
            StateMessage(symbol: "person.2", title: "No reciters available")
        } else if catalog.isLoaded {
            content
        } else if catalog.failure != nil {
            StateMessage(
                symbol: "wifi.exclamationmark",
                title: "Couldn't reach the catalogue",
                message: "Check your connection and try again.",
                actionTitle: "Try Again"
            ) { Task { await catalog.load() } }
        } else {
            VStack(spacing: 10) {
                ProgressView()
                Text("Loading reciters").font(.system(size: 12)).foregroundStyle(Theme.labelSecondary)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
    }
}

/// Saved items stay readable when a catalog request fails.
struct LibraryCatalogNotice: View {
    @EnvironmentObject private var catalog: Catalog

    var body: some View {
        if catalog.failure != nil {
            HStack {
                Label("Couldn't reach the catalogue", systemImage: "wifi.exclamationmark")
                Spacer()
                Button("Try Again") { Task { await catalog.load() } }
            }
            .padding()
            .card()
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

extension Sequence where Element: Hashable {
    /// Distinct elements in their first-seen order.
    var uniqued: [Element] {
        var seen = Set<Element>()
        return filter { seen.insert($0).inserted }
    }
}

/// One filter group as Liquid Glass chips; the selected chip is prominent
/// glass. A segmented control below macOS 26. The rarer choices sit in a
/// More menu after the chips, which takes the chosen one's name.
struct FilterChips<Value: Hashable>: View {
    let title: LocalizedStringKey
    let options: [(value: Value, label: String)]
    var more: [(value: Value, label: String)] = []
    @Binding var selection: Value

    var body: some View {
        if #available(macOS 26, *) {
            // Spacing 0 keeps chips from melting together, which bled the
            // selected chip's tint into its neighbour.
            GlassEffectContainer(spacing: 0) {
                HStack(spacing: 6) {
                    ForEach(options.indices, id: \.self) { index in
                        chip(options[index])
                    }
                    if !more.isEmpty {
                        let menu = moreMenu.menuStyle(.button).buttonBorderShape(.capsule)
                        if chosenMore != nil { menu.buttonStyle(.glassProminent) } else { menu.buttonStyle(.glass).tint(nil) }
                    }
                }
            }
            .fixedSize()
            .accessibilityElement(children: .contain)
            .accessibilityLabel(title)
        } else {
            HStack(spacing: 6) {
                Picker(title, selection: $selection) {
                    ForEach(options.indices, id: \.self) { Text(options[$0].label).tag(options[$0].value) }
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                if !more.isEmpty { moreMenu }
            }
            .fixedSize()
        }
    }

    private var chosenMore: (value: Value, label: String)? { more.first { $0.value == selection } }

    private var moreMenu: some View {
        Menu {
            Picker(title, selection: $selection) {
                ForEach(more.indices, id: \.self) { Text(more[$0].label).tag(more[$0].value) }
            }
            .pickerStyle(.inline)
            .labelsHidden()
        } label: {
            Text(chosenMore?.label ?? String(localized: "More"))
        }
        .fixedSize()
        .accessibilityAddTraits(chosenMore != nil ? .isSelected : [])
    }

    @available(macOS 26, *)
    @ViewBuilder
    private func chip(_ option: (value: Value, label: String)) -> some View {
        let isSelected = selection == option.value
        let button = Button(option.label) {
            withAnimation(.snappy(duration: 0.2)) { selection = option.value }
        }
        .buttonBorderShape(.capsule)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        if isSelected { button.buttonStyle(.glassProminent) } else { button.buttonStyle(.glass).tint(nil) }
    }
}

/// An on/off filter in the same glass as `FilterChips`.
struct FilterToggle: View {
    let title: LocalizedStringKey
    let symbol: String
    @Binding var isOn: Bool

    var body: some View {
        if #available(macOS 26, *) {
            let button = Button {
                withAnimation(.snappy(duration: 0.2)) { isOn.toggle() }
            } label: {
                Label(title, systemImage: symbol)
            }
            .buttonBorderShape(.capsule)
            .fixedSize()
            .accessibilityAddTraits(isOn ? .isSelected : [])
            if isOn { button.buttonStyle(.glassProminent) } else { button.buttonStyle(.glass).tint(nil) }
        } else {
            Toggle(isOn: $isOn) { Label(title, systemImage: symbol) }
                .toggleStyle(.button)
                .fixedSize()
        }
    }
}
