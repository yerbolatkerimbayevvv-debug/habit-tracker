using System.Data;
using HabitTracker.Web.Models;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Data;

/// <summary>Результат демонстрации транзакции: журнал шагов и итог.</summary>
public sealed class TransactionDemoResult
{
    public bool Committed { get; set; }
    public string? Error { get; set; }
    public List<string> Steps { get; } = new();
}

/// <summary>
/// ЛЗ 10–11. Привычки, отметки и цели: CRUD параметризованными запросами,
/// поиск через хранимую процедуру, вызовы функций и транзакции.
/// Все запросы идут под подключением вошедшего пользователя.
/// </summary>
public sealed class HabitRepository
{
    private readonly Db _db;

    public HabitRepository(Db db) => _db = db;

    private const string HabitColumns =
        "HabitId, Title, Description, Frequency, TargetPerWeek, StartDate, IsArchived, " +
        "MemberId, MemberName, CategoryId, CategoryName, CategoryColor, TotalLogs, LastLogDate, CurrentStreak";

    private static HabitRow MapHabit(SqlDataReader r) => new()
    {
        HabitId = r.Get<int>("HabitId"),
        Title = r.Get<string>("Title"),
        Description = r.Get<string?>("Description"),
        Frequency = r.Get<string>("Frequency"),
        TargetPerWeek = r.Get<int>("TargetPerWeek"),
        StartDate = r.Get<DateTime>("StartDate"),
        IsArchived = r.Get<bool>("IsArchived"),
        MemberId = r.Get<int>("MemberId"),
        MemberName = r.Get<string>("MemberName"),
        CategoryId = r.Get<int>("CategoryId"),
        CategoryName = r.Get<string>("CategoryName"),
        CategoryColor = r.Get<string>("CategoryColor"),
        TotalLogs = r.Get<int>("TotalLogs"),
        LastLogDate = r.Get<DateTime?>("LastLogDate"),
        CurrentStreak = r.Get<int>("CurrentStreak")
    };

    /* ================= ЧТЕНИЕ ================= */

    /// <summary>
    /// Поиск и фильтрация: вызов хранимой процедуры dbo.usp_SearchHabits.
    /// Входные параметры — условия фильтра, OUTPUT-параметр @TotalCount — общее число найденных строк.
    /// </summary>
    public async Task<(List<HabitRow> Items, int Total)> SearchAsync(HabitFilter filter)
    {
        await using var connection = await _db.OpenUserAsync();
        await using var command = connection.Proc("dbo.usp_SearchHabits",
            ("@Search", filter.Q),
            ("@CategoryId", filter.CategoryId),
            ("@MemberId", filter.MemberId),
            ("@Frequency", string.IsNullOrEmpty(filter.Frequency) ? null : filter.Frequency),
            ("@IncludeArchived", filter.Archived),
            ("@SortBy", filter.Sort),
            ("@PageNumber", filter.PageNo),
            ("@PageSize", filter.PageSize));

        var total = command.Parameters.Add("@TotalCount", SqlDbType.Int);
        total.Direction = ParameterDirection.Output;

        var items = await command.ReadListAsync(MapHabit);
        // значение OUTPUT-параметра доступно после закрытия SqlDataReader
        return (items, total.Value is int count ? count : 0);
    }

    /// <summary>Одна привычка из представления dbo.vw_HabitOverview.</summary>
    public async Task<HabitRow?> GetAsync(int habitId)
    {
        await using var connection = await _db.OpenUserAsync();
        var rows = await connection.QueryAsync(
            $"SELECT {HabitColumns} FROM dbo.vw_HabitOverview WHERE HabitId = @HabitId;",
            MapHabit, ("@HabitId", habitId));
        return rows.FirstOrDefault();
    }

    /// <summary>Активные привычки и признак «отмечена сегодня» (подзапрос EXISTS).</summary>
    public async Task<List<TodayHabit>> TodayAsync()
    {
        const string sql = """
            SELECT v.HabitId, v.Title, v.MemberName, v.CategoryName, v.CategoryColor, v.CurrentStreak,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.HabitLogs AS l
                                          WHERE l.HabitId = v.HabitId
                                            AND l.LogDate = CAST(SYSDATETIME() AS DATE))
                             THEN 1 ELSE 0 END AS BIT) AS DoneToday
            FROM dbo.vw_HabitOverview AS v
            WHERE v.IsArchived = 0
            ORDER BY v.MemberName, v.Title;
            """;

        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(sql, r => new TodayHabit(
            r.Get<int>("HabitId"), r.Get<string>("Title"), r.Get<string>("MemberName"), r.Get<string>("CategoryName"),
            r.Get<string>("CategoryColor"), r.Get<int>("CurrentStreak"), r.Get<bool>("DoneToday")));
    }

    public async Task<List<Lookup>> ActiveHabitLookupAsync()
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(
            """
            SELECT h.HabitId, m.FullName + N' — ' + h.Title AS Name
            FROM dbo.Habits AS h
            JOIN dbo.Members AS m ON m.MemberId = h.MemberId
            WHERE h.IsArchived = 0
            ORDER BY m.FullName, h.Title;
            """,
            r => new Lookup(r.Get<int>("HabitId"), r.Get<string>("Name")));
    }

    /* ================= CRUD: параметризованные INSERT / UPDATE / DELETE ================= */

    /// <summary>CREATE. Возвращает идентификатор новой строки.</summary>
    public async Task<int> CreateAsync(HabitInput input)
    {
        // SCOPE_IDENTITY(), а не OUTPUT INSERTED: на таблице есть триггеры
        const string sql = """
            INSERT INTO dbo.Habits (MemberId, CategoryId, Title, Description, Frequency, TargetPerWeek, StartDate, IsArchived)
            VALUES (@MemberId, @CategoryId, @Title, @Description, @Frequency, @TargetPerWeek, @StartDate, @IsArchived);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """;

        await using var connection = await _db.OpenUserAsync();
        return await connection.ScalarAsync<int>(sql, HabitArgs(input));
    }

    /// <summary>UPDATE. Возвращает число изменённых строк (0 — привычка не найдена).</summary>
    public async Task<int> UpdateAsync(int habitId, HabitInput input)
    {
        const string sql = """
            UPDATE dbo.Habits
            SET MemberId = @MemberId, CategoryId = @CategoryId, Title = @Title, Description = @Description,
                Frequency = @Frequency, TargetPerWeek = @TargetPerWeek, StartDate = @StartDate, IsArchived = @IsArchived
            WHERE HabitId = @HabitId;
            """;

        await using var connection = await _db.OpenUserAsync();
        return await connection.ExecuteAsync(sql, HabitArgs(input).Append(("@HabitId", (object?)habitId)).ToArray());
    }

    /// <summary>DELETE. Отметки и цели удаляются каскадно (ON DELETE CASCADE).</summary>
    public async Task<int> DeleteAsync(int habitId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.ExecuteAsync("DELETE FROM dbo.Habits WHERE HabitId = @HabitId;", ("@HabitId", habitId));
    }

    public async Task<int> SetArchivedAsync(int habitId, bool archived)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.ExecuteAsync(
            "UPDATE dbo.Habits SET IsArchived = @IsArchived WHERE HabitId = @HabitId;",
            ("@IsArchived", archived), ("@HabitId", habitId));
    }

    private static (string Name, object? Value)[] HabitArgs(HabitInput input) => new (string, object?)[]
    {
        ("@MemberId", input.MemberId),
        ("@CategoryId", input.CategoryId),
        ("@Title", input.Title.Trim()),
        ("@Description", string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim()),
        ("@Frequency", input.Frequency),
        ("@TargetPerWeek", input.Frequency == "daily" ? 7 : input.TargetPerWeek),
        ("@StartDate", input.StartDate.Date),
        ("@IsArchived", input.IsArchived)
    };

    /* ================= ОТМЕТКИ ================= */

    /// <summary>Отметка выполнения: хранимая процедура dbo.usp_CheckIn возвращает строку с текущей серией.</summary>
    public async Task<(int Streak, int TotalLogs)> CheckInAsync(int habitId, DateTime? date, int quantity, string? note)
    {
        await using var connection = await _db.OpenUserAsync();
        await using var command = connection.Proc("dbo.usp_CheckIn",
            ("@HabitId", habitId), ("@LogDate", date?.Date), ("@Quantity", quantity), ("@Note", note));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync()
            ? (reader.Get<int>("CurrentStreak"), reader.Get<int>("TotalLogs"))
            : (0, 0);
    }

    public async Task<int> UndoTodayAsync(int habitId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.ExecuteAsync(
            "DELETE FROM dbo.HabitLogs WHERE HabitId = @HabitId AND LogDate = CAST(SYSDATETIME() AS DATE);",
            ("@HabitId", habitId));
    }

    public async Task<List<LogRow>> LogsAsync(int habitId, int top = 30)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(
            """
            SELECT TOP (@Top) LogId, LogDate, Quantity, Note, CreatedAt
            FROM dbo.HabitLogs
            WHERE HabitId = @HabitId
            ORDER BY LogDate DESC;
            """,
            r => new LogRow(r.Get<long>("LogId"), r.Get<DateTime>("LogDate"), r.Get<int>("Quantity"),
                r.Get<string?>("Note"), r.Get<DateTime>("CreatedAt")),
            ("@Top", top), ("@HabitId", habitId));
    }

    public async Task<int> DeleteLogAsync(long logId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.ExecuteAsync("DELETE FROM dbo.HabitLogs WHERE LogId = @LogId;", ("@LogId", logId));
    }

    /* ================= ФУНКЦИИ (ЛЗ 5) ================= */

    /// <summary>Табличная функция dbo.fn_HabitCalendar: строка на каждый день периода.</summary>
    public async Task<List<CalendarDay>> CalendarAsync(int habitId, DateTime from, DateTime to)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(
            "SELECT CalendarDate, IsDone, Quantity FROM dbo.fn_HabitCalendar(@HabitId, @From, @To) ORDER BY CalendarDate;",
            r => new CalendarDay(r.Get<DateTime>("CalendarDate"), r.Get<bool>("IsDone"), r.Get<int>("Quantity")),
            ("@HabitId", habitId), ("@From", from.Date), ("@To", to.Date));
    }

    /// <summary>Скалярные функции dbo.fn_CurrentStreak и dbo.fn_CompletionRate.</summary>
    public async Task<(int Streak, decimal Rate30)> StatsAsync(int habitId)
    {
        await using var connection = await _db.OpenUserAsync();
        await using var command = connection.Text(
            """
            SELECT dbo.fn_CurrentStreak(@HabitId) AS Streak,
                   ISNULL(dbo.fn_CompletionRate(@HabitId, DATEADD(DAY, -29, CAST(SYSDATETIME() AS DATE)),
                                                CAST(SYSDATETIME() AS DATE)), 0) AS Rate30;
            """,
            ("@HabitId", habitId));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? (reader.Get<int>("Streak"), reader.Get<decimal>("Rate30")) : (0, 0m);
    }

    /* ================= ЦЕЛИ ================= */

    public async Task<List<GoalRow>> GoalsAsync(int habitId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(
            "SELECT GoalId, TargetDays, Deadline, IsAchieved, AchievedAt FROM dbo.Goals WHERE HabitId = @HabitId ORDER BY GoalId;",
            r => new GoalRow(r.Get<int>("GoalId"), r.Get<int>("TargetDays"), r.Get<DateTime?>("Deadline"),
                r.Get<bool>("IsAchieved"), r.Get<DateTime?>("AchievedAt")),
            ("@HabitId", habitId));
    }

    public async Task AddGoalAsync(int habitId, GoalInput input)
    {
        // Если отметок уже достаточно, цель сразу создаётся достигнутой; дальше за этим следит триггер
        const string sql = """
            INSERT INTO dbo.Goals (HabitId, TargetDays, Deadline, IsAchieved, AchievedAt)
            SELECT @HabitId, @TargetDays, @Deadline,
                   CASE WHEN c.LogsCount >= @TargetDays THEN 1 ELSE 0 END,
                   CASE WHEN c.LogsCount >= @TargetDays THEN SYSDATETIME() END
            FROM (SELECT COUNT(*) AS LogsCount FROM dbo.HabitLogs WHERE HabitId = @HabitId) AS c;
            """;

        await using var connection = await _db.OpenUserAsync();
        await connection.ExecuteAsync(sql,
            ("@HabitId", habitId), ("@TargetDays", input.TargetDays), ("@Deadline", input.Deadline?.Date));
    }

    public async Task<int> DeleteGoalAsync(int goalId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.ExecuteAsync("DELETE FROM dbo.Goals WHERE GoalId = @GoalId;", ("@GoalId", goalId));
    }

    /* ================= ТРАНЗАКЦИИ (ЛЗ 7) ================= */

    public async Task<int> CountLogsAsync(int habitId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.HabitLogs WHERE HabitId = @HabitId;", ("@HabitId", habitId));
    }

    /// <summary>
    /// Транзакция на стороне сервера: процедура dbo.usp_MergeHabits (BEGIN TRAN ... COMMIT / ROLLBACK в TRY...CATCH).
    /// </summary>
    public async Task<(int Moved, int Duplicates)> MergeAsync(int sourceHabitId, int targetHabitId, bool simulateError)
    {
        await using var connection = await _db.OpenUserAsync();
        await using var command = connection.Proc("dbo.usp_MergeHabits",
            ("@SourceHabitId", sourceHabitId), ("@TargetHabitId", targetHabitId), ("@SimulateError", simulateError));
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync()
            ? (reader.Get<int>("MovedLogs"), reader.Get<int>("RemovedDuplicates"))
            : (0, 0);
    }

    /// <summary>
    /// Транзакция на стороне приложения (ADO.NET SqlTransaction): несколько INSERT выполняются
    /// как одно целое. Ошибка в любом из них — ROLLBACK, и в базе не остаётся ни одной из отметок.
    /// </summary>
    public async Task<TransactionDemoResult> BulkCheckInAsync(int habitId, IReadOnlyList<DateTime> dates, IsolationLevel isolation)
    {
        var result = new TransactionDemoResult();

        await using var connection = await _db.OpenUserAsync();
        await using var transaction = connection.BeginTransaction(isolation);
        result.Steps.Add($"BEGIN TRANSACTION (уровень изоляции: {isolation})");

        try
        {
            foreach (var date in dates)
            {
                await using var command = connection.Text(
                    "INSERT INTO dbo.HabitLogs (HabitId, LogDate, Quantity, Note) VALUES (@HabitId, @LogDate, 1, @Note);",
                    ("@HabitId", habitId), ("@LogDate", date.Date), ("@Note", "Массовая отметка"));
                command.Transaction = transaction;          // команда выполняется внутри транзакции
                await command.ExecuteNonQueryAsync();
                result.Steps.Add($"INSERT за {date:dd.MM.yyyy} — выполнен (пока не зафиксирован)");
            }

            await transaction.CommitAsync();
            result.Committed = true;
            result.Steps.Add("COMMIT — все отметки сохранены");
        }
        catch (SqlException ex)
        {
            result.Error = SqlErrors.Translate(ex);
            result.Steps.Add("ОШИБКА: " + result.Error);
            try
            {
                await transaction.RollbackAsync();
                result.Steps.Add("ROLLBACK — все INSERT этой транзакции отменены");
            }
            catch (InvalidOperationException)
            {
                // Ошибку вызвал THROW в триггере: сервер уже сам откатил транзакцию
                result.Steps.Add("ROLLBACK уже выполнен сервером (ошибка возникла в триггере)");
            }
        }

        return result;
    }
}
