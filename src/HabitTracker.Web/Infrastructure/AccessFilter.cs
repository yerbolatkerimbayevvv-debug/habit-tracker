using HabitTracker.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace HabitTracker.Web.Infrastructure;

/// <summary>
/// ЛЗ 12. Проверка доступа перед выполнением любой страницы:
///   1) база ещё не установлена        -> страница «Установка БД»;
///   2) пользователь не вошёл          -> страница входа;
///   3) страница обслуживания без прав -> отказ с сообщением.
/// Это проверка на уровне приложения. Вторая, главная линия защиты — права в самом SQL Server:
/// запрос под логином без прав сервер отклонит, даже если обойти интерфейс.
/// </summary>
public sealed class AccessFilter : IAsyncPageFilter
{
    /// <summary>Страницы, доступные без входа.</summary>
    private static readonly HashSet<string> OpenPages = new(StringComparer.OrdinalIgnoreCase)
        { "/Login", "/Setup", "/Syllabus", "/Error" };

    /// <summary>Страницы обслуживания: только администратор или владелец базы.</summary>
    private static readonly HashSet<string> AdminPages = new(StringComparer.OrdinalIgnoreCase)
        { "/Backup", "/Agent" };

    private readonly Db _db;
    private readonly UserSession _session;
    private readonly ITempDataDictionaryFactory _tempData;

    public AccessFilter(Db db, UserSession session, ITempDataDictionaryFactory tempData)
    {
        _db = db;
        _session = session;
        _tempData = tempData;
    }

    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var page = context.ActionDescriptor.ViewEnginePath;      // например, "/Habits/Index"
        var isOpen = OpenPages.Contains(page);

        if (page is not ("/Setup" or "/Syllabus" or "/Error"))
        {
            var status = await _db.GetStatusAsync();
            if (!status.DatabaseExists)
            {
                context.Result = new RedirectToPageResult("/Setup");
                return;
            }
        }

        if (!isOpen && !_session.IsAuthenticated)
        {
            var request = context.HttpContext.Request;
            context.Result = new RedirectToPageResult("/Login", new { returnUrl = request.Path + request.QueryString });
            return;
        }

        if (AdminPages.Contains(page) && !_session.HasAdminRights)
        {
            _tempData.GetTempData(context.HttpContext)["FlashError"] =
                "Раздел обслуживания доступен только роли role_habit_admin или владельцу базы. " +
                $"Вы вошли как «{_session.Info!.Login}» ({_session.Info.RoleTitle}).";
            context.Result = new RedirectToPageResult("/Security");
            return;
        }

        await next();
    }
}
