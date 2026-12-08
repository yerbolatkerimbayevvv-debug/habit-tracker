using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Data;

public sealed record ScriptLogLine(string Kind, string Text);   // Kind: file | info | ok | error

public sealed class ScriptRunResult
{
    public bool Success { get; set; } = true;
    public List<ScriptLogLine> Lines { get; } = new();
}

/// <summary>
/// Выполняет SQL-скрипты из папки sql так же, как SSMS или sqlcmd:
/// файл делится на пакеты по строкам GO, пакеты выполняются по очереди в одном подключении
/// (поэтому команда USE действует на следующие пакеты). Сообщения PRINT попадают в журнал.
/// </summary>
public sealed class ScriptRunner
{
    /// <summary>Скрипты установки базы в порядке выполнения.</summary>
    public static readonly (string File, string Title)[] InstallScripts =
    {
        ("01_database.sql",                    "ЛЗ 1 · создание базы и первичная конфигурация"),
        ("02_tables.sql",                      "ЛЗ 2–3 · таблицы, PK, FK, UNIQUE, CHECK, DEFAULT"),
        ("03_seed_data.sql",                   "тестовые данные"),
        ("04_views_functions_procedures.sql",  "ЛЗ 5 · функции, представления, процедуры"),
        ("05_triggers.sql",                    "ЛЗ 6 · DML-триггеры"),
        ("06_transactions.sql",                "ЛЗ 7 · процедура с транзакцией"),
        ("07_backup_procedures.sql",           "ЛЗ 13 · процедуры резервного копирования"),
        ("08_security.sql",                    "ЛЗ 8, 12 · Logins, Users, Roles, GRANT / DENY / REVOKE"),
        ("09_agent_jobs.sql",                  "ЛЗ 14 · задания и расписания SQL Server Agent"),
    };

    private static readonly Regex GoSeparator =
        new(@"^\s*GO\s*;?\s*(?:--.*)?$", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Db _db;

    public ScriptRunner(Db db) => _db = db;

    public string ScriptsDirectory => _db.ScriptsDirectory;

    public async Task<ScriptRunResult> RunAsync(IEnumerable<string> fileNames)
    {
        var result = new ScriptRunResult();

        try
        {
            // Служебное подключение к master: базы проекта может ещё не быть
            await using var connection = await _db.OpenOwnerAsync("master");
            connection.InfoMessage += (_, e) => result.Lines.Add(new ScriptLogLine("info", e.Message));

            foreach (var fileName in fileNames)
            {
                var path = Path.Combine(ScriptsDirectory, fileName);
                if (!File.Exists(path))
                {
                    result.Success = false;
                    result.Lines.Add(new ScriptLogLine("error", $"Файл не найден: {path}"));
                    break;
                }

                result.Lines.Add(new ScriptLogLine("file", fileName));
                var batches = GoSeparator.Split(await File.ReadAllTextAsync(path))
                    .Where(batch => !string.IsNullOrWhiteSpace(batch))
                    .ToList();

                var number = 0;
                foreach (var batch in batches)
                {
                    number++;
                    try
                    {
                        await using var command = connection.CreateCommand();
                        command.CommandText = batch;
                        command.CommandTimeout = 180;
                        await command.ExecuteNonQueryAsync();
                    }
                    catch (SqlException ex)
                    {
                        result.Success = false;
                        result.Lines.Add(new ScriptLogLine("error",
                            $"Пакет {number} из {batches.Count}, строка {ex.LineNumber}: ошибка {ex.Number}. {ex.Message}"));
                        return result;
                    }
                }

                result.Lines.Add(new ScriptLogLine("ok", $"Выполнено пакетов: {batches.Count}"));
            }
        }
        catch (SqlException ex)
        {
            result.Success = false;
            result.Lines.Add(new ScriptLogLine("error", SqlErrors.Translate(ex)));
        }
        finally
        {
            _db.ResetStatus();
            SqlConnection.ClearAllPools();   // после USE подключение не должно вернуться в пул с другой базой
        }

        return result;
    }
}
