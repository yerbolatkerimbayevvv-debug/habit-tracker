@echo off
rem Habit Tracker: build and run the web application, then open the browser.
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
    echo .NET SDK was not found. Install .NET SDK 9 or later from https://dotnet.microsoft.com/download
    pause
    exit /b 1
)

echo Starting Habit Tracker at http://localhost:5080
echo The first start restores the NuGet package and builds the project, please wait.
echo Close this window or press Ctrl+C to stop the application.
echo.

rem Open the browser as soon as the application answers.
start "" /min powershell -NoProfile -WindowStyle Hidden -Command "for($i=0;$i -lt 180;$i++){ try { Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:5080/Syllabus' -TimeoutSec 2 | Out-Null; Start-Process 'http://localhost:5080'; break } catch { Start-Sleep -Seconds 1 } }"

cd /d "%~dp0src\HabitTracker.Web"
set DOTNET_WATCH_SUPPRESS_LAUNCH_BROWSER=1
dotnet watch run --non-interactive

echo.
echo The application has stopped.
pause
