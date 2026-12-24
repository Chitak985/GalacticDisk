# V2 merger integration and banding fix

This update removes the repeated slices/folds seen in the LMC when it shares a
V2 merger with the deeper SMC. Existing configs work without changes.

Previously, the merger spread one integration budget over the combined box of
both galaxies and their bridge, including empty space. A close-view heuristic
also reduced that budget towards 96 samples, overriding the individual galaxies'
requested quality. A distant/deep companion could therefore destroy sampling
quality in a thin foreground disk.

The renderer now intersects seven separate conservative supports: disk,
bulge and bar for each source, plus the bridge/tail field. It walks their boundary
events front-to-back, skips empty gaps, and uses the finest active interval's
spacing in overlaps. The full combined emission and extinction are evaluated
once per sample, so overlaps retain cross-galaxy foreground attenuation rather
than becoming independently composited layers. Component bounds include the
existing configured distortion and vertical warp.

Each galaxy's `volumeSteps` now controls the sampling of its component supports
(up to the existing V2 limit of 256). The merger's `volumeSteps` controls its
added bridge/tail field (existing limit 192). There is no close-view reduction.
Star dust attenuation uses the same occupied intervals instead of distributing
all `starDustSamples` across the empty pair-wide ray. Sample budgets are per
support; total work can exceed the old single shared budget.

Standalone particles, V1, V2 and V3 shaders are unchanged. This update changes
only V2 merger integration and support calculations. It adds no config options
and changes no celestial-body properties, placements, templates or source colors.

## Reproducing the comparison

Run `Tests/Run-MergerSamplingChecks.ps1` with Unity 2019.4.18f1. It creates a new
isolated project, compiles the current source, and uses the packaged Windows
shader bundle. Build that bundle and the production DLL before running it.

`Tests/Fixtures/MergerSampling` contains snapshots of the RGS LMC, SMC and
MagellanicClouds merger definitions used to reproduce the problem. The snapshots
are test data, not additional installable body definitions. The diagnostic turns
off mesh stars and unresolved grain to isolate the volume; original density
fields, nebulae, dust, scales and orientations remain. Two test-only shaders
provide the previous 96-step sampler and a uniform 4,096-step reference. Neither
test shader is included in the mod's shader bundle.

The comparison uses a Sol sightline plus close and internal cameras, at fixed
exposure. Output includes before/after/reference PNGs and normalized RGB errors.
The numerical checks also exercise conservative bounds under strong distortion
and vertical warp. Existing merger checks cover stars, foreground dust, tails,
attachment refresh, extreme scales, distant dots and scene caching.

The high-step reference is a more finely sampled calculation using the same V2
density equations, not an independent physical galaxy model. Very thin or strongly
distorted structures still require convergence checks; this is not a claim that
every allowed config is converged. Readback timings include synchronization and
shader warm-up and are not KSP FPS measurements. Live KSP validation remains a
separate step.

## Recorded validation

Unity 2019.4.18f1 full-config comparisons against the uniform 4,096-step reference:

| Camera | Previous volume sampler RGB error | New sampler RGB error |
| --- | ---: | ---: |
| Sol | 19.585% | 0.108% |
| Sol, tighter zoom | 18.861% | 0.063% |
| Close oblique | 1.487% | 0.333% |
| Inside LMC | 3.309% | 0.242% |

The full-config check passed 3,012 checks. The clean-project volume diagnostic
passed 3,010 checks; existing V2 merger checks passed 1,929 checks. Standalone
renderer compatibility passed 54 checks, including exact historical V1 pixels
and generated voxel/star bytes. The production DLL builds against the installed
KSP assemblies. The Windows bundle and the DLL's embedded bundle are identical.

Close/internal full-config synchronous draw/readback samples were approximately
15–16 ms with the fix versus 10–14 ms with the old, undersampled volume. These
are single measurements, not a performance benchmark; the Sol-view first draw
also includes substantial shader warm-up. Extra occupied-medium samples cost
work, while empty-space skipping avoids spending it between galaxies. Actual KSP
frame rate, camera stacking and hardware-specific performance need live testing.
