# Optional worker parsing and resource upload scheduling

Optional [worker cache preparation and finer upload stages](StagedLoading.md) now extend these controls through two separate default-off flags. Descriptions and measurements below retain their original flag settings.

V3 cold catalogs and imported density preparation are now described in [StellarWorkerLoading.md](StellarWorkerLoading.md).

Optional [cold numeric generation](ColdLoading.md) now extends this mode through a separate default-off flag. The descriptions and measurements below apply when that flag is omitted.

This extends [BackgroundLoading.md](BackgroundLoading.md) without changing the default loading path, renderer appearance, random sampling, coefficients, file formats or cache identity rules. Both new flags default to **false** and require `backgroundLoading = true`. They can be enabled independently.

Install **one** global `GalacticDiskCacheSettings` node. Rename [ExampleTypedLoading.txt](../GalacticDisk/ExampleTypedLoading.txt) to `.cfg` in `GameData/PersonalPatches`, replacing any previous global cache settings file. Per-definition persistence remains independent: top-level `cacheToDisk = true` for particles/V1/V2, or `PhysicalGalaxy/cacheToDisk = true` for V3. Existing template patches remain usable; source system configs need no edits.

```java
GalacticDiskCacheSettings
{
    maxDiskMiB = 4096
    pruneOnStartup = true
    backgroundLoading = true
    backgroundTypedParsing = true
    scheduleTextureUploads = true
    prefetchMiB = 512
    uploadBudgetMilliseconds = 4
}
```

## Worker parsing

With `backgroundTypedParsing`, the existing single FIFO worker verifies each file and decodes its numeric records into typed arrays and data records. All six formats are supported: V3 global/local physical fields and illumination, V3 weighted stellar catalogs, legacy clouds, seeded legacy stars, V2 structure maps, and seeded particle/ring records. The synchronous path uses the same record validators. Corrupt or incompatible records are rejected through the normal regeneration fallback.

The main thread captures settings snapshots, paths and digests before queuing work. Worker parsing constructs numeric structs and plain records; it never creates Unity objects, grids, textures, meshes or materials, or accesses Unity's random state. Classic unseeded particle galaxies still force synchronous loading of the whole batch to preserve global random behavior. `useParticleSeed` remains an explicit opt-in that selects a different seeded realization.

`prefetchMiB` now covers estimated retained typed records as well as live raw payloads in the same shared FIFO budget. Reservations are made before typed parsing and released as records transfer to the renderer, are discarded, or are cancelled. An oversized record bypasses the worker before allocation and restores normally. Recycled raw chunks are dropped before typed allocation. Temporary decoding buffers, snapshots, record/container overhead beyond estimates, transferred renderer arrays, queued upload buffers, imported data and native graphics memory are additional. This is **not a total RAM limit**. Zero disables read-ahead and worker parsing while retaining scheduled creation.

The loader waits for a disk's first request before constructing it. Other requests that are not ready when needed fall back to normal synchronous reads to avoid blocking or a budget deadlock. Shared resources may make some requests unnecessary; they are discarded. Consequently, enabling parsing does not guarantee that every cache record is parsed on the worker.

## Upload scheduling

With `scheduleTextureUploads`, each disk records its large texture and stellar mesh uploads while being constructed. The main-thread coroutine drains these tasks according to `uploadBudgetMilliseconds`, yielding between textures and mesh batches. V3 global/local radiation and density textures, stellar partition textures and stellar meshes are included. Legacy cloud/structure textures and cached or uncached star/particle meshes use the same queue. V3 stellar vertex buffer preparation also runs per queued mesh batch. Tiny proxy geometry and placeholder resources still initialize immediately.

Unity resource creation and every native upload stay on the main thread. One texture's `SetPixels`/`Apply`, or one mesh batch, remains atomic and can exceed the budget. Legacy mesh buffer preparation still occurs during disk construction. Cold physical generation, model/key preparation, cache pruning, merger construction and final batch activation can also cause pauses. This is a cooperative frame budget, **not a hard frame-time guarantee**, and does not reduce shader rendering cost.

Each disk's queue finishes before the next disk is built. The entire initial batch remains hidden until all independent disks and mergers are ready. Non-game scenes pause draining; cancellation drops pending closures before releasing staged resources. Destroyed targets are skipped. Upload failure discards the affected staged disk through the normal error path. External consumers acquiring shared resources outside a capture flush pending uploads synchronously, so they cannot draw incomplete shared meshes or textures; that exceptional flush can exceed the budget.

## Reproduction and limits

`Tests/Run-UnityChecks.ps1 -TypedParsing -HarnessPath <new empty directory>` checks actual numeric files for all six formats against synchronous records, distinct worker identity, local radiation/associations, invalid coefficients, wrong DTO type fallback, oversized reservations and blocked-worker cancellation. It also exercises real texture/mesh uploads, external flush, destroyed targets, cancellation and injected failure cleanup.

Run `-TypedLoading` in a separate harness for mixed V1/V2/V3/seeded-particle/ring creation with both flags enabled. The same synchronous reference is used for exact HDR comparison. Hidden publication, scene pause/resume, real native scene/asset unload survival, pending-upload cancellation, reload, empty batches and classic RNG fallback are covered. `-BackgroundReader` and `-BackgroundLoading` retain coverage of the original raw-buffer scheduling mode. Unity rendering and resource operations are native; KSP APIs are test substitutes.

`BackgroundLoadingBenchmark.Cold`, `.SyncWarm`, `.BackgroundWarm` and `.TypedWarm` can be run in separate Unity processes with identical compiled source. The fixture contains 128 analytic V2 spheroids with 2000 stars each, distinct seeds and one shared test body anchor. No cameras render; the bundle is loaded before timing. Reports distinguish elapsed batch time, yielded frames, observed editor-update gaps, actual typed restores and scheduled uploads. These measurements are not live KSP FPS estimates.

Remaining loading work includes moving cold numeric bakes off the main thread, finer scheduling within an individual large resource, final activation scheduling, and merger-specific read-ahead. This feature does not change the remaining physical approximations described in the V3 guides.

## Local measurements

One Unity 2019.4.18f1/D3D11 run produced the results below. These are individual observations, not statistical estimates or KSP frame rates. Each workload used separate cold/warm processes with identical compiled source; warm runs verified every payload hit. Shaders were preloaded and no cameras rendered.

| Fixture | Mode | Batch ready | Largest editor-update gap | Peak read-ahead reservation |
| --- | --- | --- | --- | --- |
| 128 V2 spheroids | Synchronous | 1.5732 s | 1.5731 s | 0 MiB |
| 128 V2 spheroids | Raw scheduler | 1.3247 s | 0.5252 s | 7.563 MiB |
| 128 V2 spheroids | Typed + resource scheduling | 1.7390 s | 0.7720 s | 0.727 MiB |
| 5 V3 volumes | Synchronous | 0.9009 s | 0.9008 s | 0.000 MiB |
| 5 V3 volumes | Raw scheduler | 0.8456 s | 0.2453 s | 39.500 MiB |
| 5 V3 volumes | Typed + resource scheduling | 0.7380 s | 0.2582 s | 8.214 MiB |

The simple-spheroid workload is slower with both new options than with the original raw scheduler in this run. Its 128 records did parse on the worker and its 128 mesh uploads were queued. For these small layouts, worker parsing/resource scheduling is not a demonstrated speed improvement; the original scheduler remains useful.

The V3 workload has five distinct 64x32x64 physical grids, each with a 16-cubed local dust grid, six-direction 4-cubed global/local illumination, and 2000 sampled stars. It restored all ten payloads; six were ready as typed worker results, four used the normal fallback. All 45 resource uploads were queued. Elapsed loading improved by about 13% versus the raw scheduler in this run; the largest pause did not improve. Atomic resource creation, model preparation, editor/GC overhead and activation still matter. These are modest benchmark grids, not maximum-quality Milky Way settings. Read-ahead reservations exclude transferred arrays, temporary buffers and native resources; lower reservations do not establish lower total process RAM.

For reproduction, `TypedVolumeBenchmark.Cold`, `.SyncWarm`, `.RawWarm` and `.TypedWarm` run the V3 fixture in separate Unity processes. The original `BackgroundLoadingBenchmark` methods run the spheroids. No benchmark outcome is a guarantee that a particular KSP installation will load faster or avoid stalls.
