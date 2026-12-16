# Disk orientation and KSP's rotating reference frame

Disk orientations are now interpreted in KSP's inertial sky frame. The correction
is automatic for particle disks, rings, V1/V2/V3 volumes and existing mergers.
There is no new configuration option.

KSP rotates Unity's world coordinate frame while a nearby body's surface is
loaded. Assigning a fixed Unity world rotation therefore makes a galaxy appear
to turn against the sky. The rotation can stop when the surface unloads. KSP's
stock `GalaxyCubeControl` maps its sky orientation through `Planetarium.Rotation`;
GalacticDisk now uses that same mapping for its configured orientation.

The correction is refreshed in `LateUpdate` and immediately before camera draws.
It uses the complete current frame quaternion even when the frame stops rotating,
so unloading a body does not reset the disk's orientation. Cached disks use the
current frame after scene rebinding. A missing Planetarium during a transition
is handled safely. Main-menu placement stays in menu-scene coordinates.

Existing intentional rotation remains available:

- `rotationPeriod = 0`: no configured spin. A positive value is a full rotation
  period in seconds, measured using universal time.
- `inheritBodyRotation = true`: adds the parent body's rotation, which already
  contains KSP's world-frame rotation. It receives no duplicate frame correction.
- Configured Euler angles, orbit alignment and `spinAroundDiskAxis` keep their
  existing composition rules within the inertial frame.

Static V3 mergers now bake and compare their source orientations and separation
in the inertial frame. A common change of world coordinates does not trigger a
geometry-change warning or rebuild their shared medium. V2 merger fallback axes
use the same frame. This does not add dynamic merger support.

## Validation

Built against the actual KSP assemblies, targeting Unity 2019.4.18f1. Checks cover:

- 674 new orientation/rendering checks, including changing and frozen nonidentity
  frames, late camera updates, intentional spin/body inheritance, scene rebinding
  and menu/absent-Planetarium handling.
- Native and stable particles, particle/volumetric rings, V1, V2 and V3 GPU image
  comparisons under common frame rotations and origin shifts. Largest normalized
  image difference: 0.027%, from floating-point/rasterization differences.
- Existing rotation controls: 60 checks; scene cache: 233 checks; V2 mergers:
  1,929 checks; V3 mergers: 110,989 checks, including 128 changing frames with
  tilted source galaxies; V3 menu health: 7 checks.
- Native KSP 1.12.5 in `D:\L EM PEE`, using a separate cloned save: 32 orientation
  checks, zero failures, Space Center followed by tracking-station focus on Kerbin
  and Eeloo. The actual reference-frame change reached 79.18 degrees. The cloned
  persistent save and original save remained byte-identical, and temporary test
  files were removed afterwards.

Unity checks use substitute KSP APIs and real rendering. The native check verifies
the actual KSP quaternion mapping and scene transitions; it does not establish
that Kerbin's surface unloaded during the Eeloo view. The frozen-frame/unload
condition is covered explicitly by the automated checks.

The minimal instance's example config uses `rotationPeriod = 1000` and
`inheritBodyRotation = false`. Its remaining visible spin is the configured
1,000-second rotation, not inherited Eeloo rotation. Config files are unchanged.
