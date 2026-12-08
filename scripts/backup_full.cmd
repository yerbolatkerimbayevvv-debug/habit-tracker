@echo off
rem Full backup of HabitTrackerApp through the stored procedure.
rem Used by Windows Task Scheduler on SQL Server Express (there is no SQL Server Agent in Express).
rem Usage: backup_full.cmd [server]     default server: .\SQLEXPRESS
setlocal
set "SERVER=.\SQLEXPRESS"
if not "%~1"=="" set "SERVER=%~1"

echo [%date% %time%] backup started >> "%~dp0backup_task.log"
sqlcmd -S "%SERVER%" -E -C -b -d HabitTrackerApp -Q "EXEC dbo.usp_BackupDatabase @BackupType = 'FULL'; EXEC dbo.usp_PurgeAuditLog @KeepDays = 90;" >> "%~dp0backup_task.log" 2>&1
echo [%date% %time%] exit code %errorlevel% >> "%~dp0backup_task.log"
