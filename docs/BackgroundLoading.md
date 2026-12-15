# Optional background cache reads and scheduled initial creation

Optional [cold numeric generation](ColdLoading.md) is available separately. Optional worker parsing and resource scheduling are documented in [TypedLoading.md](TypedLoading.md). The descriptions below apply when those two additional flags are omitted.

The default remains eager, synchronous loading. To enable the optional scheduler, install **one** global cache settings node; [ExampleBackgroundLoading.txt](../GalacticDisk/ExampleBackgroundLoading.txt) supplies it. Rename that example to `.cfg` in `GameData/PersonalPatches`, replacing any other `GalacticDiskCacheSettings` node rather than adding a duplicate.

```java
GalacticDiskCacheSettings
{
    maxDiskMiB = 4096
    pruneOnStartup = true
    backgroundLoading = true
    prefetchMiB = 512
    uploadBudgetMilliseconds = 4
}
```

Per-disk cache preferences remain independent. Enable top-level `cacheToDisk` for particle/V1/V2 definitions, or `PhysicalGalaxy/cacheToDisk` for V3. The previous optional cache patches remain usable and source templates need no edits. The global scheduler never changes celestial-body properties, KSP star positions, orbits, SOIs, stock Sun or Singularity.

## Work and visibility

All independent definitions are queued immediately at the initial scene load, without waiting for a camera, angular size or proximity. One FIFO worker reads existing numeric files, verifies their normal SHA256/key/header checks and decompresses them into bounded, reusable 64 KiB buffers. Unity version, application root and cache identity are captured on the main thread before worker use. The worker performs file/numeric work only; typed record validation/parsing, Unity objects, mesh construction and texture uploads remain on the main thread.

Disk creation yields between complete disks according to `uploadBudgetMilliseconds`. It is a **cooperative budget**, not a hard per-frame ceiling. A complete large renderer, cold numeric bake, texture upload, key/import preparation, startup cache pruning or final batch activation can take longer. Missing, oversized or unavailable prefetched entries retain synchronous loading/generation. Later entries that are not ready when a renderer needs them also fall back synchronously instead of blocking on the worker or deadlocking over the memory budget.

The staging batch remains hidden until independent disks are complete and merger definitions have been processed. Existing session-cached resources continue surviving scene transitions. During initial preparation, non-game scenes pause disk creation; returning to Space Center, Flight or Tracking Station resumes it. Cancelled/destroyed managers stop the reader, discard staged resources and release the visibility hold. Reloading definitions first cancels an unfinished batch. Load/Apply/Remove controls wait for the initial batch to finish, while field/text editing remains available. The toolbar shows progress.

Merger construction still happens on the main thread after the independent definitions, using their existing code. Merger-only cache keys are not included in initial read-ahead. This increment does not move cold physical generation or typed numeric-array construction onto the worker, and it does not slice a single renderer into smaller upload tasks. Shader/ray rendering cost is unchanged.

## Randomness and unchanged defaults

`backgroundLoading` defaults to **false**. Every existing definition keeps its original load/render path when the new setting is omitted.

Classic galaxy Particles mode uses Unity's shared random stream. Yielding between definitions could let other systems advance that stream at different times. If any available galaxy definition in the batch uses that classic path, the loader retains **one synchronous batch**, even when background loading is requested, and logs the reason. Explicitly opt those particle galaxies into `useParticleSeed = true` if you want reproducible seeded layouts and scheduled creation; that changes their procedural random realization as documented in [ParticleCaching.md](ParticleCaching.md). Particle rings and volumetric modes already use deterministic seeds. No global random state is accessed by the file worker.

## Memory and failure handling

`prefetchMiB` defaults to **512**, accepts 0–4096, and limits live decoded read-ahead buffers shared by the FIFO reader. Released buffers are recycled during the load. Zero disables read-ahead while retaining scheduled creation. Small I/O/decompression buffers, descriptors, parsed arrays, imported data and all native graphics resources are additional. It is not a total process-RAM limit.

An entry that cannot fit the read-ahead budget is discarded from the reader and loaded normally. Raising the budget can help large detailed V3 fields at the cost of more temporary memory. A single FIFO worker, ordered consumption and explicit discard of skipped/shared entries avoid workers holding each other's memory reservations. Cancellation wakes memory waits and is checked during file reads/decompression. No main-thread join is used in production shutdown.

The disk quota still covers all six file formats. Completed reads refresh recency on the main thread; ready prefetched data remains valid if its source file is later evicted. Corrupt data is rejected and regenerated. Expected missing/read/format errors reach the main thread through the ordinary cache fallback. Keys and file format are unchanged; new DLL builds still conservatively invalidate previous keyed files. See [LegacyCaching.md](LegacyCaching.md) and [PhysicalCachingV3.md](PhysicalCachingV3.md).

`uploadBudgetMilliseconds` defaults to **4**, must be finite, greater than zero and no more than 1000. Invalid or duplicate global settings warn and use defaults. These controls do not alter any visual density, luminosity, color, opacity or sampling coefficients.

## Validation and measured costs

`Tests/Run-UnityChecks.ps1 -BackgroundReader -HarnessPath <new empty directory>` checks exact data across all six compressed/plain formats, chunk boundaries, worker identity/main-thread typed callbacks, bounded/recycled memory, disabled/oversized fallback, absent/corrupt files, skipped/shared requests, blocked-worker cancellation and invalid settings.

`-BackgroundLoading` in a separate new harness checks V1/V2/V3, seeded particles and rings as one batch. It compares actual synchronous/scheduled HDR images exactly, verifies hidden staging, pause/resume, native resource survival through real Unity scene/asset unload, classic RNG fallback, cancellation, reload and empty batches. KSP APIs are explicit substitutes; Unity objects/rendering/unloads are native.

`BackgroundLoadingBenchmark.Cold`, `.SyncWarm` and `.BackgroundWarm`, run in separate Unity processes with identical compiled source, measure 128 analytic V2 spheroids with 2000 stars each and distinct seeds. They share one test body anchor, have no rendering cameras and import the shader bundle before measurement. In the local Unity 2019.4.18f1/D3D11 run, synchronous warm loading took **1.784 s** in one blocking call; scheduled warm loading completed in **1.362 s** across 129 yielded frames. The largest observed editor-update gap fell from **1.784 s to 0.429 s**. All 128 layouts restored from disk; peak read-ahead buffers were **7.563 MiB** under a 16 MiB benchmark budget. Editor/GC overhead and atomic publication are included in observed gaps; these are not KSP FPS or total-scene-load estimates. Real frame-rate limits can increase scheduled elapsed time.

Background read-ahead and scheduling improve responsiveness; they do not promise a hitch-free or universally faster load. Large cold bakes, typed decoding, individual uploads, merger construction and batch activation remain limitations of this original scheduling mode; the additional opt-in controls in [TypedLoading.md](TypedLoading.md) address typed decoding and scheduling between resources.
