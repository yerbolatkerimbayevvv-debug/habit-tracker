/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 09. SQL Server Agent: задания (Jobs) и расписания (Schedules)

   Силлабус: ЛЗ 14 «Создание Job и Schedule для автоматического резервного
             копирования и безопасного выполнения задач»

   ВАЖНО. Служба SQL Server Agent есть в редакциях Developer / Standard /
   Enterprise. В редакции Express её НЕТ: определения заданий в msdb
   создать можно, но запускать их некому. Для Express предусмотрена
   замена — Планировщик заданий Windows (scripts\schedule_backup_task.cmd),
   который по расписанию вызывает те же процедуры.

   Безопасное выполнение: владелец заданий — логин hta_job с минимальными
   правами (db_backupoperator + EXECUTE на две процедуры). Шаги T-SQL
   заданий, которыми владеет не-sysadmin, Agent выполняет от имени владельца.
   ===================================================================== */
USE msdb;
GO
SET NOCOUNT ON;

DECLARE @isExpress BIT = CASE WHEN CAST(SERVERPROPERTY('EngineEdition') AS INT) = 4 THEN 1 ELSE 0 END;
DECLARE @jobFull   SYSNAME = N'HabitTrackerApp - Full backup (nightly)';
DECLARE @jobLog    SYSNAME = N'HabitTrackerApp - Log backup (hourly)';
DECLARE @schFullId INT, @schLogId INT;

IF @isExpress = 1
    PRINT N'Редакция Express: службы SQL Server Agent нет. Задания будут только описаны в msdb; для запуска по расписанию используйте scripts\schedule_backup_task.cmd.';

BEGIN TRY
    /* Владелец заданий должен быть пользователем msdb с ролью SQLAgentUserRole */
    IF DATABASE_PRINCIPAL_ID(N'hta_job') IS NULL
        CREATE USER hta_job FOR LOGIN hta_job;
    ALTER ROLE SQLAgentUserRole ADD MEMBER hta_job;

    /* Повторный запуск: удаляем прежние версии заданий вместе с расписаниями */
    IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = @jobFull)
        EXEC msdb.dbo.sp_delete_job @job_name = @jobFull, @delete_unused_schedule = 1;
    IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = @jobLog)
        EXEC msdb.dbo.sp_delete_job @job_name = @jobLog, @delete_unused_schedule = 1;

    /* ================= Задание 1: ночная полная копия ================= */
    EXEC msdb.dbo.sp_add_job
         @job_name         = @jobFull,
         @enabled          = 1,
         @description      = N'Полная резервная копия базы HabitTrackerApp и очистка журнала аудита.',
         @category_name    = N'Database Maintenance',
         @owner_login_name = N'hta_job';

    EXEC msdb.dbo.sp_add_jobstep
         @job_name          = @jobFull,
         @step_id           = 1,
         @step_name         = N'Полная резервная копия',
         @subsystem         = N'TSQL',
         @database_name     = N'HabitTrackerApp',
         @command           = N'EXEC dbo.usp_BackupDatabase @BackupType = ''FULL'';',
         @retry_attempts    = 1,
         @retry_interval    = 5,       -- минут
         @on_success_action = 3,       -- перейти к следующему шагу
         @on_fail_action    = 2;       -- завершить задание с ошибкой

    EXEC msdb.dbo.sp_add_jobstep
         @job_name          = @jobFull,
         @step_id           = 2,
         @step_name         = N'Очистка журнала аудита старше 90 дней',
         @subsystem         = N'TSQL',
         @database_name     = N'HabitTrackerApp',
         @command           = N'EXEC dbo.usp_PurgeAuditLog @KeepDays = 90;',
         @on_success_action = 1,       -- завершить задание успешно
         @on_fail_action    = 2;

    EXEC msdb.dbo.sp_add_schedule
         @schedule_name     = N'HabitTrackerApp - ежедневно в 02:00',
         @enabled           = 1,
         @freq_type         = 4,       -- ежедневно
         @freq_interval     = 1,       -- каждый день
         @active_start_time = 20000,   -- 02:00:00 (формат ЧЧММСС)
         @schedule_id       = @schFullId OUTPUT;

    EXEC msdb.dbo.sp_attach_schedule @job_name = @jobFull, @schedule_id = @schFullId;
    EXEC msdb.dbo.sp_add_jobserver   @job_name = @jobFull, @server_name = N'(local)';

    /* ================= Задание 2: ежечасная копия журнала ================= */
    EXEC msdb.dbo.sp_add_job
         @job_name         = @jobLog,
         @enabled          = 1,
         @description      = N'Резервная копия журнала транзакций базы HabitTrackerApp.',
         @category_name    = N'Database Maintenance',
         @owner_login_name = N'hta_job';

    EXEC msdb.dbo.sp_add_jobstep
         @job_name          = @jobLog,
         @step_id           = 1,
         @step_name         = N'Копия журнала транзакций',
         @subsystem         = N'TSQL',
         @database_name     = N'HabitTrackerApp',
         @command           = N'EXEC dbo.usp_BackupDatabase @BackupType = ''LOG'';',
         @on_success_action = 1,
         @on_fail_action    = 2;

    EXEC msdb.dbo.sp_add_schedule
         @schedule_name        = N'HabitTrackerApp - каждый час',
         @enabled              = 1,
         @freq_type            = 4,    -- ежедневно
         @freq_interval        = 1,
         @freq_subday_type     = 8,    -- единица повтора в течение дня: часы
         @freq_subday_interval = 1,    -- каждый 1 час
         @active_start_time    = 3000, -- начиная с 00:30:00
         @schedule_id          = @schLogId OUTPUT;

    EXEC msdb.dbo.sp_attach_schedule @job_name = @jobLog, @schedule_id = @schLogId;
    EXEC msdb.dbo.sp_add_jobserver   @job_name = @jobLog, @server_name = N'(local)';

    PRINT N'Задания SQL Server Agent созданы: «' + @jobFull + N'» и «' + @jobLog + N'».';
END TRY
BEGIN CATCH
    PRINT N'Не удалось создать задания SQL Server Agent: ' + ERROR_MESSAGE();
    IF @isExpress = 0
        THROW;     -- в полноценной редакции это настоящая ошибка
END CATCH;
GO

/* Проверка: задания, шаги и расписания */
SELECT  j.name AS [Задание], j.enabled AS [Включено], SUSER_SNAME(j.owner_sid) AS [Владелец],
        s.step_id AS [Шаг], s.step_name AS [Название шага], s.database_name AS [База], s.command AS [Команда]
FROM msdb.dbo.sysjobs AS j
JOIN msdb.dbo.sysjobsteps AS s ON s.job_id = j.job_id
WHERE j.name LIKE N'HabitTrackerApp%'
ORDER BY j.name, s.step_id;

SELECT  j.name AS [Задание], sc.name AS [Расписание], sc.enabled AS [Включено],
        sc.freq_type, sc.freq_interval, sc.freq_subday_type, sc.freq_subday_interval, sc.active_start_time
FROM msdb.dbo.sysjobs AS j
JOIN msdb.dbo.sysjobschedules AS js ON js.job_id = j.job_id
JOIN msdb.dbo.sysschedules    AS sc ON sc.schedule_id = js.schedule_id
WHERE j.name LIKE N'HabitTrackerApp%'
ORDER BY j.name;
GO
