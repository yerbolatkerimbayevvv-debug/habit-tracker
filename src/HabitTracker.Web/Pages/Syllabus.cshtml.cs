using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HabitTracker.Web.Pages;

public sealed record SyllabusItem(int Week, string Lab, string Topic, string Where, string? Page, string Files, string HowToShow);

/// <summary>
/// ЛЗ 15. Карта силлабуса: для каждой лабораторной — где это в приложении,
/// в каком файле реализовано и что показать на защите.
/// </summary>
public class SyllabusModel : PageModel
{
    public static readonly IReadOnlyList<SyllabusItem> Items = new List<SyllabusItem>
    {
        new(1, "ЛЗ 1", "Установка и настройка SQL Server и SSMS. Создание базы данных и первичная конфигурация",
            "Установка БД", "/Setup", "sql/01_database.sql",
            "Кнопка «Установить базу»: в журнале видно создание базы и параметры (RECOVERY FULL, AUTO_CLOSE OFF). Тот же скрипт — в SSMS."),
        new(2, "ЛЗ 2", "Разработка ER-модели и реляционной схемы для выбранной предметной области",
            "Документ с ER-диаграммой", null, "docs/database-design.md",
            "Открыть файл на GitHub: ER-диаграмма, сущности, связи, ключи, обоснование нормализации (3НФ)."),
        new(3, "ЛЗ 3", "Создание таблиц, PK, FK, UNIQUE, CHECK, DEFAULT и связей в SQL Server",
            "Участники, Категории, Привычки", "/Members", "sql/02_tables.sql, sql/03_seed_data.sql",
            "Добавить участника с занятым e-mail (UNIQUE), e-mail без точки (CHECK), удалить участника с привычками (FK)."),
        new(4, "ЛЗ 4", "Разработка запросов SELECT, JOIN, GROUP BY, HAVING и подзапросов",
            "Отчёты и запросы", "/Reports", "Data/ReportRepository.cs, sql/demo/lab04_queries.sql",
            "Пройти по списку отчётов «ЛЗ 4»: у каждого показан текст запроса и результат; поменять параметры @Days и @MinLogs."),
        new(5, "ЛЗ 5", "Создание VIEW, Stored Procedures и User-Defined Functions для базы проекта",
            "Отчёты (блок ЛЗ 5), карточка привычки, поиск привычек", "/Reports", "sql/04_views_functions_procedures.sql",
            "Отчёты «ЛЗ 5» и «Отчёт по участнику» (процедура с двумя наборами); в карточке привычки — серия и календарь из функций."),
        new(6, "ЛЗ 6", "Реализация DML-триггеров для контроля изменений данных",
            "Аудит и триггеры, Категории", "/Audit", "sql/05_triggers.sql",
            "Изменить привычку → запись в журнале аудита; отметка будущей датой → отказ триггера; удалить занятую категорию → INSTEAD OF DELETE."),
        new(7, "ЛЗ 7", "Реализация транзакций COMMIT/ROLLBACK и обработка ошибок",
            "Транзакции", "/Transactions", "sql/06_transactions.sql, sql/demo/lab07_transactions.sql, Data/HabitRepository.cs",
            "А: объединение привычек со «сбоем» → ROLLBACK, данные не изменились. Б: массовая отметка с повтором даты → ROLLBACK в ADO.NET."),
        new(8, "ЛЗ 8", "Настройка Logins, Users, Roles, GRANT, DENY и REVOKE",
            "Безопасность", "/Security", "sql/08_security.sql, sql/demo/lab08_security_check.sql",
            "Войти как hta_admin: логины, пользователи, роли, список прав; выдать и отозвать право формой GRANT / DENY / REVOKE."),
        new(9, "ЛЗ 9", "Создание проекта приложения, подключение к SQL Server и выполнение первого запроса",
            "Сегодня (блок «Подключение»)", "/Index", "Program.cs, Data/Db.cs, appsettings.json",
            "Показать строку подключения в appsettings.json и результат первого запроса: сервер, редакция, база, логин."),
        new(10, "ЛЗ 10", "Реализация CRUD-операций приложения с базой SQL Server",
            "Привычки, Участники, Категории", "/Habits/Index", "Data/HabitRepository.cs, Data/CatalogRepository.cs",
            "Создать привычку, изменить, отметить, удалить. Показать в коде параметризованные INSERT / UPDATE / DELETE."),
        new(11, "ЛЗ 11", "Реализация интерфейса, поиска, фильтрации и вызова хранимых процедур",
            "Привычки (поиск и фильтры), форма привычки", "/Habits/Index", "Pages/Habits/*, Models/Models.cs, Data/SqlErrors.cs",
            "Поиск по слову + фильтры + сортировка (процедура usp_SearchHabits); сохранить форму с ошибками — валидация и сообщения."),
        new(12, "ЛЗ 12", "Интеграция учетных записей и ролей SQL Server с приложением. Проверка прав доступа",
            "Вход, Безопасность", "/Login", "Pages/Login.cshtml.cs, Infrastructure/AccessFilter.cs, Data/SecurityRepository.cs",
            "Войти по очереди как hta_viewer, hta_editor, hta_admin: меняются кнопки и матрица прав; у читателя «Аудит» закрыт (DENY)."),
        new(13, "ЛЗ 13", "Создание резервной копии базы проекта и восстановление после моделируемого сбоя",
            "Резервные копии", "/Backup", "Data/BackupService.cs, sql/07_backup_procedures.sql, sql/demo/lab13_backup_restore.sql",
            "Full → изменение → Differential → изменение → Log → «Смоделировать сбой» → «Восстановить» → счётчики вернулись, CHECKDB без ошибок."),
        new(14, "ЛЗ 14", "Создание Job и Schedule для автоматического резервного копирования и безопасного выполнения задач",
            "SQL Server Agent", "/Agent", "Data/AgentService.cs, sql/09_agent_jobs.sql, scripts/schedule_backup_task.cmd",
            "«Создать задания» → шаги и расписания; владелец hta_job с минимальными правами. На Express — «Выполнить шаги сейчас» и Планировщик Windows."),
        new(15, "ЛЗ 15", "Итоговая демонстрация базы данных и приложения: CRUD, безопасность, Backup/Restore и SQL Server Agent",
            "Эта страница", "/Syllabus", "README.md",
            "Пройти сценарий ниже сверху вниз — он покрывает все четыре пункта итоговой демонстрации."),
    };

    public void OnGet()
    {
    }
}
