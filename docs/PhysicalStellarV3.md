# V3 stellar populations and shared young associations

Optional local stellar illumination, multiple scattering, stellar-atmosphere templates and count-based population normalization are described in [PhysicalLightingV3.md](PhysicalLightingV3.md). Their defaults preserve this earlier model.

This increment adds deterministic weighted stellar tracers, shared young/HII complexes, and an explicit continuous-to-sampled light budget to the [V3 physical foundation](PhysicalRendererV3.md). It uses point meshes expanded by a geometry shader, **not Unity particle systems**. New features are disabled by default: `sampleCount = 0`, `sampledLightFraction = 0`, and `associationFraction = 0`. Existing V1/V2, rings, mergers, and earlier V3 definitions retain their rendering paths/appearance.

[ExampleMilkyWayV3Stellar.txt](../GalacticDisk/ExampleMilkyWayV3Stellar.txt) is the complete new visual definition. [MilkyWayV3StellarOverride.txt](../GalacticDisk/MilkyWayV3StellarOverride.txt) is an optional ModuleManager patch for an existing SagittariusA disk. Rename the chosen override to `.cfg` to install. Use **one Milky Way override only**; do not also install the standalone definition. The earlier foundation example and override remain available unchanged. No Kopernicus, celestial star, orbit, SOI, Sun or Singularity definition is created or modified.

The new example has 185,000 weighted samples and 320 illustrative 80–250 pc Gaussian complexes. Its light partitions are assumptions: young population 3.3e9, long bar 2.5e9, and box/peanut 3e9 solar-power units, retaining the foundation's total 2.555e10. Other geometry is retained. This makes the young structures more prominent without claiming a fitted optical Milky Way model. Its stellar types, abundances and complex locations are illustrative, not a survey catalog.

## Population sampling controls

Add these inside a `Population`:

```java
sampleCount = 40000
sampledLightFraction = 0.5
maxSampleLuminositySolar = 50000
stellarImportanceExponent = 0.5
StellarType
{
    name = OB
    numberWeight = 0.002
    luminositySolar = 10000
    temperatureKelvin = 22000
    radiusSolar = 8
}
```

| Control | Meaning |
| --- | --- |
| `sampleCount` | Number of statistical detail samples, not a claim about the galaxy's true star count. Zero disables the sampled layer for this population. Total across a definition is limited to 1,000,000. |
| `sampledLightFraction` | Maximum fraction of this population's intrinsic **three-band light** assigned to samples. The actual fraction can be lower when the per-sample cap applies. |
| `maxSampleLuminositySolar` | Upper bound on one representative sample's total assigned band luminosity. Excess remains in the continuous population; it is not discarded or redistributed to other samples. |
| `stellarImportanceExponent` | Type selection probability is proportional to `numberWeight * luminositySolar^exponent`. Zero follows number weights; one follows luminosity weights; 0.5 is an intermediate importance distribution. Importance weights compensate the selection bias. |

`StellarType` children have unique names, relative `numberWeight`, representative `luminositySolar`, `radiusSolar`, and a spectrum. These are discrete bins of a configurable luminosity/color distribution, not a full stellar-evolution/IMF implementation. Type luminosities shape relative importance weights. **The rendered packets are normalized, weighted representatives**, so their assigned powers need not equal the nominal luminosity of an individual bin member. A cap prevents an undersampled population from producing arbitrarily bright macro sources.

For spectra, `temperatureKelvin > 0` evaluates a Planck approximation at the three `bandWavelengthNm` values with equal narrow-band widths. It is not bolometric stellar-atmosphere synthesis, line absorption, metallicity modeling, or calibrated photometry. At zero temperature, explicit `bandFractions` are used; an all-zero vector inherits the population's fractions. Each catalog is normalized per band to the population's assigned light budget. This preserves the population's aggregate spectrum while allowing type-dependent color variation. Inconsistent type spectra can therefore require large color corrections; choose bins consistent with the population. A band that none of the sampled types can represent produces an error.

`radiusSolar` uses 695,700,000 m per solar radius. It contributes a Gaussian approximation to the angular source size, combined smoothly with the instrumental point spread. These are visual stellar representatives, not new navigable KSP stars or modeled stellar photospheres. No celestial positions are altered.

Mass functions and color/temperature calibrations should not be confused with a fitted present-day luminosity function: [Chabrier](https://arxiv.org/abs/astro-ph/0304382) reviews population-dependent mass functions, while [Pecaut & Mamajek](https://arxiv.org/abs/1307.2657) provide empirical color/temperature sequences and bolometric corrections. The example is **not derived from those datasets**; calibrated population synthesis remains future work.

## Light accounting and observing behavior

The total continuous emissivity and illumination atlas still describe the complete population. A separate RGB texture records precisely the mean emissivity assigned to stellar samples. For a smooth angular-detail factor `f`:

```
direct volume source = full emissivity - f * assigned emissivity
sampled star luminosity = f * assigned sample luminosity
```

This preserves intrinsic band power at every detail factor. A count change changes statistical detail and can change how much light fits under the cap, but it never adds that power a second time. At small projected sizes, the assigned light returns to the continuous volume and stellar draws stop. The point-source PSF is integrated over pixel boundaries using Gaussian CDFs, rather than sampled only at pixel centers, reducing flux variation from subpixel motion. Perspective point flux follows inverse-square distance; orthographic map views use the physical pixel area. Sources and volume share linear HDR accumulation and a single subsequent exposure/tone-map step.

Each source receives its own RGB extinction integral from its position toward the observer, using the **same cached extinction field** as the volume. Tracing outward from the bounded source avoids subtracting huge camera offsets while sampling dust. Camera depth masks an occulted source before its optical PSF is drawn. The galaxy adds no opaque geometry/depth. Actual foreground masking requires the other object's shader to contribute to Unity's camera depth texture.

Light conservation refers to the intrinsic model. With finite samples and foreground dust, changing the catalog changes observed flux statistically; an angular transition can interpolate between a sampled realization and its continuous mean. This is not an exact per-ray equivalence or a proof of zero observed LOD error. Raising sample count reduces sampling noise. Brightness/structure below the density grid's spatial resolution remains approximate.

The single-scattering atlas continues to use the **full continuous ensemble-mean radiation field**, including clustered populations. It does not recalculate illumination from every discrete star. Therefore local reflection near a single bright sample is not an exact point-source scattering solution. This approximation keeps count/LOD changes from changing the mean radiation field, and prevents double counting of direct luminosity. Multiple scattering, thermal/ionization balance, spectral synthesis and independent Monte Carlo validation remain pending.

## Shared young associations and HII complexes

Add an `Association` child to `PhysicalGalaxy`:

```java
Association
{
    name = YoungComplexes
    sourcePopulation = YoungDisk
    count = 320
    minSigmaKpc = 0.08
    maxSigmaKpc = 0.25
    luminosityLogSigma = 0.8
    placementResolution = 96, 96, 96
    seed = 985123
}
```

Reference it from one or more populations:

```java
association = YoungComplexes
associationFraction = 0.55
```

The source population's underlying, unclustered density places the centers, including its orientation, warp, flare and arm structure. Referencing the same set from that source is permitted: placement deliberately uses the base density, avoiding a circular dependency. Other populations can reference the identical centers, sizes and luminosity weights. For example, young stellar light can be 55% clustered and a separate red HII proxy population 100% clustered. Scattered/reflected light remains a dust-transport source; it is not added as another arbitrary nebular glow.

`minSigmaKpc` and `maxSigmaKpc` are isotropic three-dimensional Gaussian sigmas in **kiloparsecs**, drawn log-uniformly. `luminosityLogSigma` is the standard deviation of natural-log relative complex weights. The entire set is normalized; changing complex count or field resolution does not change its population's integrated luminosity. Gaussian tails are truncated at ±4 sigma on each Cartesian axis. Bounds and intersections include these tails.

`placementResolution` is an independent, fixed cell grid for center placement, with the source's vertical concentration and arm definition. It keeps center coordinates unchanged when the rendering field resolution changes. It is still a procedural numerical placement approximation. Centers and offsets live in the galaxy's physical frame. A reference population's independent transform affects its smooth fraction; shared complex centers remain shared rather than being silently transformed again.

The Gaussian light is integrated over each actual cell volume, including the nonuniform vertical grid. This prevents small complexes from vanishing or snapping their entire power to a voxel center. It does **not** recover unresolved shape detail: a 20 pc source in a 260 pc cell remains spatially blurred by the field. Stellar positions within a complex have continuous Gaussian offsets, not a flat top/bottom grid. `placementResolution` and final density resolution should be checked separately for convergence.

Up to eight sets and 4,096 complexes per set are accepted. Large, numerous complexes can make baking expensive. The new example uses giant star-forming **complexes**, not a claim to resolve every individual HII nebula or measured association in the Milky Way.

## Quality, caches and costs

| PhysicalGalaxy control | Meaning |
| --- | --- |
| `stellarSeed` | Deterministic stellar catalog seed; independent population-name/index streams preserve prior positions/classes when sample count increases. Does not affect existing KSP stars. |
| `stellarExtinctionSteps` | 16–512 maximum dust samples per star, default 128. Adaptive optical-depth steps cover the complete source-to-observer path within the budget. Insufficient sampling can miss thin dust; increase it for convergence checks. |
| `stellarPointSpreadPixels` | Gaussian instrumental sigma in pixels, default 0.65, range 0.4–8. This controls display optics, not intrinsic luminosity or physical star size. |
| `stellarDetailStartPixels` | Conservative projected galaxy-bound diameter below which all sampled light returns to the volume (default 8). |
| `stellarDetailFullPixels` | Diameter at which the sampled layer is fully active (default 64). A smoothstep connects the two; inside the perspective bounding sphere, detail is fully active. |

The sampled mode requires a geometry-shader-capable device (Shader Model 4 on the tested D3D11 path), in addition to the V3 float-texture/HDR requirements. Older definitions do not load this optional shader or allocate a stellar partition texture. The implementation computes attenuation once per mesh point, then expands the optical footprint in the geometry stage; it does not repeat the dust integration for four independent billboard vertices.

The physical-density/illumination cache excludes sampling-only settings. Catalog count, stellar seed, type bins, assigned fraction and cap have a separate stellar cache key. Changing them rebuilds the catalog and its assigned-light texture while reusing the physical model. Exposure, PSF, stellar integration quality and angular thresholds reuse both caches. Geometry, association placement and physical spectra/luminosities invalidate the physical model as appropriate. Cached point meshes and textures persist across scene changes; the final owner releases them.

An enabled sampled layer adds one RGBAFloat density-sized texture (16 bytes/cell), roughly 72 MiB at the example's 192×128×192 resolution. Point meshes use approximately 38 bytes/sample on the GPU, plus CPU sample records and temporary bake/CDF storage. Scene/camera buffers and the foundation field are additional. The example's measured total is about **219 MiB physical textures + 79 MiB stellar texture/point meshes**, excluding camera and temporary CPU allocations.

On the local GTX 1650 / Unity 2019.4.18f1 test, the example built its physical lighting in about 24–28 seconds and its 185,000-sample catalog in about 9–12 seconds. Fixed 384×256 captures took roughly 55–105 ms after the first shader warmup, including synchronous float readback/finite checks. These are not live KSP FPS or GPU-only measurements; large viewports, many galaxies, internal views and stronger extinction quality can be substantially more expensive. Windows/D3D11 is the built/tested package; other platform bundles still need building and validation.

## Checks and remaining work

`Tests/Run-UnityChecks.ps1 -PhysicalStars -HarnessPath <new directory>` checks exact band budgets, luminosity importance frequencies, caps, stable count-prefix positions/classes, cache invalidation, shared complex geometry, Gaussian cell integrals at multiple resolutions, real GPU photometry, subpixel motion, continuous/sample transitions, analytic foreground extinction, perspective flux, astronomical translation, custom view matrices and opaque depth. Use `-PhysicalStellarPreview` in a separate harness for five fixed-exposure Milky Way PNG/linear EXR views. Scene-cache checks also retain the stellar meshes/partition texture across real Unity scene unloads.

The optional [local ISM increment](PhysicalLocalISMV3.md) now supplies dust-density imports, local extinction refinement and denser spatial direct-radiation caches. It retains ensemble-mean illumination and the global emissivity grid. The original example in this guide is unchanged.

The optional [spectral observation increment](PhysicalObservationV3.md) adds coherent continuum/type mixtures, tabulated or line templates, observing bands, wavelength-dependent dust, distance/redshift controls and faint-light/astronomical-ray fixes. The original example in this guide is unchanged.

This is an incremental renderer, not completion of the whole realism roadmap. It does not provide measured star catalogs, a fitted present-day luminosity function, physical stellar evolution, ionization/thermal nebula physics, automatic global transport across all overlapping objects, or full multiple scattering. The synthetic sample coordinates are statistical detail, not new catalog measurements or relocated KSP stars. Live KSP camera-stack/post-effect testing remains necessary.

Optional [persistent caches](PhysicalCachingV3.md) now store fields and stellar data between launches. [V3 static mergers](PhysicalMergerV3.md) join a pair and extra physical structures in one shared volume. Original standalone examples remain unchanged.
