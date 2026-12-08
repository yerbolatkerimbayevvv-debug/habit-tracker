using System.Data;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Data;

/// <summary>Один шаг плана восстановления.</summary>
public sealed record RestoreStep(string Kind, string File, DateTime FinishedAt);

/// <summary>Журнал операции обслуживания: что выполнялось и что ответил сервер.</summary>
public sealed class MaintenanceLog
{
    public bool Success { get; set; } = true;
    public List<string> Lines { get; } = new();
    public void Add(string line) => Lines.Add(line);
}

/// <summary>
/// ЛЗ 13. Резервное копирование и восстановление: Full, Differential, Log Backup, Restore,
/// проверка работоспособности базы после восстановления.
/// Все операции выполняются служебным подключением владельца; история копий берётся из msdb.
/// </summary>
public sealed class BackupService
{
    private readonly Db _db;

    public BackupService(Db db) => _db = db;

    /// <summary>Создание копии процедурой dbo.usp_BackupDatabase. Имя файла возвращается OUTPUT-параметром.</summary>
    public async Task<MaintenanceLog> BackupAsync(string backupType)
    {
        var log = new MaintenanceLog();
        try
        {
            await using var connection = await _db.OpenOwnerAsync();
            connection.InfoMessage += (_, e) => log.Add(e.Message);       // «Processed N pages...» и PRINT

            await using var command = connection.Proc("dbo.usp_BackupDatabase", ("@BackupType", backupType));
            command.CommandTimeout = 300;
            var file = command.Parameters.Add("@BackupFile", SqlDbType.NVarChar, 400);
            file.Direction = ParameterDirection.Output;

            log.Add($"EXEC dbo.usp_BackupDatabase @BackupType = '{backupType}', @BackupFile = @file OUTPUT;");
            await command.ExecuteNonQueryAsync();
            log.Add($"Файл: {file.Value}");
        }
        catch (SqlException ex)
        {
            log.Success = false;
            log.Add("ОШИБКА: " + SqlErrors.Translate(ex));
        }
        return log;
    }

    /// <summary>История резервных копий базы (msdb.dbo.backupset).</summary>
    public async Task<TableResult> HistoryAsync(int top = 15)
    {
        await using var connection = await _db.OpenOwnerAsync("master");
        return await connection.TableAsync(
            """
            SELECT TOP (@Top)
                    CASE bs.type WHEN 'D' THEN N'FULL' WHEN 'I' THEN N'DIFF' WHEN 'L' THEN N'LOG' ELSE bs.type END AS [Тип],
                    bs.backup_finish_date AS [Завершена],
                    CAST(bs.backup_size / 1048576.0 AS DECIMAL(10, 2)) AS [Размер, МБ],
                    bs.user_name AS [Кем],
                    bmf.physical_device_name AS [Файл]
            FROM msdb.dbo.backupset AS bs
            JOIN msdb.dbo.backupmediafamily AS bmf ON bmf.media_set_id = bs.media_set_id
            WHERE bs.database_name = @Database
            ORDER BY bs.backup_set_id DESC;
            """,
            ("@Top", top), ("@Database", _db.DatabaseName));
    }

    public async Task<TableResult> RestoreHistoryAsync(int top = 5)
    {
        await using var connection = await _db.OpenOwnerAsync("master");
        return await connection.TableAsync(
            """
            SELECT TOP (@Top)
                    rh.restore_date AS [Восстановлено],
                    CASE rh.restore_type WHEN 'D' THEN N'FULL' WHEN 'I' THEN N'DIFF' WHEN 'L' THEN N'LOG' ELSE rh.restore_type END AS [Тип],
                    rh.user_name AS [Кем]
            FROM msdb.dbo.restorehistory AS rh
            WHERE rh.destination_database_name = @Database
            ORDER BY rh.restore_history_id DESC;
            """,
            ("@Top", top), ("@Database", _db.DatabaseName));
    }

    /// <summary>Состояние базы: доступность, модель восстановления, счётчики строк.</summary>
    public async Task<TableResult> StateAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("master");
        var state = await connection.ScalarAsync<string>(
            "SELECT state_desc FROM sys.databases WHERE name = @Database;", ("@Database", _db.DatabaseName));

        if (state != "ONLINE")
        {
            return await connection.TableAsync(
                """
                SELECT name AS [База], state_desc AS [Состояние], user_access_desc AS [Доступ],
                       recovery_model_desc AS [Модель восстановления]
                FROM sys.databases WHERE name = @Database;
                """,
                ("@Database", _db.DatabaseName));
        }

        var db = _db.QuotedDatabaseName;
        return await connection.TableAsync(
            $"""
            SELECT d.state_desc AS [Состояние], d.user_access_desc AS [Доступ],
                   d.recovery_model_desc AS [Модель восстановления],
                   (SELECT COUNT(*) FROM {db}.dbo.Members)    AS [Участников],
                   (SELECT COUNT(*) FROM {db}.dbo.Categories) AS [Категорий],
                   (SELECT COUNT(*) FROM {db}.dbo.Habits)     AS [Привычек],
                   (SELECT COUNT(*) FROM {db}.dbo.HabitLogs)  AS [Отметок],
                   (SELECT COUNT(*) FROM {db}.dbo.Goals)      AS [Целей]
            FROM sys.databases AS d
            WHERE d.name = @Database;
            """,
            ("@Database", _db.DatabaseName));
    }

    /// <summary>
    /// План восстановления по истории msdb: последняя полная копия, последняя разностная на её основе
    /// и все копии журнала, сделанные после них.
    /// </summary>
    public async Task<List<RestoreStep>> BuildRestorePlanAsync()
    {
        var plan = new List<RestoreStep>();
        await using var connection = await _db.OpenOwnerAsync("master");

        const string columns = "bs.backup_set_id, bs.backup_finish_date, bs.last_lsn, bs.checkpoint_lsn, bmf.physical_device_name";
        const string source = """
            FROM msdb.dbo.backupset AS bs
            JOIN msdb.dbo.backupmediafamily AS bmf ON bmf.media_set_id = bs.media_set_id
            WHERE bs.database_name = @Database
            """;

        static (int Id, DateTime Finished, decimal LastLsn, decimal CheckpointLsn, string File) Map(SqlDataReader r) =>
            (r.Get<int>("backup_set_id"), r.Get<DateTime>("backup_finish_date"), r.Get<decimal>("last_lsn"),
             r.Get<decimal>("checkpoint_lsn"), r.Get<string>("physical_device_name"));

        // 1. Последняя полная копия
        var fulls = await connection.QueryAsync(
            $"SELECT TOP (1) {columns} {source} AND bs.type = 'D' AND bs.is_copy_only = 0 ORDER BY bs.backup_set_id DESC;",
            Map, ("@Database", _db.DatabaseName));

        if (fulls.Count == 0) return plan;
        var full = fulls[0];
        plan.Add(new RestoreStep("FULL", full.File, full.Finished));

        var baseId = full.Id;
        var baseLsn = full.LastLsn;

        // 2. Последняя разностная копия, основанная на этой полной
        var diffs = await connection.QueryAsync(
            $"""
            SELECT TOP (1) {columns} {source}
              AND bs.type = 'I' AND bs.backup_set_id > @BaseId AND bs.database_backup_lsn = @CheckpointLsn
            ORDER BY bs.backup_set_id DESC;
            """,
            Map, ("@Database", _db.DatabaseName), ("@BaseId", baseId), ("@CheckpointLsn", full.CheckpointLsn));

        if (diffs.Count > 0)
        {
            var diff = diffs[0];
            plan.Add(new RestoreStep("DIFF", diff.File, diff.Finished));
            baseId = diff.Id;
            baseLsn = diff.LastLsn;
        }

        // 3. Копии журнала после последней полной/разностной, по порядку
        var logs = await connection.QueryAsync(
            $"""
            SELECT {columns} {source}
              AND bs.type = 'L' AND bs.backup_set_id > @BaseId AND bs.last_lsn > @BaseLsn
            ORDER BY bs.backup_set_id;
            """,
            Map, ("@Database", _db.DatabaseName), ("@BaseId", baseId), ("@BaseLsn", baseLsn));

        plan.AddRange(logs.Select(l => new RestoreStep("LOG", l.File, l.Finished)));
        return plan;
    }

    /// <summary>Проверка читаемости файла копии без восстановления.</summary>
    public async Task<MaintenanceLog> VerifyLatestAsync()
    {
        var log = new MaintenanceLog();
        try
        {
            var plan = await BuildRestorePlanAsync();
            if (plan.Count == 0)
            {
                log.Success = false;
                log.Add("Резервных копий ещё нет.");
                return log;
            }

            await using var connection = await _db.OpenOwnerAsync("master");
            connection.InfoMessage += (_, e) => log.Add(e.Message);
            foreach (var step in plan)
            {
                log.Add($"RESTORE VERIFYONLY FROM DISK = N'{step.File}' WITH CHECKSUM;");
                await using var command = connection.Text("RESTORE VERIFYONLY FROM DISK = @File WITH CHECKSUM;", ("@File", step.File));
                command.CommandTimeout = 300;
                await command.ExecuteNonQueryAsync();
            }
        }
        catch (SqlException ex)
        {
            log.Success = false;
            log.Add("ОШИБКА: " + SqlErrors.Translate(ex));
        }
        return log;
    }

    /// <summary>Моделируемый сбой: «случайное» удаление всех привычек (отметки и цели удаляются каскадно).</summary>
    public async Task<MaintenanceLog> SimulateFailureAsync()
    {
        var log = new MaintenanceLog();
        try
        {
            await using var connection = await _db.OpenOwnerAsync();
            log.Add("DELETE FROM dbo.Habits;   -- каскадно удаляет HabitLogs и Goals");
            var rows = await connection.ExecuteAsync("DELETE FROM dbo.Habits;");
            log.Add($"Удалено привычек (вместе с отметками и целями): {rows}. Данные потеряны — восстановите базу из резервной копии.");
        }
        catch (SqlException ex)
        {
            log.Success = false;
            log.Add("ОШИБКА: " + SqlErrors.Translate(ex));
        }
        return log;
    }

    /// <summary>
    /// Восстановление по плану: FULL (NORECOVERY) -> DIFF (NORECOVERY) -> LOG... -> RECOVERY.
    /// После успеха сразу делается новая полная копия: с неё начинается новая цепочка.
    /// </summary>
    public async Task<MaintenanceLog> RestoreAsync()
    {
        var log = new MaintenanceLog();
        var db = _db.QuotedDatabaseName;

        try
        {
            var plan = await BuildRestorePlanAsync();
            if (plan.Count == 0)
            {
                log.Success = false;
                log.Add("Нет ни одной полной резервной копии — восстанавливать не из чего.");
                return log;
            }

            SqlConnection.ClearAllPools();      // закрываем собственные подключения приложения к базе

            await using var connection = await _db.OpenOwnerAsync("master");
            connection.InfoMessage += (_, e) => log.Add(e.Message);

            async Task RunAsync(string sql, params (string Name, object? Value)[] args)
            {
                log.Add(sql);
                await using var command = connection.Text(sql, args);
                command.CommandTimeout = 600;
                await command.ExecuteNonQueryAsync();
            }

            // Отключаем всех от базы: RESTORE требует монопольного доступа
            await RunAsync($"ALTER DATABASE {db} SET OFFLINE WITH ROLLBACK IMMEDIATE;");

            foreach (var step in plan)
            {
                var sql = step.Kind switch
                {
                    "FULL" => $"RESTORE DATABASE {db} FROM DISK = @File WITH REPLACE, NORECOVERY, CHECKSUM;",
                    "DIFF" => $"RESTORE DATABASE {db} FROM DISK = @File WITH NORECOVERY, CHECKSUM;",
                    _ => $"RESTORE LOG {db} FROM DISK = @File WITH NORECOVERY, CHECKSUM;"
                };
                log.Add($"-- {step.Kind}: {step.File}");
                await RunAsync(sql, ("@File", step.File));
            }

            // Завершаем восстановление: откат незавершённых транзакций, база переходит в ONLINE
            await RunAsync($"RESTORE DATABASE {db} WITH RECOVERY;");

            // Проверка работоспособности после восстановления
            await RunAsync($"DBCC CHECKDB ({db}) WITH NO_INFOMSGS;");
            log.Add("DBCC CHECKDB: ошибок целостности не найдено.");
        }
        catch (SqlException ex)
        {
            log.Success = false;
            log.Add("ОШИБКА: " + SqlErrors.Translate(ex));
            await TryBringOnlineAsync(log);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            _db.ResetStatus();
        }

        if (log.Success)
        {
            log.Add("-- Новая полная копия: начало новой цепочки резервных копий");
            var backup = await BackupAsync("FULL");
            log.Lines.AddRange(backup.Lines);
        }
        return log;
    }

    /// <summary>Возвращает базу в рабочее состояние, если восстановление прервалось.</summary>
    public async Task TryBringOnlineAsync(MaintenanceLog log)
    {
        var db = _db.QuotedDatabaseName;
        try
        {
            await using var connection = await _db.OpenOwnerAsync("master");
            var state = await connection.ScalarAsync<string>(
                "SELECT state_desc FROM sys.databases WHERE name = @Database;", ("@Database", _db.DatabaseName));

            if (state == "RESTORING")
            {
                log.Add($"RESTORE DATABASE {db} WITH RECOVERY;   -- возвращаем базу в работу");
                await connection.ExecuteAsync($"RESTORE DATABASE {db} WITH RECOVERY;");
            }
            else if (state == "OFFLINE")
            {
                log.Add($"ALTER DATABASE {db} SET ONLINE;");
                await connection.ExecuteAsync($"ALTER DATABASE {db} SET ONLINE;");
            }
            else
            {
                log.Add($"Состояние базы: {state}.");
            }
        }
        catch (SqlException ex)
        {
            log.Add("Не удалось вернуть базу в работу: " + SqlErrors.Translate(ex));
        }
        finally
        {
            _db.ResetStatus();
        }
    }
}
