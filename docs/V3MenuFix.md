# V3 menu visibility and recovery correction

Install this DLL and matching shader bundle with KSP closed. Existing configs continue to work; no parameter changes are required. The DLL embeds the updated Windows shaders for DLL-only installations too.

Two independent problems were corrected:

- The renderer recovery check recognized only the older volumetric component. Every 30 Update calls it treated a healthy V3 component as missing, disposed its materials and camera cache, and created another renderer. Readiness now checks the renderer version and its corresponding component. Genuine V3 resource loss still triggers recovery.
- The cached-menu foreground mask reconstructed viewing distance using camera-dependent shader parameters during a full-screen blit. It could classify cleared sky as opaque foreground and hide the entire galaxy. The mask now uses raw depth coverage: clear-depth endpoints remain background on conventional and reversed Z, while opaque scene geometry remains in front. Gameplay rendering and the physical model are unchanged.

Validation includes a failing-before/passing-after native GPU test for mismatched camera clip/depth-reconstruction parameters, a 100-frame V3 menu session across multiple recovery intervals, persistent image reuse, genuine renderer-loss recovery and cleanup. Existing menu modes, scene caching, V2, particle drawing, foreground masking (including MSAA and materials without ShadowCaster passes), startup preparation and embedded/distributed shader matching passed targeted checks.

The actual dedicated KSP test install was also loaded to its main menu without opening a save. Camera framebuffer captures confirmed the galaxy visible behind the planet and Kerbals, with caching enabled and no diagnostic rendering overrides. Its log recorded a single application of the menu disk and reuse of the same renderer/cache over hundreds of frames. The temporary diagnostic plugin was removed after testing. The download includes the corrected menu capture and verification results; it contains no diagnostic plugin or generated per-install caches.

The physical bake format is unchanged, but generated-cache identity includes the DLL build, so a different installation may rebuild its caches once after this update. Existing RGS definitions/templates, body properties, orbits, Sun, Singularity settings and README were not edited. No commits or dynamic-merger changes were made.
