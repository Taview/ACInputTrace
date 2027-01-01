# SimRace Telemetry Lab

Lightweight input visualization and offline lap telemetry analysis for Assetto Corsa.

Formerly named ACInputTrace. The internal project and recorder identifiers, installation directory and per-user settings path are unchanged for compatibility.

## Requirements

- Assetto Corsa (original) with Custom Shaders Patch (CSP) and Lua app support.
- Windows and a modern browser (Chrome or Edge).
- No Python, server or additional libraries.

## Repository structure

```text
ACInputTrace/
  src/
    manifest.ini
    ACInputTrace.lua
    telemetry.lua
    track_geometry.lua
    track_sections.lua
    settings.lua
    telemetry_viewer.html
    session_replay.html
    icon.png
  install.cmd
  uninstall.cmd
  README.md
  .gitignore
```

## Installation and updates

Close Assetto Corsa before installing or updating. Clone or download this repository, then run:

```cmd
install.cmd "E:\SteamApp\steamapps\common\assettocorsa"
```

Without an argument the script prompts for the installation directory. Press Enter to use `E:\SteamApp\steamapps\common\assettocorsa` (the current script default; enter your own path if different). The script checks for `acs.exe` and copies and verifies the nine application files to `apps/lua/ACInputTrace/`. Run it again to update. The installer creates `telemetry/` and retains existing recordings.

## Usage

Enable the Lua app in CSP/Assetto Corsa as needed and open SimRace Telemetry Lab Recorder from the in-game app sidebar. The live graph shows brake (red), throttle (green) and absolute steering (yellow). Move or resize the app as needed.

Lap CSV files and session results are written to `apps/lua/ACInputTrace/telemetry/` when laps finish. Open `telemetry_viewer.html` in your browser and select the telemetry folder, or drag the matching lap, results, session and geometry CSVs into it. It is the unified replay and analysis viewer; the previous `session_replay.html` URL redirects to it. The viewer works locally and does not upload data.

## Session replay and corner analysis

Choose **Open telemetry viewer** in settings and select the telemetry folder or individual lap, results and geometry CSVs. Recordings are grouped by recorder session ID. New sessions also record a small `<prefix>_s<session>_session.csv` descriptor containing timestamp, car ID, track ID, layout and nominal track length; geometry is paired automatically by exact session prefix. Older recordings can use a single matching manual track export (layout must be verified). Imported files remain in memory in the browser tab; the session name can be kept locally when browser storage is available. Legacy sessions without geometry must include a matching manual geometry export.

The replay uses world positions and CSP forward and velocity vectors when present. Selected-car heading (white) and travel direction (green, dashed) are drawn using enlarged screen-space arrows. The car-relative inset keeps the heading vertical and shows signed planar sideslip and the ghost value. Arrow lengths are visual aids, not speed or physical distance. **Peak slip** seeks to the largest absolute measured sideslip in the selected lap/section (excluding samples at or below 2 m/s); it is an observation, not an automatic loss-of-control diagnosis. Synchronized traces include signed steering and sideslip. Legacy recordings estimate orientation from motion and do not display sideslip or G. G is a smoothed kinematic estimate obtained by differentiating planar velocity, not a simulator G sensor. Curvature sections are generated from the midpoint of the AI corridor, with entry and exit gates and peak-curvature markers. These are candidate sections, not official turn names or verified apexes. The detector uses a second, lower curvature threshold to recognize sustained shallow bends in gaps between primary corners while preserving existing timing gates. The detector currently does not join a corner across the start/finish seam.

Section timing compares interpolated gate crossings on recorded time, and the fastest valid completed lap provides a selectable corner reference. Invalid, partial and unclassified laps are excluded from reference ranking. Brake onset and throttle pickup use a sustained input threshold (0.10 s). These deterministic measurements identify differences, not causal conclusions about grip or driver errors.

## Settings

Open the native settings panel from the overlay title bar. Recording is enabled by default; disabling it leaves the live graph running. Re-enabling waits for the next lap boundary. Retention defaults to 100 lap files across all sessions, cars and tracks; 0 disables cleanup. Cleanup runs after successful lap export, removes oldest recognized lap files and preserves results CSVs. The settings panel also opens the telemetry folder and local viewer.

## Automatic track geometry export

With telemetry recording enabled, the app automatically captures geometry once per recorded session, writing `<lap-file-prefix>_s<session>_track_geometry.csv` alongside the lap CSVs. It starts when the session and AI spline are available, even before the first completed lap. A manual export remains available in settings while stationary: `track_geometry_<track>_<layout>_<timestamp>.csv`. Both report sample count, minimum/maximum summed width and suspicious offsets in the log. The geometry CSV format is unchanged. Retention does not remove geometry exports.

The CSV contains:

| Field | Meaning |
|---|---|
| progress | Normalized AI spline progress (0 inclusive, 1 exclusive) |
| x, y, z | Spline world coordinates (m) |
| side_x_m, side_y_m | Raw components returned by CSP's `ac.getTrackAISplineSides(progress)` |

Sampling is approximately one metre of normalized reference-spline distance per row. The offsets are stored in CSP's native order. The sum of both offsets is the nominal AI corridor width. Negative offsets or nonpositive widths are preserved for investigation and counted as suspicious; nonfinite results abort the export.

This is an experimental AI driving corridor, **not verified legal track limits or exact painted edges**. The reference line is not necessarily the centreline. For the validated Red Bull Ring GP export, use the normalized forward spline tangent (tx, tz), its X/Z normal n = (-tz, tx), and spline position C. The two sides are C - n * side_x_m and C + n * side_y_m respectively. Validate the convention against recorded laps and known track features for other layouts before using the corridor for diagnostics.

Automatic collection is limited to 64 spline samples per app update, outside the 60 Hz telemetry sampling gate, then publishes a completed CSV in one write. Disabling recording or changing session discards unfinished collection. Manual export is independent of lap completion and available with recording disabled. Errors are logged without interrupting the recorder. Automatic failures are not retried until the session identifier changes.

## Automatic track section metadata export

On the first active recording update of each session, the recorder copies the simulator's existing `sections.ini` to `<prefix>_s<session>_track_sections.ini` alongside the session descriptor. It uses the current track ID and layout to locate the source:

- Named layout: `content/tracks/<track>/<layout>/data/sections.ini`
- Default layout: `content/tracks/<track>/data/sections.ini`

The file is copied byte for byte, including section names, normalized IN/OUT values, ordering and any gaps or overlaps. A named layout never falls back to the default layout's file. Missing metadata, unavailable layout information and I/O errors are logged without interrupting recording; the recorder attempts the export once per session and does not publish an incomplete copy. Existing sidecars are preserved. No additional per-frame values are recorded, and retention does not remove these files.

This captures simulator-supplied metadata only. Names and boundaries are not verified against official turn numbering. The native viewer imports the exact session-matched sidecar (optional for legacy recordings) and uses only simulator-defined ranges of normalized spline progress, including explicitly wrapping ranges and matching adjacent fragments across start/finish. Gaps between configured ranges do not become sections. Overlapping ranges or malformed section files produce an import issue and fall back to calculated curvature candidate windows without discarding valid recordings. Each section has a name, an internal circuit ordinal, and zero or more calculated curvature peaks numbered from 1 within that section in driving order. Simulator entry/exit gates, not detected curvature windows, define timing, map replay, ghost comparisons and fastest references when metadata exists. Configured zero-peak sections remain measurable. Peaks outside the defined ranges are not assigned to a section, and all telemetry remains available in full-circuit replay. Without simulator metadata, each calculated candidate window becomes one section with a generated name (S1, S2, …) and one peak. All sections use the same presentation and analysis. A start/finish section uses actual consecutive recorded laps and the original session-clock timestamps with position/time continuity checks. Missing or discontinuous crossings are not measured; a wrap needs both laps verified to set a reference. The heatmap uses one numeric, sortable column per section, with its name as the header. The map shows one label per section and numbered peaks on individual section replay. The HTML viewer does not import the INI.

## CSV format

| Field | Meaning |
|---|---|
| lap | Lap number |
| time | Recorder time (s) |
| lap_time | Current lap time (s) |
| track_position | Normalized spline position |
| distance | Spline position multiplied by track length (m), not actual distance travelled |
| speed | km/h |
| brake, throttle | Percent |
| steering | Signed steering angle (degrees) |
| gear, rpm | Gear and engine RPM |
| x, y, z | World coordinates (m) |
| look_x, look_y, look_z | CSP forward vector, world coordinates |
| velocity_x, velocity_y, velocity_z | CSP world velocity (m/s) |
| up_x, up_y, up_z | CSP up vector, world coordinates |

Results CSV: session, lap, lap_time (HH:mm:ss.fff; older files use seconds), valid, complete, samples. The initial recorded lap can be partial. A lap file is saved at the lap transition, not continuously.

## Uninstallation

Close Assetto Corsa and run:

```cmd
uninstall.cmd "E:\SteamApp\steamapps\common\assettocorsa"
```

Only the nine known application files are removed. The telemetry directory, CSV files and other files are preserved. The application directory remains in place.


## Native WPF telemetry viewer (development)

The Lua recorder and HTML viewer remain separate from the desktop viewer. The Windows desktop viewer uses .NET 10, requires the .NET 10 Windows Desktop Runtime and has a separate solution at `viewer/ACInputTrace.slnx`.

The viewer header displays its assembly version and abbreviated source commit, with the full informational version available on hover. Builds from source archives without Git revision metadata explicitly indicate that the revision is unavailable. CI verifies the embedded revision against the checked-out commit. The revision identifies the committed source baseline; uncommitted local edits are not represented.

Open the **repository root** in VS Code (not only the `viewer` directory). Install the recommended Microsoft C# extension if prompted.

- **Ctrl+Shift+B** builds the solution.
- **F5** launches the WPF viewer using the `ACInputTrace WPF` debug configuration.
- **Terminal → Run Task → Run ACInputTrace Viewer** launches without debugging.
- **Terminal → Run Task → Test ACInputTrace** runs xUnit tests.

Alternatively, run `build-viewer.cmd` to build and test, then:

```cmd
dotnet run --project viewer\ACInputTrace.Viewer\ACInputTrace.Viewer.csproj
```

Open the Assetto Corsa `apps/lua/ACInputTrace/telemetry` directory in the viewer. The viewer saves the last selected directory in `%LOCALAPPDATA%\ACInputTrace\settings.json` and automatically discovers its sessions on startup when it still exists. After recording another session with the viewer open, click **Refresh telemetry** (or press **F5** in the viewer) to rediscover the current folder and select the newest loadable session. Use **Open telemetry folder** to choose a different folder. Discovery reads filenames, session descriptors and lap results only. The latest loadable selected session and, if necessary, one external reference session are read in full on demand; only the selected session is analyzed for the heatmap. Other sessions remain lightweight catalog entries. Recorder files are read using asynchronous sequential streams with a bounded read buffer, one file at a time. CSV/INI parsing, geometry and session analysis execute off the UI thread after the file read; the viewer awaits both stages without wrapping synchronous telemetry I/O in a background task. Changing the reference replaces the previous external session rather than growing a telemetry cache. Malformed lap/geometry contents are reported when the corresponding session is loaded. Missing directories or unreadable settings leave the viewer available for manual folder selection; import and settings failures are reported in the status summary and logged to the local viewer log. The importer groups files by the recorder's exact session identifier, prefers session-matched geometry, reports malformed or unmatched files, and treats missing validity information as unknown. Recordings remain read-only. No car, track, directory, or capture frequency is built into the viewer.

The viewer uses Microsoft.Extensions.Logging (typed `ILogger<T>` injection) with Serilog as its local file provider. Logs are written to `%LOCALAPPDATA%\ACInputTrace\logs\viewer-YYYYMMDD.log`, rolling daily or at 10 MiB, keeping the latest 14 files. They include startup, discovery/session/reference timings, import warnings and errors, and shutdown; no per-sample or per-frame events are logged. Log files may contain local paths and session identifiers; no logs or telemetry are sent off the machine.

**Initial desktop milestone:** select a session/lap/section/ghost, fit/pan/zoom or follow the car, play/pause/step through recorded samples, synchronize the ghost by distance or time, inspect heading/velocity and signed sideslip, seek the peak slip event, view synchronized traces and compare section timing/input metrics. The AI spline is opt-in. Track drawings are frozen and retained independently of the dynamic vehicle/cursor visuals; expensive chart paths are rebuilt only when the selection or layout changes. Actual frame rate must be benchmarked on Windows. The selected telemetry readouts use the same channel colors as the solid chart traces (speed blue, brake red, throttle green, steering gold, sideslip violet). Ghost readouts match the dashed amber traces; unrelated readouts remain neutral.

The desktop viewer opens in **Session overview**, with a valid-lap pace summary, a lap-by-section time-loss heatmap, and ranked section priorities. Each column uses the fastest measured continuous traversal from verified valid, complete lap recordings in the current session. Gray cells indicate unverified traversals or missing measurements; invalid laps never set the reference. Priorities default to median section loss across valid measurements (at least two), or can be ranked by the selected valid lap. Peak-specific comparisons are available for single-peak sections; the expandable peak breakdown shows elapsed time from the section entry and speed and brake at each numbered geometric peak against the same ghost traversal. Peaks are not verified driving apexes or causal driver diagnoses. Click a lap, lap time, or section column header to sort lap rows by their numeric value; the circuit column order does not change. Select a heatmap cell or Review to open the corresponding complete section and its local reference in **Lap replay**.

The Ghost selector defaults to **Personal best (auto)** and selects the fastest verified valid, complete lap from the catalog of compatible sessions, verifying the winning reference against its actual recorded telemetry before displaying it. **Session best (auto)** limits automatic selection to the current session. Both modes retain the fastest verified reference even when reviewing that very lap; self-comparison shows zero time difference wherever comparison data is available. If no eligible reference exists, no ghost is shown. The active reference is displayed beside the session summary. Choosing a specific ghost or Off disables automatic selection; switching sessions preserves either automatic mode or Off, while a manual selection resets to Personal best (auto). A heatmap review or Fastest valid section as ghost deliberately chooses that corner’s local reference; select either automatic mode to restore a full-lap reference.

The selector also lists candidate valid, complete laps from other catalog sessions when car/track/layout identifiers match. Track length, sample count, validity and world-space spline alignment are verified when an external reference is loaded; incompatible references are not used. If a candidate PB cannot be verified, the next eligible candidate is tried. External ghosts are labeled by recording timestamp. They use the selected session's section gates and never change its local fastest-section references or heatmap. For older recordings without a session descriptor, the importer recovers car/track identifiers from the recorder filename and infers the layout from the single matching manual geometry export. Cross-session comparison additionally checks positions along a verified complete legacy lap against that corridor; missing/ambiguous identity or incompatible geometry still prevents comparison. When nominal length is unavailable, the 3D spline length is estimated rather than using its shortened planar projection. Legacy geometry remains identified as manual/inferred.

In **Lap replay**, the section total versus the active ghost is shown before playback starts and does not change while scrubbing. It compares elapsed time between the same entry and exit gates, excluding differences inherited from previous corners. The synchronized section-delta trace starts at zero at entry and ends at the total; a rising trace means time is being lost. **Lap delta at position** is cumulative at the cursor when both recorded laps are complete. **Sector delta at pos** is the section-relative cursor delta, using the same comparison as the trace (including continuous sections of partial laps). **Sector summary (static)** is the fixed total versus the active ghost. Both cursor deltas are distance-aligned regardless of ghost synchronization mode. All three delta readouts use red for time lost, green for time gained and neutral text for zero at millisecond display precision; unavailable data is muted. For sections crossing start/finish, the cumulative delta extends the entry lap clock through the verified next lap. Full-circuit totals use recorded complete lap times. If either section has missing gates or discontinuous telemetry, its total and trace are unavailable.

Use the mouse wheel over the track map to zoom around the pointer (or around the selected car when Follow is enabled). The zoom slider remains synchronized and Fit restores the section or full-circuit view at the current orientation. Use the Rotation slider to rotate the map between −180° and +180°, or the −90° and +90° buttons for relative quarter turns; Reset rotation restores the original angle. Save orientation stores the angle per track layout in the viewer settings, shared across cars and sessions and restored on reopening the viewer. Corner numbers, text orientation and recorded data remain unchanged. Dragging the map pans and disables Follow. Drag the horizontal divider below the playback controls to resize the map and lower telemetry tabs, or the vertical divider beside the map to resize the live readout. A preview line keeps dragging responsive; the panes redraw at the new size on release.

The viewer still uses AI corridor offsets and ordinal curvature candidates, not verified legal track limits or official turn/apex definitions. Curvature candidates crossing the start/finish seam are not merged in this milestone. Missing vectors cannot yield measured sideslip. G is a smoothed kinematic estimate, not a simulator G sensor. Session names are derived from metadata; persistent custom renaming, more advanced diagnostic rules, and automatic live folder refresh are subsequent work.

- **Core:** recorder CSV ingestion, immutable sample/geometry models, motion, timing, corner/section analysis, frame sampling.
- **Viewer:** WPF presentation with CommunityToolkit.Mvvm, command bindings, separate session-import, replay and corner-analysis view models, a rendering clock and retained drawing controls. Shared brushes are in `Themes/DarkBrushes.xaml`; user-facing UI text is in `Resources/UiText.resx`.
- **Tests:** synthetic xUnit tests for the core, including missing/malformed data, alignment, geometry, motion and section metrics.

Repository coding conventions are in [AGENTS.md](AGENTS.md).
