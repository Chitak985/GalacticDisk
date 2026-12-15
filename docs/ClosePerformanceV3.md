# V3 performance near and inside a galaxy

This update targets live gameplay and tracking cameras approaching or entering a V3 galaxy. The main-menu image cache remains in place. Existing V3 definitions benefit automatically; no replacement Milky Way config is required. Install the matched DLL and Windows shader bundle with KSP closed. V1, V2 and the particle renderer retain their existing rendering paths.

## Changes

* Cache incident, view-dependent scattered radiation in a small, logarithmically spaced 3D camera volume. This replaces the repeated directional lighting convolution at each integration step with one interpolated lookup. Actual dust scattering coefficients, extinction, stellar emission and optical-depth integration still use the original physical fields. Camera or galaxy movement and projection changes refresh the cache. Far-away cameras use direct lighting.
* Compute each visible tracer's source-to-observer dust transmission once per observer position. A stationary perspective observer can rotate without repeating already calculated paths; newly visible stars are filled as needed. Translation, physical orientation changes, and orthographic direction changes invalidate affected paths. This caches the existing integration rather than an approximation to transmission. The position buffer is shared by cameras using the same stellar catalog.
* Gradually reduce volume resolution as the galaxy fills the view. The balanced preset's 0.5 scale approaches 0.25 near or inside the disk. Mesh stars remain at full camera resolution. Existing depth-aware composition protects opaque silhouettes. Physical scale heights, luminosities, spectra, dust coefficients and stellar sample counts are unchanged.
* Calculate local refinement intersections once per ray, share local coordinates, avoid expensive lighting for a subsequently shortened integration step, and reject opaque-occluded stars before vertex extinction integration.

Incoming-light interpolation and lower diffuse-image resolution are quality tradeoffs, not proof of converged radiative transfer. Gameplay uses no temporal image accumulation: moving cameras still render the 3D medium every frame. Merger behavior is unchanged.

## Optional settings

Add these inside the existing `PhysicalGalaxy` node, not at the definition's top level. These are the defaults:

```text
cacheViewScattering = true
cacheStellarExtinction = true
adaptiveVolumeResolution = true
scatteringCacheTilePixels = 16
scatteringCacheDepth = 128
minimumVolumeRenderScale = 0.25
```

`volumeRenderScale` remains the nominal maximum (0.5 in the balanced Gaia preset, 1 by default). `minimumVolumeRenderScale` accepts 0.25..1 and is limited to that maximum at runtime. Adaptive resolution follows projected coverage with perspective and orthographic cameras. It is disabled in the main menu, whose existing frame cache removes repeated tracing while camera and disk stay still.

`scatteringCacheTilePixels` accepts 4..64 full camera pixels per lighting tile; smaller values improve angular detail and increase memory/work. `scatteringCacheDepth` accepts 32..512; larger values improve radial detail. The depth range concentrates on dust-containing bounds, with padding; samples outside it use direct lighting. Extinction/emission field resolution and ray-step budgets are unchanged.

For fixed volume quality, set `adaptiveVolumeResolution = false`; calculation caches remain useful. To compare with direct lighting, also set `cacheViewScattering = false`. `cacheStellarExtinction = false` restores direct star extinction. These rendering controls reuse the physical and stellar bake. Standard build-version cache invalidation can still require one bake after a DLL update.

Unsupported compute shaders, missing kernels or failed allocations fall back to direct calculation. An incoming-light allocation is limited to 128 MiB; oversized settings fall back to direct lighting. Catalogs above two million samples use direct star extinction. Allocations are released with their camera/renderer; distant views release incoming-light caches.

## Measurements

Native Unity 2019.4.18f1, Direct3D 11, GTX 1650; balanced Gaia Milky Way, 176,000 tracers, fixed model/exposure and FOV 50. Each result averages three warmed render calls with synchronous one-pixel readback. Moving tests translate the observer 0.0001 kpc per frame, requiring fresh star extinction. These isolated render costs are not live KSP frame rates or whole-game memory measurements.

| 1920 x 1080 view | Direct, stationary | Optimized, stationary | Direct, moving | Optimized, moving |
| --- | ---: | ---: | ---: | ---: |
| About three radii | 70.7 ms | 57.5 ms | 70.0 ms | 72.7 ms |
| About 1.5 radii | 195.5 ms | 42.3 ms | 196.9 ms | 56.7 ms |
| Above the disk | 95.3 ms | 22.9 ms | 95.0 ms | 25.4 ms |
| Solar position, inward | 709.6 ms | 75.9 ms | 711.5 ms | 88.5 ms |
| Solar position, outward | 636.9 ms | 54.6 ms | 637.1 ms | 58.2 ms |

The largest gains occur inside the disk, where repeated local refined lighting dominated. Moving distant views gain little and can pay a small dispatch overhead. First views, changing observer positions and overlapping detailed galaxies remain more expensive than a warm stationary view. Internal 1080p cost is still substantial on this GPU.

Additional per-camera cache: about 19.30 MiB near the model at 1080p, or 3.36 MiB far away, plus a shared 2.69 MiB stellar-position buffer for this catalog. This excludes existing physical textures, meshes, ordinary frame buffers and driver allocations; it is not a total RAM limit.

Across five matched 960 x 640 views, cached star transmission agreed with direct rendering to approximately 1e-9 relative displayed-linear RGB L1. Lighting interpolation alone differed by up to 1.62%; lighting plus adaptive resolution by up to 3.86% (worst mean display-channel error 0.000985). Internal inward/outward adaptive views differed by 0.045% / 0.085%. These are whole-image differences after the display transform, not maximum local error or physical accuracy. Fixed-exposure PNG/EXR comparisons accompany the package.

Checks cover config/cache identity, exact star attenuation across perspective/orthographic camera changes, mixed dust phase functions, reuse/invalidation, replaced unexecuted commands, opaque occlusion, distant fallback and resource disposal. Remaining limits include interpolation, existing field/integration budgets, moving-camera work, and measurement of close flight/map views in the full KSP installation.
