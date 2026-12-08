using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 8 и ЛЗ 12. Модель безопасности SQL Server:
///  - для любого вошедшего: кто я и какие права у меня есть (проверка прав доступа);
///  - для администратора: Logins, Users, Roles, список GRANT / DENY, выдача и отзыв прав,
///    матрица прав каждой учебной учётной записи.
/// </summary>
public class SecurityModel : AppPageModel
{
    private readonly SecurityRepository _security;

    public SecurityModel(SecurityRepository security) => _security = security;

    public TableResult? WhoAmI { get; private set; }
    public TableResult? MyPermissions { get; private set; }

    public bool IsAdmin => Session.HasAdminRights;
    public bool WindowsOnly { get; private set; }
    public TableResult? Logins { get; private set; }
    public TableResult? Users { get; private set; }
    public TableResult? RoleMembers { get; private set; }
    public TableResult? Permissions { get; private set; }
    public List<string> ObjectNames { get; private set; } = new();
    public List<(string User, TableResult Matrix)> UserMatrices { get; } = new();

    public async Task OnGetAsync()
    {
        await TryAsync(async () =>
        {
            WhoAmI = await _security.WhoAmIAsync();
            MyPermissions = await _security.MyPermissionsAsync();
        });

        if (!IsAdmin) return;

        await TryAsync(async () =>
        {
            WindowsOnly = await _security.IsWindowsOnlyAsync();
            Logins = await _security.LoginsAsync();
            Users = await _security.UsersAsync();
            RoleMembers = await _security.RoleMembersAsync();
            Permissions = await _security.PermissionsAsync();
            ObjectNames = await _security.ObjectNamesAsync();

            foreach (var user in SecurityRepository.DemoUsers)
                UserMatrices.Add((user, await _security.PermissionsOfAsync(user)));
        });
    }

    /// <summary>GRANT / DENY / REVOKE из приложения (только администратор).</summary>
    public async Task<IActionResult> OnPostApplyAsync(string op, string permission, string objectName, string role)
    {
        if (!IsAdmin)
        {
            Fail("Управлять правами может только администратор.");
            return RedirectToPage();
        }

        await TryAsync(async () =>
        {
            var sql = await _security.ApplyPermissionAsync(op, permission, objectName, role);
            Ok("Выполнено: " + sql);
        });
        return RedirectToPage();
    }

    /// <summary>Обновляет права в сеансе: после GRANT / DENY / REVOKE кнопки интерфейса должны измениться.</summary>
    public async Task<IActionResult> OnPostRefreshAsync([FromServices] Db db)
    {
        await TryAsync(async () =>
        {
            var current = Session.Info!;
            await using var connection = await db.OpenUserAsync();
            var info = await _security.LoadSessionAsync(connection);
            info.Mode = current.Mode;
            info.Password = current.Password;
            Session.SignIn(info);
            Ok("Права перечитаны с сервера.");
        });
        return RedirectToPage();
    }
}
