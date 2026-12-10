namespace PosAccounting.Application.Dashboard;

public record DashboardStats(
    decimal TodaysSales,
    decimal MonthlySales,
    decimal TotalPurchases,
    decimal TotalRevenue,
    decimal TotalExpenses,
    decimal GrossProfit,
    decimal NetProfit,
    decimal CashInHand,
    decimal BankBalance,
    decimal AccountsReceivable,
    decimal AccountsPayable,
    decimal InventoryValue,
    DateOnly PeriodStart,
    DateOnly AsOf);

public record RecentJournal(int Id, string EntryNumber, DateOnly Date, string Description, string Source, decimal Amount);

public record LowStockItem(int ProductId, string Name, string Sku, decimal Quantity, decimal MinimumLevel);

public interface IDashboardService
{
    Task<DashboardStats> GetStatsAsync(DateOnly asOf, CancellationToken ct = default);
    Task<IReadOnlyList<RecentJournal>> GetRecentJournalsAsync(int count, CancellationToken ct = default);
    Task<IReadOnlyList<LowStockItem>> GetLowStockAsync(int count, CancellationToken ct = default);
}
