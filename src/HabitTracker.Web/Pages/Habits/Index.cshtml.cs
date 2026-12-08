using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using HabitTracker.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages.Habits;

/// <summary>
/// ЛЗ 10–11. Список привычек: поиск, фильтрация, сортировка и постраничный вывод
/// через хранимую процедуру dbo.usp_SearchHabits.
/// </summary>
public class IndexModel : AppPageModel
{
    private readonly HabitRepository _habits;
    private readonly CatalogRepository _catalog;

    public IndexModel(HabitRepository habits, CatalogRepository catalog)
    {
        _habits = habits;
        _catalog = catalog;
    }

    /// <summary>Условия поиска приходят из строки запроса (GET), поэтому ссылкой на результат можно поделиться.</summary>
    [BindProperty(SupportsGet = true)]
    public HabitFilter Filter { get; set; } = new();

    public List<HabitRow> Items { get; private set; } = new();
    public int Total { get; private set; }
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Total / (double)Filter.PageSize));
    public List<Lookup> Members { get; private set; } = new();
    public List<Lookup> Categories { get; private set; } = new();

    public async Task OnGetAsync()
    {
        // Проверка ввода: недопустимые значения фильтра заменяются значениями по умолчанию
        if (!ModelState.IsValid) Filter.Q = Filter.Q?[..Math.Min(Filter.Q.Length, 100)];
        if (Filter.PageNo < 1) Filter.PageNo = 1;
        if (Filter.Sort is not ("title" or "streak" or "logs" or "recent")) Filter.Sort = "title";
        if (Filter.Frequency is not ("daily" or "weekly")) Filter.Frequency = null;
        Filter.PageSize = 8;

        await TryAsync(async () =>
        {
            Members = await _catalog.MemberLookupAsync();
            Categories = await _catalog.CategoryLookupAsync();
            (Items, Total) = await _habits.SearchAsync(Filter);
        });
    }

    public async Task<IActionResult> OnPostCheckInAsync(int id)
    {
        await TryAsync(async () =>
        {
            var (streak, _) = await _habits.CheckInAsync(id, null, 1, null);
            Ok($"Отмечено. Текущая серия: {streak} дн.");
        });
        return RedirectToPage(RouteFor(Filter.PageNo));
    }

    public async Task<IActionResult> OnPostArchiveAsync(int id, bool archived)
    {
        await TryAsync(() => _habits.SetArchivedAsync(id, archived),
            archived ? "Привычка перенесена в архив." : "Привычка возвращена из архива.");
        return RedirectToPage(RouteFor(Filter.PageNo));
    }

    /// <summary>Параметры строки запроса для ссылок постраничной навигации (фильтр сохраняется).</summary>
    public Dictionary<string, string> RouteFor(int pageNo)
    {
        var route = new Dictionary<string, string> { ["Filter.PageNo"] = pageNo.ToString() };
        if (!string.IsNullOrWhiteSpace(Filter.Q)) route["Filter.Q"] = Filter.Q;
        if (Filter.CategoryId is { } categoryId) route["Filter.CategoryId"] = categoryId.ToString();
        if (Filter.MemberId is { } memberId) route["Filter.MemberId"] = memberId.ToString();
        if (!string.IsNullOrEmpty(Filter.Frequency)) route["Filter.Frequency"] = Filter.Frequency;
        if (Filter.Archived) route["Filter.Archived"] = "true";
        if (Filter.Sort != "title") route["Filter.Sort"] = Filter.Sort;
        return route;
    }
}
