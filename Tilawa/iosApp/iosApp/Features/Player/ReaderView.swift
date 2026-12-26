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
    static let dimKey = "reader.dimsOthers"

    @EnvironmentObject private var nowPlaying: NowPlaying
    @Environment(\.tilawaAccentChoice) private var accentChoice
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @Environment(\.colorSchemeContrast) private var contrast
    @Environment(\.layoutDirection) private var layoutDirection
    @AppStorage(sizeKey) private var sizeStep = 2
    @AppStorage(dimKey) private var dimsOthers = true
    /// The last recited āyah and the queue entry it belongs to, so a new surah never shows the old one's.
    @State private var recited: (entry: QueueEntry.ID?, ayah: Int32)?
    @State private var follows = true
    @State private var viewport: CGFloat = 0
    @State private var heights = RowHeights()

    var body: some View {
        Group {
            if let surah = nowPlaying.reader {
                text(surah)
                    // A new surah starts from its top, following again.
                    .id(nowPlaying.currentID)
            } else if !nowPlaying.isLoading {
                StateMessage(symbol: "book", title: "No Text for This Recording", message: "The text follows Hafs recordings only.")
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        // The silence between two āyāt keeps the last one, so the focus does not blink at every boundary.
        .onReceive(nowPlaying.player.clock.$ayah.removeDuplicates()) {
            if let number = $0 { recited = (nowPlaying.currentID, number) }
        }
        .onChange(of: nowPlaying.currentID) {
            follows = true
            heights.value = [:]
        }
    }

    /// The āyah in focus: the last one recited in this surah. A view update can show the new surah's text before
    /// any `onChange` runs, so the entry is compared here and not cleared there.
    private var ayah: Int32? { recited?.entry == nowPlaying.currentID ? recited?.ayah : nil }

    private func text(_ surah: ReaderSurah) -> some View {
        let size = Self.sizes[min(max(sizeStep, 0), Self.sizes.count - 1)]
        let timed = nowPlaying.hasTiming
        // Only the followed āyah is in focus, and before the first āyah the basmalah; browsing shows every row in full ink.
        let focus = dimsOthers && follows && timed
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
            .onScrollGeometryChange(for: CGFloat.self) {
                $0.containerSize.height - $0.contentInsets.top - $0.contentInsets.bottom
            } action: { _, height in viewport = height }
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
    /// An intro has no āyah, and a gap keeps the last one, so both hold the position.
    private func follow(_ proxy: ScrollViewProxy, animated: Bool) {
        guard follows, let ayah, viewport > 0 else { return }
        let anchor: UnitPoint = (heights.value[ayah] ?? 0) > viewport - 40 ? .top : .center
        withAnimation(animated && !reduceMotion ? .easeInOut(duration: 0.4) : nil) {
            proxy.scrollTo(ayah, anchor: anchor)
        }
    }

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

/// Text size and the fading switch, in the reader panel's header.
struct ReaderTextMenu: View {
    @AppStorage(ReaderView.sizeKey) private var sizeStep = 2
    @AppStorage(ReaderView.dimKey) private var dimsOthers = true

    var body: some View {
        Menu {
            Group {
                Button("Larger Text", systemImage: "textformat.size.larger") {
                    sizeStep = min(sizeStep + 1, ReaderView.sizes.count - 1)
                }
                .disabled(sizeStep >= ReaderView.sizes.count - 1)
                Button("Smaller Text", systemImage: "textformat.size.smaller") { sizeStep = max(sizeStep - 1, 0) }
                    .disabled(sizeStep <= 0)
            }
            // The menu stays open, to step through the sizes.
            .menuActionDismissBehavior(.disabled)
            Divider()
            Toggle("Dim Other Ayat", isOn: $dimsOthers)
        } label: {
            Image(systemName: "textformat.size")
                .font(.body.weight(.medium))
                .foregroundStyle(Color.white.opacity(0.78))
                .frame(minWidth: 44, minHeight: 44)
                .contentShape(Circle())
        }
        .accessibilityLabel("Text Size")
    }
}
