# Timing compatibility

An edition can advertise timing even when an individual surah has no usable map. Matching the edition ID and audio folder rejects obvious mismatches. A provider can still replace audio at the same path. A stored revision used to protect resume does not by itself prove an immutable link between audio and timing.

## Existing v1 behavior

- Start the continuous stream independently of timing discovery. Use Verse Sync for edition capability and Full Audio when no compatible timing is advertised.
- Validate the selected surah’s map against the recording and expected ayah count. Reject missing, malformed, partial or overlapping maps. Keep the plain scrubber and playable audio on failure.
- Resolve the native media position using start-inclusive, end-exclusive intervals. Preserve repeated occurrences. Leave introductions and gaps unlabeled. Never advance an independent clock.

## Synchronized reading

Decided by the product owner on 2026-12-25. The reader highlights an āyah exactly when the player lens shows one. It uses the same validated map and the same native position, with no further verification. A wrong highlight is then never worse than the lens already is, and correcting a false lens position corrects the reader too. Check text edition and riwayah separately before displaying text. See the [reader research](../research/quran-text-reader.md#decisions).

## Before expanding timing behavior further

Require evidence tying the timing map to the exact audio revision, such as an immutable identifier or a verified checksum binding. Test a replaced file at an unchanged path. This applies to āyah-range repetition and to any timing use beyond the lens and the reader highlight. Add the same evidence to the reader if a provider is found replacing audio under a timing map. Preserve the existing lens during v1 and correct known false positions immediately.

See [T1](../TECH_PLAN.md#t1--stabilize-the-shared-v1-contract) and [validation history](../verification/parity.md#t1).
