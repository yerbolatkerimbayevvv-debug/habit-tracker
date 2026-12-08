using Microsoft.Data.SqlClient;

namespace HabitTracker.Web.Data;

/// <summary>
/// ЛЗ 11. Обработка ошибок: перевод SqlException в понятное пользователю сообщение.
/// База данных — последняя линия защиты: даже если проверка в приложении пропустит
/// некорректные данные, их отклонят ограничения (CHECK, UNIQUE, FK), триггеры и права доступа.
/// </summary>
public static class SqlErrors
{
    /// <summary>Сообщения для именованных ограничений из sql/02_tables.sql.</summary>
    private static readonly Dictionary<string, string> Constraints = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UQ_Members_UserName"]     = "Участник с таким именем пользователя уже есть.",
        ["UQ_Members_Email"]        = "Этот e-mail уже указан у другого участника.",
        ["CK_Members_UserName"]     = "Имя пользователя: не короче 3 символов и без пробелов.",
        ["CK_Members_Email"]        = "Некорректный адрес e-mail.",
        ["UQ_Categories_Name"]      = "Категория с таким названием уже есть.",
        ["CK_Categories_Color"]     = "Цвет должен быть в формате #RRGGBB.",
        ["UQ_Habits_Member_Title"]  = "У этого участника уже есть привычка с таким названием.",
        ["CK_Habits_Title"]         = "Название привычки — не короче 2 символов.",
        ["CK_Habits_Frequency"]     = "Частота может быть только «ежедневно» или «еженедельно».",
        ["CK_Habits_Target"]        = "Ежедневная привычка — 7 раз в неделю, еженедельная — от 1 до 6.",
        ["FK_Habits_Members"]       = "Нельзя удалить участника, у которого есть привычки (либо указан несуществующий участник).",
        ["FK_Habits_Categories"]    = "Категория используется привычками (либо указана несуществующая категория).",
        ["UQ_HabitLogs_Habit_Date"] = "За этот день привычка уже отмечена.",
        ["CK_HabitLogs_Quantity"]   = "Количество должно быть от 1 до 1000.",
        ["FK_HabitLogs_Habits"]     = "Привычка не найдена.",
        ["FK_Goals_Habits"]         = "Привычка не найдена.",
        ["CK_Goals_TargetDays"]     = "Цель должна быть от 1 до 3650 дней.",
    };

    public static string Translate(SqlException ex)
    {
        var number = ex.Number;

        // Ошибки, созданные оператором THROW в процедурах и триггерах: текст уже на русском
        if (number >= 50000)
            return ex.Message;

        // Нарушение именованного ограничения: UNIQUE (2627, 2601), CHECK и FOREIGN KEY (547)
        if (number is 2627 or 2601 or 547)
        {
            foreach (var (name, message) in Constraints)
            {
                if (ex.Message.Contains(name, StringComparison.OrdinalIgnoreCase))
                    return $"{message} (ограничение {name}, ошибка {number})";
            }
        }

        return number switch
        {
            2627 or 2601 => $"Такая запись уже существует (нарушение уникальности, ошибка {number}).",
            547 => $"Операция нарушает ограничение целостности данных (ошибка 547): {ex.Message}",
            515 => "Не заполнено обязательное поле (ошибка 515).",
            2628 or 8152 => "Слишком длинное значение для одного из полей.",
            229 or 230 or 262 or 297 or 300 or 3110 or 15247 or 916 =>
                $"Недостаточно прав: SQL Server отклонил операцию для вашей учётной записи (ошибка {number}). {ex.Message}",
            18456 => "Вход не выполнен: неверный логин или пароль, либо на сервере выключен смешанный режим аутентификации (ошибка 18456).",
            18452 => "Вход не выполнен: сервер принимает только Windows-аутентификацию (ошибка 18452).",
            4060 or 4064 => $"У учётной записи нет доступа к базе данных (ошибка {number}).",
            1205 => "Операция прервана из-за взаимоблокировки. Повторите попытку.",
            3013 or 3201 or 3202 => $"Операция резервного копирования/восстановления не выполнена (ошибка {number}): {ex.Message}",
            -2 => "Превышено время ожидания ответа SQL Server.",
            -1 or 2 or 53 or 26 or 40 or 10061 or 258 =>
                "Не удалось подключиться к SQL Server. Проверьте, что служба запущена и имя экземпляра в appsettings.json указано верно. " + ex.Message,
            _ => $"Ошибка SQL Server {number}: {ex.Message}"
        };
    }

    /// <summary>Ошибка означает «нет прав» (отказ по GRANT/DENY).</summary>
    public static bool IsPermissionDenied(SqlException ex) => ex.Number is 229 or 230 or 262 or 297 or 300 or 15247;
}
