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
    telemetry_viewer.html
    icon.png
  install.cmd
  uninstall.cmd
  README.md
  .gitignore
```

## Installation and updates

Close Assetto Corsa before installing or updating. Place the four existing application files in `src/` and run:

```cmd
install.cmd "E:\SteamApp\steamapps\common\assettocorsa"
```

Without an argument the script prompts for the installation directory. Press Enter to use the standard Steam path under Program Files (x86). The script checks for `acs.exe` and copies the four application files to `apps/lua/ACInputTrace/`. Run it again to update. Existing CSV files are retained.

## Usage

Enable the Lua app in CSP/Assetto Corsa as needed and open ACInputTrace from the in-game app sidebar. The live graph shows brake (red), throttle (green) and absolute steering (yellow). Move or resize the app as needed.

Lap CSV files and session results are written to the installed app directory when laps finish. Open `telemetry_viewer.html` in your browser and drag one or more lap CSV files into it. Click the track to inspect a section, adjust the selection width and compare laps. The viewer works locally and does not upload data. Track percentages are used instead of verified corner numbering.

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

Results CSV: session, lap, lap_time (seconds), valid, complete, samples. The initial recorded lap can be partial. A lap file is saved at the lap transition, not continuously.

## Uninstallation

Close Assetto Corsa and run:

```cmd
uninstall.cmd "E:\SteamApp\steamapps\common\assettocorsa"
```

Only the four known application files are removed. CSV files and other files are preserved. The application directory is removed only if empty.
