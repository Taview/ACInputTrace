@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "AC=%~1"
if defined AC goto validate
set "AC=E:\SteamApp\steamapps\common\assettocorsa"
echo Default: "%AC%"
set /p "AC=Assetto Corsa path (Enter for default): "
:validate
set "AC=%AC:"=%"
for %%I in ("%AC%") do set "AC=%%~fI"
set "DEST=%AC%\apps\lua\ACInputTrace"
set "SRC=%~dp0src"
set "FILES=manifest.ini ACInputTrace.lua telemetry.lua track_geometry.lua track_sections.lua settings.lua telemetry_viewer.html session_replay.html icon.png"
echo Game: "%AC%"
echo Target: "%DEST%"
if not exist "%AC%\acs.exe" goto invalid
if not exist "%DEST%\." goto absent
echo Existing target contents:
dir /a /b "%DEST%"
echo Only the nine named application files will be removed.
pause
for %%F in (%FILES%) do (
    if exist "%DEST%\%%F" (
        echo Deleting "%DEST%\%%F"
        del /q "%DEST%\%%F"
        if exist "%DEST%\%%F" (
            echo ERROR: File still exists: %%F
            goto fail
        )
        echo Verified removed: %%F
    ) else (
        echo Already absent: %%F
    )
)
for %%F in (%FILES%) do if exist "%DEST%\%%F" goto fail
echo Remaining contents preserved:
dir /a /b "%DEST%"
echo SUCCESS: All nine application files are absent.
pause
exit /b 0
:absent
echo Application directory does not exist. Nothing to remove.
pause
exit /b 0
:invalid
echo ERROR: acs.exe not found.
:fail
echo FAILED. Check the output above.
pause
exit /b 1

