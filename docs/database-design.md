# Проектирование базы данных «Трекер привычек»

Силлабус: **ЛЗ 2** «Разработка ER-модели и реляционной схемы для самостоятельно выбранной предметной области»,
**ЛЗ 3** «Создание таблиц, PK, FK, UNIQUE, CHECK, DEFAULT и связей», **СРС 1**.

## 1. Предметная область и требования

Приложение помогает людям вырабатывать привычки: участник заводит привычку («Пить 2 литра воды»),
каждый день отмечает выполнение и видит, сколько дней подряд держится.

Что система должна уметь:

| № | Требование | Чем обеспечено в базе |
|---|------------|-----------------------|
| 1 | Вести список участников; имя пользователя и e-mail не повторяются | `Members`, два ограничения `UNIQUE` |
| 2 | Группировать привычки по категориям с цветом | `Categories`, `CHECK` на формат цвета |
| 3 | У участника много привычек; названия привычек одного участника не повторяются | `Habits`, `FK` на `Members`, `UNIQUE (MemberId, Title)` |
| 4 | Привычка ежедневная или еженедельная с целью N раз в неделю | `CHECK` на согласованность `Frequency` и `TargetPerWeek` |
| 5 | Одна отметка на привычку в день, с количеством и заметкой | `HabitLogs`, `UNIQUE (HabitId, LogDate)`, `CHECK` на количество |
| 6 | Нельзя отмечать будущей датой, до начала привычки и для архивной привычки | триггер `trg_HabitLogs_Validate` |
| 7 | Цель «выполнить N дней» достигается автоматически | `Goals`, триггер `trg_HabitLogs_GoalAchieved` |
| 8 | Знать, кто и что менял | `AuditLog`, триггеры аудита |
| 9 | Разные права у читателя, редактора и администратора | роли базы, `GRANT` / `DENY` |
| 10 | Данные не должны теряться | полная модель восстановления, Full / Differential / Log Backup |

## 2. Концептуальная модель (сущности и связи)

- **Участник** — человек, который ведёт привычки.
- **Категория** — тематическая группа привычек.
- **Привычка** — то, что участник хочет делать регулярно.
- **Отметка** — факт выполнения привычки в конкретный день.
- **Цель** — намерение выполнить привычку заданное число дней.
- **Запись аудита** — след изменения данных.

Связи:

- Участник **1 — N** Привычка (у привычки ровно один участник).
- Категория **1 — N** Привычка (у привычки ровно одна категория).
- Привычка **1 — N** Отметка (отметка не существует без привычки).
- Привычка **1 — N** Цель (цель не существует без привычки).

## 3. Логическая модель (ER-диаграмма)

```mermaid
erDiagram
    Members ||--o{ Habits : "ведёт"
    Categories ||--o{ Habits : "группирует"
    Habits ||--o{ HabitLogs : "отмечается"
    Habits ||--o{ Goals : "имеет цели"

    Members {
        int MemberId PK
        nvarchar UserName UK
        nvarchar FullName
        nvarchar Email UK
        bit IsActive
        datetime2 CreatedAt
    }
    Categories {
        int CategoryId PK
        nvarchar Name UK
        char Color
        nvarchar Description
    }
    Habits {
        int HabitId PK
        int MemberId FK
        int CategoryId FK
        nvarchar Title
        nvarchar Description
        varchar Frequency
        tinyint TargetPerWeek
        date StartDate
        bit IsArchived
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    HabitLogs {
        bigint LogId PK
        int HabitId FK
        date LogDate
        smallint Quantity
        nvarchar Note
        datetime2 CreatedAt
    }
    Goals {
        int GoalId PK
        int HabitId FK
        int TargetDays
        date Deadline
        bit IsAchieved
        datetime2 AchievedAt
        datetime2 CreatedAt
    }
    AuditLog {
        bigint AuditId PK
        sysname TableName
        varchar ActionType
        nvarchar KeyValue
        nvarchar OldValues
        nvarchar NewValues
        sysname ChangedBy
        datetime2 ChangedAt
    }
```

`AuditLog` намеренно не связана внешними ключами: запись о привычке должна пережить удаление самой привычки.

## 4. Реляционная схема

Подчёркнут первичный ключ, курсивом — внешние ключи.

- **Members** (<u>MemberId</u>, UserName, FullName, Email, IsActive, CreatedAt)
- **Categories** (<u>CategoryId</u>, Name, Color, Description)
- **Habits** (<u>HabitId</u>, *MemberId*, *CategoryId*, Title, Description, Frequency, TargetPerWeek, StartDate, IsArchived, CreatedAt, UpdatedAt)
- **HabitLogs** (<u>LogId</u>, *HabitId*, LogDate, Quantity, Note, CreatedAt)
- **Goals** (<u>GoalId</u>, *HabitId*, TargetDays, Deadline, IsAchieved, AchievedAt, CreatedAt)
- **AuditLog** (<u>AuditId</u>, TableName, ActionType, KeyValue, OldValues, NewValues, ChangedBy, ChangedAt)

## 5. Физическая модель: ключи и ограничения

Скрипт: [`sql/02_tables.sql`](../sql/02_tables.sql).

| Таблица | Ограничение | Вид | Правило |
|---------|-------------|-----|---------|
| Members | `PK_Members` | PRIMARY KEY | `MemberId` (IDENTITY) |
| Members | `UQ_Members_UserName`, `UQ_Members_Email` | UNIQUE | имя пользователя и e-mail уникальны |
| Members | `CK_Members_UserName` | CHECK | не короче 3 символов, без пробелов |
| Members | `CK_Members_Email` | CHECK | вид `x@y.z` |
| Members | `DF_Members_IsActive`, `DF_Members_CreatedAt` | DEFAULT | `1`, текущее время |
| Categories | `PK_Categories` | PRIMARY KEY | `CategoryId` |
| Categories | `UQ_Categories_Name` | UNIQUE | название уникально |
| Categories | `CK_Categories_Color` | CHECK | формат `#RRGGBB` |
| Categories | `DF_Categories_Color` | DEFAULT | `#4F46E5` |
| Habits | `PK_Habits` | PRIMARY KEY | `HabitId` |
| Habits | `FK_Habits_Members` | FOREIGN KEY | участника с привычками удалить нельзя |
| Habits | `FK_Habits_Categories` | FOREIGN KEY | категория должна существовать |
| Habits | `UQ_Habits_Member_Title` | UNIQUE | у участника нет двух привычек с одним названием |
| Habits | `CK_Habits_Frequency` | CHECK | `daily` или `weekly` |
| Habits | `CK_Habits_Target` | CHECK | `daily` → 7 раз в неделю, `weekly` → 1–6 |
| Habits | `DF_Habits_*` | DEFAULT | частота, цель, дата начала, архив, дата создания |
| HabitLogs | `PK_HabitLogs` | PRIMARY KEY | `LogId` |
| HabitLogs | `FK_HabitLogs_Habits` | FOREIGN KEY, `ON DELETE CASCADE` | отметки удаляются вместе с привычкой |
| HabitLogs | `UQ_HabitLogs_Habit_Date` | UNIQUE | одна отметка в день |
| HabitLogs | `CK_HabitLogs_Quantity` | CHECK | от 1 до 1000 |
| Goals | `FK_Goals_Habits` | FOREIGN KEY, `ON DELETE CASCADE` | цели удаляются вместе с привычкой |
| Goals | `CK_Goals_TargetDays` | CHECK | от 1 до 3650 |
| Goals | `CK_Goals_Achieved` | CHECK | дата достижения заполнена тогда и только тогда, когда цель достигнута |
| AuditLog | `CK_AuditLog_ActionType` | CHECK | `INSERT`, `UPDATE` или `DELETE` |
| AuditLog | `DF_AuditLog_ChangedBy`, `DF_AuditLog_ChangedAt` | DEFAULT | `ORIGINAL_LOGIN()`, текущее время |

### Выбор типов данных

- Тексты — `NVARCHAR`: в данных есть кириллица и казахские буквы.
- Даты без времени — `DATE` (дата начала, дата отметки): сравнение «за этот день» без отбрасывания времени.
- Моменты времени — `DATETIME2`: точнее и компактнее, чем `DATETIME`.
- Флаги — `BIT`; небольшие числа — `TINYINT` / `SMALLINT`.
- Отметок будет больше всего, поэтому ключ `LogId` — `BIGINT`.

### Индексы

Первичные ключи и ограничения `UNIQUE` создают индексы автоматически. Дополнительно созданы индексы
под внешние ключи и частые запросы: `IX_Habits_CategoryId`, `IX_Goals_HabitId`,
`IX_HabitLogs_LogDate` (отчёты по дням), `IX_AuditLog_ChangedAt` (последние записи журнала).

## 6. Обоснование схемы (нормализация)

- **1НФ.** Все столбцы атомарны; повторяющихся групп нет — отметки вынесены в отдельную таблицу, а не хранятся списком дат в привычке.
- **2НФ.** У всех таблиц простой суррогатный первичный ключ, частичных зависимостей быть не может.
- **3НФ.** Неключевые столбцы зависят только от ключа: название и цвет категории хранятся в `Categories`,
  а не дублируются в каждой привычке; имя участника — только в `Members`.
- **Вычисляемые значения не хранятся.** Текущая серия, процент выполнения и число отметок считаются функциями
  и представлениями (`fn_CurrentStreak`, `fn_CompletionRate`, `vw_HabitOverview`), поэтому не могут разойтись с данными.
- **Осознанное отступление.** `Goals.IsAchieved` и `AchievedAt` — сохранённый факт: дата достижения должна остаться прежней,
  даже если отметки потом удалят. Согласованность двух столбцов гарантирует `CHECK`, а заполняет их триггер.

## 7. Объекты базы

| Вид | Объекты | Скрипт |
|-----|---------|--------|
| Таблицы | Members, Categories, Habits, HabitLogs, Goals, AuditLog | `sql/02_tables.sql` |
| Представления | vw_HabitOverview, vw_DailyActivity, vw_MemberLeaderboard | `sql/04_views_functions_procedures.sql` |
| Функции | fn_CurrentStreak, fn_CompletionRate (скалярные), fn_HabitCalendar (inline), fn_MemberStats (многооператорная) | там же |
| Процедуры | usp_SearchHabits, usp_CheckIn, usp_MemberReport | там же |
| Процедуры | usp_MergeHabits (транзакция) | `sql/06_transactions.sql` |
| Процедуры | usp_BackupDatabase, usp_PurgeAuditLog | `sql/07_backup_procedures.sql` |
| Триггеры | trg_Habits_Audit, trg_Habits_SetUpdatedAt, trg_HabitLogs_Validate, trg_HabitLogs_GoalAchieved, trg_HabitLogs_Audit, trg_Categories_InsteadOfDelete | `sql/05_triggers.sql` |
| Роли | role_habit_viewer, role_habit_editor, role_habit_admin | `sql/08_security.sql` |
| Задания Agent | Full backup (nightly), Log backup (hourly) | `sql/09_agent_jobs.sql` |
