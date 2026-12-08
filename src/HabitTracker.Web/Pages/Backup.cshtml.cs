using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 13. Резервное копирование и восстановление: Full, Differential, Log Backup,
/// моделируемый сбой, Restore и проверка работоспособности базы.
/// Страница доступна администратору; операции выполняет служебное подключение владельца.
/// </summary>
public class BackupModel : AppPageModel
{
    private readonly BackupService _backup;

    public BackupModel(BackupService backup) => _backup = backup;

    public TableResult? State { get; private set; }
    public TableResult? History { get; private set; }
    public TableResult? RestoreHistory { get; private set; }
    public List<RestoreStep> Plan { get; private set; } = new();

    public List<string> Log { get; private set; } = new();
    public string? LogTitle { get; private set; }

    public async Task OnGetAsync()
    {
        await TryAsync(async () =>
        {
            State = await _backup.StateAsync();
            History = await _backup.HistoryAsync();
            RestoreHistory = await _backup.RestoreHistoryAsync();
            Plan = await _backup.BuildRestorePlanAsync();
        });

        (LogTitle, Log) = TakeLog();
    }

    public async Task<IActionResult> OnPostBackupAsync(string type)
    {
        if (type is not ("FULL" or "DIFF" or "LOG"))
        {
            Fail("Неизвестный тип резервной копии.");
            return RedirectToPage();
        }

        var title = type switch { "FULL" => "Полная копия (Full)", "DIFF" => "Разностная копия (Differential)", _ => "Копия журнала (Log)" };
        return Finish(title, await _backup.BackupAsync(type), "Резервная копия создана.");
    }

    public async Task<IActionResult> OnPostVerifyAsync() =>
        Finish("Проверка копий (RESTORE VERIFYONLY)", await _backup.VerifyLatestAsync(), "Копии читаются, контрольные суммы верны.");

    public async Task<IActionResult> OnPostFailureAsync() =>
        Finish("Моделируемый сбой", await _backup.SimulateFailureAsync(), "Сбой смоделирован: привычки и отметки удалены.");

    public async Task<IActionResult> OnPostRestoreAsync() =>
        Finish("Восстановление (Restore)", await _backup.RestoreAsync(), "База восстановлена и проверена.");

    public async Task<IActionResult> OnPostOnlineAsync()
    {
        var log = new MaintenanceLog();
        await _backup.TryBringOnlineAsync(log);
        return Finish("Возврат базы в рабочее состояние", log, "Команда выполнена.");
    }

    private IActionResult Finish(string title, MaintenanceLog log, string okMessage)
    {
        SaveLog(title, log.Lines);

        if (log.Success) Ok(okMessage);
        else Fail("Операция не выполнена — подробности в журнале ниже.");
        return RedirectToPage();
    }
}
