namespace PosAccounting.Application.Dashboard;

public interface IDashboardService
{
    Task<DashboardStats> GetStatsAsync(DateOnly asOf, CancellationToken ct = default);
    Task<IReadOnlyList<RecentJournal>> GetRecentJournalsAsync(int count, CancellationToken ct = default);
    Task<IReadOnlyList<LowStockItem>> GetLowStockAsync(int count, CancellationToken ct = default);
    Task<DashboardCharts> GetChartsAsync(DateOnly asOf, CancellationToken ct = default);
}
