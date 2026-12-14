import SwiftUI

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
