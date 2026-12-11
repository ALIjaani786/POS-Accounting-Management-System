namespace PosAccounting.Application.Dashboard;

/// <summary>Data behind the dashboard charts. Every series is calculated from posted documents and journal lines.</summary>
public record DashboardCharts(
    IReadOnlyList<MonthPoint> Months,
    IReadOnlyList<DayPoint> Days,
    IReadOnlyList<NamedAmount> SalesByCategory,
    IReadOnlyList<NamedAmount> TopProducts);
