# V1 release checklist

Use one copy per release candidate. Record results in [parity evidence](parity.md) with links to the build and artifacts. P11 covers product parity and T8 covers installed packages. An unchecked item needs evidence before release.

## Per installed application

- [ ] Run the [13-step acceptance journey](../PRODUCT.md#version-1-acceptance-journey) and [regression scenarios](parity.md#regression-scenarios) in English and Arabic.
- [x] Exercise native background playback, interruptions, media controls, queue edits, rapid selection, cancellation, unavailable recordings and retry.
- [ ] Verify offline access to saved history and collections, restart persistence, safe resume and cross-process document reads.
- [x] Check the native screen reader, keyboard or touch, focus, increased contrast, scaling, RTL and left-to-right transport.
- [ ] Verify diagnostics refusal and withdrawal, inspect permitted payloads, and check that builds without a destination omit the prompt.
- [ ] Validate package architecture, bundled content integrity, licenses, notices, absence of secrets and update behavior for the distribution channel.

## Across all five applications

- [ ] Attach results for macOS ARM64, Android compact and expanded, iPhone and iPad, clean Windows x64 MSIX and Linux x64 Flatpak on Wayland and X11.
- [ ] Compare catalog ordering, selected recording, availability, timing fallback, queue, resume, library and error meanings against the macOS reference.
- [ ] Review every [v1 requirement](../PRODUCT.md#version-1-feature-list) and [release gate](../PRODUCT.md#version-1-release-gates). Resolve all v1 gaps or document an explicit product scope change. No inactive future controls.
- [ ] Record the pinned Kotlin, NuGet generator and Gir.Core versions. Link results from [P11](../PRODUCT_PLAN.md#p11--five-platform-release-parity) and [T8](../TECH_PLAN.md#t8--cross-platform-parity-and-release-validation).

Check offline downloads on every target and YouTube import on the desktops against the open boxes in [P9](../PRODUCT_PLAN.md#p9--offline-downloads-and-storage). Reader font and rendering checks belong to [P5](../PRODUCT_PLAN.md#p5--read-along-reader). Bundled content integrity remains required in v1.
