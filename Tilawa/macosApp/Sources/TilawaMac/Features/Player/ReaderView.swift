import Shared
import SwiftUI

/// One āyah as the reader draws it.
struct ReaderAyah: Identifiable, Equatable {
    let number: Int32
    /// The publisher's display text, ending in the āyah marker. Draw it only with `Theme.quranText`.
    let text: String
    /// The same āyah in plain spelling, for VoiceOver.
    let plain: String
    var id: Int32 { number }
}

/// A surah's text for the reader. The basmalah is its unnumbered opening row.
struct ReaderSurah: Equatable {
    let basmalah: String?
    let ayat: [ReaderAyah]

    init(_ text: com.hashem.tilawa.domain.model.ReaderText) {
        basmalah = text.basmalah
        ayat = text.verses.map { ReaderAyah(number: $0.number, text: $0.text, plain: $0.plain) }
    }
}

/// The read-along panel, in the queue's side-panel slot. It keeps the recited āyah in view and in focus
/// until the listener scrolls by hand; Return to Recitation resumes that. Touching the text never seeks.
struct ReaderView: View {
    static let sizes: [CGFloat] = [22, 26, 30, 36, 44]
    static let sizeKey = "reader.textSize"
    static let dimKey = "reader.dimsOthers"

    @EnvironmentObject private var nowPlaying: NowPlaying
    @Environment(\.tilawaAccent) private var accent
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @Environment(\.colorSchemeContrast) private var contrast
    @Environment(\.layoutDirection) private var layoutDirection
    @AppStorage(sizeKey) private var sizeStep = 2
    @AppStorage(dimKey) private var dimsOthers = true
    @State private var ayah: Int32?
    @State private var follows = true
    /// The panel's height between the toolbar and the floating player bar.
    @State private var viewport: CGFloat = 0
    @State private var barInset: CGFloat = 0
    @State private var heights = RowHeights()

    var body: some View {
        Group {
            if let surah = nowPlaying.reader {
                text(surah)
                    // A new surah starts from its top, following again.
                    .id(nowPlaying.currentID)
            } else if nowPlaying.current == nil {
                StateMessage(icon: .reader(), title: "Nothing Is Playing", message: "Play a surah to read along.")
            } else if !nowPlaying.isLoading, nowPlaying.errorMessage == nil {
                // A surah that failed to load says so itself; this is for a recording the text does not follow.
                StateMessage(icon: .reader(), title: "No Text for This Recording", message: "The text follows Hafs recordings only.")
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        // The āyah whose recitation started last. Unlike the lens's āyah it lasts through the silence that follows
        // almost every āyah, so the focus does not blink at each boundary. Nil before the first āyah.
        .onReceive(nowPlaying.player.clock.$recited) { ayah = $0 }
        .onChange(of: nowPlaying.currentID) {
            follows = true
            heights.value = [:]
        }
    }

    private func text(_ surah: ReaderSurah) -> some View {
        let size = Self.sizes[min(max(sizeStep, 0), Self.sizes.count - 1)]
        let timed = nowPlaying.hasTiming
        // Only the followed āyah is in focus, and before the first āyah the basmalah, where the surah has that row.
        // Browsing shows every row in full ink.
        let focus = dimsOthers && follows && timed && (ayah != nil || surah.basmalah != nil)
        let focused = Int(ayah ?? 0)
        let blurs = !reduceTransparency && contrast != .increased
        return ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(spacing: size * 0.9) {
                    if let basmalah = surah.basmalah {
                        ReaderRow(
                            text: basmalah, label: Text("Basmalah"), plain: surah.ayat.isEmpty ? "" : Self.basmalahPlain,
                            size: size * 0.9, marked: false, distance: focus ? focused : 0, blurs: blurs
                        )
                        .id(Self.basmalahRow)
                    }
                    ForEach(surah.ayat) { row in
                        ReaderRow(
                            text: row.text, label: Text("Ayah \(Int(row.number))"), plain: row.plain, size: size,
                            marked: !focus && row.number == ayah,
                            distance: focus ? abs(Int(row.number) - focused) : 0, blurs: blurs
                        )
                        .id(row.number)
                        .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { height in
                            heights.value[row.number] = height
                            // A resized row moves; keep the recited one where it belongs.
                            if row.number == ayah { follow(proxy, animated: false) }
                        }
                    }
                    credits.environment(\.layoutDirection, layoutDirection)
                }
                .padding(.horizontal, 14)
                // Room for the first and last āyāt to reach the centre. An untimed surah reads from its top.
                .padding(.vertical, timed ? max(viewport / 2, 24) : 24)
                .environment(\.layoutDirection, .rightToLeft)
            }
            // The container already leaves out the insets: the toolbar and the player bar's clearance.
            .onScrollGeometryChange(for: CGFloat.self) { $0.containerSize.height } action: { _, height in viewport = height }
            // Scroll content clears the floating player bar through its margins; the button has to be told.
            .onScrollGeometryChange(for: CGFloat.self) { $0.contentInsets.bottom } action: { _, inset in barInset = inset }
            // Scrolling by hand suspends following; the app's own scrolling reports `.animating`.
            .onScrollPhaseChange { _, phase in
                if timed, phase == .interacting { follows = false }
            }
            .onChange(of: ayah) { follow(proxy, animated: true) }
            .onChange(of: viewport) { follow(proxy, animated: false) }
            .onChange(of: timed) { follow(proxy, animated: false) }
            .overlay(alignment: .bottom) {
                if timed, !follows {
                    Button {
                        follows = true
                        follow(proxy, animated: true)
                    } label: {
                        Label("Return to Recitation", systemImage: "location.fill")
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundStyle(AccentChoice.current.onColor)
                            .padding(.horizontal, 16)
                            .padding(.vertical, 9)
                            // Drawn by hand: a prominent system button turns grey, and see-through, in an inactive window.
                            .background(accent, in: Capsule())
                    }
                    .buttonStyle(PressFeedback(.primary))
                    .shadow(color: .black.opacity(0.2), radius: 9, y: 4)
                    .padding(.bottom, 16 + barInset)
                    .transition(.opacity)
                }
            }
            .animation(reduceMotion ? nil : .easeInOut(duration: 0.2), value: follows)
        }
    }

    /// Scrolls to the recited āyah: centred when it fits, from its first line when it is taller than the panel.
    /// Before the first āyah that is the surah's opening row, so a surah that starts again shows its top again.
    private func follow(_ proxy: ScrollViewProxy, animated: Bool) {
        guard follows, nowPlaying.hasTiming, viewport > 0, let surah = nowPlaying.reader,
              let row = ayah ?? (surah.basmalah != nil ? Self.basmalahRow : surah.ayat.first?.number) else { return }
        let anchor: UnitPoint = (heights.value[row] ?? 0) > viewport - 40 ? .top : .center
        withAnimation(animated && !reduceMotion ? .easeInOut(duration: 0.4) : nil) {
            proxy.scrollTo(row, anchor: anchor)
        }
    }

    /// The basmalah's row, as āyah numbers name the others.
    private static let basmalahRow: Int32 = 0

    /// Who the text and its font belong to, and where to report a mistake, after the last āyah.
    private var credits: some View {
        VStack(spacing: 4) {
            Text("Text and font by the King Fahd Glorious Quran Printing Complex (Uthmanic Hafs 2.0, 2023).")
            Link("Report a Mistake", destination: URL(string: "https://github.com/AhmedvHashem/Tilawa/issues/new")!)
                .tint(accent)
        }
        .font(.system(size: 11))
        .foregroundStyle(.secondary)
        .multilineTextAlignment(.center)
        .padding(.top, 12)
    }

    /// Spoken for the basmalah row, which the core hands over as display text only.
    private static let basmalahPlain = "بسم الله الرحمن الرحيم"
}

/// Row heights, kept out of view state so measuring a row never redraws the list.
private final class RowHeights {
    var value: [Int32: CGFloat] = [:]
}

private struct ReaderRow: View {
    let text: String
    let label: Text
    let plain: String
    let size: CGFloat
    /// A dot before the first word marks the recited āyah when nothing is dimmed.
    let marked: Bool
    /// Rows away from the recited āyah while it is in focus; 0 draws in full ink.
    let distance: Int
    let blurs: Bool
    @Environment(\.tilawaAccent) private var accent
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        // The dot is always laid out, so marking a row never moves its words.
        (Text(verbatim: "●\u{00A0}").font(.system(size: size * 0.2)).baselineOffset(size * 0.3)
            .foregroundStyle(marked ? accent : .clear)
            + Text(verbatim: text).font(Theme.quranText(size)))
            .lineSpacing(size * 0.29)
            .multilineTextAlignment(.center)
            .frame(maxWidth: .infinity)
            .fixedSize(horizontal: false, vertical: true)
            .opacity(distance == 0 ? 1 : distance == 1 ? 0.36 : 0.22)
            .blur(radius: !blurs || distance == 0 ? 0 : distance == 1 ? 1.5 : 2.8)
            .animation(reduceMotion ? nil : .easeInOut(duration: 0.35), value: distance)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(label + Text(verbatim: ". ") + Text(spoken))
    }

    /// The plain spelling, tagged as Arabic so VoiceOver reads it in an Arabic voice.
    private var spoken: AttributedString {
        var value = AttributedString(plain)
        value.languageIdentifier = "ar"
        return value
    }
}

/// Text size and the fading switch, in a popover from the panel's toolbar while the reader is open.
struct ReaderTextMenu: View {
    @AppStorage(ReaderView.sizeKey) private var sizeStep = 2
    @AppStorage(ReaderView.dimKey) private var dimsOthers = true
    @State private var isOpen = false

    var body: some View {
        Button { isOpen.toggle() } label: {
            Label("Text Size", systemImage: "textformat.size")
        }
        .help("Text Size")
        .popover(isPresented: $isOpen, arrowEdge: .bottom) {
            VStack(spacing: 10) {
                // A stop for each size. The letter at either end moves it one stop.
                HStack(spacing: 8) {
                    stepButton("Smaller Text", symbol: "textformat.size.smaller", by: -1)
                    Slider(value: stop, in: 0...Double(ReaderView.sizes.count - 1), step: 1)
                        .accessibilityLabel("Text Size")
                    stepButton("Larger Text", symbol: "textformat.size.larger", by: 1)
                }
                Divider()
                Toggle(isOn: $dimsOthers) {
                    Text("Dim Other Ayat").frame(maxWidth: .infinity, alignment: .leading)
                }
                .toggleStyle(.switch)
                .controlSize(.small)
            }
            .padding(12)
            .frame(width: 240)
        }
    }

    private var stop: Binding<Double> {
        Binding(get: { Double(sizeStep) }, set: { sizeStep = Int($0.rounded()) })
    }

    private func stepButton(_ title: LocalizedStringKey, symbol: String, by change: Int) -> some View {
        let next = sizeStep + change
        return Button { sizeStep = next } label: {
            Image(systemName: symbol).frame(width: 16, height: 16)
        }
        .buttonStyle(.bordered)
        .buttonBorderShape(.circle)
        .disabled(!ReaderView.sizes.indices.contains(next))
        .accessibilityLabel(title)
        .help(title)
    }
}
