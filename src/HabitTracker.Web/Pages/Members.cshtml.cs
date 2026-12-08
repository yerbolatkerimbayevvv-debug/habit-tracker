using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using HabitTracker.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 10. Участники: полный CRUD на одной странице и поиск.
/// Удаление участника с привычками отклоняет внешний ключ FK_Habits_Members (ошибка 547).
/// </summary>
public class MembersModel : AppPageModel
{
    private readonly CatalogRepository _catalog;

    public MembersModel(CatalogRepository catalog) => _catalog = catalog;

    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public int? Edit { get; set; }
    [BindProperty] public MemberInput Input { get; set; } = new();

    public List<MemberRow> Items { get; private set; } = new();

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id && Items.FirstOrDefault(m => m.MemberId == id) is { } member)
        {
            Input = new MemberInput
            {
                MemberId = member.MemberId,
                UserName = member.UserName,
                FullName = member.FullName,
                Email = member.Email,
                IsActive = member.IsActive
            };
        }
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync();
            return Page();
        }

        var saved = await TryAsync(() => _catalog.SaveMemberAsync(Input),
            Input.MemberId == 0 ? "Участник добавлен." : "Участник сохранён.");
        if (!saved)
        {
            await LoadAsync();
            return Page();
        }
        return RedirectToPage(new { Q });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await TryAsync(async () =>
        {
            var rows = await _catalog.DeleteMemberAsync(id);
            Ok(rows > 0 ? "Участник удалён." : "Участник уже был удалён.");
        });
        return RedirectToPage(new { Q });
    }

    private Task LoadAsync() => TryAsync(async () => Items = await _catalog.MembersAsync(Q));
}
