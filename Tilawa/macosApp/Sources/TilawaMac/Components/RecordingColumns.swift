import Shared
import SwiftUI

/// A saved recitation's reciter, riwayah and recording, as Favorites and
/// collections list them.
struct RecordingColumns: View {
    let recording: SurahRecording
    let isAvailable: Bool

    @EnvironmentObject private var catalog: Catalog

    var body: some View {
        // The surah column takes its room first; the reciter keeps enough to read.
        ReciterName(recording: recording)
            .font(.system(size: 12))
            .foregroundStyle(Theme.labelSecondary)
            .frame(minWidth: 60, maxWidth: .infinity, alignment: .leading)
        Text(catalog.riwayahShortName(of: recording))
            .font(.system(size: 12))
            .foregroundStyle(Theme.labelSecondary)
            .lineLimit(1)
            .frame(width: SurahColumns.riwayah, alignment: .leading)
        Group {
            if isAvailable {
                RecordingName(recording: recording)
            } else {
                Text("Unavailable")
            }
        }
        .font(.system(size: 12))
        .foregroundStyle(Theme.labelSecondary)
        .lineLimit(1)
        .frame(width: SurahColumns.recording, alignment: .leading)
    }
}
