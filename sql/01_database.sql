/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 01. Создание базы данных и первичная конфигурация

   Силлабус: ЛЗ 1 «Установка и настройка SQL Server и SSMS.
             Создание базы данных и первичная конфигурация»

   Запуск: SSMS (F5), sqlcmd -S .\SQLEXPRESS -E -i 01_database.sql
           или страница «Установка БД» в приложении.
   ===================================================================== */
USE master;
GO

IF DB_ID(N'HabitTrackerApp') IS NULL
BEGIN
    CREATE DATABASE HabitTrackerApp;
    PRINT N'База данных HabitTrackerApp создана.';
END
ELSE
    PRINT N'База данных HabitTrackerApp уже существует — создание пропущено.';
GO

/* ---------- Первичная конфигурация ---------- */
ALTER DATABASE HabitTrackerApp SET RECOVERY FULL;           -- полная модель восстановления: нужна для копий журнала (ЛЗ 13)
ALTER DATABASE HabitTrackerApp SET AUTO_CLOSE OFF;          -- в Express по умолчанию ON: база закрывается без подключений
ALTER DATABASE HabitTrackerApp SET AUTO_SHRINK OFF;         -- автосжатие фрагментирует индексы
ALTER DATABASE HabitTrackerApp SET PAGE_VERIFY CHECKSUM;    -- контрольные суммы страниц
ALTER DATABASE HabitTrackerApp SET RECURSIVE_TRIGGERS OFF;  -- триггер не запускает сам себя (ЛЗ 6)
GO

/* Шаг прироста файлов: фиксированный размер вместо процентов */
DECLARE @dataFile SYSNAME = (SELECT TOP (1) name FROM sys.master_files
                             WHERE database_id = DB_ID(N'HabitTrackerApp') AND type = 0 ORDER BY file_id);
DECLARE @logFile  SYSNAME = (SELECT TOP (1) name FROM sys.master_files
                             WHERE database_id = DB_ID(N'HabitTrackerApp') AND type = 1 ORDER BY file_id);
DECLARE @sql NVARCHAR(MAX) =
      N'ALTER DATABASE HabitTrackerApp MODIFY FILE (NAME = ' + QUOTENAME(@dataFile) + N', FILEGROWTH = 64MB);'
    + N'ALTER DATABASE HabitTrackerApp MODIFY FILE (NAME = ' + QUOTENAME(@logFile)  + N', FILEGROWTH = 64MB);';
EXEC (@sql);
GO

/* Проверка результата */
SELECT  d.name                    AS [База],
        d.state_desc              AS [Состояние],
        d.recovery_model_desc     AS [Модель восстановления],
        d.compatibility_level     AS [Уровень совместимости],
        d.collation_name          AS [Сортировка],
        d.is_auto_close_on        AS [AUTO_CLOSE],
        d.page_verify_option_desc AS [PAGE_VERIFY]
FROM sys.databases AS d
WHERE d.name = N'HabitTrackerApp';

SELECT  f.name                AS [Логическое имя],
        f.type_desc           AS [Тип],
        f.physical_name       AS [Файл],
        f.size * 8 / 1024     AS [Размер, МБ]
FROM sys.master_files AS f
WHERE f.database_id = DB_ID(N'HabitTrackerApp');
GO
