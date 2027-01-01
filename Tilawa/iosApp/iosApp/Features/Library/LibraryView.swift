import Shared
import SwiftUI

/// Library root for compact iPhone tab: History, Favorites, and reorderable user collections.
struct LibraryView: View {
    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var history: ListeningHistory
    @EnvironmentObject private var downloads: Downloads
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccent) private var accent
    @Environment(\.tilawaAccentChoice) private var accentChoice

    @State private var isReordering = false
    @State private var deletingCollection: RecitationCollection?

    var body: some View {
        let favorites = userLibrary.favorites
        let favoritesCount = favorites.items.count + favorites.reciters.count
        let userCollections = Array(userLibrary.userCollections)

        List {
            if catalog.failure != nil {
                Section {
                    OfflineBanner()
                }
                .listRowInsets(EdgeInsets())
                .listRowBackground(Color.clear)
            }

            Section {
                NavigationLink(value: AppRouter.Route.history) {
                    libraryRowLabel(
                        title: "History",
                        count: history.sessions.count,
                        systemImage: "clock.fill",
                        badgeBackground: accent,
                        badgeForeground: accentChoice.onColor
                    )
                }

                NavigationLink(value: AppRouter.Route.collection(favorites.id)) {
                    libraryRowLabel(
                        title: "Favorites",
                        count: favoritesCount,
                        systemImage: "star.fill",
                        badgeBackground: accent,
                        badgeForeground: accentChoice.onColor
                    )
                }

                NavigationLink(value: AppRouter.Route.downloads) {
                    libraryRowLabel(
                        title: "Downloads",
                        count: downloads.saved.count,
                        systemImage: "arrow.down",
                        badgeBackground: accent,
                        badgeForeground: accentChoice.onColor
                    )
                }
            }

            Section("Collections") {
                ForEach(userCollections, id: \.id) { collection in
                    let label = libraryRowLabel(
                        verbatimTitle: collection.name,
                        count: collection.items.count,
                        systemImage: "rectangle.stack.fill",
                        badgeBackground: accent,
                        badgeForeground: accentChoice.onColor
                    )
                    Group {
                        if isReordering && userCollections.count > 1 {
                            HStack(spacing: 8) {
                                label
                                RowReorderHandle()
                            }
                            .padding(.leading, 20)
                            .padding(.trailing, 8)
                            .padding(.vertical, 9)
                            .listRowInsets(EdgeInsets())
                        } else {
                            NavigationLink(value: AppRouter.Route.collection(collection.id)) { label }
                        }
                    }
                    .swipeActions(edge: .trailing) {
                        Button(role: .destructive) {
                            deletingCollection = collection
                        } label: {
                            Label("Delete", systemImage: "trash")
                        }
                        .tint(.red)
                    }
                    .contentShape(.dragPreview, RoundedRectangle(cornerRadius: 24, style: .continuous))
                    .background(RowSectionBackdrop())
                    .contextMenu {
                        Button {
                            navigator.rename(collection)
                        } label: {
                            Label("Rename…", systemImage: "pencil")
                        }
                        Divider()
                        Button(role: .destructive) {
                            deletingCollection = collection
                        } label: {
                            Label("Delete…", systemImage: "trash")
                        }
                    }
                }
                .onMove { source, destination in
                    userLibrary.moveCollection(in: userCollections, fromOffsets: source, toOffset: destination)
                }

                Button {
                    navigator.newCollection()
                } label: {
                    HStack(spacing: 12) {
                        Image(systemName: "plus")
                            .font(.subheadline.weight(.semibold))
                            .foregroundStyle(accent)
                            .frame(width: 32, height: 32)
                            .background(Theme.segment, in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                        Text("New Collection")
                            .font(.body.weight(.medium))
                            .foregroundStyle(accent)
                    }
                }
            }
        }
        .listStyle(.insetGrouped)
        .scrollContentBackground(.hidden)
        .background(Theme.background)
        .navigationTitle("Library")
        .toolbar {
            ToolbarItem(placement: .topBarLeading) {
                Button {
                    navigator.openSettings()
                } label: {
                    Label("Settings", systemImage: "gearshape")
                }
                .tint(.primary)
                .accessibilityIdentifier("library_settings_button")
            }
            if userCollections.count > 1 {
                ToolbarItem(placement: .topBarTrailing) {
                    Button(isReordering ? "Done" : "Edit") { isReordering.toggle() }
                        .tint(.primary)
                }
            }
            ToolbarItem(placement: .topBarTrailing) {
                Button {
                    navigator.newCollection()
                } label: {
                    Image(systemName: "plus")
                }
                .tint(.primary)
                .accessibilityLabel("New Collection")
            }
        }
        .alert(
            "Delete “\(deletingCollection?.name ?? "")”?",
            isPresented: Binding(
                get: { deletingCollection != nil },
                set: { if !$0 { deletingCollection = nil } }
            ),
            presenting: deletingCollection
        ) { target in
            Button("Cancel", role: .cancel) { deletingCollection = nil }
            Button("Delete Collection", role: .destructive) {
                let id = target.id
                deletingCollection = nil
                userLibrary.delete(id)
                navigator.didDeleteCollection(id)
            }
        } message: { target in
            Text(String(localized: "Its \(target.items.count) recitations stay in History and Favorites. This can’t be undone.").localizedDigits)
        }
    }

    private func libraryRowLabel(
        title: LocalizedStringKey,
        count: Int,
        systemImage: String,
        badgeBackground: Color,
        badgeForeground: Color
    ) -> some View {
        rowContent(
            titleView: Text(title).font(.body),
            count: count,
            systemImage: systemImage,
            badgeBackground: badgeBackground,
            badgeForeground: badgeForeground
        )
    }

    private func libraryRowLabel(
        verbatimTitle: String,
        count: Int,
        systemImage: String,
        badgeBackground: Color,
        badgeForeground: Color
    ) -> some View {
        rowContent(
            titleView: Text(verbatim: verbatimTitle).font(.body),
            count: count,
            systemImage: systemImage,
            badgeBackground: badgeBackground,
            badgeForeground: badgeForeground
        )
    }

    private func rowContent<TitleView: View>(
        titleView: TitleView,
        count: Int,
        systemImage: String,
        badgeBackground: Color,
        badgeForeground: Color
    ) -> some View {
        HStack(spacing: 12) {
            Image(systemName: systemImage)
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(badgeForeground)
                .frame(width: 32, height: 32)
                .background(badgeBackground, in: RoundedRectangle(cornerRadius: 8, style: .continuous))
            titleView
            Spacer(minLength: 8)
            Text(count.localizedString)
                .font(.subheadline.monospacedDigit())
                .foregroundStyle(Theme.labelSecondary)
        }
    }
}
