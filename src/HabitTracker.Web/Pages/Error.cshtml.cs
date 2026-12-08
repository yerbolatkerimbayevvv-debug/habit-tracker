using HabitTracker.Web.Data;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Pages;

/// <summary>ЛЗ 11. Последний рубеж обработки ошибок: сюда попадает всё, что не перехвачено на страницах.</summary>
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
public class ErrorModel : PageModel
{
    public string Message { get; private set; } = "Произошла непредвиденная ошибка.";

    public void OnGet() => Describe();

    public void OnPost() => Describe();

    private void Describe()
    {
        var error = HttpContext.Features.Get<IExceptionHandlerPathFeature>()?.Error;
        Message = error switch
        {
            SqlException sql => SqlErrors.Translate(sql),
            null => Message,
            _ => error.Message
        };
    }
}
