/* =====================================================================
   HabitTrackerApp — демонстрация для SSMS
   ЛЗ 6 «DML-триггеры» и ЛЗ 7 «Транзакции COMMIT/ROLLBACK и обработка ошибок»

   Скрипт ничего не портит: все изменения откатываются.
   Запускайте блоки по одному.
   ===================================================================== */
USE HabitTrackerApp;
GO

/* ---------- A. Явная транзакция и ROLLBACK ---------- */
BEGIN TRANSACTION;
    UPDATE dbo.Habits SET Title = Title + N' (изменено)' WHERE HabitId = (SELECT MIN(HabitId) FROM dbo.Habits);
    SELECT N'внутри транзакции' AS [Момент], Title, @@TRANCOUNT AS [@@TRANCOUNT]
    FROM dbo.Habits WHERE HabitId = (SELECT MIN(HabitId) FROM dbo.Habits);
ROLLBACK TRANSACTION;

SELECT N'после ROLLBACK' AS [Момент], Title, @@TRANCOUNT AS [@@TRANCOUNT]
FROM dbo.Habits WHERE HabitId = (SELECT MIN(HabitId) FROM dbo.Habits);
GO

/* ---------- B. TRY...CATCH: ошибка во второй операции отменяет первую ---------- */
DECLARE @habitId INT = (SELECT MIN(HabitId) FROM dbo.Habits WHERE IsArchived = 0);
DECLARE @before INT = (SELECT COUNT(*) FROM dbo.HabitLogs WHERE HabitId = @habitId);

BEGIN TRY
    BEGIN TRANSACTION;

    DELETE FROM dbo.HabitLogs WHERE HabitId = @habitId;                -- операция 1: выполнится

    INSERT INTO dbo.HabitLogs (HabitId, LogDate, Quantity)             -- операция 2: нарушает CHECK
    VALUES (@habitId, CAST(SYSDATETIME() AS DATE), 0);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    SELECT  ERROR_NUMBER()  AS [Номер ошибки],
            ERROR_MESSAGE() AS [Сообщение],
            XACT_STATE()    AS [XACT_STATE],     -- 1: можно COMMIT; -1: только ROLLBACK
            @@TRANCOUNT     AS [@@TRANCOUNT];
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
END CATCH;

SELECT @before AS [Отметок до], (SELECT COUNT(*) FROM dbo.HabitLogs WHERE HabitId = @habitId) AS [Отметок после (не изменилось)];
GO

/* ---------- C. Точка сохранения: частичный откат ---------- */
BEGIN TRANSACTION;
    INSERT INTO dbo.Categories (Name) VALUES (N'Временная категория 1');
    SAVE TRANSACTION AfterFirst;
    INSERT INTO dbo.Categories (Name) VALUES (N'Временная категория 2');
    ROLLBACK TRANSACTION AfterFirst;     -- отменяем только вторую вставку
    SELECT Name FROM dbo.Categories WHERE Name LIKE N'Временная категория%';   -- осталась только первая
ROLLBACK TRANSACTION;                    -- отменяем всё
GO

/* ---------- D. Процедура с транзакцией: смоделированный сбой и ROLLBACK ---------- */
DECLARE @src INT, @dst INT;
SELECT TOP (1) @src = a.HabitId, @dst = b.HabitId
FROM dbo.Habits AS a
JOIN dbo.Habits AS b ON b.MemberId = a.MemberId AND b.HabitId > a.HabitId
WHERE a.IsArchived = 0 AND b.IsArchived = 0
ORDER BY a.HabitId, b.HabitId;

SELECT N'до' AS [Момент], HabitId, COUNT(*) AS [Отметок] FROM dbo.HabitLogs WHERE HabitId IN (@src, @dst) GROUP BY HabitId;

BEGIN TRY
    EXEC dbo.usp_MergeHabits @SourceHabitId = @src, @TargetHabitId = @dst, @SimulateError = 1;
END TRY
BEGIN CATCH
    SELECT ERROR_NUMBER() AS [Номер ошибки], ERROR_MESSAGE() AS [Сообщение];
END CATCH;

SELECT N'после ROLLBACK' AS [Момент], HabitId, COUNT(*) AS [Отметок] FROM dbo.HabitLogs WHERE HabitId IN (@src, @dst) GROUP BY HabitId;
GO

/* ---------- E. Уровни изоляции ---------- */
SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;   -- прочитанные строки блокируются до конца транзакции
BEGIN TRANSACTION;
    SELECT COUNT(*) AS [Отметок] FROM dbo.HabitLogs;
    SELECT  resource_type, request_mode, request_status       -- какие блокировки держит сеанс
    FROM sys.dm_tran_locks
    WHERE request_session_id = @@SPID AND resource_type <> N'DATABASE';
COMMIT TRANSACTION;
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;    -- уровень по умолчанию
GO

/* ---------- F. Триггеры (ЛЗ 6) ---------- */

/* F1. Бизнес-правило: отметка будущей датой отклоняется триггером */
BEGIN TRY
    INSERT INTO dbo.HabitLogs (HabitId, LogDate)
    VALUES ((SELECT MIN(HabitId) FROM dbo.Habits WHERE IsArchived = 0), DATEADD(DAY, 5, CAST(SYSDATETIME() AS DATE)));
END TRY
BEGIN CATCH
    SELECT ERROR_NUMBER() AS [Номер ошибки], ERROR_MESSAGE() AS [Сообщение триггера];
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
END CATCH;
GO

/* F2. INSTEAD OF DELETE: занятую категорию удалить нельзя */
BEGIN TRY
    DELETE FROM dbo.Categories WHERE Name = N'Здоровье';
END TRY
BEGIN CATCH
    SELECT ERROR_NUMBER() AS [Номер ошибки], ERROR_MESSAGE() AS [Сообщение триггера];
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
END CATCH;
GO

/* F3. Аудит: изменение привычки попадает в журнал (и откатывается вместе с транзакцией) */
BEGIN TRANSACTION;
    UPDATE dbo.Habits SET Description = N'Проверка аудита' WHERE HabitId = (SELECT MIN(HabitId) FROM dbo.Habits);
    SELECT TOP (1) TableName, ActionType, KeyValue, OldValues, NewValues, ChangedBy, ChangedAt
    FROM dbo.AuditLog ORDER BY AuditId DESC;
ROLLBACK TRANSACTION;
GO
