using HabitTracker.Web.Infrastructure;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Data;

/// <summary>
/// ЛЗ 8 и ЛЗ 12. Модель безопасности SQL Server в приложении:
/// определение ролей и прав вошедшего пользователя, просмотр Logins / Users / Roles,
/// выполнение GRANT / DENY / REVOKE и проверка прав от имени другой учётной записи.
/// </summary>
public sealed class SecurityRepository
{
    private readonly Db _db;

    public SecurityRepository(Db db) => _db = db;

    public static readonly string[] Roles = { "role_habit_viewer", "role_habit_editor", "role_habit_admin" };
    public static readonly string[] DemoUsers = { "hta_viewer", "hta_editor", "hta_admin", "hta_job" };
    public static readonly string[] Actions = { "GRANT", "DENY", "REVOKE" };
    public static readonly string[] Permissions = { "SELECT", "INSERT", "UPDATE", "DELETE", "EXECUTE" };

    /// <summary>Объекты базы, для которых строится матрица прав.</summary>
    private const string SecurableObjects = """
        (VALUES (N'dbo.Members',            N'таблица'),
                (N'dbo.Categories',         N'таблица'),
                (N'dbo.Habits',             N'таблица'),
                (N'dbo.HabitLogs',          N'таблица'),
                (N'dbo.Goals',              N'таблица'),
                (N'dbo.AuditLog',           N'таблица'),
                (N'dbo.vw_HabitOverview',   N'представление'),
                (N'dbo.usp_SearchHabits',   N'процедура'),
                (N'dbo.usp_CheckIn',        N'процедура'),
                (N'dbo.usp_MergeHabits',    N'процедура'),
                (N'dbo.usp_BackupDatabase', N'процедура'),
                (N'dbo.fn_CurrentStreak',   N'функция')) AS o (ObjectName, Kind)
        """;

    /// <summary>
    /// Матрица действующих прав. SELECT/INSERT/UPDATE/DELETE имеют смысл для таблиц и представлений,
    /// EXECUTE — для процедур и скалярных функций; для остальных сочетаний возвращается NULL («—»).
    /// </summary>
    private const string MatrixSql = $"""
        SELECT  o.ObjectName AS [Объект], o.Kind AS [Вид],
                CASE WHEN o.Kind IN (N'таблица', N'представление') THEN HAS_PERMS_BY_NAME(o.ObjectName, N'OBJECT', N'SELECT') END AS [SELECT],
                CASE WHEN o.Kind IN (N'таблица', N'представление') THEN HAS_PERMS_BY_NAME(o.ObjectName, N'OBJECT', N'INSERT') END AS [INSERT],
                CASE WHEN o.Kind IN (N'таблица', N'представление') THEN HAS_PERMS_BY_NAME(o.ObjectName, N'OBJECT', N'UPDATE') END AS [UPDATE],
                CASE WHEN o.Kind IN (N'таблица', N'представление') THEN HAS_PERMS_BY_NAME(o.ObjectName, N'OBJECT', N'DELETE') END AS [DELETE],
                CASE WHEN o.Kind IN (N'процедура', N'функция')     THEN HAS_PERMS_BY_NAME(o.ObjectName, N'OBJECT', N'EXECUTE') END AS [EXECUTE]
        FROM {SecurableObjects};
        """;

    /* ================= Сеанс пользователя ================= */

    /// <summary>
    /// Определяет, кто подключился и что ему разрешено. Спрашиваем у SQL Server, а не храним в приложении:
    /// IS_ROLEMEMBER — членство в роли, HAS_PERMS_BY_NAME — действующее право с учётом GRANT и DENY.
    /// </summary>
    public async Task<SessionInfo> LoadSessionAsync(SqlConnection connection)
    {
        const string sql = """
            SELECT  SUSER_SNAME() AS LoginName,
                    USER_NAME()   AS DbUser,
                    ISNULL(IS_ROLEMEMBER(N'role_habit_admin'),  0) AS IsAdmin,
                    ISNULL(IS_ROLEMEMBER(N'role_habit_editor'), 0) AS IsEditor,
                    ISNULL(IS_ROLEMEMBER(N'role_habit_viewer'), 0) AS IsViewer,
                    CASE WHEN USER_NAME() = N'dbo' OR IS_MEMBER(N'db_owner') = 1 OR IS_SRVROLEMEMBER(N'sysadmin') = 1
                         THEN 1 ELSE 0 END AS IsOwner,
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.Habits',          N'OBJECT', N'INSERT'),  0) AS [Habits.INSERT],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.Habits',          N'OBJECT', N'UPDATE'),  0) AS [Habits.UPDATE],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.Habits',          N'OBJECT', N'DELETE'),  0) AS [Habits.DELETE],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.HabitLogs',       N'OBJECT', N'INSERT'),  0) AS [HabitLogs.INSERT],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.HabitLogs',       N'OBJECT', N'DELETE'),  0) AS [HabitLogs.DELETE],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.Goals',           N'OBJECT', N'INSERT'),  0) AS [Goals.INSERT],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.Goals',           N'OBJECT', N'DELETE'),  0) AS [Goals.DELETE],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.Members',         N'OBJECT', N'INSERT'),  0) AS [Members.INSERT],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.Categories',      N'OBJECT', N'INSERT'),  0) AS [Categories.INSERT],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.AuditLog',        N'OBJECT', N'SELECT'),  0) AS [AuditLog.SELECT],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.usp_CheckIn',     N'OBJECT', N'EXECUTE'), 0) AS [usp_CheckIn.EXECUTE],
                    ISNULL(HAS_PERMS_BY_NAME(N'dbo.usp_MergeHabits', N'OBJECT', N'EXECUTE'), 0) AS [usp_MergeHabits.EXECUTE];
            """;

        await using var command = connection.Text(sql);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();

        var info = new SessionInfo
        {
            Login = reader.Get<string>("LoginName"),
            DbUser = reader.Get<string>("DbUser"),
            IsAdmin = reader.Get<int>("IsAdmin") == 1,
            IsEditor = reader.Get<int>("IsEditor") == 1,
            IsViewer = reader.Get<int>("IsViewer") == 1,
            IsOwner = reader.Get<int>("IsOwner") == 1
        };

        for (var i = 0; i < reader.FieldCount; i++)
        {
            var name = reader.GetName(i);
            if (name.Contains('.'))
                info.Permissions[name] = !reader.IsDBNull(i) && Convert.ToInt32(reader.GetValue(i)) == 1;
        }
        return info;
    }

    /// <summary>Матрица действующих прав текущего подключения.</summary>
    public async Task<TableResult> MyPermissionsAsync()
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.TableAsync(MatrixSql);
    }

    /// <summary>Сведения о текущем подключении.</summary>
    public async Task<TableResult> WhoAmIAsync()
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.TableAsync(
            """
            SELECT  SUSER_SNAME()    AS [Login (уровень сервера)],
                    USER_NAME()      AS [User (уровень базы)],
                    ORIGINAL_LOGIN() AS [Исходный Login],
                    DB_NAME()        AS [База],
                    (SELECT STRING_AGG(r.name, N', ')
                     FROM sys.database_principals AS r
                     WHERE r.type = 'R' AND r.is_fixed_role = 0 AND r.name <> N'public' AND IS_ROLEMEMBER(r.name) = 1) AS [Роли],
                    CASE WHEN IS_SRVROLEMEMBER(N'sysadmin') = 1 THEN N'да' ELSE N'нет' END AS [sysadmin];
            """);
    }

    /* ================= Служебные сведения (под подключением владельца) ================= */

    public async Task<bool> IsWindowsOnlyAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("master");
        return await connection.ScalarAsync<int>("SELECT CAST(SERVERPROPERTY('IsIntegratedSecurityOnly') AS INT);") == 1;
    }

    /// <summary>
    /// Включает смешанный режим аутентификации (LoginMode = 2). Параметр хранится в реестре,
    /// вступает в силу после перезапуска службы SQL Server.
    /// </summary>
    public async Task EnableMixedModeAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("master");
        await connection.ExecuteAsync(
            """
            EXEC master.dbo.xp_instance_regwrite
                 N'HKEY_LOCAL_MACHINE', N'Software\Microsoft\MSSQLServer\MSSQLServer', N'LoginMode', REG_DWORD, 2;
            """);
    }

    public async Task<TableResult> LoginsAsync()
    {
        await using var connection = await _db.OpenOwnerAsync("master");
        return await connection.TableAsync(
            """
            SELECT  sp.name AS [Login], sp.type_desc AS [Тип],
                    CASE WHEN sp.is_disabled = 1 THEN N'отключён' ELSE N'активен' END AS [Состояние],
                    sp.default_database_name AS [База по умолчанию],
                    sl.is_policy_checked AS [Политика паролей], sp.create_date AS [Создан]
            FROM sys.server_principals AS sp
            LEFT JOIN sys.sql_logins AS sl ON sl.principal_id = sp.principal_id
            WHERE sp.name LIKE N'hta[_]%' OR sp.name = SUSER_SNAME()
            ORDER BY sp.name;
            """);
    }

    public async Task<TableResult> UsersAsync()
    {
        await using var connection = await _db.OpenOwnerAsync();
        return await connection.TableAsync(
            """
            SELECT  dp.name AS [User базы], dp.type_desc AS [Тип], sp.name AS [Сопоставлен с Login],
                    dp.default_schema_name AS [Схема по умолчанию]
            FROM sys.database_principals AS dp
            LEFT JOIN sys.server_principals AS sp ON sp.sid = dp.sid
            WHERE dp.type IN ('S', 'U') AND dp.name NOT IN (N'guest', N'INFORMATION_SCHEMA', N'sys')
            ORDER BY dp.name;
            """);
    }

    public async Task<TableResult> RoleMembersAsync()
    {
        await using var connection = await _db.OpenOwnerAsync();
        return await connection.TableAsync(
            """
            SELECT  r.name AS [Роль], m.name AS [Участник роли],
                    CASE m.type WHEN 'R' THEN N'роль' ELSE N'пользователь' END AS [Кто]
            FROM sys.database_role_members AS rm
            JOIN sys.database_principals AS r ON r.principal_id = rm.role_principal_id
            JOIN sys.database_principals AS m ON m.principal_id = rm.member_principal_id
            WHERE r.name LIKE N'role[_]habit[_]%' OR m.name LIKE N'hta[_]%'
            ORDER BY r.name, m.name;
            """);
    }

    public async Task<TableResult> PermissionsAsync()
    {
        await using var connection = await _db.OpenOwnerAsync();
        return await connection.TableAsync(
            """
            SELECT  pr.name AS [Кому], pe.state_desc AS [GRANT / DENY], pe.permission_name AS [Право],
                    CASE pe.class
                         WHEN 1 THEN OBJECT_SCHEMA_NAME(pe.major_id) + N'.' + OBJECT_NAME(pe.major_id)
                         WHEN 3 THEN N'SCHEMA::' + SCHEMA_NAME(pe.major_id)
                         ELSE pe.class_desc END AS [На что]
            FROM sys.database_permissions AS pe
            JOIN sys.database_principals  AS pr ON pr.principal_id = pe.grantee_principal_id
            WHERE (pr.name LIKE N'role[_]habit[_]%' OR pr.name LIKE N'hta[_]%')
              AND pe.permission_name <> N'CONNECT'
            ORDER BY pr.name, pe.state_desc, [На что], pe.permission_name;
            """);
    }

    /// <summary>Объекты схемы dbo, на которые можно выдавать права.</summary>
    public async Task<List<string>> ObjectNamesAsync()
    {
        await using var connection = await _db.OpenOwnerAsync();
        return await connection.QueryAsync(
            """
            SELECT o.name
            FROM sys.objects AS o
            WHERE o.schema_id = SCHEMA_ID(N'dbo') AND o.type IN ('U', 'V', 'P', 'FN', 'IF', 'TF') AND o.is_ms_shipped = 0
            ORDER BY o.type_desc, o.name;
            """,
            r => r.Get<string>("name"));
    }

    /// <summary>
    /// Матрица прав от имени другого пользователя: EXECUTE AS USER переключает контекст,
    /// REVERT возвращает. Имя пользователя проверяется по списку и экранируется.
    /// </summary>
    public async Task<TableResult> PermissionsOfAsync(string userName)
    {
        if (!DemoUsers.Contains(userName))
            throw new AppException("Недопустимое имя пользователя.");

        await using var connection = await _db.OpenOwnerAsync();
        // REVERT выполняется и при ошибке: подключение нельзя возвращать в пул в чужом контексте
        var sql = $"""
            EXECUTE AS USER = N'{userName.Replace("'", "''")}';
            BEGIN TRY
            {MatrixSql}
            END TRY
            BEGIN CATCH
                REVERT;
                THROW;
            END CATCH;
            REVERT;
            """;
        return await connection.TableAsync(sql);
    }

    /// <summary>
    /// GRANT / DENY / REVOKE из приложения. Имена объектов и ролей нельзя передать параметрами,
    /// поэтому каждое значение проверяется по списку допустимых и экранируется квадратными скобками.
    /// Возвращает выполненную команду T-SQL.
    /// </summary>
    public async Task<string> ApplyPermissionAsync(string action, string permission, string objectName, string role)
    {
        if (!Actions.Contains(action)) throw new AppException("Недопустимое действие.");
        if (!Permissions.Contains(permission)) throw new AppException("Недопустимое право.");
        if (!Roles.Contains(role)) throw new AppException("Недопустимая роль.");

        var objects = await ObjectNamesAsync();
        if (!objects.Contains(objectName)) throw new AppException("Объект не найден в схеме dbo.");

        var preposition = action == "REVOKE" ? "FROM" : "TO";
        var sql = $"{action} {permission} ON OBJECT::dbo.{Db.Quote(objectName)} {preposition} {Db.Quote(role)};";

        await using var connection = await _db.OpenOwnerAsync();
        await connection.ExecuteAsync(sql);
        return sql;
    }
}
