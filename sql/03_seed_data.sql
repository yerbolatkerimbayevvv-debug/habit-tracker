/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 03. Тестовые данные

   Силлабус: СРС 1 — «база заполнена тестовыми данными».
   Даты считаются от текущего дня, поэтому данные всегда «свежие».
   Скрипт можно запускать повторно: старые данные удаляются.
   ===================================================================== */
USE HabitTrackerApp;
GO
SET NOCOUNT ON;

DELETE FROM dbo.Habits;        -- каскадно удаляет HabitLogs и Goals
DELETE FROM dbo.Categories;
DELETE FROM dbo.Members;
GO

DECLARE @today DATE = CAST(SYSDATETIME() AS DATE);

/* ---------- Участники ---------- */
INSERT INTO dbo.Members (UserName, FullName, Email)
VALUES (N'aruzhan', N'Аружан Сейткали',   N'aruzhan@example.com'),
       (N'daniyar', N'Данияр Омаров',     N'daniyar@example.com'),
       (N'madina',  N'Мадина Ахметова',   N'madina@example.com'),
       (N'timur',   N'Тимур Жаксыбеков',  N'timur@example.com'),
       (N'aliya',   N'Алия Нурланова',    N'aliya@example.com');   -- без привычек: пример для LEFT JOIN

/* ---------- Категории ---------- */
INSERT INTO dbo.Categories (Name, Color, Description)
VALUES (N'Здоровье',        '#10B981', N'Сон, питание, вода'),
       (N'Спорт',           '#F59E0B', N'Тренировки и активность'),
       (N'Учёба',           '#3B82F6', N'Чтение, языки, курсы'),
       (N'Продуктивность',  '#8B5CF6', N'Планирование и фокус'),
       (N'Финансы',         '#EF4444', N'Учёт расходов и накопления'),
       (N'Отдых',           '#06B6D4', N'Хобби и восстановление');  -- без привычек

/* ---------- План привычек ----------
   StartOffset — сколько дней назад начата; FillPct — доля выполненных дней;
   StreakDays  — текущая непрерывная серия (последние N дней подряд). */
DECLARE @plan TABLE
(
    UserName      NVARCHAR(50)  NOT NULL,
    Category      NVARCHAR(60)  NOT NULL,
    Title         NVARCHAR(100) NOT NULL,
    Description   NVARCHAR(500) NULL,
    Frequency     VARCHAR(10)   NOT NULL,
    TargetPerWeek TINYINT       NOT NULL,
    StartOffset   INT           NOT NULL,
    FillPct       INT           NOT NULL,
    StreakDays    INT           NOT NULL
);

INSERT INTO @plan
VALUES (N'aruzhan', N'Здоровье',       N'Пить 2 литра воды',     N'Восемь стаканов в течение дня',        'daily',  7, 60, 85, 12),
       (N'aruzhan', N'Спорт',          N'Утренняя зарядка',      N'15 минут сразу после подъёма',         'daily',  7, 60, 70,  5),
       (N'aruzhan', N'Учёба',          N'Читать 20 страниц',     N'Художественная или учебная литература','daily',  7, 45, 60,  3),
       (N'daniyar', N'Спорт',          N'Бег 5 км',              N'Парк, утро',                           'weekly', 3, 60, 40,  1),
       (N'daniyar', N'Учёба',          N'Английский язык',       N'30 минут: слова и аудирование',        'daily',  7, 60, 90, 21),
       (N'daniyar', N'Продуктивность', N'Планирование дня',      N'Три главные задачи на день',           'daily',  7, 30, 75,  7),
       (N'madina',  N'Здоровье',       N'Медитация',             N'10 минут перед сном',                  'daily',  7, 45, 65,  4),
       (N'madina',  N'Финансы',        N'Учёт расходов',         N'Записать все траты за день',           'daily',  7, 60, 80,  9),
       (N'madina',  N'Спорт',          N'Тренажёрный зал',       N'Силовая тренировка',                   'weekly', 3, 60, 35,  0),
       (N'timur',   N'Учёба',          N'Решать задачи по SQL',  N'Минимум две задачи',                   'weekly', 5, 45, 55,  2),
       (N'timur',   N'Здоровье',       N'Без сладкого',          N'Никакого сахара после обеда',          'daily',  7, 30, 50,  0),
       (N'timur',   N'Здоровье',       N'Ложиться до 23:00',     N'Привычка завершена и перенесена в архив','daily', 7, 60, 45, 10);

INSERT INTO dbo.Habits (MemberId, CategoryId, Title, Description, Frequency, TargetPerWeek, StartDate)
SELECT m.MemberId, c.CategoryId, p.Title, p.Description, p.Frequency, p.TargetPerWeek,
       DATEADD(DAY, -p.StartOffset, @today)
FROM @plan AS p
JOIN dbo.Members    AS m ON m.UserName = p.UserName
JOIN dbo.Categories AS c ON c.Name     = p.Category;

/* ---------- Отметки: детерминированный «случайный» рисунок по хэшу ---------- */
WITH days AS
(
    SELECT TOP (61) CAST(ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS INT) AS n
    FROM sys.all_objects
)
INSERT INTO dbo.HabitLogs (HabitId, LogDate, Quantity)
SELECT h.HabitId,
       DATEADD(DAY, -d.n, @today),
       1 + CAST(SUBSTRING(HASHBYTES('MD5', CONCAT(h.HabitId, N'q', d.n)), 1, 2) AS INT) % 3
FROM @plan AS p
JOIN dbo.Members AS m ON m.UserName = p.UserName
JOIN dbo.Habits  AS h ON h.MemberId = m.MemberId AND h.Title = p.Title
JOIN days        AS d ON d.n <= p.StartOffset
WHERE (p.Title <> N'Ложиться до 23:00' AND d.n < p.StreakDays)                 -- текущая серия
   OR (d.n > p.StreakDays                                                       -- день разрыва пропускаем
       AND CAST(SUBSTRING(HASHBYTES('MD5', CONCAT(h.HabitId, N':', d.n)), 1, 2) AS INT) % 100 < p.FillPct);

/* Архивная привычка: отметки остаются, новые запрещает триггер (ЛЗ 6) */
UPDATE dbo.Habits SET IsArchived = 1 WHERE Title = N'Ложиться до 23:00';

/* ---------- Цели ---------- */
INSERT INTO dbo.Goals (HabitId, TargetDays, Deadline)
SELECT h.HabitId, g.TargetDays, DATEADD(DAY, g.DeadlineOffset, @today)
FROM (VALUES (N'Пить 2 литра воды',    30,  30),
             (N'Английский язык',      50,  20),
             (N'Медитация',            21,  14),
             (N'Решать задачи по SQL', 100, 90),
             (N'Бег 5 км',             40,  60)) AS g (Title, TargetDays, DeadlineOffset)
JOIN dbo.Habits AS h ON h.Title = g.Title;

/* При первой установке триггеров ещё нет — отмечаем достигнутые цели явно */
UPDATE g
SET IsAchieved = 1, AchievedAt = SYSDATETIME()
FROM dbo.Goals AS g
WHERE g.IsAchieved = 0
  AND (SELECT COUNT(*) FROM dbo.HabitLogs AS l WHERE l.HabitId = g.HabitId) >= g.TargetDays;

/* Журнал аудита начинаем с чистого листа */
DELETE FROM dbo.AuditLog;
GO

SELECT (SELECT COUNT(*) FROM dbo.Members)    AS [Участников],
       (SELECT COUNT(*) FROM dbo.Categories) AS [Категорий],
       (SELECT COUNT(*) FROM dbo.Habits)     AS [Привычек],
       (SELECT COUNT(*) FROM dbo.HabitLogs)  AS [Отметок],
       (SELECT COUNT(*) FROM dbo.Goals)      AS [Целей];
GO
