# Physical renderer V3: shared foundation

Optional local stellar illumination, multiple scattering, stellar-atmosphere templates and count-based population normalization are described in [PhysicalLightingV3.md](PhysicalLightingV3.md). Their defaults preserve this earlier model.

V3 is an explicit, experimental optical population-light and dust renderer. It establishes a shared physical model and lighting calculation. It is **not yet the complete realism roadmap**, a measured Milky Way reconstruction, or a replacement for a research radiative-transfer package. The later [stellar/association increment](PhysicalStellarV3.md) adds optional weighted stellar samples and shared young/HII complexes; this document describes the underlying model and the original continuous-light example.

Enable it on a `GalacticDiskDefinition` with `renderMode = Volumetric`, `rendererVersion = 3`, and one `PhysicalGalaxy` child. Omitted `rendererVersion` still means V1. V1/V2 shaders, generated star layouts, rings and default V2 mergers keep their existing paths. An explicit [V3 shared merger](PhysicalMergerV3.md) now joins a static pair into one physical medium.

Use [ExampleMilkyWayV3.txt](../GalacticDisk/ExampleMilkyWayV3.txt) as a standalone visual definition, **replacing only the existing GalacticDiskDefinition**, or use [MilkyWayV3Override.txt](../GalacticDisk/MilkyWayV3Override.txt) as an optional ModuleManager patch. Rename the chosen file to `.cfg` when installing. Do not install both. The patch changes only the matching visual node and deliberately fails to create a duplicate if that node does not exist. Neither example contains a Kopernicus body, Orbit, SOI, stock Sun modification, or Singularity node. The source RealGalacticSystems SagittariusA.cfg is not edited.

## What is implemented

One definition can contain independent old/young/thick stellar disks, a triaxial bar, an analytic box/peanut bulge, a faint halo, rings and luminous structures represented as continuous populations. Individual logarithmic or spline arms, gaps and arcs feed the same population/dust geometry. Each component has its own frame, warp and flare. Multiple dust components contribute colored extinction and single scattering from a cached direct radiation field. All of these are combined along the ray before display exposure.

The original example remains continuous-only. Optional V3 point-mesh stars now use population `sampleCount` and an explicit luminosity partition; their assigned light is removed from the smooth source to avoid double counting. Defaults leave this disabled. Legacy `starCount`, star sizes, colors/arm/dust/volume-generation fields and distant-dot controls do not generate V3 detail. Existing KSP stars/celestial-body positions and V1/V2 sampled stars are untouched. The nested physical model is editable in the existing config text window; Save to config, Copy, Load and Apply retain its children. The old flat controls do not edit physical populations.

## Coordinates and units

The model is Cartesian: **X/Z is the disk plane; +Y is its normal**. Distances ending in `Kpc` are kiloparsecs; 1 kpc = 3.0856775814913673e19 m. Unity/KSP scaled space is treated as 1/6000 of physical metres. V3 uses these units directly, so legacy `objectScale`, `renderScale`, `galaxyRadius` and `diskThickness` do not determine its in-game physical dimensions.

The definition's legacy rotation controls still orient/spin the complete visual model. Each physical component then applies `positionKpc` and Unity Euler `rotationDegrees` in that frame. Individual arm definitions are in the component's local X/Z frame; use the same frame and warp settings for populations that should coincide. Reusing a named arm while independently rotating a component intentionally rotates that population's structures too.

Optional `frameReferenceBody` rotates the visual model's +X toward the named existing body's projected direction. `frameReferenceHeightKpc` additionally tilts the **visual model** to place that reference at the chosen model height. This never moves the body. While that reference exists, it locks the model's azimuth to the reference and overrides the normal heading/axial-spin phase; leave it empty to use the ordinary rotation controls without this constraint. An absent reference falls back to the normal configured orientation. The Milky Way example points +X at the existing stock Sun, retaining the system's current center-to-Sun distance (about 8.276 kpc), rather than changing its orbit to fit a textbook value. The chosen 20.8 pc solar height is an illustrative frame assumption, not an additional positional measurement supplied by this mod.

Main-menu rendering remains a presentation exception: `mainMenuScale`, position and rotation control its visual placement. Its largest physical X/Z half-extent is fitted to `mainMenuScale * galaxyRadius`; physical luminosity and shape are not redefined. The optional reference-body frame is disabled in the menu.

## PhysicalGalaxy controls

| Setting | Meaning |
| --- | --- |
| `resolution = nx, ny, nz` | Integer field dimensions, each 16–512, total at most 16,777,216 cells. Three RGBAFloat fields use 48 bytes/cell on the GPU. |
| `midplaneGridScaleKpc` | Positive concentration length for the nonuniform Y grid; X/Z are uniform. Smaller values resolve the midplane more finely at fixed dimensions. |
| `rayStepKpc`, `haloStepKpc` | Requested fine/coarse midpoint ray steps in kpc. Coarse steps apply outside the dense component bounds. |
| `maxOpticalDepthStep` | Requested maximum per-step optical depth, with additional refinement where dust is dense. |
| `maxSteps` | 32–4096 bounded shader loop budget. When exhausted, steps enlarge to cover the full remaining ray, sacrificing accuracy rather than silently omitting the back of the galaxy. |
| `terminationTransmission` | Early exit once **all three** transmission bands are below this value. |
| `singleScattering` | Enable the direct-illumination angular atlas. Extinction includes scattering out even when scattered light is disabled. |
| `illuminationResolution` | Integer coarse atlas grid, each 4–64. Shares the main model bounds and Y mapping. |
| `illuminationDirections`, `illuminationSteps` | 6–32 Fibonacci angular samples and 8–512 line samples per illumination ray. These are independent quality controls, not an accuracy guarantee. |
| `illuminationTerminationTransmission` | Early termination threshold for the cached illumination bake (default 1e-6). Separate from the camera-ray threshold so cache invalidation remains correct. |
| `bandWavelengthNm` | Labels for the three modeled bands, ordered R/G/B. This is metadata, not automatic spectrum integration or a wavelength-to-extinction conversion. Set matching luminosity fractions and dust coefficients yourself. |
| `displayExposure` | Post-integration multiplier, separate from luminosity. Radiance is converted from Lsun/(kpc² sr) to W/(m² sr), then multiplied by this presentation factor. It is not a calibrated camera ISO/shutter model. |
| `displayRed/Green/Blue` | Three output-channel rows of a linear band-to-display matrix. Identity is the default. Allows explicitly labelled false-color presentation; does not create missing spectral physics. |
| `toneMapping = None/Aces` | None leaves HDR galaxy light available to existing camera effects. Aces applies an approximate ACES display curve to **new galaxy light only**, avoiding a second tone map of KSP's existing background/Sun. |
| `presentationLabel` | Free-text provenance/presentation label. It does not alter physics. |

Camera temporary storage is approximately 40 bytes/pixel (two ARGBFloat outputs plus one DefaultHDR background on a typical ARGBHalf implementation), excluding camera/depth buffers. This is roughly 79 MiB at 1920x1080 in addition to the cached field. The bake also needs roughly 52 bytes/cell of transient CPU arrays plus upload storage, which are released after generation. Rendering cost grows with screen coverage, integration steps and scattering directions. The example is intended for a few detailed galaxies, not thousands of V3 galaxies. Windows/D3D11 is the built and tested distribution here; other platform shader bundles must be built with the corresponding existing Unity menu command and tested on that device.

## Population nodes

Every `Population` requires a unique `name`. `luminositySolar` is its **total modeled three-band luminosity**, in units of solar bolometric power (3.828e26 W), not solar mass or a count of stars. `bandFractions` are nonnegative relative powers, normalized to sum to one. These are a documented three-band approximation, not calibrated photometry or an IMF/spectral-synthesis model. A population may also stand for continuous unresolved line emission; its label/provenance should say so.

The field bake normalizes each sampled component's integral over physical cell volumes to the requested luminosity. Increasing resolution changes spatial accuracy but does not increase total luminosity. A component with no resolved samples produces an actionable error rather than silently losing its light. This normalization does not guarantee that a badly under-resolved component has the correct shape; inspect convergence at higher resolution.

| `profile` | Geometry and size convention |
| --- | --- |
| `Disk` | Radial density `exp(-R / radialScaleKpc)`, analytic vertical distribution below, smooth outer truncation. |
| `Ring` | Radial Gaussian `exp[-(R-ringRadiusKpc)²/(2 ringSigmaKpc²)]`; `ringSigmaKpc` is radial sigma. Same vertical/warp/flare options as Disk. |
| `Gaussian` | `exp(-m²/2)`; `axesKpc` are coordinate sigmas when `boxiness = 2`. Cut at `ellipsoidCutoff` in elliptical radius. |
| `SersicLike` | **3D density** `exp[-m^(1/shapeIndex)]`. `axesKpc` are density scale axes, **not projected effective radii**. This is not an Abel-deprojected fitted Sérsic surface-brightness law. |
| `Ferrers` | `(1-m²)^shapeIndex` for m<1; `axesKpc` are bounded semiaxes/full support is twice each axis. Useful for a bar. |
| `Halo` | Cored power law `[1 + (m * axesKpc.x / radialScaleKpc)²]^(-shapeIndex/2)`, truncated at m=1. `axesKpc` define outer semiaxes, `radialScaleKpc` the major-axis core radius. |

Here `m = (|x/a|^boxiness + |y/b|^boxiness + |z/c|^boxiness)^(1/boxiness)`. `boxiness=2` is ellipsoidal; higher values are boxier. Ellipsoids have independent position/orientation. Their disk-only warp/flare/arm controls are unused.

For ellipsoidal components, `peanutStrength`, `peanutPeak` and `peanutWidth` puff the vertical density around ±`peanutPeak * axesKpc.x` along the major axis. Peak and width are dimensionless major-axis scale ratios. The vertical Jacobian is included so this operation does not create luminosity. This is an analytic box/peanut approximation, not a dynamical orbit model or exact X-shaped density reconstruction.

Disk/ring vertical profiles use `h = scaleHeightKpc` and `u = (y - midplane)/h`:

| `verticalProfile` | Normalized vertical density | Scale convention |
| --- | --- | --- |
| `Exponential` | `exp(-|u|)/(2h)` | h is the exponential e-folding height. |
| `SechSquared` | `sech²(u)/(2h)` | h is the argument scale; its far-tail exponential height is **h/2**. |
| `Gaussian` | `exp(-u²/2)/(sqrt(2pi)h)` | h is sigma. |

Profiles are truncated at eight h for finite bounds. `edgeWidthKpc` is the full smooth taper width immediately inside `outerRadiusKpc`, which is the outer radius, not diameter. `innerHoleKpc` multiplies density by `1-exp[-(R/innerHoleKpc)²]`; zero disables it. `fineIntegration = false` allows coarser rays outside other dense components, suitable for a faint extended halo. Halo light does not count as being inside the disk for the optional artist opacity fade.

## Real warp and flare

These are independent on each disk/ring population or dust component:

```
h(R) = scaleHeightKpc * [1 + flareRatePerKpc * max(0, R - flareOnsetKpc)]
w(R,phi) = warpAmplitudeKpc * x^warpPower * [sin(a) + warpAsymmetry*sin(2a)]
x = max(0, R - warpOnsetKpc) / (warpReferenceRadiusKpc - warpOnsetKpc)
a = phi - warpPhaseDegrees
```

`warpAmplitudeKpc` is the first harmonic's displacement amplitude at the reference radius; an asymmetric second harmonic changes the maximum. Azimuth is `atan2(z,x)`; angle inputs are degrees. Warp is zero inside its onset, while flare changes the local vertical scale. No tilt of the entire galaxy substitutes for this calculation. Bounds include maximum warp, eight flared vertical scales, component rotations and spline centerline heights. The field, ray intersections, camera visibility and fine-integration bounds all use these extents.

## Individual Arm nodes

Names are referenced by the comma-separated `arms` field in populations/dust. `interarmFraction` mixes the shared arm enhancement with a smooth disk (1 = smooth only; 0 = arms only). This is a **density contrast control**, not a promised integrated mass fraction. Each stellar population's total luminosity is normalized afterward.

`Logarithmic` arms use `phaseDegrees` at `referenceRadiusKpc`, and `dphi/dR = 1/[R tan(pitch(R))]`. Signed `pitchDegrees` controls winding; `pitchGradientDegreesPerKpc` changes the pitch with radius (absolute pitch limited to 3–75 degrees). Each arm has independent start/end radii, Gaussian cross-arm `widthKpc` (sigma), relative `strength`, and endpoint `taperKpc`. The centerline field is resolution filtered, so sub-grid arm widths cannot be trusted.

Optional `Gap` children use `startKpc`, `endKpc`, `edgeKpc` and `depth`. Distances here are **galactocentric radius**, including for a spline/arc; they are not distance along the curve. `depth=1` fully removes that arm's enhancement in the gap. Other arms/background populations remain.

`kind = Spline` uses two or more `Knot { positionKpc = x, y, z }` nodes with Catmull–Rom interpolation. Endpoints taper; the knot Y values contribute a smooth local midplane offset, on top of that population's warp. A separately named spline can form an Orion spur or a branch/connection to another arm. This increment does not infer junctions or auto-connect arms from topology.

`kind = Ring` uses `referenceRadiusKpc` and `startAngleDegrees`/`endAngleDegrees`, plus `phaseDegrees`. A full 360 degrees is a closed ring; smaller ranges create tapered arcs. Shared centerlines ensure continuous emission and dust agree. The optional stellar/association paths sample the same physical profiles; their placement and spatial-resolution approximations are detailed in the stellar guide.

## Dust and radiative transfer

Each `Dust` has the disk geometry controls and:

| Setting | Meaning |
| --- | --- |
| `extinctionPerKpc = R,G,B` | Total extinction coefficients at the reference radius and unwarped local midplane, before procedural structure, cavity depletion and outer-edge taper. Arm enhancement is divided by its azimuthal mean there. |
| `referenceRadiusKpc` | Radius for that coefficient normalization. The exponential radial density is `exp[-(R-Rref)/radialScaleKpc]`; a central hole is normalized at Rref. |
| `albedo = R,G,B` | Scattering/extinction fractions per band; absorption is extinction times (1-albedo). |
| `asymmetry` | Henyey–Greenstein g, between -0.9 and +0.9; zero is isotropic. |
| `cloudScaleKpc`, `filamentScaleKpc`, `smallScaleKpc` | Correlated value-noise wavelengths, **not Gaussian cloud sigmas or resolved cloud radii**. Filament noise is stretched along local X. |
| `structureStrength`, `seed` | Deterministic multiscale density contrast and seed. Unresolved noise octaves fade out based on the cell footprint; they do not become a screen overlay. |

Dust vertical profiles have the same argument/height conventions but unit central amplitude, because extinction is specified at the midplane rather than as a surface density. Multiple components may have different heights, warps, orientations and spectra. Use identical geometry for young stars and their dust when they should share structures.

Optional `Cavity` children specify `positionKpc`, `axesKpc` (ellipsoid semiaxes), `rotationDegrees`, `remainingFraction` and `edgeFraction`. Positions/orientations are relative to the **dust component's frame**. EdgeFraction is the fractional radial transition around elliptical radius 1. This supports an analytic depleted region; it is not an imported Local Bubble survey. The original example uses only procedural dust. The later [local ISM increment](PhysicalLocalISMV3.md) supplies optional density imports and known/unknown coverage handling; no measured Local Bubble reconstruction is bundled.

For each ray segment with source j and total extinction k, the renderer accumulates `T * j * (1-exp(-k ds))/k`, then updates `T *= exp(-k ds)`. A series expansion avoids cancellation at small optical depth. Sources add in linear HDR, extinction adds independently, and stars **do not absorb themselves**. Background camera color is attenuated by the computed **three-band transmission**, not by a grayscale alpha shortcut. This applies foreground dust to all populations within the definition, including light on the far side of its bulge/bar.

Scattering uses a cached, attenuated **direct stellar radiation** angular atlas. The source term is scattering coefficient times a normalized discrete HG angular average. It conserves an isotropic radiation bath in that discrete quadrature, but a small direction count can miss narrow illumination peaks. Where dust components overlap, g is a scattering-power-weighted scalar mixture approximation; it is not an exact sum of distinct spectral phase functions. This should be replaced by higher-order spectral phase moments or per-component transport for precision work.

Multiple scattering, thermal dust/IR re-emission, polarization, wavelength-resolved stellar spectra and external KSP-star illumination are not implemented. Disabling single scattering retains full extinction and direct stellar emission; it does not turn scattering extinction into absorption. Analytic slab tests validate direct transfer, not a complete dust energy balance. SKIRT remains a reference for a future independent transport/bake comparison.

## Compositing, KSP cameras and remaining scope

V3 submits its existing ordered camera command buffer before forward transparent objects and before normal image effects. It uses custom view matrices and astronomical camera-relative local coordinates, including orthographic map views, rather than squaring huge world coordinates on the GPU. Opaque geometry that contributes to Unity's camera depth texture clips the volume. Geometry with no depth-texture pass cannot provide that mask. It adds no opaque mesh/depth for the galaxy. Transparent capture alpha carries a luminance approximation to absorption coverage for existing cubemap/lensing composition, while light stays additive. The Singularity implementation/config/shader behavior is unchanged; its scalar capture alpha cannot reproduce colored transmission exactly.

Within **one PhysicalGalaxy**, population/dust accumulation is canonically ordered and composition is independent of child-node definition order. An explicit [V3 merger link](PhysicalMergerV3.md) can combine two static source galaxies and extra structures into that shared calculation. Unlinked objects retain whole-object distance sorting; there is no automatic global join of all overlapping objects. Other mods' transparent objects, KSP camera stacking, HDR availability and post effects still require live-game verification; this is not a promise of universal compositing correctness.

`insideOpacityMultiplier` and atmospheric artist fades still work as final presentation multipliers; they do not alter physical extinction/luminosity. Set all three to 1 for physical comparisons, as in the example. The internal-disk fade follows the warped/flared populated disk, not distance from its center. These fades are intentionally not an atmosphere-scattering or eye-adaptation model.

Cached physical fields are shared by equivalent V3 renderers and retained with persistent scene disks. The key includes every physical component, arm, gap, cavity, physical/association seed, spectral coefficient, field/illumination resolution and scattering option. Sampling-only settings now have a separate stellar cache key, so changing sample count/types/caps reuses expensive physical lighting. Display/global viewing quality changes reuse the relevant caches. Local refinement settings invalidate the physical cache; imported file contents are fingerprinted. Removing the final owner releases native resources. Optional [persistent cache files](PhysicalCachingV3.md) now reuse fields and stellar data between launches. Old V1/V2 paths remain unchanged.

Unity's float transforms may already have lost positional detail at huge absolute coordinates. Casting before subtraction and converting to kpc prevents overflow and avoids introducing an additional loss, but cannot recover precision already lost by KSP/Unity. Density grids and camera rays are local. Optional stellar angular-detail transitions return assigned light to the volume. V3 whole-galaxy distant-dot substitution and global per-galaxy HDR tone-map unification remain follow-on work.

The optional [local ISM increment](PhysicalLocalISMV3.md) adds scalar dust-field imports and local extinction/direct-radiation refinement. No measured dust dataset is bundled; the import author must supply physical conversions and provenance. Global stellar emissivity and ensemble-mean radiation assumptions remain. [Spectral observations](PhysicalObservationV3.md) now add source templates, coherent stellar-type mixtures, observing bands, wavelength-dependent dust tables, optional distance/redshift mapping and bounded distant rays. The original examples are unchanged.

Other unimplemented roadmap items: calibrated luminosity-function/IMF population synthesis and measured star catalogs; ionization/thermal nebula physics; automatic observation-epoch morphology; offline transport import. Weighted stellar tracers, filtered point spread, smooth continuous/sample transitions and shared procedural young/HII complexes are available as opt-in features. Compact spheroids can use Gaussian/SersicLike/Ferrers populations without spiral arms; the new compact-host example supplies an explicitly hypothetical emission-epoch shape and observation instead of evolving a mature spiral automatically.

## Milky Way provenance

The example is a plausible **illustrative optical model**, not a survey-fitted best Milky Way. These are deliberately separate categories:

| Category | Example decisions |
| --- | --- |
| Literature-informed structure | Barred spiral with box/peanut bulge, thin/thick disks and faint halo; thin-disk exponential scale length 2.6 kpc and height 0.3 kpc; older disk radial scale 2 kpc. The thick example uses sech² h=1.8 kpc, whose tail has exponential height 0.9 kpc. [Bland-Hawthorn & Gerhard](https://arxiv.org/abs/1602.07702). |
| Literature-informed bar dimensions | Long-bar major semiaxis 5 kpc and 30-degree angle to the center–Sun line, within the reported 28–33-degree range. Other Ferrers semiaxes/profile and luminosity are assumptions; semiaxis 0.6 kpc is **not** the reported 180 pc exponential height. [Wegg et al.](https://arxiv.org/abs/1504.01401). |
| Literature-informed warp | 17.5-degree line-of-nodes phase and young tracers extending to about 20 kpc are inspired by Cepheid work. The implemented simple harmonics, amplitudes, flare rates and population differences are assumptions, not that paper's fitted/twisted warp. [Chen et al.](https://arxiv.org/abs/1902.00998). |
| Limited measured arm coverage | Gaia young-tracer work is not a complete precise arm map of the entire disk. The example's individual arm phases, widths, gaps, pitches and Orion spline are illustrative. [Gaia Collaboration](https://arxiv.org/abs/2206.06207). |
| Optical dust approximation | 650/550/450 nm labels and HG are appropriate only as a coarse optical approximation. Numerical opacity, albedo and g in the preset are assumptions; HG should not simply be extrapolated to UV/IR. [Draine](https://arxiv.org/abs/astro-ph/0304060). |
| Model assumptions | Population luminosities, band power fractions, disk holes/truncations, halo core/slope, box/peanut function, local Sun height and procedural ISM are not a joint observational fit. Total assigned three-band light is 2.555e10 solar-power units. |
| Presentation choices | Exposure=200000, no local tone mapping, output RGB matrix, optional atmospheric fades and main-menu placement. HII band fractions are an illustrative red emission-line proxy, not a measured collection of nebulae. |

The [ESA Gaia visualization material](https://www.esa.int/media/about-us/directorates/science/gaia/gaia-s-new-map-of-our-galaxy-and-its-neighbours) is useful visual context. This implementation does not reproduce its underlying dataset or claim its apparent detail is measured everywhere. The linked YouTube video could not be inspected frame-by-frame in this run. [Camps & Baes / SKIRT](https://arxiv.org/abs/2003.00721) describes substantially more complete Monte Carlo radiative transfer; no equivalence is claimed.

## Validation and reproduction

`Tests/PhysicalRendererChecks.cs` runs actual Unity 2019.4.18f1/D3D11 rendering plus independent analytic checks. `Tests/Run-UnityChecks.ps1 -PhysicalV3 -MilkyWayV2Path <original SagittariusA.cfg> -HarnessPath <new empty directory>` creates an isolated project and reads only the visual node from the original config for comparison. Use `-PhysicalReference` in a separate new harness for the more expensive higher-grid/higher-illumination comparison. Installed Unity, Windows shaders and a graphics device supporting float 3D textures, ARGBFloat and two simultaneous render targets are required. The production DLL is separately built against installed KSP assemblies; the rendering harness uses explicit KSP API substitutes.

Checks cover analytic emission/absorption and small-optical-depth stability, homogeneous step invariance, nonconstant-emission convergence, vertical normalization, HG normalization, luminosity stability at doubled grid resolution, warp/flare/oriented bounds, shared spline placement, arcs, cavities, cache ownership/invalidation, nested editor roundtrip and invalid-value errors. GPU uniform slabs are compared to exact integrals, not only another copy of shader code. Five fixed-exposure views compare normal rays to a finer-ray reference using the same grid/illumination atlas; this isolates integration error but **does not establish density-field or multiple-scattering convergence**.

The delivered validation report gives build time, texture memory and synchronous render/readback timings. Those timings include readback and are not KSP FPS/GPU-only measurements. Comparison PNGs are clipped display previews, not calibrated HDR datasets. Five matching camera views cover face-on, oblique, edge-on, Sun-inward and Sun-outward. V2 has a different radiometric system: its supplied exposure is held fixed across its views, while V3 uses one fixed physical display exposure across all its views. Their numerical exposure values cannot be equated.

Before calling this a precision Milky Way renderer, further increments should resolve grid/illumination and stellar-sampling convergence for thin features and internal observers, introduce measured/calibrated population data, and compare dust scattering with an independent high-quality transport calculation. Current runtime/visual limitations are reported rather than hidden by per-view exposure changes.
