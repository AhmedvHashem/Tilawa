import Shared
import SwiftUI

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
        .trackHover($isHovered)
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
                Text(catalog.reciterName(of: recording))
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
            } else if recording.importId == nil {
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
                Text(catalog.reciterName(of: recording))
            }
            // An import names its reciter alone: it has no recording or riwayah to name.
            if recording.importId == nil {
                Text(verbatim: "·")
                if let edition = catalog.edition(of: recording), let reciter = catalog.reciter(of: edition) {
                    NameLink(title: edition.recordingName) { navigator.openRecording(edition, of: reciter) }
                        .layoutPriority(1)
                } else {
                    Text(recording.displayStyle)
                }
            }
            if showsRiwayah, recording.importId == nil {
                Text(verbatim: "·")
                Text(catalog.riwayahShortName(of: recording))
            }
        }
        .lineLimit(1)
    }
}

extension View {
    /// The pointing-hand cursor over a link, where macOS offers it.
    @ViewBuilder
    func linkPointer() -> some View {
        if #available(macOS 15, *) { pointerStyle(.link) } else { self }
    }
}
