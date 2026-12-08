/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 04. Пользовательские функции, представления, хранимые процедуры

   Силлабус: ЛЗ 5 «Создание VIEW, Stored Procedures и User-Defined
             Functions для базы проекта»

   Порядок важен: функции -> представления (используют функции) -> процедуры.
   ===================================================================== */
USE HabitTrackerApp;
GO

/* =====================================================================
   ФУНКЦИИ
   ===================================================================== */

/* Скалярная функция: текущая серия — сколько дней подряд выполнена привычка
   (серия считается «живой», если последняя отметка сегодня или вчера). */
CREATE OR ALTER FUNCTION dbo.fn_CurrentStreak (@HabitId INT)
RETURNS INT
AS
BEGIN
    DECLARE @today  DATE = CAST(SYSDATETIME() AS DATE);
    DECLARE @anchor DATE;
    DECLARE @streak INT = 0;

    SELECT @anchor = MAX(LogDate)
    FROM dbo.HabitLogs
    WHERE HabitId = @HabitId AND LogDate <= @today;

    IF @anchor IS NULL OR DATEDIFF(DAY, @anchor, @today) > 1
        RETURN 0;

    /* «Острова»: у подряд идущих дат значение (дата + номер строки) одинаковое */
    WITH ordered AS
    (
        SELECT DATEADD(DAY, CAST(ROW_NUMBER() OVER (ORDER BY LogDate DESC) AS INT), LogDate) AS grp
        FROM dbo.HabitLogs
        WHERE HabitId = @HabitId AND LogDate <= @anchor
    )
    SELECT @streak = COUNT(*) FROM ordered WHERE grp = DATEADD(DAY, 1, @anchor);

    RETURN @streak;
END;
GO

/* Скалярная функция: процент выполнения плана за период (0–100). */
CREATE OR ALTER FUNCTION dbo.fn_CompletionRate (@HabitId INT, @DateFrom DATE, @DateTo DATE)
RETURNS DECIMAL(5, 1)
AS
BEGIN
    DECLARE @start DATE, @perWeek INT, @done INT;
    DECLARE @expected DECIMAL(9, 2);

    SELECT @start = StartDate, @perWeek = TargetPerWeek
    FROM dbo.Habits
    WHERE HabitId = @HabitId;

    IF @start IS NULL RETURN NULL;                 -- привычки нет
    IF @start > @DateFrom SET @DateFrom = @start;  -- до начала привычки план не считаем
    IF @DateTo < @DateFrom RETURN 0;

    SET @expected = (DATEDIFF(DAY, @DateFrom, @DateTo) + 1) * @perWeek / 7.0;
    IF @expected < 1 SET @expected = 1;

    SELECT @done = COUNT(*)
    FROM dbo.HabitLogs
    WHERE HabitId = @HabitId AND LogDate BETWEEN @DateFrom AND @DateTo;

    RETURN CASE WHEN @done >= @expected THEN 100.0
                ELSE CAST(100.0 * @done / @expected AS DECIMAL(5, 1)) END;
END;
GO

/* Табличная inline-функция: календарь привычки — строка на каждый день периода. */
CREATE OR ALTER FUNCTION dbo.fn_HabitCalendar (@HabitId INT, @DateFrom DATE, @DateTo DATE)
RETURNS TABLE
AS
RETURN
(
    WITH e1 (n) AS (SELECT 1 FROM (VALUES (1),(1),(1),(1),(1),(1),(1),(1),(1),(1)) AS v (n)),
         e3 (n) AS (SELECT 1 FROM e1 AS a CROSS JOIN e1 AS b CROSS JOIN e1 AS c),      -- 1000 строк
         nums (i) AS
         (
             SELECT TOP (CASE WHEN @DateTo >= @DateFrom THEN DATEDIFF(DAY, @DateFrom, @DateTo) + 1 ELSE 0 END)
                    CAST(ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS INT)
             FROM e3
         )
    SELECT  DATEADD(DAY, nums.i, @DateFrom)                              AS CalendarDate,
            CAST(CASE WHEN l.LogId IS NULL THEN 0 ELSE 1 END AS BIT)     AS IsDone,
            ISNULL(l.Quantity, 0)                                        AS Quantity,
            l.Note
    FROM nums
    LEFT JOIN dbo.HabitLogs AS l
           ON l.HabitId = @HabitId
          AND l.LogDate = DATEADD(DAY, nums.i, @DateFrom)
);
GO

/* Многооператорная табличная функция: статистика по привычкам участника. */
CREATE OR ALTER FUNCTION dbo.fn_MemberStats (@MemberId INT)
RETURNS @result TABLE
(
    HabitId       INT           NOT NULL PRIMARY KEY,
    Title         NVARCHAR(100) NOT NULL,
    TotalLogs     INT           NOT NULL,
    CurrentStreak INT           NOT NULL,
    Rate30        DECIMAL(5, 1) NULL
)
AS
BEGIN
    DECLARE @today DATE = CAST(SYSDATETIME() AS DATE);

    INSERT INTO @result (HabitId, Title, TotalLogs, CurrentStreak, Rate30)
    SELECT  h.HabitId,
            h.Title,
            (SELECT COUNT(*) FROM dbo.HabitLogs AS l WHERE l.HabitId = h.HabitId),
            dbo.fn_CurrentStreak(h.HabitId),
            dbo.fn_CompletionRate(h.HabitId, DATEADD(DAY, -29, @today), @today)
    FROM dbo.Habits AS h
    WHERE h.MemberId = @MemberId AND h.IsArchived = 0;

    RETURN;
END;
GO

/* =====================================================================
   ПРЕДСТАВЛЕНИЯ
   ===================================================================== */

/* Сводка по привычке: участник, категория, число отметок, серия. */
CREATE OR ALTER VIEW dbo.vw_HabitOverview
AS
SELECT  h.HabitId,
        h.Title,
        h.Description,
        h.Frequency,
        h.TargetPerWeek,
        h.StartDate,
        h.IsArchived,
        h.CreatedAt,
        h.UpdatedAt,
        h.MemberId,
        m.FullName                      AS MemberName,
        h.CategoryId,
        c.Name                          AS CategoryName,
        c.Color                         AS CategoryColor,
        ISNULL(s.TotalLogs, 0)          AS TotalLogs,
        s.LastLogDate,
        dbo.fn_CurrentStreak(h.HabitId) AS CurrentStreak
FROM dbo.Habits AS h
JOIN dbo.Members    AS m ON m.MemberId   = h.MemberId
JOIN dbo.Categories AS c ON c.CategoryId = h.CategoryId
LEFT JOIN (SELECT HabitId, COUNT(*) AS TotalLogs, MAX(LogDate) AS LastLogDate
           FROM dbo.HabitLogs
           GROUP BY HabitId) AS s ON s.HabitId = h.HabitId;
GO

/* Активность по дням. */
CREATE OR ALTER VIEW dbo.vw_DailyActivity
AS
SELECT  l.LogDate,
        COUNT(*)                    AS LogsCount,
        COUNT(DISTINCT h.MemberId)  AS ActiveMembers,
        SUM(l.Quantity)             AS TotalQuantity
FROM dbo.HabitLogs AS l
JOIN dbo.Habits    AS h ON h.HabitId = l.HabitId
GROUP BY l.LogDate;
GO

/* Рейтинг участников за последние 30 дней. */
CREATE OR ALTER VIEW dbo.vw_MemberLeaderboard
AS
SELECT  m.MemberId,
        m.FullName,
        COUNT(DISTINCT h.HabitId)                        AS ActiveHabits,
        COUNT(l.LogId)                                   AS Logs30Days,
        ISNULL(MAX(dbo.fn_CurrentStreak(h.HabitId)), 0)  AS BestStreak
FROM dbo.Members AS m
LEFT JOIN dbo.Habits    AS h ON h.MemberId = m.MemberId AND h.IsArchived = 0
LEFT JOIN dbo.HabitLogs AS l ON l.HabitId  = h.HabitId
                            AND l.LogDate >= DATEADD(DAY, -29, CAST(SYSDATETIME() AS DATE))
GROUP BY m.MemberId, m.FullName;
GO

/* =====================================================================
   ХРАНИМЫЕ ПРОЦЕДУРЫ
   ===================================================================== */

/* Поиск и фильтрация привычек с постраничным выводом.
   Общее число строк возвращается через OUTPUT-параметр. */
CREATE OR ALTER PROCEDURE dbo.usp_SearchHabits
    @Search          NVARCHAR(100) = NULL,
    @CategoryId      INT           = NULL,
    @MemberId        INT           = NULL,
    @Frequency       VARCHAR(10)   = NULL,
    @IncludeArchived BIT           = 0,
    @SortBy          VARCHAR(20)   = 'title',
    @PageNumber      INT           = 1,
    @PageSize        INT           = 10,
    @TotalCount      INT           = 0 OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    IF @PageNumber IS NULL OR @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize IS NULL OR @PageSize NOT BETWEEN 1 AND 100 SET @PageSize = 10;

    /* Экранируем спецсимволы LIKE, чтобы поиск «50%» искал именно «50%» */
    DECLARE @pattern NVARCHAR(400) = NULL;
    SET @Search = NULLIF(LTRIM(RTRIM(@Search)), N'');
    IF @Search IS NOT NULL
        SET @pattern = N'%' + REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%';

    SELECT @TotalCount = COUNT(*)
    FROM dbo.Habits AS h
    WHERE (@pattern    IS NULL OR h.Title LIKE @pattern OR h.Description LIKE @pattern)
      AND (@CategoryId IS NULL OR h.CategoryId = @CategoryId)
      AND (@MemberId   IS NULL OR h.MemberId   = @MemberId)
      AND (@Frequency  IS NULL OR h.Frequency  = @Frequency)
      AND (@IncludeArchived = 1 OR h.IsArchived = 0);

    SELECT  v.HabitId, v.Title, v.Description, v.Frequency, v.TargetPerWeek, v.StartDate, v.IsArchived,
            v.MemberId, v.MemberName, v.CategoryId, v.CategoryName, v.CategoryColor,
            v.TotalLogs, v.LastLogDate, v.CurrentStreak
    FROM dbo.vw_HabitOverview AS v
    WHERE (@pattern    IS NULL OR v.Title LIKE @pattern OR v.Description LIKE @pattern)
      AND (@CategoryId IS NULL OR v.CategoryId = @CategoryId)
      AND (@MemberId   IS NULL OR v.MemberId   = @MemberId)
      AND (@Frequency  IS NULL OR v.Frequency  = @Frequency)
      AND (@IncludeArchived = 1 OR v.IsArchived = 0)
    ORDER BY CASE WHEN @SortBy = 'streak' THEN v.CurrentStreak END DESC,
             CASE WHEN @SortBy = 'logs'   THEN v.TotalLogs     END DESC,
             CASE WHEN @SortBy = 'recent' THEN v.LastLogDate   END DESC,
             v.Title,
             v.HabitId
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

/* Отметка выполнения: вставляет отметку или обновляет существующую за этот день.
   Возвращает текущую серию и общее число отметок. */
CREATE OR ALTER PROCEDURE dbo.usp_CheckIn
    @HabitId  INT,
    @LogDate  DATE          = NULL,
    @Quantity SMALLINT      = 1,
    @Note     NVARCHAR(300) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @LogDate IS NULL SET @LogDate = CAST(SYSDATETIME() AS DATE);
    SET @Note = NULLIF(LTRIM(RTRIM(@Note)), N'');

    IF NOT EXISTS (SELECT 1 FROM dbo.Habits WHERE HabitId = @HabitId)
        THROW 50001, N'Привычка не найдена.', 1;
    IF @Quantity IS NULL OR @Quantity NOT BETWEEN 1 AND 1000
        THROW 50004, N'Количество должно быть от 1 до 1000.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;

        /* UPDLOCK + HOLDLOCK: два одновременных запроса не вставят дубликат */
        UPDATE dbo.HabitLogs WITH (UPDLOCK, HOLDLOCK)
        SET Quantity = @Quantity, Note = @Note
        WHERE HabitId = @HabitId AND LogDate = @LogDate;

        IF @@ROWCOUNT = 0
            INSERT INTO dbo.HabitLogs (HabitId, LogDate, Quantity, Note)
            VALUES (@HabitId, @LogDate, @Quantity, @Note);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;   -- передаём исходную ошибку (в том числе из триггера) приложению
    END CATCH;

    SELECT dbo.fn_CurrentStreak(@HabitId)                                   AS CurrentStreak,
           (SELECT COUNT(*) FROM dbo.HabitLogs WHERE HabitId = @HabitId)    AS TotalLogs;
END;
GO

/* Отчёт по участнику: ДВА результирующих набора (сводка и детализация). */
CREATE OR ALTER PROCEDURE dbo.usp_MemberReport
    @MemberId INT,
    @DateFrom DATE = NULL,
    @DateTo   DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.Members WHERE MemberId = @MemberId)
        THROW 50002, N'Участник не найден.', 1;

    IF @DateTo   IS NULL SET @DateTo   = CAST(SYSDATETIME() AS DATE);
    IF @DateFrom IS NULL SET @DateFrom = DATEADD(DAY, -29, @DateTo);
    IF @DateFrom > @DateTo
        THROW 50003, N'Дата начала периода позже даты окончания.', 1;

    /* Набор 1: сводка */
    SELECT  m.FullName                  AS [Участник],
            @DateFrom                   AS [Период с],
            @DateTo                     AS [Период по],
            COUNT(DISTINCT h.HabitId)   AS [Активных привычек],
            COUNT(l.LogId)              AS [Отметок за период],
            COUNT(DISTINCT l.LogDate)   AS [Активных дней]
    FROM dbo.Members AS m
    LEFT JOIN dbo.Habits    AS h ON h.MemberId = m.MemberId AND h.IsArchived = 0
    LEFT JOIN dbo.HabitLogs AS l ON l.HabitId  = h.HabitId  AND l.LogDate BETWEEN @DateFrom AND @DateTo
    WHERE m.MemberId = @MemberId
    GROUP BY m.FullName;

    /* Набор 2: по привычкам */
    SELECT  h.Title                                             AS [Привычка],
            c.Name                                              AS [Категория],
            COUNT(l.LogId)                                      AS [Отметок],
            dbo.fn_CompletionRate(h.HabitId, @DateFrom, @DateTo) AS [Выполнение, %],
            dbo.fn_CurrentStreak(h.HabitId)                     AS [Текущая серия]
    FROM dbo.Habits AS h
    JOIN dbo.Categories AS c ON c.CategoryId = h.CategoryId
    LEFT JOIN dbo.HabitLogs AS l ON l.HabitId = h.HabitId AND l.LogDate BETWEEN @DateFrom AND @DateTo
    WHERE h.MemberId = @MemberId AND h.IsArchived = 0
    GROUP BY h.HabitId, h.Title, c.Name
    ORDER BY COUNT(l.LogId) DESC, h.Title;
END;
GO

/* Проверка: что создано */
SELECT o.name AS [Объект], o.type_desc AS [Тип]
FROM sys.objects AS o
WHERE o.type IN ('V', 'P', 'FN', 'IF', 'TF') AND o.is_ms_shipped = 0
ORDER BY o.type_desc, o.name;
GO
