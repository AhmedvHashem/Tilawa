# Tilawa project memory

Start with [agent instructions](../AGENTS.md) for permissions, build commands and verification. The two specifications define current requirements. Consult the plans for task progress and dated evidence.

| Question | Where to read and update |
|---|---|
| What should listeners experience? | [Product specification](PRODUCT.md), including [v1 scope](PRODUCT.md#version-1-feature-list), [later features](PRODUCT.md#later-features) and the [acceptance journey](PRODUCT.md#version-1-acceptance-journey) |
| How should it work across platforms? | [Architecture](TECH.md), including [platform stacks](TECH.md#platform-stacks) and [definition of done](TECH.md#definition-of-done-for-a-feature) |
| Which tasks and dependencies remain? | [Product increments P0–P11](PRODUCT_PLAN.md) and [technical phases T0–T8](TECH_PLAN.md) |
| What alternatives were explored? | [Research snapshots](research/) on audio sources and Quran text display. Verify dated provider data before using it. |

## Platform status

As of 2026-12-12, macOS defines the reference experience. Desktop parity is complete across macOS, Windows and Linux. The mobile apps still need their native v1 journeys.

| Target | Evidence and remaining work |
|---|---|
| macOS | [T3](TECH_PLAN.md#t3--finish-the-canonical-macos-v1-slice) tracks reference captures, materials, contrast and accessibility. |
| Windows | [T6](TECH_PLAN.md#t6--implement-windows-v1) tracks clean MSIX installation. |
| Linux | [T7](TECH_PLAN.md#t7--implement-linux-v1) records the installed Flatpak journey on Wayland and X11. |
| Android | [T4](TECH_PLAN.md#t4--implement-android-v1) covers Compose, Media3 and compact and expanded layouts. |
| iOS | [T5](TECH_PLAN.md#t5--implement-ios-v1) covers SwiftUI, Kotlin interop and the iPhone and iPad journeys. |

Keep phase IDs stable. Record a test result with its date, platform and scope. When evidence changes, update the relevant plan and link to it from here if the platform status changes.
