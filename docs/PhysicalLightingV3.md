# Optional V3 lighting and stellar calibration

These additions extend the existing `rendererVersion = 3` physical model. Existing V1/V2 and V3 definitions retain their appearance: `scatteringOrders` defaults to **1**, `scatteringRelativeTolerance` to **0**, `LocalVolume/refineStellarIllumination` to **false**, and populations have no `StellarCalibration` or per-type spectrum by default. Shader assets, direct volume emission, mesh-star attenuation, resolved/unresolved light partition and presentation exposure keep their existing paths. Dynamic mergers remain deferred.

[ExampleMilkyWayV3Lighting.txt](../GalacticDisk/ExampleMilkyWayV3Lighting.txt) is a complete optional SagittariusA visual definition. For an existing disk, rename [MilkyWayV3LightingOverride.txt](../GalacticDisk/MilkyWayV3LightingOverride.txt) to `.cfg` under `GameData/PersonalPatches`, replacing any earlier Milky Way override. It patches the visual definition without editing source templates. Use either the override or the standalone definition, and only one Milky Way override. It enables three scattering orders, local source refinement and persistent field/catalog caches. **The inferred counts in this example preserve the earlier illustrative luminosity budgets. They are not a measured Milky Way census, a fitted luminosity function or new celestial objects.** Geometry, existing KSP body positions/orbits, Sun and Singularity are unchanged. The original examples are retained.

## Local stellar illumination

Inside a `LocalVolume`, opt into:

```java
refineStellarIllumination = true
```

Illumination rays passing through that volume evaluate the existing shared analytic stellar model, including population orientations, warp, flare, arms and young associations, rather than relying solely on the coarse global emission texture. The existing `featherKpc` blends back to the global field continuously. Overlaps follow the existing canonical coarse-to-fine refinement order. The same source normalization and physical band luminosities are used; light is not added as a separate artistic glow.

This refines the **lighting source**, not the visible emission texture or the sampled-star partition. It adds no runtime texture or per-frame tracing. Local radiation maps still use `illuminationResolution` and `illuminationSteps`; `rayStepKpc` allocates fine ray segments inside the patch. Under-resolved global normalization, small associations, source interpolation and a finite step budget remain approximation errors: compare finer global/source and radiation grids for difficult cases. Analytic source evaluation around hundreds of complexes can noticeably increase a cold bake. Per-definition `cacheToDisk` avoids repeating a successful bake across launches; the background loader supports it.

## Multiple scattering

Inside `PhysicalGalaxy`:

```java
singleScattering = true
scatteringOrders = 3
scatteringRelativeTolerance = 0
```

`singleScattering` retains its existing enable/disable role. `scatteringOrders` accepts **1..8**, counting the final scattering into the observer's ray. One reproduces the previous lighting. Larger values require scattering enabled. Dust extinction includes absorption and out-scattering; scattering emissivity uses the scattering coefficient, not total extinction.

The first atlas contains attenuated direct stellar radiation, `I[0]`. Each subsequent immutable global/local pass integrates a new source `sigma_s * angularAverage(HG * I[n-1])` through the same extinction field. A directional scattering-source atlas is computed once per order, then sampled along rays. This avoids recalculating all incoming directions at every integration step. The viewing shader receives the sum `I[0] .. I[N-1]` and performs the final scattering. Direct stellar emission is not re-added at every order. Components and patches participate together; evaluation order cannot feed a half-updated radiation atlas into a later component.

Each angular row uses normalized discrete Henyeyâ€“Greenstein weights, matching the existing shader: a constant isotropic radiation bath remains constant under angular averaging. Finite angular quadrature, a scattering-weighted mixture of dust asymmetries, source-grid interpolation and band-averaged optical properties remain approximations. Strong forward scattering needs more directions; extra orders cannot repair an under-resolved direction set or thin dust lane. This is static successive-order transfer, not a Monte Carlo solver or full continuous-spectrum transport.

With `scatteringRelativeTolerance > 0` (up to 0.1), baking may stop when the maximum new radiance component across every global/local atlas is below that fraction of the maximum accumulated component. Zero always requests all configured orders unless the new field is identically zero. This is a contribution-based stopping criterion, **not a rigorous bound on the omitted tail**, especially at high albedo/optical depth. For reference comparisons use zero and increase orders, directions, grid resolution and ray steps independently.

All orders are combined before existing linear-HDR compositing/tone mapping. Runtime sampler count and final radiation texture sizes remain unchanged. CPU bake time increases with orders. Temporary arrays include previous, accumulated, source and next radiation fields; transient peaks can approach four radiation-atlas sets plus density/model/serialization work. These allocations are additional to the background loader's retained-record budget. File payload layout remains unchanged: only the final radiation sum is persisted, with all new settings included in its model key. Cancellation remains cooperative. Build changes conservatively invalidate old keyed caches.

## Calibrated stellar bins and atmosphere templates

Stellar types can now carry a `Spectrum` child. `Tabulated`, `Lines` or `Blackbody` shapes are accepted; recursive `StellarMixture` is rejected. The child describes a normalized spectral shape; **absolute bolometric luminosity stays on `StellarType/luminositySolar`**. Leave the child's `bolometricLuminositySolar` at its default 1. Without a child, the previous temperature/Planck approximation remains in use.

For a tabulated spectrum, `Point/wavelengthNm` is emitted-frame wavelength in nm and `relativePerNm` is relative **energy power per wavelength**, not photon counts or F-nu. Values interpolate linearly, with no invented flux outside coverage. `representedBolometricFraction` (default 1; range 1e-7..1) states how much of the star's full bolometric power the supplied tabulated interval represents. It also applies to line templates. Obtain this fraction from a calibrated bolometric correction or a sufficiently broad source spectrum. A visible-only template must not silently stand for the whole bolometric luminosity. Blackbody and mixture spectra use their intrinsic normalization and require this value to remain 1.

The existing Population `Spectrum/kind = StellarMixture` combines type spectra using `numberWeight * luminositySolar`. Continuous emission, radiation caches and weighted mesh-star colors use this same spectral basis. Observing filters and redshift are applied through the existing `Observation` calculation. Per-band finite-catalog normalization and the sample-luminosity cap remain: statistical packets are representatives, not literal individual stars; capped light remains continuous.

To derive the population's absolute luminosity from an explicitly supplied present-day luminosity function, add:

```java
StellarCalibration
{
    totalStarCount = 1e9
    provenance = Your number census, completeness correction and population-model source
}
Spectrum
{
    kind = StellarMixture
}
```

This requires `Observation/spectralRendering = true` and explicit `StellarType` children. It sets bolometric population power to `totalStarCount * sum(numberWeight * luminositySolar) / sum(numberWeight)`, overriding the population Spectrum's absolute power. The observing filters then determine the captured band power. `totalStarCount` is a physical normalization independent of `sampleCount`; it creates no KSP bodies or extra mesh samples. Its allowed range is 1..1e15, subject to existing luminosity limits. The count must describe the same luminous population represented by the weights. Missing populations/remnants, selection bias, ages, metallicity, extinction corrections and bin completeness must be handled explicitly in the input data.

No survey fit or automatic stellar evolution/IMF synthesis is claimed. The existing 24-type limit remains. [PARSEC's CMD tools](https://stev.oapd.inaf.it/PARSEC/tools.html) provide isochrones and luminosity functions; their [documentation](https://stev.oapd.inaf.it/cmd_3.8/help.html) explains normalization per initially formed mass. Such weights need an explicit conversion to the population normalization used here. [PHOENIX](https://www2.astro.uni-jena.de/Users/theory/for2285-phoenix/grid.php) provides atmosphere spectra, which need explicit wavelength/energy units, appropriate coverage, parameter selection and bolometric correction before use. No external survey or spectral library is silently downloaded or bundled.

## Converting prepared population data

`Tools/ConvertStellarPopulation.py` uses only Python's standard library. Input is a CSV with `name,number_weight,luminosity_solar,radius_solar` plus `temperature_kelvin` and/or `spectrum_csv,represented_bolometric_fraction`. A referenced spectrum CSV has `wavelength_nm,relative_per_nm` columns. File paths resolve relative to the bin CSV. Input is already prepared representative data, not a raw isochrone/catalog that the converter can scientifically interpret for you.

```powershell
python Tools/ConvertStellarPopulation.py bins.csv population-children.txt --total-stars 1e9 --provenance "Your input dataset and normalization"
```

Paste the output inside one Population, replacing existing StellarType, Spectrum and StellarCalibration children. The converter sorts bins/wavelengths, checks schema/finite values/energy, requires an explicit template bolometric fraction, and refuses to overwrite an existing output. It emits only config children and never edits source data or system templates. Bin limits match the runtime schema.

## Verification and remaining limits

Run `Tests/Run-UnityChecks.ps1 -PhysicalLighting -HarnessPath <new directory>` for analytic homogeneous attenuation/scattering, packed-atlas interpolation, grid convergence against an independent 8192-step reference, zero-albedo identity, contribution stopping, local source reference integration, calibrated power, sample-count stability, nested spectrum roundtrips, invalid data, cache invalidation and synchronous/background file identity. Three-order global/local fields and calibrated catalogs exercise overlapping cache writes and warm restore. `python Tests/TestStellarConverter.py` checks conversion, coverage, invalid inputs and no-overwrite behavior.

`-PhysicalLightingPreview` produces matched face-on, oblique, edge-on, Sol-inward and Sol-outward images with fixed exposure/cameras. It intentionally reduces grids and sample detail, clearly records those settings, and includes linear EXRs plus display PNGs. Its report records cold field build and capture/readback costs, which are not live KSP FPS or isolated GPU timings. Original V3 baseline comparisons and the existing renderer, scene, cache and compatibility suites remain separate checks.

## Local measurements

The clean-project numerical suite passed 137,147 checks on Unity 2019.4.18f1. For the homogeneous two-propagation reference on the same finite angular quadrature, relative error at the tested point decreased from 1.9279% on a 4-cubed radiation grid to 0.35585% on a 12-cubed grid. This tests the transfer/grid calculation, not observational accuracy or the continuum angular limit. The local direct-light comparison uses a separate 16,384-step reference.

The matched Milky Way preview used an NVIDIA GTX 1650, a 64x48x64 main field, 8x6x8 radiation grid, 12 directions/64 steps, 32-cubed local dust and 4-cubed/128-step local radiation, and at most 2048 samples per population. This is intentionally much smaller than the supplied complete example.

| Matched preview mode | Cold physical-field build (s) | Final physical textures (MiB) | Stellar textures/meshes (MiB) |
| --- | ---: | ---: | ---: |
| Previous one-order lighting, local analytic sources off | 1.2106 | 11.094 | 3.445 |
| Three orders plus local analytic stellar sources | 4.3472 | 11.094 | 3.445 |

These are single local observations. The first camera capture in each mode includes cold rendering work; capture/readback is not an isolated GPU or live KSP frame-time measurement. Complete timing reports and matched PNG/linear-EXR views ship in `Verification`. Final shader passes, samplers and texture sizes are unchanged, but temporary CPU memory and bake time increase. No maximum-quality whole-Milky-Way timing or empirical-population fit is claimed.

The transfer formulation follows the emission/extinction/scattering decomposition described in [Camps & Baes (2020)](https://arxiv.org/abs/2003.00721); this implementation does not reproduce SKIRT's capabilities. [Draine (2003)](https://arxiv.org/abs/astro-ph/0304060) discusses wavelength-dependent dust scattering and limitations of Henyeyâ€“Greenstein, particularly outside optical wavelengths. A three-band HG approximation is retained here, including for explicitly labeled infrared presentation.

Remaining physical work includes importing/fitting a sourced Milky Way luminosity function and atmosphere grid, continuous-spectrum/bandpass radiative transfer and per-band phase functions, externally calibrated local radiation sources, thermal dust re-emission/ionization, and high-optical-depth convergence/reference studies. Radiation caches remain static and represent ensemble stellar populations, not every sampled packet's individual fluctuating radiation field. No full radiation-equilibrium solution, polarization, wavelength redistribution or dynamical interaction is implemented.
