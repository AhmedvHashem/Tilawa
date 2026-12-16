import SwiftUI

/// Holds a seek target briefly on screen so a streamed seek doesn't visibly snap backward before AVPlayer catches up.
@MainActor
final class SeekHold: ObservableObject {
    @Published private(set) var time: Double?
    private var clearTask: Task<Void, Never>?

    deinit {
        clearTask?.cancel()
    }

    func start(_ target: Double) {
        clearTask?.cancel()
        time = target
        clearTask = Task { [weak self] in
            try? await Task.sleep(for: .seconds(3))
            guard !Task.isCancelled else { return }
            self?.time = nil
            self?.clearTask = nil
        }
    }

    func update(_ elapsed: Double) {
        guard let time else { return }
        if abs(elapsed - time) < 0.75 {
            clearTask?.cancel()
            clearTask = nil
            self.time = nil
        }
    }
}

/// Interactive horizontal āyah rule for timed recordings on Now Playing's obsidian stage.
/// Always rendered strictly left-to-right regardless of UI language direction.
struct AyahLensBand: View {
    @ObservedObject var clock: PlaybackClock
    let spans: [AyahSpan]
    let duration: Double
    let versesCount: Int32
    let isPlaying: Bool
    let seek: (Double) -> Void
    let previous: () -> Void
    let next: () -> Void

    @Environment(\.tilawaAccentChoice) private var accentChoice

    var body: some View {
        let stageAccent = accentChoice.darkStageColor
        VStack(spacing: 4) {
            Group {
                if let ayah = clock.ayah {
                    Text(String(localized: "Āyah \(ayah) of \(versesCount)").localizedDigits)
                } else {
                    Text(verbatim: " ")
                }
            }
            .font(.caption.weight(.semibold).monospacedDigit())
            .foregroundStyle(stageAccent)
            .lineLimit(1)

            HStack(spacing: 4) {
                stepButton("chevron.left", label: "Previous Ayah", action: previous)

                AyahLensRule(
                    clock: clock,
                    spans: spans,
                    duration: duration,
                    versesCount: versesCount,
                    isPlaying: isPlaying,
                    accent: stageAccent,
                    seek: seek,
                    previous: previous,
                    next: next
                )
                .frame(height: 44)

                stepButton("chevron.right", label: "Next Ayah", action: next)
            }
            .padding(.horizontal, 8)
        }
        .disabled(spans.isEmpty)
        .environment(\.layoutDirection, .leftToRight)
    }

    private func stepButton(_ symbol: String, label: LocalizedStringKey, action: @escaping () -> Void) -> some View {
        Button {
            TilawaHaptics.impact(.light)
            action()
        } label: {
            Image(systemName: symbol)
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(Theme.stageSecondaryLabel)
                .frame(minWidth: 44, minHeight: 44)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(label)
    }
}

private struct AyahLensRule: View {
    @ObservedObject var clock: PlaybackClock
    let spans: [AyahSpan]
    let duration: Double
    let versesCount: Int32
    let isPlaying: Bool
    let accent: Color
    let seek: (Double) -> Void
    let previous: () -> Void
    let next: () -> Void

    @State private var drag: (from: Double, to: Double?)?
    @StateObject private var hold = SeekHold()

    private let lineY: CGFloat = 24
    private let fade: CGFloat = 24

    var body: some View {
        GeometryReader { geo in
            let width = geo.size.width
            let pps = Double(scale(width))
            TimelineView(.animation(minimumInterval: max(1.0 / 30, 1 / pps), paused: !isPlaying || drag?.to != nil || pps <= 5)) { timeline in
                rule(at: shownTime(at: timeline.date), width: width)
            }
            .contentShape(Rectangle())
            .gesture(scrub(width: width))
        }
        .onChange(of: clock.elapsed) { _, elapsed in
            hold.update(elapsed)
        }
        .accessibilityElement()
        .accessibilityLabel("Ayah")
        .accessibilityValue(ayahValue)
        .accessibilityAdjustableAction { direction in
            direction == .increment ? next() : previous()
        }
    }

    private func shownTime(at date: Date) -> Double {
        min(max(drag?.to ?? hold.time ?? clock.position(at: date, playing: isPlaying), 0), max(duration, 1))
    }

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

    private func rule(at time: Double, width: CGFloat) -> some View {
        canvas(time: time, width: width)
            .mask(fadedEnds)
            .overlay {
                Medallion(
                    ayah: spans.index(at: time).flatMap { time < spans[$0].end ? spans[$0].ayah : nil },
                    accent: accent
                )
                .position(x: width / 2, y: lineY)
            }
    }

    private func canvas(time: Double, width: CGFloat) -> some View {
        let pps = scale(width)
        return Canvas { context, size in
            let mid = size.width / 2
            let y = lineY
            func x(_ seconds: Double) -> CGFloat { mid + CGFloat(seconds - time) * pps }
            func dot(at dx: CGFloat, read: Bool) {
                let color = read ? accent : Color.white.opacity(0.55)
                context.fill(Path(ellipseIn: CGRect(x: dx - 1.7, y: y - 1.7, width: 3.4, height: 3.4)), with: .color(color))
            }
            func band(_ span: AyahSpan, _ color: Color) {
                let rect = CGRect(x: x(span.start), y: y - 6, width: CGFloat(span.end - span.start) * pps, height: 12)
                context.fill(Path(roundedRect: rect, cornerRadius: 6), with: .color(color))
            }

            if let i = spans.index(at: time), time < spans[i].end {
                band(spans[i], accent.opacity(0.14))
            }

            let first = spans.first?.start ?? 0
            let start = max(x(first), -2)
            let end = min(x(duration), size.width + 2)
            if start < end {
                var line = Path()
                line.move(to: CGPoint(x: start, y: y))
                line.addLine(to: CGPoint(x: end, y: y))
                context.stroke(line, with: .color(Color.white.opacity(0.24)), lineWidth: 1)
                if start < mid {
                    var read = Path()
                    read.move(to: CGPoint(x: start, y: y))
                    read.addLine(to: CGPoint(x: min(mid, end), y: y))
                    context.stroke(read, with: .color(accent), lineWidth: 1.8)
                }
            }
            if first > 0.5 { dot(at: x(first), read: x(first) <= mid) }

            let reach = Double(mid / pps) + 1
            var i = spans.index(at: time - reach) ?? 0
            while i < spans.count, spans[i].start <= time + reach {
                let span = spans[i]
                i += 1
                let ex = x(span.end)
                let read = ex <= mid
                dot(at: ex, read: read)
                if CGFloat(span.end - span.start) * pps >= 20 {
                    let label = Text(span.ayah.localizedString)
                        .font(.system(size: 9, weight: .semibold).monospacedDigit())
                        .foregroundColor(read ? accent : Color.white.opacity(0.58))
                    context.draw(label, at: CGPoint(x: ex, y: y - 12))
                }
            }
        }
    }

    private func scrub(width: CGFloat) -> some Gesture {
        DragGesture(minimumDistance: 0)
            .onChanged { gesture in
                let from = drag?.from ?? clock.elapsed
                let dx = gesture.translation.width
                let moved = drag?.to != nil || abs(dx) > 4
                let limit = max(duration, 1)
                drag = (from, moved ? min(max(from - Double(dx / scale(width)), 0), limit) : nil)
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
        if point.y < lineY - 4,
           let numbered = spans.first(where: { abs(width / 2 + CGFloat($0.end - time) * pps - point.x) <= 12 }) {
            return numbered.start
        }
        return spans.index(at: tapped).map { spans[$0].start } ?? 0
    }

    private var ayahValue: Text {
        guard let ayah = clock.ayah else { return Text(verbatim: clock.elapsed.clockTime) }
        return Text(verbatim: String(localized: "Āyah \(ayah) of \(versesCount)").localizedDigits)
    }
}

private struct Medallion: View {
    let ayah: Int32?
    let accent: Color

    var body: some View {
        ZStack {
            Ellipse()
                .fill(RadialGradient(
                    stops: [
                        .init(color: Theme.stageTop, location: 0),
                        .init(color: Theme.stageTop, location: 0.62),
                        .init(color: Theme.stageTop.opacity(0), location: 1),
                    ],
                    center: .center,
                    startRadius: 0,
                    endRadius: 21
                ))
                .frame(width: 44, height: 36)
            ZStack {
                Octagram().fill(Color(hex: 0x101113))
                Octagram().stroke(accent, lineWidth: 1.2)
                Circle().stroke(accent.opacity(0.45), lineWidth: 1).frame(width: 16, height: 16)
                if let ayah {
                    Text(ayah.localizedString)
                        .font(.system(size: 8.5, weight: .bold).monospacedDigit())
                        .tracking(-0.25)
                        .foregroundStyle(accent)
                }
            }
            .frame(width: 26, height: 26)
        }
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

private extension Array where Element == AyahSpan {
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

private struct Octagram: Shape {
    var layoutDirectionBehavior: LayoutDirectionBehavior { .fixed }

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
