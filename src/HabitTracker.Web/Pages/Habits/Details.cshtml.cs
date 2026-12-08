using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using HabitTracker.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages.Habits;

/// <summary>
/// Карточка привычки: чтение (представление и функции), отметки через хранимую процедуру,
/// цели (их достижение отслеживает триггер) и удаление привычки.
/// </summary>
public class DetailsModel : AppPageModel
{
    private readonly HabitRepository _habits;

    public DetailsModel(HabitRepository habits) => _habits = habits;

    [BindProperty(SupportsGet = true)]
    public int Id { get; set; }

    [BindProperty] public CheckInInput CheckIn { get; set; } = new();
    [BindProperty] public GoalInput Goal { get; set; } = new();

    public HabitRow? Habit { get; private set; }
    public int Streak { get; private set; }
    public decimal Rate30 { get; private set; }
    public List<CalendarDay> Calendar { get; private set; } = new();
    public List<LogRow> Logs { get; private set; } = new();
    public List<GoalRow> Goals { get; private set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        await LoadAsync();
        return Habit is null ? NotFound() : Page();
    }

    /// <summary>Отметка за выбранную дату: EXEC dbo.usp_CheckIn.</summary>
    public async Task<IActionResult> OnPostCheckInAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(CheckIn, nameof(CheckIn)))
        {
            Fail(FirstError());
            return RedirectToPage(new { id = Id });
        }

        await TryAsync(async () =>
        {
            var (streak, total) = await _habits.CheckInAsync(Id, CheckIn.LogDate, CheckIn.Quantity, CheckIn.Note);
            Ok($"Отметка за {CheckIn.LogDate:dd.MM.yyyy} сохранена. Серия: {streak} дн., всего отметок: {total}.");
        });
        return RedirectToPage(new { id = Id });
    }

    public async Task<IActionResult> OnPostDeleteLogAsync(long logId)
    {
        await TryAsync(() => _habits.DeleteLogAsync(logId), "Отметка удалена.");
        return RedirectToPage(new { id = Id });
    }

    public async Task<IActionResult> OnPostAddGoalAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(Goal, nameof(Goal)))
        {
            Fail(FirstError());
            return RedirectToPage(new { id = Id });
        }

        await TryAsync(() => _habits.AddGoalAsync(Id, Goal), "Цель добавлена.");
        return RedirectToPage(new { id = Id });
    }

    public async Task<IActionResult> OnPostDeleteGoalAsync(int goalId)
    {
        await TryAsync(() => _habits.DeleteGoalAsync(goalId), "Цель удалена.");
        return RedirectToPage(new { id = Id });
    }

    /// <summary>DELETE привычки. Редактору сервер откажет: для его роли задан DENY DELETE.</summary>
    public async Task<IActionResult> OnPostDeleteAsync()
    {
        var deleted = await TryAsync(async () =>
        {
            var rows = await _habits.DeleteAsync(Id);
            Ok(rows > 0 ? "Привычка удалена вместе с отметками и целями." : "Привычка уже была удалена.");
        });
        return deleted ? RedirectToPage("/Habits/Index") : RedirectToPage(new { id = Id });
    }

    private string FirstError() =>
        ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrEmpty(m))
        ?? "Проверьте введённые данные.";

    private async Task LoadAsync()
    {
        await TryAsync(async () =>
        {
            Habit = await _habits.GetAsync(Id);
            if (Habit is null) return;

            (Streak, Rate30) = await _habits.StatsAsync(Id);
            Calendar = await _habits.CalendarAsync(Id, DateTime.Today.AddDays(-27), DateTime.Today);
            Logs = await _habits.LogsAsync(Id, 20);
            Goals = await _habits.GoalsAsync(Id);
        });
    }
}
