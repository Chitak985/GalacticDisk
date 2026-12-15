# V3 startup, memory and menu performance

For the subsequent near/inside gameplay acceleration and its settings, see [ClosePerformanceV3.md](ClosePerformanceV3.md). The measurements below describe the earlier startup/menu update; the close-view report contains the newer gameplay benchmarks.

Install the updated DLL and shader bundle together with KSP closed. Replace the previous Milky Way definition with [ExampleMilkyWayV3Gaia.txt](../GalacticDisk/ExampleMilkyWayV3Gaia.txt) renamed to `.cfg`, or use [MilkyWayV3GaiaOverride.txt](../GalacticDisk/MilkyWayV3GaiaOverride.txt) for an existing definition. Activate only one. Existing external body/template configs are not edited. The old full quality is available in [ExampleMilkyWayV3GaiaHighQuality.txt](../GalacticDisk/ExampleMilkyWayV3GaiaHighQuality.txt) and its corresponding override.

## Startup

The persistent service starts at KSP's `Instantly` stage. It waits for GameDatabase and [ModuleManager's post-patch loader](https://github.com/sarbian/ModuleManager/blob/master/ModuleManager/PostPatchLoader.cs) to finish before reading definitions, so patched templates are respected. It then prepares every valid V3 galaxy/ring definition, without requiring its parent body to exist yet. The first randomly selected main-menu galaxy is prioritized; later menu entries still select randomly. Duplicate physical fields and stellar catalogs share their preparation.

Numeric generation, cache reading and writing run on a worker while subsequent KSP loaders continue. Generation defaults to at most two numerical workers and periodically yields CPU time. Unity texture and mesh uploads stay on the main thread, split across frames. An appended final loading stage waits cooperatively for outstanding work: if the cold bake takes longer than the remaining stock/mod loading, the loading screen stays up, with frames and progress still advancing, until it finishes. This cannot make arbitrary cold workloads finish instantly or promise that every native GPU allocation is shorter than the frame budget.

Startup preparation is enabled by default, including when an individual V3 definition did not previously enable `cacheToDisk`. Its generated data is saved under GalacticDisk/PluginData, then reused between scenes and future launches. Cache identity includes the physical model, sampling choices and build version; editing those or updating the DLL may require a new bake. Display exposure and volume render resolution reuse the physical bake. Generated caches are not distributed in the download.

Optional global controls belong in ONE `GalacticDiskCacheSettings` node, not inside each disk. Merge them into an existing settings node if present:

```text
GalacticDiskCacheSettings
{
    preloadV3AtStartup = true
    startupWorkers = 2
    startupWorkingMiB = 1024
    startupGpuMiB = 768
    uploadBudgetMilliseconds = 4
    maxDiskMiB = 4096
    pruneOnStartup = true
}
```

`startupWorkers` accepts 1..8, capped to leave one logical processor available where possible. `startupWorkingMiB` (64..4096) limits retained read-ahead payloads; it is not a cap on all temporary generation allocations or KSP's total memory. A payload larger than this budget falls back to normal loading with a warning; raise the budget for unusually large custom definitions. `startupGpuMiB` (0..8192) limits persistent warm textures/meshes, prioritizing the menu choice. Definitions exceeding that limit still get prepared disk files, but upload when needed. Zero disables GPU warming. The upload time budget is a yield target between atomic Unity operations. `preloadV3AtStartup = false` restores scene-time V3 loading. Other renderer versions retain their existing loading settings.

## Per-disk rendering controls

These values go inside `PhysicalGalaxy`:

```text
volumeRenderScale = 0.5
cacheMainMenuFrames = true
continuousStellarSampling = true
```

`volumeRenderScale` defaults to 1 and accepts 0.25..1. It controls width and height of the volume ray pass; 0.5 traces one quarter as many pixels. Mesh stars remain at full camera resolution and are combined with the volume in linear HDR before the existing display transform. Depth-aware upsampling rejects samples across opaque silhouettes in game. This option changes render quality, not physical luminosity or the bake grid.

`cacheMainMenuFrames` defaults to true. In the main menu, each camera traces the real 3D galaxy on its first frame and reuses radiance/transmission while its view, projection, dimensions and disk orientation remain unchanged. Camera movement, rotation, zoom or a rotating disk causes a fresh trace. Moving foreground scenery uses the current opaque depth every frame and is never baked into the cached background. This assumes the galaxy is the menu background; disable caching for a menu setup where opaque scenery is embedded inside the galaxy and should receive its foreground dust. Gameplay and tracking views continue rendering live. The first menu view and camera changes can still produce a noticeable expensive frame, especially with the high-quality preset. Cache textures are released with their renderer/camera.

`continuousStellarSampling` defaults to true for V3. Disk, ring and bar populations use a compact planar probability table plus independent analytic exponential, sech-squared or Gaussian heights, with each component's warp, flare and orientation. This removes thin layers caused by jittering coarse vertical voxels, especially for the 45-pc superthin bar. Ellipsoidal populations use bounded component-local sampling grids. Luminosity weighting and the resolved/unresolved light partition are retained. V3 procedural sample locations can change; celestial-body/star-system positions do not. Set false to use the previous placement. Each `Association` also accepts `continuousPlacement = true` (default) to place young complexes coherently; false preserves its old placement.

The Milky Way is physically a thin galaxy. Continuous star heights fix artificial planes; they do not inflate the real thin disk into a sphere. Use `mainMenuRotation` to show more of its depth from another angle; a menu tilt around 35 degrees is a useful alternative to the supplied 20 degrees. This changes only presentation. Stars still use a projected point-spread footprint; their positions and extinction paths are three-dimensional.

## Balanced Gaia preset

The default Gaia example now uses 176,000 weighted mesh tracers instead of 440,000; extinction 160x96x160; emission 256x80x256; radiation 20x16x20 with 12 directions, 96 integration steps and two scattering orders. The local patch uses 64x48x64 and 6x6x6 lighting. Stellar extinction uses 64 steps. The volume render scale is 0.5. Component dimensions, luminosities, spectra, color transform, dust coefficients, warp and flare are retained. Lower grids and integration budgets trade fine detail/convergence for practical cost; this is not an identical image at lower memory.

The old full-quality example remains available explicitly. It retains the former grids, 440,000 tracers and previous placement switches. It benefits from menu caching, but its first view, moving-camera costs and memory are still high. Do not apply it to thousands of galaxies.

## Measured results and limits

Unity 2019.4.18f1, Direct3D 11, GeForce GTX 1650, empty main-menu placement at the existing scale of 200, 1920x1080:

| Measurement | Result |
| --- | --- |
| Previous Gaia preset physical textures + stellar textures/meshes | 727.08 MiB |
| Balanced preset physical textures + stellar textures/meshes | 248.59 MiB |
| Balanced cold generation/resource setup, normal direct path | 31.08 s (30–51 s across three runs) |
| Balanced full-resolution render, no frame cache | 688.13 ms |
| Balanced half-resolution volume, no frame cache | 191.00 ms |
| Balanced stationary cached menu render | 1.40 ms |
| Complete preset cold startup service, default limits | 99.60 s |
| Complete preset warm startup service, same cache identity | 4.64 s |

Render timings include a synchronous one-pixel GPU readback and average six prepared frames. They are not live KSP FPS. The cache figures exclude the initial trace. At 960x540, half-resolution volume differed from the same balanced field's full-resolution image by 1.18% relative linear-HDR L1; that does not establish convergence of the reduced physical bake. Direct cold setup uses the ordinary path; the startup-service timings use the real throttled worker, persistent files and staged GPU uploads. Both cold and warm startup advanced Unity frames throughout; the longest observed editor-update gaps were 259 and 214 ms, including editor/GC/driver work. These are not full populated KSP startup timings. The old live KSP log recorded about 204 s for its field plus 26 s for its stars before these changes. Live internal V3 views remain expensive: the balanced Sol-inward 960x640 capture took 267 ms including first-frame setup/readback. Menu caching does not accelerate a moving gameplay camera.

Resource totals exclude render targets, CPU working arrays, transient peaks and driver overhead. The 9-GB full KSP process includes other game/mod data and cannot be assigned entirely to GalacticDisk. A live populated KSP install still needs confirmation of total memory, frame rate, the full loading sequence, camera stacks and scene effects.

Native checks cover the three vertical scale conventions through warp/flare, deterministic placement, menu cache reuse, camera invalidation, moving opaque scenery (including materials with no ShadowCaster pass and multisampled targets), GPU ownership cleanup, database gating, frame-responsive cold/warm preparation and the final loading stage. Production builds target the installed KSP assemblies; Unity tests substitute KSP APIs. Particle, V1 and V2 comparison images (21 PNGs and 21 linear EXRs) remained byte-identical. Singularity compatibility and existing static mergers passed their regression checks. Dynamic mergers remain deferred.
