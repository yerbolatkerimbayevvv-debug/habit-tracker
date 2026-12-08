/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 05. DML-триггеры: бизнес-правила и контроль изменений

   Силлабус: ЛЗ 6 «Реализация DML-триггеров для контроля изменений данных»

   Триггеры:
     trg_Habits_Audit                — AFTER INSERT/UPDATE/DELETE: журнал изменений привычек
     trg_Habits_SetUpdatedAt         — AFTER UPDATE: дата последнего изменения
     trg_HabitLogs_Validate          — AFTER INSERT/UPDATE: бизнес-правила для отметок
     trg_HabitLogs_GoalAchieved      — AFTER INSERT/UPDATE: автоматическое достижение цели
     trg_HabitLogs_Audit             — AFTER INSERT/UPDATE/DELETE: журнал изменений отметок
     trg_Categories_InsteadOfDelete  — INSTEAD OF DELETE: запрет удаления занятой категории
   ===================================================================== */
USE HabitTrackerApp;
GO

/* ---------------------------------------------------------------------
   Аудит привычек. Таблицы inserted/deleted дают новые и старые значения;
   FULL OUTER JOIN позволяет одним запросом обработать все три операции.
   --------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER dbo.trg_Habits_Audit
ON dbo.Habits
AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.AuditLog (TableName, ActionType, KeyValue, OldValues, NewValues)
    SELECT  N'Habits',
            CASE WHEN i.HabitId IS NOT NULL AND d.HabitId IS NOT NULL THEN 'UPDATE'
                 WHEN i.HabitId IS NOT NULL                           THEN 'INSERT'
                 ELSE 'DELETE' END,
            CAST(COALESCE(i.HabitId, d.HabitId) AS NVARCHAR(50)),
            CASE WHEN d.HabitId IS NOT NULL THEN
                 (SELECT d.Title, d.MemberId, d.CategoryId, d.Frequency, d.TargetPerWeek, d.StartDate, d.IsArchived
                  FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) END,
            CASE WHEN i.HabitId IS NOT NULL THEN
                 (SELECT i.Title, i.MemberId, i.CategoryId, i.Frequency, i.TargetPerWeek, i.StartDate, i.IsArchived
                  FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) END
    FROM inserted AS i
    FULL OUTER JOIN deleted AS d ON d.HabitId = i.HabitId
    WHERE i.HabitId IS NULL                 -- DELETE
       OR d.HabitId IS NULL                 -- INSERT
       OR EXISTS (                          -- UPDATE: только если изменились значимые столбцы
            SELECT i.Title, i.Description, i.MemberId, i.CategoryId, i.Frequency, i.TargetPerWeek, i.StartDate, i.IsArchived
            EXCEPT
            SELECT d.Title, d.Description, d.MemberId, d.CategoryId, d.Frequency, d.TargetPerWeek, d.StartDate, d.IsArchived);
END;
GO

/* ---------------------------------------------------------------------
   Дата последнего изменения привычки.
   --------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER dbo.trg_Habits_SetUpdatedAt
ON dbo.Habits
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF UPDATE(UpdatedAt) RETURN;    -- защита от повторного срабатывания

    UPDATE h
    SET UpdatedAt = SYSDATETIME()
    FROM dbo.Habits AS h
    JOIN inserted   AS i ON i.HabitId = h.HabitId;
END;
GO

/* ---------------------------------------------------------------------
   Бизнес-правила для отметок. THROW внутри триггера отменяет всю операцию
   (в триггерах XACT_ABORT включён по умолчанию), приложение получает ошибку
   с понятным текстом.
   --------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER dbo.trg_HabitLogs_Validate
ON dbo.HabitLogs
AFTER INSERT, UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM inserted AS i WHERE i.LogDate > CAST(SYSDATETIME() AS DATE))
    BEGIN
        THROW 50010, N'Нельзя отмечать привычку будущей датой.', 1;
    END;

    IF EXISTS (SELECT 1 FROM inserted AS i
               JOIN dbo.Habits AS h ON h.HabitId = i.HabitId
               WHERE i.LogDate < h.StartDate)
    BEGIN
        THROW 50011, N'Дата отметки раньше даты начала привычки.', 1;
    END;

    IF EXISTS (SELECT 1 FROM inserted AS i
               JOIN dbo.Habits AS h ON h.HabitId = i.HabitId
               WHERE h.IsArchived = 1)
    BEGIN
        THROW 50012, N'Привычка находится в архиве: отметки запрещены.', 1;
    END;
END;
GO

/* ---------------------------------------------------------------------
   Автоматическое достижение цели: как только число отметок привычки
   достигает TargetDays, цель помечается достигнутой.
   --------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER dbo.trg_HabitLogs_GoalAchieved
ON dbo.HabitLogs
AFTER INSERT, UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE g
    SET IsAchieved = 1,
        AchievedAt = SYSDATETIME()
    FROM dbo.Goals AS g
    WHERE g.IsAchieved = 0
      AND g.HabitId IN (SELECT i.HabitId FROM inserted AS i)
      AND (SELECT COUNT(*) FROM dbo.HabitLogs AS l WHERE l.HabitId = g.HabitId) >= g.TargetDays;
END;
GO

/* ---------------------------------------------------------------------
   Аудит отметок.
   --------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER dbo.trg_HabitLogs_Audit
ON dbo.HabitLogs
AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.AuditLog (TableName, ActionType, KeyValue, OldValues, NewValues)
    SELECT  N'HabitLogs',
            CASE WHEN i.LogId IS NOT NULL AND d.LogId IS NOT NULL THEN 'UPDATE'
                 WHEN i.LogId IS NOT NULL                         THEN 'INSERT'
                 ELSE 'DELETE' END,
            CAST(COALESCE(i.LogId, d.LogId) AS NVARCHAR(50)),
            CASE WHEN d.LogId IS NOT NULL THEN
                 (SELECT d.HabitId, d.LogDate, d.Quantity, d.Note FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) END,
            CASE WHEN i.LogId IS NOT NULL THEN
                 (SELECT i.HabitId, i.LogDate, i.Quantity, i.Note FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) END
    FROM inserted AS i
    FULL OUTER JOIN deleted AS d ON d.LogId = i.LogId;
END;
GO

/* ---------------------------------------------------------------------
   INSTEAD OF DELETE: категорию с привычками удалить нельзя.
   Триггер выполняется ВМЕСТО удаления и сам решает, удалять ли строки.
   --------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER dbo.trg_Categories_InsteadOfDelete
ON dbo.Categories
INSTEAD OF DELETE
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM deleted AS d
               JOIN dbo.Habits AS h ON h.CategoryId = d.CategoryId)
    BEGIN
        THROW 50020, N'Категорию нельзя удалить: к ней привязаны привычки. Сначала перенесите их в другую категорию.', 1;
    END;

    DELETE c
    FROM dbo.Categories AS c
    JOIN deleted        AS d ON d.CategoryId = c.CategoryId;
END;
GO

/* Проверка правил выполняется первой среди AFTER-триггеров таблицы HabitLogs */
EXEC sys.sp_settriggerorder @triggername = N'dbo.trg_HabitLogs_Validate', @order = N'First', @stmttype = N'INSERT';
EXEC sys.sp_settriggerorder @triggername = N'dbo.trg_HabitLogs_Validate', @order = N'First', @stmttype = N'UPDATE';
GO

/* Проверка: список триггеров */
SELECT  OBJECT_NAME(t.parent_id) AS [Таблица],
        t.name                   AS [Триггер],
        CASE WHEN t.is_instead_of_trigger = 1 THEN N'INSTEAD OF' ELSE N'AFTER' END AS [Вид],
        t.is_disabled            AS [Отключён]
FROM sys.triggers AS t
WHERE t.parent_class = 1
ORDER BY [Таблица], t.name;
GO
