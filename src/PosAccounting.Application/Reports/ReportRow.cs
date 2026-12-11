namespace PosAccounting.Application.Reports;

public record ReportRow(IReadOnlyList<object?> Cells, RowStyle Style = RowStyle.Normal, string? Link = null, int Indent = 0);
