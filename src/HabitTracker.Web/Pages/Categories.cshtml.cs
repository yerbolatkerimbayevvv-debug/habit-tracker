using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using HabitTracker.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 10 и ЛЗ 6. Категории: CRUD на одной странице.
/// Удаление категории, к которой привязаны привычки, отклоняет триггер INSTEAD OF DELETE (ошибка 50020).
/// </summary>
public class CategoriesModel : AppPageModel
{
    private readonly CatalogRepository _catalog;

    public CategoriesModel(CatalogRepository catalog) => _catalog = catalog;

    [BindProperty(SupportsGet = true)] public int? Edit { get; set; }
    [BindProperty] public CategoryInput Input { get; set; } = new();

    public List<CategoryRow> Items { get; private set; } = new();

    public async Task OnGetAsync()
    {
        await LoadAsync();
        if (Edit is { } id && Items.FirstOrDefault(c => c.CategoryId == id) is { } category)
        {
            Input = new CategoryInput
            {
                CategoryId = category.CategoryId,
                Name = category.Name,
                Color = category.Color,
                Description = category.Description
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

        var saved = await TryAsync(() => _catalog.SaveCategoryAsync(Input),
            Input.CategoryId == 0 ? "Категория добавлена." : "Категория сохранена.");
        if (!saved)
        {
            await LoadAsync();
            return Page();
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await TryAsync(async () =>
        {
            var rows = await _catalog.DeleteCategoryAsync(id);
            Ok(rows > 0 ? "Категория удалена." : "Категория уже была удалена.");
        });
        return RedirectToPage();
    }

    private Task LoadAsync() => TryAsync(async () => Items = await _catalog.CategoriesAsync());
}
