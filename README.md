# ACInputTrace

Lightweight input visualization and offline lap telemetry analysis for Assetto Corsa.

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
    settings.lua
    telemetry_viewer.html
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

Without an argument the script prompts for the installation directory. Press Enter to use `E:\SteamApp\steamapps\common\assettocorsa` (the current script default; enter your own path if different). The script checks for `acs.exe` and copies and verifies the seven application files to `apps/lua/ACInputTrace/`. Run it again to update. The installer creates `telemetry/` and retains existing recordings.

## Usage

Enable the Lua app in CSP/Assetto Corsa as needed and open ACInputTrace from the in-game app sidebar. The live graph shows brake (red), throttle (green) and absolute steering (yellow). Move or resize the app as needed.

Lap CSV files and session results are written to `apps/lua/ACInputTrace/telemetry/` when laps finish. Open `telemetry_viewer.html` in your browser and drag one or more lap CSV files into it. Click the track to inspect a section, adjust the selection width and compare laps. The viewer works locally and does not upload data. Track percentages are used instead of verified corner numbering.

## Settings

Open the native settings panel from the overlay title bar. Recording is enabled by default; disabling it leaves the live graph running. Re-enabling waits for the next lap boundary. Retention defaults to 100 lap files across all sessions, cars and tracks; 0 disables cleanup. Cleanup runs after successful lap export, removes oldest recognized lap files and preserves results CSVs. The settings panel also opens the telemetry folder and local viewer.

## Experimental track geometry export

While stationary in a loaded session, open the settings panel and select **Export track geometry**. The app writes `track_geometry_<track>_<layout>_<timestamp>.csv` to the same telemetry folder and reports sample count, minimum/maximum summed width and suspicious offsets. The lap recorder and its CSV format are unchanged. Retention does not remove geometry exports.

The CSV contains:

| Field | Meaning |
|---|---|
| progress | Normalized AI spline progress (0 inclusive, 1 exclusive) |
| x, y, z | Spline world coordinates (m) |
| side_x_m, side_y_m | Raw components returned by CSP's `ac.getTrackAISplineSides(progress)` |

Sampling is approximately one metre of normalized reference-spline distance per row. The offsets are deliberately kept in CSP's native order pending validation against a real circuit. The sum of both offsets is the nominal AI corridor width. Negative offsets or nonpositive widths are preserved for investigation and counted as suspicious; nonfinite results abort the export.

This is an experimental AI driving corridor, **not verified legal track limits or exact painted edges**. The reference line is not necessarily the centreline. To reconstruct the two sides in X/Z, the [CSP DynamicReturn app](https://github.com/ac-custom-shaders-patch/app-csp-defaults/blob/7b9a279919ecc44cf0903dbb30547c53d03a2561/DynamicReturn/DynamicReturn.lua) demonstrates the offset convention: the first component is applied along the cross product of the backward spline tangent and world down; the second in the opposite direction. Validate the first export against recorded laps and known track features before using the corridor for diagnostics.

No geometry sampling occurs during normal 60 Hz recording. Export is manual, independent of lap completion, and available even with recording disabled. If CSP does not expose the required API, the settings panel reports an error without interrupting the recorder.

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
| x, y, z | World coordinates |

Results CSV: session, lap, lap_time (HH:mm:ss.fff; older files use seconds), valid, complete, samples. The initial recorded lap can be partial. A lap file is saved at the lap transition, not continuously.

## Uninstallation

Close Assetto Corsa and run:

```cmd
uninstall.cmd "E:\SteamApp\steamapps\common\assettocorsa"
```

Only the seven known application files are removed. The telemetry directory, CSV files and other files are preserved. The application directory remains in place.
