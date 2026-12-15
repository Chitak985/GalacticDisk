# V3 cold catalogs and imported density preparation

A later [separate-writer option](OverlapLoading.md) can overlap encoding with numeric generation. It defaults off; the descriptions and measurements below retain their original flag settings.

Optional [worker cache preparation and finer upload stages](StagedLoading.md) now extend these controls through two separate default-off flags. Descriptions and measurements below retain their original flag settings.

The existing optional `backgroundColdGeneration = true` path now also prepares V3 stellar catalogs and imported density values on the FIFO worker. It still defaults to **false**, requires `backgroundLoading = true` and `PhysicalGalaxy/cacheToDisk = true`, and introduces no new config values. Use the existing [ExampleColdLoading.txt](../GalacticDisk/ExampleColdLoading.txt) as the complete global settings example, replacing any earlier global cache settings file. Unity textures, meshes and uploads remain on the main thread. Existing V1/V2/V3 appearances, physical coefficients, sampling order, file formats and authored examples are unchanged. Dynamic mergers remain deferred.

## Dependent stellar sampling

A successfully decoded or generated physical result publishes only its population normalization arrays to a small shared sampling context. Catalog generation reconstructs the same numeric geometry, grid, associations and bounds, then uses those normalizations to generate deterministic positions, type/luminosity samples, caps and the sampled-light partition. The numeric-only constructor skips Unity resources, cache writes and mesh construction. The synchronous path uses the same kernels and retains its original behavior when background loading is disabled.

The sampling context is shared by physical cache identity within the initial batch. Different stellar seeds or sample counts can therefore use one physical result. It does not retain physical color arrays, imported density arrays or native resources. Catalog jobs preserve the existing luminosity partition, including light left unresolved after per-sample caps; sample counts and stellar colors are not changed by loading preferences.

For cold V3 definitions with sampled stars, initial creation now waits for both queued results while the memory budget permits. If the worker is waiting for earlier retained records to release budget, the loader may proceed so that the parent result can be consumed. Requests that remain unavailable then use normal synchronous fallback. Oversized or discarded physical requests leave catalog generation explicitly unavailable rather than recomputing the physical bake, blocking the main thread or waiting forever. Shared/skipped resources, missing dependencies, zero prefetch and insufficient budgets retain safe fallback behavior.

## Imported density arrays

The main thread validates the config snapshot and captures resolved GameData paths and SHA256 source identities. Cache keys use exactly those captured identities. The worker opens each source using the captured absolute path, checks its dimensions and length, verifies its identity, and validates every GDD1 value. It does not resolve KSP application paths or access scene objects. Cancellation is checked during hashing and array reads.

Procedural and imported cold physical bakes now use the same worker path. A warm physical result also prepares the matching import arrays on the worker when cold generation is enabled. Imported arrays travel transiently with the prepared physical result. The main renderer borrows those verified instances while constructing its model, then owns their ordinary managed references after the reader releases its result. It avoids a second full density-array read. The complete physical model remains usable for CPU density evaluation; imported data is not replaced with procedural density merely to save reconstruction work.

Import arrays are not serialized into the physical cache payload, so the existing file layout is unchanged. Retained-record reservations now include four bytes per imported cell for each configured dust component. The existing cap on total imported cells still applies. Metadata contexts, model/arm/association construction, cumulative placement distributions, scratch arrays, transferred records, cache writes and native resources are additional memory costs; `prefetchMiB` is not a process memory cap.

A source whose bytes change after capture is rejected by the worker. Its values cannot be published under the captured old cache identity. Main-thread key checks continue selecting current source identities, so changed/unavailable requests fall back through the existing path. Input files should remain stable during a load. Source fingerprints now use the existing native SHA256 provider with managed fallback; their bytes and cache identities are unchanged. Main-thread snapshot validation, small header reads and source fingerprinting still occur; this feature moves full array reads and the dependent numeric calculations rather than every filesystem operation.

## Validation and reproduction

`Tests/Run-UnityChecks.ps1 -StellarWorker -HarnessPath <new empty directory>` exercises procedural/imported cold fields, warm-field/cold-catalog and cold-field/warm-catalog combinations. It compares every physical coefficient, stellar sample, band luminosity, partition value and complete regenerated cache byte against synchronous results. Fixtures include warp, flare, rotated populations, associations and temperature/type mixtures with caps. It verifies worker import ownership through reader disposal, no worker-created textures/meshes, shared physical identities with multiple catalogs, missing/oversized dependency fallback, budget-blocked progress, waiting for active dependent work, changed-source rejection and real catalog cancellation.

The existing `-ColdLoading` mixed-scene check now includes an imported V3 definition and retains exact HDR comparison, hidden staging, pause/resume, native scene/asset unload survival, cancellation, reload and classic random-stream fallback. Unity resource/rendering operations are native; KSP APIs in the harness are substitutes.

`TypedVolumeBenchmark.Cold`, `.ColdScheduled` and `.ColdWorker`, in separate processes with identical compiled source, compare the same five-volume fixture. With sufficient budget, the cold-worker mode now verifies that all five physical fields and all five catalogs were generated on the worker. The fixture uses modest grids, 2000 sampled stars per model, one body anchor, preloaded shaders and no rendering cameras. It is not a maximum-quality Milky Way or live KSP FPS benchmark.

Remaining loading work includes finer scheduling of individual resources, cache writes and final activation, reducing main-thread metadata/key preparation, and static merger-specific read-ahead. Remaining physical work includes richer local/stellar illumination, multiple scattering, thermal/ionization physics, calibrated populations/catalogs, fuller spectral transport/offline radiative-transfer imports, larger static merger groups and automatic physical tidal-tail attachment. Dynamic merger work remains deferred.

## Local observations

One Unity 2019.4.18f1/D3D11 run, using three separate processes with identical compiled source and empty selected caches, produced:

| Mode | Batch ready | Largest editor-update gap | Peak retained-record reservation |
| --- | --- | --- | --- |
| Default synchronous | 1.8243 s | 1.8242 s | 0.000 MiB |
| Scheduled, cold worker off | 1.9607 s | 0.4829 s | 6.141 MiB |
| Scheduled, full V3 cold worker | 1.3957 s | 0.2955 s | 32.855 MiB |

The full-worker mode actually generated and consumed all ten results (five physical fields and five catalogs) and queued 45 resource uploads. In this run it finished about 29% sooner than scheduling without worker cold generation, and about 23% sooner than default synchronous loading. The largest observed update gap was about 0.30 s versus 0.48 s for scheduling alone. These are individual observations, not statistical estimates, hard frame-time ceilings, maximum-quality Milky Way timings or live KSP frame rates. The fixture contains no imported files, so it does not measure the imported-array improvement. Retained-record reservations exclude scratch/model/transferred/native memory and can briefly include reservations for absent files.

Independent SHA256 checks verified the native provider, managed fallback and unchanged identities. A separate 4 MiB checksum observation was 0.00910 s native versus 0.31225 s managed. This is a hashing measurement, not a full imported-galaxy load measurement. Imported-field cases separately verify exact values, source-change rejection and transfer of worker-read arrays to the main model.
