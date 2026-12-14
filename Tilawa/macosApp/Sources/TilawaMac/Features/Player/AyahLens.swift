import SwiftUI

/// The āyah lens along the bottom of the bar: a rule of the surah's āyāt
/// sliding under a medallion fixed at its centre, between previous and next
/// āyah buttons. Each dot marks the end of an āyah, with its number above, as
/// a muṣḥaf does.
struct AyahLensBand: View {
    @Environment(\.tilawaAccent) private var accent
    @ObservedObject var clock: PlaybackClock
    let spans: [AyahSpan]
    let duration: Double
    let versesCount: Int32
    let isPlaying: Bool
    let seek: (Double) -> Void
    let previous: () -> Void
    let next: () -> Void

    var body: some View {
        HStack(alignment: .top, spacing: 2) {
            stepButton("chevron.left", label: "Previous Ayah", action: previous)
            AyahLens(
                clock: clock,
                spans: spans,
                duration: duration,
                versesCount: versesCount,
                isPlaying: isPlaying,
                seek: seek,
                previous: previous,
                next: next
            )
            .frame(height: 30)
            stepButton("chevron.right", label: "Next Ayah", action: next)
        }
        .padding(.top, 1)
        .padding(.horizontal, 6)
        .frame(maxHeight: .infinity, alignment: .top)
        .disabled(spans.isEmpty)
        // The timeline keeps its direction in right-to-left languages.
        .environment(\.layoutDirection, .leftToRight)
        .background(Theme.mushafSurface.opacity(0.62))
        .overlay(alignment: .top) { accent.opacity(0.4).frame(height: 0.5) }
    }

    private func stepButton(_ symbol: String, label: LocalizedStringKey, action: @escaping () -> Void) -> some View {
        StepButton(symbol: symbol, label: label, action: action)
            // Centred on the rule's line, 18pt into the lens.
            .padding(.top, 5)
    }
}

private struct StepButton: View {
    let symbol: String
    let label: LocalizedStringKey
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 11, weight: .semibold))
                .frame(width: 24, height: 26)
                .contentShape(Capsule())
        }
        .buttonStyle(PressFeedback(.icon))
        .foregroundStyle(.primary)
        .help(label)
        .accessibilityLabel(label)
    }
}

private struct AyahLens: View {
    @ObservedObject var clock: PlaybackClock
    let spans: [AyahSpan]
    let duration: Double
    let versesCount: Int32
    let isPlaying: Bool
    let seek: (Double) -> Void
    let previous: () -> Void
    let next: () -> Void

    @State private var drag: (from: Double, to: Double?)?
    @State private var hoverX: CGFloat?
    @StateObject private var hold = SeekHold()
    @Environment(\.tilawaAccent) private var accent

    /// The rule's line, from the top of the lens.
    private let lineY: CGFloat = 18
    /// Where the ends fade out.
    private let fade: CGFloat = 28

    var body: some View {
        GeometryReader { geo in
            let width = geo.size.width
            let pps = Double(scale(width))
            // The clock ticks five times a second. A long surah moves at most a point a
            // tick, so it redraws only then; a short, zoomed one also draws between ticks,
            // a point at a time, up to 30 fps. Every redraw re-renders the bar: smoothing
            // a long surah at 6 fps doubled the CPU while playing.
            TimelineView(.animation(minimumInterval: max(1.0 / 30, 1 / pps), paused: !isPlaying || drag?.to != nil || pps <= 5)) {
                rule(at: shownTime(at: $0.date), width: width)
            }
            .contentShape(Rectangle())
            .gesture(scrub(width: width))
            .onContinuousHover { phase in
                if case .active(let point) = phase { hoverX = point.x } else { hoverX = nil }
            }
        }
        .grabPointer()
        .focusable(!spans.isEmpty)
        .noFocusRing()
        .onMoveCommand { direction in
            if direction == .left { previous() } else if direction == .right { next() }
        }
        .onChange(of: clock.elapsed) { hold.update($0) }
        .accessibilityElement()
        .accessibilityLabel("Ayah")
        .accessibilityValue(ayahValue)
        .accessibilityAdjustableAction { $0 == .increment ? next() : previous() }
    }

    private func shownTime(at date: Date) -> Double {
        min(max(drag?.to ?? hold.time ?? clock.position(at: date, playing: isPlaying), 0), duration)
    }

    /// 10's zoom of 3pt a second, or more for a short surah, so all of it fits in half the lens.
    private func scale(_ width: CGFloat) -> CGFloat {
        guard duration > 0 else { return 3 }
        return max(3, (width / 2 - fade) / duration)
    }

    private var fadedEnds: some View {
        HStack(spacing: 0) {
            LinearGradient(colors: [.clear, .black], startPoint: .leading, endPoint: .trailing).frame(width: fade)
            Color.black
            LinearGradient(colors: [.black, .clear], startPoint: .leading, endPoint: .trailing).frame(width: fade)
        }
    }

    // MARK: - Drawing

    private func rule(at time: Double, width: CGFloat) -> some View {
        canvas(time: time, width: width)
            .mask(fadedEnds)
            .overlay(alignment: .topLeading) {
                Medallion(ayah: spans.index(at: time).flatMap { time < spans[$0].end ? spans[$0].ayah : nil })
                    .position(x: width / 2, y: lineY)
            }
    }

    private func canvas(time: Double, width: CGFloat) -> some View {
        let pps = scale(width)
        let hovered = drag == nil ? hoverX.flatMap { spans.index(at: time + Double(($0 - width / 2) / pps)) } : nil
        return Canvas { context, size in
            let mid = size.width / 2
            let y = lineY
            func x(_ seconds: Double) -> CGFloat { mid + CGFloat(seconds - time) * pps }
            func dot(at dx: CGFloat, read: Bool) {
                let color = read ? accent : Theme.labelSecondary
                context.fill(Path(ellipseIn: CGRect(x: dx - 1.7, y: y - 1.7, width: 3.4, height: 3.4)), with: .color(color))
            }
            func band(_ span: AyahSpan, _ color: Color) {
                let rect = CGRect(x: x(span.start), y: y - 6, width: CGFloat(span.end - span.start) * pps, height: 12)
                context.fill(Path(roundedRect: rect, cornerRadius: 6), with: .color(color))
            }

            // The āyah playing, and the one under the pointer.
            if let i = spans.index(at: time), time < spans[i].end {
                band(spans[i], accent.opacity(0.11))
            }
            if let hovered { band(spans[hovered], Color.primary.opacity(0.06)) }

            // The line, read up to the medallion.
            let first = spans.first?.start ?? 0
            let start = max(x(first), -2)
            let end = min(x(duration), size.width + 2)
            if start < end {
                var line = Path()
                line.move(to: CGPoint(x: start, y: y))
                line.addLine(to: CGPoint(x: end, y: y))
                context.stroke(line, with: .color(Theme.labelSecondary.opacity(0.55)), lineWidth: 1)
                if start < mid {
                    var read = Path()
                    read.move(to: CGPoint(x: start, y: y))
                    read.addLine(to: CGPoint(x: min(mid, end), y: y))
                    context.stroke(read, with: .color(accent), lineWidth: 1.6)
                }
            }
            if first > 0.5 { dot(at: x(first), read: x(first) <= mid) }

            // A dot at the end of each āyah in view, with its number above when there is room.
            let reach = Double(mid / pps) + 1
            var i = spans.index(at: time - reach) ?? 0
            while i < spans.count, spans[i].start <= time + reach {
                let span = spans[i]
                i += 1
                let ex = x(span.end)
                let read = ex <= mid
                dot(at: ex, read: read)
                if CGFloat(span.end - span.start) * pps >= 18 {
                    let label = Text(span.ayah.formatted())
                        .font(.system(size: 8, weight: .semibold).monospacedDigit())
                        .foregroundColor(read ? accent : Theme.labelSecondary)
                    context.draw(label, at: CGPoint(x: ex, y: y - 10))
                }
            }
        }
    }

    // MARK: - Interaction

    /// Drag to slide the rule (dragging left moves on); click to go to the
    /// āyah under the pointer, or the one whose number was clicked.
    private func scrub(width: CGFloat) -> some Gesture {
        DragGesture(minimumDistance: 0)
            .onChanged { gesture in
                let from = drag?.from ?? clock.elapsed
                let dx = gesture.translation.width
                let moved = drag?.to != nil || abs(dx) > 3
                drag = (from, moved ? min(max(from - Double(dx / scale(width)), 0), duration) : nil)
            }
            .onEnded { gesture in
                if let target = drag?.to {
                    hold.start(target)
                    seek(target)
                } else if let target = start(at: gesture.location, width: width) {
                    hold.start(target)
                    seek(target)
                }
                drag = nil
            }
    }

    private func start(at point: CGPoint, width: CGFloat) -> Double? {
        guard !spans.isEmpty else { return nil }
        let pps = scale(width)
        let time = clock.elapsed
        let tapped = time + Double((point.x - width / 2) / pps)
        // A number names the āyah it ends.
        if point.y < lineY - 4,
           let numbered = spans.first(where: { abs(width / 2 + CGFloat($0.end - time) * pps - point.x) <= 10 }) {
            return numbered.start
        }
        return spans.index(at: tapped).map { spans[$0].start } ?? 0
    }

    private var ayahValue: Text {
        guard let ayah = clock.ayah else { return Text(verbatim: clock.elapsed.clockTime) }
        return Text("Ayah \(ayah) of \(versesCount)")
    }
}

/// The playhead: an eight-pointed star holding the current āyah's number, on
/// a soft muṣḥaf disc that hides the numbers sliding beneath it.
private struct Medallion: View {
    let ayah: Int32?
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        ZStack {
            Ellipse()
                .fill(RadialGradient(
                    stops: [
                        .init(color: Theme.mushafSurface, location: 0),
                        .init(color: Theme.mushafSurface, location: 0.62),
                        .init(color: Theme.mushafSurface.opacity(0), location: 1),
                    ],
                    center: .center, startRadius: 0, endRadius: 21
                ))
                .frame(width: 44, height: 36)
            ZStack {
                Octagram().fill(Theme.mushafSurface)
                Octagram().stroke(accent, lineWidth: 1.2)
                Circle().stroke(accent.opacity(0.5), lineWidth: 1).frame(width: 15.3, height: 15.3)
                if let ayah {
                    Text(ayah.formatted())
                        .font(.system(size: 8, weight: .bold).monospacedDigit())
                        .tracking(-0.25)
                        .foregroundStyle(accent)
                }
            }
            .frame(width: 24, height: 24)
        }
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

private extension Array where Element == AyahSpan {
    /// The last span to have started by `time`, for drawing and pointing at
    /// the rule. Playback asks the core which āyah is playing.
    func index(at time: Double) -> Int? {
        var low = 0
        var high = count
        while low < high {
            let mid = low + (high - low) / 2
            if self[mid].start <= time { low = mid + 1 } else { high = mid }
        }
        return low > 0 ? low - 1 : nil
    }
}

/// Sixteen points alternating between two radii.
private struct Octagram: Shape {
    func path(in rect: CGRect) -> Path {
        let outer = min(rect.width, rect.height) / 2 * 0.946
        let inner = outer * 0.7654
        var path = Path()
        for k in 0..<16 {
            let angle = (CGFloat(k) * 22.5 - 90) * .pi / 180
            let radius = k.isMultiple(of: 2) ? outer : inner
            let point = CGPoint(x: rect.midX + radius * cos(angle), y: rect.midY + radius * sin(angle))
            if k == 0 { path.move(to: point) } else { path.addLine(to: point) }
        }
        path.closeSubpath()
        return path
    }
}

extension View {
    @ViewBuilder
    func grabPointer() -> some View {
        if #available(macOS 15, *) { pointerStyle(.grabIdle) } else { self }
    }

    /// Keeps a control focusable for the keyboard and VoiceOver without the ring
    /// around it; the bar's rules are too wide for one.
    @ViewBuilder
    func noFocusRing() -> some View {
        if #available(macOS 14, *) { focusEffectDisabled() } else { self }
    }
}
