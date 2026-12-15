# Optional worker cache preparation and finer upload stages

A later [separate-writer option](OverlapLoading.md) can overlap encoding with numeric generation. It defaults off; the descriptions and measurements below retain their original flag settings.

Two global preferences extend the existing background loader. Both default to **false**, so omitted settings retain the previous loading granularity. They do not change density, luminosity, opacity, sample counts, seeds, shader assets, geometry, vertex order or cache formats. Dynamic mergers remain deferred.

Install one `GalacticDiskCacheSettings` node. Rename [ExampleStagedLoading.txt](../GalacticDisk/ExampleStagedLoading.txt) to `.cfg` under `GameData/PersonalPatches`, replacing earlier global settings files. Per-definition persistence remains independent: top-level `cacheToDisk = true` for particles/V1/V2, or `PhysicalGalaxy/cacheToDisk = true` for V3. Source system templates need no edits.

```java
GalacticDiskCacheSettings
{
    maxDiskMiB = 4096
    pruneOnStartup = true
    backgroundLoading = true
    backgroundTypedParsing = true
    backgroundColdGeneration = true
    backgroundCacheWrites = true
    scheduleTextureUploads = true
    splitUploadStages = true
    prefetchMiB = 512
    uploadBudgetMilliseconds = 4
}
```

## Generated cache files

`backgroundCacheWrites` moves serialization, compression, payload hashing and file flushing of successfully worker-generated results onto the existing FIFO worker. Request paths, key digests and the per-file quota snapshot are captured on the main thread. Preparation uses file/numeric code only: it does not query Unity, resolve KSP paths, update global quota state or log from the worker.

The worker writes a unique private `.tmp` file containing the complete original header, compressed/plain records and checksum. A prepared result becomes ready only after that file is complete and closed. Consumption on the main thread then atomically moves/replaces the target and performs normal write accounting, recency and quota pruning. No serialization is repeated on consumption. Valid warm files do not need rewriting.

Expected preparation or publication failures leave the numeric result usable for rendering and use the existing warning path. Discarded or cancelled results remove their private files without publishing targets. Cancellation is checked during record writes and payload hashing. Some individual filesystem operations and compression finalization remain indivisible; the main thread does not join the worker during normal cancellation.

This control affects generated results delivered through the background reader. It requires `backgroundLoading`, and ordinary production generation currently comes from `backgroundColdGeneration`. Unsupported/missing/oversized/not-ready requests that fall back to main-thread generation retain ordinary main-thread cache writing. Definitions with persistence disabled keep their original path. Classic unseeded particle galaxies still force synchronous batch loading; particle cold generation retains its current random-state behavior.

Private files require additional temporary disk space while their numeric results await consumption. The ordinary quota covers completed generated caches and is enforced on publication; it is not a hard cap on all in-progress temporary files. Each prepared file is still checked against the captured file limit and format size ceiling. Prepared records remain charged to the existing prefetch reservation until transfer. Serialization buffers, model/scratch/transfer data, native resources and temporary disk bytes are additional; `prefetchMiB` remains a retained-record estimate, not a process RAM or disk-space cap.

## Native upload stages

`splitUploadStages` requires both `backgroundLoading` and `scheduleTextureUploads`. With it enabled, the main-thread queue may yield between a texture's `SetPixels` and `Apply`, and between mesh buffer preparation, vertex/color/UV assignment, index/bounds assignment and final upload. It covers V3 global/local/partition/radiation textures and point meshes, legacy cloud/structure textures, shared legacy meshes and uncached stable-particle/volumetric meshes.

The same resource objects, data arrays, property order, mesh batches and indices are used. The initial batch stays hidden until its queues and merger construction are complete. Cancellation drops pending closures before releasing staged native resources. A failed stage clears the affected queue through the existing disk error path. External consumers acquiring shared resources flush pending stages before using them.

With the flag omitted, these steps coalesce into one task per resource as before; outside a capture they execute immediately. All Unity calls and V3 point-buffer preparation stay on the main thread. Legacy/particle CPU buffer construction still occurs during renderer preparation. Each individual native call, CPU buffer batch, texture creation, metadata operation, atomic publication/pruning step, merger build or final activation can exceed the budget. The scheduler cannot divide a single large Unity 3D upload into smaller GPU transfers. More stages can add overhead or increase elapsed loading time.

`uploadBudgetMilliseconds` remains cooperative, not a hard frame-time guarantee. Progress diagnostics count executed upload **steps**, rather than unique resource objects when splitting is enabled. `LastPreparedWrites` counts worker-prepared files consumed for publication; a final publication failure can still prevent a completed target.

## Validation and reproduction

`Tests/Run-UnityChecks.ps1 -StagedLoading -HarnessPath <new empty directory>` compares complete output bytes for all six compressed/plain cache formats against synchronous writing. It verifies worker identity, absence of publication before consumption, no repeated serialization on consume, failure/quota/publication fallback, cancellation and removal of ready/partial temporary files. Actual Unity texture/mesh tests cover stage order and exact data, default coalescing, external flush and failure cleanup.

Run `-StagedScene` in a separate clean harness for mixed V1/V2/V3/imported-field/seeded-particle/ring loading with both controls enabled. It retains exact synchronous HDR comparison, hidden batch publication, scene pause/resume, native scene/asset unload survival, pending-upload cancellation, temporary-file cleanup, reload and classic random-stream fallback. Unity resources/rendering are native; KSP APIs are substitutes.

`TypedVolumeBenchmark.ColdWorker`, `.WriteCold`, `.SplitCold` and `.StagedCold` run the same five-volume cold fixture in separate Unity processes with identical compiled source. These separate the two new controls from the prior cold worker. The fixture uses modest 64x32x64 global grids, 16-cubed local dust grids, six-direction 4-cubed global/local illumination, 2000 sampled stars per model, preloaded shaders, one test body anchor and no rendering cameras. It does not establish maximum-quality Milky Way or live KSP performance. Reports expose actual worker generations, prepared files, upload steps, elapsed loading, editor-update gaps and retained-record reservations.

Remaining loading work includes finer resource construction/CPU batch scheduling, main-thread metadata/key reduction, final activation and quota/pruning scheduling, and static merger-specific read-ahead. Remaining physical work includes richer local/stellar illumination, multiple scattering, thermal/ionization physics, calibrated populations/catalogs, fuller spectral/offline radiative-transfer support, larger static merger groups and physical tidal-tail attachment. Dynamic mergers remain deferred.

## Local observations

One Unity 2019.4.18f1/D3D11 comparison used separate processes with identical compiled source and empty selected fixture caches:

| Mode | Batch ready | Largest editor-update gap | Worker-prepared files consumed | Upload steps |
| --- | --- | --- | --- | --- |
| Prior cold worker | 1.4174 s | 0.3048 s | 0 | 45 |
| Worker cache preparation only | 1.9161 s | 0.1129 s | 10 | 45 |
| Split upload stages only | 1.4244 s | 0.3010 s | 0 | 110 |
| Both new controls | 1.8439 s | 0.1095 s | 10 | 110 |

Each mode generated all ten physical/catalog results on the worker. Preparing files on the same FIFO coordinator reduced the largest observed pause by about 63–64% in this run, while increasing elapsed loading by roughly 30–35%. The coordinator serializes preparation with further generation instead of overlapping main-thread encoding with that generation. Split uploads alone had little measured effect for these modest textures; its 110 steps still preserve the same 45 resources and image output. Both options remain off by default so users can choose responsiveness versus throughput based on their own workload.

These are individual observations, not statistical estimates, hard frame ceilings, maximum-quality Milky Way timings or live KSP frame rates. Headless yielded-frame counts are not game FPS. Editor/GC overhead, metadata, native resource creation and activation remain part of the observed gaps. Larger resources can behave differently; individual Unity calls still cannot be interrupted. Further write/generation overlap remains an optimization opportunity.
