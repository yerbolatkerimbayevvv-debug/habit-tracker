using System.Net;
using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 1–3. Установка базы данных: приложение выполняет скрипты из папки sql по порядку
/// (так же, как это делает SSMS или sqlcmd) и показывает журнал.
/// Запускать установку можно только с этого же компьютера; если база уже есть — только администратору.
/// </summary>
public class SetupModel : AppPageModel
{
    private readonly Db _db;
    private readonly ScriptRunner _scripts;
    private readonly SecurityRepository _security;

    public SetupModel(Db db, ScriptRunner scripts, SecurityRepository security)
    {
        _db = db;
        _scripts = scripts;
        _security = security;
    }

    public DatabaseStatus Status { get; private set; } = new(false, false, null, null);
    public TableResult? ServerInfo { get; private set; }
    public bool WindowsOnly { get; private set; }
    public string ServerName => _db.ServerName;
    public string DatabaseName => _db.DatabaseName;
    public string ScriptsDirectory => _scripts.ScriptsDirectory;
    public List<(string File, string Title, bool Exists)> Scripts { get; private set; } = new();

    public List<string> Log { get; private set; } = new();
    public string? LogTitle { get; private set; }

    /// <summary>Запрос пришёл с этого же компьютера.</summary>
    public bool IsLocal => HttpContext.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);

    /// <summary>Установку разрешаем: локально и либо базы ещё нет, либо вошёл администратор/владелец.</summary>
    public bool CanInstall => IsLocal && Status.ServerAvailable && (!Status.DatabaseExists || Session.HasAdminRights);

    public async Task OnGetAsync()
    {
        await LoadAsync();
        (LogTitle, Log) = TakeLog();
    }

    public async Task<IActionResult> OnPostInstallAsync(bool confirm)
    {
        await LoadAsync();
        if (!CanInstall)
        {
            Fail("Установка недоступна: нужен запуск с этого компьютера и права администратора (если база уже создана).");
            return RedirectToPage();
        }
        if (!confirm)
        {
            Fail("Подтвердите, что понимаете: таблицы будут созданы заново, текущие данные базы удалятся.");
            return RedirectToPage();
        }

        var result = await _scripts.RunAsync(ScriptRunner.InstallScripts.Select(s => s.File));

        SaveLog("Установка базы данных", result.Lines.Select(line => line.Kind switch
        {
            "file" => "▶ " + line.Text + " — " + ScriptRunner.InstallScripts.First(s => s.File == line.Text).Title,
            "ok" => "   ✔ " + line.Text,
            "error" => "ОШИБКА: " + line.Text,
            _ => "   " + line.Text
        }));

        if (result.Success) Ok("База данных установлена: все скрипты выполнены без ошибок. Теперь можно войти.");
        else Fail("Установка остановлена на ошибке — подробности в журнале ниже.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostMixedModeAsync()
    {
        await LoadAsync();
        if (!CanInstall)
        {
            Fail("Изменить режим аутентификации может администратор с этого компьютера.");
            return RedirectToPage();
        }

        await TryAsync(() => _security.EnableMixedModeAsync(),
            "Смешанный режим записан в настройки сервера (LoginMode = 2). Он начнёт действовать после перезапуска службы SQL Server.");
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        Status = await _db.GetStatusAsync(force: true);

        Scripts = ScriptRunner.InstallScripts
            .Select(s => (s.File, s.Title, System.IO.File.Exists(Path.Combine(ScriptsDirectory, s.File))))
            .ToList();

        if (!Status.ServerAvailable) return;

        try
        {
            await using var connection = await _db.OpenOwnerAsync("master");
            ServerInfo = await connection.TableAsync(
                """
                SELECT  @@SERVERNAME AS [Сервер],
                        CAST(SERVERPROPERTY('Edition') AS NVARCHAR(128)) AS [Редакция],
                        CAST(SERVERPROPERTY('ProductVersion') AS NVARCHAR(128)) AS [Версия],
                        SUSER_SNAME() AS [Служебный Login],
                        CASE WHEN IS_SRVROLEMEMBER(N'sysadmin') = 1 THEN N'да' ELSE N'нет' END AS [sysadmin],
                        CASE CAST(SERVERPROPERTY('IsIntegratedSecurityOnly') AS INT)
                             WHEN 1 THEN N'только Windows' ELSE N'смешанный (SQL Server и Windows)' END AS [Режим аутентификации];
                """);
            WindowsOnly = await _security.IsWindowsOnlyAsync();
        }
        catch (SqlException ex)
        {
            Fail(SqlErrors.Translate(ex));
        }
    }
}
