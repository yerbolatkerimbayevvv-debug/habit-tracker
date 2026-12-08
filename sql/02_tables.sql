/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 02. Физическая реализация: таблицы, ключи, ограничения, связи

   Силлабус: ЛЗ 2 «Разработка ER-модели и реляционной схемы»
             ЛЗ 3 «Создание таблиц, PK, FK, UNIQUE, CHECK, DEFAULT и связей»

   ВНИМАНИЕ: скрипт пересоздаёт таблицы (данные удаляются).
   ER-модель и обоснование схемы: docs/database-design.md
   ===================================================================== */
USE HabitTrackerApp;
GO

/* Удаляем в порядке, обратном зависимостям по внешним ключам */
DROP TABLE IF EXISTS dbo.AuditLog;
DROP TABLE IF EXISTS dbo.Goals;
DROP TABLE IF EXISTS dbo.HabitLogs;
DROP TABLE IF EXISTS dbo.Habits;
DROP TABLE IF EXISTS dbo.Categories;
DROP TABLE IF EXISTS dbo.Members;
GO

/* ---------- Участники (люди, которые ведут привычки) ---------- */
CREATE TABLE dbo.Members
(
    MemberId   INT IDENTITY(1,1) NOT NULL,
    UserName   NVARCHAR(50)      NOT NULL,
    FullName   NVARCHAR(100)     NOT NULL,
    Email      NVARCHAR(256)     NOT NULL,
    IsActive   BIT               NOT NULL CONSTRAINT DF_Members_IsActive  DEFAULT (1),
    CreatedAt  DATETIME2(0)      NOT NULL CONSTRAINT DF_Members_CreatedAt DEFAULT (SYSDATETIME()),

    CONSTRAINT PK_Members          PRIMARY KEY CLUSTERED (MemberId),
    CONSTRAINT UQ_Members_UserName UNIQUE (UserName),
    CONSTRAINT UQ_Members_Email    UNIQUE (Email),
    CONSTRAINT CK_Members_UserName CHECK (LEN(UserName) >= 3 AND UserName NOT LIKE N'% %'),
    CONSTRAINT CK_Members_Email    CHECK (Email LIKE N'_%@_%._%')
);
GO

/* ---------- Категории привычек ---------- */
CREATE TABLE dbo.Categories
(
    CategoryId   INT IDENTITY(1,1) NOT NULL,
    Name         NVARCHAR(60)      NOT NULL,
    Color        CHAR(7)           NOT NULL CONSTRAINT DF_Categories_Color DEFAULT ('#4F46E5'),
    Description  NVARCHAR(200)     NULL,

    CONSTRAINT PK_Categories       PRIMARY KEY CLUSTERED (CategoryId),
    CONSTRAINT UQ_Categories_Name  UNIQUE (Name),
    CONSTRAINT CK_Categories_Color CHECK (Color LIKE '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]')
);
GO

/* ---------- Привычки ---------- */
CREATE TABLE dbo.Habits
(
    HabitId        INT IDENTITY(1,1) NOT NULL,
    MemberId       INT               NOT NULL,
    CategoryId     INT               NOT NULL,
    Title          NVARCHAR(100)     NOT NULL,
    Description    NVARCHAR(500)     NULL,
    Frequency      VARCHAR(10)       NOT NULL CONSTRAINT DF_Habits_Frequency     DEFAULT ('daily'),
    TargetPerWeek  TINYINT           NOT NULL CONSTRAINT DF_Habits_TargetPerWeek DEFAULT (7),
    StartDate      DATE              NOT NULL CONSTRAINT DF_Habits_StartDate     DEFAULT (CAST(SYSDATETIME() AS DATE)),
    IsArchived     BIT               NOT NULL CONSTRAINT DF_Habits_IsArchived    DEFAULT (0),
    CreatedAt      DATETIME2(0)      NOT NULL CONSTRAINT DF_Habits_CreatedAt     DEFAULT (SYSDATETIME()),
    UpdatedAt      DATETIME2(0)      NULL,

    CONSTRAINT PK_Habits              PRIMARY KEY CLUSTERED (HabitId),
    -- связь «участник 1 — N привычек»; участника с привычками удалить нельзя
    CONSTRAINT FK_Habits_Members      FOREIGN KEY (MemberId)   REFERENCES dbo.Members (MemberId),
    -- связь «категория 1 — N привычек»
    CONSTRAINT FK_Habits_Categories   FOREIGN KEY (CategoryId) REFERENCES dbo.Categories (CategoryId),
    -- у одного участника не может быть двух привычек с одинаковым названием
    CONSTRAINT UQ_Habits_Member_Title UNIQUE (MemberId, Title),
    CONSTRAINT CK_Habits_Title        CHECK (LEN(LTRIM(RTRIM(Title))) >= 2),
    CONSTRAINT CK_Habits_Frequency    CHECK (Frequency IN ('daily', 'weekly')),
    -- согласованность двух столбцов: ежедневная = 7 раз в неделю, еженедельная = 1..6
    CONSTRAINT CK_Habits_Target       CHECK ((Frequency = 'daily'  AND TargetPerWeek = 7)
                                          OR (Frequency = 'weekly' AND TargetPerWeek BETWEEN 1 AND 6))
);
GO

/* ---------- Отметки выполнения ---------- */
CREATE TABLE dbo.HabitLogs
(
    LogId      BIGINT IDENTITY(1,1) NOT NULL,
    HabitId    INT                  NOT NULL,
    LogDate    DATE                 NOT NULL CONSTRAINT DF_HabitLogs_LogDate   DEFAULT (CAST(SYSDATETIME() AS DATE)),
    Quantity   SMALLINT             NOT NULL CONSTRAINT DF_HabitLogs_Quantity  DEFAULT (1),
    Note       NVARCHAR(300)        NULL,
    CreatedAt  DATETIME2(0)         NOT NULL CONSTRAINT DF_HabitLogs_CreatedAt DEFAULT (SYSDATETIME()),

    CONSTRAINT PK_HabitLogs            PRIMARY KEY CLUSTERED (LogId),
    -- отметки принадлежат привычке и удаляются вместе с ней
    CONSTRAINT FK_HabitLogs_Habits     FOREIGN KEY (HabitId) REFERENCES dbo.Habits (HabitId) ON DELETE CASCADE,
    -- одна отметка на привычку в день
    CONSTRAINT UQ_HabitLogs_Habit_Date UNIQUE (HabitId, LogDate),
    CONSTRAINT CK_HabitLogs_Quantity   CHECK (Quantity BETWEEN 1 AND 1000)
);
GO

/* ---------- Цели по привычкам ---------- */
CREATE TABLE dbo.Goals
(
    GoalId      INT IDENTITY(1,1) NOT NULL,
    HabitId     INT               NOT NULL,
    TargetDays  INT               NOT NULL,
    Deadline    DATE              NULL,
    IsAchieved  BIT               NOT NULL CONSTRAINT DF_Goals_IsAchieved DEFAULT (0),
    AchievedAt  DATETIME2(0)      NULL,
    CreatedAt   DATETIME2(0)      NOT NULL CONSTRAINT DF_Goals_CreatedAt  DEFAULT (SYSDATETIME()),

    CONSTRAINT PK_Goals            PRIMARY KEY CLUSTERED (GoalId),
    CONSTRAINT FK_Goals_Habits     FOREIGN KEY (HabitId) REFERENCES dbo.Habits (HabitId) ON DELETE CASCADE,
    CONSTRAINT CK_Goals_TargetDays CHECK (TargetDays BETWEEN 1 AND 3650),
    -- дата достижения заполнена тогда и только тогда, когда цель достигнута
    CONSTRAINT CK_Goals_Achieved   CHECK ((IsAchieved = 0 AND AchievedAt IS NULL)
                                       OR (IsAchieved = 1 AND AchievedAt IS NOT NULL))
);
GO

/* ---------- Журнал аудита (заполняется триггерами, ЛЗ 6) ---------- */
CREATE TABLE dbo.AuditLog
(
    AuditId     BIGINT IDENTITY(1,1) NOT NULL,
    TableName   SYSNAME              NOT NULL,
    ActionType  VARCHAR(6)           NOT NULL,
    KeyValue    NVARCHAR(50)         NOT NULL,
    OldValues   NVARCHAR(MAX)        NULL,
    NewValues   NVARCHAR(MAX)        NULL,
    ChangedBy   SYSNAME              NOT NULL CONSTRAINT DF_AuditLog_ChangedBy DEFAULT (ORIGINAL_LOGIN()),
    ChangedAt   DATETIME2(3)         NOT NULL CONSTRAINT DF_AuditLog_ChangedAt DEFAULT (SYSDATETIME()),

    CONSTRAINT PK_AuditLog            PRIMARY KEY CLUSTERED (AuditId),
    CONSTRAINT CK_AuditLog_ActionType CHECK (ActionType IN ('INSERT', 'UPDATE', 'DELETE'))
);
GO

/* ---------- Индексы под внешние ключи и частые запросы ---------- */
CREATE NONCLUSTERED INDEX IX_Habits_CategoryId   ON dbo.Habits (CategoryId);
CREATE NONCLUSTERED INDEX IX_HabitLogs_LogDate   ON dbo.HabitLogs (LogDate) INCLUDE (HabitId, Quantity);
CREATE NONCLUSTERED INDEX IX_Goals_HabitId       ON dbo.Goals (HabitId);
CREATE NONCLUSTERED INDEX IX_AuditLog_ChangedAt  ON dbo.AuditLog (ChangedAt DESC);
GO

/* Проверка: ключи и ограничения, созданные скриптом */
SELECT  OBJECT_NAME(o.parent_object_id) AS [Таблица],
        o.name                          AS [Ограничение],
        o.type_desc                     AS [Тип]
FROM sys.objects AS o
WHERE o.type IN ('PK', 'F', 'UQ', 'C', 'D')
  AND OBJECT_SCHEMA_NAME(o.parent_object_id) = N'dbo'
ORDER BY [Таблица], o.type_desc, o.name;
GO
