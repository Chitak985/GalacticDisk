# V3 main-menu rendering optimization

Existing galaxy configs work without changes. The update keeps gameplay's
rendering path and the shared physical model unchanged, while improving V3's
main-menu rendering and image-cache reuse.

## Changes

- Main-menu redraws use the existing GPU stellar-extinction and directional-light
  caches. Previously cached-menu renders explicitly bypassed those accelerators,
  making a redraw much more expensive than the same galaxy in-game.
- The existing adaptive volume-resolution control also applies to the menu.
  Only diffuse volume resolution changes; resolved stars retain display resolution.
  Menu target scales are quantized to stable increments to avoid reallocating
  targets for tiny camera movements. Existing `adaptiveVolumeResolution`,
  `volumeRenderScale` and `minimumVolumeRenderScale` controls still apply.
- A cached menu image is refreshed when its visible projection moves by more than
  a quarter display pixel. The reference remains the last fully rendered pose,
  so slow movement accumulates and eventually refreshes the image.
- Motion checks sample visible support surfaces and component centers, including
  off-center galaxies. Camera-inside tests use the existing geometric membership
  calculations, rather than treating the empty corners of conservative flare/warp
  boxes as a galaxy interior. Actual internal observers retain exact updates.
- Larger free-camera moves, zooms, resizing, orthographic changes and real resource
  loss still refresh the rendering. Animated foreground depth is applied every
  frame, so planets and Kerbals remain in front of the cached galaxy.

No new config option is added. `cacheMainMenuFrames = false` still disables image
reuse. Existing `cacheStellarExtinction` and `cacheViewScattering` controls remain
effective. The shader bundle and physical bake formats are unchanged by this menu
update; the package retains the preceding V2 merger sampling fixes.

## Validation

The Unity 2019.4.18f1 checks cover subpixel bob, cumulative drift, off-center menu
placement, free-camera changes, zoom, resize, internal views, comparison with a
fresh render, exact gameplay updates and resource release. Existing checks cover
the complete menu camera stack, startup preparation, genuinely lost-renderer
recovery, moving foreground, MSAA, exact stellar attenuation, incoming-light cache
quality, canceled command recording and cleanup. These use real Unity rendering
and substitute KSP APIs; native profiling is recorded separately.

The native diagnostic uses the RGS SagittariusA V3 config on the minimal
`D:\L EM PEE` installation at 1920×1080. It adds a temporary 0.05-world-unit
horizontal camera bob and measures enabled, suppressed and re-enabled phases.
Suppression keeps the same camera render target, avoiding the earlier misleading
comparison where disabling the renderer also changed the camera render path.
No save is opened. The temporary addon/config and test changes to settings are
removed/restored afterwards.

These are whole-game frame intervals on one machine, not an isolated GPU timer
or a promise of the same FPS on every installation. The stationary baseline was
already fast; the controlled camera-motion test exposed the costly redraws.

## Recorded results

Native KSP 1.12.5 / GTX 1650, 1920×1080, the RGS V3 Milky Way and a controlled
0.05-unit horizontal camera bob. Each measured phase lasted eight seconds:

| Phase | Mean frame time | 95th percentile | Full galaxy renders / reused frames |
| --- | ---: | ---: | ---: |
| Previous DLL, enabled | 65.975 ms | 192.239 ms | 39 / 85 |
| Previous DLL, re-enabled | 66.446 ms | 192.448 ms | 40 / 83 |
| Optimized DLL, enabled | 8.332 ms | 8.824 ms | 0 / 961 |
| Optimized DLL, re-enabled | 8.357 ms | 8.886 ms | 0 / 958 |
| Optimized, drawing suppressed with unchanged camera path | 8.331 ms | 8.796 ms | 0 / 0 |

This is about 15 FPS average before versus 120 FPS after in this controlled test.
The slow old redraws correspond to roughly 5 FPS. The original stationary-camera
baseline was already around 120 FPS. These results identify camera-triggered
redraws, not an unconditional cost on every menu or a universal FPS guarantee.

After timing, the native probe compared cached buffers with a forced fresh render
at the restored camera pose. Normalized RGB differences were 0.0303% for volume
radiance and 0.7291% for resolved stars, consistent with subpixel image reuse.
The physical model, source star counts, density fields, palette and exposure
were unchanged. The existing adaptive control can reduce diffuse menu resolution;
resolved stars retain their full target resolution.

Final checks: 15 new motion/quality checks, 15 complete menu-session checks,
40,022 existing V3 performance/sampling checks, 7 startup checks and 35 GPU
acceleration/accuracy checks. These include comparison against a fresh render,
exact internal/gameplay updates, foreground occlusion, MSAA, resource loss and
cleanup. No save was opened in native profiling. Temporary diagnostic files were
removed, and the test installation's settings.cfg was restored byte-for-byte.
