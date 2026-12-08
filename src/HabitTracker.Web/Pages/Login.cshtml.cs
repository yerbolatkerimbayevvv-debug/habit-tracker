using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 12. Вход в приложение учётной записью SQL Server.
/// Логин и пароль проверяет сам сервер: приложение пробует открыть подключение с этими данными.
/// После входа роли и права запрашиваются у SQL Server и сохраняются в сеансе.
/// </summary>
public class LoginModel : AppPageModel
{
    private readonly Db _db;
    private readonly SecurityRepository _security;

    public LoginModel(Db db, SecurityRepository security)
    {
        _db = db;
        _security = security;
    }

    [BindProperty] public string? UserLogin { get; set; }
    [BindProperty] public string? UserPassword { get; set; }

    public bool WindowsOnly { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync() => await LoadModeAsync();

    /// <summary>Вход под SQL-логином (аутентификация SQL Server).</summary>
    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(UserLogin) || string.IsNullOrEmpty(UserPassword))
        {
            ErrorMessage = "Введите логин и пароль.";
            await LoadModeAsync();
            return Page();
        }

        try
        {
            await using var connection = await Db.OpenAsync(_db.LoginConnectionString(UserLogin.Trim(), UserPassword));
            var info = await _security.LoadSessionAsync(connection);
            info.Mode = SessionInfo.SqlMode;
            info.Password = UserPassword;
            Session.SignIn(info);
        }
        catch (SqlException ex)
        {
            ErrorMessage = SqlErrors.Translate(ex);
            await LoadModeAsync();
            return Page();
        }

        return LocalRedirect(SafeReturnUrl(returnUrl));
    }

    /// <summary>Вход владельцем базы: служебное подключение из appsettings.json (Windows-аутентификация).</summary>
    public async Task<IActionResult> OnPostOwnerAsync(string? returnUrl)
    {
        try
        {
            await using var connection = await _db.OpenOwnerAsync();
            var info = await _security.LoadSessionAsync(connection);
            info.Mode = SessionInfo.OwnerMode;
            Session.SignIn(info);
        }
        catch (SqlException ex)
        {
            ErrorMessage = SqlErrors.Translate(ex);
            await LoadModeAsync();
            return Page();
        }

        return LocalRedirect(SafeReturnUrl(returnUrl));
    }

    public IActionResult OnPostLogout()
    {
        Session.SignOut();
        return RedirectToPage("/Login");
    }

    private string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/";

    private async Task LoadModeAsync()
    {
        try
        {
            WindowsOnly = await _security.IsWindowsOnlyAsync();
        }
        catch (SqlException)
        {
            WindowsOnly = false;
        }
    }
}
