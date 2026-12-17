@echo off
setlocal
set "hosePlugin=%~dp0SentryHose.dll"
if not exist "%hosePlugin%" set "hosePlugin=%USERPROFILE%\Desktop\Games\SE2\se2-sentry-hose-conveyer\SentryHose.dll"
if not exist "%hosePlugin%" (
    echo Build the Plugin project first.
    pause
    exit /b 1
)
tasklist /FI "IMAGENAME eq SpaceEngineers2.exe" /NH | findstr /I /C:"SpaceEngineers2.exe" >nul
if not errorlevel 1 (
    echo Save your game and exit Space Engineers 2 before starting Sentry Hose.
    pause
    exit /b 1
)
set "planner=%~dp0..\se2-sentrys-build-planner\BuildPlanner.dll"
if not exist "%planner%" set "planner=%USERPROFILE%\Desktop\Games\SE2\se2-sentrys-build-planner\BuildPlanner.dll"
if exist "%planner%" set "hosePlugin=%planner%;%hosePlugin%"
start "" "%ProgramFiles(x86)%\Steam\steam.exe" -applaunch 1133870 "-plugins:%hosePlugin%"


