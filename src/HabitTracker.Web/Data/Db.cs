using HabitTracker.Web.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace HabitTracker.Web.Data;

/// <summary>Настройки подключения — раздел "Database" файла appsettings.json.</summary>
public sealed class DbOptions
{
    /// <summary>Имя экземпляра SQL Server, например .\SQLEXPRESS.</summary>
    public string Server { get; set; } = @".\SQLEXPRESS";

    /// <summary>Имя базы данных проекта.</summary>
    public string Database { get; set; } = "HabitTrackerApp";

    /// <summary>Необязательно: готовая строка служебного подключения (если нужна не Windows-аутентификация).</summary>
    public string? OwnerConnectionString { get; set; }

    /// <summary>Необязательно: путь к папке sql со скриптами. По умолчанию ищется рядом с проектом.</summary>
    public string? ScriptsPath { get; set; }
}

/// <summary>Состояние сервера и базы — нужно, чтобы отправить пользователя на страницу установки.</summary>
public sealed record DatabaseStatus(bool ServerAvailable, bool DatabaseExists, string? State, string? Error);

/// <summary>
/// ЛЗ 9. Подключение приложения к Microsoft SQL Server.
/// В приложении два вида подключений:
///  1) пользовательское — под SQL-логином вошедшего пользователя; права ограничивает сам SQL Server (ЛЗ 12);
///  2) служебное (владелец, Windows-аутентификация) — только для обслуживания: установка базы,
///     Backup/Restore, SQL Server Agent, управление правами.
/// </summary>
public sealed class Db
{
    private readonly DbOptions _options;
    private readonly IHttpContextAccessor _http;
    private readonly IWebHostEnvironment _env;

    private readonly object _gate = new();
    private DatabaseStatus? _status;
    private DateTime _statusAt = DateTime.MinValue;

    public Db(IOptions<DbOptions> options, IHttpContextAccessor http, IWebHostEnvironment env)
    {
        _options = options.Value;
        _http = http;
        _env = env;
    }

    public string DatabaseName => _options.Database;

    /// <summary>Имя базы в квадратных скобках — для команд, где параметр использовать нельзя (ALTER DATABASE, RESTORE).</summary>
    public string QuotedDatabaseName => Quote(_options.Database);

    public string ServerName => string.IsNullOrWhiteSpace(_options.OwnerConnectionString)
        ? _options.Server
        : new SqlConnectionStringBuilder(_options.OwnerConnectionString).DataSource;

    /// <summary>Экранирование идентификатора (аналог QUOTENAME в T-SQL).</summary>
    public static string Quote(string identifier) => "[" + identifier.Replace("]", "]]") + "]";

    /// <summary>Строка служебного подключения владельца.</summary>
    public string OwnerConnectionString(string? database = null)
    {
        var builder = string.IsNullOrWhiteSpace(_options.OwnerConnectionString)
            ? new SqlConnectionStringBuilder { DataSource = _options.Server, IntegratedSecurity = true }
            : new SqlConnectionStringBuilder(_options.OwnerConnectionString);

        builder.InitialCatalog = database ?? _options.Database;
        builder.TrustServerCertificate = true;      // локальный сервер с самоподписанным сертификатом
        builder.ConnectTimeout = 8;
        builder.ApplicationName = "HabitTracker (служебное)";
        return builder.ConnectionString;
    }

    /// <summary>Строка подключения под SQL-логином (аутентификация SQL Server).</summary>
    public string LoginConnectionString(string login, string password)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = ServerName,
            InitialCatalog = _options.Database,
            IntegratedSecurity = false,
            UserID = login,
            Password = password,
            TrustServerCertificate = true,
            ConnectTimeout = 8,
            ApplicationName = "HabitTracker (" + login + ")"
        };
        return builder.ConnectionString;
    }

    public static async Task<SqlConnection> OpenAsync(string connectionString)
    {
        var connection = new SqlConnection(connectionString);
        try
        {
            await connection.OpenAsync();
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Служебное подключение. database = "master" для операций уровня сервера.</summary>
    public Task<SqlConnection> OpenOwnerAsync(string? database = null) => OpenAsync(OwnerConnectionString(database));

    /// <summary>Подключение от имени вошедшего пользователя (данные сеанса — в UserSession).</summary>
    public Task<SqlConnection> OpenUserAsync()
    {
        var info = UserSession.Read(_http.HttpContext)
                   ?? throw new InvalidOperationException("Пользователь не вошёл в систему.");

        var connectionString = info.Mode == SessionInfo.OwnerMode
            ? OwnerConnectionString()
            : LoginConnectionString(info.Login, info.Password ?? "");

        return OpenAsync(connectionString);
    }

    /// <summary>Проверка «сервер доступен и база существует». Результат кэшируется на несколько секунд.</summary>
    public async Task<DatabaseStatus> GetStatusAsync(bool force = false)
    {
        lock (_gate)
        {
            if (!force && _status is not null && DateTime.UtcNow - _statusAt < TimeSpan.FromSeconds(5))
                return _status;
        }

        DatabaseStatus status;
        try
        {
            await using var connection = await OpenOwnerAsync("master");
            var state = await connection.ScalarAsync<string>(
                "SELECT state_desc FROM sys.databases WHERE name = @name;", ("@name", _options.Database));
            status = new DatabaseStatus(true, state is not null, state, null);
        }
        catch (SqlException ex)
        {
            status = new DatabaseStatus(false, false, null, SqlErrors.Translate(ex));
        }

        lock (_gate)
        {
            _status = status;
            _statusAt = DateTime.UtcNow;
        }
        return status;
    }

    public void ResetStatus()
    {
        lock (_gate) { _status = null; }
    }

    /// <summary>Папка sql со скриптами базы: из настройки либо поиском вверх от папки проекта.</summary>
    public string ScriptsDirectory
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_options.ScriptsPath))
                return Path.GetFullPath(_options.ScriptsPath, _env.ContentRootPath);

            var dir = new DirectoryInfo(_env.ContentRootPath);
            for (var i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "sql");
                if (File.Exists(Path.Combine(candidate, "01_database.sql")))
                    return candidate;
            }
            return Path.Combine(_env.ContentRootPath, "sql");
        }
    }
}
