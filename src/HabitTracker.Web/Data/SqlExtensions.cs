using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Data;

/// <summary>Результат произвольного запроса: имена столбцов и строки. Выводится частичным представлением _Table.</summary>
public sealed class TableResult
{
    public List<string> Columns { get; } = new();
    public List<object?[]> Rows { get; } = new();
}

/// <summary>
/// ЛЗ 10. Небольшие помощники над ADO.NET: параметризованные запросы и обработка результатов.
/// Значения ВСЕГДА передаются параметрами (@name), а не склейкой строк, — это защита от SQL-инъекций.
/// </summary>
public static class SqlExtensions
{
    /// <summary>Команда с текстом SQL и параметрами.</summary>
    public static SqlCommand Text(this SqlConnection connection, string sql, params (string Name, object? Value)[] args)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandType = CommandType.Text;
        command.AddArgs(args);
        return command;
    }

    /// <summary>Команда вызова хранимой процедуры (ЛЗ 11).</summary>
    public static SqlCommand Proc(this SqlConnection connection, string procedureName, params (string Name, object? Value)[] args)
    {
        var command = connection.CreateCommand();
        command.CommandText = procedureName;
        command.CommandType = CommandType.StoredProcedure;
        command.AddArgs(args);
        return command;
    }

    public static void AddArgs(this SqlCommand command, params (string Name, object? Value)[] args)
    {
        foreach (var (name, value) in args)
            command.Parameters.Add(CreateParameter(name, value));
    }

    private static SqlParameter CreateParameter(string name, object? value) => value switch
    {
        null => new SqlParameter(name, DBNull.Value),
        // строки передаём как NVARCHAR фиксированного размера: один план запроса на все значения
        string s => new SqlParameter(name, SqlDbType.NVarChar, s.Length <= 4000 ? 4000 : -1) { Value = s },
        _ => new SqlParameter(name, value)
    };

    /// <summary>Запрос, возвращающий список объектов. map превращает строку результата в объект.</summary>
    public static async Task<List<T>> QueryAsync<T>(this SqlConnection connection, string sql,
        Func<SqlDataReader, T> map, params (string Name, object? Value)[] args)
    {
        await using var command = connection.Text(sql, args);
        return await command.ReadListAsync(map);
    }

    public static async Task<List<T>> ReadListAsync<T>(this SqlCommand command, Func<SqlDataReader, T> map)
    {
        var list = new List<T>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            list.Add(map(reader));
        return list;
    }

    /// <summary>INSERT / UPDATE / DELETE: возвращает число затронутых строк.</summary>
    public static async Task<int> ExecuteAsync(this SqlConnection connection, string sql, params (string Name, object? Value)[] args)
    {
        await using var command = connection.Text(sql, args);
        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>Запрос, возвращающий одно значение.</summary>
    public static async Task<T?> ScalarAsync<T>(this SqlConnection connection, string sql, params (string Name, object? Value)[] args)
    {
        await using var command = connection.Text(sql, args);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default : ConvertTo<T>(value);
    }

    /// <summary>Произвольный запрос в виде таблицы (отчёты, служебные списки).</summary>
    public static async Task<TableResult> TableAsync(this SqlConnection connection, string sql, params (string Name, object? Value)[] args)
    {
        await using var command = connection.Text(sql, args);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadTableAsync();
    }

    /// <summary>Читает текущий результирующий набор целиком.</summary>
    public static async Task<TableResult> ReadTableAsync(this SqlDataReader reader)
    {
        var table = new TableResult();
        for (var i = 0; i < reader.FieldCount; i++)
            table.Columns.Add(reader.GetName(i));

        while (await reader.ReadAsync())
        {
            var row = new object?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
                row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            table.Rows.Add(row);
        }
        return table;
    }

    /// <summary>Значение столбца по имени с учётом NULL.</summary>
    public static T Get<T>(this SqlDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? default! : ConvertTo<T>(value);
    }

    private static T ConvertTo<T>(object value)
    {
        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return value.GetType() == target
            ? (T)value
            : (T)Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
    }
}
