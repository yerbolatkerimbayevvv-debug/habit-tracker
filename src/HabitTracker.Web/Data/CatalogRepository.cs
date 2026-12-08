using HabitTracker.Web.Models;

namespace HabitTracker.Web.Data;

/// <summary>ЛЗ 10. Справочники «Участники» и «Категории»: CRUD параметризованными запросами.</summary>
public sealed class CatalogRepository
{
    private readonly Db _db;

    public CatalogRepository(Db db) => _db = db;

    /* ================= Участники ================= */

    /// <summary>Список участников с поиском по имени, логину и e-mail (LIKE с параметром).</summary>
    public async Task<List<MemberRow>> MembersAsync(string? search = null)
    {
        const string sql = """
            SELECT m.MemberId, m.UserName, m.FullName, m.Email, m.IsActive, m.CreatedAt,
                   (SELECT COUNT(*) FROM dbo.Habits AS h WHERE h.MemberId = m.MemberId) AS HabitsCount
            FROM dbo.Members AS m
            WHERE @Search IS NULL
               OR m.FullName LIKE N'%' + @Search + N'%'
               OR m.UserName LIKE N'%' + @Search + N'%'
               OR m.Email    LIKE N'%' + @Search + N'%'
            ORDER BY m.FullName;
            """;

        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(sql,
            r => new MemberRow(r.Get<int>("MemberId"), r.Get<string>("UserName"), r.Get<string>("FullName"),
                r.Get<string>("Email"), r.Get<bool>("IsActive"), r.Get<DateTime>("CreatedAt"), r.Get<int>("HabitsCount")),
            ("@Search", string.IsNullOrWhiteSpace(search) ? null : search.Trim()));
    }

    public async Task<int> SaveMemberAsync(MemberInput input)
    {
        await using var connection = await _db.OpenUserAsync();

        if (input.MemberId == 0)
        {
            return await connection.ScalarAsync<int>(
                """
                INSERT INTO dbo.Members (UserName, FullName, Email, IsActive)
                VALUES (@UserName, @FullName, @Email, @IsActive);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """,
                ("@UserName", input.UserName.Trim()), ("@FullName", input.FullName.Trim()),
                ("@Email", input.Email.Trim()), ("@IsActive", input.IsActive));
        }

        await connection.ExecuteAsync(
            """
            UPDATE dbo.Members
            SET UserName = @UserName, FullName = @FullName, Email = @Email, IsActive = @IsActive
            WHERE MemberId = @MemberId;
            """,
            ("@UserName", input.UserName.Trim()), ("@FullName", input.FullName.Trim()),
            ("@Email", input.Email.Trim()), ("@IsActive", input.IsActive), ("@MemberId", input.MemberId));
        return input.MemberId;
    }

    /// <summary>Удаление участника. Если у него есть привычки, сработает внешний ключ FK_Habits_Members (ошибка 547).</summary>
    public async Task<int> DeleteMemberAsync(int memberId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.ExecuteAsync("DELETE FROM dbo.Members WHERE MemberId = @MemberId;", ("@MemberId", memberId));
    }

    public async Task<List<Lookup>> MemberLookupAsync()
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(
            "SELECT MemberId, FullName FROM dbo.Members ORDER BY FullName;",
            r => new Lookup(r.Get<int>("MemberId"), r.Get<string>("FullName")));
    }

    /* ================= Категории ================= */

    public async Task<List<CategoryRow>> CategoriesAsync()
    {
        const string sql = """
            SELECT c.CategoryId, c.Name, c.Color, c.Description, COUNT(h.HabitId) AS HabitsCount
            FROM dbo.Categories AS c
            LEFT JOIN dbo.Habits AS h ON h.CategoryId = c.CategoryId
            GROUP BY c.CategoryId, c.Name, c.Color, c.Description
            ORDER BY c.Name;
            """;

        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(sql,
            r => new CategoryRow(r.Get<int>("CategoryId"), r.Get<string>("Name"), r.Get<string>("Color"),
                r.Get<string?>("Description"), r.Get<int>("HabitsCount")));
    }

    public async Task<int> SaveCategoryAsync(CategoryInput input)
    {
        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        await using var connection = await _db.OpenUserAsync();

        if (input.CategoryId == 0)
        {
            return await connection.ScalarAsync<int>(
                """
                INSERT INTO dbo.Categories (Name, Color, Description) VALUES (@Name, @Color, @Description);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """,
                ("@Name", input.Name.Trim()), ("@Color", input.Color), ("@Description", description));
        }

        await connection.ExecuteAsync(
            "UPDATE dbo.Categories SET Name = @Name, Color = @Color, Description = @Description WHERE CategoryId = @CategoryId;",
            ("@Name", input.Name.Trim()), ("@Color", input.Color), ("@Description", description),
            ("@CategoryId", input.CategoryId));
        return input.CategoryId;
    }

    /// <summary>Удаление категории. Занятую категорию не даст удалить триггер INSTEAD OF DELETE (ошибка 50020).</summary>
    public async Task<int> DeleteCategoryAsync(int categoryId)
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.ExecuteAsync("DELETE FROM dbo.Categories WHERE CategoryId = @CategoryId;", ("@CategoryId", categoryId));
    }

    public async Task<List<Lookup>> CategoryLookupAsync()
    {
        await using var connection = await _db.OpenUserAsync();
        return await connection.QueryAsync(
            "SELECT CategoryId, Name FROM dbo.Categories ORDER BY Name;",
            r => new Lookup(r.Get<int>("CategoryId"), r.Get<string>("Name")));
    }
}
