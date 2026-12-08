@echo off
rem Restarts the SQL Server (SQLEXPRESS) service, for example after switching to mixed authentication mode.
rem Run as administrator: right click - "Run as administrator".
net session >nul 2>&1
if errorlevel 1 (
    echo Administrator rights are required. Right click this file and choose "Run as administrator".
    pause
    exit /b 1
)

net stop "MSSQL$SQLEXPRESS" /y
net start "MSSQL$SQLEXPRESS"
pause
