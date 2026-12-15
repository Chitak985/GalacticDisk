# V3 opacity, planet silhouettes and menu updates

## Gameplay visibility

V3 uses the same top-level controls as the particle and V1/V2 renderers:

```text
insideOpacityMultiplier = 0.2
atmosphereOpacityMultiplier = 0.01
atmosphereNightOpacityMultiplier = 0.65
```

Put these in `GalacticDiskDefinition`, alongside `rendererVersion`, not inside `PhysicalGalaxy`. Values default to 1; an omitted night multiplier inherits the day value. A value of 1 deliberately leaves brightness unchanged. The previous neutral Gaia example and the currently inspected RGS definition explicitly set all three to 1. They therefore retain their bright internal view until these values are changed.

The complete [gameplay Gaia example](../GalacticDisk/ExamplesV3MilkyWay/ExampleMilkyWayV3GaiaGameplay.txt) has the same physical populations, dust, luminosity, spectra and exposure as the balanced Gaia example, with only these presentation fades changed. Rename it to `.cfg` only when replacing your existing disk definition; do not enable duplicate definitions for the same galaxy. Existing configs/templates were not modified.

Inside fading follows oriented physical components, including warp, flare, ring holes and dust-containing disks. It blends toward normal opacity as the observer leaves the material, rather than using distance from the galactic center. A faint stellar halo alone does not count as being inside the disk. Atmospheric fading applies inside and outside the galaxy, transitions with altitude and daylight, and multiplies the inside fade. Day and night values blend; they are not both multiplied together.

The fade applies to the final combined volume and resolved-star light and to the galaxy's attenuation of the scene. It does not change intrinsic luminosity or physical dust coefficients. V3 now reads atmospheric values from its current config, matching live inside-value updates rather than retaining an initialization-time copy. Zero hides V3 completely; all ones retain the neutral physical comparison. The main-menu presentation continues to use neutral fades, because its decorative camera has no physical location inside a galactic or planetary atmosphere.

## Planet outlines

The low-resolution volume previously used bilinear filtering before rejecting foreground depth, and fell back to bilinear data when the nearest four samples were all on a planet. That could spread black foreground samples into adjacent sky pixels. The compositor now samples discrete texels, uses captured camera-specific depth parameters, rejects sky/opaque mismatches explicitly and searches nearby valid samples at silhouettes. It never falls back to mixed foreground data. Full-resolution mesh stars remain separate.

This is still spatial reconstruction of a lower-resolution diffuse volume. A subpixel feature with no valid nearby samples cannot be reconstructed exactly; the final fallback is neutral emission/transmission. To compare diffuse quality, set `adaptiveVolumeResolution = false` and `volumeRenderScale = 1` inside `PhysicalGalaxy`. This costs more GPU time. Opaque geometry and dust in front of embedded objects retain their existing depth behavior.

## Main menu

The main-menu addon previously searched the scene for skybox objects/controllers every frame. Discovery now runs once per second. Already identified stock skyboxes are still disabled before each camera render, and newly created cameras have their skybox clear flag handled immediately. Late-created skybox hierarchies are discovered on the next scan. All original skybox states are restored on removal/scene change, and no skybox is disabled without an eligible selected disk.

The existing V3 radiance/transmission/star image cache remains enabled. Static menu views reuse it; real camera or galaxy movement still refreshes the 3D view. Reducing scene-search CPU work does not make moving detailed-galaxy views or other mods' menu effects free. Tests include a 5,000-object scene-search microbenchmark and cache-reuse checks; these measurements are not whole-game KSP FPS.

In the 5,000-object Unity fixture, forced discovery averaged 0.703 ms/update and steady throttled updates averaged 0.00221 ms/update. The dedicated KSP menu remained visible with thousands of cached-frame reuses; the final warmed five-second sample averaged 9.844 ms/frame. These native frame intervals include the entire menu, other mods/effects and diagnostic capture copies. A temporary disabled-renderer comparison changed `forceIntoRenderTexture` and therefore the camera render path; its timing cannot establish the isolated cost of V3. The exact reported tracking-station view still needs visual confirmation in game; the automated tests reproduce its silhouette failure mode with controlled depth buffers.

## Verification

Native Unity checks cover live inside/day/night changes, atmosphere outside the disk, complete volume/star fading, warped/flared and ring-hole membership, foreground preservation, missing central depth neighbors, conventional/reversed Z and perspective/orthographic composition. Existing opacity, V3 physical integration, acceleration, camera stacks, menu lifecycle, scene caching and shader distribution are checked separately. README files and the particle/V1/V2 shaders are unchanged.
