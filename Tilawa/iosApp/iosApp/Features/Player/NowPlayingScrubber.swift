import SwiftUI

/// The seek bar with the elapsed and remaining time: under the bar on the player's dark stage, at its two ends
/// inside the tablet's mini player.
struct NowPlayingScrubber: View {
    @ObservedObject var clock: PlaybackClock
    let duration: Double
    let versesCount: Int32
    var isInline = false
    let seek: (Double) -> Void

    @GestureState private var dragScrub: Double?
    /// Whether the current drag opens Now Playing instead of seeking. Decided once, by the sheet's own rule, so a
    /// drag that turns never does both.
    @State private var pullsPlayer: Bool?
    @StateObject private var hold = SeekHold()

    var body: some View {
        let safeDuration = max(duration, 0)
        let isEnabled = safeDuration > 0
        let isScrubbing = dragScrub != nil
        let time = isEnabled
            ? min(max(dragScrub ?? hold.time ?? clock.elapsed, 0), safeDuration)
            : max(clock.elapsed, 0)
        let remaining = max(safeDuration - time, 0)
        let progress = isEnabled ? min(max(time / safeDuration, 0), 1) : 0

        let ink = isInline ? Color.primary : .white
        let elapsedText = Text(isEnabled || clock.elapsed > 0 ? time.clockTime : "--:--")
        let remainingText = Text(isEnabled ? String(localized: "−\(remaining.clockTime)").localizedDigits : "--:--")
        let layout = isInline ? AnyLayout(HStackLayout(spacing: 10)) : AnyLayout(VStackLayout(spacing: 0))

        layout {
            if isInline { elapsedText.fixedSize() }
            GeometryReader { geo in
                let width = geo.size.width
                let trackHeight: CGFloat = isInline ? (isScrubbing ? 8 : 5) : (isScrubbing ? 11 : 7)

                VStack(spacing: 0) {
                    Spacer(minLength: 0)
                    ZStack(alignment: .leading) {
                        Capsule()
                            .fill(ink.opacity(isEnabled ? (isScrubbing ? 0.28 : 0.20) : 0.14))
                        Capsule()
                            .fill(ink.opacity(isScrubbing ? 1.0 : 0.88))
                            .frame(width: max(0, width * progress))
                    }
                    .frame(height: trackHeight)
                    .clipShape(Capsule())
                    .frame(height: 12, alignment: .center)
                    .padding(.bottom, isInline ? 0 : 6)
                    if isInline { Spacer(minLength: 0) }
                }
                .animation(.snappy(duration: 0.16), value: isScrubbing)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .contentShape(Rectangle())
                .highPriorityGesture(
                    DragGesture(minimumDistance: 0, coordinateSpace: .local)
                        .updating($dragScrub) { value, state, _ in
                            guard isEnabled, !(pullsPlayer ?? startsPull(value) ?? false) else { state = nil; return }
                            state = targetTime(for: value.location.x, width: width)
                        }
                        .onChanged { value in
                            // A cancelled drag never ends, so each one starts undecided.
                            if value.translation == .zero { pullsPlayer = nil }
                            if pullsPlayer == nil { pullsPlayer = startsPull(value) }
                        }
                        .onEnded { value in
                            defer { pullsPlayer = nil }
                            guard isEnabled, !(pullsPlayer ?? startsPull(value) ?? false) else { return }
                            seekHeld(targetTime(for: value.location.x, width: width))
                        },
                    including: isEnabled ? .all : .none
                )
            }
            .frame(height: isInline ? 44 : 40)
            .accessibilityElement()
            .accessibilityIdentifier("now_playing_scrubber")
            .accessibilityLabel("Position")
            .accessibilityValue(positionAccessibilityValue(time: time))
            .accessibilityAdjustableAction { direction in
                guard isEnabled else { return }
                let step = min(max(safeDuration * 0.05, 5), 30)
                seekHeld(time + (direction == .increment ? step : -step))
            }

            if isInline {
                remainingText.fixedSize()
            } else {
                HStack {
                    elapsedText
                    Spacer()
                    remainingText
                }
            }
        }
        .font(.caption.monospacedDigit())
        .foregroundStyle(isScrubbing ? ink : isInline ? Theme.labelSecondary : Theme.stageSecondaryLabel)
        .animation(.easeOut(duration: 0.15), value: isScrubbing)
        .environment(\.layoutDirection, .leftToRight)
        .onChange(of: clock.elapsed) { _, elapsed in
            hold.update(elapsed)
        }
    }

    /// In the mini player a vertical drag opens Now Playing. Nil until the finger has moved far enough to tell.
    private func startsPull(_ value: DragGesture.Value) -> Bool? {
        let (x, y) = (abs(value.translation.width), abs(value.translation.height))
        guard isInline, hypot(x, y) >= PlayerSheetModel.dragThreshold else { return nil }
        return y >= x
    }

    private func targetTime(for x: CGFloat, width: CGFloat) -> Double {
        guard duration > 0, width > 0 else { return 0 }
        let fraction = min(max(Double(x / width), 0), 1)
        return fraction * duration
    }

    private func seekHeld(_ target: Double) {
        guard duration > 0 else { return }
        let upperBound = duration > 1 ? duration - 0.25 : duration * 0.99
        let clamped = min(max(target, 0), upperBound)
        hold.start(clamped)
        seek(clamped)
    }

    private func positionAccessibilityValue(time: Double) -> String {
        if let ayah = clock.ayah {
            return "\(String(localized: "Āyah \(ayah) of \(versesCount)").localizedDigits), \(time.clockTime)"
        }
        return time.clockTime
    }
}
