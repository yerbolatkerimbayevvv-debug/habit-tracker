using System.Text.Json;
using System.Text.Json.Serialization;

namespace HabitTracker.Web.Infrastructure;

/// <summary>Названия прав, которые приложение проверяет перед показом кнопок и форм.</summary>
public static class Perm
{
    public const string HabitsInsert = "Habits.INSERT";
    public const string HabitsUpdate = "Habits.UPDATE";
    public const string HabitsDelete = "Habits.DELETE";
    public const string LogsInsert = "HabitLogs.INSERT";
    public const string LogsDelete = "HabitLogs.DELETE";
    public const string GoalsInsert = "Goals.INSERT";
    public const string GoalsDelete = "Goals.DELETE";
    public const string MembersWrite = "Members.INSERT";
    public const string CategoriesWrite = "Categories.INSERT";
    public const string AuditRead = "AuditLog.SELECT";
    public const string CheckIn = "usp_CheckIn.EXECUTE";
    public const string Merge = "usp_MergeHabits.EXECUTE";
}

/// <summary>
/// Данные сеанса вошедшего пользователя (ЛЗ 12).
/// Роли и права НЕ хранятся в приложении: при входе они запрашиваются у SQL Server
/// (IS_ROLEMEMBER, HAS_PERMS_BY_NAME) — см. SecurityRepository.LoadSessionAsync.
/// </summary>
public sealed class SessionInfo
{
    public const string SqlMode = "sql";        // вход под SQL-логином
    public const string OwnerMode = "owner";    // служебное подключение владельца (Windows-аутентификация)

    public string Mode { get; set; } = SqlMode;
    public string Login { get; set; } = "";
    public string? Password { get; set; }       // живёт только в памяти сервера, в cookie не попадает
    public string DbUser { get; set; } = "";
    public bool IsAdmin { get; set; }
    public bool IsEditor { get; set; }
    public bool IsViewer { get; set; }
    public bool IsOwner { get; set; }           // db_owner или sysadmin
    public Dictionary<string, bool> Permissions { get; set; } = new();

    [JsonIgnore]
    public string RoleTitle => IsOwner ? "владелец базы"
        : IsAdmin ? "администратор"
        : IsEditor ? "редактор"
        : IsViewer ? "читатель"
        : "без роли";

    [JsonIgnore]
    public string RoleCss => IsOwner || IsAdmin ? "role-admin" : IsEditor ? "role-editor" : "role-viewer";
}

/// <summary>Доступ к сеансу текущего запроса.</summary>
public sealed class UserSession
{
    private const string Key = "ht.session";
    private readonly IHttpContextAccessor _http;
    private SessionInfo? _info;
    private bool _loaded;

    public UserSession(IHttpContextAccessor http) => _http = http;

    public SessionInfo? Info
    {
        get
        {
            if (!_loaded)
            {
                _info = Read(_http.HttpContext);
                _loaded = true;
            }
            return _info;
        }
    }

    public bool IsAuthenticated => Info is not null;

    /// <summary>Доступ к страницам обслуживания: роль администратора или владелец базы.</summary>
    public bool HasAdminRights => Info is { } info && (info.IsAdmin || info.IsOwner);

    /// <summary>Есть ли у пользователя право (по данным SQL Server на момент входа).</summary>
    public bool Can(string permission) =>
        Info is { } info && info.Permissions.TryGetValue(permission, out var allowed) && allowed;

    public void SignIn(SessionInfo info)
    {
        _http.HttpContext!.Session.SetString(Key, JsonSerializer.Serialize(info));
        _info = info;
        _loaded = true;
    }

    public void SignOut()
    {
        _http.HttpContext!.Session.Clear();
        _info = null;
        _loaded = true;
    }

    public static SessionInfo? Read(HttpContext? context)
    {
        var json = context?.Session.GetString(Key);
        return json is null ? null : JsonSerializer.Deserialize<SessionInfo>(json);
    }
}
