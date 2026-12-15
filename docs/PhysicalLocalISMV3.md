# V3 local dust and direct-radiation refinement

Optional local stellar illumination, multiple scattering, stellar-atmosphere templates and count-based population normalization are described in [PhysicalLightingV3.md](PhysicalLightingV3.md). Their defaults preserve this earlier model.

This optional increment adds high-resolution dust regions, denser spatial illumination caches, and scalar dust-density imports to `rendererVersion = 3`. Existing V1/V2 and V3 definitions with no `LocalVolume` or `DensityField` retain their old paths. Installing the package activates no new definition. Neither celestial-body data nor Singularity is modified.

Start with [PhysicalRendererV3.md](PhysicalRendererV3.md) and [PhysicalStellarV3.md](PhysicalStellarV3.md). This increment refines extinction, scattering coefficients, and cached incoming radiation. **Stellar/nebular emissivity and the sampled-light subtraction texture remain on the global grid.** It does not make a small unresolved HII region spatially resolved, nor calculate illumination from individual mesh stars.

## Activation and complete example

[ExampleMilkyWayV3LocalISM.txt](../GalacticDisk/ExampleMilkyWayV3LocalISM.txt) is a complete optional visual definition. Replace only the existing SagittariusA disk definition, or rename [MilkyWayV3LocalISMOverride.txt](../GalacticDisk/MilkyWayV3LocalISMOverride.txt) to `.cfg` and install it as a personal ModuleManager patch. Use **one** override; do not also install the standalone definition. The patch replaces only `PhysicalGalaxy` and visual scalar values in matching `GalacticDiskDefinition` nodes. It does not edit Kopernicus, the stock Sun, celestial positions, orbits, SOIs or Singularity nodes. The source RealGalacticSystems templates/configs are untouched.

Keep `GameData/GalacticDisk/Data/SyntheticSolarNeighborhood.gdd` with the example. It is an **analytic synthetic demonstration**, not a measured Local Bubble reconstruction. It replaces nearby procedural dust with an illustrative ellipsoidal cavity, shell, filament and cloud. Its assigned opacity, geometry and position are modeling choices. The file has 128×64×128 cell-centered values in a full 1.2×0.6×1.2 kpc box (9.375 pc spacing), centered at model coordinates (8.276, 0.0208, 0) kpc. The reference-body frame aligns this illustrative near-Sun model without moving any KSP bodies.

The old foundation and stellar examples are unchanged. The new example adds two local refinements: one near the Sun and one anchored to the brightest existing synthetic young complex. All population luminosities, sample counts, association centers, exposure and global resolution retain the stellar example's values.

## LocalVolume

Add up to two `LocalVolume` children inside `PhysicalGalaxy`:

```java
LocalVolume
{
    name = SolarNeighborhood
    positionKpc = 8.276, 0.0208, 0
    sizeKpc = 1.2, 0.6, 1.2
    resolution = 128, 96, 128
    midplaneGridScaleKpc = 0.05
    featherKpc = 0.08
    rayStepKpc = 0.003
    illuminationResolution = 12, 8, 12
    illuminationSteps = 512
    provenance = Synthetic demonstration, not a measured dust reconstruction
}
```

| Field | Meaning |
| --- | --- |
| `name` | Unique, case-sensitive region identity. |
| `positionKpc` | Box center in the galaxy's physical XYZ frame, in kpc. With an association anchor, this is a galaxy-frame offset from that center. |
| `sizeKpc` | **Full** axis-aligned box extents; not a radius, semiaxis, sigma or scale height. The region follows the whole galaxy's orientation. |
| `resolution` | Integer cell counts, 16–192 per axis; at most 4,194,304 cells across both regions. |
| `midplaneGridScaleKpc` | Vertical grid mapping scale, not a dust height. Y sampling concentrates around the box center using the same exponential mapping as the global field. X/Z are uniform. |
| `featherKpc` | Physical smoothstep transition width inward from the nearest box face, >0 and at most 49% of its smallest full extent. It blends coarse/fine **coefficients**, not two independently rendered layers. |
| `rayStepKpc` | Requested local viewing/stellar/light-ray step. The finite ray budget may require larger steps. |
| `illuminationResolution` | Optional denser direct-radiation spatial grid, 4–32 per axis. Default `0, 0, 0` disables it and retains global incoming-light sampling. |
| `illuminationSteps` | Maximum integration steps per angular illumination ray, 32–4096, default 512. Global direction count and termination threshold still apply. |
| `association` | Optional existing `Association` name. Empty by default. |
| `associationIndex` | Zero-based region index; `-1` chooses the highest luminosity-weight region. Default 0. This follows deterministic placement, not an existing KSP star. |
| `provenance` | Descriptive metadata; keep synthetic, measured and extrapolated content distinct. |

Each region evaluates the **complete same physical dust model** at finer positions and footprints. Shared arms, transforms, warp/flare, procedural structures and imported fields agree spatially with the coarse model. No additional arbitrary light or opacity is added. Regions replace the coarse extinction and scattering coefficients; optional local radiation replaces the global radiation via the same face feather. They are evaluated from coarser maximum cell footprint to finer, with ordinal names breaking ties. Child-node order therefore cannot change the result. This is a deterministic replacement rule, not a flux-conserving multilevel-grid solver.

Ray scheduling finds entry/exit intervals, reserves the remaining budget for local requests, and stops at region boundaries. It covers the entire ray rather than spending every step near the camera. If `maxSteps`, `stellarExtinctionSteps` or illumination steps are insufficient, requested fine steps are enlarged; the last step covers the remainder. Raise budgets and compare against smaller steps/higher grids for convergence. Very thin fields may remain unresolved. No quality control promises to recover detail missing from its density file or global emissivity.

Local volumes alone do not create new physical dust outside the model bounds. Bounds come from physical components and imported data, including their orientations. Do not use a local box as a substitute for defining the component it should refine.

## Imported scalar dust field

Add one optional `DensityField` child to an existing `Dust`. Use distinct Dust components for physically distinct media; their coefficients add in the shared transport calculation.

```java
DensityField
{
    path = GalacticDisk/Data/SyntheticSolarNeighborhood.gdd
    coordinateFrame = ComponentXYZ_Kpc
    coverage = Synthetic
    provenance = Analytic demonstration only; no measured dataset reproduced
    positionKpc = 8.276, 0.0208, 0
    sizeKpc = 1.2, 0.6, 1.2
    rotationDegrees = 0, 0, 0
    densityMultiplier = 1
    featherKpc = 0.08
}
```

`path` is relative to **GameData**, and must stay inside it. The only accepted frame label is `ComponentXYZ_Kpc`: size is the full extent, position is the center in the owning Dust's local coordinates, and rotation uses Unity's Euler convention. This transform is applied inside that component's independent transform. Uniform cell-center samples are interpolated trilinearly; file order is X fastest, then Y, then Z. Bounds include transformed imported corners. The field is static in this frame: it does not automatically follow a warp or transform survey coordinates. Convert those coordinates explicitly before importing; procedural fallback still uses the component's usual warp/flare.

Scalar values multiply the owning Dust's `extinctionPerKpc` bands, then `densityMultiplier`; albedo and asymmetry remain that component's settings. These are **dimensionless relative densities**, not automatically hydrogen density, dust mass, color excess, magnitude extinction or optical depth. Convert data to the intended differential extinction and spectral bands before use. There is no automatic wavelength, distance, handedness, Galactic-coordinate or survey selection-function conversion.

Known imported coverage **replaces** the component's procedural density. A file value of `0` means known vacuum; `-1` means unknown, which retains procedural fallback. Trilinear known-coverage weight and physical face feather smoothly blend the two. Outside the box the original procedural density remains. Procedural `Cavity` nodes apply to the fallback before replacement; imported known values are authoritative and are not carved a second time. To modify that known region, edit the input data or its multiplier. Other Dust components remain independent and can still add extinction there.

`coverage` is `Synthetic`, `Measured` or `Extrapolated`, default Synthetic. `provenance` is required. Record the dataset/version, license, source band and extinction conversion, frame/transform, measured footprint, mask choices and extrapolation method. The enum records a claim; it does not verify a dataset. Unknown cells let measured coverage be distinguished from extrapolation instead of treating absent measurements as vacuum.

### GDD1 file layout and converter

All integers/floats are little endian:

| Bytes | Meaning |
| --- | --- |
| 0–3 | ASCII `GDD1` |
| 4–15 | Three signed int32 dimensions NX, NY, NZ |
| 16 onward | NX×NY×NZ float32 scalars, X fastest/Y next/Z slowest |

Dimensions are 2–512 per axis; all imports together are limited to 16,777,216 cells. Exact length is `16 + 4*NX*NY*NZ` bytes. Finite values must be 0–100000 or exactly -1. Malformed headers, truncated files, invalid scalars and allocation limits produce errors; no silently empty import is substituted. No extra cell coordinates, dimensions in physical units, spectral units or transforms are stored in the binary: keep them with the config and provenance.

`Tools/ConvertDustDensity.py` uses only Python's standard library:

```powershell
python Tools/ConvertDustDensity.py density.csv local.gdd --shape 128 64 128
```

Input is comma/whitespace separated scalar values in the above order; `#` starts a comment. It validates count and values, and refuses to overwrite an existing destination. It does not turn a survey table or an image into a calibrated density reconstruction. Sampling/resampling and physical conversions are the data author's responsibility.

The binary is loaded when the model builds. Cache keys include the entire file's SHA256 contents, not just its timestamp. A changed file invalidates the physical field on the next explicit regeneration/acquisition; there is no per-frame watcher. Source changes detected during baking reject that bake. Local transforms, resolution, feather, integration settings and optional illumination settings conservatively invalidate the entire physical and dependent stellar cache. Scene changes retain the completed local textures, so they do not rebake. Removing the final owner releases all textures. Optional [persistent V3 cache files](PhysicalCachingV3.md) now reuse these fields across launches.

`Tools/GenerateSyntheticDust.py <new-output.gdd>` reproduces the bundled illustrative field from analytic formulas. It uses no survey data and refuses to overwrite its destination.

## Validation and costs

`Tests/Run-UnityChecks.ps1 -PhysicalLocal -HarnessPath <new directory>` checks imported transforms and coverage, invalid headers/data, content-based invalidation, config roundtrips, bounded overlap/feathering, ray budget coverage, local light against an independent 8192-step calculation, two-light-atlas production upload, unchanged emissivity, and actual GPU internal/external analytic slabs, per-source foreground attenuation and replacement scattering. `-PhysicalLocalPreview` produces matching face-on, oblique, edge-on, Sol-inward and Sol-outward PNG/linear EXR views. `Coarse-*` uses the **same imported physical model, sampling and exposure**, with only local patches removed. Stationary renders are checked for determinism. Scene-cache tests retain the new textures through real Unity scene unloads. Run the converter checks with `python -m unittest discover -s Tests -p TestDensityConverter.py`.

The example uses about **294.4 MiB physical textures + 78.7 MiB stellar meshes/partition**, versus approximately 219+79 MiB for the prior stellar example. Each local medium cell costs 32 GPU bytes, with optional incoming-light atlases additional; CPU build arrays, input data, caches and camera buffers add memory. CPU arrays are released after all light atlases finish baking.

On the tested GTX 1650 / Unity 2019.4.18f1 D3D11 system, this example built density/illumination in **76.7 s** and its catalog in **9.2 s**. The identical import without local refinements built its physical field in **27.3 s**. Fixed 384×256 captures after initial shader warmup took roughly **98–235 ms**, including synchronous readback and finite checks; the first view took 440 ms. These are not GPU-only measurements or live KSP FPS. Local regions trade extra cost for detail; they do not optimize many-galaxy scenes. Lower local grids/light-cache dimensions or disable a local radiation cache before lowering all galaxy detail. Windows/D3D11 is tested; other platform bundles require rebuilding and validation.

## Evidence and remaining approximations

No measured density dataset is bundled. Nearby dust reconstructions demonstrate that finer, bounded survey coverage can be useful ([Leike et al.](https://arxiv.org/abs/2004.06732)); Local Bubble work provides context for nearby cavities ([Zucker et al.](https://arxiv.org/abs/2201.05124)). Neither dataset nor a causal/dynamical bubble model is reproduced here. The synthetic preset is a test fixture and editable starting point.

Radiation remains the continuous **ensemble mean**, with the existing angular quadrature and single-scattering approximation. A local atlas improves spatial sampling, not angular resolution, global emissivity resolution or transport physics. The sampled stellar layer and the volume share refined observer-path extinction. Individual sampled stars do not become point-light scattering sources. The later [spectral observation increment](PhysicalObservationV3.md) adds spectral templates, observing bands, redshift/distance controls and bounded astronomical rays. The local-ISM example in this guide remains unchanged. An explicit [V3 merger link](PhysicalMergerV3.md) now shares transport for a static pair. There is no multiple scattering, thermal/ionization equilibrium, automatic dust re-emission, measured star catalog, calibrated population evolution, automatic global multi-galaxy integration or an offline transport import. Feathering different approximations can still change an image as quality changes; the analytic and fixed-camera checks are not an independent Monte Carlo validation. Live KSP camera stacks/post effects remain untested for this increment.
