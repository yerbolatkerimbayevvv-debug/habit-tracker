@echo off
rem Habit Tracker: install the database with sqlcmd (optional).
rem The same scripts can be run from the "Setup" page of the application or from SSMS.
rem Usage: setup.cmd [server]     default server: .\SQLEXPRESS
setlocal
cd /d "%~dp0"
chcp 65001 >nul

set "SERVER=.\SQLEXPRESS"
if not "%~1"=="" set "SERVER=%~1"

where sqlcmd >nul 2>nul
if errorlevel 1 (
    echo sqlcmd was not found. Start run.cmd and use the "Setup" page of the application instead.
    pause
    exit /b 1
)

echo Installing database HabitTrackerApp on %SERVER%
echo WARNING: tables are re-created, existing data of HabitTrackerApp will be lost.
pause

for %%f in (01_database 02_tables 03_seed_data 04_views_functions_procedures 05_triggers 06_transactions 07_backup_procedures 08_security 09_agent_jobs) do (
    echo.
    echo === sql\%%f.sql
    sqlcmd -S "%SERVER%" -E -C -b -f 65001 -i "sql\%%f.sql"
    if errorlevel 1 (
        echo FAILED: sql\%%f.sql
        pause
        exit /b 1
    )
)

echo.
echo Done. Database HabitTrackerApp is installed.
pause
