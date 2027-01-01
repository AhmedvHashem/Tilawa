import Shared
import SwiftUI

/// A saved recitation's reciter, riwayah and recording, as Favorites and
/// collections list them.
struct RecordingColumns: View {
    let recording: SurahRecording
    let isAvailable: Bool

    @EnvironmentObject private var catalog: Catalog

    var body: some View {
        // An import has no riwayah or recording to name, so its reciter takes their room
        // and still starts where the other rows' reciters do.
        let spans = recording.importId != nil && isAvailable
        let spanned = SurahColumns.riwayah + SurahColumns.recording + 2 * SurahColumns.spacing
        // The surah column takes its room first; the reciter keeps enough to read.
        ReciterName(recording: recording)
            .font(.system(size: 12))
            .foregroundStyle(Theme.labelSecondary)
            .frame(minWidth: 60 + (spans ? spanned : 0), maxWidth: .infinity, alignment: .leading)
        if !spans {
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
}
