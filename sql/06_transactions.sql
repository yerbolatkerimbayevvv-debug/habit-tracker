/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 06. Транзакции: COMMIT / ROLLBACK и обработка ошибок

   Силлабус: ЛЗ 7 «Реализация транзакций COMMIT/ROLLBACK и обработка ошибок»

   Процедура usp_MergeHabits объединяет две привычки. Операция состоит из
   нескольких изменений и должна выполниться целиком или не выполниться
   совсем (атомарность — буква A в ACID).
   Демонстрация в SSMS: sql/demo/lab07_transactions.sql
   ===================================================================== */
USE HabitTrackerApp;
GO

CREATE OR ALTER PROCEDURE dbo.usp_MergeHabits
    @SourceHabitId INT,
    @TargetHabitId INT,
    @SimulateError BIT = 0      -- 1: искусственная ошибка перед COMMIT, чтобы показать ROLLBACK
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;          -- любая ошибка делает транзакцию незавершаемой

    DECLARE @moved INT = 0, @duplicates INT = 0;

    /* Проверки до начала транзакции */
    IF @SourceHabitId = @TargetHabitId
        THROW 50030, N'Нельзя объединить привычку саму с собой.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.Habits WHERE HabitId = @SourceHabitId)
        THROW 50031, N'Исходная привычка не найдена.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.Habits WHERE HabitId = @TargetHabitId)
        THROW 50032, N'Целевая привычка не найдена.', 1;
    IF EXISTS (SELECT 1 FROM dbo.Habits WHERE HabitId = @TargetHabitId AND IsArchived = 1)
        THROW 50033, N'Целевая привычка находится в архиве.', 1;
    IF EXISTS (SELECT 1 FROM dbo.Habits AS s
               JOIN dbo.Habits AS t ON t.HabitId = @TargetHabitId
               WHERE s.HabitId = @SourceHabitId AND s.MemberId <> t.MemberId)
        THROW 50034, N'Объединять можно только привычки одного участника.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;

        /* 1. Целевая привычка должна начинаться не позже исходной,
              иначе перенос старых отметок отклонит триггер trg_HabitLogs_Validate */
        UPDATE t
        SET StartDate = s.StartDate
        FROM dbo.Habits AS t
        JOIN dbo.Habits AS s ON s.HabitId = @SourceHabitId
        WHERE t.HabitId = @TargetHabitId AND s.StartDate < t.StartDate;

        /* 2. Переносим отметки за дни, которых у целевой привычки ещё нет */
        UPDATE l
        SET HabitId = @TargetHabitId
        FROM dbo.HabitLogs AS l
        WHERE l.HabitId = @SourceHabitId
          AND NOT EXISTS (SELECT 1 FROM dbo.HabitLogs AS x
                          WHERE x.HabitId = @TargetHabitId AND x.LogDate = l.LogDate);
        SET @moved = @@ROWCOUNT;

        /* 3. Оставшиеся отметки — дубликаты по дате, удаляем */
        DELETE FROM dbo.HabitLogs WHERE HabitId = @SourceHabitId;
        SET @duplicates = @@ROWCOUNT;

        /* Искусственный сбой: шаги 1–3 уже выполнены, но будут отменены */
        IF @SimulateError = 1
            THROW 50039, N'Смоделированный сбой перед COMMIT: все изменения транзакции отменены (ROLLBACK).', 1;

        /* 4. Исходную привычку отправляем в архив */
        UPDATE dbo.Habits SET IsArchived = 1 WHERE HabitId = @SourceHabitId;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;      -- сообщаем приложению исходную ошибку
    END CATCH;

    SELECT @moved AS MovedLogs, @duplicates AS RemovedDuplicates;
END;
GO
