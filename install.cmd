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
echo Source: "%SRC%"
for %%F in (%FILES%) do (
    if not exist "%SRC%\%%F" (
        echo ERROR: Missing source %%F
        goto fail
    )
)
echo Existing target contents:
if exist "%DEST%\." dir /a /b "%DEST%"
pause
if not exist "%DEST%\." mkdir "%DEST%"
if not exist "%DEST%\." goto fail
if not exist "%DEST%\telemetry\." mkdir "%DEST%\telemetry"
if not exist "%DEST%\telemetry\." goto fail
for %%F in (%FILES%) do (
    echo Copying "%SRC%\%%F" to "%DEST%\%%F"
    copy /b /y "%SRC%\%%F" "%DEST%\%%F"
    if errorlevel 1 goto fail
    fc /b "%SRC%\%%F" "%DEST%\%%F" >nul
    if errorlevel 1 goto fail
    echo Verified: %%F
)
echo Final target contents:
dir /a /b "%DEST%"
echo SUCCESS: All nine application files verified. Telemetry preserved.
pause
exit /b 0
:invalid
echo ERROR: acs.exe not found.
:fail
echo FAILED. Check the output above.
pause
exit /b 1

