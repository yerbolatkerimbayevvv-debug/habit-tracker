using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Pages;

public sealed record AuditRow(long AuditId, DateTime ChangedAt, string ChangedBy, string TableName,
    string ActionType, string KeyValue, string? OldValues, string? NewValues);

/// <summary>
/// ЛЗ 6. Журнал аудита, который заполняют DML-триггеры.
/// Заодно демонстрация DENY (ЛЗ 8): для ролей читателя и редактора SELECT на dbo.AuditLog запрещён.
/// </summary>
public class AuditModel : AppPageModel
{
    private readonly Db _db;

    public AuditModel(Db db) => _db = db;

    [BindProperty(SupportsGet = true)] public string? TableFilter { get; set; }
    [BindProperty(SupportsGet = true)] public string? ActionFilter { get; set; }
    [BindProperty(SupportsGet = true)] public int Top { get; set; } = 50;

    public List<AuditRow> Items { get; private set; } = new();
    public TableResult? Triggers { get; private set; }
    public string? DeniedMessage { get; private set; }

    public async Task OnGetAsync()
    {
        // Проверка ввода: допустимы только известные значения фильтров
        if (TableFilter is not ("Habits" or "HabitLogs")) TableFilter = null;
        if (ActionFilter is not ("INSERT" or "UPDATE" or "DELETE")) ActionFilter = null;
        Top = Math.Clamp(Top, 10, 500);

        try
        {
            await using var connection = await _db.OpenUserAsync();

            Items = await connection.QueryAsync(
                """
                SELECT TOP (@Top) AuditId, ChangedAt, ChangedBy, TableName, ActionType, KeyValue, OldValues, NewValues
                FROM dbo.AuditLog
                WHERE (@TableName  IS NULL OR TableName  = @TableName)
                  AND (@ActionType IS NULL OR ActionType = @ActionType)
                ORDER BY AuditId DESC;
                """,
                r => new AuditRow(r.Get<long>("AuditId"), r.Get<DateTime>("ChangedAt"), r.Get<string>("ChangedBy"),
                    r.Get<string>("TableName"), r.Get<string>("ActionType"), r.Get<string>("KeyValue"),
                    r.Get<string?>("OldValues"), r.Get<string?>("NewValues")),
                ("@Top", Top), ("@TableName", TableFilter), ("@ActionType", ActionFilter));
        }
        catch (SqlException ex) when (SqlErrors.IsPermissionDenied(ex))
        {
            // Ожидаемый отказ: сработал DENY SELECT ON dbo.AuditLog
            DeniedMessage = SqlErrors.Translate(ex);
        }
        catch (SqlException ex)
        {
            Fail(SqlErrors.Translate(ex));
        }

        // Список триггеров — служебным подключением (метаданные видны не всем ролям)
        await TryAsync(async () =>
        {
            await using var owner = await _db.OpenOwnerAsync();
            Triggers = await owner.TableAsync(
                """
                SELECT  OBJECT_NAME(t.parent_id) AS [Таблица], t.name AS [Триггер],
                        CASE WHEN t.is_instead_of_trigger = 1 THEN N'INSTEAD OF' ELSE N'AFTER' END AS [Вид],
                        STUFF((SELECT N', ' + te.type_desc FROM sys.trigger_events AS te
                               WHERE te.object_id = t.object_id FOR XML PATH('')), 1, 2, N'') AS [События],
                        CASE WHEN t.is_disabled = 1 THEN N'отключён' ELSE N'включён' END AS [Состояние]
                FROM sys.triggers AS t
                WHERE t.parent_class = 1
                ORDER BY [Таблица], t.name;
                """);
        });
    }
}
