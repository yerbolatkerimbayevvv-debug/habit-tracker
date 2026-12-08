using System.ComponentModel.DataAnnotations;

namespace HabitTracker.Web.Models;

/* ---------- Строки для чтения ---------- */

public sealed record Lookup(int Id, string Name);

public sealed class HabitRow
{
    public int HabitId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string Frequency { get; set; } = "daily";
    public int TargetPerWeek { get; set; }
    public DateTime StartDate { get; set; }
    public bool IsArchived { get; set; }
    public int MemberId { get; set; }
    public string MemberName { get; set; } = "";
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public string CategoryColor { get; set; } = "#4F46E5";
    public int TotalLogs { get; set; }
    public DateTime? LastLogDate { get; set; }
    public int CurrentStreak { get; set; }

    public string FrequencyTitle => Frequency == "daily" ? "ежедневно" : $"{TargetPerWeek} раз(а) в неделю";
}

public sealed record TodayHabit(int HabitId, string Title, string MemberName, string CategoryName,
    string CategoryColor, int CurrentStreak, bool DoneToday);

public sealed record LogRow(long LogId, DateTime LogDate, int Quantity, string? Note, DateTime CreatedAt);

public sealed record GoalRow(int GoalId, int TargetDays, DateTime? Deadline, bool IsAchieved, DateTime? AchievedAt);

public sealed record CalendarDay(DateTime Date, bool IsDone, int Quantity);

public sealed record MemberRow(int MemberId, string UserName, string FullName, string Email, bool IsActive,
    DateTime CreatedAt, int HabitsCount);

public sealed record CategoryRow(int CategoryId, string Name, string Color, string? Description, int HabitsCount);

/* ---------- Фильтр поиска привычек (ЛЗ 11) ---------- */

public sealed class HabitFilter
{
    [StringLength(100)]
    public string? Q { get; set; }
    public int? CategoryId { get; set; }
    public int? MemberId { get; set; }
    public string? Frequency { get; set; }
    public bool Archived { get; set; }
    public string Sort { get; set; } = "title";
    public int PageNo { get; set; } = 1;
    public int PageSize { get; set; } = 8;
}

/* ---------- Модели ввода с проверкой (ЛЗ 11: валидация) ---------- */

public sealed class HabitInput : IValidatableObject
{
    [Display(Name = "Название")]
    [Required(ErrorMessage = "Укажите название привычки.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Название: от 2 до 100 символов.")]
    public string Title { get; set; } = "";

    [Display(Name = "Описание")]
    [StringLength(500, ErrorMessage = "Описание: не более 500 символов.")]
    public string? Description { get; set; }

    [Display(Name = "Участник")]
    [Range(1, int.MaxValue, ErrorMessage = "Выберите участника.")]
    public int MemberId { get; set; }

    [Display(Name = "Категория")]
    [Range(1, int.MaxValue, ErrorMessage = "Выберите категорию.")]
    public int CategoryId { get; set; }

    [Display(Name = "Частота")]
    [Required(ErrorMessage = "Выберите частоту.")]
    [RegularExpression("daily|weekly", ErrorMessage = "Частота: ежедневно или еженедельно.")]
    public string Frequency { get; set; } = "daily";

    [Display(Name = "Раз в неделю")]
    [Range(1, 7, ErrorMessage = "Цель: от 1 до 7 раз в неделю.")]
    public int TargetPerWeek { get; set; } = 7;

    [Display(Name = "Дата начала")]
    [DataType(DataType.Date)]
    public DateTime StartDate { get; set; } = DateTime.Today;

    [Display(Name = "В архиве")]
    public bool IsArchived { get; set; }

    /// <summary>Проверка, зависящая от нескольких полей сразу (то же правило — CHECK CK_Habits_Target в базе).</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Frequency == "weekly" && TargetPerWeek is < 1 or > 6)
            yield return new ValidationResult("Для еженедельной привычки укажите от 1 до 6 раз в неделю.", new[] { nameof(TargetPerWeek) });

        if (StartDate < new DateTime(2000, 1, 1) || StartDate > DateTime.Today.AddYears(1))
            yield return new ValidationResult("Дата начала: не раньше 2000 года и не позже чем через год.", new[] { nameof(StartDate) });
    }
}

public sealed class MemberInput
{
    public int MemberId { get; set; }

    [Display(Name = "Имя пользователя")]
    [Required(ErrorMessage = "Укажите имя пользователя.")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Имя пользователя: от 3 до 50 символов.")]
    [RegularExpression(@"^\S+$", ErrorMessage = "Имя пользователя не должно содержать пробелов.")]
    public string UserName { get; set; } = "";

    [Display(Name = "Полное имя")]
    [Required(ErrorMessage = "Укажите полное имя.")]
    [StringLength(100, ErrorMessage = "Полное имя: не более 100 символов.")]
    public string FullName { get; set; } = "";

    [Display(Name = "E-mail")]
    [Required(ErrorMessage = "Укажите e-mail.")]
    [EmailAddress(ErrorMessage = "Некорректный e-mail.")]
    [StringLength(256, ErrorMessage = "E-mail: не более 256 символов.")]
    public string Email { get; set; } = "";

    [Display(Name = "Активен")]
    public bool IsActive { get; set; } = true;
}

public sealed class CategoryInput
{
    public int CategoryId { get; set; }

    [Display(Name = "Название")]
    [Required(ErrorMessage = "Укажите название категории.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "Название: от 2 до 60 символов.")]
    public string Name { get; set; } = "";

    [Display(Name = "Цвет")]
    [Required(ErrorMessage = "Укажите цвет.")]
    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "Цвет в формате #RRGGBB.")]
    public string Color { get; set; } = "#4F46E5";

    [Display(Name = "Описание")]
    [StringLength(200, ErrorMessage = "Описание: не более 200 символов.")]
    public string? Description { get; set; }
}

public sealed class CheckInInput
{
    [Display(Name = "Дата")]
    [DataType(DataType.Date)]
    public DateTime LogDate { get; set; } = DateTime.Today;

    [Display(Name = "Количество")]
    [Range(1, 1000, ErrorMessage = "Количество: от 1 до 1000.")]
    public int Quantity { get; set; } = 1;

    [Display(Name = "Заметка")]
    [StringLength(300, ErrorMessage = "Заметка: не более 300 символов.")]
    public string? Note { get; set; }
}

public sealed class GoalInput
{
    [Display(Name = "Цель, дней")]
    [Range(1, 3650, ErrorMessage = "Цель: от 1 до 3650 дней.")]
    public int TargetDays { get; set; } = 30;

    [Display(Name = "Срок")]
    [DataType(DataType.Date)]
    public DateTime? Deadline { get; set; }
}
