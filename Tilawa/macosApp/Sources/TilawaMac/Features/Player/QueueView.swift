import SwiftUI

struct QueueView: View {
    var isPresented = true
    private static let rowHeight: CGFloat = 49
    private static let spacing: CGFloat = 4

    @EnvironmentObject private var nowPlaying: NowPlaying
    @Environment(\.tilawaAccent) private var accent
    @State private var dragging: QueueEntry.ID?
    @State private var selection: QueueEntry.ID?
    @StateObject private var lift = RowLift()
    @State private var viewportHeight: CGFloat = 0

    var body: some View {
        let playedEntries = Array(nowPlaying.played)
        let upcomingEntries = Array(nowPlaying.upcoming)

        // The scroll view is the panel's root so the whole list passes under the toolbar's glass.
        ScrollView {
            // Keep the pin in eager layout even when both lists extend far offscreen.
            VStack(alignment: .leading, spacing: Self.spacing) {
                playedSection(playedEntries)
                VStack(alignment: .leading, spacing: Self.spacing) {
                    nowPlayingSection(hasPlayed: !playedEntries.isEmpty)
                    upNextSection(upcomingEntries)
                }
                // Room under a short Up Next, so Now Playing still reaches the top.
                .frame(minHeight: max(0, viewportHeight - 12), alignment: .top)
            }
            .liftedRow(lift) {
                if let entry = upcomingEntries.first(where: { $0.id == dragging }) {
                    queueRow(entry, previous: nil, next: nil)
                }
            }
            .padding(.horizontal, 12)
            .padding(.bottom, 12)
        }
        .pauseHoverDuringMotion()
        .modifier(VisibleHeight(height: $viewportHeight))
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .onChange(of: dragging) { if let id = $0 { selection = id } }
    }

    @ViewBuilder
    private func playedSection(_ entries: [QueueEntry]) -> some View {
        if !entries.isEmpty {
            sectionTitle("Listened")
                .padding(.top, 8)
            LazyVStack(alignment: .leading, spacing: Self.spacing) {
                ForEach(entries) { entry in playedRow(entry) }
            }
            // The header needs an exact offset before the lazy stack measures any rows.
            .frame(height: CGFloat(entries.count) * (Self.rowHeight + Self.spacing) - Self.spacing)
        }
    }

    @ViewBuilder
    private func nowPlayingSection(hasPlayed: Bool) -> some View {
        sectionTitle("Listening Now")
            .padding(.top, hasPlayed ? 10 : 8)
            // Opening the panel and starting each surah put Now Playing at the top.
            .background(NowPlayingPin(key: isPresented ? nowPlaying.currentID : nil))

        if let current = nowPlaying.current {
            // The grip's and the menu's widths keep it in line with the rows below.
            track(current, isCurrent: true, select: { selection = nil }, play: nowPlaying.player.play) {
                Color.clear.frame(width: 26, height: 1)
            } actions: {
                RecordingActions(recording: current.recording, play: nowPlaying.player.play, showsQueueInsertion: false)
            }
        } else {
            Text("No surah selected")
                .font(.callout)
                .foregroundStyle(Theme.labelSecondary)
                .padding(.leading, 4)
        }
    }

    @ViewBuilder
    private func upNextSection(_ entries: [QueueEntry]) -> some View {
        HStack {
            sectionTitle("Up Next")
            Spacer()
            if !entries.isEmpty {
                Button("Clear", action: nowPlaying.clearUpcoming)
                    .buttonStyle(PressFeedback(.link))
                    .foregroundStyle(accent)
                    .help("Clear upcoming surahs")
                    .accessibilityLabel("Clear Upcoming Queue")
            }
        }
        .padding(.trailing, 4)
        .padding(.top, 10)

        if entries.isEmpty {
            Text(nowPlaying.current == nil ? "Play a surah or add one from its menu." : "No upcoming surahs")
                .font(.callout)
                .foregroundStyle(Theme.labelSecondary)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.horizontal, 4)
                .padding(.top, 6)
        } else {
            LazyVStack(alignment: .leading, spacing: Self.spacing) {
                ForEach(Array(entries.enumerated()), id: \.element.id) { index, entry in
                    queueRow(entry, previous: index > 0 ? entries[index - 1].id : nil,
                             next: index + 1 < entries.count ? entries[index + 1].id : nil)
                        .reorderable(entry.id, order: { nowPlaying.upcoming.map(\.id) },
                                     spacing: Self.spacing, dragging: $dragging, lift: lift, move: nowPlaying.moveQueued)
                }
            }
        }
    }

    private func sectionTitle(_ title: LocalizedStringKey) -> some View {
        Text(title)
            .font(.system(size: 12, weight: .semibold))
            .foregroundStyle(Theme.labelSecondary)
            .padding(.leading, 4)
            .accessibilityAddTraits(.isHeader)
    }

    private func playedRow(_ entry: QueueEntry) -> some View {
        let play = { nowPlaying.playPlayed(entry.id) }
        return track(entry.item, isCurrent: false, isSelected: selection == entry.id, isDimmed: true, showsDragHandle: false,
                     select: { selection = entry.id }, play: play) {
            RowMenu(label: "Queue actions for \(entry.item.chapter.displayName)", width: 26) {
                RecordingActions(recording: entry.item.recording, play: play, showsQueueInsertion: true)
            }
        } actions: {
            RecordingActions(recording: entry.item.recording, play: play, showsQueueInsertion: true)
        }
    }

    private func queueRow(_ entry: QueueEntry, previous: QueueEntry.ID?, next: QueueEntry.ID?) -> some View {
        let play = { nowPlaying.playQueued(entry.id) }
        return track(entry.item, isCurrent: false, isSelected: selection == entry.id, showsDragHandle: true,
                     select: { selection = entry.id }, play: play) {
            RowMenu(label: "Queue actions for \(entry.item.chapter.displayName)", width: 26) {
                actions(for: entry, previous: previous, next: next, play: play)
            }
        } actions: {
            actions(for: entry, previous: previous, next: next, play: play)
        }
    }

    /// The shared surah row, narrowed for the panel: no star or āyāt, and
    /// the byline under the name.
    private func track<Control: View, Actions: View>(
        _ item: QueueItem, isCurrent: Bool, isSelected: Bool = false, isDimmed: Bool = false, showsDragHandle: Bool = false,
        select: @escaping () -> Void, play: @escaping () -> Void,
        @ViewBuilder control: () -> Control, @ViewBuilder actions: @escaping () -> Actions
    ) -> some View {
        SurahRow(
            recording: item.recording,
            chapter: item.chapter,
            isCurrent: isCurrent,
            isSelected: isSelected,
            isDimmed: isDimmed,
            showsDragHandle: showsDragHandle,
            reservesDragHandle: !showsDragHandle,
            showsFavorite: false,
            linksToRecording: true,
            showsAyat: false,
            showsDownload: false,
            audio: item.audioURL,
            titleWeight: .semibold,
            spacing: 5,
            horizontalPadding: 7,
            height: Self.rowHeight,
            cornerRadius: 9,
            select: select,
            play: play,
            subtitle: {
                RecordingByline(recording: item.recording)
                    .font(.system(size: 11))
                    .foregroundStyle(isDimmed ? Theme.labelTertiary : Theme.labelSecondary)
            },
            detail: { EmptyView() },
            trailing: { EmptyView() },
            control: control,
            actions: actions
        )
    }

    private func actions(for entry: QueueEntry, previous: QueueEntry.ID?, next: QueueEntry.ID?,
                         play: @escaping () -> Void) -> some View {
        Group {
            RecordingActions(recording: entry.item.recording, play: play, showsQueueInsertion: false)
            Divider()
            Button("Move Up") {
                if let previous { nowPlaying.moveQueued(entry.id, to: previous) }
            }
            .disabled(previous == nil)
            Button("Move Down") {
                if let next { nowPlaying.moveQueued(entry.id, to: next) }
            }
            .disabled(next == nil)
            Button("Remove from Queue") { nowPlaying.removeQueued(entry.id) }
        }
    }
}

/// The height a scroll view shows its content in, between the toolbar and the player bar.
private struct VisibleHeight: ViewModifier {
    @Binding var height: CGFloat

    func body(content: Content) -> some View {
        if #available(macOS 15, *) {
            // The container leaves out the insets, which include the player bar's clearance the safe area misses.
            content.onScrollGeometryChange(for: CGFloat.self) { $0.containerSize.height } action: { _, visible in
                height = visible
            }
        } else {
            content.onGeometryChange(for: CGFloat.self) { $0.size.height - $0.safeAreaInsets.top } action: { height = $0 }
        }
    }
}

/// Scrolls the panel so the view it backs sits at the top whenever `key` changes to a value.
/// It moves the clip view in the same layout pass that moves the rows, where `ScrollViewProxy.scrollTo`
/// lands a frame later and the list would jump for that frame.
private struct NowPlayingPin: NSViewRepresentable {
    var key: QueueEntry.ID?

    func makeNSView(context: Context) -> PinView { PinView() }

    func updateNSView(_ view: PinView, context: Context) {
        guard view.key != key else { return }
        view.key = key
        if key != nil { view.pin() }
    }

    final class PinView: NSView {
        var key: QueueEntry.ID?
        /// Layout can take a few passes to settle, and the rows' moves stay pinned until then.
        private var pinnedUntil = Date.distantPast
        private var observers: [NSObjectProtocol] = []

        func pin() {
            pinnedUntil = Date() + 0.4
            align()
        }

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            observers.forEach(NotificationCenter.default.removeObserver)
            observers = []
            guard let scrollView = enclosingScrollView else { return }
            let center = NotificationCenter.default
            // SwiftUI moves the views that host this one rather than this view, so follow each up to the rows' document.
            var view: NSView? = superview
            while let ancestor = view, ancestor !== scrollView {
                ancestor.postsFrameChangedNotifications = true
                observers.append(center.addObserver(forName: NSView.frameDidChangeNotification, object: ancestor, queue: nil) { [weak self] _ in
                    MainActor.assumeIsolated { self?.align() }
                })
                view = ancestor.superview
            }
            observers.append(center.addObserver(forName: NSScrollView.willStartLiveScrollNotification, object: scrollView, queue: nil) { [weak self] _ in
                MainActor.assumeIsolated { self?.pinnedUntil = .distantPast }
            })
            align()
        }

        override func setFrameOrigin(_ newOrigin: NSPoint) {
            super.setFrameOrigin(newOrigin)
            align()
        }

        override func setFrameSize(_ newSize: NSSize) {
            super.setFrameSize(newSize)
            align()
        }

        private func align() {
            guard Date() < pinnedUntil, let scrollView = enclosingScrollView, let document = scrollView.documentView else { return }
            let clip = scrollView.contentView
            let rect = convert(bounds, to: document)
            let top = document.isFlipped ? rect.minY : document.bounds.height - rect.maxY
            let y = top - scrollView.contentInsets.top
            guard abs(clip.bounds.origin.y - y) > 0.5 else { return }
            clip.scroll(to: NSPoint(x: clip.bounds.origin.x, y: y))
            scrollView.reflectScrolledClipView(clip)
        }
    }
}
