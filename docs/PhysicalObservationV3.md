# V3 spectra, observing bands and distance mapping

Optional local stellar illumination, multiple scattering, stellar-atmosphere templates and count-based population normalization are described in [PhysicalLightingV3.md](PhysicalLightingV3.md). Their defaults preserve this earlier model.

This increment separates the physical source spectrum, observing bands, distance effects and display palette. All features are opt-in inside `rendererVersion = 3`. Existing V1/V2 and previous V3 definitions retain their old rendering. See [the physical foundation](PhysicalRendererV3.md), [stellar sampling](PhysicalStellarV3.md) and [local ISM](PhysicalLocalISMV3.md) for geometry and transport.

No celestial-body, star-position, orbit, SOI or Singularity settings are changed. The model remains static; selecting a redshift does not evolve its morphology. Proper source-frame sizes remain in kpc. Population spectra and imported survey data are modeling inputs, not new measurements inferred by the renderer.

## Complete examples

- [ExampleMilkyWayV3Spectral.txt](../GalacticDisk/ExampleMilkyWayV3Spectral.txt): full optical Milky Way visual definition, retaining previous geometry, seed, samples, young-complex centers, local dust/import and exposure. Its six continua use the existing number-weighted `StellarType` mixtures; the HII proxy uses explicit Gaussian emission lines. Bolometric powers are chosen to retain each population's previous total 400–700 nm light. Bin populations, line ratios and optical constants remain illustrative, not fitted stellar evolution, IMF or thermal/ionization calculations.
- [MilkyWayV3SpectralOverride.txt](../GalacticDisk/MilkyWayV3SpectralOverride.txt): visual-only ModuleManager override. Rename to `.cfg`, install as a personal patch, and remove earlier Milky Way overrides. Use **one** override; do not also install a duplicate standalone definition. It replaces only the existing SagittariusA visual model and scalar visual settings. Keep the included `Data/SyntheticSolarNeighborhood.gdd`. The source RealGalacticSystems config/templates are untouched.
- [ExampleCompactHostV3.txt](../GalacticDisk/ExampleCompactHostV3.txt): hypothetical compact z=6 host viewed through infrared bands, with no imposed spiral arms. Replace `YourDistantHostBody` with an existing body. This creates no body and claims no fit to a particular observed galaxy. Its size describes its assumed emission epoch.

The original foundation, stellar and local-ISM examples remain unchanged. Installing the distribution activates no new definitions: examples remain `.txt` and the optional patch is outside GameData in the ZIP.

## Observation

Add at most one child of `PhysicalGalaxy`:

```java
bandWavelengthNm = 650, 550, 450
Observation
{
    spectralRendering = true
    exactSrgbConversion = true
    bandWidthsNm = 100, 100, 100
    redshift = 0
    distanceMode = Local
    input = Intrinsic
    presentation = OpticalApproximation
    provenance = User-supplied static morphology and illustrative optical energy bands
}
```

The three `bandWavelengthNm` values are **observer-frame central wavelengths in nm**; widths are full top-hat widths in nm. Channels are displayed through the existing `displayRed`, `displayGreen`, `displayBlue` matrix, then the selected tone map/exposure. Overlapping filters are permitted and measure overlapping energy; their channel powers must not be added as if they were disjoint bolometric partitions. These are energy-weighted top-hat bands, not photon-counting detector response curves, CIE color matching or calibrated human-eye colors.

| Observation field | Default and meaning |
| --- | --- |
| `spectralRendering` | false. With true, every Population needs `Spectrum`, every Dust needs `SpectralOptics`, and source-frame band powers/optical coefficients are prepared before the shared field builds. |
| `bandWidthsNm` | `100, 100, 100`; active only for spectral rendering. All lower band edges must be positive. |
| `redshift` | 0, allowed 0–30. A fixed external-observer wavelength/distance parameter; not driven by game velocities, time warp or KSP positions. Intrinsic z>0 requires spectra. |
| `input` | `Intrinsic` or `AlreadyObserved`. The latter requires spectralRendering=false and skips additional spectral shifting and cosmological brightness scaling. |
| `distanceMode` | `Local`, `Explicit`, or `FlatLambdaCDM`. Local preserves physical size at KSP's placement distance. |
| `angularDiameterDistanceMpc` | 0. Required positive for Explicit; full source proper size divided by this distance gives its reference angular size. |
| `luminosityDistanceMpc` | 0. Explicit may supply it, or leave zero to derive `(1+z)^2 * angularDiameterDistance`. It must be at least DA for nonnegative z. An inconsistent explicit override produces an editor warning. |
| `gameReferenceDistanceMpc` | 0. Required for non-Local mapping: the reference observer-to-body distance in KSP, in Mpc. It is neither a luminosity distance nor necessarily the body's semimajor axis. |
| `hubbleKmPerSecPerMpc` | 70, used only by FlatLambdaCDM. Illustrative model parameter, not a claim of a uniquely measured value. |
| `omegaMatter` | 0.3; flat Lambda density is `1 - omegaMatter`. |
| `presentation` | `OpticalApproximation`, `InfraredFalseColor`, or `UserDefined`. Metadata/editor labels; it does not silently choose wavelengths or remap source physics. |
| `exactSrgbConversion` | false. Enables the piecewise sRGB toe/transfer functions in Unity's Gamma workflow. Spectral rendering always enables this correction; linear-workflow output remains linear. |
| `boundedRayCoordinates` | false. Traces external volume rays from the bounded proxy instead of adding a small path to an astronomical camera distance. Automatic in spectral mode; separately opt-in for fixed-band V3. |
| `provenance` | Record assumptions, survey/SED sources, bands and emission epoch. No automatic morphology evolution or survey coverage claim. |

For example, observer centers `3500, 2500, 1500` with matching widths can map infrared into display R/G/B. Label this `InfraredFalseColor`; do not describe the output as visible-eye color. Thermal dust emission would require a separate supplied luminous spectrum; extinction/scattering does not automatically heat and re-emit dust.

### Distance and redshift calculation

For intrinsic input the emitted-frame filter edges are the observer edges divided by `(1+z)`. The renderer integrates the source's spectral energy over those intervals. Angular mapping multiplies only the visual proper size by `gameReferenceDistance / DA`. It never moves the body. This mapping is constant, calibrated at the reference distance; moving the game camera changes apparent size naturally around that reference. The special main-menu scale/placement still controls main-menu geometry.

The final shared linear HDR radiance is multiplied once by `(DA/DL)^2`. For distances obeying `DL=(1+z)^2 DA`, this is `(1+z)^-4`. Combining the angular-area factor with the radiance factor gives integrated flux proportional to `L/DL^2`; the source-frame filter integral supplies the spectral K-correction. With Local distance mode, the brightness factor uses `(1+z)^-4` directly. The factor applies jointly to continuous emission, scattered light and sampled stars before display exposure/tone mapping. It does not change intrinsic luminosity or dust optical depth. These relationships follow the definitions of [angular-diameter distance](https://ned.ipac.caltech.edu/level5/Hogg/Hogg6.html) and [luminosity distance and band corrections](https://ned.ipac.caltech.edu/level5/Hogg/Hogg7.html).

FlatLambdaCDM numerically integrates `DA = c/H0/(1+z) * integral[0,z] dz'/sqrt(omegaMatter*(1+z')^3 + 1-omegaMatter)`, then derives DL. Distances use double precision, with cached size/brightness factors during rendering. This approximation omits radiation, neutrinos and curvature; use Explicit for distances from another cosmology. Comoving source dimensions must be converted to **proper emission-epoch dimensions** by the data author. No intergalactic absorption, lensing, peculiar-velocity transport or dynamical light cone is calculated.

Cosmological mode is a static distant-source observation, not a FLRW space you can fly through consistently. For internal Milky Way observations use Local and z=0. Redshifted spectra/dimming still apply in a main-menu presentation if configured; only main-menu geometric placement overrides the size mapping.

### Already-observed data

`input = AlreadyObserved` declares that the supplied band coefficients already encode the desired observed brightness. No extra redshift or cosmological dimming is applied, even if redshift/distance metadata are present. An optional angular-size mapping can still be used. There is no raw photometric image or integrated-flux loader: the author must calibrate the supplied volume coefficients at the reference angular geometry and observing bands. Observed flux, surface brightness and intrinsic luminosity are different inputs. Do not apply foreground attenuation a second time if it is already included in the supplied coefficients. This declaration prevents automatic second dimming; it cannot infer or repair an unknown data calibration.

## Population Spectrum

In spectral mode, the new explicit `Spectrum.bolometricLuminositySolar` supplies the total template power in units of solar luminosity (3.828e26 W). Legacy `Population.luminositySolar` and `bandFractions` remain stored as fallback values for fixed-band mode. They are not reinterpreted or added to the spectral source. A spectrum's power captured by each emitted-frame filter becomes that population's band emissivity; power outside all filters stays outside the rendered observation. An emission-line-only population may be completely invisible in some bands.

```java
Spectrum
{
    kind = StellarMixture
    bolometricLuminositySolar = 2E10
    provenance = Illustrative temperature/luminosity bins, not calibrated population synthesis
}
```

Supported kinds:

- **Blackbody**: `temperatureKelvin` in K, 1–1e7. Normalized to its integral over all positive wavelengths. It is a supplied continuum template, not an atmosphere or thermal-balance solver.
- **StellarMixture**: uses the owning population's `StellarType` bins. Each bin contributes `numberWeight * luminositySolar` times a normalized blackbody at its temperature. Every bin needs positive `temperatureKelvin`. In spectral mode a StellarType's luminosity is bolometric. The continuous radiation field and sampled-star classes use the same captured band fractions, including differences in out-of-band power. Finite sample realizations are still normalized to the exact per-band population budget, with capped excess retained in the volume. This is binned synthesis with blackbody templates, not age/metallicity/evolution/IMF fitting.
- **Tabulated**: 2–4096 `Point` children, each with `wavelengthNm` and `relativePerNm` fields. Values are nonnegative **relative spectral energy per nm**, linearly interpolated. The area under the supplied table defines the template normalization. Outside the table the source emits zero; provide enough wavelength coverage and record the truncation. No observational calibration or extrapolation is invented.
- **Lines**: 1–256 `Line` children. Each has rest-frame `wavelengthNm`, Gaussian `sigmaNm` and nonnegative `relativeLuminosity` (integrated line weight, not peak spectral density). The mixture is normalized over positive wavelength. Ratios and luminosities must be supplied; ionization, gas temperature and line transfer are not solved.

For example:

```java
Spectrum
{
    kind = Lines
    bolometricLuminositySolar = 5E7
    Line
    {
        wavelengthNm = 656.28
        sigmaNm = 0.1
        relativeLuminosity = 1
    }
}
```

Sample count remains statistical detail; it does not set integrated luminosity. In spectral mode temperature-based type bins are required for explicitly typed sampled stars. The existing per-sample cap is still a **sum of rendered band powers**, not a count of real stars or a bolometric stellar maximum. Seeds, type selections and physical source positions are unchanged by distance/palette changes. Stellar samples remain mesh points, never new celestial bodies or ParticleSystems.

## Dust SpectralOptics

Every Dust in spectral mode needs an optical table covering **all emitted-frame filter edges**. Out-of-coverage sampling is an error. At least two, at most 4096 points are accepted, with distinct wavelengths:

```java
SpectralOptics
{
    provenance = Illustrative optical values; not a measured extinction curve
    Point
    {
        wavelengthNm = 400
        extinctionPerKpc = 1.4
        albedo = 0.6
        asymmetry = 0.45
    }
    Point
    {
        wavelengthNm = 750
        extinctionPerKpc = 0.6
        albedo = 0.55
        asymmetry = 0.4
    }
}
```

`extinctionPerKpc` is a differential optical-depth coefficient per kpc at that component's reference density, with the same radial/vertical/noise/import scaling as before. It is not magnitude extinction, mass density or integrated optical depth. Albedo is scattering/extinction, 0–1; asymmetry is HG g, -0.9–0.9. The three functions interpolate linearly. Extinction is averaged uniformly over each top-hat; albedo is extinction-weighted; HG moments are scattering-weighted. Two-point Gauss quadrature integrates their polynomial products across table segments. Legacy per-band coefficients remain fallback values with spectral rendering off.

This remains a **three-band approximation**: spectral extinction and source SED are not jointly transported at every wavelength inside each band. Very broad filters, sharp extinction features and high optical depths need narrower bands or an independent spectral transport calculation. The current volume stores one scattering-weighted g moment across bands. HG itself is approximate outside the optical; [Draine](https://arxiv.org/abs/astro-ph/0304060) describes its wavelength-dependent limitations. The Milky Way table is explicitly an illustrative optical law, not a reproduced dust-model dataset.

## Numerical behavior, caches and validation

Source templates are integrated once during preparation; viewing-ray loops retain three bands. No new 3D textures or extra per-frame spectral quadratures are allocated. Physical caches include the prepared band powers and dust coefficients. Spectrum, observer bands/redshift, dust tables and source powers invalidate the required model. Distance, presentation and exact output-conversion changes reuse physical/stellar caches. Stellar cache keys also distinguish redshift/filter widths for type spectra, even if a particular population's integrated colors happen to match. Scene transitions retain the completed fields and meshes.

The exact Gamma-workflow path fixes the approximate transfer function's loss of faint linear light, using the piecewise sRGB toe and power law, extended above display white for HDR. It is automatic for spectral rendering and separately opt-in for other V3 configs. Default older V3 definitions retain the approximate conversion and their original pixels. Tone mapping still follows the existing per-galaxy option; this increment does not introduce a global post-effect or modify another mod's cameras.

Bounded-ray sampling also preserves a compact diffuse source at extreme astronomical zoom: local integration starts from its proxy surface, avoiding cancellation between camera position and a nearly equal ray-entry distance. Internal rays retain their bounded camera origin. This does not recover coordinate precision already lost by KSP/Unity, and foreground depth/view matrices retain Unity's finite precision. The tests compare the same diffuse image at 2^20 and 2^26 kpc with 64 times higher magnification, and the compact example is actually captured from its configured 10000 Mpc game reference distance.

Run `Tests/Run-UnityChecks.ps1 -PhysicalObservation -HarnessPath <new directory>` for analytic Planck normalization, an independent fine wavelength integral, exact tabulated/line integrals, optical-table polynomial moments, flat-cosmology analytic limits, no-double-dimming, luminosity/stellar-mixture accounting, config diagnostics and real GPU perspective photometry. GPU tests cover 0/50/100% sampled light, independent size/brightness distances, and the expected 1/32 fixed-band flux for a flat L_lambda source at z=1 and fixed angular geometry. The latter includes bandwidth compression and surface-brightness dimming and caught the faint-light conversion problem. Gamma-workflow tests allow documented small photometric readback errors, not arbitrary appearance matching.

`-PhysicalSpectralPreview` produces five matching face-on, oblique, edge-on, Sol-inward and Sol-outward PNG/linear EXR views at one exposure and fixed cameras. `FixedBands-*` keeps geometry, imported density, total optical luminosity budgets, sampling and exposure but disables spectral preparation, using the fixed-band source colors/dust coefficients; both use exact output conversion. Old presets are checked separately for byte-identical views. `-PhysicalCompactPreview` reproduces the compact-host capture. `Verification/Preview.txt` reports actual build time, cached graphics memory and synchronous capture/readback timings. The detailed Milky Way remains about 294.4 MiB of physical textures plus 78.7 MiB of stellar resources; this increment adds no density atlas. CPU bake/camera buffers are additional. Timings are not live KSP FPS or GPU-only measurements.

Optional [disk caches](PhysicalCachingV3.md) now reuse expensive fields across launches. An explicit [shared V3 merger](PhysicalMergerV3.md) joins a static pair and its tidal structures in one medium/composite; unlinked or dynamically moving galaxies are not globally joined.

Remaining research/renderer limits include calibrated evolution/metallicity catalogs, thermal/ionization physics, individual-point-source scattering, multiple scattering and independent Monte Carlo transport validation. Infrared labels and supplied cold/line templates do not implement those processes. Live KSP camera-stack/post-effect validation and other platform bundles remain necessary.
