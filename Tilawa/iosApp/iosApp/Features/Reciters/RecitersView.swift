import Shared
import SwiftUI

/// Full reciter catalog with search, toolbar filter menu (riwayah, style, Verse Sync), and adaptive grid.
struct RecitersView: View {
    @EnvironmentObject private var catalog: Catalog
    @StateObject private var model = RecitersViewModel()
    @State private var query = ""
    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @Environment(\.tilawaAccent) private var accent

    private var columns: [GridItem] {
        if horizontalSizeClass == .regular {
            return [GridItem(.adaptive(minimum: 170, maximum: 220), spacing: 14)]
        }
        return [GridItem(.flexible(), spacing: 12), GridItem(.flexible(), spacing: 12)]
    }

    var body: some View {
        Group {
            if catalog.isLoaded && catalog.reciters.isEmpty {
                StateMessage(symbol: "person.2", title: "No reciters available")
            } else if catalog.isLoaded {
                let matches = model.reciters(in: catalog, query: query)
                ScrollView {
                    VStack(alignment: .leading, spacing: 12) {
                        summaryBar(matchCount: matches.count)

                        if matches.isEmpty {
                            StateMessage(
                                symbol: "magnifyingglass",
                                title: "No reciters match",
                                message: noMatchDescription,
                                actionTitle: "Clear Filters",
                                action: clearAll
                            )
                            .frame(minHeight: 320)
                        } else {
                            LazyVGrid(columns: columns, spacing: 12) {
                                ForEach(matches, id: \.self) { reciter in
                                    ReciterCard(
                                        reciter: reciter,
                                        filteredEdition: model.isFiltering ? model.filteredEdition(of: reciter) : nil
                                    )
                                }
                            }
                        }
                    }
                    .padding(.horizontal, 16)
                    .padding(.top, 4)
                    .padding(.bottom, 28)
                }
                .background(Theme.background)
            } else if catalog.failure != nil {
                StateMessage(
                    symbol: "wifi.exclamationmark",
                    title: "Couldn’t reach the catalog",
                    message: "Check your connection and try again.",
                    actionTitle: "Try Again"
                ) {
                    Task { await catalog.load() }
                }
            } else {
                ScrollView {
                    RecitersSkeletonGrid(columns: columns)
                        .padding(.horizontal, 16)
                        .padding(.top, 12)
                }
                .background(Theme.background)
            }
        }
        .navigationTitle("Reciters")
        .searchable(
            text: $query,
            prompt: catalog.isLoaded
                ? String(localized: "Search \(catalog.reciters.count.localizedString) reciters").localizedDigits
                : String(localized: "Search reciters")
        )
        .toolbar {
            if catalog.isLoaded {
                ToolbarItem(placement: .topBarTrailing) {
                    filterMenu.tint(.primary)
                }
            }
        }
    }

    // MARK: - Filter summary & menu

    private func summaryBar(matchCount: Int) -> some View {
        HStack(spacing: 8) {
            Text(filterSummaryText)
                .font(.footnote)
                .foregroundStyle(Theme.labelSecondary)
                .lineLimit(1)

            if model.isFiltering || !query.isEmpty {
                Button("Clear", action: clearAll)
                    .font(.footnote.weight(.semibold))
                    .foregroundStyle(accent)
                    .frame(minHeight: 44)
                    .contentShape(Rectangle())
            }

            Spacer(minLength: 8)

            let countText = (model.isFiltering || !query.isEmpty)
                ? String(localized: "\(matchCount.localizedString) of \(catalog.reciters.count.localizedString)").localizedDigits
                : String(localized: "\(catalog.reciters.count) reciters").localizedDigits
            Text(countText)
                .font(.footnote.monospacedDigit())
                .foregroundStyle(Theme.labelSecondary)
                .lineLimit(1)
        }
        .padding(.horizontal, 4)
    }

    private var filterSummaryText: String {
        let allRiwayat = catalog.riwayahOptions + catalog.moreRiwayahOptions
        let riwayahLabel = model.riwayahId.flatMap { id in allRiwayat.first { $0.id == id }?.name }
            ?? String(localized: "All riwayāt")
        let allStyles = catalog.styleOptions + catalog.moreStyleOptions
        let styleLabel = model.style.flatMap { s in allStyles.first { $0.style == s }?.name }
            ?? String(localized: "All recordings")
        var parts = [riwayahLabel, styleLabel]
        if model.syncOnly { parts.append(String(localized: "Verse Sync")) }
        return parts.joined(separator: " · ")
    }

    private var noMatchDescription: LocalizedStringKey {
        let active = !query.isEmpty ? query : filterSummaryText
        return "Nothing matches “\(active)”. Try another name or clear the filters."
    }

    private var filterMenu: some View {
        Menu {
            Section("Riwayah") {
                filterOption("All riwayāt", selected: model.riwayahId == nil) {
                    model.riwayahId = nil
                }
                ForEach(catalog.riwayahOptions, id: \.id) { option in
                    filterOption(option.name, selected: model.riwayahId == option.id) {
                        model.riwayahId = option.id
                    }
                }
                if !catalog.moreRiwayahOptions.isEmpty {
                    Menu("More Riwayāt") {
                        ForEach(catalog.moreRiwayahOptions, id: \.id) { option in
                            filterOption(option.name, selected: model.riwayahId == option.id) {
                                model.riwayahId = option.id
                            }
                        }
                    }
                }
            }

            Section("Recording") {
                filterOption("All recordings", selected: model.style == nil) {
                    model.style = nil
                }
                ForEach(catalog.styleOptions, id: \.style) { option in
                    filterOption(option.name, selected: model.style == option.style) {
                        model.style = option.style
                    }
                }
                if !catalog.moreStyleOptions.isEmpty {
                    Menu("More Styles") {
                        ForEach(catalog.moreStyleOptions, id: \.style) { option in
                            filterOption(option.name, selected: model.style == option.style) {
                                model.style = option.style
                            }
                        }
                    }
                }
            }

            Section {
                Button {
                    model.syncOnly.toggle()
                } label: {
                    if model.syncOnly {
                        Label("Verse Sync only", systemImage: "checkmark")
                    } else {
                        Label("Verse Sync only", systemImage: "waveform")
                    }
                }
            }

            if model.isFiltering {
                Divider()
                Button("Clear Filters", role: .destructive) {
                    clearAll()
                }
            }
        } label: {
            Image(systemName: model.isFiltering ? "line.3.horizontal.decrease.circle.fill" : "line.3.horizontal.decrease")
                .foregroundStyle(.primary)
        }
        .accessibilityIdentifier("reciters_filter_button")
        .accessibilityLabel("Filter")
    }

    private func filterOption(_ title: String, selected: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            if selected {
                Label(title, systemImage: "checkmark")
            } else {
                Text(title)
            }
        }
    }

    private func filterOption(_ title: LocalizedStringKey, selected: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            if selected {
                Label(title, systemImage: "checkmark")
            } else {
                Text(title)
            }
        }
    }

    private func clearAll() {
        model.clearFilters()
        query = ""
    }
}

/// Shared reciter grid card used by both `RecitersView` and first-launch `HomeView`.
struct ReciterCard: View {
    let reciter: Reciter
    var filteredEdition: RecitationEdition? = nil
    @State private var isDownloading = false

    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @Environment(\.playbackActions) private var playback
    @Environment(\.tilawaAccentChoice) private var accentChoice

    var body: some View {
        let isFav = userLibrary.isFavorite(reciter)
        let hasSync = filteredEdition?.hasTiming ?? catalog.hasSync(of: reciter)
        let open = {
            if let filteredEdition {
                navigator.openRecording(filteredEdition, of: reciter)
            } else {
                navigator.openReciter(reciter)
            }
        }

        Button(action: open) {
            VStack(alignment: .leading, spacing: 0) {
                ZStack(alignment: .topTrailing) {
                    ReciterTile(artworkName: reciter.artworkName, fontSize: 44, radius: 0)
                        .aspectRatio(4 / 3, contentMode: .fit)

                    if isFav {
                        Image(systemName: "star.fill")
                            .font(.caption)
                            .foregroundStyle(accentChoice.darkStageColor)
                            .frame(width: 26, height: 26)
                            .background(.black.opacity(0.42), in: Circle())
                            .padding(8)
                            .accessibilityHidden(true)
                    }
                }

                VStack(alignment: .leading, spacing: 4) {
                    Text(reciter.displayName)
                        .font(.subheadline.weight(.semibold))
                        .foregroundStyle(.primary)
                        .lineLimit(2, reservesSpace: true)
                        .multilineTextAlignment(.leading)

                    HStack(spacing: 6) {
                        Text(filteredEdition?.recordingName ?? catalog.styles(of: reciter))
                            .font(.caption)
                            .foregroundStyle(Theme.labelSecondary)
                            .lineLimit(1)
                        Spacer(minLength: 4)
                        if hasSync {
                            Tag(title: "Sync", symbol: "waveform")
                        }
                    }
                }
                .padding(.horizontal, 11)
                .padding(.vertical, 10)
            }
            .tilawaCard(radius: 20)
        }
        .buttonStyle(.plain)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("reciter_card_\(reciter.id)")
        .contextMenu {
            Button {
                open()
            } label: {
                Label("Go to Reciter", systemImage: "person")
            }

            if let target = filteredEdition ?? catalog.preferredEdition(of: reciter) {
                let queue = catalog.queue(target)
                if !queue.isEmpty {
                    Button {
                        playback.play(queue)
                    } label: {
                        Label("Play", systemImage: "play")
                    }
                    Button {
                        isDownloading = true
                    } label: {
                        Label("Download…", systemImage: "arrow.down.circle")
                    }
                }
            }

            Divider()

            Button {
                userLibrary.toggleFavorite(reciter)
            } label: {
                Label(
                    isFav ? "Remove from Favorites" : "Add to Favorites",
                    systemImage: isFav ? "star.slash" : "star"
                )
            }
        }
        .sheet(isPresented: $isDownloading) { ReciterDownloadSheet(reciter: reciter) }
    }
}
