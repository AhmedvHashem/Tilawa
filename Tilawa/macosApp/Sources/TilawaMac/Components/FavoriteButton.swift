import Shared
import SwiftUI

/// The star at the start of every surah row: filled when the recording is a
/// favorite, and a click adds or removes it.
struct FavoriteButton: View {
    let recording: SurahRecording
    let name: String
    var glyphSize: CGFloat = 11
    var width: CGFloat = 14

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        let isFavorite = userLibrary.isFavorite(recording)
        Button {
            withAnimation(reduceMotion ? nil : .snappy(duration: 0.25)) { userLibrary.toggleFavorite(recording) }
        } label: {
            Image(systemName: isFavorite ? "star.fill" : "star")
                .font(.system(size: glyphSize))
                .foregroundStyle(isFavorite ? accent : Theme.labelTertiary)
                .frame(width: width, height: 28)
                .contentShape(Rectangle())
        }
        .buttonStyle(PressFeedback(.favorite))
        .help(isFavorite ? "Remove from Favorites" : "Add to Favorites")
        .accessibilityLabel(isFavorite ? "Remove \(name) from Favorites" : "Add \(name) to Favorites")
    }
}

/// The star that keeps a reciter in Favorites, in a glass circle: filled in
/// the accent while the reciter is a favorite.
struct ReciterFavoriteButton: View {
    let reciter: Reciter
    var controlSize: ControlSize = .large

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        let isFavorite = userLibrary.isFavorite(reciter)
        let label: LocalizedStringKey = isFavorite ? "Remove from Favorites" : "Add to Favorites"

        let star = Image(systemName: isFavorite ? "star.fill" : "star")
            .font(.system(size: controlSize == .large ? 13 : 11, weight: .semibold))
            .foregroundStyle(isFavorite ? accent : .primary)
        let button = Button {
            withAnimation(reduceMotion ? nil : .snappy(duration: 0.25)) { userLibrary.toggleFavorite(reciter) }
        } label: {
            if #available(macOS 26, *) {
                star
            } else {
                let side: CGFloat = controlSize == .large ? 32 : 26
                star
                    .frame(width: side, height: side)
                    .background(Theme.card, in: Circle())
                    .overlay(Circle().strokeBorder(Theme.hairline, lineWidth: 0.5))
                    .contentShape(Circle())
            }
        }
        .help(label)
        .accessibilityLabel(label)
        .accessibilityValue(reciter.displayName)
        if #available(macOS 26, *) {
            button
                .buttonStyle(.glass)
                .buttonBorderShape(.circle)
                .controlSize(controlSize)
                .tint(nil)
        } else {
            button.buttonStyle(PressFeedback(.favorite))
        }
    }
}

/// A placeholder until downloads exist: a round icon button like the favorite star, always disabled.
struct DownloadButton: View {
    var body: some View {
        let icon = Image(systemName: "arrow.down.to.line").font(.system(size: 13, weight: .semibold))
        let button = Button {} label: {
            if #available(macOS 26, *) {
                icon
            } else {
                icon
                    .frame(width: 32, height: 32)
                    .background(Theme.card, in: Circle())
                    .overlay(Circle().strokeBorder(Theme.hairline, lineWidth: 0.5))
            }
        }
        .disabled(true)
        .help("Download")
        .accessibilityLabel("Download")
        if #available(macOS 26, *) {
            button
                .buttonStyle(.glass)
                .buttonBorderShape(.circle)
                .controlSize(.large)
                .tint(nil)
        } else {
            button.buttonStyle(PressFeedback(.secondary))
        }
    }
}
