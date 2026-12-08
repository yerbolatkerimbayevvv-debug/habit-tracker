/* =====================================================================
   HabitTrackerApp — демонстрация для SSMS
   ЛЗ 13 «Создание резервной копии базы проекта и восстановление после
          моделируемого сбоя»: Full -> Differential -> Log -> сбой -> Restore

   Весь сценарий — один пакет (переменные с именами файлов живут до конца).
   Перед запуском закройте приложение или выйдите из него: при восстановлении
   все подключения к базе разрываются.
   То же самое по кнопкам делает страница «Резервные копии» приложения.
   ===================================================================== */
USE master;
GO
SET NOCOUNT ON;

DECLARE @dir NVARCHAR(300) = COALESCE(CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS NVARCHAR(300)),
                                      CAST(SERVERPROPERTY('InstanceDefaultDataPath')   AS NVARCHAR(300)));
IF RIGHT(@dir, 1) NOT IN (N'\', N'/')
    SET @dir = @dir + CASE WHEN CHARINDEX(N'/', @dir) > 0 THEN N'/' ELSE N'\' END;

DECLARE @stamp NVARCHAR(20)  = FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmmss');
DECLARE @full  NVARCHAR(400) = @dir + N'HabitTrackerApp_demo_' + @stamp + N'_full.bak';
DECLARE @diff  NVARCHAR(400) = @dir + N'HabitTrackerApp_demo_' + @stamp + N'_diff.bak';
DECLARE @log   NVARCHAR(400) = @dir + N'HabitTrackerApp_demo_' + @stamp + N'_log.trn';

/* ---------- 1. Полная копия (Full) ---------- */
BACKUP DATABASE HabitTrackerApp TO DISK = @full WITH INIT, CHECKSUM, NAME = N'HabitTrackerApp demo FULL';

/* ---------- 2. Изменение данных и разностная копия (Differential) ---------- */
INSERT INTO HabitTrackerApp.dbo.Categories (Name) VALUES (N'Создана после FULL');
BACKUP DATABASE HabitTrackerApp TO DISK = @diff WITH DIFFERENTIAL, INIT, CHECKSUM, NAME = N'HabitTrackerApp demo DIFF';

/* ---------- 3. Ещё изменение и копия журнала (Log) ---------- */
INSERT INTO HabitTrackerApp.dbo.Categories (Name) VALUES (N'Создана после DIFF');
BACKUP LOG HabitTrackerApp TO DISK = @log WITH INIT, CHECKSUM, NAME = N'HabitTrackerApp demo LOG';

/* Проверка читаемости копий без восстановления */
RESTORE VERIFYONLY FROM DISK = @full WITH CHECKSUM;
RESTORE VERIFYONLY FROM DISK = @diff WITH CHECKSUM;
RESTORE VERIFYONLY FROM DISK = @log  WITH CHECKSUM;

SELECT N'до сбоя' AS [Момент],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.Habits)     AS [Привычек],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.HabitLogs)  AS [Отметок],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.Categories) AS [Категорий];

/* ---------- 4. Моделируемый сбой: «случайно» удалены все привычки ---------- */
DELETE FROM HabitTrackerApp.dbo.Habits;        -- каскадно удаляет отметки и цели

SELECT N'после сбоя' AS [Момент],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.Habits)     AS [Привычек],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.HabitLogs)  AS [Отметок],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.Categories) AS [Категорий];

/* ---------- 5. Восстановление: Full -> Differential -> Log ---------- */
ALTER DATABASE HabitTrackerApp SET OFFLINE WITH ROLLBACK IMMEDIATE;            -- отключаем всех от базы

RESTORE DATABASE HabitTrackerApp FROM DISK = @full WITH REPLACE, NORECOVERY;   -- база остаётся в состоянии RESTORING
RESTORE DATABASE HabitTrackerApp FROM DISK = @diff WITH NORECOVERY;            -- накатываем разностную копию
RESTORE LOG      HabitTrackerApp FROM DISK = @log  WITH RECOVERY;              -- журнал и перевод в рабочее состояние

/* ---------- 6. Проверка работоспособности после восстановления ---------- */
SELECT name AS [База], state_desc AS [Состояние], user_access_desc AS [Доступ], recovery_model_desc AS [Модель]
FROM sys.databases WHERE name = N'HabitTrackerApp';

SELECT N'после восстановления' AS [Момент],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.Habits)     AS [Привычек],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.HabitLogs)  AS [Отметок],
       (SELECT COUNT(*) FROM HabitTrackerApp.dbo.Categories) AS [Категорий];

SELECT Name AS [Категории из DIFF и LOG восстановлены]
FROM HabitTrackerApp.dbo.Categories WHERE Name LIKE N'Создана после%';

DBCC CHECKDB (N'HabitTrackerApp') WITH NO_INFOMSGS;       -- нет сообщений = ошибок целостности нет

/* ---------- 7. Уборка демонстрационных строк ---------- */
DELETE FROM HabitTrackerApp.dbo.Categories WHERE Name LIKE N'Создана после%';

PRINT N'Готово. Файлы копий: ' + @full + N'; ' + @diff + N'; ' + @log;
GO

/* История копий и восстановлений хранится в msdb */
SELECT TOP (10)
        CASE bs.type WHEN 'D' THEN N'FULL' WHEN 'I' THEN N'DIFF' WHEN 'L' THEN N'LOG' END AS [Тип],
        bs.backup_finish_date AS [Завершена],
        CAST(bs.backup_size / 1048576.0 AS DECIMAL(10, 2)) AS [Размер, МБ],
        bmf.physical_device_name AS [Файл]
FROM msdb.dbo.backupset AS bs
JOIN msdb.dbo.backupmediafamily AS bmf ON bmf.media_set_id = bs.media_set_id
WHERE bs.database_name = N'HabitTrackerApp'
ORDER BY bs.backup_set_id DESC;

SELECT TOP (5) restore_date AS [Восстановлено], restore_type AS [Тип], user_name AS [Кем]
FROM msdb.dbo.restorehistory
WHERE destination_database_name = N'HabitTrackerApp'
ORDER BY restore_history_id DESC;
GO
