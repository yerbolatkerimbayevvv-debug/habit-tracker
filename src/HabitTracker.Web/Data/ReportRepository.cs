namespace HabitTracker.Web.Data;

/// <summary>Описание отчёта: тема силлабуса, текст запроса и какие параметры он использует.</summary>
public sealed record ReportDefinition(string Key, string Group, string Title, string Technique, string Sql,
    bool UsesDays = false, bool UsesMinLogs = false);

/// <summary>
/// ЛЗ 4–5. Запросы T-SQL: выборка, соединения, агрегирование, HAVING, подзапросы,
/// а также представления, функции и процедуры. Текст каждого запроса показывается на странице «Отчёты».
/// Те же запросы для SSMS: sql/demo/lab04_queries.sql.
/// </summary>
public sealed class ReportRepository
{
    private readonly Db _db;

    public ReportRepository(Db db) => _db = db;

    public static readonly IReadOnlyList<ReportDefinition> Reports = new List<ReportDefinition>
    {
        new("select", "ЛЗ 4", "Недавно начатые привычки", "SELECT + WHERE + ORDER BY",
            """
            SELECT  h.HabitId, h.Title AS [Привычка], h.Frequency AS [Частота],
                    h.TargetPerWeek AS [Раз в неделю], h.StartDate AS [Дата начала]
            FROM dbo.Habits AS h
            WHERE h.IsArchived = 0
              AND h.StartDate >= DATEADD(DAY, -@Days, CAST(SYSDATETIME() AS DATE))
            ORDER BY h.StartDate DESC, h.Title;
            """, UsesDays: true),

        new("join", "ЛЗ 4", "Привычки, участники и категории", "INNER JOIN трёх таблиц",
            """
            SELECT  h.Title AS [Привычка], m.FullName AS [Участник], c.Name AS [Категория],
                    h.Frequency AS [Частота], h.IsArchived AS [В архиве]
            FROM dbo.Habits AS h
            INNER JOIN dbo.Members    AS m ON m.MemberId   = h.MemberId
            INNER JOIN dbo.Categories AS c ON c.CategoryId = h.CategoryId
            ORDER BY m.FullName, h.Title;
            """),

        new("leftjoin", "ЛЗ 4", "Участники и категории без привычек", "LEFT JOIN + IS NULL, UNION ALL",
            """
            SELECT N'Категория' AS [Что], c.Name AS [Название]
            FROM dbo.Categories AS c
            LEFT JOIN dbo.Habits AS h ON h.CategoryId = c.CategoryId
            WHERE h.HabitId IS NULL
            UNION ALL
            SELECT N'Участник', m.FullName
            FROM dbo.Members AS m
            LEFT JOIN dbo.Habits AS h ON h.MemberId = m.MemberId
            WHERE h.HabitId IS NULL;
            """),

        new("groupby", "ЛЗ 4", "Статистика по категориям", "GROUP BY + COUNT, SUM, MIN, MAX",
            """
            SELECT  c.Name                    AS [Категория],
                    COUNT(DISTINCT h.HabitId) AS [Привычек],
                    COUNT(l.LogId)            AS [Отметок],
                    SUM(l.Quantity)           AS [Сумма количества],
                    MIN(l.LogDate)            AS [Первая отметка],
                    MAX(l.LogDate)            AS [Последняя отметка]
            FROM dbo.Categories AS c
            JOIN dbo.Habits     AS h ON h.CategoryId = c.CategoryId
            LEFT JOIN dbo.HabitLogs AS l ON l.HabitId = h.HabitId
            GROUP BY c.Name
            ORDER BY COUNT(l.LogId) DESC;
            """),

        new("having", "ЛЗ 4", "Самые регулярные привычки", "GROUP BY + HAVING",
            """
            SELECT  h.Title AS [Привычка], m.FullName AS [Участник], COUNT(*) AS [Отметок за период]
            FROM dbo.Habits    AS h
            JOIN dbo.Members   AS m ON m.MemberId = h.MemberId
            JOIN dbo.HabitLogs AS l ON l.HabitId  = h.HabitId
            WHERE l.LogDate >= DATEADD(DAY, 1 - @Days, CAST(SYSDATETIME() AS DATE))
            GROUP BY h.HabitId, h.Title, m.FullName
            HAVING COUNT(*) >= @MinLogs
            ORDER BY COUNT(*) DESC;
            """, UsesDays: true, UsesMinLogs: true),

        new("notexists", "ЛЗ 4", "Заброшенные привычки", "Подзапрос NOT EXISTS",
            """
            SELECT  h.Title AS [Привычка], m.FullName AS [Участник]
            FROM dbo.Habits  AS h
            JOIN dbo.Members AS m ON m.MemberId = h.MemberId
            WHERE h.IsArchived = 0
              AND NOT EXISTS (SELECT 1
                              FROM dbo.HabitLogs AS l
                              WHERE l.HabitId = h.HabitId
                                AND l.LogDate >= DATEADD(DAY, 1 - @Days, CAST(SYSDATETIME() AS DATE)));
            """, UsesDays: true),

        new("in", "ЛЗ 4", "Кто занимается спортом", "Подзапрос IN",
            """
            SELECT  m.FullName AS [Участник], m.Email
            FROM dbo.Members AS m
            WHERE m.MemberId IN (SELECT h.MemberId
                                 FROM dbo.Habits AS h
                                 JOIN dbo.Categories AS c ON c.CategoryId = h.CategoryId
                                 WHERE c.Name = N'Спорт');
            """),

        new("correlated", "ЛЗ 4", "Отметки по каждой привычке", "Коррелированные подзапросы в SELECT",
            """
            SELECT  h.Title AS [Привычка],
                    (SELECT COUNT(*)       FROM dbo.HabitLogs AS l WHERE l.HabitId = h.HabitId) AS [Всего отметок],
                    (SELECT MAX(l.LogDate) FROM dbo.HabitLogs AS l WHERE l.HabitId = h.HabitId) AS [Последняя отметка]
            FROM dbo.Habits AS h
            ORDER BY [Всего отметок] DESC;
            """),

        new("derived", "ЛЗ 4", "Привычки с числом отметок выше среднего", "Производная таблица + скалярный подзапрос",
            """
            SELECT  t.Title AS [Привычка], t.LogsCount AS [Отметок]
            FROM (SELECT h.HabitId, h.Title, COUNT(l.LogId) AS LogsCount
                  FROM dbo.Habits AS h
                  LEFT JOIN dbo.HabitLogs AS l ON l.HabitId = h.HabitId
                  GROUP BY h.HabitId, h.Title) AS t
            WHERE t.LogsCount > (SELECT AVG(1.0 * x.LogsCount)
                                 FROM (SELECT COUNT(*) AS LogsCount FROM dbo.HabitLogs GROUP BY HabitId) AS x)
            ORDER BY t.LogsCount DESC;
            """),

        new("window", "ЛЗ 4", "Рейтинг участников", "CTE + оконная функция RANK()",
            """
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
            """),

        new("view", "ЛЗ 5", "Рейтинг за 30 дней", "Представление vw_MemberLeaderboard",
            """
            SELECT  FullName AS [Участник], ActiveHabits AS [Активных привычек],
                    Logs30Days AS [Отметок за 30 дней], BestStreak AS [Лучшая серия]
            FROM dbo.vw_MemberLeaderboard
            ORDER BY Logs30Days DESC;
            """),

        new("view2", "ЛЗ 5", "Активность по дням", "Представление vw_DailyActivity",
            """
            SELECT TOP (@Days) LogDate AS [Дата], LogsCount AS [Отметок],
                   ActiveMembers AS [Активных участников], TotalQuantity AS [Сумма количества]
            FROM dbo.vw_DailyActivity
            ORDER BY LogDate DESC;
            """, UsesDays: true),

        new("scalar", "ЛЗ 5", "Серии и выполнение плана", "Скалярные функции fn_CurrentStreak и fn_CompletionRate",
            """
            SELECT  h.Title AS [Привычка],
                    dbo.fn_CurrentStreak(h.HabitId) AS [Текущая серия],
                    dbo.fn_CompletionRate(h.HabitId,
                                          DATEADD(DAY, 1 - @Days, CAST(SYSDATETIME() AS DATE)),
                                          CAST(SYSDATETIME() AS DATE)) AS [Выполнение, %]
            FROM dbo.Habits AS h
            WHERE h.IsArchived = 0
            ORDER BY [Текущая серия] DESC, h.Title;
            """, UsesDays: true),

        new("tvf", "ЛЗ 5", "Выполнение за последние 7 дней", "Табличная функция fn_HabitCalendar + CROSS APPLY",
            """
            SELECT  h.Title AS [Привычка],
                    SUM(CASE WHEN cal.IsDone = 1 THEN 1 ELSE 0 END) AS [Выполнено дней из 7],
                    STRING_AGG(CASE WHEN cal.IsDone = 1 THEN N'■' ELSE N'□' END, N' ')
                        WITHIN GROUP (ORDER BY cal.CalendarDate) AS [Неделя]
            FROM dbo.Habits AS h
            CROSS APPLY dbo.fn_HabitCalendar(h.HabitId,
                                             DATEADD(DAY, -6, CAST(SYSDATETIME() AS DATE)),
                                             CAST(SYSDATETIME() AS DATE)) AS cal
            WHERE h.IsArchived = 0
            GROUP BY h.HabitId, h.Title
            ORDER BY h.Title;
            """),
    };

    public static ReportDefinition? Find(string? key) =>
        Reports.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Выполняет отчёт. Параметры @Days и @MinLogs передаются только тем запросам, которые их используют.</summary>
    public async Task<TableResult> RunAsync(ReportDefinition report, int days, int minLogs)
    {
        var args = new List<(string, object?)>();
        if (report.UsesDays) args.Add(("@Days", days));
        if (report.UsesMinLogs) args.Add(("@MinLogs", minLogs));

        await using var connection = await _db.OpenUserAsync();
        return await connection.TableAsync(report.Sql, args.ToArray());
    }

    /// <summary>
    /// Отчёт по участнику: процедура dbo.usp_MemberReport возвращает ДВА результирующих набора.
    /// Переход ко второму набору — SqlDataReader.NextResultAsync().
    /// </summary>
    public async Task<(TableResult Summary, TableResult Details)> MemberReportAsync(int memberId, DateTime? from, DateTime? to)
    {
        await using var connection = await _db.OpenUserAsync();
        await using var command = connection.Proc("dbo.usp_MemberReport",
            ("@MemberId", memberId), ("@DateFrom", from?.Date), ("@DateTo", to?.Date));
        await using var reader = await command.ExecuteReaderAsync();

        var summary = await reader.ReadTableAsync();
        var details = await reader.NextResultAsync() ? await reader.ReadTableAsync() : new TableResult();
        return (summary, details);
    }

    /// <summary>Многооператорная табличная функция dbo.fn_MemberStats.</summary>
    public async Task<TableResult> MemberStatsAsync(int memberId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.TableAsync(
            """
            SELECT Title AS [Привычка], TotalLogs AS [Всего отметок],
                   CurrentStreak AS [Текущая серия], Rate30 AS [Выполнение за 30 дней, %]
            FROM dbo.fn_MemberStats(@MemberId)
            ORDER BY TotalLogs DESC;
            """,
            ("@MemberId", memberId));
    }
}
