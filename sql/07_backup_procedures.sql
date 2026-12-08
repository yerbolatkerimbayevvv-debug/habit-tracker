/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 07. Процедуры резервного копирования и сопровождения

   Силлабус: ЛЗ 13 «Создание резервной копии базы проекта и восстановление
             после моделируемого сбоя» (Full, Differential, Log Backup)
             ЛЗ 14 — эти процедуры вызываются шагами заданий SQL Server Agent

   Полный сценарий Backup/Restore для SSMS: sql/demo/lab13_backup_restore.sql
   ===================================================================== */
USE HabitTrackerApp;
GO

/* Резервная копия в папку резервных копий экземпляра.
   @BackupType: FULL — полная, DIFF — разностная, LOG — журнал транзакций. */
CREATE OR ALTER PROCEDURE dbo.usp_BackupDatabase
    @BackupType VARCHAR(4)    = 'FULL',
    @BackupFile NVARCHAR(400) = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    SET @BackupType = UPPER(@BackupType);
    IF @BackupType NOT IN ('FULL', 'DIFF', 'LOG')
        THROW 50040, N'Тип копии должен быть FULL, DIFF или LOG.', 1;

    /* Разностная копия и копия журнала опираются на полную копию */
    IF @BackupType IN ('DIFF', 'LOG')
       AND NOT EXISTS (SELECT 1 FROM sys.database_files WHERE type = 0 AND differential_base_lsn IS NOT NULL)
        THROW 50041, N'Сначала создайте полную резервную копию (FULL).', 1;

    IF @BackupType = 'LOG'
       AND EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID() AND recovery_model_desc = N'SIMPLE')
        THROW 50042, N'Копия журнала невозможна в модели восстановления SIMPLE. Нужна FULL.', 1;

    DECLARE @db   SYSNAME        = DB_NAME();
    DECLARE @dir  NVARCHAR(300)  = COALESCE(CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS NVARCHAR(300)),
                                            CAST(SERVERPROPERTY('InstanceDefaultDataPath')   AS NVARCHAR(300)));
    DECLARE @sep  NCHAR(1)       = CASE WHEN CHARINDEX(N'/', @dir) > 0 THEN N'/' ELSE N'\' END;
    DECLARE @name NVARCHAR(128)  = @db + N' ' + @BackupType + N' ' + CONVERT(NVARCHAR(19), SYSDATETIME(), 120);

    IF RIGHT(@dir, 1) NOT IN (N'\', N'/') SET @dir = @dir + @sep;

    SET @BackupFile = @dir + @db + N'_' + @BackupType + N'_'
                    + FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmmss')
                    + CASE WHEN @BackupType = 'LOG' THEN N'.trn' ELSE N'.bak' END;

    IF @BackupType = 'FULL'
        BACKUP DATABASE @db TO DISK = @BackupFile
        WITH INIT, CHECKSUM, NAME = @name;
    ELSE IF @BackupType = 'DIFF'
        BACKUP DATABASE @db TO DISK = @BackupFile
        WITH DIFFERENTIAL, INIT, CHECKSUM, NAME = @name;
    ELSE
        BACKUP LOG @db TO DISK = @BackupFile
        WITH INIT, CHECKSUM, NAME = @name;

    PRINT N'Резервная копия (' + @BackupType + N') создана: ' + @BackupFile;
END;
GO

/* Сопровождение: удаление старых записей журнала аудита. */
CREATE OR ALTER PROCEDURE dbo.usp_PurgeAuditLog
    @KeepDays INT = 90
AS
BEGIN
    SET NOCOUNT ON;

    IF @KeepDays IS NULL OR @KeepDays < 1
        THROW 50043, N'Срок хранения должен быть не меньше 1 дня.', 1;

    DELETE FROM dbo.AuditLog
    WHERE ChangedAt < DATEADD(DAY, -@KeepDays, SYSDATETIME());

    PRINT N'Удалено записей аудита: ' + CAST(@@ROWCOUNT AS NVARCHAR(20));
END;
GO
