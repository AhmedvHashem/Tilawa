import AVFoundation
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
            titleColumn(title)
            detail
            if showsAyat, let chapter {
                Text("\(chapter.versesCount) āyāt")
                    .font(.system(size: 11.5).monospacedDigit())
                    .foregroundStyle(Theme.labelSecondary)
                    .lineLimit(1)
                    .frame(width: SurahColumns.ayat, alignment: .trailing)
            }
            if showsTime {
                SurahLength(url: audio, color: isDimmed ? Theme.labelTertiary : Theme.labelSecondary)
                    .frame(width: SurahColumns.time, alignment: .trailing)
            }
            trailing
            control
        }
        .padding(.horizontal, horizontalPadding)
        .frame(height: height)
        .environment(\.isRowHovered, isHovered)
        .background(rowBackground, in: RoundedRectangle(cornerRadius: cornerRadius))
        .opacity(isAvailable ? 1 : 0.5)
        .surahRowClicks(select: select, play: isAvailable ? play : nil)
        // Observe the hold without taking ownership of double-clicks or drag reordering.
        .simultaneousGesture(
            LongPressGesture(minimumDuration: .infinity, maximumDistance: 4)
                .updating($isPressed) { pressing, state, _ in state = pressing }
        )
        .onHover { isHovered = $0 }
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
            .foregroundStyle(isCurrent ? accent : (isDimmed ? Theme.labelSecondary : .primary))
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
    let url: URL?
    var color: Color = Theme.labelSecondary
    @State private var seconds: Double?

    var body: some View {
        Text(seconds?.clockTime ?? "")
            .font(.system(size: 11.5).monospacedDigit())
            .foregroundStyle(color)
            .task(id: url) {
                guard let url else { return }
                seconds = await SurahLengths.shared.seconds(for: url)
            }
    }
}

/// Surah lengths read from the audio files, since the provider lists none.
/// AVFoundation's reading is the same length the player bar shows. It matched
/// a full frame count on constant-bitrate files; a file that changes bitrate
/// part-way can be off by a few seconds.
actor SurahLengths {
    static let shared = SurahLengths()
    private struct InFlightLoad {
        let id: UUID
        let asset: AVURLAsset
        let task: Task<Double?, Never>
        var waiters: Int
    }

    private let maxConcurrent = 3
    private var active = 0
    private var waiters: [(id: UUID, continuation: CheckedContinuation<Bool, Never>)] = []
    // ponytail: kept for the session only; persist it if re-reading on launch shows up.
    private var known: [URL: Double] = [:]
    private var inFlight: [URL: InFlightLoad] = [:]

    func seconds(for url: URL) async -> Double? {
        if let seconds = known[url] { return seconds }
        if inFlight[url] != nil {
            return await joinInFlight(url: url)
        }

        guard await acquireSlot() else { return nil }
        if Task.isCancelled {
            releaseSlot()
            return nil
        }
        if let seconds = known[url] {
            releaseSlot()
            return seconds
        }
        if inFlight[url] != nil {
            releaseSlot()
            return await joinInFlight(url: url)
        }

        let loadID = UUID()
        let asset = AVURLAsset(url: url)
        let task = Task<Double?, Never> {
            guard !Task.isCancelled,
                  let time = try? await asset.load(.duration),
                  time.isNumeric else { return nil }
            return time.seconds
        }
        inFlight[url] = InFlightLoad(id: loadID, asset: asset, task: task, waiters: 1)

        let result = await withTaskCancellationHandler {
            await task.value
        } onCancel: {
            Task { await self.cancelCaller(url: url, loadID: loadID) }
        }
        finishLoad(url: url, loadID: loadID, result: result)
        return result
    }

    private func joinInFlight(url: URL) async -> Double? {
        guard var existing = inFlight[url] else { return known[url] }
        let loadID = existing.id
        let task = existing.task
        existing.waiters += 1
        inFlight[url] = existing
        return await withTaskCancellationHandler {
            await task.value
        } onCancel: {
            Task { await self.cancelCaller(url: url, loadID: loadID) }
        }
    }

    private func cancelCaller(url: URL, loadID: UUID) {
        guard var load = inFlight[url], load.id == loadID else { return }
        load.waiters -= 1
        if load.waiters <= 0 {
            inFlight[url] = nil
            load.task.cancel()
            load.asset.cancelLoading()
            releaseSlot()
        } else {
            inFlight[url] = load
        }
    }

    private func finishLoad(url: URL, loadID: UUID, result: Double?) {
        if inFlight[url]?.id == loadID {
            inFlight[url] = nil
            releaseSlot()
        }
        if let result { known[url] = result }
    }

    private func acquireSlot() async -> Bool {
        if Task.isCancelled { return false }
        if active < maxConcurrent {
            active += 1
            return true
        }
        let id = UUID()
        return await withTaskCancellationHandler {
            await self.enqueueWaiter(id)
        } onCancel: {
            Task { await self.cancelWaiter(id) }
        }
    }

    private func enqueueWaiter(_ id: UUID) async -> Bool {
        await withCheckedContinuation { continuation in
            if Task.isCancelled {
                continuation.resume(returning: false)
            } else if active < maxConcurrent {
                active += 1
                continuation.resume(returning: true)
            } else {
                waiters.append((id, continuation))
            }
        }
    }

    private func cancelWaiter(_ id: UUID) {
        guard let index = waiters.firstIndex(where: { $0.id == id }) else { return }
        let waiter = waiters.remove(at: index)
        waiter.continuation.resume(returning: false)
    }

    private func releaseSlot() {
        if !waiters.isEmpty {
            let next = waiters.removeFirst()
            next.continuation.resume(returning: true)
        } else {
            active = max(0, active - 1)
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
                        } else {
                            Text(number.formatted())
                                .font(.system(size: 13, design: .serif).monospacedDigit())
                                .foregroundStyle(accent)
                                .lineLimit(1)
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

/// Re-renders its content as `object` changes, keeping those updates out of
/// the views around it.
struct Watching<Object: ObservableObject, Content: View>: View {
    @ObservedObject var object: Object
    let content: (Object) -> Content

    init(_ object: Object, @ViewBuilder content: @escaping (Object) -> Content) {
        self.object = object
        self.content = content
    }

    var body: some View { content(object) }
}

/// A name that opens its page when clicked and underlines on hover, like the
/// artist and album names in Music.
struct NameLink<Label: View>: View {
    let action: () -> Void
    @ViewBuilder let label: (Bool) -> Label

    @State private var isHovered = false

    var body: some View {
        Button(action: action) {
            label(isHovered)
        }
        .buttonStyle(PressFeedback(.link))
        .onHover { isHovered = $0 }
        .linkPointer()
        .accessibilityAddTraits(.isLink)
    }
}

extension NameLink where Label == Text {
    init(title: String, action: @escaping () -> Void) {
        self.init(action: action) { Text(title).underline($0) }
    }
}

struct SurahTitle: View {
    let title: String
    var arabic: String? = nil
    var recording: SurahRecording? = nil
    var arabicSize: CGFloat = 14
    var secondaryColor: Color = Theme.labelSecondary

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator

    var body: some View {
        Group {
            if let recording, let edition = catalog.edition(of: recording), let reciter = catalog.reciter(of: edition) {
                NameLink(action: { navigator.openRecording(edition, of: reciter, chapterId: recording.chapterId) }) {
                    NamePair(title: title, arabic: arabic, arabicSize: arabicSize, secondaryColor: secondaryColor, underlined: $0)
                }
                .accessibilityLabel(title)
                .accessibilityHint("Show this surah in its recording")
            } else {
                NamePair(title: title, arabic: arabic, arabicSize: arabicSize, secondaryColor: secondaryColor)
            }
        }
        .lineLimit(1)
    }
}

/// A name with its Arabic name after it. The Arabic name shows whole or not
/// at all, so a narrow column never leaves a stray letter of it.
/// A link draws one underline under both: each font draws its own at a
/// different depth (Amiri's sits lower), so the line is drawn here, 2pt under
/// the English baseline, across the English and Arabic names alike.
struct NamePair: View {
    let title: String
    var arabic: String? = nil
    var arabicSize: CGFloat = 14
    var secondaryColor: Color = Theme.labelSecondary
    var underlined = false

    @Environment(\.layoutDirection) private var layoutDirection

    var body: some View {
        Group {
            if let arabic {
                WholePairLayout(spacing: 8, isRTL: layoutDirection == .rightToLeft) {
                    Text(title)
                    Text(arabic)
                        .arabic(arabicSize)
                        .foregroundStyle(secondaryColor)
                        .fixedSize()
                        .frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity)
                        .clipShape(CollapseWhenZero())
                }
            } else {
                Text(title)
            }
        }
        .overlay(alignment: Alignment(horizontal: .leading, vertical: .firstTextBaseline)) {
            if underlined {
                Rectangle()
                    .fill(.foreground)
                    .frame(height: 1)
                    .alignmentGuide(.firstTextBaseline) { $0[.top] - 2 }
            }
        }
    }
}

private struct CollapseWhenZero: Shape {
    func path(in rect: CGRect) -> Path {
        rect.width <= 0 || rect.height <= 0 ? Path() : Path(rect.insetBy(dx: -8, dy: -24))
    }
}

private struct WholePairLayout: Layout {
    let spacing: CGFloat
    let isRTL: Bool

    struct Cache {
        var primaryIdeal: CGSize = .zero
        var secondaryIdeal: CGSize = .zero
        var primaryBaseline: CGFloat = 0
        var secondaryBaseline: CGFloat = 0
    }

    func makeCache(subviews: Subviews) -> Cache { Cache() }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout Cache) -> CGSize {
        guard subviews.count == 2 else { return subviews.first?.sizeThatFits(proposal) ?? .zero }
        let d0 = subviews[0].dimensions(in: .unspecified)
        let d1 = subviews[1].dimensions(in: .unspecified)
        cache.primaryIdeal = CGSize(width: d0.width, height: d0.height)
        cache.secondaryIdeal = CGSize(width: d1.width, height: d1.height)
        cache.primaryBaseline = d0[.firstTextBaseline]
        cache.secondaryBaseline = d1[.firstTextBaseline]

        let availableWidth = proposal.width ?? .infinity
        if cache.primaryIdeal.width + spacing + cache.secondaryIdeal.width <= availableWidth + 0.5 {
            let maxAbove = max(cache.primaryBaseline, cache.secondaryBaseline)
            let maxBelow = max(
                cache.primaryIdeal.height - cache.primaryBaseline,
                cache.secondaryIdeal.height - cache.secondaryBaseline
            )
            return CGSize(
                width: cache.primaryIdeal.width + spacing + cache.secondaryIdeal.width,
                height: maxAbove + maxBelow
            )
        }
        return subviews[0].sizeThatFits(proposal)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout Cache) {
        guard subviews.count == 2 else {
            subviews.first?.place(at: bounds.origin, proposal: proposal)
            return
        }
        if cache.primaryIdeal.width + spacing + cache.secondaryIdeal.width <= bounds.width + 0.5 {
            let maxAbove = max(cache.primaryBaseline, cache.secondaryBaseline)
            let y0 = bounds.minY + (maxAbove - cache.primaryBaseline)
            let y1 = bounds.minY + (maxAbove - cache.secondaryBaseline)
            if isRTL {
                let x0 = bounds.maxX - cache.primaryIdeal.width
                let x1 = x0 - spacing - cache.secondaryIdeal.width
                subviews[0].place(at: CGPoint(x: x0, y: y0), proposal: ProposedViewSize(cache.primaryIdeal))
                subviews[1].place(at: CGPoint(x: x1, y: y1), proposal: ProposedViewSize(cache.secondaryIdeal))
            } else {
                subviews[0].place(at: CGPoint(x: bounds.minX, y: y0), proposal: ProposedViewSize(cache.primaryIdeal))
                subviews[1].place(
                    at: CGPoint(x: bounds.minX + cache.primaryIdeal.width + spacing, y: y1),
                    proposal: ProposedViewSize(cache.secondaryIdeal)
                )
            }
        } else {
            subviews[0].place(
                at: bounds.origin,
                proposal: ProposedViewSize(width: bounds.width, height: bounds.height)
            )
            subviews[1].place(at: bounds.origin, proposal: .zero)
        }
    }

    func explicitAlignment(
        of guide: VerticalAlignment,
        in bounds: CGRect,
        proposal: ProposedViewSize,
        subviews: Subviews,
        cache: inout Cache
    ) -> CGFloat? {
        guard guide == .firstTextBaseline, let primary = subviews.first else { return nil }
        if subviews.count == 2,
           cache.primaryIdeal.width + spacing + cache.secondaryIdeal.width <= bounds.width + 0.5 {
            return bounds.minY + max(cache.primaryBaseline, cache.secondaryBaseline)
        }
        let d0 = primary.dimensions(in: ProposedViewSize(width: bounds.width, height: bounds.height))
        return bounds.minY + d0[.firstTextBaseline]
    }
}

/// The reciter's name, linked to their page.
struct ReciterName: View {
    let recording: SurahRecording

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator

    var body: some View {
        Group {
            if let reciter = catalog.reciter(of: recording) {
                NameLink(title: reciter.displayName) { navigator.open(.reciter(reciter)) }
            } else {
                Text(recording.displayReciterName)
            }
        }
        .lineLimit(1)
    }
}

/// The recording's name, linked to its tab on the reciter's page.
struct RecordingName: View {
    let recording: SurahRecording

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator

    var body: some View {
        Group {
            if let edition = catalog.edition(of: recording), let reciter = catalog.reciter(of: edition) {
                NameLink(title: edition.recordingName) { navigator.openRecording(edition, of: reciter) }
            } else {
                Text(recording.displayStyle)
            }
        }
        .lineLimit(1)
    }
}

/// "Reciter · Style", each linking to its page: the reciter, and the recording.
struct RecordingByline: View {
    let recording: SurahRecording
    var showsRiwayah = false

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator

    // Spacing, not spaces, around each dot: a space at the edge of a Text is
    // lost in right-to-left layout.
    var body: some View {
        HStack(spacing: 4) {
            if let reciter = catalog.reciter(of: recording) {
                NameLink(title: reciter.displayName) { navigator.open(.reciter(reciter)) }
            } else {
                Text(recording.displayReciterName)
            }
            Text(verbatim: "·")
            if let edition = catalog.edition(of: recording), let reciter = catalog.reciter(of: edition) {
                NameLink(title: edition.recordingName) { navigator.openRecording(edition, of: reciter) }
                    .layoutPriority(1)
            } else {
                Text(recording.displayStyle)
            }
            if showsRiwayah {
                Text(verbatim: "·")
                Text(catalog.riwayahShortName(of: recording))
            }
        }
        .lineLimit(1)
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

    /// The pointing-hand cursor over a link, where macOS offers it.
    @ViewBuilder
    func linkPointer() -> some View {
        if #available(macOS 15, *) { pointerStyle(.link) } else { self }
    }
}

/// The star at the start of every surah row: filled when the recording is a
/// favorite, and a click adds or removes it.
struct FavoriteButton: View {
    let recording: SurahRecording
    let name: String

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        let isFavorite = userLibrary.isFavorite(recording)
        Button {
            withAnimation(reduceMotion ? nil : .snappy(duration: 0.25)) { userLibrary.toggleFavorite(recording) }
        } label: {
            Image(systemName: isFavorite ? "star.fill" : "star")
                .font(.system(size: 11))
                .foregroundStyle(isFavorite ? accent : Theme.labelTertiary)
                .frame(width: 14, height: 28)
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

/// A row's ⋯ menu. The dots take the accent while the pointer is over the
/// row, which says so through `isRowHovered`.
struct RowMenu<Actions: View>: View {
    let label: LocalizedStringKey
    var width: CGFloat = 28
    @State private var isHovered = false
    @ViewBuilder let actions: () -> Actions

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.isRowHovered) private var isRowHovered

    var body: some View {
        // AppKit draws a borderless menu's label and repaints it only under
        // the pointer, so the dots are drawn over an invisible label instead.
        Menu { actions() } label: {
            Image(systemName: "ellipsis").opacity(0)
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
        .frame(width: width, height: 28)
        .background(Color.primary.opacity(isHovered ? 0.07 : 0), in: Capsule())
        .onHover { isHovered = $0 }
        .overlay {
            Image(systemName: "ellipsis")
                .foregroundStyle(isRowHovered ? accent : Theme.labelSecondary)
                .allowsHitTesting(false)
                .accessibilityHidden(true)
        }
        .help("More actions")
        .accessibilityLabel(label)
    }
}

extension EnvironmentValues {
    /// Whether the pointer is over the row around this view.
    @Entry var isRowHovered = false
}

extension View {
    /// Tracks the pointer over a row or card for its ⋯ menu, when the row
    /// keeps no hover state of its own.
    func tracksRowHover() -> some View { modifier(RowHoverTracking()) }
}

private struct RowHoverTracking: ViewModifier {
    @State private var isHovered = false

    func body(content: Content) -> some View {
        content
            .environment(\.isRowHovered, isHovered)
            .onHover { isHovered = $0 }
    }
}

/// The grip that says a row can be dragged to reorder it.
struct DragHandle: View {
    var body: some View {
        Image(systemName: "line.3.horizontal")
            .font(.system(size: 10))
            .foregroundStyle(Theme.labelTertiary)
            .frame(width: 14)
            .accessibilityHidden(true)
    }
}

/// Drag-to-reorder drawn in the window. A system drag shows the row as a
/// translucent image, so the row is lifted here instead: it follows the pointer
/// opaque, its slot shows where it will land, and rows make way as it passes.
/// The order is saved as it changes.
@MainActor
final class RowLift: ObservableObject {
    nonisolated static let space = "reorderable rows"

    /// The lifted row's top edge in the list. Only the lifted copy watches it.
    @Published fileprivate(set) var top: CGFloat = 0
    /// The lifted row's slot when the drag began; nil when no row is lifted.
    @Published fileprivate(set) var frame: CGRect?
    fileprivate var grab: CGFloat = 0
    fileprivate var origin: CGFloat = 0
}

extension View {
    /// A row that can be lifted and dragged to a new place in `order`. The
    /// gesture keeps the closures it started with, so `order` and `move` must
    /// read the current order, not a copy taken when the list was drawn.
    func reorderable<ID: Hashable>(
        _ id: ID,
        order: @escaping () -> [ID],
        spacing: CGFloat = 0,
        isEnabled: Bool = true,
        dragging: Binding<ID?>,
        lift: RowLift,
        move: @escaping (_ id: ID, _ to: ID) -> Void
    ) -> some View {
        modifier(Reorderable(id: id, order: order, spacing: spacing, isEnabled: isEnabled,
                             dragging: dragging, lift: lift, move: move))
    }

    /// The list that holds reorderable rows, with the lifted row drawn over it.
    func liftedRow<Row: View>(_ lift: RowLift, @ViewBuilder row: @escaping () -> Row) -> some View {
        coordinateSpace(name: RowLift.space)
            .overlay(alignment: .topLeading) {
                Watching(lift) { lift in
                    if let frame = lift.frame {
                        // The row is selected while lifted: its own accent fill, over an opaque base.
                        row()
                            .frame(width: frame.width, height: frame.height)
                            .clipShape(RoundedRectangle(cornerRadius: 9))
                            .background(Theme.card, in: RoundedRectangle(cornerRadius: 9))
                            .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(Theme.hairline, lineWidth: 0.5))
                            .shadow(color: .black.opacity(0.2), radius: 12, y: 5)
                            .offset(x: frame.minX, y: lift.top)
                            .allowsHitTesting(false)
                    }
                }
            }
    }
}

private struct Reorderable<ID: Hashable>: ViewModifier {
    let id: ID
    let order: () -> [ID]
    let spacing: CGFloat
    let isEnabled: Bool
    @Binding var dragging: ID?
    let lift: RowLift
    let move: (ID, ID) -> Void

    @Environment(\.tilawaAccent) private var accent
    @State private var slot: CGRect = .zero
    /// Resets when the drag ends or is cancelled; `onEnded` misses a cancel.
    @GestureState private var isDragging = false

    func body(content: Content) -> some View {
        let isLifted = dragging == id
        content
            .opacity(isLifted ? 0 : 1)
            .background {
                if isLifted {
                    RoundedRectangle(cornerRadius: 9)
                        .fill(accent.opacity(0.10))
                        .overlay(RoundedRectangle(cornerRadius: 9)
                            .strokeBorder(accent.opacity(0.7), style: StrokeStyle(lineWidth: 1.5, dash: [5, 3])))
                        .padding(2)
                }
            }
            .reorderSlotTracking(enabled: isEnabled) { slot = $0 }
            .zIndex(isLifted ? 1 : 0)
            .simultaneousGesture(
                DragGesture(minimumDistance: 4, coordinateSpace: .named(RowLift.space))
                    .updating($isDragging) { _, state, _ in state = true }
                    .onChanged(drag),
                including: isEnabled ? .all : .subviews
            )
            .onChange(of: isDragging) { if !$0 { drop() } }
    }

    private func drag(_ value: DragGesture.Value) {
        let order = order()
        guard let index = order.firstIndex(of: id) else { return }
        // ponytail: one row height for the whole list; measure each row if rows start to differ.
        if dragging != id {
            lift.frame = slot
            lift.grab = value.startLocation.y - slot.minY
            lift.origin = slot.minY - CGFloat(index) * (slot.height + spacing)
            dragging = id
        }
        lift.top = value.location.y - lift.grab
        let pitch = slot.height + spacing
        let target = min(max(Int(((lift.top - lift.origin) / pitch).rounded()), 0), order.count - 1)
        if target != index {
            withAnimation(.snappy(duration: 0.25)) { move(id, order[target]) }
        }
    }

    /// The lifted row settles into its slot, then takes its place.
    private func drop() {
        guard dragging == id else { return }
        withAnimation(.snappy(duration: 0.2)) { lift.top = slot.minY }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.2) {
            guard dragging == id else { return }
            dragging = nil
            lift.frame = nil
        }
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

/// What can be done with one recording, wherever it is listed.
struct RecordingActions: View {
    let recording: SurahRecording
    /// The collection this row belongs to, which offers removal from it.
    var collectionId: String? = nil
    let play: (() -> Void)?
    var showsQueueInsertion = true

    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback

    var body: some View {
        let reciter = catalog.reciter(of: recording)
        let edition = catalog.edition(of: recording)
        Button("Play") { play?() }.disabled(play == nil)
        if showsQueueInsertion {
            let item = catalog.item(for: recording)
            Button("Play Next") {
                if let item { playback.enqueue(item, next: true) }
            }
            .disabled(item == nil)
            Button("Add to Queue") {
                if let item { playback.enqueue(item) }
            }
            .disabled(item == nil)
        }
        Divider()
        Button("Go to Reciter") {
            if let reciter { navigator.open(.reciter(reciter)) }
        }
        .disabled(reciter == nil)
        Button("Go to Recording") {
            if let edition, let reciter { navigator.openRecording(edition, of: reciter, chapterId: recording.chapterId) }
        }
        .disabled(edition == nil || reciter == nil)
        Divider()
        Button(userLibrary.isFavorite(recording) ? "Remove from Favorites" : "Add to Favorites") {
            userLibrary.toggleFavorite(recording)
        }
        Menu("Add to Collection") {
            ForEach(userLibrary.userCollections, id: \.id) { collection in
                Button(collection.name) { userLibrary.add(recording, to: collection.id) }
                    .disabled(userLibrary.contains(recording, in: collection.id))
            }
            if !userLibrary.userCollections.isEmpty { Divider() }
            Button("New Collection…") { navigator.newCollection(adding: recording) }
        }
        if let collectionId, collectionId != userLibrary.favorites.id {
            Divider()
            Button("Remove from Collection") { userLibrary.remove(recording, from: collectionId) }
        }
    }
}

private extension View {
    @ViewBuilder
    func reorderSlotTracking(enabled: Bool, update: @escaping (CGRect) -> Void) -> some View {
        if !enabled {
            self
        } else if #available(macOS 15, *) {
            onGeometryChange(for: CGRect.self) { proxy in
                proxy.frame(in: .named(RowLift.space))
            } action: { newValue in
                update(newValue)
            }
        } else {
            background(GeometryReader { proxy in
                let frame = proxy.frame(in: .named(RowLift.space))
                Color.clear
                    .onAppear { update(frame) }
                    .onChange(of: frame) { update($0) }
            })
        }
    }
}
