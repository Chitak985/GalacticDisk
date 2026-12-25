# Saving and loading GUI configs

The raw config text editor, text/field mismatch controls and clipboard button have
been removed. The normal settings fields, body selector, presets and Apply remain.

- **Save** validates the current fields and writes a normal disk or ring config to
  `GameData/GalacticDisk/SavedConfigs/MM-DD-YYYY-HH-MM.cfg`, using the computer's
  local time and a 24-hour clock. If that name exists, it tries `-2`, then `-3`,
  and so on. Files are created exclusively; existing snapshots are not overwritten.
- **Load** opens a portable in-game **Open file...** browser. It starts in
  SavedConfigs and supports folder navigation, Up, Refresh, typed paths and .cfg
  file selection. Open imports the file into the fields. Cancel leaves them alone.
- **Load from internal** reads `GameData/GalacticDisk/configToLoad.cfg`. That file
  is optional and is not created automatically. A missing file produces a warning.
- **Apply** changes the selected body's live disk using the current validated
  fields. Saving or loading a file does not automatically apply it.

The DLL creates SavedConfigs during startup and checks it again when the GUI
opens or saves. Save, read and validation failures are shown in the window and
logged to KSP.log. Failed loads preserve the previous fields and selected body.
Import warnings, including ignored keys and clamped values, remain visible.

Files must contain one complete `GalacticDiskDefinition` or
`GalacticDiskRingDefinition`. A V3 definition can include its nested PhysicalGalaxy
model; that model survives loading and saving even though the raw text editor is
gone. The configured parent body must be available in the current game.

SavedConfigs and configToLoad.cfg are reserved GUI sources. Their definitions are
excluded from automatic startup generation, background preparation and main-menu
selection so snapshots do not spawn duplicate disks. To install a snapshot as an
automatically loaded definition, copy it outside these reserved locations and
manage any existing definition for the same body accordingly. Source configs and
templates elsewhere are unchanged.

The file browser temporarily locks game controls while open and releases its lock
on successful load, Cancel, hiding the toolbar or destroying the addon. Its
controls and warning messages remain scrollable on smaller displays.

Validation: 36 filesystem/import checks, 51 editor/parser/Apply checks and six
modal-GUI checks passed in Unity 2019.4.18f1. The GUI checks exercised 82 actual
OnGUI events with the window and picker displayed, including invalid-file feedback
and lock cleanup. KSP APIs are substitutes in these checks; the production DLL is
built against the actual installed KSP assemblies. Startup and scene-cache
regressions are included in the release's Verification folder.
