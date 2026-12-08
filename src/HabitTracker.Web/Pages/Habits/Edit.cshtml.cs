using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using HabitTracker.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages.Habits;

/// <summary>
/// ЛЗ 10–11. Создание и изменение привычки: проверка ввода (валидация) и
/// параметризованные INSERT / UPDATE.
/// Проверка идёт в три слоя: атрибуты HTML5 в браузере -> атрибуты модели на сервере ->
/// ограничения CHECK / UNIQUE / FK в базе.
/// </summary>
public class EditModel : AppPageModel
{
    private readonly HabitRepository _habits;
    private readonly CatalogRepository _catalog;

    public EditModel(HabitRepository habits, CatalogRepository catalog)
    {
        _habits = habits;
        _catalog = catalog;
    }

    [BindProperty(SupportsGet = true)]
    public int? Id { get; set; }

    [BindProperty]
    public HabitInput Input { get; set; } = new();

    public List<Lookup> Members { get; private set; } = new();
    public List<Lookup> Categories { get; private set; } = new();
    public bool IsNew => Id is null;

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadLookupsAsync()) return Page();

        if (Id is { } id)
        {
            HabitRow? habit = null;
            await TryAsync(async () => habit = await _habits.GetAsync(id));
            if (habit is null) return NotFound();

            Input = new HabitInput
            {
                Title = habit.Title,
                Description = habit.Description,
                MemberId = habit.MemberId,
                CategoryId = habit.CategoryId,
                Frequency = habit.Frequency,
                TargetPerWeek = habit.TargetPerWeek,
                StartDate = habit.StartDate,
                IsArchived = habit.IsArchived
            };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        // Слой 2: серверная проверка модели (атрибуты и IValidatableObject в Models/Models.cs)
        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync();
            return Page();
        }

        var habitId = Id ?? 0;
        var saved = await TryAsync(async () =>
        {
            if (Id is { } id)
            {
                var rows = await _habits.UpdateAsync(id, Input);
                if (rows == 0) throw new AppException("Привычка не найдена.");
                Ok("Привычка сохранена.");
            }
            else
            {
                habitId = await _habits.CreateAsync(Input);
                Ok("Привычка создана.");
            }
        });

        // Слой 3: ошибку ограничения базы (например, дубль названия) показываем над формой
        if (!saved)
        {
            await LoadLookupsAsync();
            return Page();
        }

        return RedirectToPage("/Habits/Details", new { id = habitId });
    }

    private async Task<bool> LoadLookupsAsync() => await TryAsync(async () =>
    {
        Members = await _catalog.MemberLookupAsync();
        Categories = await _catalog.CategoryLookupAsync();
    });
}
