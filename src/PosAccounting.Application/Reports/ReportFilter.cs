namespace PosAccounting.Application.Reports;

public record ReportFilter(DateOnly From, DateOnly To, int? WarehouseId = null, int? CategoryId = null);
