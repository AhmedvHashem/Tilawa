import Shared
import SwiftUI

/// The whole catalog, with search and filters. Featured reciters live on Home.
struct RecitersView: View {
    let isActive: Bool
    let query: String
    let clearQuery: () -> Void

    @EnvironmentObject private var catalog: Catalog
    @StateObject private var model = RecitersViewModel()

    var body: some View {
        CatalogGate {
            ScrollView {
                VStack(alignment: .leading, spacing: 0) {
                    let matches = model.reciters(in: catalog, query: query, isActive: isActive)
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
                        ReciterGrid(reciters: matches, filteredEdition: model.isFiltering ? model.filteredEdition(of:) : nil)
                    }
                }
                .padding(.horizontal, 32)
                .padding(.top, 26)
                .padding(.bottom, 32)
            }
            .pauseHoverDuringMotion()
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
            selection: $model.riwayahId
        )
    }

    @ViewBuilder
    private var otherFilters: some View {
        FilterChips(
            title: "Recitation style",
            options: [(String?.none, String(localized: "All recordings"))] + catalog.styleOptions.map { (String?.some($0.style), $0.name) },
            more: catalog.moreStyleOptions.map { (String?.some($0.style), $0.name) },
            selection: $model.style
        )

        Divider().frame(height: 18)

        FilterToggle(title: "Verse Sync", symbol: "waveform", isOn: $model.syncOnly)
            .help("Reciters with ayah timing on at least one recording")

        Button("Clear", action: clear)
            .buttonStyle(PressFeedback(.link))
            .fixedSize()
            .disabled(!model.isFiltering)
    }

    private func clear() {
        model.clearFilters()
        clearQuery()
    }
}
