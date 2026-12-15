# Optional overlap of generation and file preparation

`overlapCacheWrites = true` gives the existing background loader a separate FIFO file writer, allowing numeric generation/read-ahead to continue while a generated result is encoded. It defaults to **false** and requires both `backgroundLoading` and `backgroundCacheWrites`. Production cold generation normally also requires `backgroundColdGeneration` and per-definition persistence. Valid warm records retain their normal read path. Without worker cache writes, the new flag starts no writer and has no effect.

Use one global cache settings node. Rename [ExampleOverlapLoading.txt](../GalacticDisk/ExampleOverlapLoading.txt) to `.cfg` under `GameData/PersonalPatches`, replacing earlier global settings files. Use top-level `cacheToDisk = true` for particles/V1/V2 or `PhysicalGalaxy/cacheToDisk = true` for V3. Source system templates need no edits. `splitUploadStages` remains independent and is described in [StagedLoading.md](StagedLoading.md).

```java
GalacticDiskCacheSettings
{
    maxDiskMiB = 4096
    pruneOnStartup = true
    backgroundLoading = true
    backgroundTypedParsing = true
    backgroundColdGeneration = true
    backgroundCacheWrites = true
    overlapCacheWrites = true
    scheduleTextureUploads = true
    splitUploadStages = true
    prefetchMiB = 512
    uploadBudgetMilliseconds = 4
}
```

## Ownership and backpressure

The numeric coordinator still processes requests in FIFO order and publishes small physical normalization dependencies before moving on. Generated numeric arrays are handed to the writer without copying them. The file writer processes generated results in FIFO order; neither thread creates Unity objects, publishes completed targets, prunes quota state or logs cache warnings. The existing bounded numeric parallel loops can still use additional CPU threads.

Both coordinators share the existing `prefetchMiB` reservation. A record remains charged while it waits for encoding, is being encoded, or awaits main-thread consumption. The writer does not reserve another full record or wait for numeric budget. If generation fills the budget, it waits until consumers release records; completed encoding does not silently remove the charge. Zero prefetch starts neither worker. Scratch/model/serialization data, transferred arrays, native resources and private disk bytes remain additional costs; this is not a total process memory cap.

Records waiting for or undergoing encoding remain unavailable to consumers. After their private file is complete, main-thread consumption uses the existing atomic publication and quota/accounting path. It does not serialize again. V3 dependent catalog work can progress using normalization metadata while its physical result is being encoded. A plan waits for active writer dependencies even if later numeric production is budget-blocked: encoding needs no additional record reservation and can finish independently. When a numeric dependency really needs budget released, the existing consumption/fallback path remains available.

The initial batch stays hidden until resource queues and merger construction are ready. Cache bytes, field values, sample order, seeds, geometry, shader assets and renderer appearance are unchanged. No dynamic merger work is included.

## Cancellation, failure and limits

Pending encoding entries have one owner. Discarding one releases its arrays/reservation and the writer skips it. An active numeric or file operation retains ownership until it observes cancellation and performs cleanup. Both coordinators wake on cancellation; partial/ready private files are removed, and the main thread does not join them during normal shutdown or reload. Test-only joins use a shared timeout deadline for both threads.

Expected encoding failures preserve render data and report through the existing main-thread warning path. Unexpected encoding failures remain isolated to the affected cache result; later writer entries can continue. Atomic publication and its failure handling stay on the main thread. Private temporary files require additional disk space before publication; the completed-file quota is not a hard cap on all in-progress temporary files. Per-file size limits remain enforced.

An extra thread can increase CPU contention, scratch/native memory pressure or disk contention, particularly on machines with fewer cores. Overlap does not guarantee a faster total load or a shorter maximum pause. Main-thread metadata/key work, resource construction, native calls, publication/pruning, fallback generation/writes, merger construction and final activation remain possible stalls. Individual operations remain cooperative rather than bounded by a hard frame deadline. Particle cold generation and classic shared-random behavior retain their existing paths.

## Validation and reproduction

`Tests/Run-UnityChecks.ps1 -OverlapLoading -HarnessPath <new empty directory>` uses controlled events to prove that generation proceeds while encoding is deliberately blocked on a distinct writer. It verifies shared-budget bounds, queued discard, correct waiting for writer dependencies under numeric budget pressure, progress after parent consumption, simultaneous active cancellation, idle writer shutdown, rapid handoff, isolated encoding failure and disabled/zero-budget behavior.

Run `-OverlapCacheFiles` in another clean harness for the complete byte-identity and failure tests from [StagedLoading.md](StagedLoading.md), using the separate writer. All six compressed/plain formats, main-thread publication, no serialization on consume, preparation/quota/publication errors and cleanup of partial/ready files are covered. `-OverlapScene` compares mixed renderer HDR output exactly with both overlap and split stages enabled; it also checks hidden publication, scene pause/resume, real native scene/asset unload survival, cancellation, reload and classic random-stream fallback. Unity rendering/resources are native; KSP APIs are substitutes.

`TypedVolumeBenchmark.ColdWorker`, `.WriteCold`, `.StagedCold`, `.OverlapCold` and `.OverlapStaged` compare main-thread encoding, shared-worker encoding, shared-worker encoding with split uploads, separate-writer encoding and separate-writer encoding with split uploads. Run each in a separate Unity process with identical compiled source. The same modest five-volume fixture has 64x32x64 global grids, 16-cubed local dust, six-direction 4-cubed global/local illumination, 2000 sampled stars each, preloaded shaders, one anchor and no rendering cameras. It is not a maximum-quality Milky Way or live KSP FPS measurement.

## Local measurements

One run per mode in separate Unity 2019.4.18f1 processes, using identical compiled source and the fixture above. All ten field/catalog records were cold-generated in each run; the four worker-write modes prepared all ten files off the main thread.

| Cache encoding / resource uploads | Batch ready (s) | Largest observed editor-update gap (s) | Retained record peak (MiB) | Upload steps |
| --- | ---: | ---: | ---: | ---: |
| Main thread / coalesced | 1.4770 | 0.3067 | 32.855 | 45 |
| Numeric worker / coalesced | 1.9627 | 0.1144 | 14.355 | 45 |
| Numeric worker / split | 1.8878 | 0.1086 | 14.355 | 110 |
| Separate writer / coalesced | 1.4333 | 0.1139 | 30.782 | 45 |
| Separate writer / split | 1.4091 | 0.1172 | 30.782 | 110 |

With split uploads held constant, overlap shortened this batch by about 25%, while the largest observed gap increased from 109 to 117 ms. With coalesced uploads held constant, overlap shortened it by about 27%, with similar maximum gaps. More records accumulated during overlap, increasing the measured retained-record peak from 14.355 to 30.782 MiB, still within the same 64 MiB budget. All modes used identical numeric results. Split stages alone did not establish an improvement in the maximum gap in this fixture.

These are single local editor observations, not statistical guarantees or live KSP performance measurements. CPU/disk contention, higher resolutions, native uploads, final activation and camera rendering can change the result substantially. The example's 512 MiB reservation is a configurable choice, not the benchmark's budget or a cap on total memory. Benchmark and clean-project reports are included in the distribution's `Verification` folder.

Further work includes resource/CPU batch construction, metadata/key reduction, final activation and pruning scheduling, and static merger-specific read-ahead. Physical-model work remains richer local/stellar illumination, multiple scattering, thermal/ionization physics, calibrated populations/catalogs, fuller spectral/offline radiative-transfer support, larger static merger groups and physical tidal-tail attachment. Dynamic mergers remain deferred.
