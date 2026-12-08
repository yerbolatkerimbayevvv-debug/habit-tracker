/* =====================================================================
   HabitTrackerApp — демонстрация для SSMS
   ЛЗ 4 «Разработка запросов SELECT, JOIN, GROUP BY, HAVING и подзапросов»

   Те же запросы выполняет страница «Отчёты» приложения.
   Запускайте по одному: выделите запрос и нажмите F5.
   ===================================================================== */
USE HabitTrackerApp;
GO

/* 1. SELECT + WHERE + ORDER BY: активные привычки, начатые за последние 45 дней */
SELECT  h.HabitId, h.Title, h.Frequency, h.TargetPerWeek, h.StartDate
FROM dbo.Habits AS h
WHERE h.IsArchived = 0
  AND h.StartDate >= DATEADD(DAY, -45, CAST(SYSDATETIME() AS DATE))
ORDER BY h.StartDate DESC, h.Title;

/* 2. INNER JOIN трёх таблиц: привычка — участник — категория */
SELECT  h.Title AS [Привычка], m.FullName AS [Участник], c.Name AS [Категория], h.Frequency AS [Частота]
FROM dbo.Habits AS h
INNER JOIN dbo.Members    AS m ON m.MemberId   = h.MemberId
INNER JOIN dbo.Categories AS c ON c.CategoryId = h.CategoryId
ORDER BY m.FullName, h.Title;

/* 3. LEFT JOIN + IS NULL: категории, в которых нет ни одной привычки */
SELECT  c.CategoryId, c.Name AS [Категория без привычек]
FROM dbo.Categories AS c
LEFT JOIN dbo.Habits AS h ON h.CategoryId = c.CategoryId
WHERE h.HabitId IS NULL;

/* 4. GROUP BY + агрегатные функции: статистика отметок по категориям */
SELECT  c.Name               AS [Категория],
        COUNT(DISTINCT h.HabitId) AS [Привычек],
        COUNT(l.LogId)       AS [Отметок],
        SUM(l.Quantity)      AS [Сумма количества],
        MIN(l.LogDate)       AS [Первая отметка],
        MAX(l.LogDate)       AS [Последняя отметка]
FROM dbo.Categories AS c
JOIN dbo.Habits     AS h ON h.CategoryId = c.CategoryId
LEFT JOIN dbo.HabitLogs AS l ON l.HabitId = h.HabitId
GROUP BY c.Name
ORDER BY [Отметок] DESC;

/* 5. GROUP BY + HAVING: привычки, у которых за 30 дней не меньше 15 отметок */
SELECT  h.Title AS [Привычка], m.FullName AS [Участник], COUNT(*) AS [Отметок за 30 дней]
FROM dbo.Habits    AS h
JOIN dbo.Members   AS m ON m.MemberId = h.MemberId
JOIN dbo.HabitLogs AS l ON l.HabitId  = h.HabitId
WHERE l.LogDate >= DATEADD(DAY, -29, CAST(SYSDATETIME() AS DATE))
GROUP BY h.HabitId, h.Title, m.FullName
HAVING COUNT(*) >= 15
ORDER BY COUNT(*) DESC;

/* 6. Подзапрос с NOT EXISTS: активные привычки без отметок за последние 7 дней */
SELECT  h.Title AS [Привычка], m.FullName AS [Участник]
FROM dbo.Habits  AS h
JOIN dbo.Members AS m ON m.MemberId = h.MemberId
WHERE h.IsArchived = 0
  AND NOT EXISTS (SELECT 1 FROM dbo.HabitLogs AS l
                  WHERE l.HabitId = h.HabitId
                    AND l.LogDate >= DATEADD(DAY, -6, CAST(SYSDATETIME() AS DATE)));

/* 7. Подзапрос с IN: участники, у которых есть привычки в категории «Спорт» */
SELECT  m.FullName AS [Участник], m.Email
FROM dbo.Members AS m
WHERE m.MemberId IN (SELECT h.MemberId
                     FROM dbo.Habits AS h
                     JOIN dbo.Categories AS c ON c.CategoryId = h.CategoryId
                     WHERE c.Name = N'Спорт');

/* 8. Коррелированные подзапросы в SELECT: число отметок и дата последней */
SELECT  h.Title AS [Привычка],
        (SELECT COUNT(*)       FROM dbo.HabitLogs AS l WHERE l.HabitId = h.HabitId) AS [Всего отметок],
        (SELECT MAX(l.LogDate) FROM dbo.HabitLogs AS l WHERE l.HabitId = h.HabitId) AS [Последняя отметка]
FROM dbo.Habits AS h
ORDER BY [Всего отметок] DESC;

/* 9. Подзапрос в FROM (производная таблица) + скалярный подзапрос:
      привычки, у которых отметок больше среднего */
SELECT  t.Title AS [Привычка], t.LogsCount AS [Отметок],
        (SELECT AVG(1.0 * x.LogsCount)
         FROM (SELECT COUNT(*) AS LogsCount FROM dbo.HabitLogs GROUP BY HabitId) AS x) AS [Среднее по всем]
FROM (SELECT h.HabitId, h.Title, COUNT(l.LogId) AS LogsCount
      FROM dbo.Habits AS h
      LEFT JOIN dbo.HabitLogs AS l ON l.HabitId = h.HabitId
      GROUP BY h.HabitId, h.Title) AS t
WHERE t.LogsCount > (SELECT AVG(1.0 * x.LogsCount)
                     FROM (SELECT COUNT(*) AS LogsCount FROM dbo.HabitLogs GROUP BY HabitId) AS x)
ORDER BY t.LogsCount DESC;

/* 10. CTE + оконная функция: место участника в рейтинге по числу отметок */
WITH totals AS
(
    SELECT  m.MemberId, m.FullName, COUNT(l.LogId) AS LogsCount
    FROM dbo.Members AS m
    LEFT JOIN dbo.Habits    AS h ON h.MemberId = m.MemberId
    LEFT JOIN dbo.HabitLogs AS l ON l.HabitId  = h.HabitId
    GROUP BY m.MemberId, m.FullName
)
SELECT  RANK() OVER (ORDER BY LogsCount DESC) AS [Место], FullName AS [Участник], LogsCount AS [Отметок]
FROM totals
ORDER BY [Место];

/* ---------- ЛЗ 5: представления и функции в запросах ---------- */

/* 11. Представление */
SELECT * FROM dbo.vw_MemberLeaderboard ORDER BY Logs30Days DESC;

/* 12. Скалярные функции в SELECT */
SELECT  h.Title,
        dbo.fn_CurrentStreak(h.HabitId) AS CurrentStreak,
        dbo.fn_CompletionRate(h.HabitId, DATEADD(DAY, -29, CAST(SYSDATETIME() AS DATE)), CAST(SYSDATETIME() AS DATE)) AS Rate30
FROM dbo.Habits AS h
WHERE h.IsArchived = 0
ORDER BY CurrentStreak DESC;

/* 13. Табличная функция + CROSS APPLY: выполнение за последние 7 дней */
SELECT  h.Title, cal.CalendarDate, cal.IsDone
FROM dbo.Habits AS h
CROSS APPLY dbo.fn_HabitCalendar(h.HabitId, DATEADD(DAY, -6, CAST(SYSDATETIME() AS DATE)), CAST(SYSDATETIME() AS DATE)) AS cal
WHERE h.IsArchived = 0
ORDER BY h.Title, cal.CalendarDate;

/* 14. Хранимая процедура с OUTPUT-параметром */
DECLARE @total INT;
EXEC dbo.usp_SearchHabits @Search = N'а', @PageNumber = 1, @PageSize = 5, @TotalCount = @total OUTPUT;
SELECT @total AS [Всего найдено];

/* 15. Хранимая процедура с двумя результирующими наборами */
DECLARE @memberId INT = (SELECT MemberId FROM dbo.Members WHERE UserName = N'aruzhan');
EXEC dbo.usp_MemberReport @MemberId = @memberId;
GO
