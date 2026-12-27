import SwiftUI

/// Centered empty, no-results, or failure state matching `design/ios/Required-states.dc.html`.
struct StateMessage<Icon: View>: View {
    let icon: Icon
    let title: LocalizedStringKey
    var message: LocalizedStringKey? = nil
    var actionTitle: LocalizedStringKey? = nil
    var action: (() -> Void)? = nil

    var body: some View {
        VStack(spacing: 10) {
            icon
                .font(.title.weight(.light))
                .foregroundStyle(Theme.labelTertiary)
                .padding(.bottom, 2)
            Text(title)
                .font(.title3.weight(.bold))
                .multilineTextAlignment(.center)
            if let message {
                Text(message)
                    .font(.subheadline)
                    .foregroundStyle(Theme.labelSecondary)
                    .multilineTextAlignment(.center)
                    .frame(maxWidth: 300)
            }
            if let actionTitle, let action {
                PillButton(title: actionTitle, isPrimary: true, action: action)
                    .padding(.top, 8)
            }
        }
        .padding(.horizontal, 28)
        .padding(.vertical, 36)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

extension StateMessage where Icon == Image {
    init(
        symbol: String, title: LocalizedStringKey, message: LocalizedStringKey? = nil,
        actionTitle: LocalizedStringKey? = nil, action: (() -> Void)? = nil
    ) {
        self.init(icon: Image(systemName: symbol), title: title, message: message, actionTitle: actionTitle, action: action)
    }
}

/// The reader's mark: one line in focus between two faded ones, as the panel shows the ayah being recited.
struct ReaderIcon: View {
    var size: CGFloat = 26
    /// Grows with Dynamic Type, as the symbols beside it do.
    @ScaledMetric private var scale: CGFloat = 1

    var body: some View {
        let size = size * scale
        VStack(spacing: size * 0.14) {
            Capsule().frame(width: size * 0.41, height: size * 0.075).opacity(0.4)
            Capsule().frame(width: size * 0.77, height: size * 0.105)
            Capsule().frame(width: size * 0.41, height: size * 0.075).opacity(0.4)
        }
        .frame(width: size, height: size)
    }
}

/// Offline notice shown on Home and Library screens while saved History and Favorites remain usable.
struct OfflineBanner: View {
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        if catalog.failure != nil {
            HStack(spacing: 12) {
                Image(systemName: "wifi.slash")
                    .font(.headline.weight(.medium))
                    .foregroundStyle(Theme.labelSecondary)
                VStack(alignment: .leading, spacing: 2) {
                    Text("You’re offline")
                        .font(.subheadline.weight(.semibold))
                    Text("History, Favorites and collections still work.")
                        .font(.footnote)
                        .foregroundStyle(Theme.labelSecondary)
                }
                Spacer(minLength: 8)
                Button("Retry") {
                    Task { await catalog.load() }
                }
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(accent)
                .frame(minWidth: 44, minHeight: 44)
                .contentShape(Rectangle())
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 12)
            .background(Theme.segment, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
        }
    }
}

/// Placeholder cards displayed while the initial catalog loads.
struct RecitersSkeletonGrid: View {
    let columns: [GridItem]

    var body: some View {
        LazyVGrid(columns: columns, spacing: 14) {
            ForEach(0..<6, id: \.self) { _ in
                VStack(alignment: .leading, spacing: 0) {
                    Rectangle()
                        .fill(Theme.segment)
                        .aspectRatio(4 / 3, contentMode: .fit)
                    VStack(alignment: .leading, spacing: 7) {
                        RoundedRectangle(cornerRadius: 5)
                            .fill(Theme.segment)
                            .frame(width: 110, height: 11)
                        RoundedRectangle(cornerRadius: 4)
                            .fill(Theme.segment)
                            .frame(width: 68, height: 9)
                    }
                    .padding(.horizontal, 12)
                    .padding(.vertical, 11)
                }
                .tilawaCard(radius: 20)
            }
        }
        .accessibilityLabel("Loading reciters")
    }
}
