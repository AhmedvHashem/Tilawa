import Shared

/// Keep the recording chosen for this card stable between opening the menu and acting on it.
@MainActor
struct ReciterCardActions {
    let open: () -> Void
    let play: (() -> Void)?
    let isComplete: Bool

    init(reciter: Reciter, filtered: RecitationEdition?, preferred: @autoclosure () -> RecitationEdition?,
         navigator: Navigator, play: @escaping (RecitationEdition) -> Void) {
        open = {
            if let filtered { navigator.openRecording(filtered, of: reciter) }
            else { navigator.open(.reciter(reciter)) }
        }
        let edition = filtered ?? preferred()
        let count = edition?.availableSurahCount ?? 0
        isComplete = count == 114
        if let edition, count > 0 {
            self.play = { play(edition) }
        } else {
            self.play = nil
        }
    }
}
