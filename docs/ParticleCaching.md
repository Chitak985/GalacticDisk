# Particle-mode persistence and shared meshes

Particle galaxies and rings can now use top-level `cacheToDisk = true`, default **false**. It stores their exact generated positions, sizes and RGBA values, and allows equivalent active particle disks to share immutable star mesh buffers. The native ParticleSystem and clear-recovery path remain available. This does not change particle draw ordering, astronomical projection, opacity, distant dots or texture support.

## Preserving existing layouts

Classic **galaxies** use Unity's global random stream. Their `seed` field previously applied only to volumetric generation and rings. With just `cacheToDisk = true`, a galaxy cache key includes the entire incoming Unity random state. A hit restores the same particle records and outgoing state that normal generation would have produced. Subsequent users of the global random stream receive the same values. A different incoming state generates its own layout instead of returning a historical layout or forcing unrelated systems to use a saved random sequence.

This preserves behavior, but it cannot guarantee warm hits across launches: KSP and other mods can advance the global random stream differently. Such launches may create different cache keys. The shared disk budget limits accumulated old entries.

For reliable seeded reuse, opt in explicitly:

```java
GalacticDiskDefinition
{
    planet = Eeloo
    renderMode = Particles
    useParticleSeed = true
    seed = 985123
    cacheToDisk = true
    // Keep your existing star count, dimensions, colors and other settings.
}
```

`useParticleSeed` defaults to **false**. True runs the original galaxy sampling algorithm from `seed`, then restores the caller's random state even if generation fails. It works independently of persistence. It changes this disk's procedural random realization compared with the old global-stream layout; its spatial distributions, sizes and color rules remain the original algorithm. It never moves KSP celestial stars or changes a body's properties/orbit. Different seeds/settings generally require separate records and meshes. Rings already use their configured seed, so they need only `cacheToDisk = true`; the new seed flag is not part of their schema.

Both preferences round-trip through the config text and toolbar. The seed toggle appears for particle galaxies. The editor warns when a cache relies on a matching incoming global state. Volumetric generation continues using its existing seed behavior; V3 persistence still belongs inside `PhysicalGalaxy`.

[ParticleSeededCachedOverride.txt](../GalacticDisk/ParticleSeededCachedOverride.txt) is an optional personal ModuleManager patch for definitions with an explicit `renderMode = Particles`. Rename it to `.cfg` under `GameData/PersonalPatches` only if you want seeded particle realizations for those galaxies. It also enables cache-only loading on explicit particle rings. For old definitions that omit renderMode, add the options yourself or select them in a personal patch. Source templates/configs and body/orbit data do not need editing. The prior [LegacyCachedOverride.txt](../GalacticDisk/LegacyCachedOverride.txt) remains unchanged and targets volumetric V1/V2 only.

## Records, ownership and limits

`.gdparticles` joins the five previous formats in `GameData/GalacticDisk/PluginData/V3Cache`. Particle records use plain numeric blocks: compressing nearly random coordinates cost more CPU time than it saved in I/O in the initial benchmark. The five earlier formats retain compression. The existing global `GalacticDiskCacheSettings` on-disk quota applies to all six, defaulting to 4096 MiB. The historical folder name is retained. Files include the relevant geometry, colors, render-scale rounding, random mode/seed or incoming state, Unity version and DLL identity in their key. Placement, rotations and material/texture settings reuse their unchanged particle records. Lifetimes and other unused Particle struct fields are reconstructed exactly as the original generator sets them.

The payload uses explicit bounded numeric blocks and, for global-stream galaxies only, bounded canonical Unity random-state JSON. Unity 2019.4 exposes a serializable random-state structure in its [reference source](https://github.com/Unity-Technologies/UnityCsReference/blob/2019.4/Runtime/Export/Random/Random.bindings.cs). No executable object serialization is used. Checksums, counts, finite coefficients and saved state validation reject invalid records; read/write failures regenerate normally. Seeded generation isolates its random state on cold loads, warm loads and failures. The Unity source/test project enables the built-in JSON serialization module; KSP already supplies that runtime module.

Cached native billboard meshes retain the same positions, UVs, colors, triangle order and rounding as the original stable particle renderer. Reference counting keeps a mesh alive until its final owner releases it. Each disk retains its own native particles, managed records, texture, material, camera commands and fades. Sharing reduces duplicate vertex/index construction and memory, but it does not combine draw calls or eliminate per-disk data. Native uploads still run on the main thread, and disk eviction does not destroy live native resources. See [the shared storage policy](LegacyCaching.md#disk-budget) for cleanup and limits.

All six cache formats now use Windows CNG to verify/write the same SHA256 payload checksums when available, with the original managed implementation as fallback on other platforms or provider failure. The file hash contents, corruption checks and format identities are unchanged. CNG owns the hash object until it is destroyed, following [Microsoft's API contract](https://learn.microsoft.com/en-us/windows/win32/api/bcrypt/nf-bcrypt-bcryptcreatehash). This addresses the expensive managed payload hashing observed in Unity's Mono runtime. The local 4 MiB test fell from 0.323 s managed to 0.009 s native; this is a checksum measurement, not an end-to-end loading claim.

## Validation and reproduction

`Tests/Run-UnityChecks.ps1 -ParticlePersistence -HarnessPath <new empty directory>` checks full Particle struct equality, alpha, exact outgoing and subsequent random values, unchanged default paths, seed/state/render-scale invalidation, cold/warm/corrupt/blocked-cache behavior, invalid numeric/state payload rejection, empty disks, failed-generation state restoration, native multi-batch mesh lifetimes, exact HDR pixels and editor roundtrip. A second Unity process checks persisted restoration for original global-state galaxies, seeded galaxies and rings.

`Tests/Run-UnityChecks.ps1 -CachedSceneCache -HarnessPath <new empty directory>` checks opted-in cached particle and volumetric disks through actual Unity scene unload/rebind and `Resources.UnloadUnusedAssets`, including shared mesh identity and final cleanup. KSP APIs are substitutes in these isolated Unity checks.

`Tests/Run-UnityChecks.ps1 -CacheChecksum -HarnessPath <new empty directory>` checks standard empty/abc vectors, independent managed/native comparisons, segment offsets, partial reads and the managed fallback. Existing cache tests continue checking corruption/truncation rejection for compressed and plain formats.

`ParticleCacheBenchmark.Cold` and `.Warm` record 200000-particle original, seeded and ring generation/restore timings in separate Unity processes using the same compiled harness. They also measure full renderer creation for first and second equivalent owners. Reports separate normal generation from cold generation plus checksumming/writing. A benchmark is not a KSP startup/FPS guarantee; small disks may not benefit from disk I/O. First-load writing, native particles and uploads remain costs. Optional worker record parsing and scheduling between native resources are documented in [TypedLoading.md](TypedLoading.md).

In the local Unity 2019.4.18f1/D3D11 run with native checksum verification, a 200000-star seeded galaxy took **0.205 s** to regenerate normally and **0.040 s** to restore after restart, about 5.1× faster for those numeric records/native SetParticles. A ring took 0.154 s versus 0.041 s. Cold generation plus writing remained slower (about 0.287 s for that seeded fixture), and each file occupied 3.815 MiB. Full renderer creation from warm data took **0.229 s** for the first owner versus **0.132 s** for an equivalent second owner sharing meshes. Their shared vertex/index buffers used approximately **26.7 MiB**; native particle storage, CPU records and per-disk/camera resources are additional. These are isolated local timings, not KSP FPS or startup estimates.

Optional [background read-ahead and initial creation scheduling](BackgroundLoading.md) now support seeded particle galaxies/rings alongside volumetric definitions. Classic shared-RNG particle galaxies cause that entire initial batch to retain synchronous loading. Optional [typed parsing and per-resource upload scheduling](TypedLoading.md) extend that path. Existing defaults are unchanged.
