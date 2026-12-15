# Shared V3 volumes and static mergers

`GalacticDiskMergerDefinition` now accepts **`rendererVersion = 3`**. Omitted version still means V2. A V3 link gathers the two bodies' V3 physical components into **one** field: emission, extinction, scattering, sampled-light accounting and illumination are evaluated together, then composited/tone-mapped once. Dust belonging to either source attenuates either source's continuous light and sampled stars. The single-scattering radiation field includes both sources and any supplied tidal structures.

This is opt-in shared rendering for a **static pair**, not an automatic merger-dynamics simulation or a global join of every overlapping galaxy. Unlinked objects retain their existing rendering. No celestial positions, properties, orbits, SOIs, stock Sun or Singularity code are edited.

## Minimal link

Both bodies need exactly one non-ring `GalacticDiskDefinition` using Volumetric V3. Rings are ignored. Neither source may already belong to another merger.

```java
GalacticDiskMergerDefinition
{
    name = Shared physical pair
    rendererVersion = 3
    mergerBody1 = MergerA
    mergerBody2 = MergerB
}
```

With no extra `PhysicalGalaxy`, shared rendering adopts the first source's field/lighting/display quality. It still includes both sources' physical populations, arms, dust and associations. Its source-local refinement boxes are replaced by the shared model's refinement settings, rather than silently assuming their differently oriented boxes share a frame.

The sources must use `rotationPeriod = 0` and `inheritBodyRotation = false`, with static relative positions/orientations. Your existing `Orbit/period = 3E300` approach can keep the body pair static; this mod does not set it. Observer bands, redshift/input/distance settings must match. Shared exposure, palette and tone mapping come from the shared model. Different per-source presentation fades are replaced by the merger's `insideOpacityMultiplier`, `atmosphereOpacityMultiplier` and `atmosphereNightOpacityMultiplier` (all default to 1).

## Quality and tidal structures

An optional `PhysicalGalaxy` child supplies shared quality/display controls and additional physical components. It may contain settings only; source components are added before normal model validation. Set `cacheToDisk = true` here and on the two source models to reuse all expensive bakes across launches. See [PhysicalCachingV3.md](PhysicalCachingV3.md).

The extra structures use a physical midpoint frame:

- Origin: halfway from mergerBody1 to mergerBody2.
- +X: from mergerBody1 toward mergerBody2.
- +Y: close to the first source disk's up direction, perpendicular to X.
- +Z: completes the right-handed frame.
- Distances: **proper kpc**, not fractions of body separation or legacy `objectScale` units.

Independent source component positions/orientations are transformed into the common frame without altering the bodies. Arms, imported dust transforms, warp, flare, bulges and bars retain their component-local definitions. Names/references are scoped to avoid collisions. The extra physical model can add spline arms, stream-following populations, dust, shared young associations and HII proxies using existing V3 features. A disk population with a very long radial scale, zero interarm fraction and spline-arm references forms a static curved tidal structure; its luminosity is normalized like every other population.

Legacy `Bridge` and `TidalTail` nodes belong to V2 and are rejected in V3. V3 uses explicit physical structures; old V2 arm-attachment/distortion parameters do not become a physical deformation model. The extra model's local quality boxes are specified in its midpoint frame and conservatively enclosed in the common axes if the midpoint frame is tilted. Up to two shared refinements and the existing total limits of 24 populations, 12 dust components, 24 arms and eight association sets apply **across the pair and added structures**.

The joint grid and scoped sampling identities regenerate the **visual** stellar representatives/association placements for this new model. They do not preserve every original tracer position. Seeds remain deterministic within the shared model. Existing KSP celestial stars and bodies stay at their original positions. A common field covering a larger region may need higher resolution to retain the sources' previous spatial detail; source-local density/illumination texture quality is not automatically preserved.

## Complete example

[ExampleV3Merger.txt](../GalacticDisk/ExampleV3Merger.txt) contains two source visual definitions (`MergerA`, `MergerB`) and one shared merger definition with a bridge, broad fans and narrower trails. Replace the body names with your existing bodies, or supply those bodies separately. Do not add duplicate disk definitions for an already configured body. It is an illustrative static model, not a reconstruction or dynamical fit to NGC 2207/IC 2163.

Its coordinates expect **24 kpc center separation**, or approximately **7.405626e20 m**. In the midpoint frame the bodies are at X=-12 and +12 kpc. For a different separation, adjust the spline knot coordinates, stream radial extents and any quality boxes. A minimal link without added structures uses the bodies' actual separation and does not need this example's 24 kpc spacing.

## Lifecycle, costs and fallback

Original source resources remain cached for safe fallback, but their drawing paths are suppressed while the shared volume is active. There is one shared volume/star pass sequence and one composite, not two original volumes plus another overlay. Shared textures and meshes survive scene changes and common movement/rebinding of the body pair. Updating a source renderer through Apply causes the shared model to rebuild on the next registry check.

Real relative motion or rotation beyond the static tolerance disables the shared view and restores the original disks, rather than continuing to display a stale merger. Applying a source again or reloading definitions rebuilds the shared model at the new pose. Missing/invalid/incompatible source models also leave or restore the original disks. The pair's shape is static between rebuilds; no time-dependent tidal evolution or seamless moving-medium transfer is claimed. Position precision already lost by KSP/Unity cannot be recovered.

The example's source-plus-shared initialization took **8.8 s** in the local Unity test; its shared field built in **3.4 s** and used **97.1 MiB** of graphics resources. Original-source resources remain additional. The shared renderer can save overlapping draw/composite work, but it adds a joint field and is **not** a blanket performance optimization for thousands of galaxies. Persistent caching reduces later generation cost; GPU upload and memory remain necessary.

`Tests/Run-UnityChecks.ps1 -PhysicalMergers -HarnessPath <new directory>` checks canonical component composition, unchanged source configs, actual cross-body colored stellar extinction, suppression of duplicate source draws, a single camera composite, scene rebind reuse and safe fallback on relative motion. `-PhysicalMergerPreview` renders the complete example in face-on, oblique and edge-on views. `Independent-*` shows the original sources; `Shared-*` also includes the explicit tidal matter, so those pictures are an illustrative before/after, not an isolated measurement of scattering.

Remaining shared-rendering work includes dynamic poses/deformations, automatic physical tail attachment to source arms, groups with more than two source galaxies and preservation of independent source refinement layouts. Full multiple scattering, individual-star illumination, thermal/ionization equilibrium and externally calibrated dynamics remain outside this implementation.
