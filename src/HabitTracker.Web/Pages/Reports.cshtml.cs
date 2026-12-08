using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using HabitTracker.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Web.Pages;

/// <summary>
/// ЛЗ 4–5. Отчёты: каждый показывает текст запроса T-SQL и его результат.
/// SELECT, JOIN, GROUP BY, HAVING, подзапросы, представления, функции и процедуры.
/// </summary>
public class ReportsModel : AppPageModel
{
    private readonly ReportRepository _reports;
    private readonly CatalogRepository _catalog;

    public ReportsModel(ReportRepository reports, CatalogRepository catalog)
    {
        _reports = reports;
        _catalog = catalog;
    }

    [BindProperty(SupportsGet = true)] public string? R { get; set; }
    [BindProperty(SupportsGet = true)] public int Days { get; set; } = 30;
    [BindProperty(SupportsGet = true)] public int MinLogs { get; set; } = 10;
    [BindProperty(SupportsGet = true)] public int? MemberId { get; set; }

    public IReadOnlyList<ReportDefinition> All => ReportRepository.Reports;
    public ReportDefinition? Current { get; private set; }
    public TableResult? Result { get; private set; }

    public List<Lookup> Members { get; private set; } = new();
    public TableResult? MemberSummary { get; private set; }
    public TableResult? MemberDetails { get; private set; }
    public TableResult? MemberStats { get; private set; }

    public async Task OnGetAsync()
    {
        // Проверка ввода: параметры отчёта приводятся к допустимому диапазону
        Days = Math.Clamp(Days, 1, 365);
        MinLogs = Math.Clamp(MinLogs, 1, 1000);
        Current = ReportRepository.Find(R) ?? (R == "member" ? null : All[0]);

        await TryAsync(async () =>
        {
            Members = await _catalog.MemberLookupAsync();

            if (R == "member")
            {
                if (MemberId is null)
                {
                    var members = await _catalog.MembersAsync();
                    MemberId = (members.FirstOrDefault(m => m.HabitsCount > 0) ?? members.FirstOrDefault())?.MemberId;
                }
                if (MemberId is { } memberId)
                {
                    (MemberSummary, MemberDetails) =
                        await _reports.MemberReportAsync(memberId, DateTime.Today.AddDays(1 - Days), DateTime.Today);
                    MemberStats = await _reports.MemberStatsAsync(memberId);
                }
            }
            else if (Current is not null)
            {
                Result = await _reports.RunAsync(Current, Days, MinLogs);
            }
        });
    }
}
