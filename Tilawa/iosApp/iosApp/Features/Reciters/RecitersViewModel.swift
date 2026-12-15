import Combine
import Shared

/// What the Reciters screen reads from the catalog: `Catalog` in the app, or a fake in tests.
@MainActor
protocol ReciterCatalog {
    var isLoaded: Bool { get }
    var reciters: [Reciter] { get }
    func searchKey(for query: String) -> String
    func matches(_ reciter: Reciter, queryKey: String) -> Bool
    func matchingEditions(riwayahId: Int32?, style: String?, syncOnly: Bool) -> [CatalogKey: RecitationEdition]
}

extension Catalog: ReciterCatalog {}

/// Combined search and filter state for the Reciters screen.
/// Filters combine: the core resolves every reciter's matching edition in one batch per filter change.
@MainActor
final class RecitersViewModel: ObservableObject {
    @Published var riwayahId: Int32?
    @Published var style: String?
    @Published var syncOnly = false

    private struct Filters: Equatable {
        let catalogLoaded: Bool
        let riwayahId: Int32?
        let style: String?
        let syncOnly: Bool
    }

    private struct Inputs: Equatable {
        let filters: Filters
        let reciterCount: Int
        let query: String
    }

    private var filtered: (filters: Filters, editions: [CatalogKey: RecitationEdition])?
    private var shown: (inputs: Inputs, reciters: [Reciter])?

    var isFiltering: Bool { riwayahId != nil || style != nil || syncOnly }

    func reciters(in catalog: some ReciterCatalog, query: String, isActive: Bool = true) -> [Reciter] {
        if let shown, !isActive { return shown.reciters }
        let filters = Filters(catalogLoaded: catalog.isLoaded, riwayahId: riwayahId, style: style, syncOnly: syncOnly)
        let inputs = Inputs(filters: filters, reciterCount: catalog.reciters.count, query: query)
        if let shown, shown.inputs == inputs { return shown.reciters }

        if filtered?.filters != filters {
            let editions = isFiltering ? catalog.matchingEditions(riwayahId: riwayahId, style: style, syncOnly: syncOnly) : [:]
            filtered = (filters, editions)
        }
        let editions = filtered?.editions ?? [:]
        let queryKey = catalog.searchKey(for: query)
        let reciters = catalog.reciters.filter { reciter in
            catalog.matches(reciter, queryKey: queryKey) &&
                (!isFiltering || editions[CatalogKey(provider: reciter.provider, id: reciter.id)] != nil)
        }
        shown = (inputs, reciters)
        return reciters
    }

    func filteredEdition(of reciter: Reciter) -> RecitationEdition? {
        filtered?.editions[CatalogKey(provider: reciter.provider, id: reciter.id)]
    }

    func clearFilters() {
        riwayahId = nil
        style = nil
        syncOnly = false
    }
}
