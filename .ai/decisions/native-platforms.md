# Native platforms

The five apps should agree on what plays, what is saved and how failures are understood. Kotlin Multiplatform owns those rules. Each operating system controls its own player lifecycle, media controls, interruptions, navigation and accessibility. A universal player or UI would put those responsibilities behind another abstraction.

Use macOS to establish behavior. For example, a phone can expand a compact player while a desktop keeps controls visible. Test the same outcomes through each platform’s own controls.

Move common decisions into the core as their journeys are built. Start with resume eligibility, then matching and recording selection during discovery, then queue ordering during collection work. Keep the exported API narrow. Retain one durable document store while it meets the library’s needs.

See [ownership boundaries](../TECH.md#shared-core-responsibilities), [interop rules](../TECH.md#interop-rules) and [target evidence](../verification/parity.md).
