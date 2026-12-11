namespace PosAccounting.Application.Reports;

public record ReportDefinition(string Key, string Name, string Category, string Description, bool UsesDateRange = true, bool UsesAsOfDate = false);
