import Shared
import SwiftUI

/// Shared column widths for surah lists across the app.
enum SurahColumns {
    static let spacing: CGFloat = 10
    static let dragHandle: CGFloat = 14
    static let play: CGFloat = 34
    static let riwayah: CGFloat = 72
    static let recording: CGFloat = 92
    static let ayat: CGFloat = 60
    static let time: CGFloat = 50
    static let added: CGFloat = 72
}

/// Shared surah row used across reciter surahs, Favorites, collections, History
/// and the playback queue. A click selects the row and a double-click plays it;
/// hovering reveals play/pause over the surah number, and the trailing control
/// and context menu act on it directly.
struct SurahRow<Subtitle: View, Detail: View, Trailing: View, Control: View, Actions: View>: View {
    let recording: SurahRecording
    let chapter: Chapter?
    let isCurrent: Bool
    var isSelected = false
    var isDimmed = false
    var isAvailable = true
    /// A reorderable list's grip, which says the rows can be dragged.
    var showsDragHandle = false
    /// Reserves the grip's width without drawing it, to align with reorderable rows below.
    var reservesDragHandle = false
    var showsFavorite = true
    /// Outside its own edition, the surah name links to that recording.
    var linksToRecording = false
    var showsAyat = true
    var showsTime = true
    var showsDownload = true
    /// The audio file the row's length is read from.
    var audio: URL? = nil
    var titleWeight: Font.Weight = .medium
    /// Caps the surah column, which then takes its room before the flexible
    /// columns after it, so the surah name is the last to truncate.
    var titleWidth: CGFloat? = nil
    var spacing: CGFloat = SurahColumns.spacing
    var horizontalPadding: CGFloat = 12
    var height: CGFloat = 44
    var cornerRadius: CGFloat = 0
    var primaryActionLabel: LocalizedStringKey = "Play"
    let select: () -> Void
    let play: () -> Void
    @ViewBuilder let subtitle: Subtitle
    @ViewBuilder let detail: Detail
    @ViewBuilder let trailing: Trailing
    @ViewBuilder let control: Control
    @ViewBuilder let actions: () -> Actions

    @Environment(\.playbackActions) private var playback
    @Environment(\.tilawaAccent) private var accent
    @State private var isHovered = false
    @GestureState private var isPressed = false

    var body: some View {
        let title = chapter?.displayName ?? String(localized: "Surah \(recording.chapterId)")
        let spoken = chapter?.spokenName ?? title
        // A list of several recordings can hold one surah twice.
        let subject = linksToRecording && recording.importId == nil ? "\(title), \(recording.spokenRecording)" : title
        HStack(spacing: spacing) {
            // Grip, favorite, surah number / hover play-pause, then the columns.
            if showsDragHandle {
                DragHandle()
            } else if reservesDragHandle {
                Color.clear.frame(width: SurahColumns.dragHandle, height: 1)
            }
            if showsFavorite {
                FavoriteButton(recording: recording, name: title)
            }
            RowPlayButton(
                player: playback.player,
                isCurrent: isCurrent,
                isDimmed: isDimmed,
                name: title,
                number: recording.chapterId
            ) {
                select()
                isCurrent ? playback.togglePlay() : play()
            }
            .disabled(!isAvailable)
            // Only what can't be used dims. The reason it can't, and the menu that can help, stay readable.
            .opacity(isAvailable ? 1 : 0.5)
            titleColumn(title)
            detail
            if showsAyat, let chapter {
                // An import has no āyāt to count; its slot stays, so the columns line up.
                (chapter.versesCount > 0 ? Text("\(chapter.versesCount) āyāt") : Text(verbatim: ""))
                    .font(.system(size: 11.5).monospacedDigit())
                    .foregroundStyle(Theme.labelSecondary)
                    .lineLimit(1)
                    .frame(width: SurahColumns.ayat, alignment: .trailing)
            }
            if showsTime {
                SurahLength(recording: recording, url: audio, color: isDimmed ? Theme.labelTertiary : Theme.labelSecondary)
                    .frame(width: SurahColumns.time, alignment: .trailing)
            }
            trailing
            if showsDownload { DownloadBadge(recording: recording, name: subject) }
            control
        }
        .padding(.horizontal, horizontalPadding)
        .frame(height: height)
        .environment(\.isRowHovered, isHovered)
        .background(rowBackground, in: RoundedRectangle(cornerRadius: cornerRadius))
        .surahRowClicks(select: select, play: isAvailable ? play : nil)
        // Observe the hold without taking ownership of double-clicks or drag reordering.
        .simultaneousGesture(
            LongPressGesture(minimumDuration: .infinity, maximumDistance: 4)
                .updating($isPressed) { pressing, state, _ in state = pressing }
        )
        .trackHover($isHovered)
        .contextMenu { actions() }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(isDimmed ? String(localized: "\(spoken), listened") : spoken)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityAction(named: primaryActionLabel) {
            guard isAvailable else { return }
            select()
            play()
        }
    }

    @ViewBuilder
    private func titleColumn(_ title: String) -> some View {
        let content = VStack(alignment: .leading, spacing: 2) {
            SurahTitle(
                title: title,
                arabic: chapter?.secondaryName,
                recording: linksToRecording ? recording : nil,
                secondaryColor: isDimmed ? Theme.labelTertiary : Theme.labelSecondary
            )
            .font(.system(size: 13, weight: titleWeight))
            .foregroundStyle(isCurrent ? accent : (isDimmed || !isAvailable ? Theme.labelSecondary : .primary))
            subtitle
        }
        if let titleWidth {
            content.frame(minWidth: 0, maxWidth: titleWidth, alignment: .leading).layoutPriority(1)
        } else {
            content.frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
        }
    }

    private var rowBackground: Color {
        let emphasis = isPressed ? 0.1 : isHovered ? 0.04 : 0
        if isSelected { return accent.opacity(0.2 + emphasis) }
        if isCurrent { return accent.opacity(0.10 + emphasis) }
        if isPressed { return .primary.opacity(0.13) }
        return isHovered ? Theme.segment : .clear
    }
}

extension SurahRow where Subtitle == EmptyView, Control == RowMenu<Actions> {
    init(
        recording: SurahRecording,
        showsDragHandle: Bool = false,
        linksToRecording: Bool = false,
        chapter: Chapter,
        isCurrent: Bool,
        isSelected: Bool = false,
        isAvailable: Bool = true,
        audio: URL? = nil,
        titleWidth: CGFloat? = nil,
        select: @escaping () -> Void,
        play: @escaping () -> Void,
        @ViewBuilder detail: () -> Detail,
        @ViewBuilder trailing: () -> Trailing,
        @ViewBuilder actions: @escaping () -> Actions
    ) {
        self.init(
            recording: recording,
            chapter: chapter,
            isCurrent: isCurrent,
            isSelected: isSelected,
            isAvailable: isAvailable,
            showsDragHandle: showsDragHandle,
            linksToRecording: linksToRecording,
            audio: audio,
            titleWidth: titleWidth,
            select: select,
            play: play,
            subtitle: { EmptyView() },
            detail: detail,
            trailing: trailing,
            control: { RowMenu(label: "More actions for \(chapter.displayName)", actions: actions) },
            actions: actions
        )
    }
}

extension SurahRow where Subtitle == EmptyView, Detail == EmptyView, Trailing == EmptyView, Control == RowMenu<Actions> {
    init(
        recording: SurahRecording,
        showsDragHandle: Bool = false,
        linksToRecording: Bool = false,
        chapter: Chapter,
        isCurrent: Bool,
        isSelected: Bool = false,
        isAvailable: Bool = true,
        audio: URL? = nil,
        select: @escaping () -> Void,
        play: @escaping () -> Void,
        @ViewBuilder actions: @escaping () -> Actions
    ) {
        self.init(
            recording: recording,
            showsDragHandle: showsDragHandle,
            linksToRecording: linksToRecording,
            chapter: chapter,
            isCurrent: isCurrent,
            isSelected: isSelected,
            isAvailable: isAvailable,
            audio: audio,
            select: select,
            play: play,
            detail: { EmptyView() },
            trailing: { EmptyView() },
            actions: actions
        )
    }
}

/// A surah's length, shown once its audio file has been read.
struct SurahLength: View {
    let recording: SurahRecording
    let url: URL?
    var color: Color = Theme.labelSecondary
    @Environment(\.surahLengths) private var lengths
    @EnvironmentObject private var downloads: Downloads
    @State private var seconds: Double?

    var body: some View {
        // A saved surah is read from its file, with no connection.
        let key = TrackKey(recording), url = downloads.isSaved(key) ? downloads.savedFile(key) : url
        Text(seconds?.clockTime ?? "")
            .font(.system(size: 11.5).monospacedDigit())
            .foregroundStyle(color)
            .task(id: url) {
                guard let url else { return }
                seconds = await lengths?.seconds(for: url)
            }
    }
}

/// Shows the surah number at rest and reveals the play/pause control on row
/// hover. Only the current row watches the player, whose position ticks five
/// times a second.
struct RowPlayButton: View {
    let player: PlaybackController?
    let isCurrent: Bool
    var isDimmed = false
    let name: String
    let number: Int32
    let action: () -> Void

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.isRowHovered) private var isRowHovered
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        if isCurrent, let player {
            Watching(player) { button(canPause: $0.isActive) }
        } else {
            button(canPause: false)
        }
    }

    private func button(canPause: Bool) -> some View {
        Button(action: action) {
            Group {
                if isRowHovered && isEnabled {
                    Image(systemName: canPause ? "pause.fill" : "play.fill")
                        .font(.system(size: 10))
                        .foregroundStyle(isCurrent ? accent : .primary)
                } else {
                    Group {
                        if isCurrent {
                            PlayingBars()
                        } else if number > 0 {
                            Text(number.formatted())
                                .font(.system(size: 13, design: .serif).monospacedDigit())
                                .foregroundStyle(accent)
                                .lineLimit(1)
                        } else {
                            // An imported recording has no surah number.
                            Image(systemName: "waveform").font(.system(size: 12)).foregroundStyle(accent)
                        }
                    }
                    .frame(width: SurahColumns.play, height: SurahColumns.play)
                    .background(accent.opacity(0.09), in: RoundedRectangle(cornerRadius: 8))
                    .overlay { RoundedRectangle(cornerRadius: 8).strokeBorder(accent.opacity(0.2)) }
                    .opacity(isDimmed ? 0.65 : 1)
                }
            }
            .frame(width: SurahColumns.play, height: SurahColumns.play)
            .contentShape(Rectangle())
        }
        .buttonStyle(PressFeedback(.icon))
        .help(canPause ? "Pause" : "Play")
        .accessibilityLabel(canPause ? "Pause \(name)" : "Play \(name)")
    }
}

extension View {
    func surahRowClicks(select: @escaping () -> Void, play: (() -> Void)?) -> some View {
        contentShape(Rectangle())
            .onTapGesture(count: 2) {
                select()
                play?()
            }
            .simultaneousGesture(TapGesture().onEnded(select))
    }
}

extension View {
    /// The hairline under a row in a list card. The list draws it, not the
    /// row, so a dragged row leaves it behind; the last row has none.
    func rowDivider(_ isShown: Bool) -> some View {
        overlay(alignment: .bottom) {
            if isShown { Theme.hairline.frame(height: 0.5) }
        }
    }
}
