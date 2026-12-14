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

## Platform status

As of 2026-12-13 the three desktop previews share the established macOS feature set. See [desktop listening checks](verification/parity.md#desktop-listening-checks) and [isolated desktop checks](verification/parity.md#isolated-desktop-checks) for restart, offline, accessibility and packaging results. Android and iOS have catalog prototypes. See the [platform matrix](verification/parity.md#platform-matrix) for the remaining checks.

Keep phase IDs stable. Update the specifications when behavior or ownership changes, the plans when tasks change, and the evidence log after testing. A roadmap proposal alone never expands v1.
