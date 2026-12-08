/* =====================================================================
   HabitTrackerApp — трекер привычек
   Скрипт 08. Модель безопасности: Logins, Users, Roles, GRANT / DENY / REVOKE

   Силлабус: ЛЗ 8  «Настройка Logins, Users, Roles, GRANT, DENY и REVOKE»
             ЛЗ 12 «Интеграция учетных записей и ролей SQL Server с приложением.
                    Проверка прав доступа»

   Уровни:  сервер -> LOGIN (кто может подключиться)
            база   -> USER  (с кем сопоставлен логин в базе)
            база   -> ROLE  (набор прав; права выдаются ролям, а не людям)

   Учётные записи (УЧЕБНЫЕ пароли — только для демонстрации на своём ПК;
   длина 20 символов, чтобы пройти политику паролей Windows при CHECK_POLICY = ON):
     hta_admin   Habit#Tracker-2026-A   роль role_habit_admin   — полный доступ к данным
     hta_editor  Habit#Tracker-2026-E   роль role_habit_editor  — ведёт привычки и отметки
     hta_viewer  Habit#Tracker-2026-V   роль role_habit_viewer  — только чтение
     hta_job     Habit#Tracker-2026-J   владелец заданий SQL Server Agent (ЛЗ 14)

   Для входа под SQL-логинами на сервере должен быть включён смешанный
   режим аутентификации (SQL Server and Windows Authentication mode).
   ===================================================================== */
USE master;
GO

/* ---------- 1. LOGINS: учётные записи уровня сервера ---------- */
IF SUSER_ID(N'hta_admin') IS NULL
    CREATE LOGIN hta_admin  WITH PASSWORD = N'Habit#Tracker-2026-A',  DEFAULT_DATABASE = HabitTrackerApp, CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
IF SUSER_ID(N'hta_editor') IS NULL
    CREATE LOGIN hta_editor WITH PASSWORD = N'Habit#Tracker-2026-E', DEFAULT_DATABASE = HabitTrackerApp, CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
IF SUSER_ID(N'hta_viewer') IS NULL
    CREATE LOGIN hta_viewer WITH PASSWORD = N'Habit#Tracker-2026-V', DEFAULT_DATABASE = HabitTrackerApp, CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
IF SUSER_ID(N'hta_job') IS NULL
    CREATE LOGIN hta_job    WITH PASSWORD = N'Habit#Tracker-2026-J',   DEFAULT_DATABASE = HabitTrackerApp, CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
GO

USE HabitTrackerApp;
GO

/* ---------- 2. USERS: пользователи базы, сопоставленные логинам ---------- */
IF DATABASE_PRINCIPAL_ID(N'hta_admin')  IS NULL CREATE USER hta_admin  FOR LOGIN hta_admin  ELSE ALTER USER hta_admin  WITH LOGIN = hta_admin;
IF DATABASE_PRINCIPAL_ID(N'hta_editor') IS NULL CREATE USER hta_editor FOR LOGIN hta_editor ELSE ALTER USER hta_editor WITH LOGIN = hta_editor;
IF DATABASE_PRINCIPAL_ID(N'hta_viewer') IS NULL CREATE USER hta_viewer FOR LOGIN hta_viewer ELSE ALTER USER hta_viewer WITH LOGIN = hta_viewer;
IF DATABASE_PRINCIPAL_ID(N'hta_job')    IS NULL CREATE USER hta_job    FOR LOGIN hta_job    ELSE ALTER USER hta_job    WITH LOGIN = hta_job;
GO

/* ---------- 3. ROLES: роли базы данных ---------- */
IF DATABASE_PRINCIPAL_ID(N'role_habit_viewer') IS NULL CREATE ROLE role_habit_viewer AUTHORIZATION dbo;
IF DATABASE_PRINCIPAL_ID(N'role_habit_editor') IS NULL CREATE ROLE role_habit_editor AUTHORIZATION dbo;
IF DATABASE_PRINCIPAL_ID(N'role_habit_admin')  IS NULL CREATE ROLE role_habit_admin  AUTHORIZATION dbo;
GO

/* Членство. Редактор включён в роль читателя: наследует её права на чтение. */
ALTER ROLE role_habit_viewer ADD MEMBER hta_viewer;
ALTER ROLE role_habit_viewer ADD MEMBER role_habit_editor;
ALTER ROLE role_habit_editor ADD MEMBER hta_editor;
ALTER ROLE role_habit_admin  ADD MEMBER hta_admin;
ALTER ROLE db_backupoperator ADD MEMBER hta_job;      -- встроенная роль: только BACKUP
GO

/* ---------- 4. GRANT: принцип минимальных привилегий ---------- */

/* Читатель: только чтение данных и отчётов */
GRANT SELECT  ON dbo.Members              TO role_habit_viewer;
GRANT SELECT  ON dbo.Categories           TO role_habit_viewer;
GRANT SELECT  ON dbo.Habits               TO role_habit_viewer;
GRANT SELECT  ON dbo.HabitLogs            TO role_habit_viewer;
GRANT SELECT  ON dbo.Goals                TO role_habit_viewer;
GRANT SELECT  ON dbo.vw_HabitOverview     TO role_habit_viewer;
GRANT SELECT  ON dbo.vw_DailyActivity     TO role_habit_viewer;
GRANT SELECT  ON dbo.vw_MemberLeaderboard TO role_habit_viewer;
GRANT SELECT  ON dbo.fn_HabitCalendar     TO role_habit_viewer;   -- табличные функции: SELECT
GRANT SELECT  ON dbo.fn_MemberStats       TO role_habit_viewer;
GRANT EXECUTE ON dbo.fn_CurrentStreak     TO role_habit_viewer;   -- скалярные функции: EXECUTE
GRANT EXECUTE ON dbo.fn_CompletionRate    TO role_habit_viewer;
GRANT EXECUTE ON dbo.usp_SearchHabits     TO role_habit_viewer;
GRANT EXECUTE ON dbo.usp_MemberReport     TO role_habit_viewer;

/* Редактор: дополнительно ведёт привычки, отметки и цели */
GRANT INSERT, UPDATE         ON dbo.Habits      TO role_habit_editor;
GRANT INSERT, UPDATE, DELETE ON dbo.HabitLogs   TO role_habit_editor;
GRANT INSERT, UPDATE, DELETE ON dbo.Goals       TO role_habit_editor;
GRANT EXECUTE                ON dbo.usp_CheckIn TO role_habit_editor;

/* Администратор данных: все операции с объектами схемы dbo */
GRANT SELECT, INSERT, UPDATE, DELETE, EXECUTE ON SCHEMA::dbo TO role_habit_admin;

/* Учётная запись заданий: только две процедуры сопровождения */
GRANT EXECUTE ON dbo.usp_BackupDatabase TO hta_job;
GRANT EXECUTE ON dbo.usp_PurgeAuditLog  TO hta_job;
GO

/* ---------- 5. DENY: явный запрет сильнее любого GRANT ---------- */
DENY SELECT ON dbo.AuditLog TO role_habit_viewer;   -- журнал аудита закрыт (наследует и редактор)
DENY DELETE ON dbo.Habits   TO role_habit_editor;   -- редактор не удаляет привычки, только архивирует
GO

/* ---------- 6. REVOKE: отзыв ранее выданного права ---------- */
GRANT  DELETE ON dbo.Categories TO   role_habit_editor;   -- право выдано по ошибке...
REVOKE DELETE ON dbo.Categories FROM role_habit_editor;   -- ...и отозвано (ни GRANT, ни DENY не остаётся)
GO

/* ---------- Проверка: кто что может ---------- */
SELECT  pr.name                 AS [Кому],
        pe.state_desc           AS [Состояние],
        pe.permission_name      AS [Право],
        CASE pe.class
             WHEN 1 THEN OBJECT_SCHEMA_NAME(pe.major_id) + N'.' + OBJECT_NAME(pe.major_id)
             WHEN 3 THEN N'SCHEMA::' + SCHEMA_NAME(pe.major_id)
             ELSE pe.class_desc END AS [Объект]
FROM sys.database_permissions AS pe
JOIN sys.database_principals  AS pr ON pr.principal_id = pe.grantee_principal_id
WHERE pr.name LIKE N'role[_]habit[_]%' OR pr.name = N'hta_job'
ORDER BY pr.name, pe.state_desc, [Объект], pe.permission_name;

SELECT  r.name AS [Роль], m.name AS [Участник роли], m.type_desc AS [Тип]
FROM sys.database_role_members AS rm
JOIN sys.database_principals   AS r ON r.principal_id = rm.role_principal_id
JOIN sys.database_principals   AS m ON m.principal_id = rm.member_principal_id
WHERE r.name LIKE N'role[_]habit[_]%' OR m.name LIKE N'hta[_]%'
ORDER BY r.name, m.name;
GO

IF CAST(SERVERPROPERTY('IsIntegratedSecurityOnly') AS INT) = 1
    PRINT N'ВНИМАНИЕ: на сервере включена только Windows-аутентификация. Чтобы входить под hta_admin / hta_editor / hta_viewer, включите смешанный режим (SSMS: Свойства сервера -> Безопасность) и перезапустите службу SQL Server.';
ELSE
    PRINT N'Смешанный режим аутентификации включён: SQL-логины могут подключаться.';
GO
