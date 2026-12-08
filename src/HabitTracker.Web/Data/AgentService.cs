using HabitTracker.Web.Infrastructure;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Data;

/// <summary>Сведения о сервере, важные для автоматизации.</summary>
public sealed record AgentInfo(string Edition, bool IsExpress, string? AgentStatus, bool AgentRunning);

/// <summary>
/// ЛЗ 14. SQL Server Agent: задания (Jobs), шаги, расписания (Schedules), история запусков.
/// Данные читаются из системной базы msdb служебным подключением.
/// В редакции Express службы Agent нет — страница показывает это и предлагает замену.
/// </summary>
public sealed class AgentService
{
    public const string JobNamePattern = "HabitTrackerApp%";

    private readonly Db _db;
    private readonly ScriptRunner _scripts;

    public AgentService(Db db, ScriptRunner scripts)
    {
        _db = db;
        _scripts = scripts;
    }

    public async Task<AgentInfo> InfoAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("master");

        var edition = await connection.ScalarAsync<string>("SELECT CAST(SERVERPROPERTY('Edition') AS NVARCHAR(128));") ?? "";
        var isExpress = await connection.ScalarAsync<int>("SELECT CAST(SERVERPROPERTY('EngineEdition') AS INT);") == 4;

        string? status = null;
        try
        {
            status = await connection.ScalarAsync<string>(
                "SELECT TOP (1) status_desc FROM sys.dm_server_services WHERE servicename LIKE N'SQL Server Agent%';");
        }
        catch (SqlException)
        {
            // нет права VIEW SERVER STATE — статус службы неизвестен
        }

        return new AgentInfo(edition, isExpress, status, string.Equals(status, "Running", StringComparison.OrdinalIgnoreCase));
    }

    public async Task<TableResult> JobsAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("msdb");
        return await connection.TableAsync(
            """
            SELECT  j.name AS [Задание],
                    CASE WHEN j.enabled = 1 THEN N'включено' ELSE N'выключено' END AS [Состояние],
                    SUSER_SNAME(j.owner_sid) AS [Владелец],
                    j.description AS [Описание],
                    j.date_created AS [Создано]
            FROM dbo.sysjobs AS j
            WHERE j.name LIKE @Pattern
            ORDER BY j.name;
            """,
            ("@Pattern", JobNamePattern));
    }

    public async Task<List<string>> JobNamesAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("msdb");
        return await connection.QueryAsync(
            "SELECT name FROM dbo.sysjobs WHERE name LIKE @Pattern ORDER BY name;",
            r => r.Get<string>("name"), ("@Pattern", JobNamePattern));
    }

    public async Task<TableResult> StepsAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("msdb");
        return await connection.TableAsync(
            """
            SELECT  j.name AS [Задание], s.step_id AS [Шаг], s.step_name AS [Название шага],
                    s.subsystem AS [Подсистема], s.database_name AS [База], s.command AS [Команда],
                    CASE s.on_success_action WHEN 1 THEN N'завершить успешно' WHEN 3 THEN N'следующий шаг' ELSE N'другое' END AS [При успехе],
                    CASE s.on_fail_action    WHEN 2 THEN N'завершить с ошибкой' WHEN 3 THEN N'следующий шаг' ELSE N'другое' END AS [При ошибке]
            FROM dbo.sysjobs AS j
            JOIN dbo.sysjobsteps AS s ON s.job_id = j.job_id
            WHERE j.name LIKE @Pattern
            ORDER BY j.name, s.step_id;
            """,
            ("@Pattern", JobNamePattern));
    }

    public async Task<TableResult> SchedulesAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("msdb");
        return await connection.TableAsync(
            """
            SELECT  j.name AS [Задание], sc.name AS [Расписание],
                    CASE WHEN sc.enabled = 1 THEN N'включено' ELSE N'выключено' END AS [Состояние],
                    CASE sc.freq_type WHEN 1 THEN N'один раз' WHEN 4 THEN N'ежедневно' WHEN 8 THEN N'еженедельно'
                                      WHEN 16 THEN N'ежемесячно' ELSE N'другое' END AS [Периодичность],
                    CASE sc.freq_subday_type
                         WHEN 1 THEN N'один раз в день'
                         WHEN 4 THEN N'каждые ' + CAST(sc.freq_subday_interval AS NVARCHAR(10)) + N' мин'
                         WHEN 8 THEN N'каждые ' + CAST(sc.freq_subday_interval AS NVARCHAR(10)) + N' ч'
                         ELSE N'—' END AS [В течение дня],
                    STUFF(STUFF(RIGHT(N'000000' + CAST(sc.active_start_time AS NVARCHAR(6)), 6), 5, 0, N':'), 3, 0, N':') AS [Время начала]
            FROM dbo.sysjobs AS j
            JOIN dbo.sysjobschedules AS js ON js.job_id = j.job_id
            JOIN dbo.sysschedules    AS sc ON sc.schedule_id = js.schedule_id
            WHERE j.name LIKE @Pattern
            ORDER BY j.name, sc.name;
            """,
            ("@Pattern", JobNamePattern));
    }

    public async Task<TableResult> HistoryAsync(int top = 15)
    {
        await using var connection = await _db.OpenOwnerAsync("msdb");
        return await connection.TableAsync(
            """
            SELECT TOP (@Top)
                    j.name AS [Задание], h.step_id AS [Шаг], h.step_name AS [Название шага],
                    CONVERT(DATETIME,
                            STUFF(STUFF(CAST(h.run_date AS CHAR(8)), 5, 0, '-'), 8, 0, '-') + ' ' +
                            STUFF(STUFF(RIGHT('000000' + CAST(h.run_time AS VARCHAR(6)), 6), 5, 0, ':'), 3, 0, ':'),
                            120) AS [Запуск],
                    CASE h.run_status WHEN 0 THEN N'ошибка' WHEN 1 THEN N'успешно' WHEN 2 THEN N'повтор'
                                      WHEN 3 THEN N'отменено' ELSE N'выполняется' END AS [Результат],
                    h.message AS [Сообщение]
            FROM dbo.sysjobhistory AS h
            JOIN dbo.sysjobs AS j ON j.job_id = h.job_id
            WHERE j.name LIKE @Pattern
            ORDER BY h.instance_id DESC;
            """,
            ("@Top", top), ("@Pattern", JobNamePattern));
    }

    /// <summary>Создаёт (пересоздаёт) задания скриптом sql/09_agent_jobs.sql.</summary>
    public Task<ScriptRunResult> CreateJobsAsync() => _scripts.RunAsync(new[] { "09_agent_jobs.sql" });

    /// <summary>Немедленный запуск задания: msdb.dbo.sp_start_job. Работает, только если служба Agent запущена.</summary>
    public async Task StartJobAsync(string jobName)
    {
        var names = await JobNamesAsync();
        if (!names.Contains(jobName))
            throw new AppException("Задание не найдено.");

        await using var connection = await _db.OpenOwnerAsync("msdb");
        await using var command = connection.Proc("dbo.sp_start_job", ("@job_name", jobName));
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Замена для Express: шаги задания выполняются сразу, от имени владельца задания (hta_job) —
    /// так же, как это сделал бы Agent. Показывает, что учётной записи с минимальными правами достаточно.
    /// </summary>
    public async Task<MaintenanceLog> RunStepsNowAsync()
    {
        var log = new MaintenanceLog();
        try
        {
            await using var connection = await _db.OpenOwnerAsync();
            connection.InfoMessage += (_, e) => log.Add(e.Message);

            const string sql = """
                EXECUTE AS LOGIN = N'hta_job';       -- контекст владельца задания: только db_backupoperator
                BEGIN TRY
                    EXEC dbo.usp_BackupDatabase @BackupType = 'FULL';
                    EXEC dbo.usp_PurgeAuditLog  @KeepDays = 90;
                END TRY
                BEGIN CATCH
                    REVERT;
                    THROW;
                END CATCH;
                REVERT;
                """;

            log.Add(sql);
            await using var command = connection.Text(sql);
            command.CommandTimeout = 300;
            await command.ExecuteNonQueryAsync();
        }
        catch (SqlException ex)
        {
            log.Success = false;
            log.Add("ОШИБКА: " + SqlErrors.Translate(ex));
        }
        return log;
    }
}
