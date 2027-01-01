# Tilawa project memory

Start with [agent instructions](../AGENTS.md) and the [setup runners](../setup/SETUP.md). For platform readiness see [Platform status](#platform-status).

| Question | Source of truth |
|---|---|
| What should listeners experience? | [Product](PRODUCT.md) · [v1 scope](PRODUCT.md#version-1-feature-list) · [acceptance journey](PRODUCT.md#version-1-acceptance-journey) |
| Which layer owns a behavior? | [Architecture](TECH.md) · [platform stacks](TECH.md#platform-stacks) · [definition of done](TECH.md#definition-of-done-for-a-feature) |
| How do we align the five codebases? | [Port assessment, feature layout and migration plan](PORT_ALIGNMENT_PLAN.md) |
| What comes next? | [Roadmap](ROADMAP.md) |
| What remains to implement? | [Product increments P0–P11](PRODUCT_PLAN.md) · [Technical phases T0–T8](TECH_PLAN.md) |
| Why these constraints? | [Listening first](decisions/listening-first.md) · [Native platforms](decisions/native-platforms.md) · [Privacy](decisions/privacy.md) · [Timing compatibility](decisions/timing-compatibility.md) |
| What has been verified? | [Parity and evidence](verification/parity.md) · [Release checklist](verification/release-checklist.md) |
| What alternatives were explored? | [Research snapshots](research/). Recheck dated provider data before relying on it. |
| When does the user switch development machines? | [Between tasks](memory/task-host.md) |
| How do I test Android UI on the development Mac? | [Use the APK simulator for app UI checks](memory/android-ui-simulator.md) |
| What does the user test after a major change? | [Release installs on every platform, left open](memory/release-installs.md) |
| How are icon buttons shaped on Windows? | [Round, 32 across, in the title bar and pane headers](memory/windows-round-buttons.md) |

## Platform status

As of 2026-12-16, all five native apps implement the v1 listening journey. The [next milestone](ROADMAP.md#committed-for-v1) is to verify feature parity (P11) and installed release packages (T8).

- **macOS, Windows and Linux** ship desktop previews. macOS remains the reference for playback, recording selection and resume. See the [desktop checks](verification/parity.md#isolated-desktop-checks) for packaging and recovery results.
- **Android and iOS** have working development builds with browsing, playback, queues and a persistent library. [PR #29](https://github.com/AhmedvHashem/Tilawa/pull/29) merged both apps. Device testing, diagnostics checks and release signing remain open.

The [read-along reader](research/quran-text-reader.md) is built on all five platforms (2026-12-25) and has [open checks](research/quran-text-reader.md#7-check-parity-and-close).

[Offline downloads](../design/offline-downloads.md) are built on all five platforms and [YouTube import](../design/youtube-import.md) on the three desktops, on the `feat/offline-downloads` branch (2026-12-28). Import stays desktop only. The [plan](PRODUCT_PLAN.md#p9--offline-downloads-and-storage) lists the open checks.

Spoken screen-reader feedback was confirmed on all five platforms. The [platform matrix](verification/parity.md#platform-matrix) lists the evidence and remaining checks for each target.

Keep phase IDs stable. Update the specifications when behavior or ownership changes, the plans when tasks change, and the evidence log after testing. A roadmap proposal alone never expands v1.
