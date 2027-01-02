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

/// The read-along text, in the panel that rises inside Now Playing. It keeps the recited āyah in view and in
/// focus until the listener scrolls by hand; Return to Recitation resumes that. Touching the text never seeks.
struct ReaderView: View {
    static let sizes: [CGFloat] = [22, 26, 30, 36, 44]
    static let sizeKey = "reader.textSize"
    /// Larger on iPad, which is read from further away.
    @MainActor static let defaultSizeStep = UIDevice.current.userInterfaceIdiom == .pad ? 3 : 2
    static let dimKey = "reader.dimsOthers"

    /// Says why there is no text while a surah loads or fails. A phone leaves that to the player.
    var explainsGaps = false

    @EnvironmentObject private var nowPlaying: NowPlaying
    @Environment(\.tilawaAccentChoice) private var accentChoice
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @Environment(\.colorSchemeContrast) private var contrast
    @Environment(\.layoutDirection) private var layoutDirection
    @AppStorage(sizeKey) private var sizeStep = defaultSizeStep
    @AppStorage(dimKey) private var dimsOthers = true
    @State private var ayah: Int32?
    @State private var follows = true
    @State private var viewport: CGFloat = 0
    @State private var heights = RowHeights()

    var body: some View {
        Group {
            if let surah = nowPlaying.reader {
                text(surah)
                    // A new surah starts from its top, following again.
                    .id(nowPlaying.currentID)
            } else if !explainsGaps, nowPlaying.isLoading || nowPlaying.errorMessage != nil {
                EmptyView()
            } else if nowPlaying.isLoading {
                ProgressView().controlSize(.large).tint(.white)
            } else if !nowPlaying.engineLoadedForCurrentTrack {
                // The surah failed to load, or was restored at launch and not played yet.
                StateMessage(icon: ReaderIcon(size: 36), title: "No Text Yet", message: "The text appears when a Hafs recording plays.")
            } else {
                StateMessage(icon: ReaderIcon(size: 36), title: "No Text for This Recording", message: "The text follows Hafs recordings only.")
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
        let accent = accentChoice.darkStageColor
        return ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(spacing: size * 0.9) {
                    if let basmalah = surah.basmalah {
                        ReaderRow(
                            text: basmalah, label: Text("Basmalah"), plain: Self.basmalahPlain,
                            size: size * 0.9, marked: false, distance: focus ? focused : 0, blurs: blurs, accent: accent
                        )
                        .id(Self.basmalahRow)
                    }
                    ForEach(surah.ayat) { row in
                        ReaderRow(
                            text: row.text, label: Text(String(localized: "Āyah \(row.number)").localizedDigits), plain: row.plain,
                            size: size, marked: !focus && row.number == ayah,
                            distance: focus ? abs(Int(row.number) - focused) : 0, blurs: blurs, accent: accent
                        )
                        .id(row.number)
                        .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { height in
                            heights.value[row.number] = height
                            // A resized row moves; keep the recited one where it belongs.
                            if row.number == ayah { follow(proxy, animated: false) }
                        }
                    }
                    credits(accent: accent).environment(\.layoutDirection, layoutDirection)
                }
                .padding(.horizontal, 20)
                // Room for the first and last āyāt to reach the centre. An untimed surah reads from its top.
                .padding(.vertical, timed ? max(viewport / 2, 24) : 24)
                .environment(\.layoutDirection, .rightToLeft)
            }
            .accessibilityIdentifier("reader_text")
            // The container already leaves out the insets: the safe area.
            .onScrollGeometryChange(for: CGFloat.self) { $0.containerSize.height } action: { _, height in viewport = height }
            // A finger's drag suspends following; the app's own scrolling reports `.animating`, a touch `.tracking`.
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
                            .font(.subheadline.weight(.semibold))
                            .foregroundStyle(accentChoice.onDarkStageColor)
                            .padding(.horizontal, 18)
                            .frame(minHeight: 44)
                            .background(accent, in: Capsule())
                            .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .shadow(color: .black.opacity(0.4), radius: 9, y: 4)
                    .padding(.bottom, 16)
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
    private func credits(accent: Color) -> some View {
        VStack(spacing: 0) {
            Text("Text and font by the King Fahd Glorious Quran Printing Complex (Uthmanic Hafs 2.0, 2023).")
            Link("Report a Mistake", destination: URL(string: "https://github.com/AhmedvHashem/Tilawa/issues/new")!)
                .foregroundStyle(accent)
                .frame(minHeight: 44)
        }
        .font(.caption)
        .foregroundStyle(Theme.stageSecondaryLabel)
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
    let accent: Color
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        // The dot is always laid out, so marking a row never moves its words.
        (Text(verbatim: "●\u{00A0}").font(.system(size: size * 0.2)).baselineOffset(size * 0.3)
            .foregroundStyle(marked ? accent : .clear)
            + Text(verbatim: text).font(Theme.quranText(size)))
            .lineSpacing(size * 0.29)
            .multilineTextAlignment(.center)
            // A readable line on iPad, centred in the panel.
            .frame(maxWidth: 600)
            .frame(maxWidth: .infinity)
            .fixedSize(horizontal: false, vertical: true)
            .opacity(distance == 0 ? 1 : distance == 1 ? 0.36 : 0.22)
            .blur(radius: !blurs || distance == 0 ? 0 : distance == 1 ? 1.5 : 2.8)
            .animation(reduceMotion ? nil : .easeInOut(duration: 0.35), value: distance)
            .accessibilityElement(children: .ignore)
            .accessibilityAddTraits(.isStaticText)
            .accessibilityLabel(label + Text(verbatim: ". ") + Text(spoken))
    }

    /// The plain spelling, tagged as Arabic so VoiceOver reads it in an Arabic voice.
    private var spoken: AttributedString {
        var value = AttributedString(plain)
        value.languageIdentifier = "ar"
        return value
    }
}

/// Text size and the fading switch, in a popover from the reader panel's header.
struct ReaderTextMenu: View {
    @AppStorage(ReaderView.sizeKey) private var sizeStep = ReaderView.defaultSizeStep
    @AppStorage(ReaderView.dimKey) private var dimsOthers = true
    @State private var isOpen = false

    var body: some View {
        Button { isOpen = true } label: {
            Image(systemName: "textformat.size")
                .font(.body.weight(.medium))
                .foregroundStyle(Color.white.opacity(0.78))
                .frame(minWidth: 44, minHeight: 44)
                .contentShape(Circle())
        }
        .accessibilityLabel("Text Size")
        .popover(isPresented: $isOpen) {
            VStack(spacing: 12) {
                // A stop for each size. The letter at either end moves it one stop.
                HStack(spacing: 10) {
                    stepButton("Smaller Text", symbol: "textformat.size.smaller", by: -1)
                    Slider(value: stop, in: 0...Double(ReaderView.sizes.count - 1), step: 1)
                        .accessibilityLabel("Text Size")
                    stepButton("Larger Text", symbol: "textformat.size.larger", by: 1)
                }
                Divider()
                Toggle("Dim Other Ayat", isOn: $dimsOthers)
            }
            .padding(16)
            .frame(width: 290)
            .presentationCompactAdaptation(.popover)
            // The player stage is dark in both appearances, and so is what opens from it.
            .preferredColorScheme(.dark)
        }
    }

    private var stop: Binding<Double> {
        Binding(get: { Double(sizeStep) }, set: { sizeStep = Int($0.rounded()) })
    }

    private func stepButton(_ title: LocalizedStringKey, symbol: String, by change: Int) -> some View {
        let next = sizeStep + change
        return Button { sizeStep = next } label: {
            Image(systemName: symbol)
                .foregroundStyle(.primary)
                .frame(width: 22, height: 22)
        }
        .buttonStyle(.bordered)
        .buttonBorderShape(.circle)
        .disabled(!ReaderView.sizes.indices.contains(next))
        .accessibilityLabel(title)
    }
}
