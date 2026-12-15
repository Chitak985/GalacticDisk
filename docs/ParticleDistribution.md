# Particle distribution compatibility switch

Galaxy and ring definitions accept the top-level boolean:

```text
particleDistributionFix = true
```

It defaults to **true**, including when omitted. It affects the classic particle renderer and the mesh-star populations accompanying V1/V2 volumetric rendering. Rings support the same name in both particle and volumetric modes. The toolbar exposes it under Basic, and config text/field editing and export preserve the value.

The corrected distribution samples the exponential **surface density** using radial probability proportional to `r * exp(-r / L)`, where `L = galaxyRadius * diskScaleLengthFraction` (or the ring-radius equivalent). Rings use that law conditioned on their inner and outer radii, including narrow annuli. Sampling is done without adding a radial offset and clamping it to zero. This removes the artificial stack of stars along the center's vertical axis while retaining the configured exponential falloff, thickness, arms, bulge scales, population count and seed behavior. Young stars explicitly attached to nebulae continue to use their configured regions.

Set `particleDistributionFix = false` to retain the generation code used immediately before this option was added, including its random draw order and particle positions/colors/sizes. That behavior is renderer-specific: classic particles and V2 already had area-weighted sampling, while seeded V1 still used a radius-only exponential plus a clamped radial offset. The corrected sampler now provides a shared, double-precision area law across these paths. A corrected layout can therefore differ even where the earlier path already avoided exact-axis stacking.

As before, unseeded classic particles depend on Unity's incoming global RNG state. Use the existing `useParticleSeed` setting for reproducible classic-particle layouts across launches; the new flag does not change that choice.

The flag is part of particle and seeded-star cache keys, so corrected and legacy arrays/meshes cannot be confused. It does not invalidate otherwise identical cloud-density fields when toggled. The usual build-version invalidation can still require cache generation once after a DLL update. No external body definitions or template files need editing; the new default applies automatically.

V3 uses its separate physical population sampler; this legacy-particle switch does not change V3 emission fields, luminosity budgets or tracer placement. It also does not change celestial-body positions or orbits. Deliberately narrow/tall bulge dimensions or an edge-on view can still produce narrow structures; this option corrects radial sampling, not configured geometry.

## Validation

Pre-change binary record hashes were captured in native Unity 2019.4.18f1 for classic disks, V1/V2 disks, bulge mixtures and full/holed/narrow rings. With the flag false, all nine cases match exactly, including the classic renderer's outgoing Unity RNG state. In the 20,000-star V1 disk fixture, the old path placed 113 stars exactly on `x = z = 0`; the corrected path placed none there.

The corrected sampler is checked against independent numerical integration of the target surface-density law at four scale lengths and three annulus shapes, plus tiny/astronomical radius scales, finite bounds, deterministic seeded repeats, count preservation, cache-key separation and config/editor round trips. Existing placement, persistence, rendering, ring and editor checks provide additional integration coverage. README files remain unchanged.
