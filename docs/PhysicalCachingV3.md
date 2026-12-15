# Persistent V3 field and stellar caches

Add `cacheToDisk = true` inside `PhysicalGalaxy`. It defaults to **false**; existing definitions keep their behavior. It changes loading, not physical coefficients, luminosity or display appearance. V1/V2 and particle generation are unchanged.

```java
PhysicalGalaxy
{
    cacheToDisk = true
    // Keep the rest of your existing physical model here.
}
```

[ExampleMilkyWayV3Cached.txt](../GalacticDisk/ExampleMilkyWayV3Cached.txt) is the complete spectral/local-ISM Milky Way with this flag enabled. [MilkyWayV3CachedOverride.txt](../GalacticDisk/MilkyWayV3CachedOverride.txt) is its optional visual-only ModuleManager override; rename it to `.cfg` and install **one** Milky Way override. Do not install the standalone example as a second disk. Original example files and the source RealGalacticSystems templates/config remain untouched.

## Saved data and correctness

The first load builds normally and writes losslessly compressed binary records under:

`<KSP>/GameData/GalacticDisk/PluginData/V3Cache/`

`.gdphysical` files contain global emission/extinction/scattering, angular illumination, local dust/radiation refinements and exact normalization values. `.gdstars` files contain weighted stellar samples, their assigned-light texture and per-population luminosities. These are explicit numeric records, not serialized executable objects. Meshes and GPU textures are recreated from the saved data; GPU allocations cannot survive a process restart.

Keys cover the physical/sampling settings and imported density contents through the existing cache keys. They also include Unity version and the compiled assembly's module identifier. Installing another DLL build conservatively invalidates old bakes. Exposure, artist fades, palettes, observer distance mapping and other display-only changes reuse the relevant physical data. Sampling changes can retain the physical bake while invalidating the stellar catalog. Cache files can move with the KSP installation when the DLL/Unity/input model remains identical.

Each file has a versioned header, expected key, compressed length and SHA256 checksum. The checksum is checked before allocating decoded arrays. Dimensions, finite values, sample indices/counts, direction vectors and population normalizations are validated against the current model. Decompression is bounded. Temporary files are published only after completing the write; an interrupted partial write cannot become a normal cache hit. Concurrent file access or a read-only installation can prevent saving, but do not prevent normal generation/rendering. Damaged, truncated or stale data is ignored and regenerated.

The original physical model and association placement metadata are still reconstructed, and complete decoded arrays still need disk I/O, decompression and GPU upload. A warm launch is not free. In-memory scene caching continues to retain the resulting meshes/textures across scene changes.

## Size and measured loading cost

In the original Unity 2019.4.18f1/D3D11 persistence test, the full detailed Milky Way produced **159.3 MiB** of compressed files. Cold generation plus saving took **79.6 s physical + 14.6 s stellar**. A fresh Unity process restored the same data in **15.9 + 4.8 s**, about 4.6 times faster in that run. GPU resources remained **373.1 MiB**, plus CPU/import/camera allocations. These figures predate the later [native checksum acceleration](ParticleCaching.md#records-ownership-and-limits); the full model was not retimed for that change. These are local harness timings, not guaranteed KSP startup times or FPS measurements. Runtime rendering cost is unchanged by persistence.

Caches are optional. The shared `GalacticDiskCacheSettings` policy now defaults to a **4096 MiB** compressed-disk budget and startup cleanup. Set `maxDiskMiB = 0` for unlimited storage. Oldest last-used generated files are evicted as needed; reads refresh recency, and locked files can delay eviction. Files larger than the whole budget remain uncached. Native textures in use are unaffected. See [the shared cache policy](LegacyCaching.md#disk-budget) and [ExampleCacheSettings.txt](../GalacticDisk/ExampleCacheSettings.txt). You can delete the generated `V3Cache` folder while KSP is closed; the next launch regenerates it. Keep source `.cfg`, `.gdd` and asset files. Do not package machine-generated caches as mod source or measured astronomical data.

## Reproduction

`Tests/Run-UnityChecks.ps1 -PhysicalPersistence -HarnessPath <new empty directory>` checks exact coefficients/samples, global/local lighting, normalization restoration, corrupt/truncated recovery, disabled-cache behavior and an unwritable-location fallback. It then starts a second Unity process to verify reuse after restart. `PhysicalPersistenceChecks.BenchCold` and `BenchWarm` provide the full example benchmark in the same harness, run in separate editor processes without changing the source files between them. Recompiling the harness correctly invalidates the previous key.

[V1/V2 volumetric persistence and shared legacy star meshes](LegacyCaching.md) and [particle-mode persistence with optional isolated seeding](ParticleCaching.md) are now available through independent top-level preferences. Optional [background file verification/decompression and scheduled initial creation](BackgroundLoading.md) use a separate global setting. Optional [worker typed parsing and scheduling between textures/mesh batches](TypedLoading.md) now extend that path. Optional [cold numeric generation](ColdLoading.md) now supports procedural V3 physical fields. [Cold catalog/imported-field preparation](StellarWorkerLoading.md) is now supported by the same optional cold-generation flag. Finer within-resource/write/activation scheduling and offline radiative-transfer import remain future work.
