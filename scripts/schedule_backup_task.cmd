@echo off
rem Replacement for a SQL Server Agent job on SQL Server Express:
rem creates a Windows Task Scheduler task that makes a full backup every day at 02:00.
setlocal
set "TASK=HabitTrackerApp Nightly Full Backup"

where sqlcmd >nul 2>nul
if errorlevel 1 (
    echo sqlcmd was not found. Install "SQL Server command line utilities" first.
    pause
    exit /b 1
)

schtasks /Create /TN "%TASK%" /TR "\"%~dp0backup_full.cmd\"" /SC DAILY /ST 02:00 /F
if errorlevel 1 (
    echo Failed to create the task.
    pause
    exit /b 1
)

echo.
echo Task "%TASK%" is created.
echo   Show:    schtasks /Query  /TN "%TASK%" /V /FO LIST
echo   Run now: schtasks /Run    /TN "%TASK%"
echo   Remove:  schtasks /Delete /TN "%TASK%" /F
echo Log file:  %~dp0backup_task.log
pause
