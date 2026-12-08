using System.Data;
using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using HabitTracker.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 7. Транзакции COMMIT / ROLLBACK и обработка ошибок — два способа:
///   А) транзакция в хранимой процедуре (T-SQL: BEGIN TRAN ... TRY/CATCH ... ROLLBACK);
///   Б) транзакция в приложении (ADO.NET: SqlTransaction, Commit / Rollback).
/// </summary>
public class TransactionsModel : AppPageModel
{
    private readonly HabitRepository _habits;

    public TransactionsModel(HabitRepository habits) => _habits = habits;

    public List<Lookup> Habits { get; private set; } = new();

    /// <summary>Журнал последней демонстрации (сохраняется в сеансе на время перенаправления).</summary>
    public List<string> Steps { get; private set; } = new();
    public string? StepsTitle { get; private set; }

    public bool CanMerge => Session.Can(Perm.Merge);
    public bool CanInsertLogs => Session.Can(Perm.LogsInsert);

    public async Task OnGetAsync()
    {
        await TryAsync(async () => Habits = await _habits.ActiveHabitLookupAsync());

        (StepsTitle, Steps) = TakeLog();
    }

    /// <summary>А. Объединение привычек процедурой dbo.usp_MergeHabits.</summary>
    public async Task<IActionResult> OnPostMergeAsync(int sourceId, int targetId, bool simulateError)
    {
        var steps = new List<string>();
        try
        {
            var sourceBefore = await _habits.CountLogsAsync(sourceId);
            var targetBefore = await _habits.CountLogsAsync(targetId);
            steps.Add($"До: у исходной привычки {sourceBefore} отметок, у целевой {targetBefore}.");
            steps.Add($"EXEC dbo.usp_MergeHabits @SourceHabitId = {sourceId}, @TargetHabitId = {targetId}, @SimulateError = {(simulateError ? 1 : 0)};");

            try
            {
                var (moved, duplicates) = await _habits.MergeAsync(sourceId, targetId, simulateError);
                steps.Add($"COMMIT. Перенесено отметок: {moved}, удалено дубликатов по дате: {duplicates}. Исходная привычка отправлена в архив.");
                Ok("Транзакция зафиксирована (COMMIT).");
            }
            catch (SqlException ex)
            {
                var message = SqlErrors.Translate(ex);
                steps.Add("ОШИБКА: " + message);

                if (ex.Number is >= 50030 and <= 50034)
                {
                    // ошибки проверок процедуры: THROW до BEGIN TRANSACTION
                    steps.Add("Процедура отклонила операцию на этапе проверок, до BEGIN TRANSACTION — изменений не было.");
                    Fail("Операция отклонена: " + message);
                }
                else
                {
                    steps.Add("Блок CATCH процедуры выполнил ROLLBACK TRANSACTION и передал ошибку приложению (THROW).");
                    Fail("Транзакция отменена (ROLLBACK): " + message);
                }
            }

            var sourceAfter = await _habits.CountLogsAsync(sourceId);
            var targetAfter = await _habits.CountLogsAsync(targetId);
            steps.Add($"После: у исходной привычки {sourceAfter} отметок, у целевой {targetAfter}.");
            if (sourceAfter == sourceBefore && targetAfter == targetBefore)
                steps.Add("Данные не изменились: операция выполняется целиком или не выполняется совсем (атомарность).");
        }
        catch (SqlException ex)
        {
            Fail(SqlErrors.Translate(ex));
        }

        SaveSteps("А. Транзакция в хранимой процедуре", steps);
        return RedirectToPage();
    }

    /// <summary>Б. Несколько INSERT в одной транзакции ADO.NET.</summary>
    public async Task<IActionResult> OnPostBulkAsync(int habitId, DateTime startDate, int days, string isolation, bool addDuplicate)
    {
        days = Math.Clamp(days, 1, 14);
        var level = isolation switch
        {
            "ReadUncommitted" => IsolationLevel.ReadUncommitted,
            "RepeatableRead" => IsolationLevel.RepeatableRead,
            "Serializable" => IsolationLevel.Serializable,
            _ => IsolationLevel.ReadCommitted
        };

        var dates = Enumerable.Range(0, days).Select(i => startDate.Date.AddDays(i)).ToList();
        if (addDuplicate) dates.Add(dates[0]);      // повтор даты нарушит UNIQUE (HabitId, LogDate)

        var steps = new List<string>();
        try
        {
            var before = await _habits.CountLogsAsync(habitId);
            steps.Add($"До: {before} отметок.");

            var result = await _habits.BulkCheckInAsync(habitId, dates, level);
            steps.AddRange(result.Steps);

            var after = await _habits.CountLogsAsync(habitId);
            steps.Add($"После: {after} отметок.");

            if (result.Committed)
                Ok($"Транзакция зафиксирована: добавлено отметок — {after - before}.");
            else
                Fail("Транзакция отменена (ROLLBACK): " + result.Error);
        }
        catch (SqlException ex)
        {
            Fail(SqlErrors.Translate(ex));
        }

        SaveSteps("Б. Транзакция ADO.NET (SqlTransaction)", steps);
        return RedirectToPage();
    }

    private void SaveSteps(string title, List<string> steps) => SaveLog(title, steps);
}
