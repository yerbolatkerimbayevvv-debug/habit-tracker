using System.Text.Json;
using HabitTracker.Web.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Infrastructure;

/// <summary>Ошибка с текстом, который можно показать пользователю (например, «запись не найдена»).</summary>
public sealed class AppException : Exception
{
    public AppException(string message) : base(message) { }
}

/// <summary>
/// Базовый класс страниц: единая обработка ошибок SQL Server (ЛЗ 11).
/// Любая операция с базой выполняется через TryAsync — исключение SqlException
/// превращается в понятное сообщение и показывается пользователю, приложение не падает.
/// </summary>
public abstract class AppPageModel : PageModel
{
    private UserSession? _session;

    public UserSession Session => _session ??= HttpContext.RequestServices.GetRequiredService<UserSession>();

    /// <summary>Сообщение об успехе (показывается один раз, в том числе после перенаправления).</summary>
    protected void Ok(string message) => TempData["FlashOk"] = message;

    /// <summary>Сообщение об ошибке.</summary>
    protected void Fail(string message) => TempData["FlashError"] = message;

    /// <summary>Сохраняет журнал операции в сеансе, чтобы показать его после перенаправления.</summary>
    protected void SaveLog(string title, IEnumerable<string> lines)
    {
        HttpContext.Session.SetString("ht.log.title", title);
        HttpContext.Session.SetString("ht.log.lines", JsonSerializer.Serialize(lines));
    }

    /// <summary>Забирает сохранённый журнал (показывается один раз).</summary>
    protected (string? Title, List<string> Lines) TakeLog()
    {
        var json = HttpContext.Session.GetString("ht.log.lines");
        if (json is null) return (null, new List<string>());

        var title = HttpContext.Session.GetString("ht.log.title");
        HttpContext.Session.Remove("ht.log.lines");
        HttpContext.Session.Remove("ht.log.title");
        return (title, JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>());
    }

    /// <summary>Выполняет действие с базой; при ошибке SQL Server показывает её текст и возвращает false.</summary>
    protected async Task<bool> TryAsync(Func<Task> action, string? okMessage = null)
    {
        try
        {
            await action();
            if (okMessage is not null) Ok(okMessage);
            return true;
        }
        catch (SqlException ex)
        {
            Fail(SqlErrors.Translate(ex));
            return false;
        }
        catch (AppException ex)
        {
            Fail(ex.Message);
            return false;
        }
    }
}
