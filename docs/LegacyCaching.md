# Persistent V1/V2 loading caches and shared meshes

Set `cacheToDisk = true` at the top level of a `GalacticDiskDefinition` or `GalacticDiskRingDefinition` using `renderMode = Volumetric`. It defaults to **false**. Omitted renderer version remains V1. Existing definitions keep their generation path and appearance. For V3, use the separate `PhysicalGalaxy/cacheToDisk` option in [PhysicalCachingV3.md](PhysicalCachingV3.md).

```java
GalacticDiskDefinition
{
    planet = Eeloo
    renderMode = Volumetric
    rendererVersion = 2
    cacheToDisk = true
    // Keep your existing visual settings here.
}
```

[LegacyCachedOverride.txt](../GalacticDisk/LegacyCachedOverride.txt) is an optional personal ModuleManager patch. Rename it to `.cfg` under `GameData/PersonalPatches` to enable this for existing volumetric V1/V2 galaxies and rings, after their templates expand. It excludes definitions containing `PhysicalGalaxy`. It changes only loading preferences, leaving source templates, celestial bodies, properties and orbits untouched. Selection/edit syntax follows the [ModuleManager documentation](https://github.com/sarbian/ModuleManager/wiki/Module-Manager-Syntax). A later [particle-mode increment](ParticleCaching.md) now supports the same cache preference with explicit preservation of classic global random-state behavior and optional isolated seeding.

## Reused work

The first enabled load generates normally and saves losslessly compressed numeric files in:

`<KSP>/GameData/GalacticDisk/PluginData/V3Cache/`

The historical folder name is retained; it now holds all renderer cache formats. `.gdlegacycloud` stores exact cloud/nebula channels, region centers/sizes and accumulated masses. `.gdlegacystars` stores seeded star positions, sizes and RGBA colors. `.gdv2structure` stores the V2 light profile. Pure spheroids already use the analytic bulge shortcut where eligible, so they do not need a cloud bake. V2 profiles/cloud textures also retain their existing in-process sharing.

For enabled legacy volumetric disks, identical seeded stellar geometry and colors now share immutable native mesh buffers. Transforms, materials, opacity, brightness, visibility and camera state remain per disk. The last owner releases the buffers. Different seeds or geometric/color settings require separate meshes; differing display brightness/exposure can share the same geometry. Bounds, maximum sprite size and render scale also participate in the mesh key. This reduces memory and mesh construction, but does not combine draw calls or per-disk objects.

Persistent keys include the relevant input settings, region geometry, Unity version and compiled DLL identity. Changing a seed or baked color invalidates star data; changing display brightness/exposure reuses its layout. New DLL builds conservatively invalidate all numeric caches. Checksums, dimensions and numeric validation reject damaged files; interrupted writes remain temporary. Read-only storage, malformed data or oversized files fall back to normal generation. GPU textures/meshes still need creation and upload on every process launch. Scene caches continue retaining native resources between scenes.

## Disk budget

One optional global node controls **all six** generated formats, including V3 and the later particle records:

```java
GalacticDiskCacheSettings
{
    maxDiskMiB = 4096
    pruneOnStartup = true
}
```

[ExampleCacheSettings.txt](../GalacticDisk/ExampleCacheSettings.txt) contains that node. Defaults apply when it is omitted. `maxDiskMiB = 0` means unlimited; otherwise it accepts 1–1048576 MiB. It measures completed on-disk files: the five density/stellar/profile formats are compressed, while the later particle format uses plain numeric blocks. Duplicate/invalid settings log a warning and use defaults. Startup pruning and subsequent writes remove the oldest last-used generated files until the budget is met. Successful reads refresh their timestamp at most once a minute, so recency is approximate. A new completed file is protected during that write's prune. A single file larger than the whole budget remains uncached. Locked files or external concurrent writes can temporarily prevent meeting the limit.

Cleanup examines only recognized hashed cache filenames directly in that cache folder, and abandoned recognized temporary writes older than one day. It does not recurse or delete source/config/unknown files. Disk eviction does not release native resources in use. Model edits and DLL updates can leave stale keys until eviction. Deleting the generated cache while KSP is closed is safe; next launch rebuilds it. Keep source configs, `.gdd` density data and assets. Do not distribute machine-generated caches as astronomical source data.

## Validation and measurement

`Tests/Run-UnityChecks.ps1 -LegacyPersistence -HarnessPath <new empty directory>` checks exact V1/V2/ring cloud coefficients, masses/regions, deterministic stellar records, key invalidation, an actual cached/uncached V2 HDR image, shared native mesh lifetimes, editor roundtrip, quota eviction, authored-file preservation, temporary cleanup and oversized-file fallback. It then starts a second Unity process to verify persisted restoration. KSP APIs are substitutes in the isolated harness; Unity rendering, textures and meshes are native.

`LegacyCacheBenchmark.Cold` and `.Warm` measure a V2 model with 128×32×128 cloud cells, 450 cloud clumps, 180 young regions and 50000 stars. Run in separate editor processes using the same compiled harness; results are in `LegacyPersistenceVerification/BenchmarkCold.txt` and `BenchmarkWarm.txt`. The mesh-sharing test holds 1000 owners of one equivalent 2000-star spheroid, excluding per-disk objects/materials/draw calls. Different seeds in the real galaxy set will limit that sharing.

In the original Unity 2019.4.18f1/D3D11 volume-cache run, those three numeric payloads occupied 3.65 MiB. Generation/save plus cloud/profile uploads and mesh construction took **1.24 s cold** versus **0.54 s in a fresh process**, approximately 2.3× faster. These timings predate the later [native checksum acceleration](ParticleCaching.md#records-ownership-and-limits). The 1000 identical 2000-star mesh owners used one approximately **0.267 MiB** vertex/index set instead of 267 MiB of duplicate buffers. These are fixture measurements, not guaranteed KSP startup times or FPS; CPU records, per-disk resources and camera buffers are additional.

Persistence reduces repeated generation work. It does not reduce volume shader cost or remove GPU upload. The first load also pays compression/write cost. The later [particle-mode increment](ParticleCaching.md) persists original particle records and shares equivalent native meshes. Optional [background verification/decompression and scheduled initial disk creation](BackgroundLoading.md) are now available through an independent global setting. Optional [worker typed parsing and scheduling between textures/mesh batches](TypedLoading.md) now extend that path. Optional [cold numeric generation](ColdLoading.md) now supports legacy cloud/star/structure payloads. Finer within-resource/write/activation scheduling remains future work.
