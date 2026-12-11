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
