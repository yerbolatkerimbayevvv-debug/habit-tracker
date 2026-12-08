/* =====================================================================
   HabitTrackerApp — демонстрация для SSMS
   ЛЗ 8 «Logins, Users, Roles, GRANT, DENY и REVOKE» — проверка прав

   Выполняется под владельцем базы (Windows-аутентификация).
   EXECUTE AS USER временно переключает контекст на другого пользователя,
   REVERT возвращает обратно. Данные не меняются: всё откатывается.
   ===================================================================== */
USE HabitTrackerApp;
GO

/* 0. Кто я сейчас */
SELECT SUSER_SNAME() AS [Login], USER_NAME() AS [User базы], ORIGINAL_LOGIN() AS [Исходный Login];
GO

/* ---------- 1. Читатель (hta_viewer): только SELECT ---------- */
EXECUTE AS USER = N'hta_viewer';

SELECT  USER_NAME()                                               AS [Сейчас я],
        IS_ROLEMEMBER(N'role_habit_viewer')                       AS [В роли viewer],
        HAS_PERMS_BY_NAME(N'dbo.Habits',   N'OBJECT', N'SELECT')  AS [SELECT Habits],
        HAS_PERMS_BY_NAME(N'dbo.Habits',   N'OBJECT', N'INSERT')  AS [INSERT Habits],
        HAS_PERMS_BY_NAME(N'dbo.AuditLog', N'OBJECT', N'SELECT')  AS [SELECT AuditLog];

SELECT TOP (3) Title FROM dbo.Habits ORDER BY Title;              -- разрешено: есть GRANT SELECT

BEGIN TRY
    INSERT INTO dbo.Categories (Name) VALUES (N'Попытка читателя');   -- GRANT нет -> ошибка 229
END TRY
BEGIN CATCH
    SELECT N'INSERT без GRANT' AS [Проверка], ERROR_NUMBER() AS [Номер], ERROR_MESSAGE() AS [Сообщение];
END CATCH;

BEGIN TRY
    SELECT TOP (1) * FROM dbo.AuditLog;                               -- явный DENY -> ошибка 229
END TRY
BEGIN CATCH
    SELECT N'SELECT при DENY' AS [Проверка], ERROR_NUMBER() AS [Номер], ERROR_MESSAGE() AS [Сообщение];
END CATCH;

REVERT;
GO

/* ---------- 2. Редактор (hta_editor): изменяет, но не удаляет привычки ---------- */
EXECUTE AS USER = N'hta_editor';

SELECT * FROM sys.fn_my_permissions(N'dbo.Habits', N'OBJECT');        -- действующие права на таблицу

BEGIN TRANSACTION;
    UPDATE dbo.Habits SET Description = N'Изменено редактором'        -- разрешено: GRANT UPDATE
    WHERE HabitId = (SELECT MIN(HabitId) FROM dbo.Habits);
    SELECT N'UPDATE выполнен' AS [Проверка], @@ROWCOUNT AS [Строк];
ROLLBACK TRANSACTION;

BEGIN TRY
    DELETE FROM dbo.Habits WHERE HabitId = -1;                        -- DENY DELETE -> ошибка 229
END TRY
BEGIN CATCH
    SELECT N'DELETE при DENY' AS [Проверка], ERROR_NUMBER() AS [Номер], ERROR_MESSAGE() AS [Сообщение];
END CATCH;

REVERT;
GO

/* ---------- 3. DENY сильнее GRANT ---------- */
GRANT SELECT ON dbo.AuditLog TO hta_viewer;        -- прямой GRANT пользователю...
EXECUTE AS USER = N'hta_viewer';
    SELECT HAS_PERMS_BY_NAME(N'dbo.AuditLog', N'OBJECT', N'SELECT') AS [SELECT AuditLog при GRANT + DENY (0 = запрещено)];
REVERT;
REVOKE SELECT ON dbo.AuditLog FROM hta_viewer;     -- ...убираем его: REVOKE снимает и GRANT, и DENY
GO

/* ---------- 4. Администратор данных (hta_admin) ---------- */
EXECUTE AS USER = N'hta_admin';
    SELECT  HAS_PERMS_BY_NAME(N'dbo.Habits',          N'OBJECT', N'DELETE')  AS [DELETE Habits],
            HAS_PERMS_BY_NAME(N'dbo.AuditLog',        N'OBJECT', N'SELECT')  AS [SELECT AuditLog],
            HAS_PERMS_BY_NAME(N'dbo.usp_MergeHabits', N'OBJECT', N'EXECUTE') AS [EXECUTE usp_MergeHabits],
            HAS_PERMS_BY_NAME(DB_NAME(),              N'DATABASE', N'BACKUP DATABASE') AS [BACKUP DATABASE (0: это не его задача)];
REVERT;
GO

/* ---------- 5. Учётная запись заданий (hta_job): только резервное копирование ---------- */
EXECUTE AS USER = N'hta_job';
    SELECT  HAS_PERMS_BY_NAME(DB_NAME(),                 N'DATABASE', N'BACKUP DATABASE') AS [BACKUP DATABASE],
            HAS_PERMS_BY_NAME(N'dbo.usp_BackupDatabase', N'OBJECT',   N'EXECUTE')         AS [EXECUTE usp_BackupDatabase],
            HAS_PERMS_BY_NAME(N'dbo.Habits',             N'OBJECT',   N'SELECT')          AS [SELECT Habits (0)];
REVERT;
GO
