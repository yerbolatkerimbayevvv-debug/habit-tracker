using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using HabitTracker.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 9. Главная страница: первое подключение к SQL Server и первый запрос
/// (сведения о сервере и текущей учётной записи), а также привычки на сегодня.
/// </summary>
public class IndexModel : AppPageModel
{
    private readonly Db _db;
    private readonly HabitRepository _habits;

    public IndexModel(Db db, HabitRepository habits)
    {
        _db = db;
        _habits = habits;
    }

    public const string ConnectionSql = """
        SELECT  @@SERVERNAME                                        AS [Сервер],
                CAST(SERVERPROPERTY('Edition') AS NVARCHAR(128))        AS [Редакция],
                CAST(SERVERPROPERTY('ProductVersion') AS NVARCHAR(128)) AS [Версия],
                DB_NAME()                                           AS [База данных],
                SUSER_SNAME()                                       AS [Login],
                USER_NAME()                                         AS [User базы],
                @@SPID                                              AS [SPID],
                SYSDATETIME()                                       AS [Время сервера];
        """;

    public TableResult? Connection { get; private set; }
    public List<TodayHabit> Today { get; private set; } = new();
    public TableResult? Leaderboard { get; private set; }
    public int MembersCount { get; private set; }
    public int HabitsCount { get; private set; }
    public int LogsCount { get; private set; }
    public int LogsToday { get; private set; }

    public async Task OnGetAsync()
    {
        await TryAsync(async () =>
        {
            await using var connection = await _db.OpenUserAsync();

            // Первый запрос приложения к серверу
            Connection = await connection.TableAsync(ConnectionSql);

            MembersCount = await connection.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Members;");
            HabitsCount = await connection.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Habits WHERE IsArchived = 0;");
            LogsCount = await connection.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.HabitLogs;");
            LogsToday = await connection.ScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.HabitLogs WHERE LogDate = CAST(SYSDATETIME() AS DATE);");

            Leaderboard = await connection.TableAsync(
                """
                SELECT FullName AS [Участник], ActiveHabits AS [Привычек],
                       Logs30Days AS [Отметок за 30 дней], BestStreak AS [Лучшая серия]
                FROM dbo.vw_MemberLeaderboard
                ORDER BY Logs30Days DESC;
                """);

            Today = await _habits.TodayAsync();
        });
    }

    public async Task<IActionResult> OnPostCheckInAsync(int habitId)
    {
        await TryAsync(async () =>
        {
            var (streak, _) = await _habits.CheckInAsync(habitId, null, 1, null);
            Ok($"Отмечено. Текущая серия: {streak} дн.");
        });
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUndoAsync(int habitId)
    {
        await TryAsync(() => _habits.UndoTodayAsync(habitId), "Сегодняшняя отметка снята.");
        return RedirectToPage();
    }
}
