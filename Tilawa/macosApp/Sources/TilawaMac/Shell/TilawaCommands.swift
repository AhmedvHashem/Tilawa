import AppKit
import Shared
import SwiftUI

/// The menu bar's commands. They observe the router and player themselves, so
/// a change re-evaluates only the menus.
struct TilawaCommands: Commands {
    @ObservedObject var router: AppRouter
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject var player: PlaybackController
    @ObservedObject var updater: AppUpdater
    @ObservedObject var imports: Imports

    var body: some Commands {
        if updater.isAvailable {
            CommandGroup(after: .appInfo) {
                Button("Check for Updates…", action: updater.checkForUpdates)
                    .disabled(!updater.canCheckForUpdates)
            }
        }
        CommandGroup(replacing: .newItem) {
            Button("New Collection…") { router.newCollection() }
                .keyboardShortcut("n", modifiers: .command)
            Button("Import from YouTube…") { imports.isAsking = true }
                .keyboardShortcut("i", modifiers: [.command, .shift])
                .disabled(imports.job?.isRunning == true)
        }
        CommandGroup(after: .textEditing) {
            Button("Find…") { focusToolbarSearch() }
                .keyboardShortcut("f", modifiers: .command)
        }
        CommandMenu("Playback") {
            Button(player.isActive ? "Pause" : "Play", action: nowPlaying.togglePlay)
                .disabled(!nowPlaying.canPlay)
            Button("Previous Surah", action: nowPlaying.previousSurah)
                .keyboardShortcut(.leftArrow, modifiers: [.command])
                .disabled(nowPlaying.current == nil)
            Button("Next Surah", action: nowPlaying.nextSurah)
                .keyboardShortcut(.rightArrow, modifiers: [.command])
                .disabled(nowPlaying.upcoming.isEmpty)
            Button("Previous Ayah", action: nowPlaying.previousAyah)
                .keyboardShortcut(.leftArrow, modifiers: [.command, .option])
                .disabled(!nowPlaying.hasTiming)
            Button("Next Ayah", action: nowPlaying.nextAyah)
                .keyboardShortcut(.rightArrow, modifiers: [.command, .option])
                .disabled(!nowPlaying.hasTiming)
            Button(router.showsQueue ? "Hide Queue" : "Show Queue") { router.showsQueue.toggle() }
            Button(router.showsReader ? "Hide Reader" : "Show Reader") { router.showsReader.toggle() }
                .disabled(nowPlaying.reader == nil && !router.showsReader)
            Divider()
            // An import has no reciter page or recording to go to.
            let listed = nowPlaying.current.flatMap { $0.imported == nil ? $0 : nil }
            Button("Go to Reciter") {
                if let item = listed { router.open(.reciter(item.reciter)) }
            }
            .disabled(listed == nil)
            Button("Go to Recording") {
                if let item = listed { router.openRecording(item.edition, of: item.reciter, chapterId: item.chapter.id) }
            }
            .disabled(listed == nil)
        }
    }
}

/// Focuses the visible toolbar search field in the key window on ⌘F.
@MainActor
private func focusToolbarSearch() {
    guard let window = NSApp.keyWindow, let root = window.contentView?.superview else { return }
    func findSearchField(in view: NSView) -> NSSearchField? {
        if let field = view as? NSSearchField, !field.isHiddenOrHasHiddenAncestor { return field }
        for subview in view.subviews {
            if let field = findSearchField(in: subview) { return field }
        }
        return nil
    }
    if let field = findSearchField(in: root) { window.makeFirstResponder(field) }
}
