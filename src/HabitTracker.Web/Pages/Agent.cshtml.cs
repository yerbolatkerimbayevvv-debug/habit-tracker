using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 14. SQL Server Agent: задания, шаги, расписания и история запусков.
/// В редакции Express службы Agent нет — страница показывает определения заданий из msdb
/// и позволяет выполнить их шаги вручную от имени владельца задания.
/// </summary>
public class AgentModel : AppPageModel
{
    private readonly AgentService _agent;

    public AgentModel(AgentService agent) => _agent = agent;

    public AgentInfo? Info { get; private set; }
    public TableResult? Jobs { get; private set; }
    public TableResult? Steps { get; private set; }
    public TableResult? Schedules { get; private set; }
    public TableResult? History { get; private set; }
    public List<string> JobNames { get; private set; } = new();

    public List<string> Log { get; private set; } = new();
    public string? LogTitle { get; private set; }

    public async Task OnGetAsync()
    {
        await TryAsync(async () =>
        {
            Info = await _agent.InfoAsync();
            Jobs = await _agent.JobsAsync();
            JobNames = await _agent.JobNamesAsync();
            Steps = await _agent.StepsAsync();
            Schedules = await _agent.SchedulesAsync();
            History = await _agent.HistoryAsync();
        });

        (LogTitle, Log) = TakeLog();
    }

    /// <summary>Создание заданий и расписаний скриптом sql/09_agent_jobs.sql.</summary>
    public async Task<IActionResult> OnPostCreateAsync()
    {
        var result = await _agent.CreateJobsAsync();
        SaveLog("Создание заданий (sql/09_agent_jobs.sql)",
            result.Lines.Select(l => l.Kind == "error" ? "ОШИБКА: " + l.Text : l.Text));

        if (result.Success) Ok("Скрипт создания заданий выполнен.");
        else Fail("Скрипт завершился с ошибкой — подробности в журнале.");
        return RedirectToPage();
    }

    /// <summary>Запуск задания службой Agent: msdb.dbo.sp_start_job.</summary>
    public async Task<IActionResult> OnPostStartAsync(string jobName)
    {
        await TryAsync(() => _agent.StartJobAsync(jobName),
            $"Задание «{jobName}» поставлено на выполнение. Обновите страницу через несколько секунд — результат появится в истории.");
        return RedirectToPage();
    }

    /// <summary>Замена для Express: выполнить шаги задания сейчас от имени hta_job.</summary>
    public async Task<IActionResult> OnPostRunNowAsync()
    {
        var log = await _agent.RunStepsNowAsync();
        SaveLog("Шаги задания выполнены вручную от имени hta_job", log.Lines);

        if (log.Success) Ok("Шаги задания выполнены: полная копия создана, журнал аудита очищен.");
        else Fail("Шаги задания не выполнены — подробности в журнале.");
        return RedirectToPage();
    }
}
